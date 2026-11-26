using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;

namespace Cadenza.Application.Services;

// Owns the interactive genre snapshot and publishes changes only after the catalog commit is known.
public sealed class GenreCatalog(
    IGenreStore store,
    IAudioLocationOperationAdmission operationAdmission,
    IAudioLocationSnapshotPublisher snapshotPublisher,
    IAudioSourceAvailability? sourceAvailability = null)
{
    private GenreCatalogSnapshot current = GenreCatalogSnapshot.Default;

    public GenreCatalogSnapshot Current => Volatile.Read(ref current);

    internal void AcceptCommittedConfiguration(GenreCatalogSnapshot committed) => Volatile.Write(ref current, committed);

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        Volatile.Write(ref current, await store.ReadCatalogAsync(cancellationToken));
    }

    // Renames tiers under the same operation admission used for source edits.
    public async Task<GenreCatalogSnapshot> SetTierLabelsAsync(
        AudioTierLabels expected, AudioTierLabels desired, CancellationToken cancellationToken)
    {
        await using var admission = await operationAdmission.AcquireAsync(cancellationToken);
        var saved = await store.SetTierLabelsAsync(expected, desired.Validate(), cancellationToken);
        Volatile.Write(ref current, saved);
        return saved;
    }

    public async Task<GenreCatalogSnapshot> SetNavigationAsync(IReadOnlyList<GenreNavigationEntry> expected,
        IReadOnlyList<GenreNavigationEntry> desired, CancellationToken cancellationToken)
    {
        await using var admission = await operationAdmission.AcquireAsync(cancellationToken);
        var saved = await store.SetNavigationAsync(expected, desired, cancellationToken);
        Volatile.Write(ref current, saved);
        return saved;
    }

    public async Task<GenreChangePreview> PreviewAsync(GenreChangeRequest request, CancellationToken cancellationToken)
    {
        var state = await store.ReadChangeStateAsync(request.Definition?.Key, cancellationToken);
        var preview = GenreChangePlanner.Prepare(Guid.NewGuid(), request, state);
        if (sourceAvailability is null || preview.AddedSources.Count == 0)
        {
            return preview;
        }

        var checkedAt = DateTime.UtcNow;
        var unavailable = await sourceAvailability.FindUnavailableAsync(
            preview.AddedSources.Select(source => source.Path).ToArray(), cancellationToken);
        return preview with { SourceAvailability = new GenreSourceAvailabilityCheck(checkedAt, unavailable) };
    }

    public async Task ApplyAsync(GenreChangePreview approved, CancellationToken cancellationToken)
    {
        await using (await operationAdmission.AcquireAsync(cancellationToken))
        {
            var definitions = await store.ApplyAsync(approved, cancellationToken);
            Volatile.Write(ref current, Current.WithDefinitions(definitions));
        }

        await snapshotPublisher.PublishAsync(cancellationToken);
    }
}
