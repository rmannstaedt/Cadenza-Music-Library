using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Microsoft.VisualBasic.FileIO;

namespace Cadenza.Infrastructure.Import;

// Exchanges the versioned, sortable genre configuration independently from the catalog CSV.
public sealed class GenreConfigurationCsv : IGenreConfigurationFile
{
    private const string Version = "1";
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
    private static readonly string[] Header =
    [
        "Version", "Kind", "State", "GenreKey", "GenreName", "GenreType", "CreditRule",
        "TierKey", "TierName", "Position", "SourcePath", "ItemKey"
    ];

    public async Task<GenreConfigurationImport> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = OpenForRead(path);
        var fingerprint = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        stream.Position = 0;
        using var reader = new StreamReader(stream, Encoding, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        using var parser = new TextFieldParser(reader) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        parser.SetDelimiters(";");
        if (ReadFields(parser, 1) is not { } columns || !columns.SequenceEqual(Header, StringComparer.OrdinalIgnoreCase))
        {
            throw RowError(1, "Use the header from a Cadenza genre configuration export.");
        }

        var rows = new ConfigurationRows();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = parser.LineNumber;
            var fields = ReadFields(parser, line);
            if (fields is null)
            {
                break;
            }
            if (fields.Length != Header.Length)
            {
                throw RowError(line, $"Expected {Header.Length} semicolon-delimited fields.");
            }
            try
            {
                rows.Add(fields.Select(Decode).ToArray(), line);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                throw RowError(line, exception.Message);
            }
        }
        return new GenreConfigurationImport(rows.Finish(), fingerprint);
    }

    public async Task<string> ReadFingerprintAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = OpenForRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
    }

    private static FileStream OpenForRead(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
        bufferSize: 16_384, FileOptions.Asynchronous | FileOptions.SequentialScan);

    public async Task WriteAsync(string path, GenreConfigurationInventory inventory, CancellationToken cancellationToken)
    {
        var destination = Path.GetFullPath(path);
        var staged = Path.Combine(Path.GetDirectoryName(destination)!, $".cadenza-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 16_384, FileOptions.Asynchronous))
            await using (var writer = new StreamWriter(stream, Encoding))
            {
                await WriteRowAsync(writer, Header, cancellationToken).ConfigureAwait(false);
                foreach (var row in ExportRows(inventory))
                {
                    await WriteRowAsync(writer, row, cancellationToken).ConfigureAwait(false);
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(staged, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(staged))
            {
                File.Delete(staged);
            }
        }
    }

    private static IEnumerable<string[]> ExportRows(GenreConfigurationInventory inventory)
    {
        var catalog = inventory.Catalog;
        foreach (var role in AudioTierLabels.Roles)
        {
            yield return [Version, "Tier", "Active", "", "", "", "", role.ToString(), catalog.TierLabels.For(role), "", "", ""];
        }
        for (var index = 0; index < catalog.NavigationLayout.Count; index++)
        {
            var item = catalog.NavigationLayout[index];
            var position = (index + 1).ToString(CultureInfo.InvariantCulture);
            if (item.GenreKey is { } key && catalog.FindActive(new TrackGenre(key)) is { } genre)
            {
                yield return GenreRow(genre, position);
            }
            else if (item.SpacerId is { } spacer)
            {
                yield return [Version, "Spacer", "Active", "", "", "", "", "", "", position, "", spacer.ToString("D")];
            }
        }
        foreach (var genre in catalog.Definitions.Where(genre => genre.IsRetired))
        {
            yield return GenreRow(genre, "");
        }
        foreach (var binding in inventory.Bindings)
        {
            var root = binding.Root;
            yield return [Version, "Source", binding.IsEnabled ? "Active" : "History",
                root.GenreKey?.Key ?? "", root.GenreKey is { } genre ? catalog.Display(genre) : "", "", "",
                root.Role.ToString(), catalog.TierLabels.For(root.Role), "", root.RootPath, root.Key];
        }
    }

    private static string[] GenreRow(GenreDefinition genre, string position) =>
        [Version, "Genre", genre.IsRetired ? "History" : "Active", genre.Key.Key, genre.Name, genre.Type.ToString(),
            genre.CreditPolicy.ToString(), "", "", position, "", ""];

    private static Task WriteRowAsync(StreamWriter writer, IEnumerable<string> cells, CancellationToken cancellationToken)
    {
        var row = string.Join(';', cells.Select(value => $"\"{Encode(value).Replace("\"", "\"\"")}\""));
        return writer.WriteLineAsync(row.AsMemory(), cancellationToken);
    }

    // A visible apostrophe protects spreadsheet cells and escapes an original leading apostrophe.
    private static string Encode(string value) => NeedsEscape(value) ? "'" + value : value;
    private static string Decode(string value) => value.StartsWith('\'') && NeedsEscape(value[1..]) ? value[1..] : value;
    private static bool NeedsEscape(string value) => value.StartsWith('\'')
        || value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@'
        || value.FirstOrDefault() is '\t' or '\r' or '\n';

    private static string[]? ReadFields(TextFieldParser parser, long line)
    {
        try
        {
            return parser.ReadFields();
        }
        catch (MalformedLineException exception)
        {
            throw RowError(line, exception.Message);
        }
        catch (DecoderFallbackException)
        {
            throw RowError(line, "The configuration file must be UTF-8.");
        }
    }

    private static InvalidDataException RowError(long line, string message) => new($"CSV row {line}. {message}");

    // Validates identities as rows arrive and resolves references after all rows have been read.
    private sealed class ConfigurationRows
    {
        private readonly Dictionary<AudioStorageRootRole, string> labels = [];
        private readonly Dictionary<TrackGenre, GenreDefinition> genres = [];
        private readonly HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, GenreNavigationEntry> positions = [];
        private readonly HashSet<Guid> spacers = [];
        private readonly Dictionary<string, (GenreConfigurationSource Source, long Line)> sources = new(StringComparer.OrdinalIgnoreCase);

        public void Add(string[] fields, long line)
        {
            if (fields[0] != Version)
            {
                throw RowError(line, $"Configuration version '{fields[0]}' is unsupported.");
            }
            if (fields[2].Equals("History", StringComparison.OrdinalIgnoreCase) && fields[1].ToUpperInvariant() is "GENRE" or "SOURCE")
            {
                return;
            }
            if (!fields[2].Equals("Active", StringComparison.OrdinalIgnoreCase))
            {
                throw RowError(line, "Use Active or History. History applies to genre and source rows.");
            }
            switch (fields[1].ToUpperInvariant())
            {
                case "TIER":
                    var role = ParseEnum<AudioStorageRootRole>(fields[7], "tier key", line);
                    var label = fields[8].Trim();
                    if (label.Length is 0 or > AudioTierLabels.MaxLength || label.Any(char.IsControl)
                        || label.Equals("ALL", StringComparison.OrdinalIgnoreCase) || labels.ContainsKey(role)
                        || labels.Values.Contains(label, StringComparer.OrdinalIgnoreCase))
                    {
                        throw RowError(line, "Each tier needs one distinct name of 1 to 64 characters. ALL is reserved.");
                    }
                    labels.Add(role, label);
                    break;
                case "GENRE":
                    var genre = GenreChangePlanner.ValidateDefinition(new GenreDefinition(new TrackGenre(fields[3]), fields[4],
                        ParseEnum<GenreType>(fields[5], "genre type", line), ParseEnum<GenreCreditPolicy>(fields[6], "credit rule", line)));
                    if (!genres.TryAdd(genre.Key, genre) || !names.Add(genre.Name))
                    {
                        throw RowError(line, "Active genre keys and names must be distinct.");
                    }
                    AddPosition(fields[9], GenreNavigationEntry.ForGenre(genre.Key), line);
                    break;
                case "SPACER":
                    if (!Guid.TryParseExact(fields[11], "D", out var id) || id == Guid.Empty || !spacers.Add(id))
                    {
                        throw RowError(line, "Each spacer needs a distinct GUID in ItemKey.");
                    }
                    AddPosition(fields[9], GenreNavigationEntry.ForSpacer(id), line);
                    break;
                case "SOURCE":
                    var owner = string.IsNullOrWhiteSpace(fields[3]) ? (TrackGenre?)null : new TrackGenre(fields[3]);
                    var folder = GenreChangePlanner.ValidateSource(new GenreSourceDraft(fields[10],
                        ParseEnum<AudioStorageRootRole>(fields[7], "tier key", line)));
                    if (!sources.TryAdd(folder.Path, (new GenreConfigurationSource(owner, folder), line)))
                    {
                        throw RowError(line, $"The source path '{folder.Path}' occurs more than once.");
                    }
                    break;
                default:
                    throw RowError(line, $"Unknown record kind '{fields[1]}'.");
            }
        }

        public GenreConfiguration Finish()
        {
            if (!AudioTierLabels.Roles.All(labels.ContainsKey))
            {
                throw RowError(1, "Include an active Tier row for Curated, Staging, and Secondary.");
            }
            foreach (var entry in sources.Values)
            {
                if (entry.Source.Genre is { } genre && !genres.ContainsKey(genre))
                {
                    throw RowError(entry.Line, $"Source genre '{genre.Key}' has no active Genre row.");
                }
            }
            var tierLabels = new AudioTierLabels(labels[AudioStorageRootRole.Curated], labels[AudioStorageRootRole.Staging],
                labels[AudioStorageRootRole.Secondary]);
            return GenreConfigurationPlanner.Validate(new GenreConfiguration(tierLabels, genres.Values.ToArray(),
                positions.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray(),
                sources.Values.Select(entry => entry.Source).ToArray()));
        }

        private void AddPosition(string value, GenreNavigationEntry entry, long line)
        {
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var position)
                || position <= 0 || !positions.TryAdd(position, entry))
            {
                throw RowError(line, "Genre and spacer positions must be distinct positive whole numbers.");
            }
        }

        private static T ParseEnum<T>(string value, string field, long line) where T : struct, Enum
        {
            if (!Enum.TryParse<T>(value, ignoreCase: true, out var parsed)
                || !string.Equals(parsed.ToString(), value, StringComparison.OrdinalIgnoreCase))
            {
                throw RowError(line, $"Invalid {field} '{value}'.");
            }
            return parsed;
        }
    }
}
