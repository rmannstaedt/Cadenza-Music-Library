using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

namespace Cadenza.Application.Services;

// Coordinates configuration files, reviewed SQL replacement, and publication to the open catalog.
public sealed class GenreConfigurationWorkflow(
    IGenreConfigurationStore store,
    IGenreConfigurationFile file,
    GenreCatalog catalog,
    IAudioLocationOperationAdmission admission,
    IAudioLocationSnapshotPublisher publisher,
    IAudioSourceAvailability availability)
{
    // Reopens the manager from one committed SQL state after a stale review or an external catalog edit.
    public async Task<GenreConfigurationInventory> LoadForManagementAsync(CancellationToken cancellationToken)
    {
        var inventory = await store.ReadInventoryAsync(cancellationToken);
        catalog.AcceptCommittedConfiguration(inventory.Catalog);
        return inventory;
    }

    public async Task ExportAsync(string path, CancellationToken cancellationToken)
    {
        var inventory = await store.ReadInventoryAsync(cancellationToken);
        await file.WriteAsync(path, inventory, cancellationToken);
    }

    // Reads the file against one coherent catalog so the mapping prompt can show the current tier names.
    public async Task<GenreConfigurationImportDraft> ReadImportAsync(string path, CancellationToken cancellationToken)
    {
        var imported = await file.ReadAsync(path, cancellationToken);
        var inventory = await store.ReadInventoryAsync(cancellationToken);
        return GenreConfigurationImportPlanner.Prepare(path, imported, inventory.Catalog);
    }

    public async Task<GenreConfigurationFileReview> ReviewImportAsync(GenreConfigurationImportDraft draft,
        IReadOnlyDictionary<string, AudioStorageRootRole> mappings, CancellationToken cancellationToken)
    {
        var desired = GenreConfigurationImportPlanner.Resolve(draft, mappings);
        var review = await store.ReviewAsync(desired, cancellationToken);
        if (!GenreConfigurationImportPlanner.IsCurrent(draft, review.Saved.Catalog))
        {
            throw new InvalidOperationException("The saved genre configuration has changed. Import the file again.");
        }

        return new GenreConfigurationFileReview(await CheckAvailabilityAsync(review, cancellationToken),
            draft.Path, draft.File.Fingerprint);
    }

    public async Task<GenreConfigurationReview> ReviewAsync(GenreConfiguration desired, CancellationToken cancellationToken) =>
        await CheckAvailabilityAsync(await store.ReviewAsync(desired, cancellationToken), cancellationToken);

    private async Task<GenreConfigurationReview> CheckAvailabilityAsync(GenreConfigurationReview review,
        CancellationToken cancellationToken)
    {
        var checkedAt = DateTime.UtcNow;
        var unavailable = await availability.FindUnavailableAsync(
            review.Desired.Sources.Select(source => source.Folder.Path).ToArray(), cancellationToken);
        return review with { Availability = new GenreSourceAvailabilityCheck(checkedAt, unavailable) };
    }

    public Task<GenreCatalogSnapshot> ApplyImportAsync(GenreConfigurationFileReview fileReview,
        GenreConfigurationApproval approved, CancellationToken cancellationToken)
    {
        if (fileReview.Review.OperationId != approved.Review.OperationId
            || fileReview.Review.Signature != approved.Review.Signature)
        {
            throw new InvalidOperationException("Import and review the configuration file again.");
        }

        return ApplyAsync(approved, fileReview, cancellationToken);
    }

    public Task<GenreCatalogSnapshot> ApplyAsync(GenreConfigurationApproval approved, CancellationToken cancellationToken) =>
        ApplyAsync(approved, null, cancellationToken);

    private async Task<GenreCatalogSnapshot> ApplyAsync(GenreConfigurationApproval approved,
        GenreConfigurationFileReview? fileReview, CancellationToken cancellationToken)
    {
        GenreCatalogSnapshot committed;
        await using (await admission.AcquireAsync(cancellationToken))
        {
            if (fileReview is not null && !string.Equals(fileReview.Fingerprint,
                await file.ReadFingerprintAsync(fileReview.Path, cancellationToken), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The configuration file has changed. Import it again to review the current version.");
            }
            committed = await store.ApplyAsync(approved, cancellationToken);
            catalog.AcceptCommittedConfiguration(committed);
        }
        if (approved.Review.ReleasedSources.Count > 0 || approved.Review.AddedSources.Count > 0
            || approved.Review.ChangedGenres.Count > 0 || approved.Review.Retirements.Count > 0)
        {
            await publisher.PublishAsync(cancellationToken);
        }
        return committed;
    }
}
