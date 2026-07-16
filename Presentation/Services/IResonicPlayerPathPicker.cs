namespace MusicLibrary.Presentation.Services;

public interface IResonicPlayerPathPicker
{
    Task<string?> SelectExecutableAsync(string? currentPath);
}
