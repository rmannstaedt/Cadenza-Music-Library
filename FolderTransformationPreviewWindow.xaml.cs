using System.Windows;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

public partial class FolderTransformationPreviewWindow : Window
{
    private readonly AudioFolderTransformationPreviewViewModel viewModel;

    public FolderTransformationPreviewWindow(AudioFolderTransformationPreviewViewModel viewModel)
    {
        this.viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        viewModel.ReversePreviewRequested += OnReversePreviewRequested;
        Closed += OnClosed;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnReversePreviewRequested(
        object? sender,
        AudioFolderTransformationReversePreviewRequestedEventArgs e)
    {
        var reverseWindow = new FolderTransformationPreviewWindow(e.Preview)
        {
            Owner = this
        };
        reverseWindow.ShowDialog();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        viewModel.ReversePreviewRequested -= OnReversePreviewRequested;
        Closed -= OnClosed;
    }
}
