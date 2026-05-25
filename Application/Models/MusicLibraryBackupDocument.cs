using System.Text.Json.Serialization;

namespace MusicLibrary.Application.Models;

public sealed record MusicLibraryBackupDocument(
    int FormatVersion,
    DateTime ExportedAtUtc,
    string ApplicationName,
    string? ApplicationVersion,
    int NextDiscIndex,
    IReadOnlyCollection<MusicLibraryBackupDisc> Discs);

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
