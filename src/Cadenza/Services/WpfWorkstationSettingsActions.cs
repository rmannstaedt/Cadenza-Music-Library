using System.IO;
using System.Windows;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Options;
using Cadenza.Infrastructure.Configuration;
using Cadenza.Presentation.Services;

namespace Cadenza;

public sealed class WpfWorkstationSettingsActions : IWorkstationSettingsActions
{
    private readonly WpfDatabaseSetup databaseSetup;
    private readonly UserConfigurationWriter configurationWriter;
    private readonly AudioStorageApplyResult storage;
    private AudioStorageOptions pendingStorageOptions;

    public WpfWorkstationSettingsActions(
        SqlConnectionSettings databaseSettings,
        UserConfigurationFile configurationFile,
        AudioStorageApplyResult storage)
    {
        databaseSetup = new WpfDatabaseSetup(databaseSettings);
        configurationWriter = new UserConfigurationWriter(configurationFile);
        this.storage = storage;
        pendingStorageOptions = storage.Requested;
    }

    public Task SelectSqlServerAsync()
    {
        if (databaseSetup.TryConfigure())
        {
            MessageBox.Show(
                "Database settings were saved. Restart Cadenza to use the new database connection.",
                "Database Setup",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        return Task.CompletedTask;
    }

    public Task ConfigureAudioStorageFoldersAsync()
    {
        var dialog = new AudioStorageSettingsWindow(pendingStorageOptions, storage)
        {
            Owner = System.Windows.Application.Current.MainWindow
        };

        if (dialog.ShowDialog() != true || dialog.SelectedOptions is null)
        {
            return Task.CompletedTask;
        }

        try
        {
            configurationWriter.SaveAudioStorageOptions(dialog.SelectedOptions);
            pendingStorageOptions = dialog.SelectedOptions;
            MessageBox.Show(
                "The requested audio storage folders were saved and are pending restart. Restart Cadenza to apply and verify them.",
                "Audio Storage Folders",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(
                $"Cadenza could not save the audio storage folders.\n\n{exception.Message}",
                "Audio Storage Folders",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        return Task.CompletedTask;
    }
}
