namespace Cadenza.Application.Models;

// Collects saved catalog values used to suggest editor completions without opening a draft.
public sealed record EditorLookupModel(
    IReadOnlyCollection<string> Composers,
    IReadOnlyCollection<string> Conductors,
    IReadOnlyCollection<string> Orchestras,
    IReadOnlyCollection<string> Performers,
    IReadOnlyCollection<string> Labels);
