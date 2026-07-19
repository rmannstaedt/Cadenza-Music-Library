using System.Windows;

namespace MusicLibrary;

internal static class TypographyResources
{
    private const string RuntimeDictionaryMarker = "MusicLibrary.Typography.RuntimeDictionary";
    private const string OffsetMarker = "MusicLibrary.Typography.Offset";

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
        var current = resources.MergedDictionaries
            .FirstOrDefault(dictionary => dictionary.Contains(RuntimeDictionaryMarker));
        if (current?[OffsetMarker] is int currentOffset && currentOffset == offset)
        {
            return;
        }

        var replacement = new ResourceDictionary
        {
            [RuntimeDictionaryMarker] = true,
            [OffsetMarker] = offset
        };
        foreach (var size in DefaultSizes)
        {
            replacement[size.Key] = size.Value + offset;
        }

        replacement["LibraryGridRowHeight"] = 20d + offset;

        if (current is null)
        {
            resources.MergedDictionaries.Add(replacement);
            return;
        }

        // A remove/insert pair publishes two collection changes. WPF does not
        // reliably invalidate existing DynamicResource consumers when a merged
        // dictionary is replaced through the collection indexer.
        var index = resources.MergedDictionaries.IndexOf(current);
        resources.MergedDictionaries.RemoveAt(index);
        resources.MergedDictionaries.Insert(index, replacement);
    }
}
