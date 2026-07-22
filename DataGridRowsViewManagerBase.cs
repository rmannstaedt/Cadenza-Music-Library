using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MusicLibrary;

internal abstract class DataGridRowsViewManagerBase<TRow>
    where TRow : class
{
    protected DataGridRowsViewManagerBase(DataGrid rowsGrid)
    {
        RowsGrid = rowsGrid;
    }

    protected DataGrid RowsGrid { get; }

    protected void SelectSingleRow(TRow row)
    {
        RowsGrid.SelectedItems.Clear();
        RowsGrid.SelectedItem = row;
    }

    protected int GetSelectedIndex()
    {
        return RowsGrid.SelectedItem is null
            ? -1
            : RowsGrid.Items.IndexOf(RowsGrid.SelectedItem);
    }

    protected int GetVisiblePageSize(double fallbackRowHeight)
    {
        if (FindDescendant<ScrollViewer>(RowsGrid) is not { } scrollViewer)
        {
            return 1;
        }

        var rowHeight = RowsGrid.SelectedItem is not null
            && RowsGrid.ItemContainerGenerator.ContainerFromItem(RowsGrid.SelectedItem) is DataGridRow selectedRow
            && selectedRow.ActualHeight > 0
                ? selectedRow.ActualHeight
                : fallbackRowHeight;

        return Math.Max(1, (int)Math.Floor(scrollViewer.ViewportHeight / Math.Max(1, rowHeight)));
    }

    protected double GetRowsViewportTop(ScrollViewer scrollViewer)
    {
        if (FindDescendant<DataGridColumnHeadersPresenter>(RowsGrid) is FrameworkElement headersPresenter)
        {
            var headerTop = headersPresenter.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
            return headerTop + headersPresenter.ActualHeight;
        }

        return 0;
    }

    protected void AlignRowToViewportTop(ScrollViewer scrollViewer, DataGridRow row)
    {
        var rowTop = row.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var targetOffset = scrollViewer.VerticalOffset + rowTop - GetRowsViewportTop(scrollViewer);
        scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
    }

    protected static T? FindDescendant<T>(DependencyObject dependencyObject)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(dependencyObject); index++)
        {
            var child = VisualTreeHelper.GetChild(dependencyObject, index);
            if (child is T match)
            {
                return match;
            }

            if (FindDescendant<T>(child) is { } descendant)
            {
                return descendant;
            }
        }

        return null;
    }
}
