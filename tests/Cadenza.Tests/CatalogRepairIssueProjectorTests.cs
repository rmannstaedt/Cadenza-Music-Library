using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Tests;

// Pins repair issue ordering, identities, and wording across restored and current evidence.
public sealed class CatalogRepairIssueProjectorTests
{
    [Fact]
    public void Repair_issues_retain_restored_evidence_and_pending_destination_context()
    {
        var restoredTitle = new CatalogRepairIssue("Enter a track title.", 123, 1, "Baroque", DiscId: 41, TrackId: 7);
        var restoredPath = new CatalogRepairIssue("Invalid path.", 123, RootKey: "BaroqueMusic",
            RelativePath: @"..\old.flac", DiscId: 41);
        CatalogSnapshotTrack[] tracks =
        [
            new(41, 123, "Album", 7, 1, "", TrackGenre.Baroque, "", null, null),
            new(42, 124, "Second album", 8, 1, "Work", TrackGenre.Classical, "Composer", null, null)
        ];
        var disc = new Disc { Id = 41, DiscIndex = 123, Title = "Album", Media = DiscMedia.Unknown, FileBitRate = "invalid" };
        AudioGenreMoveEvidence[] moves =
        [
            new(41, 123, TrackGenre.Classical, [new("ClassicalMusic", @"C:\Audio\CLASSICAL", "0123 Album")], true),
            new(42, 124, TrackGenre.Baroque, [new("BaroqueMusic", @"C:\Audio\BAROQUE", "0124 Album")], true)
        ];

        var issues = CatalogRepairIssueProjector.Project([restoredTitle, restoredPath], tracks, [disc], moves);

        issues.Should().Equal(
            restoredTitle,
            restoredPath,
            new CatalogRepairIssue("Enter a composer or performer for this genre.", 123, 1, "Baroque", DiscId: 41, TrackId: 7),
            new CatalogRepairIssue("Choose a disc media type.", 123, DiscId: 41),
            new CatalogRepairIssue("Correct the file bit rate.", 123, DiscId: 41),
            new CatalogRepairIssue("Classical requires a composer or performer for this track.", 123, 1, "Classical",
                "ClassicalMusic", "0123 Album", 41, 7, IsGenreMove: true),
            new CatalogRepairIssue("Refresh the audio folders to verify the move to Baroque.", 124, Genre: "Baroque",
                RootKey: "BaroqueMusic", RelativePath: "0124 Album", DiscId: 42, IsGenreMove: true));
    }
}
