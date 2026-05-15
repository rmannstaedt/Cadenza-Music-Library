namespace MusicLibrary.Application.Models;

public sealed record EditorLookupModel(
    IReadOnlyCollection<string> Composers,
    IReadOnlyCollection<string> Conductors,
    IReadOnlyCollection<string> Orchestras,
    IReadOnlyCollection<string> Performers,
    IReadOnlyCollection<string> Labels);
