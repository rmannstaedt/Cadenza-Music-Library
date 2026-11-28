using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Pins Folder Tree track selection independently of the editor window and unsaved-draft prompt.
public sealed class FolderTreeEditorTargetResolverTests
{
    [Fact]
    public void A_physical_file_prefers_its_unique_work_match_over_catalog_order()
    {
        var first = CreateTrack(5, 1, "Piano Trio");
        var match = CreateTrack(9, 2, "Goldberg Variations");
        var row = CreateFileRow("01 - Bach Goldberg Variations.flac") with
        {
            RepairIssue = new CatalogRepairIssue("Repair metadata.", DiscId: 42, TrackId: first.TrackId)
        };

        FolderTreeEditorTargetResolver.Resolve(row, [first, match])
            .Should().Be(new FolderTreeEditorTarget(match));
    }

    [Fact]
    public void An_ambiguous_file_falls_back_by_track_number_then_saved_identity()
    {
        var first = CreateTrack(5, 1, "Goldberg Variations");
        var sameNumber = CreateTrack(9, 1, "Goldberg Variations");
        var later = CreateTrack(3, 2, "Goldberg Variations");
        var row = CreateFileRow("01 - Bach Goldberg Variations.flac");

        FolderTreeEditorTargetResolver.Resolve(row, [later, sameNumber, first])
            .Should().Be(new FolderTreeEditorTarget(first, "Opened disc 123 at its first catalog track."));
    }

    [Fact]
    public void A_file_from_an_old_occurrence_rejects_both_a_renumbered_disc_and_an_unrelated_disc()
    {
        var row = CreateFileRow("01 - Bach Goldberg Variations.flac");
        var renumbered = CreateTrack(5, 1, "Goldberg Variations") with { DiscIndex = 124 };
        var unrelated = CreateTrack(9, 1, "Goldberg Variations") with { DiscId = 43 };

        FolderTreeEditorTargetResolver.Resolve(row, [renumbered, unrelated]).Should()
            .Be(new FolderTreeEditorTarget(null, "Disc 123 has no catalog track to edit."));
    }

    [Theory]
    [InlineData(9, 9, null)]
    [InlineData(null, 5, null)]
    [InlineData(99, null, "The catalog track for this repair issue is no longer available.")]
    public void A_repair_row_uses_its_saved_track_identity_or_the_first_track_for_a_disc_issue(
        int? requestedTrackId, int? expectedTrackId, string? expectedMessage)
    {
        var first = CreateTrack(5, 1, "Piano Trio");
        var second = CreateTrack(9, 2, "Goldberg Variations");
        var row = CreateFileRow("Unused.flac") with
        {
            Location = null,
            RepairIssue = new CatalogRepairIssue("Repair metadata.", DiscId: 42, TrackId: requestedTrackId)
        };

        var resolution = FolderTreeEditorTargetResolver.Resolve(row, [second, first]);

        resolution.Should().NotBeNull();
        (resolution!.Track?.TrackId).Should().Be(expectedTrackId);
        resolution.StatusMessage.Should().Be(expectedMessage);
    }

    [Fact]
    public void Unlinked_files_and_nonrepair_folder_headers_have_no_edit_target()
    {
        var row = CreateFileRow("01 - Bach Goldberg Variations.flac");
        var track = CreateTrack(5, 1, "Goldberg Variations");

        FolderTreeEditorTargetResolver.Resolve(row with { DiscId = null }, [track]).Should().BeNull();
        FolderTreeEditorTargetResolver.Resolve(row with { Location = null }, [track]).Should().BeNull();
    }

    private static AudioCatalogTrack CreateTrack(int trackId, int trackIndex, string title) =>
        new(42, 123, "Album", trackId, trackIndex, title, "Baroque", "Bach");

    private static FolderTreeRowViewModel CreateFileRow(string fileName)
    {
        var folder = new AudioDiscLocationObservation("BaroqueMusic", "0123 Album", 123, null,
            AudioFolderNamingFormat.Leading, AudioLocationStatus.Known, 42, null, null);
        var location = new AudioFileLocationObservation(folder, fileName, 1, AudioLocationStatus.Known, null, null);
        return new FolderTreeRowViewModel(42, 123, 1, "Album", "", "MUSIC", @"C:\Audio\0123 Album",
            fileName, "known", location);
    }
}
