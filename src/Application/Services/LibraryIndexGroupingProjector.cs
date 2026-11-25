using Cadenza.Application.Models;

namespace Cadenza.Application.Services;

// Builds the headings shared by genre index views and Music index rows.
public static class LibraryIndexGroupingProjector
{
    // Uses the disc as the outer group and composer or performer as the inner heading appropriate to the view.
    public static LibraryIndexGrouping Build(
        int discIndex,
        string discTitle,
        string? composer,
        string? performedBy,
        string? genreFilter)
    {
        var subcategory = string.IsNullOrWhiteSpace(composer)
            ? (string.IsNullOrWhiteSpace(performedBy) ? null : performedBy)
            : string.IsNullOrWhiteSpace(genreFilter)
                ? composer
                : FormatComposerName(composer);

        return new LibraryIndexGrouping(
            $"{discIndex}: {discTitle}",
            subcategory);
    }

    internal static string FormatComposerName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmedValue = value.Trim();

        if (trimmedValue.Contains(',', StringComparison.Ordinal))
        {
            return trimmedValue;
        }

        var parts = trimmedValue.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return parts.Length < 2
            ? trimmedValue
            : $"{parts[^1]}, {string.Join(' ', parts.Take(parts.Length - 1))}";
    }
}
