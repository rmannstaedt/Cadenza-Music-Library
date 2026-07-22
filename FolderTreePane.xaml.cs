using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

public partial class FolderTreePane : UserControl
{
    private readonly FolderTreeRowsGridViewManager rowsGridViewManager;

    public FolderTreePane()
    {
        InitializeComponent();
        rowsGridViewManager = new FolderTreeRowsGridViewManager(RowsGrid);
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

        viewModel.SelectionRequested -= OnSelectionRequested;
        viewModel.SelectionRequested += OnSelectionRequested;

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

        ApplySortDirections(viewModel);
        ApplyPendingSelection(viewModel);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        viewModel.SelectionRequested -= OnSelectionRequested;
        if (FindScrollViewer(RowsGrid) is { } scrollViewer)
        {
            viewModel.VerticalOffset = scrollViewer.VerticalOffset;
            viewModel.HorizontalOffset = scrollViewer.HorizontalOffset;
        }
    }

    private void OnSelectionRequested(object? sender, EventArgs e)
    {
        if (sender is FolderTreePaneViewModel viewModel)
        {
            ApplyPendingSelection(viewModel);
        }
    }

    private void ApplyPendingSelection(FolderTreePaneViewModel viewModel)
    {
        if (!viewModel.TryTakePendingSelection(out var row) || row is null)
        {
            return;
        }

        _ = Dispatcher.BeginInvoke(
            () =>
            {
                rowsGridViewManager.SelectAndAlignGroupAtTop(row, focusGrid: true);
            },
            DispatcherPriority.Loaded);
    }

    private void OnPanePreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (RowsGrid.IsKeyboardFocusWithin && rowsGridViewManager.HandleNavigationKey(e))
        {
            e.Handled = true;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel?.SetSelectedRows(RowsGrid.SelectedItems.Cast<FolderTreeRowViewModel>());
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

    private void OnSorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        if (ViewModel is not { } viewModel
            || string.IsNullOrWhiteSpace(e.Column.SortMemberPath))
        {
            return;
        }

        viewModel.SortRowsByColumn(e.Column.SortMemberPath);
        ApplySortDirections(viewModel);
    }

    private void ApplySortDirections(FolderTreePaneViewModel viewModel)
    {
        foreach (var column in RowsGrid.Columns)
        {
            column.SortDirection = string.Equals(
                column.SortMemberPath,
                viewModel.ActiveSortColumnName,
                StringComparison.Ordinal)
                    ? viewModel.ActiveSortDirection
                    : null;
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

}
