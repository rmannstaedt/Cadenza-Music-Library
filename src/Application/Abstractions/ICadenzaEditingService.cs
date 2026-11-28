using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

// Provides the editor with catalog drafts, validated saves, and explicit delete workflows.
public interface ICadenzaEditingService
{
    // Loads the disc by internal identity and returns a draft suitable for the editor.
    Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default);

    // Loads suggestions for the editor without binding the form to stored catalog entities.
    Task<EditorLookupModel> GetEditorLookupsAsync(
        string? genre,
        CancellationToken cancellationToken = default);

    // Validates and saves disc-level fields from the editor draft.
    Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default);

    // Creates the disc and its first track together and returns their saved identities.
    Task<SavedTrackIdentity> CreateDiscWithTrackAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken = default);

    // Adds a track to the existing disc so the editor can select the result.
    Task<SavedTrackIdentity> AddTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default);

    // Commits pending disc edits and the new track together when both sections are enabled.
    Task<SavedTrackIdentity> UpdateDiscAndAddTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default);

    // Saves the edited track on its current disc and returns the identity to restore selection.
    Task<SavedTrackIdentity> UpdateTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default);

    // Commits the disc and track sections together for an editor save that changes both.
    Task<SavedTrackIdentity> UpdateDiscAndTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default);

    // Applies the reviewed field changes and any selected track moves in one selection-edit operation.
    Task<TrackSelectionEditResult> UpdateTrackSelectionAsync(
        TrackSelectionEditModel edit,
        CancellationToken cancellationToken = default);

    // Shows the effect of deleting the selected tracks, including any disc that would become empty.
    Task<DeletePlanModel> PreviewDeleteTracksAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken = default);

    // Shows the tracks that would be removed with the selected disc before confirmation.
    Task<DeletePlanModel> PreviewDeleteDiscAsync(
        int discId,
        CancellationToken cancellationToken = default);

    // Rechecks the selected tracks and applies the resulting deletion.
    Task<DeleteResultModel> DeleteTracksAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken = default);

    // Deletes the selected disc and its catalog tracks after the editor confirms the action.
    Task<DeleteResultModel> DeleteDiscAsync(
        int discId,
        CancellationToken cancellationToken = default);
}
