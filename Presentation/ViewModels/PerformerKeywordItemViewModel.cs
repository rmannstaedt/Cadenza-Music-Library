namespace MusicLibrary.Presentation.ViewModels;

public sealed class PerformerKeywordItemViewModel : ObservableObject
{
    private bool isSelected;

    public PerformerKeywordItemViewModel(string value, bool isSelected)
    {
        Value = value;
        this.isSelected = isSelected;
    }

    public string Value { get; }

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }
}
