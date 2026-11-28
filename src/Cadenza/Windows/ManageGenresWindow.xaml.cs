using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
    private readonly WpfGenreConfigurationActions configuration;

    internal ManageGenresWindow(ManageGenresViewModel viewModel, IUserSettingsStore userSettings, Window owner,
        WpfGenreConfigurationActions configuration)
    {
        this.viewModel = viewModel;
        this.userSettings = userSettings;
        this.configuration = configuration;
        InitializeComponent();
        Owner = owner;
        RestoreSize(owner);
        DataContext = viewModel;
        WindowResizeHitTarget.Attach(this);
        viewModel.PropertyChanged += OnStageChanged;
        viewModel.TierNames.PropertyChanged += OnTierReviewChanged;
        Loaded += (_, _) => GenreList.FocusSelection();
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
        viewModel.TierNames.PropertyChanged -= OnTierReviewChanged;
        base.OnClosed(args);
    }

    private async void OnExportConfiguration(object sender, RoutedEventArgs args) =>
        await viewModel.RunConfigurationActionAsync(async () =>
            (null, await configuration.ExportAsync(this) is { } path ? $"Source folders exported to '{path}'." : null));

    private async void OnImportConfiguration(object sender, RoutedEventArgs args) =>
        await RunConfigurationChangeAsync(() => configuration.ImportAsync(this), "Source folders imported.");

    private async void OnResetConfiguration(object sender, RoutedEventArgs args) =>
        await RunConfigurationChangeAsync(() => configuration.ResetAsync(this), "Original configuration restored.");

    private Task RunConfigurationChangeAsync(Func<Task<GenreCatalogSnapshot?>> show, string status) =>
        viewModel.RunConfigurationActionAsync(async () =>
        {
            var saved = await show();
            return (saved, saved is null ? null : status);
        });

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
        Action? focus = args.PropertyName switch
        {
            nameof(ManageGenresViewModel.IsEditingGenre) when viewModel.IsEditingGenre => () => FocusWhenVisible(GenreName),
            nameof(ManageGenresViewModel.IsDeleting) when viewModel.IsDeleting => () => FocusWhenVisible(DeleteDestinationPicker),
            nameof(ManageGenresViewModel.IsReviewing) when viewModel.IsReviewing => FocusChangeReview,
            nameof(ManageGenresViewModel.IsBrowsing) or nameof(ManageGenresViewModel.IsBusy)
                when viewModel.IsBrowsing && !viewModel.IsBusy => FocusCommittedSection,
            _ => null
        };
        if (focus is not null)
        {
            // Bindings may still be switching panels when the stage notification arrives.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, focus);
        }
    }

    private void OnTierReviewChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(TierNamesViewModel.IsReviewing))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                FocusWhenVisible(viewModel.TierNames.IsReviewing ? BackToTierNames : CuratedName)));
        }
    }

    private void FocusCommittedSection()
    {
        if (viewModel.NeedsRefresh)
        {
            FocusWhenVisible(ReloadSavedConfiguration);
        }
        else if (viewModel.ShowSavedOverview && Keyboard.FocusedElement is not TabItem)
        {
            GenreList.FocusSelection();
        }
    }

    private void FocusChangeReview()
    {
        var pane = viewModel.SelectedTab == GenreManagementTab.FoldersWithoutGenre ? FolderReviewPane : GenreReviewPane;
        if (pane.IsVisible)
        {
            pane.ApplyTemplate();
            if (pane.Template.FindName("ReviewList", pane) is FrameworkElement list)
            {
                FocusWhenVisible(list);
            }
        }
    }

    private static void FocusWhenVisible(FrameworkElement element)
    {
        if (element.IsVisible && element.IsEnabled)
        {
            element.Focus();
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
            Title = "Choose a source folder",
            InitialDirectory = AudioStorageRootBinding.TryNormalizeAbsolutePath(row.Path, out var path) ? path : null
        };
        if (dialog.ShowDialog(this) == true)
        {
            row.Path = dialog.FolderName;
        }
    }
}
