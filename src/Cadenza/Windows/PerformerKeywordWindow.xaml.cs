using System.Windows;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

public partial class PerformerKeywordWindow : Window
{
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
