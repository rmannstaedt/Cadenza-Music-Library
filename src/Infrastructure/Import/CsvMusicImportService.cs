using System.IO;
using System.Text;
using Microsoft.VisualBasic.FileIO;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Infrastructure.Import;

// Parses the historical CSV layout and reconstructs domain disc and track graphs for import.
public sealed class CsvMusicImportService : IMusicImportService
{
    private static readonly Encoding SourceEncoding = CreateSourceEncoding();

    // Reads the source encoding and groups mapped rows by catalog number into complete disc graphs.
    public Task<IReadOnlyCollection<Disc>> ImportAsync(string csvPath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(csvPath))
        {
            throw new FileNotFoundException("The selected CSV source file could not be found.", csvPath);
        }

        var discsByKey = new Dictionary<int, Disc>();
        var discsWithExplicitMedia = new HashSet<int>();

        using var parser = new TextFieldParser(csvPath, SourceEncoding);
        parser.SetDelimiters(";");
        parser.HasFieldsEnclosedInQuotes = true;
        parser.TrimWhiteSpace = false;

        if (parser.EndOfData)
        {
            return Task.FromResult<IReadOnlyCollection<Disc>>(Array.Empty<Disc>());
        }

        var firstRow = parser.ReadFields() ?? Array.Empty<string>();
        var headerLookup = BuildHeaderLookup(firstRow);
        var hasHeader = headerLookup.ContainsKey("CDkey");
        var pendingFields = hasHeader ? null : firstRow;
        var rowNumber = 1;

        while (pendingFields is not null || !parser.EndOfData)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var fields = pendingFields;
            pendingFields = null;

            if (fields is null)
            {
                fields = parser.ReadFields();
                rowNumber++;
            }

            if (fields is null || fields.Length == 0 || IsBlankRow(fields))
            {
                continue;
            }

            var record = hasHeader
                ? MapHeaderedRecord(fields, headerLookup, rowNumber)
                : MapHeaderlessRecord(fields, rowNumber);
            ValidateRecord(record);

            if (!discsByKey.TryGetValue(record.CdKey, out var disc))
            {
                disc = new Disc
                {
                    DiscIndex = record.CdKey,
                    Title = record.CdTitle,
                    Label = record.Label ?? string.Empty,
                    FiledUnder = record.FiledAs ?? record.Composer,
                    Media = ParseDiscMedia(record.Media),
                    Quality = ParseDiscQuality(record.SoundQuality),
                    NotesMarkdown = record.CdNotes ?? string.Empty
                };

                discsByKey.Add(record.CdKey, disc);
            }
            else if (string.IsNullOrWhiteSpace(disc.FiledUnder))
            {
                disc.FiledUnder = record.FiledAs ?? record.Composer;
            }

            if (!string.IsNullOrWhiteSpace(record.Media))
            {
                disc.Media = ParseDiscMedia(record.Media);
                NormalizeAudioFormatMetadata(disc);
                discsWithExplicitMedia.Add(record.CdKey);
            }
            else if (!discsWithExplicitMedia.Contains(record.CdKey))
            {
                ApplyMediaInference(disc, record);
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
                PerformedBy = record.PerformedBy,
                NotesMarkdown = record.Notes ?? string.Empty
            });
        }

        IReadOnlyCollection<Disc> result = discsByKey.Values.ToArray();
        return Task.FromResult(result);
    }

    // Indexes recognized column names so headered imports can map fields independently of column order.
    private static Dictionary<string, int> BuildHeaderLookup(IReadOnlyList<string> header)
    {
        var lookup = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < header.Count; index++)
        {
            lookup[NormalizeHeaderName(header[index])] = index;
        }

        return lookup;
    }

    private static string NormalizeHeaderName(string value)
    {
        return value.Trim().TrimStart('\uFEFF');
    }

    private static bool IsBlankRow(IReadOnlyList<string> fields)
    {
        return fields.All(string.IsNullOrWhiteSpace);
    }

    private static void ValidateRecord(CadenzaCsvRecord record)
    {
        if (record.CdKey <= 0)
        {
            throw new InvalidDataException("The CSV import contains a row with a non-positive CDkey.");
        }

        if (string.IsNullOrWhiteSpace(record.CdTitle))
        {
            throw new InvalidDataException("The CSV import contains a row without a disc title.");
        }

        if (string.IsNullOrWhiteSpace(record.Title))
        {
            throw new InvalidDataException("The CSV import contains a row without a track title.");
        }
    }

    private static CadenzaCsvRecord MapHeaderedRecord(
        IReadOnlyList<string> fields,
        IReadOnlyDictionary<string, int> headerLookup,
        int rowNumber)
    {
        var cdTitle = GetValue(fields, headerLookup, "CDtitle");
        var title = GetValue(fields, headerLookup, "title");

        return new CadenzaCsvRecord
        {
            Genre = GetValue(fields, headerLookup, "genre") ?? string.Empty,
            CdKey = ParseRequiredInt(GetValue(fields, headerLookup, "CDkey"), "CDkey", rowNumber),
            CdTitle = cdTitle ?? title ?? string.Empty,
            Media = GetValue(fields, headerLookup, "media"),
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

    // Interprets the historical fixed column order when the source has no recognized header.
    private static CadenzaCsvRecord MapHeaderlessRecord(IReadOnlyList<string> fields, int rowNumber)
    {
        var title = GetValue(fields, 3);

        return new CadenzaCsvRecord
        {
            CdKey = ParseRequiredInt(GetValue(fields, 0), "CDkey", rowNumber),
            Composer = GetValue(fields, 1) ?? string.Empty,
            Opus = GetValue(fields, 2),
            Title = title ?? string.Empty,
            CdTitle = title ?? string.Empty,
            Conductor = GetValue(fields, 4),
            Orchestra = GetValue(fields, 5),
            Genre = GetValue(fields, 6) ?? string.Empty,
            Notes = GetValue(fields, 7),
            FiledAs = GetValue(fields, 8),
            PerformedBy = GetValue(fields, 9)
        };
    }

    private static string? GetValue(IReadOnlyList<string> fields, IReadOnlyDictionary<string, int> headerLookup, string columnName)
    {
        if (!headerLookup.TryGetValue(columnName, out var index) || index >= fields.Count)
        {
            return null;
        }

        return NormalizeCsvValue(fields[index]);
    }

    private static string? GetValue(IReadOnlyList<string> fields, int index)
    {
        return index >= fields.Count
            ? null
            : NormalizeCsvValue(fields[index]);
    }

    private static string? NormalizeCsvValue(string? value)
    {
        var trimmedValue = value?.Trim();

        if (string.IsNullOrWhiteSpace(trimmedValue)
            || trimmedValue.Equals("NULL", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return trimmedValue;
    }

    private static int ParseRequiredInt(string? value, string columnName, int rowNumber)
    {
        if (int.TryParse(value, out var result))
        {
            return result;
        }

        throw new InvalidDataException(
            $"The CSV import contains row {rowNumber} where '{columnName}' is not numeric.");
    }

    private static TrackGenre ParseGenre(string value)
    {
        var trimmedValue = value.Trim();

        if (trimmedValue.Equals("other", StringComparison.OrdinalIgnoreCase))
        {
            return TrackGenre.SoundsOther;
        }

        if (EnumDisplay.TryParseTrackGenre(trimmedValue, out var genre))
        {
            return genre;
        }

        return trimmedValue.ToLowerInvariant() switch
        {
            "jazz and neo" => TrackGenre.JazzNeo,
            "musical and plays" => TrackGenre.MusicalPlays,
            "singer songwriter" => TrackGenre.SingerSongwriter,
            "sounds and other" => TrackGenre.SoundsOther,
            "sounds other" => TrackGenre.SoundsOther,
            _ => throw new InvalidDataException($"The CSV import contains an unsupported genre '{value}'.")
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

    private static DiscMedia ParseDiscMedia(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? DiscMedia.CD
            : EnumDisplay.ToDiscMedia(value);
    }

    // Infers file media from recognizable legacy markers when no explicit medium is supplied.
    private static void ApplyMediaInference(Disc disc, CadenzaCsvRecord record)
    {
        if (disc.Media == DiscMedia.File)
        {
            return;
        }

        if (!SuggestsLosslessFile(record.CdNotes) && !SuggestsLosslessFile(record.Notes))
        {
            return;
        }

        disc.Media = DiscMedia.File;
        disc.FileFormat = DiscFileFormat.Lossless;
    }

    private static void NormalizeAudioFormatMetadata(Disc disc)
    {
        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(
            disc,
            defaultUnknownFileFormatToLossless: true);
    }

    private static bool SuggestsLosslessFile(string? value)
    {
        return value?.Contains("download", StringComparison.OrdinalIgnoreCase) == true
            || value?.Contains("FLAC", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static Encoding CreateSourceEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252);
    }
}
