using System.Windows;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

public partial class ManagedNotesPreviewWindow : Window
{
    public ManagedNotesPreviewWindow(ManagedNotesPreviewViewModel viewModel)
    {
        WindowResizeHitTarget.Attach(this);
        DataContext = viewModel;
        InitializeComponent();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
