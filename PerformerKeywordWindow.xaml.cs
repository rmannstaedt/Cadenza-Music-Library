using System.Windows;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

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
