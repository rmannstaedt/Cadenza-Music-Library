using System.Runtime.InteropServices;
using System.Text;
using MusicLibrary.Application.Abstractions;

namespace MusicLibrary.Infrastructure.Filesystem;

public sealed class WindowsFileAssociationExecutableResolver
    : IFileAssociationExecutableResolver
{
    private const uint AssocStrExecutable = 2;
    private const int Success = 0;
    private readonly AssociationQuery associationQuery;

    public WindowsFileAssociationExecutableResolver()
        : this(AssocQueryString)
    {
    }

    internal WindowsFileAssociationExecutableResolver(AssociationQuery associationQuery)
    {
        this.associationQuery = associationQuery;
    }

    public string? ResolveExecutable(string fileExtension)
    {
        if (string.IsNullOrWhiteSpace(fileExtension))
        {
            return null;
        }

        var normalizedExtension = fileExtension.StartsWith('.')
            ? fileExtension
            : $".{fileExtension}";
        uint requiredLength = 0;

        // A null output buffer asks Windows for the exact association string length.
        associationQuery(
            flags: 0,
            AssocStrExecutable,
            normalizedExtension,
            "open",
            output: null,
            ref requiredLength);

        if (requiredLength == 0 || requiredLength > int.MaxValue)
        {
            return null;
        }

        var output = new StringBuilder((int)requiredLength);
        var result = associationQuery(
            flags: 0,
            AssocStrExecutable,
            normalizedExtension,
            "open",
            output,
            ref requiredLength);

        if (result != Success)
        {
            return null;
        }

        var executablePath = output.ToString().Trim();
        return Path.IsPathFullyQualified(executablePath) && File.Exists(executablePath)
            ? executablePath
            : null;
    }

    internal delegate int AssociationQuery(
        uint flags,
        uint associationString,
        string association,
        string? extra,
        StringBuilder? output,
        ref uint outputLength);

    [DllImport("Shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(
        uint flags,
        uint associationString,
        string association,
        string? extra,
        StringBuilder? output,
        ref uint outputLength);
}
