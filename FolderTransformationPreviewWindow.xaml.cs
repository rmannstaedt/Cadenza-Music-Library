using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

public partial class FolderTransformationPreviewWindow : Window
{
    private readonly AudioFolderTransformationPreviewViewModel viewModel;

    public FolderTransformationPreviewWindow(AudioFolderTransformationPreviewViewModel viewModel)
    {
        WindowResizeHitTarget.Attach(this);
        this.viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        viewModel.ReversePreviewRequested += OnReversePreviewRequested;
        Closed += OnClosed;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnEntriesGridPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid grid
            || FindVisualAncestor<DataGridRow>(e.OriginalSource as DependencyObject) is not { IsSelected: true })
        {
            return;
        }

        // WPF does not normally clear a DataGrid row when the selected row is clicked again.
        grid.SelectedItem = null;
        viewModel.SelectedEntry = null;
        e.Handled = true;
    }

    private static T? FindVisualAncestor<T>(DependencyObject? current)
        where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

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
