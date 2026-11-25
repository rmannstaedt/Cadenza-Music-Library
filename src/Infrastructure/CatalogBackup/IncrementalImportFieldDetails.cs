using System.Globalization;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Infrastructure.Backup;

// Projects before-and-after field values and repair notices for the incremental-import review.
internal static class IncrementalImportFieldDetails
{
    // Attaches field comparisons to additions and updates using the same conversions as import.
    public static void Describe(IncrementalImportPlan plan, GenreCatalogSnapshot catalog)
    {
        var changes = new Dictionary<(int, int?), IReadOnlyCollection<CadenzaIncrementalFieldChange>>();
        foreach (var addition in plan.AddedDiscs)
        {
            var proposed = CadenzaBackupMapper.ToImportedDiscWithoutTracks(addition.Source, addition.LastModifiedUtc);
            changes.Add((addition.Source.DiscIndex, null), Compare(DiscFields(null), DiscFields(proposed)));
        }
        foreach (var update in plan.UpdatedDiscs)
        {
            var proposed = CadenzaBackupMapper.ToImportedDiscWithoutTracks(update.Source, update.LastModifiedUtc);
            changes.Add((update.Source.DiscIndex, null), Compare(DiscFields(update.ExistingDisc), DiscFields(proposed)));
        }
        foreach (var addition in plan.AddedTracks)
        {
            var proposed = CadenzaBackupMapper.ToImportedTrack(addition.SourceTrack, addition.LastModifiedUtc);
            changes.Add((addition.SourceDisc.DiscIndex, addition.SourceTrack.TrackIndex),
                Compare(TrackFields(null, catalog), TrackFields(proposed, catalog)));
        }
        foreach (var update in plan.UpdatedTracks)
        {
            var proposed = CadenzaBackupMapper.ToImportedTrack(update.SourceTrack, update.LastModifiedUtc);
            changes.Add((update.SourceDisc.DiscIndex, update.SourceTrack.TrackIndex),
                Compare(TrackFields(update.ExistingTrack, catalog), TrackFields(proposed, catalog)));
        }
        plan.SetFieldChanges(changes);
        AddRepairNotices(plan, catalog);
    }

    private static (string Field, string? Value)[] DiscFields(Disc? disc) =>
    [
        ("Title", disc?.Title),
        ("Label", disc?.Label),
        ("Filed under", disc?.FiledUnder),
        ("Media", disc is null ? null : EnumDisplay.FromDiscMedia(disc.Media)),
        ("Quality", disc is null ? null : EnumDisplay.FromDiscQuality(disc.Quality)),
        ("File format", disc is null ? null : EnumDisplay.FromDiscFileFormat(disc.FileFormat)),
        ("Sample rate", disc?.FileSampleRate),
        ("Bit depth", disc?.FileBitDepth),
        ("Codec", disc?.FileCodec),
        ("Bit rate", disc?.FileBitRate),
        ("Notes", disc?.NotesMarkdown),
        ("Last modified (UTC)", FormatTime(disc?.LastModified))
    ];

    private static (string Field, string? Value)[] TrackFields(Track? track, GenreCatalogSnapshot catalog) =>
    [
        ("Title", track?.Title),
        ("Genre", track is null ? null : catalog.Display(track.Genre)),
        ("Composer", track?.Composer),
        ("Opus", track?.Opus),
        ("Conductor", track?.Conductor),
        ("Orchestra", track?.Orchestra),
        ("Performed by", track?.PerformedBy),
        ("Notes", track?.NotesMarkdown),
        ("Last modified (UTC)", FormatTime(track?.LastModified))
    ];

    private static string? FormatTime(DateTime? date) =>
        date.HasValue ? CadenzaBackupMapper.NormalizeUtc(date.Value).ToString("O", CultureInfo.InvariantCulture) : null;

    private static IReadOnlyCollection<CadenzaIncrementalFieldChange> Compare(
        (string Field, string? Value)[] previous, (string Field, string? Value)[] proposed) =>
        previous.Zip(proposed)
            .Where(pair => !string.Equals(pair.First.Value, pair.Second.Value, StringComparison.Ordinal))
            .Select(pair => new CadenzaIncrementalFieldChange(pair.First.Field, pair.First.Value, pair.Second.Value))
            .ToArray();

    private static void AddRepairNotices(IncrementalImportPlan plan, GenreCatalogSnapshot catalog)
    {
        foreach (var disc in plan.Document.Discs)
        {
            if (string.IsNullOrWhiteSpace(disc.Title))
            {
                plan.AddRepairNotice(disc.DiscIndex, null, "The backup disc has no title.");
            }

            foreach (var track in disc.Tracks ?? [])
            {
                var genre = EnumDisplay.ToTrackGenre(track.Genre);
                if (CadenzaBackupGenreRules.IsLegacySoundsOtherBackupRow(genre, track))
                {
                    genre = TrackGenre.SoundsOther;
                }

                foreach (var problem in CatalogRepairRules.GetTrackProblems(track.Title, genre, track.Composer, track.PerformedBy, catalog))
                {
                    plan.AddRepairNotice(disc.DiscIndex, track.TrackIndex, problem);
                }
            }
        }
    }
}
