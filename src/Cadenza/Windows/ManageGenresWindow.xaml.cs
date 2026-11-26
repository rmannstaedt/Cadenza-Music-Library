using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;
using Microsoft.Win32;

namespace Cadenza;

// Hosts the genre workflow and handles WPF focus, modality, and folder picking.
public partial class ManageGenresWindow : Window
{
    private readonly ManageGenresViewModel viewModel;
    private readonly IUserSettingsStore userSettings;
    private readonly Func<AudioTierLabels, AudioTierLabels, Task<GenreCatalogSnapshot>> applyTierNames;
    private readonly Func<IReadOnlyList<GenreNavigationEntry>, IReadOnlyList<GenreNavigationEntry>, Task<GenreCatalogSnapshot>> applyNavigation;
    private readonly WpfGenreConfigurationActions configuration;

    internal ManageGenresWindow(ManageGenresViewModel viewModel, IUserSettingsStore userSettings, Window owner,
        Func<AudioTierLabels, AudioTierLabels, Task<GenreCatalogSnapshot>> applyTierNames,
        Func<IReadOnlyList<GenreNavigationEntry>, IReadOnlyList<GenreNavigationEntry>, Task<GenreCatalogSnapshot>> applyNavigation,
        WpfGenreConfigurationActions configuration)
    {
        this.viewModel = viewModel;
        this.userSettings = userSettings;
        this.applyTierNames = applyTierNames;
        this.applyNavigation = applyNavigation;
        this.configuration = configuration;
        InitializeComponent();
        Owner = owner;
        RestoreSize(owner);
        DataContext = viewModel;
        WindowResizeHitTarget.Attach(this);
        viewModel.ChangeCommitted += OnChangeCommitted;
        viewModel.PropertyChanged += OnStageChanged;
        Loaded += (_, _) => GenreList.Focus();
    }

    protected override void OnClosing(CancelEventArgs args)
    {
        args.Cancel = viewModel.IsBusy;
        base.OnClosing(args);
        if (!args.Cancel)
        {
            SaveSize();
        }
    }

    protected override void OnClosed(EventArgs args)
    {
        viewModel.PropertyChanged -= OnStageChanged;
        viewModel.ChangeCommitted -= OnChangeCommitted;
        base.OnClosed(args);
    }

    private void OnChangeCommitted(object? sender, EventArgs args) => DialogResult = true;

    private void OnEditTierNames(object sender, RoutedEventArgs args)
    {
        var editor = new TierNamesViewModel(viewModel.TierLabels, applyTierNames);
        if (new TierNamesWindow(editor, this).ShowDialog() == true && editor.CommittedCatalog is { } saved)
        {
            viewModel.CompleteConfigurationChange(saved);
        }
    }

    private void OnArrangeGenres(object sender, RoutedEventArgs args)
    {
        var editor = new GenreLayoutViewModel(viewModel.Catalog, applyNavigation);
        if (new GenreLayoutWindow(editor, this).ShowDialog() == true && editor.CommittedCatalog is { } saved)
        {
            viewModel.CompleteConfigurationChange(saved);
        }
    }

    private async void OnExportConfiguration(object sender, RoutedEventArgs args) =>
        await viewModel.RunConfigurationActionAsync(async () =>
            (null, await configuration.ExportAsync(this) is { } path ? $"Configuration exported to '{path}'." : null));

    private async void OnImportConfiguration(object sender, RoutedEventArgs args) =>
        await viewModel.RunConfigurationActionAsync(async () => (await configuration.ImportAsync(this), null));

    private async void OnResetConfiguration(object sender, RoutedEventArgs args) =>
        await viewModel.RunConfigurationActionAsync(async () => (await configuration.ResetAsync(this), null));

    private void RestoreSize(Window owner)
    {
        var area = WindowWorkArea.ForOwner(owner);
        MinWidth = Math.Min(MinWidth, area.Width);
        MinHeight = Math.Min(MinHeight, area.Height);
        var restored = WindowBoundsPlacement.FitSizeToWorkArea(
            userSettings.LoadUiState()?.ManageGenresWindowSize, area, MinWidth, MinHeight);
        Width = restored?.Width ?? Math.Min(Width, area.Width);
        Height = restored?.Height ?? Math.Min(Height, area.Height);
    }

    private void SaveSize()
    {
        var bounds = RestoreBounds;
        if (bounds.IsEmpty || !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height)
            || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        try
        {
            var state = userSettings.LoadUiState() ?? new StoredUiState();
            state.ManageGenresWindowSize = new StoredWindowSize(bounds.Width, bounds.Height);
            userSettings.SaveUiState(state);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An unavailable profile must not prevent the dialog from closing.
        }
    }

    private void OnStageChanged(object? sender, PropertyChangedEventArgs args)
    {
        FrameworkElement? target = args.PropertyName switch
        {
            nameof(ManageGenresViewModel.IsEditing) when viewModel.IsEditing => viewModel.IsEditingGenre ? GenreName : AddSourceFolder,
            nameof(ManageGenresViewModel.IsDeleting) when viewModel.IsDeleting => DeleteDestinationPicker,
            nameof(ManageGenresViewModel.IsReviewing) when viewModel.IsReviewing => ReviewList,
            nameof(ManageGenresViewModel.IsBrowsing) when viewModel.IsBrowsing => GenreList,
            _ => null
        };
        if (target is not null)
        {
            // Bindings may still be switching panels when the stage notification arrives.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (IsVisible && target.IsVisible && target.IsEnabled)
                {
                    target.Focus();
                }
            }));
        }
    }

    private void OnBrowseSource(object sender, RoutedEventArgs args)
    {
        if (sender is not FrameworkElement { DataContext: GenreSourceEditorRow row })
        {
            return;
        }

        var dialog = new OpenFolderDialog
        {
            Title = "Choose a genre source folder",
            InitialDirectory = AudioStorageRootBinding.TryNormalizeAbsolutePath(row.Path, out var path) ? path : null
        };
        if (dialog.ShowDialog(this) == true)
        {
            row.Path = dialog.FolderName;
        }
    }
}
