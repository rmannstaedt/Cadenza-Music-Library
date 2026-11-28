using System.Security.Cryptography;
using System.Text;

namespace Cadenza.Application.Filesystem;

// Builds reproducible evidence for checking whether a previewed folder inventory changed.
public static class AudioFolderInventoryFingerprint
{
    // Hashes a canonical list of paths and file metadata so execution can compare its inspection with the preview.
    public static string Create(IReadOnlyCollection<AudioFolderInventoryEntry> inventory)
    {
        var text = string.Join(
            "\n",
            inventory
                .Where(entry => !ManagedNotesContract.IsManagedNotesInventoryPath(entry.RelativePath))
                .OrderBy(entry => entry.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.IsDirectory)
                .Select(entry => string.Join(
                    "|",
                    entry.IsDirectory ? "D" : "F",
                    NormalizeRelativePath(entry.RelativePath).ToUpperInvariant(),
                    entry.Length?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                    entry.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static string NormalizeRelativePath(string path) =>
        path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
            .TrimStart(Path.DirectorySeparatorChar);
}
