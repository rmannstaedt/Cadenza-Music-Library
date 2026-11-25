namespace Cadenza.Presentation.ViewModels;

// Represents one performer keyword option and its current selection in the chooser.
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
