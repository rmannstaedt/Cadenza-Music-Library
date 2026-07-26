using System.Globalization;

namespace MusicLibrary.Presentation.ViewModels;

public static class EditorLookupTypeAhead
{
    public static IReadOnlyList<EditorLookupValue> FindMatches(
        IEnumerable<EditorLookupValue> lookupValues,
        string typedText)
    {
        return lookupValues
            .Where(value => string.IsNullOrWhiteSpace(typedText)
                || Contains(value.DisplayValue, typedText)
                || Contains(value.ListValue, typedText))
            .DistinctBy(value => value.DisplayValue, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public static IReadOnlyList<string> FindMatches(
        IEnumerable<string> lookupValues,
        string typedText)
    {
        return lookupValues
            .Where(value => string.IsNullOrWhiteSpace(typedText) || Contains(value, typedText))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    private static bool Contains(string value, string typedText)
    {
        return CultureInfo.CurrentCulture.CompareInfo.IndexOf(
            value,
            typedText,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    }
}
