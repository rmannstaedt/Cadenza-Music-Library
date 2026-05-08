using MusicLibrary.Application.Models;

namespace MusicLibrary.Presentation.ViewModels;

public sealed record LibraryViewOption(string Name, LibraryViewMode Mode, string CategoryName, string? GenreFilter = null)
{
    public string SearchCaption => $"Search in View '{CategoryName}\\{Name}'";
}
