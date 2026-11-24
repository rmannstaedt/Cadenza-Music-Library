using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Applies folder-derived genres only while the scan and catalog evidence are current.
public interface IAudioDiscGenreRepository
{
    Task<int> ApplyVerifiedGenresAsync(
        IReadOnlyCollection<AudioGenreScanCoverage> coverage,
        IReadOnlyCollection<AudioDiscGenreCandidate> candidates,
        CancellationToken cancellationToken);
}
