using Cadenza.Application.Models;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Filesystem;

namespace Cadenza.Infrastructure.Backup;

// Checks native backup structure and compatible catalog values before planning or applying an import.
internal static class CadenzaBackupValidator
{
    // Runs the structural and location checks that apply to the selected native import mode.
    public static void ValidateDocument(
        CadenzaBackupDocument document,
        int currentFormatVersion,
        bool validateReplacementRows)
    {
        ValidateStructure(document, currentFormatVersion, validateLegacyIdentities: validateReplacementRows);
        ValidateAudioLocations(document);

        if (validateReplacementRows)
        {
            ValidateReplacementRows(document.Discs, allowLegacySoundsOtherBackupRows: true);
        }
    }

    // Rejects unsupported versions and inconsistent identities before the catalog payload is mapped.
    public static void ValidateStructure(
        CadenzaBackupDocument document, int currentFormatVersion, bool validateLegacyIdentities = true)
    {
        if (document.FormatVersion < 3 || document.FormatVersion > currentFormatVersion)
        {
            throw new InvalidDataException(
                $"Unsupported Cadenza backup format version {document.FormatVersion}.");
        }

        if (document.NextDiscIndex < 1)
        {
            throw new InvalidDataException("The backup has an invalid next disc index.");
        }

        if (document.Discs is null)
        {
            throw new InvalidDataException("The backup does not contain a disc collection.");
        }

        if (document.FormatVersion >= 7 || validateLegacyIdentities)
        {
            ValidateIdentities(document);
        }
        if (document.FormatVersion >= 6 && (document.AudioStorageRoots is null
            || document.DiscFileLocations is null || document.AudioFileLocations is null))
        {
            throw new InvalidDataException(
                "The backup format requires audio storage roots and filepath collections.");
        }
    }

    private static void ValidateIdentities(CadenzaBackupDocument document)
    {
        var requirePortable = document.FormatVersion >= 7;
        var discNumbers = new HashSet<int>();
        var discIds = new HashSet<Guid>();
        var trackIds = new HashSet<Guid>();
        foreach (var disc in document.Discs)
        {
            if (disc is null || disc.DiscIndex is < 1 or int.MaxValue || !discNumbers.Add(disc.DiscIndex)
                || (requirePortable && (disc.PortableId is not Guid discId || discId == Guid.Empty || !discIds.Add(discId)))
                || disc.Tracks is null || disc.Tracks.Count == 0)
            {
                throw new InvalidDataException("The backup contains a disc with a missing or duplicate identity or no tracks.");
            }

            var trackNumbers = new HashSet<int>();
            foreach (var track in disc.Tracks)
            {
                if (track is null || (track.TrackIndex > 0 && !trackNumbers.Add(track.TrackIndex))
                    || (requirePortable && (track.TrackIndex < 1 || track.PortableId is not Guid trackId
                        || trackId == Guid.Empty || !trackIds.Add(trackId))))
                {
                    throw new InvalidDataException(
                        $"The backup contains a track with a missing or duplicate identity on Disc ID {disc.DiscIndex}.");
                }
            }

            if (!requirePortable && (long)trackNumbers.DefaultIfEmpty(0).Max()
                + disc.Tracks.Count - trackNumbers.Count > int.MaxValue)
            {
                throw new InvalidDataException($"Cadenza cannot assign track numbers on Disc ID {disc.DiscIndex}.");
            }
        }
    }

    private static void ValidateAudioLocations(CadenzaBackupDocument document)
    {
        if (document.FormatVersion < 6)
        {
            return;
        }

        if (document.AudioStorageRoots is null
            || document.DiscFileLocations is null
            || document.AudioFileLocations is null)
        {
            throw new InvalidDataException(
                "The current backup format requires audio storage roots and filepath collections.");
        }

        var rootsByKey = new Dictionary<string, CadenzaBackupStorageRoot>(
            StringComparer.OrdinalIgnoreCase);
        var enabledRootPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in document.AudioStorageRoots)
        {
            if (string.IsNullOrWhiteSpace(root.Key)
                || string.IsNullOrWhiteSpace(root.DisplayName)
                || string.IsNullOrWhiteSpace(root.RootPath)
                || !AudioStorageRootBinding.TryNormalizeAbsolutePath(root.RootPath, out var normalized)
                || !rootsByKey.TryAdd(root.Key, root)
                || (root.IsEnabled && !enabledRootPaths.Add(normalized)))
            {
                throw new InvalidDataException("The backup contains an invalid or duplicate audio storage root.");
            }

            ValidateEnum<AudioStorageRootRole>(root.Role, "audio storage root role");
        }

        var discIndexes = document.Discs.Select(disc => disc.DiscIndex).ToHashSet();
        var discLocationKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var location in document.DiscFileLocations)
        {
            ValidateRelativePath(location.RelativeFolderPath, "disc folder path");

            if (!rootsByKey.ContainsKey(location.RootKey)
                || location.ObservedDiscIndex < 1
                || (location.CatalogDiscIndex.HasValue
                    && !discIndexes.Contains(location.CatalogDiscIndex.Value))
                || (location.SegmentSuffix is { Length: > 0 }
                    && (location.SegmentSuffix.Length != 1
                        || location.SegmentSuffix[0] is < 'a' or > 'z'))
                || !discLocationKeys.Add(LocationKey(location.RootKey, location.RelativeFolderPath)))
            {
                throw new InvalidDataException("The backup contains an invalid or duplicate disc filepath.");
            }

            ValidateEnum<AudioFolderNamingFormat>(location.NamingFormat, "disc filepath naming format");
            ValidateEnum<AudioLocationStatus>(location.Status, "disc filepath status");
        }

        var audioFileLocationKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var location in document.AudioFileLocations)
        {
            ValidateRelativePath(location.DiscRelativeFolderPath, "audio-file disc folder path");
            ValidateRelativePath(location.RelativeFilePath, "audio filepath");
            var discLocationKey = LocationKey(location.RootKey, location.DiscRelativeFolderPath);
            var audioFileLocationKey = LocationKey(discLocationKey, location.RelativeFilePath);

            if (!rootsByKey.ContainsKey(location.RootKey)
                || !discLocationKeys.Contains(discLocationKey)
                || location.PhysicalTrackIndex is < 1
                || !audioFileLocationKeys.Add(audioFileLocationKey))
            {
                throw new InvalidDataException("The backup contains an invalid or duplicate audio filepath.");
            }

            ValidateEnum<AudioLocationStatus>(location.Status, "audio filepath status");
        }
    }

    private static void ValidateRelativePath(string? path, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(path)
            || Path.IsPathRooted(path)
            || path.Split(
                    [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                    StringSplitOptions.RemoveEmptyEntries)
                .Any(component => component is "." or ".."))
        {
            throw new InvalidDataException($"The backup contains an invalid {fieldName}.");
        }
    }

    private static string LocationKey(string first, string second) => $"{first}\0{AudioPathKey.Create(second)}";

    // Checks imported domain graphs against native replacement field and identity constraints.
    public static void ValidateImportedDiscs(IReadOnlyCollection<Disc> discs)
    {
        var validationRows = discs
            .Select(disc => new CadenzaBackupDisc(
                disc.DiscIndex,
                disc.Title,
                disc.Label,
                disc.FiledUnder,
                disc.Media.ToString(),
                DiscMediaMetadataRules.SupportsAudioFormatMetadata(disc.Media)
                    && disc.FileFormat != DiscFileFormat.Unknown
                        ? disc.FileFormat.ToString()
                        : null,
                disc.FileSampleRate,
                disc.FileBitDepth,
                disc.FileCodec,
                disc.FileBitRate,
                disc.Quality.ToString(),
                disc.NotesMarkdown,
                null,
                disc.Tracks
                    .Select(track => new CadenzaBackupTrack(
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

    // Checks the proposed mutation set for duplicates and invalid data before it can be presented or applied.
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
                allowLegacySoundsOtherBackupRows: true,
                acceptsManagedGenres: plan.Document.FormatVersion >= 8);
        }
    }

    private static void ValidateReplacementRows(
        IReadOnlyCollection<CadenzaBackupDisc> discs,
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
        CadenzaBackupDisc disc,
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

    private static void ValidateDiscMetadata(CadenzaBackupDisc disc)
    {
        ValidateRequiredString(disc.Title, "disc title", CadenzaFieldRules.DiscTitleMaxLength);
        ValidatePresentString(disc.Label, "disc label", CadenzaFieldRules.DiscLabelMaxLength);
        ValidateStringLength(disc.FiledUnder, "disc filed under", CadenzaFieldRules.DiscFiledUnderMaxLength);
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
        CadenzaBackupTrack track,
        int discIndex,
        HashSet<int> trackIndexes,
        bool requireTrackIndex,
        bool allowLegacySoundsOtherBackupRows,
        bool acceptsManagedGenres = false)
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

        ValidateTrackFields(track, discIndex, allowLegacySoundsOtherBackupRows, acceptsManagedGenres);
    }

    private static void ValidateTrackFields(
        CadenzaBackupTrack track,
        int discIndex,
        bool allowLegacySoundsOtherBackupRows,
        bool acceptsManagedGenres)
    {
        if (acceptsManagedGenres)
        {
            ValidateStringLength(track.Genre, $"genre for disc {discIndex}", 64);
        }
        else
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

            // Legacy files treated missing credits as invalid outside the original Sounds & Other exception.
            if (genre != TrackGenre.SoundsOther
                && !(allowLegacySoundsOtherBackupRows && CadenzaBackupGenreRules.IsLegacySoundsOtherBackupRow(genre, track))
                && string.IsNullOrWhiteSpace(track.Composer) && string.IsNullOrWhiteSpace(track.PerformedBy))
            {
                throw new InvalidDataException(
                    $"The backup contains a track on disc {discIndex} without composer or performed by.");
            }
        }

        ValidatePresentString(track.Composer, $"composer for disc {discIndex}", CadenzaFieldRules.TrackComposerMaxLength);
        ValidateStringLength(track.Opus, $"opus for disc {discIndex}", CadenzaFieldRules.TrackOpusMaxLength);
        ValidateRequiredString(track.Title, $"track title for disc {discIndex}", CadenzaFieldRules.TrackTitleMaxLength);
        ValidateStringLength(track.Conductor, $"conductor for disc {discIndex}", CadenzaFieldRules.TrackConductorMaxLength);
        ValidateStringLength(track.Orchestra, $"orchestra for disc {discIndex}", CadenzaFieldRules.TrackOrchestraMaxLength);
        ValidateStringLength(track.FiledUnder, $"legacy track filed under for disc {discIndex}", CadenzaFieldRules.DiscFiledUnderMaxLength);
        ValidateStringLength(track.PerformedBy, $"performed by for disc {discIndex}", CadenzaFieldRules.TrackPerformedByMaxLength);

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
            || !EnumDisplay.TryParseTrackGenre(value, out var parsedValue))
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
        if (!DiscMediaMetadataRules.SupportsAudioFormatMetadata(media))
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidDataException("The backup contains file format data for a non-file disc.");
            }

            return DiscFileFormat.Unknown;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            return DiscFileFormat.Unknown;
        }

        if (!Enum.TryParse<DiscFileFormat>(value, ignoreCase: true, out var parsedValue)
            || !Enum.IsDefined(parsedValue))
        {
            throw new InvalidDataException("The backup contains an invalid disc file format value.");
        }

        return parsedValue;
    }

    private static void ValidateDiscFileMetadata(
        CadenzaBackupDisc disc,
        DiscMedia media,
        DiscFileFormat fileFormat)
    {
        ValidateStringLength(disc.FileSampleRate, "disc file sample rate", CadenzaFieldRules.DiscFileMetadataMaxLength);
        ValidateStringLength(disc.FileBitDepth, "disc file bit depth", CadenzaFieldRules.DiscFileMetadataMaxLength);
        ValidateStringLength(disc.FileCodec, "disc file codec", CadenzaFieldRules.DiscFileMetadataMaxLength);
        ValidateStringLength(disc.FileBitRate, "disc file bit rate", CadenzaFieldRules.DiscFileMetadataMaxLength);

        if (!DiscMediaMetadataRules.SupportsAudioFormatMetadata(media))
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

        if (fileFormat == DiscFileFormat.Unknown)
        {
            return;
        }

        if (!CadenzaFieldRules.IsAllowedFileSampleRate(disc.FileSampleRate))
        {
            throw new InvalidDataException("The backup contains an invalid disc file sample rate.");
        }

        if (fileFormat == DiscFileFormat.Lossless
            && !CadenzaFieldRules.IsAllowedFileBitDepth(disc.FileBitDepth))
        {
            throw new InvalidDataException("The backup contains an invalid disc file bit depth.");
        }

        if (fileFormat == DiscFileFormat.Lossy
            && (!CadenzaFieldRules.IsAllowedFileCodec(disc.FileCodec)
                || !CadenzaFieldRules.IsAllowedFileBitRate(disc.FileBitRate)))
        {
            throw new InvalidDataException("The backup contains invalid lossy disc file metadata.");
        }
    }

    private static bool CanReadLegacySoundsOtherBackupRow(
        CadenzaBackupTrack track,
        bool allowLegacySoundsOtherBackupRows)
    {
        return allowLegacySoundsOtherBackupRows
            && CadenzaBackupGenreRules.IsLegacySoundsOtherBackupRow(TrackGenre.Other, track);
    }
}
