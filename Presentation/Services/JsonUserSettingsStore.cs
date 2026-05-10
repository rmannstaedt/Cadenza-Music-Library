using System.IO;
using System.Text.Json;
using System.Windows.Controls;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Presentation.Services;

public sealed class JsonUserSettingsStore : IUserSettingsStore
{
    private static readonly string ColumnWidthsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MusicLibrary",
        "column-widths.json");
    private static readonly string UiStatePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MusicLibrary",
        "ui-state.json");

    public Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths()
    {
        if (!File.Exists(ColumnWidthsPath))
        {
            return new Dictionary<string, Dictionary<string, DataGridLength>>();
        }

        var storedWidths = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, StoredColumnWidth>>>(
            File.ReadAllText(ColumnWidthsPath));

        if (storedWidths is null)
        {
            return new Dictionary<string, Dictionary<string, DataGridLength>>();
        }

        var result = new Dictionary<string, Dictionary<string, DataGridLength>>();

        foreach (var viewWidths in storedWidths)
        {
            var widths = new Dictionary<string, DataGridLength>();

            foreach (var columnWidth in viewWidths.Value)
            {
                if (!LibraryGridLayout.DefaultColumnOrder.Contains(columnWidth.Key))
                {
                    continue;
                }

                var width = new DataGridLength(
                    columnWidth.Value.Value,
                    columnWidth.Value.UnitType);

                if (IsUsableStoredColumnWidth(width))
                {
                    widths[columnWidth.Key] = width;
                }
            }

            result[viewWidths.Key] = widths;
        }

        return result;
    }

    public void SaveColumnWidths(Dictionary<string, Dictionary<string, DataGridLength>> columnWidths)
    {
        var storedWidths = columnWidths.ToDictionary(
            viewWidths => viewWidths.Key,
            viewWidths => viewWidths.Value.ToDictionary(
                columnWidth => columnWidth.Key,
                columnWidth => new StoredColumnWidth
                {
                    Value = columnWidth.Value.Value,
                    UnitType = columnWidth.Value.UnitType
                }));

        WriteJson(ColumnWidthsPath, storedWidths);
    }

    public StoredUiState? LoadUiState()
    {
        if (!File.Exists(UiStatePath))
        {
            return null;
        }

        return JsonSerializer.Deserialize<StoredUiState>(File.ReadAllText(UiStatePath));
    }

    public void SaveUiState(StoredUiState state)
    {
        WriteJson(UiStatePath, state);
    }

    private static bool IsUsableStoredColumnWidth(DataGridLength width)
    {
        return width.IsAbsolute
            && !double.IsNaN(width.Value)
            && !double.IsInfinity(width.Value)
            && width.Value >= LibraryGridLayout.MinimumStoredColumnWidth;
    }

    private static void WriteJson<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(path);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(
            value,
            new JsonSerializerOptions { WriteIndented = true });

        File.WriteAllText(path, json);
    }

    private sealed class StoredColumnWidth
    {
        public double Value { get; set; }

        public DataGridLengthUnitType UnitType { get; set; }
    }
}
