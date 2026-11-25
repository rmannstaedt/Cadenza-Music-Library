namespace Cadenza.Application.Abstractions;

// Lets startup request an import source without depending on a WPF file picker.
public interface IStartupImportFilePathProvider
{
    // Returns the selected import path, or null when no source was chosen.
    Task<string?> SelectImportFilePathAsync(CancellationToken cancellationToken = default);
}
