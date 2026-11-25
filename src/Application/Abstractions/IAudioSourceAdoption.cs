using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Adopts the old intake once and supplies the committed bindings used on startup.
public interface IAudioSourceAdoption
{
    Task<AudioSourceAdoptionResult> AdoptAsync(string? legacyStagingBasePath, CancellationToken cancellationToken);
}

// Carries the effective sources and any older setting that still needs review.
public sealed record AudioSourceAdoptionResult(IReadOnlyList<AudioStorageBinding> Bindings, AudioSourceReview? Review);
