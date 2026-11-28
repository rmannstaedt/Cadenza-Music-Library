using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Cadenza;

// Shares current-cell selection, viewport measurement, and boundary positioning between catalog and physical grids.
internal abstract class DataGridRowsViewManagerBase<TRow>
    where TRow : class
{
    private readonly DataGridPositioningCoordinator<TRow> positioningCoordinator;

    protected DataGridRowsViewManagerBase(DataGrid rowsGrid)
    {
        RowsGrid = rowsGrid;
        positioningCoordinator = new DataGridPositioningCoordinator<TRow>(rowsGrid);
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

    protected bool TryGetVerticalNavigationRequest(
        KeyEventArgs e,
        int currentIndex,
        double fallbackRowHeight,
        out DataGridVerticalNavigationRequest request)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var missingSelectionOriginIndex = currentIndex < 0
            ? GetTopmostVisibleItemIndex()
            : currentIndex;

        return DataGridVerticalNavigation.TryResolve(
            key,
            e.KeyboardDevice.Modifiers,
            RowsGrid.Items.Count,
            currentIndex,
            missingSelectionOriginIndex,
            GetVisiblePageSize(fallbackRowHeight),
            out request);
    }

    protected int GetVisiblePageSize(double fallbackRowHeight)
    {
        if (FindDescendant<ScrollViewer>(RowsGrid) is not { } scrollViewer)
        {
            return 1;
        }

        var configuredRowHeight = !double.IsNaN(RowsGrid.RowHeight) && RowsGrid.RowHeight > 0
            ? RowsGrid.RowHeight
            : fallbackRowHeight;
        var rowHeight = RowsGrid.SelectedItem is TRow selectedItem
            && TryGetRealizedRow(selectedItem, out var selectedRow)
            && selectedRow.ActualHeight > 0
                ? selectedRow.ActualHeight
                : configuredRowHeight;

        return Math.Max(1, (int)Math.Floor(scrollViewer.ViewportHeight / Math.Max(1, rowHeight)));
    }

    // Submits a grid-specific positioning predicate through the common layout coordinator.
    protected Task<bool> StartPositionOperation(
        TRow row,
        Action prepare,
        Func<bool> tryPosition,
        bool retainBringIntoViewGuard = true,
        CancellationToken cancellationToken = default)
    {
        OnPositionOperationStarting();
        return positioningCoordinator.Start(
            row,
            prepare,
            tryPosition,
            retainBringIntoViewGuard,
            cancellationToken);
    }

    protected void CancelPositionOperation()
    {
        OnPositionOperationStarting();
        positioningCoordinator.CancelCurrent();
    }

    protected virtual void OnPositionOperationStarting()
    {
    }

    // Selects a boundary row and verifies its measured placement after WPF has realized it.
    protected void SelectAndPositionBoundaryRow(
        TRow row,
        DataGridRowViewportBoundary boundary,
        bool focusGrid,
        bool resetHorizontalOffset)
    {
        var currentHorizontalOffset = FindDescendant<ScrollViewer>(RowsGrid)?.HorizontalOffset ?? 0;
        var targetHorizontalOffset = resetHorizontalOffset ? 0 : currentHorizontalOffset;
        _ = StartPositionOperation(
            row,
            () => CompleteSingleRowSelection(row, focusGrid),
            () => TryPositionBoundaryRow(
                row,
                boundary,
                targetHorizontalOffset));
    }

    // Sets full-row selection and the current cell before final scrolling can be confirmed.
    protected void CompleteSingleRowSelection(TRow row, bool focusGrid)
    {
        if (focusGrid)
        {
            RowsGrid.Focus();
        }

        SelectSingleRow(row);
        RowsGrid.Items.MoveCurrentTo(row);

        var firstVisibleColumn = RowsGrid.Columns.FirstOrDefault(
            column => column.Visibility == Visibility.Visible);
        if (firstVisibleColumn is not null)
        {
            RowsGrid.CurrentCell = new DataGridCellInfo(row, firstVisibleColumn);
        }

        RowsGrid.UpdateLayout();
    }

    protected double GetRowsViewportTop(ScrollViewer scrollViewer)
    {
        if (FindDescendant<ScrollContentPresenter>(RowsGrid) is FrameworkElement scrollContent)
        {
            return scrollContent.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        }

        if (FindDescendant<DataGridColumnHeadersPresenter>(RowsGrid) is FrameworkElement headersPresenter)
        {
            var headerTop = headersPresenter.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
            return headerTop + headersPresenter.ActualHeight;
        }

        return 0;
    }

    protected double GetRowsViewportBottom(ScrollViewer scrollViewer)
    {
        if (FindDescendant<ScrollContentPresenter>(RowsGrid) is FrameworkElement scrollContent)
        {
            var contentTop = scrollContent.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
            return contentTop + scrollContent.ActualHeight;
        }

        return scrollViewer.ActualHeight;
    }

    protected void AlignRowToViewportTop(ScrollViewer scrollViewer, DataGridRow row)
    {
        var rowTop = row.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var targetOffset = scrollViewer.VerticalOffset + rowTop - GetRowsViewportTop(scrollViewer);
        scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
    }

    protected bool TryGetRealizedRow(TRow item, out DataGridRow row)
    {
        return DataGridRowRealization.TryGet(RowsGrid, item, out row);
    }

    private int GetTopmostVisibleItemIndex()
    {
        if (FindDescendant<ScrollViewer>(RowsGrid) is not { } scrollViewer)
        {
            return 0;
        }

        var viewportTop = GetRowsViewportTop(scrollViewer);
        var topmostIndex = -1;
        var topmostPosition = double.PositiveInfinity;

        foreach (var row in FindDescendants<DataGridRow>(RowsGrid))
        {
            var rowTop = row.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
            var rowBottom = rowTop + row.ActualHeight;
            if (rowBottom <= viewportTop)
            {
                continue;
            }

            var itemIndex = RowsGrid.ItemContainerGenerator.IndexFromContainer(row);
            if (itemIndex >= 0 && rowTop < topmostPosition)
            {
                topmostIndex = itemIndex;
                topmostPosition = rowTop;
            }
        }

        return topmostIndex >= 0 ? topmostIndex : 0;
    }

    // Advances to the edge and uses the realized boundary row to finish exact positioning.
    private bool TryPositionBoundaryRow(
        TRow row,
        DataGridRowViewportBoundary boundary,
        double targetHorizontalOffset)
    {
        RowsGrid.UpdateLayout();
        if (FindDescendant<ScrollViewer>(RowsGrid) is not { } scrollViewer)
        {
            RowsGrid.ScrollIntoView(row);
            return false;
        }

        if (boundary == DataGridRowViewportBoundary.Start)
        {
            scrollViewer.ScrollToTop();
        }
        else
        {
            scrollViewer.ScrollToBottom();
        }

        RowsGrid.ScrollIntoView(row);
        if (boundary == DataGridRowViewportBoundary.End)
        {
            AlignRowToViewportBottom(scrollViewer, row);
        }

        scrollViewer.ScrollToHorizontalOffset(targetHorizontalOffset);
        RowsGrid.UpdateLayout();
        return IsBoundaryPositionStable(
            scrollViewer,
            row,
            boundary,
            targetHorizontalOffset);
    }

    private void AlignRowToViewportBottom(ScrollViewer scrollViewer, TRow row)
    {
        if (!TryGetRealizedRow(row, out var dataGridRow))
        {
            return;
        }

        var rowBottom = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y
            + dataGridRow.ActualHeight;
        var targetOffset = scrollViewer.VerticalOffset
            + rowBottom
            - GetRowsViewportBottom(scrollViewer);
        scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
    }

    // Checks the requested edge geometry and horizontal position before reporting a stable boundary.
    private bool IsBoundaryPositionStable(
        ScrollViewer scrollViewer,
        TRow row,
        DataGridRowViewportBoundary boundary,
        double targetHorizontalOffset)
    {
        if (!ReferenceEquals(RowsGrid.SelectedItem, row)
            || !ReferenceEquals(RowsGrid.CurrentCell.Item, row)
            || !TryGetRealizedRow(row, out var dataGridRow))
        {
            return false;
        }

        var rowTop = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var rowBottom = rowTop + dataGridRow.ActualHeight;
        if (Math.Abs(scrollViewer.HorizontalOffset - targetHorizontalOffset) > 1)
        {
            return false;
        }

        if (boundary == DataGridRowViewportBoundary.Start)
        {
            return scrollViewer.VerticalOffset <= 1
                && rowTop >= GetRowsViewportTop(scrollViewer) - 1;
        }

        return Math.Abs(rowBottom - GetRowsViewportBottom(scrollViewer)) <= 2;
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

    protected static IEnumerable<T> FindDescendants<T>(DependencyObject dependencyObject)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(dependencyObject); index++)
        {
            var child = VisualTreeHelper.GetChild(dependencyObject, index);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in FindDescendants<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
