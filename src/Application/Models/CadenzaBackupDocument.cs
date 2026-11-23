using System.Text.Json.Serialization;

namespace Cadenza.Application.Models;

public sealed record CadenzaBackupDocument(
    int FormatVersion,
    DateTime ExportedAtUtc,
    string ApplicationName,
    string? ApplicationVersion,
    int NextDiscIndex,
    IReadOnlyCollection<CadenzaBackupDisc> Discs,
    IReadOnlyCollection<CadenzaBackupStorageRoot>? AudioStorageRoots = null,
    IReadOnlyCollection<CadenzaBackupDiscLocation>? DiscFileLocations = null,
    IReadOnlyCollection<CadenzaBackupAudioFileLocation>? AudioFileLocations = null);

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

public sealed record CadenzaBackupStorageRoot(
    string Key,
    string DisplayName,
    string RootPath,
    string Role,
    int PreferencePriority,
    bool IsEnabled);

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

public sealed record CadenzaBackupAudioFileLocation(
    int? PhysicalTrackIndex,
    string RootKey,
    string DiscRelativeFolderPath,
    string RelativeFilePath,
    string Status,
    DateTime? LastSeenUtc,
    DateTime? LastVerifiedUtc);
