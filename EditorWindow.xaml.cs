using System.ComponentModel;
using System.Windows;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

public partial class EditorWindow : Window
{
    private readonly DiscEditorWorkspaceViewModel viewModel;
    private bool closingFromViewModel;

    public EditorWindow(DiscEditorWorkspaceViewModel viewModel)
    {
        this.viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        ContentRendered += OnContentRendered;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    public void CloseFromViewModel()
    {
        closingFromViewModel = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        viewModel.PropertyChanged -= OnViewModelPropertyChanged;

        if (!closingFromViewModel && viewModel.IsEditorOpen && viewModel.CancelCommand.CanExecute(null))
        {
            e.Cancel = true;
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            viewModel.CancelCommand.Execute(null);
            return;
        }

        base.OnClosing(e);
    }

    private void OnContentRendered(object? sender, EventArgs e)
    {
        FocusInitialField();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DiscEditorWorkspaceViewModel.ShouldFocusDiscTitle)
            or nameof(DiscEditorWorkspaceViewModel.ShouldFocusTrackTitle))
        {
            Dispatcher.InvokeAsync(FocusInitialField);
        }
    }

    private void FocusInitialField()
    {
        if (viewModel.ShouldFocusDiscTitle)
        {
            DiscTitleBox.Focus();
            DiscTitleBox.SelectAll();
            return;
        }

        if (viewModel.ShouldFocusTrackTitle)
        {
            TrackTitleBox.Focus();
            TrackTitleBox.SelectAll();
        }
    }
}
