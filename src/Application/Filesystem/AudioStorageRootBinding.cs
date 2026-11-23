namespace Cadenza.Application.Filesystem;

// Compares configured Windows root paths and binds journal entries to their original absolute paths.
public static class AudioStorageRootBinding
{
    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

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
