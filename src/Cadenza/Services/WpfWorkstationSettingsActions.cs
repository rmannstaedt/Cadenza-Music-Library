using System.IO;
using System.Windows;
using Cadenza.Application.Options;
using Cadenza.Infrastructure.Configuration;
using Cadenza.Presentation.Services;

namespace Cadenza;

public sealed class WpfWorkstationSettingsActions : IWorkstationSettingsActions
{
    private readonly WpfDatabaseSetup databaseSetup;
    private readonly UserConfigurationWriter configurationWriter;
    private readonly AudioStorageOptions audioStorageOptions;

    public WpfWorkstationSettingsActions(
        SqlConnectionSettings databaseSettings,
        UserConfigurationFile configurationFile,
        Microsoft.Extensions.Options.IOptions<AudioStorageOptions> audioStorageOptions)
    {
        databaseSetup = new WpfDatabaseSetup(databaseSettings);
        configurationWriter = new UserConfigurationWriter(configurationFile);
        this.audioStorageOptions = audioStorageOptions.Value;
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
        var dialog = new AudioStorageSettingsWindow(audioStorageOptions)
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
            MessageBox.Show(
                "The workstation audio storage folders were saved. Restart Cadenza to apply them. No folders were created or scanned.",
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
