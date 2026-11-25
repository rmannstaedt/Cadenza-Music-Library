using System.Text.Json;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Backup;

// Carries the rebuildable catalog, safe location payload, original values, and recoverable issues to replacement.
internal sealed record NativeRestorePlan(
    IReadOnlyCollection<Disc> Discs,
    CadenzaBackupDocument Locations,
    IReadOnlyCollection<CatalogRestoreEvidence> Evidence,
    IReadOnlyCollection<CatalogRepairIssue> Issues);

// Prepares a restorable catalog while retaining recoverable metadata and filepath issues for later repair.
internal static class CadenzaNativeRestorePlanner
{
    // Separates usable restore data from evidence that must be retained outside the normal inventory.
    public static NativeRestorePlan Prepare(
        CadenzaBackupDocument document,
        IReadOnlyDictionary<string, AudioStorageRootEntity> localRoots,
        CancellationToken cancellationToken)
    {
        var evidence = new List<CatalogRestoreEvidence>();
        var issues = new List<CatalogRepairIssue>();
        var repairsByDisc = new Dictionary<int, MetadataRepairs>();
        var repairsByTrack = new Dictionary<CadenzaBackupTrack, MetadataRepairs>(ReferenceEqualityComparer.Instance);
        var sanitized = new List<CadenzaBackupDisc>(document.Discs.Count);
        foreach (var source in document.Discs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var repairs = new MetadataRepairs();
            repairsByDisc.Add(source.DiscIndex, repairs);
            var tracks = source.Tracks.Select(track =>
            {
                var trackRepairs = new MetadataRepairs();
                var updated = SanitizeTrack(track, trackRepairs);
                repairsByTrack.Add(updated, trackRepairs);
                return updated;
            }).ToArray();
            sanitized.Add(SanitizeDisc(source, tracks, repairs));
        }

        var discs = CadenzaBackupMapper.ToImportedDiscs(document with { Discs = sanitized });
        var sourceByIndex = sanitized.ToDictionary(disc => disc.DiscIndex);
        foreach (var disc in discs)
        {
            var source = sourceByIndex[disc.DiscIndex];
            var stored = CadenzaBackupMapper.ToBackupDisc(disc, new Dictionary<int, Track[]>());
            var repairs = repairsByDisc[disc.DiscIndex];
            CaptureIncompatibleAudioFields(source, stored, repairs);
            repairs.Save(disc, null, stored, evidence, issues);
            AddDiscIssues(disc, issues);
            foreach (var (track, sourceTrack) in disc.Tracks.Zip(source.Tracks))
            {
                repairsByTrack[sourceTrack].Save(disc, track, CadenzaBackupMapper.ToBackupTrack(track), evidence, issues);
                AddTrackIssues(disc, track, issues);
            }
        }

        var locations = PrepareLocations(document, localRoots, discs, evidence, issues);
        return new NativeRestorePlan(discs, locations, evidence.AsReadOnly(), issues.Distinct().ToArray());
    }

    internal static void AddTrackIssues(Disc disc, Track track, ICollection<CatalogRepairIssue> issues)
    {
        foreach (var reason in CatalogRepairRules.GetTrackProblems(track.Title, track.Genre, track.Composer, track.PerformedBy))
        {
            issues.Add(MetadataIssue(disc, track, reason));
        }
    }

    internal static void AddDiscIssues(Disc disc, ICollection<CatalogRepairIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(disc.Title))
        {
            issues.Add(MetadataIssue(disc, null, "Enter a disc title."));
        }

        if (disc.Media == DiscMedia.Unknown)
        {
            issues.Add(MetadataIssue(disc, null, "Choose a disc media type."));
        }

        if (!CadenzaFieldRules.IsAllowedFileSampleRate(disc.FileSampleRate))
        {
            issues.Add(MetadataIssue(disc, null, "Correct the file sample rate."));
        }
        if (!CadenzaFieldRules.IsAllowedFileBitDepth(disc.FileBitDepth))
        {
            issues.Add(MetadataIssue(disc, null, "Correct the file bit depth."));
        }
        if (!CadenzaFieldRules.IsAllowedFileCodec(disc.FileCodec))
        {
            issues.Add(MetadataIssue(disc, null, "Correct the file codec."));
        }
        if (!CadenzaFieldRules.IsAllowedFileBitRate(disc.FileBitRate))
        {
            issues.Add(MetadataIssue(disc, null, "Correct the file bit rate."));
        }
    }

    internal static CatalogRepairIssue MetadataIssue(Disc disc, Track? track, string reason) =>
        new(reason, disc.DiscIndex, track?.TrackIndex,
            track is null ? null : EnumDisplay.FromTrackGenre(track.Genre),
            DiscId: disc.Id == 0 ? null : disc.Id, TrackId: track is { Id: > 0 } ? track.Id : null);

    private static CadenzaBackupTrack SanitizeTrack(CadenzaBackupTrack track, MetadataRepairs repairs)
    {
        var genre = track.Genre;
        if (!EnumDisplay.TryParseTrackGenre(genre, out var parsed)
            || (!CadenzaFieldRules.IsUserSelectableTrackGenre(parsed)
                && !CadenzaBackupGenreRules.IsLegacySoundsOtherBackupRow(parsed, track)))
        {
            genre = repairs.Replace(nameof(track.Genre), genre, nameof(TrackGenre.Unknown), "Choose a genre for this track.")!;
        }

        return track with
        {
            Genre = genre,
            Composer = repairs.Fit(nameof(track.Composer), track.Composer, CadenzaFieldRules.TrackComposerMaxLength, required: true)!,
            Title = repairs.Fit(nameof(track.Title), track.Title, CadenzaFieldRules.TrackTitleMaxLength, required: true)!,
            Opus = repairs.Fit(nameof(track.Opus), track.Opus, CadenzaFieldRules.TrackOpusMaxLength),
            Conductor = repairs.Fit(nameof(track.Conductor), track.Conductor, CadenzaFieldRules.TrackConductorMaxLength),
            Orchestra = repairs.Fit(nameof(track.Orchestra), track.Orchestra, CadenzaFieldRules.TrackOrchestraMaxLength),
            PerformedBy = repairs.Fit(nameof(track.PerformedBy), track.PerformedBy, CadenzaFieldRules.TrackPerformedByMaxLength),
            NotesMarkdown = repairs.Fit(nameof(track.NotesMarkdown), track.NotesMarkdown, int.MaxValue, required: true)!
        };
    }

    private static CadenzaBackupDisc SanitizeDisc(
        CadenzaBackupDisc disc,
        IReadOnlyCollection<CadenzaBackupTrack> tracks,
        MetadataRepairs repairs)
    {
        var media = disc.Media;
        if (!string.IsNullOrWhiteSpace(media)
            && !string.Equals(media.Trim(), "blu-ray", StringComparison.OrdinalIgnoreCase)
            && !IsDefined<DiscMedia>(media))
        {
            media = repairs.Replace(nameof(disc.Media), media, nameof(DiscMedia.Unknown), "Choose a disc media type.");
        }

        var format = disc.FileFormat;
        if (!string.IsNullOrWhiteSpace(format) && !IsDefined<DiscFileFormat>(format))
        {
            format = repairs.Replace(nameof(disc.FileFormat), format, null, "Choose a supported file format.");
        }

        var filedUnder = string.IsNullOrWhiteSpace(disc.FiledUnder)
            ? tracks.Select(track => track.FiledUnder).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
            : disc.FiledUnder;
        return disc with
        {
            Media = media,
            FileFormat = format,
            Quality = IsDefined<DiscQuality>(disc.Quality)
                ? disc.Quality
                : repairs.Replace(nameof(disc.Quality), disc.Quality, nameof(DiscQuality.Unknown), "Choose a supported disc quality.")!,
            Title = repairs.Fit(nameof(disc.Title), disc.Title, CadenzaFieldRules.DiscTitleMaxLength, required: true)!,
            Label = repairs.Fit(nameof(disc.Label), disc.Label, CadenzaFieldRules.DiscLabelMaxLength, required: true)!,
            FiledUnder = repairs.Fit(nameof(disc.FiledUnder), filedUnder, CadenzaFieldRules.DiscFiledUnderMaxLength),
            FileSampleRate = repairs.Fit(nameof(disc.FileSampleRate), disc.FileSampleRate, CadenzaFieldRules.DiscFileMetadataMaxLength),
            FileBitDepth = repairs.Fit(nameof(disc.FileBitDepth), disc.FileBitDepth, CadenzaFieldRules.DiscFileMetadataMaxLength),
            FileCodec = repairs.Fit(nameof(disc.FileCodec), disc.FileCodec, CadenzaFieldRules.DiscFileMetadataMaxLength),
            FileBitRate = repairs.Fit(nameof(disc.FileBitRate), disc.FileBitRate, CadenzaFieldRules.DiscFileMetadataMaxLength),
            NotesMarkdown = repairs.Fit(nameof(disc.NotesMarkdown), disc.NotesMarkdown, int.MaxValue, required: true)!,
            Tracks = tracks
        };
    }

    private static void CaptureIncompatibleAudioFields(
        CadenzaBackupDisc supplied, CadenzaBackupDisc stored, MetadataRepairs repairs)
    {
        var fields = new[]
        {
            (nameof(supplied.FileFormat), supplied.FileFormat, stored.FileFormat),
            (nameof(supplied.FileSampleRate), supplied.FileSampleRate, stored.FileSampleRate),
            (nameof(supplied.FileBitDepth), supplied.FileBitDepth, stored.FileBitDepth),
            (nameof(supplied.FileCodec), supplied.FileCodec, stored.FileCodec),
            (nameof(supplied.FileBitRate), supplied.FileBitRate, stored.FileBitRate)
        };
        foreach (var (field, original, effective) in fields)
        {
            if (!string.IsNullOrWhiteSpace(original) && effective is null)
            {
                repairs.Replace(field, original, null, $"Review the {field} value for this disc's media and file format.");
            }
        }
    }

    private static bool IsDefined<T>(string? value) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed);

    // Resolves incoming observations against local roots and saves unsafe records as repair evidence.
    private static CadenzaBackupDocument PrepareLocations(
        CadenzaBackupDocument document,
        IReadOnlyDictionary<string, AudioStorageRootEntity> localRoots,
        IReadOnlyCollection<Disc> discs,
        ICollection<CatalogRestoreEvidence> evidence,
        ICollection<CatalogRepairIssue> issues)
    {
        if (document.FormatVersion < 6)
        {
            return document;
        }

        var catalog = discs.ToDictionary(disc => disc.DiscIndex);
        var roots = new Dictionary<string, CadenzaBackupStorageRoot>(StringComparer.OrdinalIgnoreCase);
        var rootKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var activePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in document.AudioStorageRoots!)
        {
            if (!string.IsNullOrWhiteSpace(root?.Key) && !rootKeys.Add(root.Key))
            {
                throw new InvalidDataException($"The backup contains a duplicate audio storage root key '{root.Key}'.");
            }

            var validPath = AudioStorageRootBinding.TryNormalizeAbsolutePath(root?.RootPath ?? string.Empty, out var path);
            if (root is null || string.IsNullOrWhiteSpace(root.Key) || string.IsNullOrWhiteSpace(root.DisplayName)
                || !validPath || !IsDefined<AudioStorageRootRole>(root.Role)
                || !localRoots.TryGetValue(root.Key, out var local)
                || !AudioStorageRootBinding.TryNormalizeAbsolutePath(local.RootPath, out _))
            {
                KeepLocationEvidence(CatalogRestoreEvidenceKind.StorageRoot, root, null, null, root?.Key, root?.RootPath,
                    "The backup root is invalid or has no matching SQL storage binding.", evidence, issues);
                continue;
            }

            if (root.IsEnabled && !activePaths.Add(path))
            {
                throw new InvalidDataException($"The backup contains a duplicate active audio storage root path '{path}'.");
            }

            roots.Add(root.Key, root);
        }

        var sourceFolders = document.DiscFileLocations!;
        var sourceFiles = document.AudioFileLocations!;
        var folders = new Dictionary<string, CadenzaBackupDiscLocation>(StringComparer.OrdinalIgnoreCase);
        var duplicateFolders = FindDuplicates(sourceFolders.OfType<CadenzaBackupDiscLocation>().Select(FolderKey));
        var files = new List<CadenzaBackupAudioFileLocation>();
        var duplicateFiles = FindDuplicates(sourceFiles.OfType<CadenzaBackupAudioFileLocation>().Select(FileKey));
        foreach (var folder in sourceFolders)
        {
            var disc = folder?.CatalogDiscIndex is int index ? catalog.GetValueOrDefault(index) : null;
            var key = folder is null ? null : FolderKey(folder);
            var problem = FolderProblem(folder, key, disc, roots, duplicateFolders);
            if (problem is not null)
            {
                KeepLocationEvidence(CatalogRestoreEvidenceKind.DiscFolder, folder, disc, folder?.ObservedDiscIndex,
                    folder?.RootKey, folder?.RelativeFolderPath, problem, evidence, issues);
                continue;
            }

            folders.Add(key!, folder!);
        }

        foreach (var file in sourceFiles)
        {
            var folderKey = file is null ? null : PathKey(file.RootKey, file.DiscRelativeFolderPath);
            var sourceFolder = folderKey is null ? null : folders.GetValueOrDefault(folderKey);
            var key = file is null ? null : FileKey(file);
            var problem = FileProblem(file, sourceFolder, key, duplicateFiles);
            if (problem is not null)
            {
                var disc = sourceFolder?.CatalogDiscIndex is int index ? catalog.GetValueOrDefault(index) : null;
                KeepLocationEvidence(CatalogRestoreEvidenceKind.AudioFile, file, disc, sourceFolder?.ObservedDiscIndex,
                    file?.RootKey, file?.RelativeFilePath, problem, evidence, issues);
                continue;
            }

            files.Add(file!);
        }

        return document with
        {
            AudioStorageRoots = roots.Values.ToArray(),
            DiscFileLocations = folders.Values.ToArray(),
            AudioFileLocations = files
        };
    }

    private static string? FolderProblem(
        CadenzaBackupDiscLocation? folder, string? key, Disc? disc,
        IReadOnlyDictionary<string, CadenzaBackupStorageRoot> roots, IReadOnlySet<string> duplicates)
    {
        if (folder is null)
        {
            return "A folder observation in the backup is empty.";
        }
        if (string.IsNullOrWhiteSpace(folder.RootKey) || !roots.ContainsKey(folder.RootKey))
        {
            return "The backup folder has no matching SQL storage root.";
        }
        if (key is null)
        {
            return "The backup folder path is unsafe.";
        }
        if (duplicates.Contains(key))
        {
            return "The backup contains multiple observations for this folder path.";
        }
        if (folder.ObservedDiscIndex < 1 || (folder.CatalogDiscIndex.HasValue && disc is null))
        {
            return "The backup folder has an invalid catalog Disc ID.";
        }
        if (folder.SegmentSuffix is { Length: > 0 } suffix && (suffix.Length != 1 || suffix[0] is < 'a' or > 'z'))
        {
            return "The backup folder's disc segment is invalid.";
        }
        return !IsDefined<AudioFolderNamingFormat>(folder.NamingFormat) || !IsDefined<AudioLocationStatus>(folder.Status)
            ? "The backup folder's naming format or location status is invalid." : null;
    }

    private static string? FileProblem(
        CadenzaBackupAudioFileLocation? file, CadenzaBackupDiscLocation? folder, string? key, IReadOnlySet<string> duplicates)
    {
        if (file is null)
        {
            return "A file observation in the backup is empty.";
        }
        if (folder is null)
        {
            return "The backup file has no usable disc folder.";
        }
        if (key is null)
        {
            return "The backup file path is unsafe.";
        }
        if (duplicates.Contains(key))
        {
            return "The backup contains multiple observations for this file path.";
        }
        return file.PhysicalTrackIndex is <= 0 || !IsDefined<AudioLocationStatus>(file.Status)
            ? "The backup file's track number or location status is invalid." : null;
    }

    private static HashSet<string> FindDuplicates(IEnumerable<string?> keys) =>
        keys.OfType<string>().GroupBy(key => key, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string? FolderKey(CadenzaBackupDiscLocation folder) =>
        PathKey(folder.RootKey, folder.RelativeFolderPath);

    private static string? FileKey(CadenzaBackupAudioFileLocation file) =>
        PathKey(PathKey(file.RootKey, file.DiscRelativeFolderPath), file.RelativeFilePath);

    private static string? PathKey(string? owner, string? path)
    {
        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path)
            || path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
                .Any(IsUnsafePathComponent))
        {
            return null;
        }

        return $"{owner}\0{AudioPathKey.Create(path)}";
    }

    private static bool IsUnsafePathComponent(string component)
    {
        if (component.EndsWith('.') || component.EndsWith(' ')
            || component.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return true;
        }

        var dot = component.IndexOf('.');
        var name = (dot < 0 ? component : component[..dot]).TrimEnd().ToUpperInvariant();
        return name is "CON" or "PRN" or "AUX" or "NUL"
            || (name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal)
                || name.StartsWith("LPT", StringComparison.Ordinal))
                && name[3] is (>= '1' and <= '9') or '¹' or '²' or '³');
    }

    // Preserves an original location record and the reason it was omitted from normal reconciliation.
    private static void KeepLocationEvidence<T>(
        CatalogRestoreEvidenceKind kind, T source, Disc? disc, int? observedDiscIndex, string? rootKey, string? path,
        string reason, ICollection<CatalogRestoreEvidence> evidence, ICollection<CatalogRepairIssue> issues)
    {
        evidence.Add(new CatalogRestoreEvidence
        {
            Kind = kind,
            DiscPortableId = disc?.PortableId,
            ObservedDiscIndex = observedDiscIndex,
            RootKey = rootKey,
            RelativePath = path,
            Reason = reason,
            OriginalJson = JsonSerializer.Serialize(source)
        });
        issues.Add(new CatalogRepairIssue(reason, disc?.DiscIndex ?? observedDiscIndex, RootKey: rootKey, RelativePath: path));
    }

    // Accumulates substitutions for one backup record and emits evidence that preserves the source values.
    private sealed class MetadataRepairs
    {
        private readonly Dictionary<string, (string? Value, string Reason)> fields = new();

        // Fits a field to storage constraints while retaining the original when a substitution is required.
        public string? Fit(string field, string? value, int maximumLength, bool required = false)
        {
            if (value is null && required)
            {
                return Replace(field, value, string.Empty, $"The backup did not supply {field}.");
            }

            if (value is null || value.Length <= maximumLength || value.Trim().Length <= maximumLength)
            {
                return value;
            }

            var trimmed = value.Trim();
            var length = char.IsHighSurrogate(trimmed[maximumLength - 1]) ? maximumLength - 1 : maximumLength;
            return Replace(field, value, trimmed[..length], $"Shorten {field} to {maximumLength} characters.");
        }

        // Records the original and its diagnostic when normalization substitutes a different value.
        public string? Replace(string field, string? value, string? substitute, string reason)
        {
            if (!string.Equals(value, substitute, StringComparison.Ordinal))
            {
                fields.TryAdd(field, (value, reason));
            }

            return substitute;
        }

        // Persists the field evidence with the stored replacement so later edits can supersede the saved issue.
        public void Save<T>(Disc disc, Track? track, T stored, ICollection<CatalogRestoreEvidence> evidence,
            ICollection<CatalogRepairIssue> issues)
        {
            if (fields.Count == 0)
            {
                return;
            }

            var row = JsonSerializer.SerializeToElement(stored);
            foreach (var (field, (original, reason)) in fields)
            {
                evidence.Add(new CatalogRestoreEvidence
                {
                    Kind = track is null ? CatalogRestoreEvidenceKind.DiscField : CatalogRestoreEvidenceKind.TrackField,
                    DiscPortableId = disc.PortableId,
                    TrackPortableId = track?.PortableId,
                    Field = field,
                    Reason = reason,
                    OriginalJson = JsonSerializer.Serialize(original),
                    StoredJson = row.GetProperty(field).GetRawText()
                });
                issues.Add(MetadataIssue(disc, track, reason));
            }
        }
    }
}
