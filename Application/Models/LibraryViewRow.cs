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
    public string OpusSortKey => CreateOpusSortKey(Opus);

    private static string CreateOpusSortKey(string? opus)
    {
        if (string.IsNullOrWhiteSpace(opus))
        {
            return string.Empty;
        }

        var normalizedOpus = new string(opus.Where(character => !char.IsWhiteSpace(character)).ToArray())
            .ToUpperInvariant();
        var numberStartIndex = FindFirstDigitIndex(normalizedOpus);

        if (numberStartIndex < 0)
        {
            return normalizedOpus;
        }

        var numberEndIndex = numberStartIndex;

        while (numberEndIndex < normalizedOpus.Length && char.IsDigit(normalizedOpus[numberEndIndex]))
        {
            numberEndIndex++;
        }

        var prefix = normalizedOpus[..numberStartIndex];
        var number = normalizedOpus[numberStartIndex..numberEndIndex].TrimStart('0');
        var suffix = normalizedOpus[numberEndIndex..];

        if (number.Length == 0)
        {
            number = "0";
        }

        return string.Join(
            "\u001F",
            prefix,
            number.Length.ToString("D4"),
            number,
            suffix,
            normalizedOpus);
    }

    private static int FindFirstDigitIndex(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (char.IsDigit(value[index]))
            {
                return index;
            }
        }

        return -1;
    }
}
