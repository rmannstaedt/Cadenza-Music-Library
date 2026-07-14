using System.Windows;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

public partial class FolderTransformationPreviewWindow : Window
{
    public FolderTransformationPreviewWindow(AudioFolderTransformationPreviewViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
