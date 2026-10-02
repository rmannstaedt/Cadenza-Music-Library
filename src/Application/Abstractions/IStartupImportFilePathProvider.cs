namespace Cadenza.Application.Abstractions;

public interface IStartupImportFilePathProvider
{
    Task<string?> SelectImportFilePathAsync(CancellationToken cancellationToken = default);
}
