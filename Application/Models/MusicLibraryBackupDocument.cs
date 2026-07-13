using System.Text.Json.Serialization;

namespace MusicLibrary.Application.Models;

public sealed record MusicLibraryBackupDocument(
    int FormatVersion,
    DateTime ExportedAtUtc,
    string ApplicationName,
    string? ApplicationVersion,
    int NextDiscIndex,
    IReadOnlyCollection<MusicLibraryBackupDisc> Discs,
    IReadOnlyCollection<MusicLibraryBackupStorageRoot>? AudioStorageRoots = null,
    IReadOnlyCollection<MusicLibraryBackupDiscLocation>? DiscFileLocations = null,
    IReadOnlyCollection<MusicLibraryBackupTrackLocation>? TrackFileLocations = null);

public sealed record MusicLibraryBackupDisc(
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
    IReadOnlyCollection<MusicLibraryBackupTrack> Tracks);

public sealed record MusicLibraryBackupTrack(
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
    DateTime? LastModifiedUtc);

public sealed record MusicLibraryBackupStorageRoot(
    string Key,
    string DisplayName,
    string RootPath,
    string Role,
    int PreferencePriority,
    bool IsEnabled);

public sealed record MusicLibraryBackupDiscLocation(
    int? CatalogDiscIndex,
    int ObservedDiscIndex,
    string RootKey,
    string RelativeFolderPath,
    string? SegmentSuffix,
    string NamingFormat,
    string Status,
    DateTime? LastSeenUtc,
    DateTime? LastVerifiedUtc);

public sealed record MusicLibraryBackupTrackLocation(
    int? CatalogDiscIndex,
    int? CatalogTrackIndex,
    int ObservedTrackIndex,
    string RootKey,
    string DiscRelativeFolderPath,
    string RelativeFilePath,
    bool IsPreferred,
    string Status,
    DateTime? LastSeenUtc,
    DateTime? LastVerifiedUtc);
