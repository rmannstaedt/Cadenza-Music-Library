namespace Cadenza.Application.Abstractions;

public interface ICadenzaInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
}
