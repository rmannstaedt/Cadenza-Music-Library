using System.Security;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Infrastructure.Filesystem;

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

    public Task<IReadOnlyCollection<AudioFolderTransformationInspection>> InspectAsync(
        IReadOnlyCollection<AudioFolderTransformationInspectionRequest> requests,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyCollection<AudioFolderTransformationInspection>>(
            () => requests.Select(request => Inspect(request, cancellationToken)).ToArray(),
            cancellationToken);
    }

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

            if (!Directory.Exists(sourcePath))
            {
                return Result(request, false, true, false, [], []);
            }

            var containsReparsePoint = HasReparsePointBetween(rootPath, sourcePath);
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

                    if (!isDirectory)
                    {
                        continue;
                    }

                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        containsReparsePoint = true;
                        continue;
                    }

                    pendingDirectories.Push((DirectoryInfo)entry);
                }
            }

            var parentPath = Path.GetDirectoryName(sourcePath);
            var siblings = string.IsNullOrEmpty(parentPath)
                ? []
                : Directory.EnumerateDirectories(parentPath, "*", TopLevelEnumeration)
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
        candidatePath.StartsWith(
            rootPath + Path.DirectorySeparatorChar,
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
