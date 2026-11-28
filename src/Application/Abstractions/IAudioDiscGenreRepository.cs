using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Applies folder-derived genres only while the scan and catalog evidence are current.
public interface IAudioDiscGenreRepository
{
    // Checks the current scan evidence and commits verified genre changes or repair records together.
    Task<AudioDiscGenreApplyResult> ApplyVerifiedGenresAsync(
        Guid batchId,
        IReadOnlyCollection<AudioGenreScanCoverage> coverage,
        IReadOnlyCollection<AudioDiscGenreCandidate> candidates,
        CancellationToken cancellationToken);
}
