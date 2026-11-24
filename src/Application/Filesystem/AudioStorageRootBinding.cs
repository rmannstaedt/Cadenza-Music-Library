namespace Cadenza.Application.Filesystem;

// Compares configured Windows root paths and binds journal entries to their original absolute paths.
public static class AudioStorageRootBinding
{
    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public static bool TryNormalizeAbsolutePath(string path, out string normalized)
    {
        normalized = string.Empty;
        if (!Path.IsPathFullyQualified(path))
        {
            return false;
        }

        try
        {
            normalized = Normalize(path);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }

    public static bool HaveSameBindings(IEnumerable<AudioStorageRoot> left, IEnumerable<AudioStorageRoot> right) =>
        left.Select(Identity).ToHashSet().SetEquals(right.Select(Identity));

    private static (string Key, string Path, AudioStorageRootRole Role) Identity(AudioStorageRoot root) =>
        (root.Key.ToUpperInvariant(), Normalize(root.RootPath).ToUpperInvariant(), root.Role);

    public static bool MatchesJournaledPath(string rootPath, string relativePath, string journaledPath)
    {
        if (!Path.IsPathFullyQualified(rootPath)
            || Path.IsPathRooted(relativePath)
            || !Path.IsPathFullyQualified(journaledPath))
        {
            return false;
        }

        try
        {
            var root = Normalize(rootPath);
            var candidate = Normalize(Path.Combine(root, relativePath));
            var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
            return candidate.Length > root.Length
                && candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && string.Equals(candidate, Normalize(journaledPath), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }
}
