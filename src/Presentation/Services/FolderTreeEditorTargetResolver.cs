using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Presentation.Services;

// Carries the catalog track or diagnostic for the shell's Folder Tree editor command.
public sealed record FolderTreeEditorTarget(AudioCatalogTrack? Track, string? StatusMessage = null);

// Resolves a physical file or repair row against the catalog evidence available to the current workspace.
public static class FolderTreeEditorTargetResolver
{
    // Uses exact repair identities and falls back to catalog order when a filename has no unique match.
    public static FolderTreeEditorTarget? Resolve(
        FolderTreeRowViewModel row, IReadOnlyCollection<AudioCatalogTrack> catalogTracks)
    {
        var file = row.Location;
        if (row.DiscId is not int discId || (file is null && !row.IsRepairRow))
        {
            return null;
        }

        var tracks = catalogTracks
            .Where(track => track.DiscId == discId && (file is null || track.DiscIndex == file.DiscLocation.ObservedDiscIndex))
            .OrderBy(track => track.TrackIndex)
            .ThenBy(track => track.TrackId)
            .ToArray();
        if (tracks.Length == 0)
        {
            return new FolderTreeEditorTarget(null, $"Disc {row.DiscIndex} has no catalog track to edit.");
        }

        if (row.IsRepairRow)
        {
            var requestedTrack = tracks.FirstOrDefault(track =>
                row.RepairIssue?.TrackId is not int trackId || track.TrackId == trackId);
            return requestedTrack is not null
                ? new FolderTreeEditorTarget(requestedTrack)
                : new FolderTreeEditorTarget(null, "The catalog track for this repair issue is no longer available.");
        }

        if (tracks.Length == 1)
        {
            return new FolderTreeEditorTarget(tracks[0]);
        }

        var match = CatalogAudioFileCandidateMatcher.FindUniqueBestTrack(
            tracks, new CatalogAudioFileCandidate(file!.RelativeFilePath, file.PhysicalTrackIndex));
        return match is not null
            ? new FolderTreeEditorTarget(match)
            : new FolderTreeEditorTarget(tracks[0], $"Opened disc {row.DiscIndex} at its first catalog track.");
    }
}
