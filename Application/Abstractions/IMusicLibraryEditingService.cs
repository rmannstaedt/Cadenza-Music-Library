using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Abstractions;

public interface IMusicLibraryEditingService
{
    Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default);

    Task<EditorLookupModel> GetEditorLookupsAsync(
        string? genre,
        CancellationToken cancellationToken = default);

    Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default);

    Task<SavedTrackIdentity> CreateDiscWithTrackAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken = default);

    Task<SavedTrackIdentity> AddTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default);

    Task<SavedTrackIdentity> UpdateDiscAndAddTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default);

    Task<SavedTrackIdentity> UpdateTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default);

    Task<SavedTrackIdentity> UpdateDiscAndTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default);

    Task<TrackSelectionEditResult> UpdateTrackSelectionAsync(
        TrackSelectionEditModel edit,
        CancellationToken cancellationToken = default);

    Task<DeletePlanModel> PreviewDeleteTracksAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken = default);

    Task<DeletePlanModel> PreviewDeleteDiscAsync(
        int discId,
        CancellationToken cancellationToken = default);

    Task<DeleteResultModel> DeleteTracksAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken = default);

    Task<DeleteResultModel> DeleteDiscAsync(
        int discId,
        CancellationToken cancellationToken = default);
}
