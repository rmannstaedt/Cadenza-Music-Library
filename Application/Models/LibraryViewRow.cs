using System.Text;

namespace MusicLibrary.Application.Models;

public sealed record LibraryViewRow(
    int DiscId,
    int? TrackId,
    int DiscIndex,
    string DiscTitle,
    string Category,
    string? Subcategory,
    string Title,
    string? Opus,
    string? Conductor,
    string? Orchestra,
    string? PerformedBy,
    string Genre)
{
    public string TitleSortKey => CreateNaturalSortKey(Title, ignoreWhitespace: false);

    public string OpusSortKey => CreateNaturalSortKey(Opus, ignoreWhitespace: true);

    private static string CreateNaturalSortKey(string? value, bool ignoreWhitespace)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var normalizedValue = ignoreWhitespace
            ? new string(value.Where(character => !char.IsWhiteSpace(character)).ToArray())
            : value;
        normalizedValue = normalizedValue.ToUpperInvariant();
        var key = new StringBuilder(normalizedValue.Length * 2);
        var index = 0;

        while (index < normalizedValue.Length)
        {
            if (char.IsDigit(normalizedValue[index]))
            {
                index = AppendNumericToken(normalizedValue, index, key);
            }
            else
            {
                index = AppendTextToken(normalizedValue, index, key);
            }
        }

        return key.ToString();
    }

    private static int AppendNumericToken(string value, int startIndex, StringBuilder key)
    {
        var endIndex = startIndex;

        while (endIndex < value.Length && char.IsDigit(value[endIndex]))
        {
            endIndex++;
        }

        var number = value[startIndex..endIndex].TrimStart('0');

        if (number.Length == 0)
        {
            number = "0";
        }

        key.Append('\u0002');
        key.Append(number.Length.ToString("D4"));
        key.Append('\u001F');
        key.Append(number);
        key.Append('\u001F');
        return endIndex;
    }

    private static int AppendTextToken(string value, int startIndex, StringBuilder key)
    {
        var endIndex = startIndex;

        while (endIndex < value.Length && !char.IsDigit(value[endIndex]))
        {
            endIndex++;
        }

        key.Append('\u0001');
        key.Append(value[startIndex..endIndex]);
        key.Append('\u001F');
        return endIndex;
    }
}
