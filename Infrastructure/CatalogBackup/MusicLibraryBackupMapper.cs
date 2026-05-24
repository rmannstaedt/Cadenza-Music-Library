using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Infrastructure.Backup;

internal static class MusicLibraryBackupMapper
{
    public static MusicLibraryBackupDisc ToBackupDisc(
        Disc disc,
        IReadOnlyDictionary<int, Track[]> tracksByDiscId)
    {
        tracksByDiscId.TryGetValue(disc.Id, out var tracks);

        return new MusicLibraryBackupDisc(
            disc.DiscIndex,
            disc.Title,
            disc.Label,
            disc.Quality.ToString(),
            disc.NotesMarkdown,
            NormalizeUtc(disc.LastModified),
            (tracks ?? [])
                .Select(ToBackupTrack)
                .ToArray());
    }

    public static IReadOnlyCollection<Disc> ToImportedDiscs(MusicLibraryBackupDocument document)
    {
        return document.Discs
            .Select(ToImportedDisc)
            .ToArray();
    }

    public static Disc ToImportedDiscWithoutTracks(
        MusicLibraryBackupDisc source,
        DateTime lastModifiedUtc)
    {
        return new Disc
        {
            DiscIndex = source.DiscIndex,
            Title = source.Title.Trim(),
            Label = source.Label.Trim(),
            Quality = ParseEnum<DiscQuality>(source.Quality),
            NotesMarkdown = source.NotesMarkdown,
            LastModified = lastModifiedUtc
        };
    }

    public static Track ToImportedTrack(
        MusicLibraryBackupTrack source,
        DateTime lastModifiedUtc)
    {
        return new Track
        {
            TrackIndex = source.TrackIndex,
            Genre = ParseTrackGenre(source),
            Composer = source.Composer.Trim(),
            Opus = NormalizeOptional(source.Opus),
            Title = source.Title.Trim(),
            Conductor = NormalizeOptional(source.Conductor),
            Orchestra = NormalizeOptional(source.Orchestra),
            FiledUnder = NormalizeOptional(source.FiledUnder),
            PerformedBy = NormalizeOptional(source.PerformedBy),
            NotesMarkdown = source.NotesMarkdown,
            LastModified = lastModifiedUtc
        };
    }

    public static void ApplyDiscFields(
        Disc target,
        MusicLibraryBackupDisc source,
        DateTime lastModifiedUtc)
    {
        target.DiscIndex = source.DiscIndex;
        target.Title = source.Title.Trim();
        target.Label = source.Label.Trim();
        target.Quality = ParseEnum<DiscQuality>(source.Quality);
        target.NotesMarkdown = source.NotesMarkdown;
        target.LastModified = lastModifiedUtc;
    }

    public static void ApplyTrackFields(
        Track target,
        MusicLibraryBackupTrack source,
        DateTime lastModifiedUtc)
    {
        target.TrackIndex = source.TrackIndex;
        target.Genre = ParseTrackGenre(source);
        target.Composer = source.Composer.Trim();
        target.Opus = NormalizeOptional(source.Opus);
        target.Title = source.Title.Trim();
        target.Conductor = NormalizeOptional(source.Conductor);
        target.Orchestra = NormalizeOptional(source.Orchestra);
        target.FiledUnder = NormalizeOptional(source.FiledUnder);
        target.PerformedBy = NormalizeOptional(source.PerformedBy);
        target.NotesMarkdown = source.NotesMarkdown;
        target.LastModified = lastModifiedUtc;
    }

    public static DateTime NormalizeUtc(DateTime value)
    {
        if (value == default)
        {
            return default;
        }

        return value.Kind == DateTimeKind.Utc
            ? value
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }

    private static MusicLibraryBackupTrack ToBackupTrack(Track track)
    {
        return new MusicLibraryBackupTrack(
            track.TrackIndex,
            track.Genre.ToString(),
            track.Composer,
            track.Opus,
            track.Title,
            track.Conductor,
            track.Orchestra,
            track.FiledUnder,
            track.PerformedBy,
            track.NotesMarkdown,
            NormalizeUtc(track.LastModified));
    }

    private static Disc ToImportedDisc(MusicLibraryBackupDisc source)
    {
        var disc = new Disc
        {
            DiscIndex = source.DiscIndex,
            Title = source.Title.Trim(),
            Label = source.Label.Trim(),
            Quality = ParseEnum<DiscQuality>(source.Quality),
            NotesMarkdown = source.NotesMarkdown,
            LastModified = source.LastModifiedUtc.HasValue
                ? NormalizeUtc(source.LastModifiedUtc.Value)
                : default
        };

        foreach (var track in source.Tracks.Select(ToImportedTrack))
        {
            disc.Tracks.Add(track);
        }

        AssignMissingTrackIndexes(disc);
        return disc;
    }

    private static Track ToImportedTrack(MusicLibraryBackupTrack source)
    {
        return new Track
        {
            TrackIndex = source.TrackIndex,
            Genre = ParseTrackGenre(source),
            Composer = source.Composer.Trim(),
            Opus = NormalizeOptional(source.Opus),
            Title = source.Title.Trim(),
            Conductor = NormalizeOptional(source.Conductor),
            Orchestra = NormalizeOptional(source.Orchestra),
            FiledUnder = NormalizeOptional(source.FiledUnder),
            PerformedBy = NormalizeOptional(source.PerformedBy),
            NotesMarkdown = source.NotesMarkdown,
            LastModified = source.LastModifiedUtc.HasValue
                ? NormalizeUtc(source.LastModifiedUtc.Value)
                : default
        };
    }

    private static TEnum ParseEnum<TEnum>(string value)
        where TEnum : struct, Enum
    {
        return Enum.Parse<TEnum>(value, ignoreCase: true);
    }

    private static TrackGenre ParseTrackGenre(MusicLibraryBackupTrack source)
    {
        var genre = ParseEnum<TrackGenre>(source.Genre);
        return MusicLibraryBackupGenreRules.IsLegacySoundsOtherBackupRow(genre, source)
            ? TrackGenre.SoundsOther
            : genre;
    }

    private static string? NormalizeOptional(string? value)
    {
        var trimmedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmedValue) ? null : trimmedValue;
    }

    private static void AssignMissingTrackIndexes(Disc disc)
    {
        var nextTrackIndex = disc.Tracks
            .Where(track => track.TrackIndex > 0)
            .Select(track => track.TrackIndex)
            .DefaultIfEmpty(0)
            .Max() + 1;

        foreach (var track in disc.Tracks.Where(track => track.TrackIndex <= 0))
        {
            track.TrackIndex = nextTrackIndex++;
        }
    }
}
