namespace MusicLibrary.Application.Abstractions;

public interface IMusicLibraryInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
}
