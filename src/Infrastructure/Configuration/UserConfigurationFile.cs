using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cadenza.Infrastructure.Configuration;

// Keeps concurrent profile edits and verified file publication behind a single JSON settings boundary.
/// <summary>Applies workstation settings changes to the latest file and publishes a verified replacement.</summary>
public sealed class UserConfigurationFile(string path)
{
    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };
    private readonly string path = Path.GetFullPath(path);

    internal JsonObject Read()
    {
        try
        {
            return ReadFile(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new JsonObject(NodeOptions);
        }
    }

    // Reads under the writer lock, stages the updated JSON, and verifies it before replacing the settings file.
    public JsonObject Update(Action<JsonObject> update, Action<JsonObject>? verify = null)
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        using var writer = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var root = Read();
        update(root);

        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, root, WriteOptions);
                stream.Flush(flushToDisk: true);
            }

            var staged = ReadFile(temporaryPath);
            verify?.Invoke(staged);
            File.Move(temporaryPath, path, overwrite: true);
            return staged;
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static JsonObject ReadFile(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return JsonNode.Parse(stream, NodeOptions, DocumentOptions) as JsonObject
                ?? throw new IOException("The Cadenza settings file must contain a JSON object.");
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new IOException("The Cadenza settings file is not valid JSON.");
        }
    }
}
