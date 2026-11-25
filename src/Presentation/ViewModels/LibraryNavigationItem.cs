using System.Collections.ObjectModel;

namespace Cadenza.Presentation.ViewModels;

// Represents a category, view, or separator with the mutable WPF tree state the browser manages.
public sealed class LibraryNavigationItem : ObservableObject
{
    private bool isExpanded;
    private bool isSelected;

    // Keeps a stable navigation name separate from the label displayed in the tree.
    public LibraryNavigationItem(
        string name,
        LibraryViewOption? viewOption = null,
        bool isSeparator = false,
        string? displayName = null)
    {
        Name = name;
        DisplayName = displayName ?? name;
        ViewOption = viewOption;
        IsSeparator = isSeparator;
        Children = new ObservableCollection<LibraryNavigationItem>();
    }

    public string Name { get; }

    public string DisplayName { get; }

    public LibraryViewOption? ViewOption { get; }

    public bool IsSeparator { get; }

    public bool IsView => ViewOption is not null;

    public ObservableCollection<LibraryNavigationItem> Children { get; }

    public bool IsExpanded
    {
        get => isExpanded;
        set => SetProperty(ref isExpanded, value);
    }

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }
}
