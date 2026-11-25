using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;

namespace Cadenza.Application.Services;

// Plans and executes catalog removal, including discs whose last track is selected for deletion.
internal sealed class CadenzaDeleteService
{
    private readonly IDiscRepository discRepository;
    private readonly IAudioLocationOperationAdmission operationAdmission;

    public CadenzaDeleteService(
        IDiscRepository discRepository,
        IAudioLocationOperationAdmission operationAdmission)
    {
        this.discRepository = discRepository;
        this.operationAdmission = operationAdmission;
    }

    // Builds the confirmation from current selected tracks and the discs the selection would empty.
    public async Task<DeletePlanModel> PreviewDeleteTracksAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken = default)
    {
        return await CreateTrackDeletePlanAsync(trackIds, cancellationToken);
    }

    // Loads the disc and its affected tracks for the delete confirmation.
    public async Task<DeletePlanModel> PreviewDeleteDiscAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        return await CreateDiscDeletePlanAsync(discId, cancellationToken);
    }

    // Rechecks a plan under location admission if it may remove a disc and its filepath associations.
    public async Task<DeleteResultModel> DeleteTracksAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken = default)
    {
        var plan = await CreateTrackDeletePlanAsync(trackIds, cancellationToken);
        await using var lease = plan.DiscCount > 0
            ? await operationAdmission.AcquireAsync(cancellationToken)
            : null;
        if (lease is not null)
        {
            plan = await CreateTrackDeletePlanAsync(trackIds, cancellationToken);
        }

        var discIdsToDelete = plan.Discs
            .Select(disc => disc.DiscId)
            .ToArray();
        var discIdSet = discIdsToDelete.ToHashSet();
        var trackIdsToDelete = plan.Tracks
            .Where(track => !discIdSet.Contains(track.DiscId))
            .Select(track => track.TrackId)
            .ToArray();

        await discRepository.DeleteTracksAndDiscsAsync(trackIdsToDelete, discIdsToDelete, cancellationToken);
        return new DeleteResultModel(plan.TrackCount, plan.DiscCount);
    }

    // Holds location admission while removing a whole disc and its tracks.
    public async Task<DeleteResultModel> DeleteDiscAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        await using var lease = await operationAdmission.AcquireAsync(cancellationToken);
        var plan = await CreateDiscDeletePlanAsync(discId, cancellationToken);

        await discRepository.DeleteTracksAndDiscsAsync(
            Array.Empty<int>(),
            plan.Discs.Select(disc => disc.DiscId).ToArray(),
            cancellationToken);
        return new DeleteResultModel(plan.TrackCount, plan.DiscCount);
    }

    // Groups the selection by disc to distinguish track-only removal from complete disc deletion.
    private async Task<DeletePlanModel> CreateTrackDeletePlanAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken)
    {
        var distinctTrackIds = trackIds
            .Where(trackId => trackId > 0)
            .Distinct()
            .ToArray();

        if (distinctTrackIds.Length == 0)
        {
            throw new CadenzaValidationException(new[] { "Select at least one track to delete." });
        }

        var discs = await discRepository.GetDiscsWithTracksAsync(null, cancellationToken);
        var selectedTracks = FindSelectedTracks(discs, distinctTrackIds).ToArray();

        if (selectedTracks.Length != distinctTrackIds.Length)
        {
            throw new CadenzaValidationException(new[] { "One or more selected tracks no longer exist." });
        }

        var selectedTrackIdSet = distinctTrackIds.ToHashSet();
        var discsToDelete = selectedTracks
            .Select(selection => selection.Disc)
            .DistinctBy(disc => disc.Id)
            .Where(disc => disc.Tracks.All(track => selectedTrackIdSet.Contains(track.Id)))
            .Select(ToDeleteDiscModel)
            .ToArray();

        return new DeletePlanModel(
            selectedTracks.Select(selection => ToDeleteTrackModel(selection.Disc, selection.Track)).ToArray(),
            discsToDelete);
    }

    private async Task<DeletePlanModel> CreateDiscDeletePlanAsync(
        int discId,
        CancellationToken cancellationToken)
    {
        if (discId <= 0)
        {
            throw new CadenzaValidationException(new[] { "Select a disc to delete." });
        }

        var disc = await discRepository.GetDiscWithTracksByIdAsync(discId, cancellationToken);

        if (disc is null)
        {
            throw new CadenzaValidationException(new[] { "The selected disc no longer exists." });
        }

        return new DeletePlanModel(
            disc.Tracks.Select(track => ToDeleteTrackModel(disc, track)).ToArray(),
            new[] { ToDeleteDiscModel(disc) });
    }

    private static IReadOnlyCollection<SelectedTrack> FindSelectedTracks(
        IReadOnlyCollection<Disc> discs,
        IReadOnlyCollection<int> trackIds)
    {
        var selectedTrackIds = trackIds.ToHashSet();

        return discs
            .SelectMany(disc => disc.Tracks
                .Where(track => selectedTrackIds.Contains(track.Id))
                .Select(track => new SelectedTrack(disc, track)))
            .ToArray();
    }

    private static DeleteTrackModel ToDeleteTrackModel(Disc disc, Track track)
    {
        return new DeleteTrackModel(track.Id, disc.Id, disc.DiscIndex, disc.Title, track.Title);
    }

    private static DeleteDiscModel ToDeleteDiscModel(Disc disc)
    {
        return new DeleteDiscModel(disc.Id, disc.DiscIndex, disc.Title, disc.Tracks.Count);
    }

    // Keeps a selected track with its containing disc so the delete plan can account for its siblings.
    private sealed record SelectedTrack(Disc Disc, Track Track);
}
