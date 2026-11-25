using Cadenza.Application.Models;
using Cadenza.Domain.Enums;

namespace Cadenza.Presentation.ViewModels;

// Defines a stable navigation view with its Application projection mode and optional genre criterion.
public sealed record LibraryViewOption(string Name, LibraryViewMode Mode, string CategoryName, string? GenreFilter = null)
{
    public GenreType? GenreType { get; init; }
    public string? CategoryDisplayName { get; init; }
    public string DisplayName => Name == "composer - track title" ? "composer - work title" : Name;
    public string SearchCaption =>
        $"Search in View '{(CategoryDisplayName is null ? CategoryName : $"Music: {CategoryDisplayName}")}\\{DisplayName}'";
}
