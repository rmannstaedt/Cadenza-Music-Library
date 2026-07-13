using System.Security.Cryptography;
using System.Text;

namespace MusicLibrary.Infrastructure.Filesystem;

internal static class AudioPathKey
{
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
