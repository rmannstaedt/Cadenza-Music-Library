using Microsoft.Win32;
using Cadenza.Application.Abstractions;

namespace Cadenza;

// Supplies the startup workflow with the native or CSV source explicitly chosen in WPF.
public sealed class WpfStartupImportFilePathProvider : IStartupImportFilePathProvider
{
    // Prompts for an import file when initialization requests one and returns the selection or cancellation.
    public Task<string?> SelectImportFilePathAsync(CancellationToken cancellationToken = default)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Initial data import - please select a file (press Cancel to create an empty database)",
            Filter = "CSV files|*.csv|JSON files|*.json",
            CheckFileExists = true,
            Multiselect = false
        };

        return Task.FromResult(dialog.ShowDialog() == true ? dialog.FileName : null);
    }
}
