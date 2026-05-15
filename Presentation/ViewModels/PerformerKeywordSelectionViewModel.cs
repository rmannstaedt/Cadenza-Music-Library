using System.Collections.ObjectModel;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class PerformerKeywordSelectionViewModel
{
    public PerformerKeywordSelectionViewModel(
        IEnumerable<string> lookupValues,
        string? currentValue)
    {
        var selectedValues = SplitValues(currentValue).ToArray();
        var selectedValueSet = new HashSet<string>(selectedValues, StringComparer.CurrentCultureIgnoreCase);
        var values = lookupValues
            .Concat(selectedValues)
            .Select(value => value.Trim())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(value => value, StringComparer.CurrentCultureIgnoreCase)
            .Select(value => new PerformerKeywordItemViewModel(value, selectedValueSet.Contains(value)))
            .ToArray();

        Items = new ObservableCollection<PerformerKeywordItemViewModel>(values);
    }

    public ObservableCollection<PerformerKeywordItemViewModel> Items { get; }

    public IReadOnlyCollection<string> SelectedValues => Items
        .Where(item => item.IsSelected)
        .Select(item => item.Value)
        .ToArray();

    public static IReadOnlyCollection<string> SplitValues(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? Array.Empty<string>()
            : value.Split(
                    new[] { ';', '\r', '\n' },
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToArray();
    }
}
