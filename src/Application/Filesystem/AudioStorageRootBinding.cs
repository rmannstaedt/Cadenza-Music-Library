namespace Cadenza.Application.Filesystem;

// Compares configured Windows root paths and binds journal entries to their original absolute paths.
public static class AudioStorageRootBinding
{
    // Canonicalizes a local path before it is compared with a stored root binding.
    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // Checks for a usable fully qualified path before creating a binding identity.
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

    // Compares effective root identities independently of their enumeration order and scan timestamps.
    public static bool HaveSameBindings(IEnumerable<AudioStorageRoot> left, IEnumerable<AudioStorageRoot> right) =>
        left.Select(Identity).ToHashSet().SetEquals(right.Select(Identity));

    private static (string Key, string Path, AudioStorageRootRole Role) Identity(AudioStorageRoot root) =>
        (root.Key.ToUpperInvariant(), Normalize(root.RootPath).ToUpperInvariant(), root.Role);

    // Checks that a stored relative path still resolves inside its original root to the exact journaled location.
    public static bool MatchesJournaledPath(string rootPath, string relativePath, string journaledPath)
    {
        return TryResolveRelativePath(rootPath, relativePath, out var candidate)
            && TryNormalizeAbsolutePath(journaledPath, out var expected)
            && string.Equals(candidate, expected, StringComparison.OrdinalIgnoreCase);
    }

    // Resolves observations only when they name a descendant within their configured root.
    public static bool TryResolveRelativePath(string rootPath, string relativePath, out string path)
    {
        path = string.Empty;
        if (!TryNormalizeAbsolutePath(rootPath, out var root) || Path.IsPathRooted(relativePath))
        {
            return false;
        }

        try
        {
            var candidate = Normalize(Path.Combine(root, relativePath));
            if (candidate.Length <= root.Length || !AudioSourceTopology.IsInsideOrSame(candidate, root))
            {
                return false;
            }
            path = candidate;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }
}
