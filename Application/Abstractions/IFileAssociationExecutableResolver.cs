namespace MusicLibrary.Application.Abstractions;

/// <summary>
/// Resolves the executable currently registered to open a file extension without
/// persisting or changing the operating-system association.
/// </summary>
public interface IFileAssociationExecutableResolver
{
    string? ResolveExecutable(string fileExtension);
}
