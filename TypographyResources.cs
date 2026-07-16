using System.Windows;

namespace MusicLibrary;

internal static class TypographyResources
{
    private static readonly IReadOnlyDictionary<string, double> DefaultSizes =
        new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["TextSize.Small"] = 11,
            ["TextSize.Body"] = 12,
            ["TextSize.Emphasis"] = 13,
            ["TextSize.Large"] = 16,
            ["TextSize.Heading"] = 18,
            ["TextSize.Title"] = 24
        };

    public static void Apply(ResourceDictionary resources, int offset)
    {
        foreach (var size in DefaultSizes)
        {
            resources[size.Key] = size.Value + offset;
        }

        resources["LibraryGridRowHeight"] = 20d + offset;
    }
}
