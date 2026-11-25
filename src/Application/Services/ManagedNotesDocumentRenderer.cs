using System.Text;
using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Services;

// Renders a deterministic managed Markdown document from saved disc and track notes.
public sealed class ManagedNotesDocumentRenderer
{
    // Adds the ownership marker and renders catalog entries in track order for repeatable previews and hashes.
    public string Render(ManagedNotesDocument document)
    {
        var output = new StringBuilder();
        AppendLine(output, ManagedNotesContract.Marker);
        AppendLine(output);
        AppendLine(output, $"# {document.DiscTitle}");
        AppendLine(output);
        AppendLine(output, $"- Disc ID: `{document.DiscIndex:D4}`");
        AppendLine(output, "- Source: Cadenza catalog");
        AppendLine(output);
        AppendLine(output, "## Disc notes");
        AppendLine(output);
        AppendMarkdown(output, document.DiscNotesMarkdown);
        AppendLine(output);
        AppendLine(output, "## Catalog entries");
        AppendLine(output);
        AppendLine(output, "> These sections describe Cadenza catalog entries. They are not mappings to individual physical audio files.");

        foreach (var entry in document.CatalogEntries.OrderBy(entry => entry.TrackIndex))
        {
            AppendLine(output);
            var heading = string.IsNullOrWhiteSpace(entry.Composer)
                ? entry.Title
                : $"{entry.Composer} — {entry.Title}";
            AppendLine(output, $"### {entry.TrackIndex}. {heading}");
            if (!string.IsNullOrWhiteSpace(entry.Opus))
            {
                AppendLine(output);
                AppendLine(output, $"- Opus/catalogue: {entry.Opus.Trim()}");
            }

            AppendLine(output);
            AppendMarkdown(output, entry.NotesMarkdown);
        }

        return output.ToString();
    }

    private static void AppendMarkdown(StringBuilder output, string? markdown)
    {
        var value = string.IsNullOrWhiteSpace(markdown) ? "_No notes._" : markdown.Trim();
        foreach (var line in value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n'))
        {
            AppendLine(output, line);
        }
    }

    private static void AppendLine(StringBuilder output, string value = "") => output.Append(value).Append('\n');
}
