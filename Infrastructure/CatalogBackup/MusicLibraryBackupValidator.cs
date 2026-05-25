using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Infrastructure.Backup;

internal static class MusicLibraryBackupValidator
{
    public static void ValidateDocument(
        MusicLibraryBackupDocument document,
        int currentFormatVersion,
        bool validateReplacementRows)
    {
        if (document.FormatVersion < 3 || document.FormatVersion > currentFormatVersion)
        {
            throw new InvalidDataException(
                $"Unsupported Music Library backup format version {document.FormatVersion}.");
        }

        if (document.NextDiscIndex < 1)
        {
            throw new InvalidDataException("The backup has an invalid next disc index.");
        }

        if (document.Discs is null)
        {
            throw new InvalidDataException("The backup does not contain a disc collection.");
        }

        if (validateReplacementRows)
        {
            ValidateReplacementRows(document.Discs, allowLegacySoundsOtherBackupRows: true);
        }
    }

    public static void ValidateImportedDiscs(IReadOnlyCollection<Disc> discs)
    {
        var validationRows = discs
            .Select(disc => new MusicLibraryBackupDisc(
                disc.DiscIndex,
                disc.Title,
                disc.Label,
                disc.FiledUnder,
                disc.Media.ToString(),
                disc.Media == DiscMedia.File ? disc.FileFormat.ToString() : null,
                disc.FileSampleRate,
                disc.FileBitDepth,
                disc.FileCodec,
                disc.FileBitRate,
                disc.Quality.ToString(),
                disc.NotesMarkdown,
                null,
                disc.Tracks
                    .Select(track => new MusicLibraryBackupTrack(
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
                        null))
                    .ToArray()))
            .ToArray();

        ValidateReplacementRows(validationRows, allowLegacySoundsOtherBackupRows: false);
    }

    public static void ValidateIncrementalImportPlan(IncrementalImportPlan plan)
    {
        var discIndexes = new HashSet<int>();

        foreach (var disc in plan.AddedDiscs.Select(item => item.Source)
                     .Concat(plan.UpdatedDiscs.Select(item => item.Source)))
        {
            if (!discIndexes.Add(disc.DiscIndex))
            {
                throw new InvalidDataException($"The backup contains duplicate import disc index {disc.DiscIndex}.");
            }

            ValidateDiscMetadata(disc);
        }

        var trackIndexesByDisc = new Dictionary<int, HashSet<int>>();
        foreach (var track in plan.AddedTracks.Concat(plan.UpdatedTracks.Select(update => update.ToImport())))
        {
            var trackIndexes = GetTrackIndexSet(trackIndexesByDisc, track.SourceDisc.DiscIndex);
            ValidateTrack(
                track.SourceTrack,
                track.SourceDisc.DiscIndex,
                trackIndexes,
                requireTrackIndex: true,
                allowLegacySoundsOtherBackupRows: true);
        }
    }

    private static void ValidateReplacementRows(
        IReadOnlyCollection<MusicLibraryBackupDisc> discs,
        bool allowLegacySoundsOtherBackupRows)
    {
        var discIndexes = new HashSet<int>();

        foreach (var disc in discs)
        {
            ValidateDisc(
                disc,
                discIndexes,
                requireTrackIndex: false,
                allowLegacySoundsOtherBackupRows: allowLegacySoundsOtherBackupRows);
        }
    }

    private static void ValidateDisc(
        MusicLibraryBackupDisc disc,
        HashSet<int> discIndexes,
        bool requireTrackIndex,
        bool allowLegacySoundsOtherBackupRows)
    {
        if (disc.DiscIndex < 1)
        {
            throw new InvalidDataException("The backup contains a disc with an invalid disc index.");
        }

        if (!discIndexes.Add(disc.DiscIndex))
        {
            throw new InvalidDataException($"The backup contains duplicate disc index {disc.DiscIndex}.");
        }

        ValidateDiscMetadata(disc);

        if (disc.Tracks is null || disc.Tracks.Count == 0)
        {
            throw new InvalidDataException($"The backup contains disc {disc.DiscIndex} without tracks.");
        }

        var trackIndexes = new HashSet<int>();
        foreach (var track in disc.Tracks)
        {
            ValidateTrack(
                track,
                disc.DiscIndex,
                trackIndexes,
                requireTrackIndex,
                allowLegacySoundsOtherBackupRows);
        }
    }

    private static void ValidateDiscMetadata(MusicLibraryBackupDisc disc)
    {
        ValidateRequiredString(disc.Title, "disc title", MusicLibraryFieldRules.DiscTitleMaxLength);
        ValidatePresentString(disc.Label, "disc label", MusicLibraryFieldRules.DiscLabelMaxLength);
        ValidateStringLength(disc.FiledUnder, "disc filed under", MusicLibraryFieldRules.DiscFiledUnderMaxLength);
        var media = ValidateDiscMedia(disc.Media);
        var fileFormat = ValidateDiscFileFormat(disc.FileFormat, media);
        ValidateDiscFileMetadata(disc, media, fileFormat);
        ValidateEnum<DiscQuality>(disc.Quality, "disc quality");

        if (disc.NotesMarkdown is null)
        {
            throw new InvalidDataException("The backup contains a disc with missing notes.");
        }
    }

    private static void ValidateTrack(
        MusicLibraryBackupTrack track,
        int discIndex,
        HashSet<int> trackIndexes,
        bool requireTrackIndex,
        bool allowLegacySoundsOtherBackupRows)
    {
        if (requireTrackIndex && track.TrackIndex < 1)
        {
            throw new InvalidDataException(
                $"The backup contains a track on disc {discIndex} without a valid track index.");
        }

        if (track.TrackIndex > 0 && !trackIndexes.Add(track.TrackIndex))
        {
            throw new InvalidDataException(
                $"The backup contains duplicate track index {track.TrackIndex} on disc {discIndex}.");
        }

        ValidateTrackFields(track, discIndex, allowLegacySoundsOtherBackupRows);
    }

    private static void ValidateTrackFields(
        MusicLibraryBackupTrack track,
        int discIndex,
        bool allowLegacySoundsOtherBackupRows)
    {
        var genre = ValidateTrackGenre(track.Genre, $"genre for disc {discIndex}");

        if (genre == TrackGenre.Unknown)
        {
            throw new InvalidDataException($"The backup contains an empty genre for disc {discIndex}.");
        }

        if (genre == TrackGenre.Other && !CanReadLegacySoundsOtherBackupRow(track, allowLegacySoundsOtherBackupRows))
        {
            throw new InvalidDataException($"The backup contains an invalid genre for disc {discIndex}.");
        }

        ValidatePresentString(track.Composer, $"composer for disc {discIndex}", MusicLibraryFieldRules.TrackComposerMaxLength);
        ValidateStringLength(track.Opus, $"opus for disc {discIndex}", MusicLibraryFieldRules.TrackOpusMaxLength);
        ValidateRequiredString(track.Title, $"track title for disc {discIndex}", MusicLibraryFieldRules.TrackTitleMaxLength);
        ValidateStringLength(track.Conductor, $"conductor for disc {discIndex}", MusicLibraryFieldRules.TrackConductorMaxLength);
        ValidateStringLength(track.Orchestra, $"orchestra for disc {discIndex}", MusicLibraryFieldRules.TrackOrchestraMaxLength);
        ValidateStringLength(track.FiledUnder, $"legacy track filed under for disc {discIndex}", MusicLibraryFieldRules.DiscFiledUnderMaxLength);
        ValidateStringLength(track.PerformedBy, $"performed by for disc {discIndex}", MusicLibraryFieldRules.TrackPerformedByMaxLength);

        if (!CanOmitComposerOrPerformer(genre, track, allowLegacySoundsOtherBackupRows)
            && string.IsNullOrWhiteSpace(track.Composer)
            && string.IsNullOrWhiteSpace(track.PerformedBy))
        {
            throw new InvalidDataException(
                $"The backup contains a track on disc {discIndex} without composer or performed by.");
        }

        if (track.NotesMarkdown is null)
        {
            throw new InvalidDataException($"The backup contains a track on disc {discIndex} with missing notes.");
        }
    }

    private static HashSet<int> GetTrackIndexSet(
        Dictionary<int, HashSet<int>> trackIndexesByDisc,
        int discIndex)
    {
        if (!trackIndexesByDisc.TryGetValue(discIndex, out var trackIndexes))
        {
            trackIndexes = [];
            trackIndexesByDisc.Add(discIndex, trackIndexes);
        }

        return trackIndexes;
    }

    private static void ValidateRequiredString(string? value, string fieldName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException($"The backup contains an empty {fieldName}.");
        }

        ValidateStringLength(value, fieldName, maxLength);
    }

    private static void ValidateStringLength(string? value, string fieldName, int maxLength)
    {
        if (value?.Length > maxLength)
        {
            throw new InvalidDataException(
                $"The backup contains a {fieldName} longer than {maxLength} characters.");
        }
    }

    private static void ValidatePresentString(string? value, string fieldName, int maxLength)
    {
        if (value is null)
        {
            throw new InvalidDataException($"The backup contains a missing {fieldName}.");
        }

        ValidateStringLength(value, fieldName, maxLength);
    }

    private static TEnum ValidateEnum<TEnum>(string? value, string fieldName)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value)
            || !Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsedValue)
            || !Enum.IsDefined(parsedValue))
        {
            throw new InvalidDataException($"The backup contains an invalid {fieldName} value.");
        }

        return parsedValue;
    }

    private static TrackGenre ValidateTrackGenre(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !EnumDisplay.TryParseTrackGenre(value, out var parsedValue)
            || !Enum.IsDefined(parsedValue))
        {
            throw new InvalidDataException($"The backup contains an invalid {fieldName} value.");
        }

        return parsedValue;
    }

    private static DiscMedia ValidateDiscMedia(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DiscMedia.CD;
        }

        try
        {
            var media = EnumDisplay.ToDiscMedia(value);

            if (media != DiscMedia.Unknown && Enum.IsDefined(media))
            {
                return media;
            }
        }
        catch
        {
        }

        throw new InvalidDataException("The backup contains an invalid disc media value.");
    }

    private static DiscFileFormat ValidateDiscFileFormat(string? value, DiscMedia media)
    {
        if (media != DiscMedia.File)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidDataException("The backup contains file format data for a non-file disc.");
            }

            return DiscFileFormat.Unknown;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException("The backup contains a file disc without a file format.");
        }

        if (!Enum.TryParse<DiscFileFormat>(value, ignoreCase: true, out var parsedValue)
            || !Enum.IsDefined(parsedValue)
            || parsedValue == DiscFileFormat.Unknown)
        {
            throw new InvalidDataException("The backup contains an invalid disc file format value.");
        }

        return parsedValue;
    }

    private static void ValidateDiscFileMetadata(
        MusicLibraryBackupDisc disc,
        DiscMedia media,
        DiscFileFormat fileFormat)
    {
        ValidateStringLength(disc.FileSampleRate, "disc file sample rate", MusicLibraryFieldRules.DiscFileMetadataMaxLength);
        ValidateStringLength(disc.FileBitDepth, "disc file bit depth", MusicLibraryFieldRules.DiscFileMetadataMaxLength);
        ValidateStringLength(disc.FileCodec, "disc file codec", MusicLibraryFieldRules.DiscFileMetadataMaxLength);
        ValidateStringLength(disc.FileBitRate, "disc file bit rate", MusicLibraryFieldRules.DiscFileMetadataMaxLength);

        if (media != DiscMedia.File)
        {
            if (!string.IsNullOrWhiteSpace(disc.FileSampleRate)
                || !string.IsNullOrWhiteSpace(disc.FileBitDepth)
                || !string.IsNullOrWhiteSpace(disc.FileCodec)
                || !string.IsNullOrWhiteSpace(disc.FileBitRate))
            {
                throw new InvalidDataException("The backup contains file audio data for a non-file disc.");
            }

            return;
        }

        if (!MusicLibraryFieldRules.IsAllowedFileSampleRate(disc.FileSampleRate))
        {
            throw new InvalidDataException("The backup contains an invalid disc file sample rate.");
        }

        if (fileFormat == DiscFileFormat.Lossless
            && !MusicLibraryFieldRules.IsAllowedFileBitDepth(disc.FileBitDepth))
        {
            throw new InvalidDataException("The backup contains an invalid disc file bit depth.");
        }

        if (fileFormat == DiscFileFormat.Lossy
            && (!MusicLibraryFieldRules.IsAllowedFileCodec(disc.FileCodec)
                || !MusicLibraryFieldRules.IsAllowedFileBitRate(disc.FileBitRate)))
        {
            throw new InvalidDataException("The backup contains invalid lossy disc file metadata.");
        }
    }

    private static bool CanOmitComposerOrPerformer(
        TrackGenre genre,
        MusicLibraryBackupTrack track,
        bool allowLegacySoundsOtherBackupRows)
    {
        return MusicLibraryFieldRules.CanOmitComposerOrPerformer(genre)
            || (allowLegacySoundsOtherBackupRows
                && MusicLibraryBackupGenreRules.IsLegacySoundsOtherBackupRow(genre, track));
    }

    private static bool CanReadLegacySoundsOtherBackupRow(
        MusicLibraryBackupTrack track,
        bool allowLegacySoundsOtherBackupRows)
    {
        return allowLegacySoundsOtherBackupRows
            && MusicLibraryBackupGenreRules.IsLegacySoundsOtherBackupRow(TrackGenre.Other, track);
    }
}
