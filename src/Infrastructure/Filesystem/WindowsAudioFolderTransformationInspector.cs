using System.Security;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Filesystem;

// Collects Windows containment, sibling, and inventory evidence needed to evaluate a folder rename.
public sealed class WindowsAudioFolderTransformationInspector : IAudioFolderTransformationInspector
{
    private static readonly EnumerationOptions TopLevelEnumeration = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false,
        AttributesToSkip = 0,
        MatchCasing = MatchCasing.CaseInsensitive
    };

    // Performs a batch of read-only inspections away from the UI thread.
    public Task<IReadOnlyCollection<AudioFolderTransformationInspection>> InspectAsync(
        IReadOnlyCollection<AudioFolderTransformationInspectionRequest> requests,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyCollection<AudioFolderTransformationInspection>>(
            () => requests.Select(request => Inspect(request, cancellationToken)).ToArray(),
            cancellationToken);
    }

    // Checks root containment and reparse points before enumerating the sibling and inventory evidence.
    private static AudioFolderTransformationInspection Inspect(
        AudioFolderTransformationInspectionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.RootPath));
            var sourcePath = Path.TrimEndingDirectorySeparator(
                Path.GetFullPath(Path.Combine(rootPath, request.SourceRelativePath)));
            var isWithinRoot = IsDescendant(rootPath, sourcePath);
            if (!isWithinRoot)
            {
                return Result(request, false, false, false, [], [],
                    "The selected path escapes its configured storage root.");
            }

            var parentPath = Path.GetDirectoryName(sourcePath)!;
            if (HasReparsePointBetween(rootPath, parentPath))
            {
                return Result(request, false, true, true, [], [],
                    "The folder's parent path contains a reparse point.");
            }

            FileAttributes sourceAttributes;
            try
            {
                sourceAttributes = File.GetAttributes(sourcePath);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                // A missing leaf is useful evidence only while the containing directory is accessible.
                _ = File.GetAttributes(parentPath);
                return Result(request, false, true, false, [], []);
            }

            if ((sourceAttributes & FileAttributes.Directory) == 0)
            {
                return Result(request, false, true, false, [], [], "A file occupies the folder path.");
            }

            if ((sourceAttributes & FileAttributes.ReparsePoint) != 0)
            {
                return Result(request, true, true, true, [], [], "The folder is a reparse point.");
            }

            var containsReparsePoint = false;
            var inventory = new List<AudioFolderInventoryEntry>();
            var pendingDirectories = new Stack<DirectoryInfo>();
            pendingDirectories.Push(new DirectoryInfo(sourcePath));

            while (pendingDirectories.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var directory = pendingDirectories.Pop();
                foreach (var entry in directory.EnumerateFileSystemInfos("*", TopLevelEnumeration))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var relativePath = NormalizeRelativePath(Path.GetRelativePath(sourcePath, entry.FullName));
                    var isDirectory = entry is DirectoryInfo;
                    inventory.Add(new AudioFolderInventoryEntry(
                        relativePath,
                        isDirectory,
                        entry is FileInfo file ? file.Length : null,
                        entry.LastWriteTimeUtc));

                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        containsReparsePoint = true;
                        continue;
                    }

                    if (entry is DirectoryInfo subdirectory)
                    {
                        pendingDirectories.Push(subdirectory);
                    }
                }
            }

            var siblings = Directory.EnumerateDirectories(parentPath, "*", TopLevelEnumeration)
                .Select(Path.GetFileName)
                .Where(name => !string.IsNullOrEmpty(name))
                .Cast<string>()
                .ToArray();
            return Result(
                request,
                true,
                true,
                containsReparsePoint,
                siblings,
                inventory);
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
            return Result(
                request,
                false,
                false,
                false,
                [],
                [],
                $"The selected folder could not be inspected: {exception.Message}");
        }
    }

    private static bool HasReparsePointBetween(string rootPath, string sourcePath)
    {
        var current = new DirectoryInfo(sourcePath);
        var root = Path.TrimEndingDirectorySeparator(rootPath);

        while (current is not null && IsSameOrDescendant(root, current.FullName))
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }

            if (string.Equals(
                    Path.TrimEndingDirectorySeparator(current.FullName),
                    root,
                    StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            current = current.Parent;
        }

        return false;
    }

    private static bool IsDescendant(string rootPath, string candidatePath) =>
        candidatePath.Length > rootPath.Length && candidatePath.StartsWith(
            Path.EndsInDirectorySeparator(rootPath) ? rootPath : rootPath + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrDescendant(string rootPath, string candidatePath)
    {
        var candidate = Path.TrimEndingDirectorySeparator(candidatePath);
        return string.Equals(rootPath, candidate, StringComparison.OrdinalIgnoreCase)
            || IsDescendant(rootPath, candidate);
    }

    private static AudioFolderTransformationInspection Result(
        AudioFolderTransformationInspectionRequest request,
        bool sourceExists,
        bool isWithinRoot,
        bool containsReparsePoint,
        IReadOnlyCollection<string> siblingDirectoryNames,
        IReadOnlyCollection<AudioFolderInventoryEntry> inventory,
        string? failureReason = null) =>
        new(
            request.RootKey,
            request.SourceRelativePath,
            sourceExists,
            isWithinRoot,
            containsReparsePoint,
            siblingDirectoryNames,
            inventory,
            failureReason);

    private static string NormalizeRelativePath(string path) =>
        path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
}
