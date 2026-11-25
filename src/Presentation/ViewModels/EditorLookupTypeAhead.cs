using System.Globalization;

namespace Cadenza.Presentation.ViewModels;

// Filters editor lookup choices using the shared case-insensitive text matching policy.
public static class EditorLookupTypeAhead
{
    // Matches stored or formatted labels and returns distinct suggestions while retaining their underlying values.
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

    // Returns distinct matching strings for list fields with no separate stored display value.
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
