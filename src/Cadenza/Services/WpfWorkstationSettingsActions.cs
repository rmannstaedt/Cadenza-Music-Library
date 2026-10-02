using Microsoft.Extensions.Configuration;
using System.IO;
using System.Windows;
using Cadenza.Application.Options;
using Cadenza.Presentation.Services;

namespace Cadenza;

public sealed class WpfWorkstationSettingsActions : IWorkstationSettingsActions
{
    private readonly IConfiguration configuration;
    private readonly AudioStorageOptions audioStorageOptions;

    public WpfWorkstationSettingsActions(
        IConfiguration configuration,
        Microsoft.Extensions.Options.IOptions<AudioStorageOptions> audioStorageOptions)
    {
        this.configuration = configuration;
        this.audioStorageOptions = audioStorageOptions.Value;
    }

    public Task SelectSqlServerAsync()
    {
        var currentConnectionString = configuration.GetCadenzaConnectionString()
            ?? DatabaseConnectionDefaults.ConnectionString;
        var dialog = new DatabaseSetupWindow(currentConnectionString, initialErrorMessage: null);

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.ConnectionString))
        {
            return Task.CompletedTask;
        }

        try
        {
            UserConfigurationWriter.SaveCadenzaConnectionString(dialog.ConnectionString);
            MessageBox.Show(
                "Database settings were saved. Restart Cadenza to use the new database connection.",
                "Database Setup",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(
                $"Cadenza could not save the database settings.\n\n{exception.Message}",
                "Database Setup",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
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
            UserConfigurationWriter.SaveAudioStorageOptions(dialog.SelectedOptions);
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
