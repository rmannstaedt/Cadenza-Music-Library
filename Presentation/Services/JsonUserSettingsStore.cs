using System.IO;
using System.Text.Json;
using System.Windows.Controls;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Presentation.Services;

public sealed class JsonUserSettingsStore : IUserSettingsStore
{
    private const string AppName = "MusicLibrary";
    private const string CompanyName = "visualtech.dk";
    private const string ColumnWidthsFileName = "column-widths.json";
    private const string UiStateFileName = "ui-state.json";

    private readonly string columnWidthsPath;
    private readonly string uiStatePath;

    public JsonUserSettingsStore()
        : this(GetCurrentSettingsDirectory())
    {
    }

    public JsonUserSettingsStore(string settingsDirectory)
    {
        if (string.IsNullOrWhiteSpace(settingsDirectory))
        {
            throw new ArgumentException("Settings directory is required.", nameof(settingsDirectory));
        }

        columnWidthsPath = Path.Combine(settingsDirectory, ColumnWidthsFileName);
        uiStatePath = Path.Combine(settingsDirectory, UiStateFileName);
    }

    public Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths()
    {
        if (!File.Exists(columnWidthsPath))
        {
            return new Dictionary<string, Dictionary<string, DataGridLength>>();
        }

        var storedWidths = ReadJson<Dictionary<string, Dictionary<string, StoredColumnWidth>>>(columnWidthsPath);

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

            result[NormalizeViewKey(viewWidths.Key)] = widths;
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

        WriteJson(columnWidthsPath, storedWidths);
    }

    public StoredUiState? LoadUiState()
    {
        if (!File.Exists(uiStatePath))
        {
            return null;
        }

        return ReadJson<StoredUiState>(uiStatePath);
    }

    public void SaveUiState(StoredUiState state)
    {
        WriteJson(uiStatePath, state);
    }

    private static string GetCurrentSettingsDirectory()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            CompanyName,
            AppName);
    }

    private static bool IsUsableStoredColumnWidth(DataGridLength width)
    {
        return width.IsAbsolute
            && !double.IsNaN(width.Value)
            && !double.IsInfinity(width.Value)
            && width.Value >= LibraryGridLayout.MinimumStoredColumnWidth;
    }

    private static string NormalizeViewKey(string viewKey)
    {
        return viewKey.StartsWith("Music: Classic\\", StringComparison.Ordinal)
            ? $"Music: Classical\\{viewKey["Music: Classic\\".Length..]}"
            : viewKey;
    }

    private static T? ReadJson<T>(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path));
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return default;
        }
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

        var temporaryPath = Path.Combine(
            directory ?? string.Empty,
            $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private sealed class StoredColumnWidth
    {
        public double Value { get; set; }

        public DataGridLengthUnitType UnitType { get; set; }
    }
}
