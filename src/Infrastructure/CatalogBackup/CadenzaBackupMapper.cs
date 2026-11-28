using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Infrastructure.Backup;

// Translates between native backup records and domain aggregates, including historical metadata conventions.
internal static class CadenzaBackupMapper
{
    // Exports the disc fields and their ordered tracks using portable catalog identities.
    public static CadenzaBackupDisc ToBackupDisc(
        Disc disc,
        IReadOnlyDictionary<int, Track[]> tracksByDiscId)
    {
        tracksByDiscId.TryGetValue(disc.Id, out var tracks);

        return new CadenzaBackupDisc(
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
                .ToArray(),
            disc.PortableId);
    }

    // Rebuilds complete disc graphs, preserving portable IDs when the backup format provides them.
    public static IReadOnlyCollection<Disc> ToImportedDiscs(CadenzaBackupDocument document)
    {
        return document.Discs
            .Select(disc => ToImportedDisc(disc, preservePortableIds: document.FormatVersion >= 7))
            .ToArray();
    }

    // Creates the disc portion of an import before tracks are linked to their saved parent.
    public static Disc ToImportedDiscWithoutTracks(
        CadenzaBackupDisc source,
        DateTime lastModifiedUtc,
        Guid? portableId = null)
    {
        var disc = new Disc
        {
            PortableId = portableId ?? Guid.NewGuid(),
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

    // Normalizes legacy fields and gives the imported track its approved portable identity and revision.
    public static Track ToImportedTrack(
        CadenzaBackupTrack source,
        DateTime lastModifiedUtc,
        Guid? portableId = null)
    {
        return new Track
        {
            PortableId = portableId ?? Guid.NewGuid(),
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

    // Applies changes to the existing disc entity while preserving its persisted identity.
    public static void ApplyDiscFields(
        Disc target,
        CadenzaBackupDisc source,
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

    // Applies the approved backup revision to the tracked catalog row.
    public static void ApplyTrackFields(
        Track target,
        CadenzaBackupTrack source,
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

    // Marks SQL and backup revisions as UTC while preserving their stored clock values.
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

    // Serializes track metadata and identity under the native format's field conventions.
    public static CadenzaBackupTrack ToBackupTrack(Track track)
    {
        return new CadenzaBackupTrack(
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
            NormalizeUtc(track.LastModified),
            track.PortableId);
    }

    private static Disc ToImportedDisc(CadenzaBackupDisc source, bool preservePortableIds)
    {
        var disc = ToImportedDiscWithoutTracks(
            source, NormalizeUtc(source.LastModifiedUtc.GetValueOrDefault()),
            preservePortableIds ? source.PortableId : null);
        foreach (var track in source.Tracks)
        {
            disc.Tracks.Add(ToImportedTrack(
                track, NormalizeUtc(track.LastModifiedUtc.GetValueOrDefault()),
                preservePortableIds ? track.PortableId : null));
        }

        AssignMissingTrackIndexes(disc);
        return disc;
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

    private static DiscFileFormat ResolveDiscFileFormat(CadenzaBackupDisc source)
    {
        if (!string.IsNullOrWhiteSpace(source.FileFormat))
        {
            return ParseDiscFileFormat(source.FileFormat);
        }

        return string.IsNullOrWhiteSpace(source.Media) && SuggestsLosslessFile(source)
            ? DiscFileFormat.Lossless
            : DiscFileFormat.Unknown;
    }

    private static TrackGenre ParseTrackGenre(CadenzaBackupTrack source)
    {
        var genre = EnumDisplay.ToTrackGenre(source.Genre);
        return CadenzaBackupGenreRules.IsLegacySoundsOtherBackupRow(genre, source)
            ? TrackGenre.SoundsOther
            : genre;
    }

    private static string? NormalizeOptional(string? value)
    {
        var trimmedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmedValue) ? null : trimmedValue;
    }

    private static string? ResolveDiscFiledUnder(CadenzaBackupDisc source)
    {
        return NormalizeOptional(source.FiledUnder)
            ?? source.Tracks
                .Select(track => NormalizeOptional(track.FiledUnder))
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
    }

    private static DiscMedia ResolveDiscMedia(CadenzaBackupDisc source)
    {
        if (!string.IsNullOrWhiteSpace(source.Media))
        {
            return EnumDisplay.ToDiscMedia(source.Media);
        }

        return SuggestsLosslessFile(source)
            ? DiscMedia.File
            : DiscMedia.CD;
    }

    private static bool SuggestsLosslessFile(CadenzaBackupDisc source)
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
