namespace Cadenza.Application.Models;

// Carries the complete index rows and the version of the verified default display order, when available.
public sealed record MusicIndexRows(IReadOnlyList<LibraryViewRow> Rows, byte[]? OrderVersion);
