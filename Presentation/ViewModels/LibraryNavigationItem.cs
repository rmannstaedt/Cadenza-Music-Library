using System.Collections.ObjectModel;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class LibraryNavigationItem : ObservableObject
{
    private bool isExpanded;
    private bool isSelected;

    public LibraryNavigationItem(
        string name,
        LibraryViewOption? viewOption = null,
        bool isSeparator = false)
    {
        Name = name;
        ViewOption = viewOption;
        IsSeparator = isSeparator;
        Children = new ObservableCollection<LibraryNavigationItem>();
    }

    public string Name { get; }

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
