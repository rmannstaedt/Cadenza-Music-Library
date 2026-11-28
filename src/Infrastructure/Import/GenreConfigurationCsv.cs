using System.Security.Cryptography;
using System.Text;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;
using Microsoft.VisualBasic.FileIO;

namespace Cadenza.Infrastructure.Import;

// Reads and writes the three-column file for active source folder assignments.
public sealed class GenreConfigurationCsv : IGenreConfigurationFile
{
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
    private static readonly string[] Header = ["TierName", "GenreName", "SourcePath"];

    public async Task<GenreConfigurationImport> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = OpenForRead(path);
        var fingerprint = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        stream.Position = 0;
        using var reader = new StreamReader(stream, Encoding, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        using var parser = new TextFieldParser(reader) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        var columns = ReadHeader(parser);
        if (!columns.SequenceEqual(Header, StringComparer.OrdinalIgnoreCase))
        {
            throw RowError(1, "Use the columns TierName, GenreName and SourcePath in that order.");
        }

        var rows = ReadRows(parser, cancellationToken);
        return new GenreConfigurationImport(rows.AsReadOnly(), fingerprint);
    }

    private static string[] ReadHeader(TextFieldParser parser)
    {
        try
        {
            // Header names contain neither separator, so values can use either without ambiguity once quoted.
            parser.SetDelimiters(parser.PeekChars(256)?.Contains(';') == true ? ";" : ",");
            return ReadFields(parser, 1)?.Select(column => column.Trim()).ToArray() ?? [];
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("The configuration file must be UTF-8.", exception);
        }
    }

    private static List<GenreConfigurationImportRow> ReadRows(TextFieldParser parser,
        CancellationToken cancellationToken)
    {
        var rows = new List<GenreConfigurationImportRow>();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = parser.LineNumber;
            var fields = ReadFields(parser, line);
            if (fields is null)
            {
                return rows;
            }
            if (fields.Length != Header.Length)
            {
                throw RowError(line, $"Expected {Header.Length} CSV fields.");
            }
            var cells = fields.Select(field => Decode(field).Trim()).ToArray();
            if (ReadRow(line, cells) is { } row)
            {
                rows.Add(row);
            }
        }
    }

    private static GenreConfigurationImportRow? ReadRow(long line, string[] cells)
    {
        var tier = cells[0];
        var name = cells[1];
        var path = cells[2];
        if (path.Length == 0)
        {
            return tier.Length == 0 && name.Length == 0
                ? null : throw RowError(line, "Enter a folder path in SourcePath.");
        }
        return new GenreConfigurationImportRow(line, tier, name, path);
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
        var folders = inventory.Bindings.Where(binding => binding.IsEnabled).Select(binding => binding.Root)
            .Select(root => (Tier: catalog.TierLabels.For(root.Role),
                Genre: root.GenreKey is { } genre ? catalog.Display(genre) : "", Path: root.RootPath))
            .OrderBy(folder => folder.Tier, StringComparer.OrdinalIgnoreCase)
            .ThenBy(folder => folder.Genre, StringComparer.OrdinalIgnoreCase)
            .ThenBy(folder => folder.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            yield return [folder.Tier, folder.Genre, folder.Path];
        }
    }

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
            throw RowError(exception.LineNumber > 0 ? exception.LineNumber : line, exception.Message);
        }
        catch (DecoderFallbackException)
        {
            throw RowError(line, "The configuration file must be UTF-8.");
        }
    }

    private static InvalidDataException RowError(long line, string message) => new($"CSV row {line}. {message}");
}
