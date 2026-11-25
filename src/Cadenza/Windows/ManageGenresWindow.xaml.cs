using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Cadenza.Application.Filesystem;
using Cadenza.Presentation.ViewModels;
using Microsoft.Win32;

namespace Cadenza;

// Hosts the genre workflow and handles WPF focus, modality, and folder picking.
public partial class ManageGenresWindow : Window
{
    private readonly ManageGenresViewModel viewModel;

    public ManageGenresWindow(ManageGenresViewModel viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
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
    }

    protected override void OnClosed(EventArgs args)
    {
        viewModel.PropertyChanged -= OnStageChanged;
        viewModel.ChangeCommitted -= OnChangeCommitted;
        base.OnClosed(args);
    }

    private void OnChangeCommitted(object? sender, EventArgs args) => DialogResult = true;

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
