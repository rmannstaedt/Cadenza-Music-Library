namespace Cadenza.Application.Abstractions;

// Checks whether newly proposed source folders are reachable without enumerating their audio files.
public interface IAudioSourceAvailability
{
    // Returns the input paths that cannot currently be opened as directories.
    Task<IReadOnlySet<string>> FindUnavailableAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken);
}
