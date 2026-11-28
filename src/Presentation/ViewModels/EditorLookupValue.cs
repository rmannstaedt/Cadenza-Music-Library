namespace Cadenza.Presentation.ViewModels;

// Keeps the text shown in a suggestion separate from the value it writes to the editor.
public sealed record EditorLookupValue(string DisplayValue, string ListValue);
