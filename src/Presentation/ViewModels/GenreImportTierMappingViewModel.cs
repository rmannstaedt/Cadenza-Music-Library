using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Presentation.Commands;

namespace Cadenza.Presentation.ViewModels;

// Collects an explicit mapping for each unfamiliar CSV tier before the import can be reviewed.
public sealed class GenreImportTierMappingViewModel
{
    public GenreImportTierMappingViewModel(GenreConfigurationImportDraft import)
    {
        var labels = import.Catalog.TierLabels;
        TierOptions = AudioTierLabels.Roles.Select(role => new GenreTierOption(role, labels.For(role))).ToArray();
        Rows = import.UnmatchedTierNames.Select(name => new GenreImportTierMappingRow(name)).ToArray();
        ContinueCommand = new RelayCommand(Confirm, () => Rows.All(row => row.SelectedTier is not null));
        foreach (var row in Rows)
        {
            row.PropertyChanged += (_, _) => ContinueCommand.RaiseCanExecuteChanged();
        }
    }

    public IReadOnlyList<GenreTierOption> TierOptions { get; }
    public IReadOnlyList<GenreImportTierMappingRow> Rows { get; }
    public IReadOnlyDictionary<string, AudioStorageRootRole>? Mappings { get; private set; }
    public RelayCommand ContinueCommand { get; }
    public event EventHandler? Confirmed;

    private void Confirm()
    {
        Mappings = Rows.ToDictionary(row => row.ImportName, row => row.SelectedTier!.Role, StringComparer.OrdinalIgnoreCase);
        Confirmed?.Invoke(this, EventArgs.Empty);
    }
}

// Holds the imported name and the chosen role so an empty selection stays visibly unresolved.
public sealed class GenreImportTierMappingRow(string importName) : ObservableObject
{
    private GenreTierOption? selectedTier;

    public string ImportName { get; } = importName;
    public string DisplayName => ImportName.Length == 0 ? "(blank)" : ImportName;
    public string PickerName => $"Existing tier for {DisplayName}";

    public GenreTierOption? SelectedTier
    {
        get => selectedTier;
        set => SetProperty(ref selectedTier, value);
    }
}
