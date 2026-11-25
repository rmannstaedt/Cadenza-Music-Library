namespace Cadenza.Application.Abstractions;

// Supplies the current default-player executable when a direct process launch is needed.
/// <summary>
/// Resolves the executable currently registered to open a file extension without
/// persisting or changing the operating-system association.
/// </summary>
public interface IFileAssociationExecutableResolver
{
    // Looks up the current registration for the requested extension at the time of the handoff.
    string? ResolveExecutable(string fileExtension);
}
