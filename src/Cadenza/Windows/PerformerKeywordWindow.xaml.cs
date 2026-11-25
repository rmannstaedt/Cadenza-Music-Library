using System.Windows;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Lets the editor collect a reviewed set of performer keywords from saved suggestions.
public partial class PerformerKeywordWindow : Window
{
    // Binds the available and already selected keywords before the user confirms their choices.
    public PerformerKeywordWindow(PerformerKeywordSelectionViewModel viewModel)
    {
        WindowResizeHitTarget.Attach(this);
        DataContext = viewModel;
        InitializeComponent();
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
