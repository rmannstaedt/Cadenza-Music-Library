using Cadenza.Application.Models;

namespace Cadenza.Presentation.ViewModels;

// Defines a stable navigation view with its Application projection mode and optional genre criterion.
public sealed record LibraryViewOption(string Name, LibraryViewMode Mode, string CategoryName, string? GenreFilter = null)
{
    public string SearchCaption => $"Search in View '{CategoryName}\\{Name}'";
}
