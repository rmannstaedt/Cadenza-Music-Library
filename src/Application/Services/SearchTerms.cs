namespace Cadenza.Application.Services;

// Shares catalog search tokenization and the all-terms matching rule across query paths.
public static class SearchTerms
{
    // Extracts runs of letters and digits so punctuation can separate search terms.
    public static IReadOnlyCollection<string> Parse(string? searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return Array.Empty<string>();
        }

        var terms = new List<string>();
        var startIndex = -1;

        for (var index = 0; index < searchText.Length; index++)
        {
            if (char.IsLetterOrDigit(searchText[index]))
            {
                if (startIndex < 0)
                {
                    startIndex = index;
                }

                continue;
            }

            AddTerm(searchText, terms, startIndex, index);
            startIndex = -1;
        }

        AddTerm(searchText, terms, startIndex, searchText.Length);
        return terms;
    }

    // Requires each term to match at least one searchable field, allowing different fields to satisfy different terms.
    public static bool MatchesAllTerms(
        IEnumerable<string?> searchableValues,
        IReadOnlyCollection<string> terms)
    {
        if (terms.Count == 0)
        {
            return true;
        }

        var values = searchableValues
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .ToArray();

        return terms.All(term => values.Any(value =>
            value.Contains(term, StringComparison.CurrentCultureIgnoreCase)));
    }

    private static void AddTerm(string searchText, ICollection<string> terms, int startIndex, int endIndex)
    {
        if (startIndex < 0)
        {
            return;
        }

        terms.Add(searchText[startIndex..endIndex]);
    }
}
