using Microsoft.Win32;
using Cadenza.Application.Abstractions;

namespace Cadenza;

public sealed class WpfStartupImportFilePathProvider : IStartupImportFilePathProvider
{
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
