namespace Cadenza.Application.Filesystem;

// Keeps a nested source owned by its most specific configured root.
public static class AudioSourceTopology
{
    public static AudioStorageRoot[] WithNestedBoundaries(IEnumerable<AudioStorageRoot> roots)
    {
        var sources = roots.ToArray();
        return sources.Select(root => root with
        {
            NestedSourcePaths = sources.Where(other => !other.Key.Equals(root.Key, StringComparison.OrdinalIgnoreCase)
                    && !other.RootPath.Equals(root.RootPath, StringComparison.OrdinalIgnoreCase)
                    && IsInsideOrSame(other.RootPath, root.RootPath))
                .Select(other => other.RootPath).ToArray()
        }).ToArray();
    }

    public static bool IsInsideOrSame(string path, string folder) =>
        string.Equals(path, folder, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
}
