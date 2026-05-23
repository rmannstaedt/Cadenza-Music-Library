namespace MusicLibrary.Application.Abstractions;

public interface IStartupCsvImportPathProvider
{
    Task<string?> SelectCsvPathAsync(
        string configuredPath,
        CancellationToken cancellationToken = default);
}
