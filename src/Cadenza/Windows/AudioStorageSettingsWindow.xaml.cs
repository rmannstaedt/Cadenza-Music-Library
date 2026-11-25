using Microsoft.Win32;
using System.IO;
using System.Windows;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Options;
using Cadenza.Presentation.Services;

namespace Cadenza;

// Lets the user review requested tier paths against committed settings before saving preferences.
public partial class AudioStorageSettingsWindow : Window
{
    private readonly AudioStorageApplyResult storage;

    // Displays the current requested and effective settings so a transfer or mismatch is visible before confirmation.
    public AudioStorageSettingsWindow(AudioStorageOptions current, AudioStorageApplyResult storage)
    {
        ArgumentNullException.ThrowIfNull(current);
        this.storage = storage;
        WindowResizeHitTarget.Attach(this);
        InitializeComponent();

        CuratedPathTextBox.Text = current.CuratedBasePath;
        SecondaryPathTextBox.Text = current.SecondaryBasePath;
        StagingPathTextBox.Text = current.StagingBasePath;
        EffectiveCuratedPath.Text = DescribeEffectivePath(AudioStorageRootRole.Curated);
        EffectiveSecondaryPath.Text = DescribeEffectivePath(AudioStorageRootRole.Secondary);
        EffectiveStagingPath.Text = DescribeEffectivePath(AudioStorageRootRole.Staging);
        CuratedPathTextBox.TextChanged += OnRequestedPathChanged;
        SecondaryPathTextBox.TextChanged += OnRequestedPathChanged;
        StagingPathTextBox.TextChanged += OnRequestedPathChanged;
        UpdateNotice();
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
        var options = ReadRequestedPaths();
        try
        {
            _ = AudioGenreStorageCatalog.CreateConfiguredRoots(options);
            SelectedOptions = options;
            DialogResult = true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException)
        {
            ValidationTextBlock.Text = exception.Message;
            MessageBox.Show(this, exception.Message, "Audio Storage Folders", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private AudioStorageOptions ReadRequestedPaths() => new()
    {
        CuratedBasePath = CuratedPathTextBox.Text.Trim(),
        SecondaryBasePath = SecondaryPathTextBox.Text.Trim(),
        StagingBasePath = StagingPathTextBox.Text.Trim()
    };

    private void OnRequestedPathChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => UpdateNotice();

    private void UpdateNotice()
    {
        var requested = ReadRequestedPaths();
        try
        {
            _ = AudioGenreStorageCatalog.CreateConfiguredRoots(requested);
            ValidationTextBlock.Text = string.Join(Environment.NewLine,
                AudioStorageMessages.DescribeHandovers(storage, requested));
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException)
        {
            ValidationTextBlock.Text = exception.Message;
        }
    }

    private string DescribeEffectivePath(AudioStorageRootRole role) =>
        $"Current SQL folder is {AudioStorageMessages.DescribeEffectivePath(storage, role)}";
}
