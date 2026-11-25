using System.Security.Cryptography;
using System.Text;

namespace Cadenza.Infrastructure.Filesystem;

// Canonicalizes physical paths for stable SQL indexes and duplicate detection.
internal static class AudioPathKey
{
    // Hashes a normalized case-insensitive relative path into the key used by retained observations.
    public static string Create(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        var normalized = relativePath
            .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
            .Trim(Path.DirectorySeparatorChar)
            .ToUpperInvariant();
        var bytes = Encoding.UTF8.GetBytes(normalized);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }
}
