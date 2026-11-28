using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cadenza.Application.Models;

// Defines the versioned native backup payload from which replacement can reconstruct the catalog.
public sealed record CadenzaBackupDocument(
    int FormatVersion,
    DateTime ExportedAtUtc,
    string ApplicationName,
    string? ApplicationVersion,
    int NextDiscIndex,
    IReadOnlyCollection<CadenzaBackupDisc> Discs,
    IReadOnlyCollection<CadenzaBackupStorageRoot>? AudioStorageRoots = null,
    IReadOnlyCollection<CadenzaBackupDiscLocation>? DiscFileLocations = null,
    IReadOnlyCollection<CadenzaBackupAudioFileLocation>? AudioFileLocations = null,
    IReadOnlyCollection<CadenzaBackupGenre>? Genres = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    JsonElement? GenrePresentation = null);

// Preserves the definition of a genre even when no backup track currently refers to it.
public sealed record CadenzaBackupGenre(
    string Key,
    string Name,
    string Type,
    string CreditPolicy,
    bool IsRetired);

// Carries disc metadata and portable identity with its backup tracks, independently of SQL primary keys.
public sealed record CadenzaBackupDisc(
    int DiscIndex,
    string Title,
    string Label,
    string? FiledUnder,
    string? Media,
    string? FileFormat,
    string? FileSampleRate,
    string? FileBitDepth,
    string? FileCodec,
    string? FileBitRate,
    string Quality,
    string NotesMarkdown,
    DateTime? LastModifiedUtc,
    IReadOnlyCollection<CadenzaBackupTrack> Tracks,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Guid? PortableId = null);

// Carries a catalog track and its portable identity while accepting legacy track-level filing data.
public sealed record CadenzaBackupTrack(
    int TrackIndex,
    string Genre,
    string Composer,
    string? Opus,
    string Title,
    string? Conductor,
    string? Orchestra,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? FiledUnder,
    string? PerformedBy,
    string NotesMarkdown,
    DateTime? LastModifiedUtc,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Guid? PortableId = null);

// Preserves a stable root binding and active state so a restore can reconstruct retained filepath evidence.
public sealed record CadenzaBackupStorageRoot(
    string Key,
    string DisplayName,
    string RootPath,
    string Role,
    int PreferencePriority,
    bool IsEnabled,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? GenreKey = null);

// Represents a saved folder observation using backup catalog numbers and a stable root key.
public sealed record CadenzaBackupDiscLocation(
    int? CatalogDiscIndex,
    int ObservedDiscIndex,
    string RootKey,
    string RelativeFolderPath,
    string? SegmentSuffix,
    string NamingFormat,
    string Status,
    DateTime? LastSeenUtc,
    DateTime? LastVerifiedUtc);

// Preserves physical file observations independently of catalog track identity.
public sealed record CadenzaBackupAudioFileLocation(
    int? PhysicalTrackIndex,
    string RootKey,
    string DiscRelativeFolderPath,
    string RelativeFilePath,
    string Status,
    DateTime? LastSeenUtc,
    DateTime? LastVerifiedUtc);
