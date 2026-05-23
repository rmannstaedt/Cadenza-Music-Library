using System.IO;
using System.Text;
using Microsoft.VisualBasic.FileIO;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Infrastructure.Import;

public sealed class CsvMusicImportService : IMusicImportService
{
    private static readonly Encoding SourceEncoding = CreateSourceEncoding();

    public Task<IReadOnlyCollection<Disc>> ImportAsync(string csvPath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(csvPath))
        {
            throw new FileNotFoundException("The selected CSV source file could not be found.", csvPath);
        }

        var discsByKey = new Dictionary<int, Disc>();

        using var parser = new TextFieldParser(csvPath, SourceEncoding);
        parser.SetDelimiters(";");
        parser.HasFieldsEnclosedInQuotes = true;
        parser.TrimWhiteSpace = false;

        if (parser.EndOfData)
        {
            return Task.FromResult<IReadOnlyCollection<Disc>>(Array.Empty<Disc>());
        }

        var header = parser.ReadFields() ?? Array.Empty<string>();
        var headerLookup = BuildHeaderLookup(header);

        while (!parser.EndOfData)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var fields = parser.ReadFields();

            if (fields is null || fields.Length == 0)
            {
                continue;
            }

            var record = MapRecord(fields, headerLookup);

            if (record.CdKey <= 0 || string.IsNullOrWhiteSpace(record.CdTitle) || string.IsNullOrWhiteSpace(record.Title))
            {
                continue;
            }

            if (!discsByKey.TryGetValue(record.CdKey, out var disc))
            {
                disc = new Disc
                {
                    DiscIndex = record.CdKey,
                    Title = record.CdTitle,
                    Label = record.Label ?? string.Empty,
                    Quality = ParseDiscQuality(record.SoundQuality),
                    NotesMarkdown = record.CdNotes ?? string.Empty
                };

                discsByKey.Add(record.CdKey, disc);
            }

            disc.Tracks.Add(new Track
            {
                TrackIndex = disc.Tracks.Count + 1,
                Genre = ParseGenre(record.Genre),
                Composer = record.Composer,
                Opus = record.Opus,
                Title = record.Title,
                Conductor = record.Conductor,
                Orchestra = record.Orchestra,
                FiledUnder = record.FiledAs ?? record.Composer,
                PerformedBy = record.PerformedBy,
                NotesMarkdown = record.Notes ?? string.Empty
            });
        }

        IReadOnlyCollection<Disc> result = discsByKey.Values.ToArray();
        return Task.FromResult(result);
    }

    private static Dictionary<string, int> BuildHeaderLookup(IReadOnlyList<string> header)
    {
        var lookup = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < header.Count; index++)
        {
            lookup[header[index]] = index;
        }

        return lookup;
    }

    private static MusicLibraryCsvRecord MapRecord(IReadOnlyList<string> fields, IReadOnlyDictionary<string, int> headerLookup)
    {
        var cdTitle = GetValue(fields, headerLookup, "CDtitle");
        var title = GetValue(fields, headerLookup, "title");

        return new MusicLibraryCsvRecord
        {
            Genre = GetValue(fields, headerLookup, "genre") ?? string.Empty,
            CdKey = ParseRequiredInt(GetValue(fields, headerLookup, "CDkey"), "CDkey"),
            CdTitle = cdTitle ?? title ?? string.Empty,
            Composer = GetValue(fields, headerLookup, "composer") ?? string.Empty,
            Opus = GetValue(fields, headerLookup, "opus"),
            Title = title ?? cdTitle ?? string.Empty,
            Conductor = GetValue(fields, headerLookup, "conductor"),
            Orchestra = GetValue(fields, headerLookup, "orchestra"),
            PerformedBy = GetValue(fields, headerLookup, "artist"),
            FiledAs = GetValue(fields, headerLookup, "FiledAs"),
            SoundQuality = GetValue(fields, headerLookup, "SoundQuality"),
            Label = GetValue(fields, headerLookup, "label"),
            CdNotes = GetValue(fields, headerLookup, "CDnotes"),
            Notes = GetValue(fields, headerLookup, "notes")
        };
    }

    private static string? GetValue(IReadOnlyList<string> fields, IReadOnlyDictionary<string, int> headerLookup, string columnName)
    {
        if (!headerLookup.TryGetValue(columnName, out var index) || index >= fields.Count)
        {
            return null;
        }

        var value = fields[index].Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static int ParseRequiredInt(string? value, string columnName)
    {
        if (int.TryParse(value, out var result))
        {
            return result;
        }

        throw new FormatException($"The '{columnName}' column must contain a numeric value.");
    }

    private static TrackGenre ParseGenre(string value)
    {
        return value.Trim().ToLowerInvariant() switch
        {
            "baroque" => TrackGenre.Baroque,
            "classic" => TrackGenre.Classic,
            "classic compilations" => TrackGenre.ClassicCompilations,
            "christmas" => TrackGenre.Christmas,
            "compilations" => TrackGenre.Compilations,
            "contemporary" => TrackGenre.Contemporary,
            "ethnic" => TrackGenre.Ethnic,
            "folk" => TrackGenre.Folk,
            "chamber" => TrackGenre.Chamber,
            "gregorian" => TrackGenre.Gregorian,
            "heavy metal" => TrackGenre.HeavyMetal,
            "jazz & neo" => TrackGenre.JazzNeo,
            "jazz and neo" => TrackGenre.JazzNeo,
            "modern" => TrackGenre.Modern,
            "musical & plays" => TrackGenre.MusicalPlays,
            "musical and plays" => TrackGenre.MusicalPlays,
            "neoclassical" => TrackGenre.Neoclassical,
            "new age" => TrackGenre.NewAge,
            "opera" => TrackGenre.Opera,
            "romantic" => TrackGenre.Romantic,
            "russian" => TrackGenre.Russian,
            "singer-songwriter" => TrackGenre.SingerSongwriter,
            "singer songwriter" => TrackGenre.SingerSongwriter,
            "other" => TrackGenre.SoundsOther,
            "sounds & other" => TrackGenre.SoundsOther,
            "sounds and other" => TrackGenre.SoundsOther,
            "sounds other" => TrackGenre.SoundsOther,
            "soundsother" => TrackGenre.SoundsOther,
            "techno" => TrackGenre.Techno,
            "vocal" => TrackGenre.Vocal,
            "" => TrackGenre.Unknown,
            _ => TrackGenre.Other
        };
    }

    private static DiscQuality ParseDiscQuality(string? value)
    {
        var normalizedValue = value?
            .Trim()
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);

        if (string.IsNullOrWhiteSpace(normalizedValue))
        {
            return DiscQuality.Unknown;
        }

        return Enum.TryParse<DiscQuality>(normalizedValue, ignoreCase: true, out var quality)
            ? quality
            : DiscQuality.Unknown;
    }

    private static Encoding CreateSourceEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252);
    }
}
