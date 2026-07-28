using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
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
            disc.FiledUnder,
            disc.Media.ToString(),
            BackupFileFormat(disc),
            BackupFileSampleRate(disc),
            BackupFileBitDepth(disc),
            BackupFileCodec(disc),
            BackupFileBitRate(disc),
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
        var disc = new Disc
        {
            DiscIndex = source.DiscIndex,
            Title = source.Title.Trim(),
            Label = source.Label.Trim(),
            FiledUnder = ResolveDiscFiledUnder(source),
            Media = ResolveDiscMedia(source),
            FileFormat = ResolveDiscFileFormat(source),
            FileSampleRate = NormalizeOptional(source.FileSampleRate),
            FileBitDepth = NormalizeOptional(source.FileBitDepth),
            FileCodec = NormalizeOptional(source.FileCodec),
            FileBitRate = NormalizeOptional(source.FileBitRate),
            Quality = ParseEnum<DiscQuality>(source.Quality),
            NotesMarkdown = source.NotesMarkdown,
            LastModified = lastModifiedUtc
        };
        NormalizeAudioFormatMetadata(disc);
        return disc;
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
        target.FiledUnder = ResolveDiscFiledUnder(source);
        target.Media = ResolveDiscMedia(source);
        target.FileFormat = ResolveDiscFileFormat(source);
        target.FileSampleRate = NormalizeOptional(source.FileSampleRate);
        target.FileBitDepth = NormalizeOptional(source.FileBitDepth);
        target.FileCodec = NormalizeOptional(source.FileCodec);
        target.FileBitRate = NormalizeOptional(source.FileBitRate);
        target.Quality = ParseEnum<DiscQuality>(source.Quality);
        target.NotesMarkdown = source.NotesMarkdown;
        target.LastModified = lastModifiedUtc;
        NormalizeAudioFormatMetadata(target);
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
            null,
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
            FiledUnder = ResolveDiscFiledUnder(source),
            Media = ResolveDiscMedia(source),
            FileFormat = ResolveDiscFileFormat(source),
            FileSampleRate = NormalizeOptional(source.FileSampleRate),
            FileBitDepth = NormalizeOptional(source.FileBitDepth),
            FileCodec = NormalizeOptional(source.FileCodec),
            FileBitRate = NormalizeOptional(source.FileBitRate),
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

        NormalizeAudioFormatMetadata(disc);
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

    private static DiscFileFormat ParseDiscFileFormat(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? DiscFileFormat.Unknown
            : EnumDisplay.ToDiscFileFormat(value);
    }

    private static DiscFileFormat ResolveDiscFileFormat(MusicLibraryBackupDisc source)
    {
        if (!string.IsNullOrWhiteSpace(source.FileFormat))
        {
            return ParseDiscFileFormat(source.FileFormat);
        }

        return string.IsNullOrWhiteSpace(source.Media) && SuggestsLosslessFile(source)
            ? DiscFileFormat.Lossless
            : DiscFileFormat.Unknown;
    }

    private static TrackGenre ParseTrackGenre(MusicLibraryBackupTrack source)
    {
        var genre = EnumDisplay.ToTrackGenre(source.Genre);
        return MusicLibraryBackupGenreRules.IsLegacySoundsOtherBackupRow(genre, source)
            ? TrackGenre.SoundsOther
            : genre;
    }

    private static string? NormalizeOptional(string? value)
    {
        var trimmedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmedValue) ? null : trimmedValue;
    }

    private static string? ResolveDiscFiledUnder(MusicLibraryBackupDisc source)
    {
        return NormalizeOptional(source.FiledUnder)
            ?? source.Tracks
                .Select(track => NormalizeOptional(track.FiledUnder))
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
    }

    private static DiscMedia ResolveDiscMedia(MusicLibraryBackupDisc source)
    {
        if (!string.IsNullOrWhiteSpace(source.Media))
        {
            return EnumDisplay.ToDiscMedia(source.Media);
        }

        return SuggestsLosslessFile(source)
            ? DiscMedia.File
            : DiscMedia.CD;
    }

    private static bool SuggestsLosslessFile(MusicLibraryBackupDisc source)
    {
        return SuggestsLosslessFile(source.NotesMarkdown)
            || source.Tracks.Any(track => SuggestsLosslessFile(track.NotesMarkdown));
    }

    private static bool SuggestsLosslessFile(string? value)
    {
        return value?.Contains("download", StringComparison.OrdinalIgnoreCase) == true
            || value?.Contains("FLAC", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static string? BackupFileFormat(Disc disc)
    {
        return DiscMediaMetadataRules.SupportsAudioFormatMetadata(disc.Media)
            && disc.FileFormat != DiscFileFormat.Unknown
            ? disc.FileFormat.ToString()
            : null;
    }

    private static string? BackupFileSampleRate(Disc disc)
    {
        return DiscMediaMetadataRules.SupportsAudioFormatMetadata(disc.Media)
            && disc.FileFormat != DiscFileFormat.Unknown
            ? disc.FileSampleRate
            : null;
    }

    private static string? BackupFileBitDepth(Disc disc)
    {
        return DiscMediaMetadataRules.SupportsAudioFormatMetadata(disc.Media)
            && disc.FileFormat == DiscFileFormat.Lossless
            ? disc.FileBitDepth
            : null;
    }

    private static string? BackupFileCodec(Disc disc)
    {
        return DiscMediaMetadataRules.SupportsAudioFormatMetadata(disc.Media)
            && disc.FileFormat == DiscFileFormat.Lossy
            ? disc.FileCodec
            : null;
    }

    private static string? BackupFileBitRate(Disc disc)
    {
        return DiscMediaMetadataRules.SupportsAudioFormatMetadata(disc.Media)
            && disc.FileFormat == DiscFileFormat.Lossy
            ? disc.FileBitRate
            : null;
    }

    private static void NormalizeAudioFormatMetadata(Disc disc)
    {
        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(disc);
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
