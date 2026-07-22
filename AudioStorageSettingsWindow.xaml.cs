using Microsoft.Win32;
using System.IO;
using System.Windows;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Options;

namespace MusicLibrary;

public partial class AudioStorageSettingsWindow : Window
{
    public AudioStorageSettingsWindow(AudioStorageOptions current)
    {
        ArgumentNullException.ThrowIfNull(current);
        WindowResizeHitTarget.Attach(this);
        InitializeComponent();

        CuratedPathTextBox.Text = current.CuratedBasePath;
        SecondaryPathTextBox.Text = current.SecondaryBasePath;
        StagingPathTextBox.Text = current.StagingBasePath;
    }

    public AudioStorageOptions? SelectedOptions { get; private set; }

    private void BrowseCurated_Click(object sender, RoutedEventArgs e) =>
        BrowseInto(CuratedPathTextBox);

    private void BrowseSecondary_Click(object sender, RoutedEventArgs e) =>
        BrowseInto(SecondaryPathTextBox);

    private void BrowseStaging_Click(object sender, RoutedEventArgs e) =>
        BrowseInto(StagingPathTextBox);

    private void BrowseInto(System.Windows.Controls.TextBox textBox)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose audio storage base folder",
            InitialDirectory = Directory.Exists(textBox.Text) ? textBox.Text : null
        };

        if (dialog.ShowDialog(this) == true)
        {
            textBox.Text = dialog.FolderName;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var options = new AudioStorageOptions
        {
            CuratedBasePath = CuratedPathTextBox.Text.Trim(),
            SecondaryBasePath = SecondaryPathTextBox.Text.Trim(),
            StagingBasePath = StagingPathTextBox.Text.Trim()
        };

        try
        {
            _ = AudioGenreStorageCatalog.CreateConfiguredRoots(options);
            SelectedOptions = options;
            DialogResult = true;
            Close();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            ValidationTextBlock.Text = exception.Message;
        }
    }
}
