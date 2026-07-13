using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

public partial class FolderTreePane : UserControl
{
    public FolderTreePane()
    {
        InitializeComponent();
        RowsGrid.AddHandler(
            Thumb.DragCompletedEvent,
            new DragCompletedEventHandler(OnColumnResizeCompleted),
            handledEventsToo: true);
    }

    private FolderTreePaneViewModel? ViewModel => DataContext as FolderTreePaneViewModel;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        foreach (var column in RowsGrid.Columns)
        {
            if (column.Header is string key
                && viewModel.ColumnWidths.TryGetValue(key, out var width))
            {
                column.Width = width;
            }
        }

        if (FindScrollViewer(RowsGrid) is { } scrollViewer)
        {
            scrollViewer.ScrollToVerticalOffset(viewModel.VerticalOffset);
            scrollViewer.ScrollToHorizontalOffset(viewModel.HorizontalOffset);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel && FindScrollViewer(RowsGrid) is { } scrollViewer)
        {
            viewModel.VerticalOffset = scrollViewer.VerticalOffset;
            viewModel.HorizontalOffset = scrollViewer.HorizontalOffset;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel?.SetSelectedRows(RowsGrid.SelectedItems.Cast<FolderTreeRowViewModel>());
    }

    private void OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject)?.Item
            is FolderTreeRowViewModel row)
        {
            ViewModel?.RequestOpenRow(row);
        }
    }

    private void OnColumnResizeCompleted(object sender, DragCompletedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        foreach (var column in RowsGrid.Columns)
        {
            if (column.Header is string key)
            {
                viewModel.SaveColumnWidth(key, column.ActualWidth);
            }
        }
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer scrollViewer)
        {
            return scrollViewer;
        }

        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); index++)
        {
            if (FindScrollViewer(System.Windows.Media.VisualTreeHelper.GetChild(root, index)) is { } result)
            {
                return result;
            }
        }

        return null;
    }

    private static T? FindAncestor<T>(DependencyObject? source)
        where T : DependencyObject
    {
        while (source is not null)
        {
            if (source is T match)
            {
                return match;
            }

            source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        }

        return null;
    }
}
