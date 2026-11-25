using System.Collections.ObjectModel;

namespace Cadenza.Presentation.ViewModels;

// Builds the performer keyword chooser by merging current credits with catalog suggestions.
public sealed class PerformerKeywordSelectionViewModel
{
    // Preserves existing selected credits even when they are missing from the lookup list.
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

    // Splits stored and multiline editor credits into individual nonblank performer choices.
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
