namespace MusicLibrary.Application.Models;

public sealed record LibraryViewRow(
    int DiscId,
    int? TrackId,
    int DiscIndex,
    string DiscTitle,
    string Category,
    string? Subcategory,
    string Title,
    string? Opus,
    string? Conductor,
    string? Orchestra,
    string? PerformedBy,
    string Genre);
