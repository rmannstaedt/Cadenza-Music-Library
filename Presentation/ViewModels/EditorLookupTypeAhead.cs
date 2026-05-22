namespace MusicLibrary.Presentation.ViewModels;

public static class EditorLookupTypeAhead
{
    public static EditorLookupValue? FindUniqueCompletion(
        IEnumerable<EditorLookupValue> lookupValues,
        string typedText)
    {
        if (string.IsNullOrWhiteSpace(typedText))
        {
            return null;
        }

        var matches = lookupValues
            .Where(value => StartsWith(value.DisplayValue, typedText)
                || StartsWith(value.ListValue, typedText))
            .DistinctBy(value => value.DisplayValue, StringComparer.CurrentCultureIgnoreCase)
            .Take(2)
            .ToArray();

        return matches.Length == 1 ? matches[0] : null;
    }

    private static bool StartsWith(string value, string prefix)
    {
        return value.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase);
    }
}
