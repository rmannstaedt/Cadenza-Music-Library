using System.Windows;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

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
