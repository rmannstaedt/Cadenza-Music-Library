using System.Windows;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Hosts the managed-notes review and write result without owning the filesystem action.
public partial class ManagedNotesPreviewWindow : Window
{
    // Displays the prepared managed-notes view model and its explicit execution command.
    public ManagedNotesPreviewWindow(ManagedNotesPreviewViewModel viewModel)
    {
        WindowResizeHitTarget.Attach(this);
        DataContext = viewModel;
        InitializeComponent();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
