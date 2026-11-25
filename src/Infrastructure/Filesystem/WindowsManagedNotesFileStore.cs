using System.Security;
using System.Security.Cryptography;
using System.Text;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Filesystem;

// Inspects and publishes managed notes using current filesystem evidence and atomic same-directory operations.
public sealed class WindowsManagedNotesFileStore : IManagedNotesFileStore
{
    private static readonly UTF8Encoding Utf8WithoutBom = new(false);

    // Reads whether the target exists, is owned by Cadenza, and still has the content the preview can approve.
    public Task<ManagedNotesFileInspection> InspectAsync(
        string folderPath,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => Inspect(folderPath, cancellationToken), cancellationToken);

    // Stages the approved content, revalidates target evidence, and publishes it in the selected folder.
    public async Task<ManagedNotesFileWriteResult> WriteAsync(
        ManagedNotesWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        string? stagedPath = null;
        try
        {
            var targetPath = Path.GetFullPath(request.TargetPath);
            if (!ManagedNotesContract.IsManagedNotesFileName(Path.GetFileName(targetPath)))
            {
                return new ManagedNotesFileWriteResult(false, "The target does not use the managed notes filename.");
            }

            var folderPath = Path.GetDirectoryName(targetPath);
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            {
                return new ManagedNotesFileWriteResult(false, "The target disc folder no longer exists.");
            }

            var before = Inspect(folderPath, cancellationToken);
            if (!string.Equals(before.TargetPath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                return new ManagedNotesFileWriteResult(false, "The managed notes target changed after preview; nothing was overwritten.");
            }

            var evidenceFailure = ValidateEvidence(before, request.ExpectedExistingHash);
            if (evidenceFailure is not null)
            {
                return new ManagedNotesFileWriteResult(false, evidenceFailure);
            }

            stagedPath = Path.Combine(folderPath, $".Cadenza Notes.{Guid.NewGuid():N}.tmp");
            await WriteStagedContentAsync(stagedPath, request.Content, cancellationToken);

            var immediatelyBeforePublish = Inspect(folderPath, cancellationToken);
            if (!string.Equals(immediatelyBeforePublish.TargetPath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                return new ManagedNotesFileWriteResult(false, "The managed notes target changed after preview; nothing was overwritten.");
            }

            evidenceFailure = ValidateEvidence(immediatelyBeforePublish, request.ExpectedExistingHash);
            if (evidenceFailure is not null)
            {
                return new ManagedNotesFileWriteResult(false, evidenceFailure);
            }

            if (request.ExpectedExistingHash is null)
            {
                File.Move(stagedPath, targetPath);
            }
            else
            {
                File.Replace(stagedPath, targetPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }

            stagedPath = null;
            return new ManagedNotesFileWriteResult(true, $"Wrote {targetPath}");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or SecurityException
            or ArgumentException
            or NotSupportedException)
        {
            return new ManagedNotesFileWriteResult(false, $"The managed notes file was not changed: {exception.Message}");
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(stagedPath))
            {
                try
                {
                    File.Delete(stagedPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The target was never published. A best-effort cleanup failure is safer than hiding the write result.
                }
            }
        }
    }

    private static ManagedNotesFileInspection Inspect(string folderPath, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fullFolderPath = Path.GetFullPath(folderPath);
            var targetPath = Path.Combine(fullFolderPath, ManagedNotesContract.FileName);
            if (!Directory.Exists(fullFolderPath))
            {
                return new ManagedNotesFileInspection(fullFolderPath, targetPath, false, false, false, null);
            }

            if (!File.Exists(targetPath))
            {
                var legacyPath = Path.Combine(fullFolderPath, ManagedNotesContract.LegacyFileName);
                if (!File.Exists(legacyPath))
                {
                    return new ManagedNotesFileInspection(fullFolderPath, targetPath, true, false, false, null);
                }

                targetPath = legacyPath;
            }

            cancellationToken.ThrowIfCancellationRequested();
            using var stream = new FileStream(
                targetPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                FileOptions.SequentialScan);
            var prefix = new byte[Math.Max(
                Utf8WithoutBom.GetByteCount(ManagedNotesContract.Marker),
                Utf8WithoutBom.GetByteCount(ManagedNotesContract.LegacyMarker))];
            var prefixLength = 0;
            while (prefixLength < prefix.Length)
            {
                var read = stream.Read(prefix, prefixLength, prefix.Length - prefixLength);
                if (read == 0)
                {
                    break;
                }

                prefixLength += read;
            }

            stream.Position = 0;
            return new ManagedNotesFileInspection(
                fullFolderPath,
                targetPath,
                true,
                true,
                ManagedNotesContract.HasManagedMarker(Utf8WithoutBom.GetString(prefix, 0, prefixLength)),
                Convert.ToHexString(SHA256.HashData(stream)));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or SecurityException
            or ArgumentException
            or NotSupportedException)
        {
            var targetPath = BuildUnvalidatedTargetPath(folderPath);
            return new ManagedNotesFileInspection(
                folderPath,
                targetPath,
                false,
                File.Exists(targetPath),
                false,
                null,
                $"The target could not be inspected: {exception.Message}");
        }
    }

    private static string BuildUnvalidatedTargetPath(string folderPath)
    {
        var separatorRequired = !folderPath.EndsWith(Path.DirectorySeparatorChar)
            && !folderPath.EndsWith(Path.AltDirectorySeparatorChar);
        return separatorRequired
            ? folderPath + Path.DirectorySeparatorChar + ManagedNotesContract.FileName
            : folderPath + ManagedNotesContract.FileName;
    }

    private static async Task WriteStagedContentAsync(
        string stagedPath,
        string content,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            stagedPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var writer = new StreamWriter(stream, Utf8WithoutBom, bufferSize: 4096, leaveOpen: true);
        await writer.WriteAsync(content.AsMemory(), cancellationToken);
        await writer.FlushAsync(cancellationToken);
        stream.Flush(flushToDisk: true);
    }

    // Checks the observed marker and hash again before a previously approved file can be replaced.
    private static string? ValidateEvidence(
        ManagedNotesFileInspection inspection,
        string? expectedExistingHash)
    {
        if (!inspection.FolderExists)
        {
            return "The target disc folder no longer exists.";
        }

        if (expectedExistingHash is null)
        {
            return inspection.FileExists
                ? "The target file appeared after preview; nothing was overwritten."
                : null;
        }

        if (!inspection.FileExists)
        {
            return "The managed target file disappeared after preview; nothing was written.";
        }

        if (!inspection.IsManaged)
        {
            return "The target no longer has the Cadenza managed marker; nothing was overwritten.";
        }

        return string.Equals(inspection.ContentHash, expectedExistingHash, StringComparison.OrdinalIgnoreCase)
            ? null
            : "The managed target file changed after preview; nothing was overwritten.";
    }
}
