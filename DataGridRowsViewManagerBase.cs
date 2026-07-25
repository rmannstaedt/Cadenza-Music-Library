using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MusicLibrary;

internal abstract class DataGridRowsViewManagerBase<TRow>
    where TRow : class
{
    private const int MaximumBoundaryPositionAttempts = 6;
    private const int RequiredDelayedBoundaryStablePasses = 2;
    private int positioningGeneration;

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
        var rowHeight = RowsGrid.SelectedItem is not null
            && RowsGrid.ItemContainerGenerator.ContainerFromItem(RowsGrid.SelectedItem) is DataGridRow selectedRow
            && selectedRow.ActualHeight > 0
                ? selectedRow.ActualHeight
                : configuredRowHeight;

        return Math.Max(1, (int)Math.Floor(scrollViewer.ViewportHeight / Math.Max(1, rowHeight)));
    }

    protected int BeginPositionOperation()
    {
        OnPositionOperationStarting();

        unchecked
        {
            positioningGeneration++;
        }

        return positioningGeneration;
    }

    protected bool IsCurrentPositionOperation(int generation) =>
        generation == positioningGeneration;

    protected virtual void OnPositionOperationStarting()
    {
    }

    protected void SelectAndPositionBoundaryRow(
        TRow row,
        DataGridRowViewportBoundary boundary,
        bool focusGrid,
        bool resetHorizontalOffset)
    {
        var generation = BeginPositionOperation();
        var currentHorizontalOffset = FindDescendant<ScrollViewer>(RowsGrid)?.HorizontalOffset ?? 0;
        var targetHorizontalOffset = resetHorizontalOffset ? 0 : currentHorizontalOffset;
        CompleteSingleRowSelection(row, focusGrid);
        TryPositionBoundaryRow(
            row,
            boundary,
            focusGrid,
            targetHorizontalOffset,
            generation,
            attempt: 1,
            delayedStablePass: 0);
    }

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

    private void TryPositionBoundaryRow(
        TRow row,
        DataGridRowViewportBoundary boundary,
        bool focusGrid,
        double targetHorizontalOffset,
        int generation,
        int attempt,
        int delayedStablePass)
    {
        if (!IsCurrentPositionOperation(generation)
            || (attempt > 1 && (!RowsGrid.IsLoaded || !RowsGrid.IsVisible)))
        {
            return;
        }

        try
        {
            RowsGrid.UpdateLayout();
            if (FindDescendant<ScrollViewer>(RowsGrid) is not { } scrollViewer)
            {
                RowsGrid.ScrollIntoView(row);
                CompleteSingleRowSelection(row, focusGrid);
                return;
            }

            if (delayedStablePass > 0
                && IsBoundaryPositionStable(
                    scrollViewer,
                    row,
                    boundary,
                    targetHorizontalOffset))
            {
                if (delayedStablePass >= RequiredDelayedBoundaryStablePasses)
                {
                    return;
                }

                ScheduleBoundaryPositionPass(
                    row,
                    boundary,
                    focusGrid,
                    targetHorizontalOffset,
                    generation,
                    attempt + 1,
                    delayedStablePass + 1);
                return;
            }

            if (!Equals(RowsGrid.SelectedItem, row)
                || !Equals(RowsGrid.CurrentCell.Item, row))
            {
                CompleteSingleRowSelection(row, focusGrid);
            }

            if (boundary == DataGridRowViewportBoundary.Start)
            {
                scrollViewer.ScrollToTop();
            }
            else
            {
                scrollViewer.ScrollToBottom();
            }

            RowsGrid.UpdateLayout();
            RowsGrid.ScrollIntoView(row);
            RowsGrid.UpdateLayout();

            if (boundary == DataGridRowViewportBoundary.End)
            {
                AlignRowToViewportBottom(scrollViewer, row);
                RowsGrid.UpdateLayout();
            }

            scrollViewer.ScrollToHorizontalOffset(targetHorizontalOffset);
            RowsGrid.UpdateLayout();
            if (IsBoundaryPositionStable(
                scrollViewer,
                row,
                boundary,
                targetHorizontalOffset))
            {
                delayedStablePass = 1;
            }
            else
            {
                delayedStablePass = 0;
            }
        }
        catch (InvalidOperationException)
        {
            // Pixel virtualization can recycle a realized row between layout and
            // coordinate measurement. The next bounded pass realizes it again.
            delayedStablePass = 0;
        }

        if (attempt >= MaximumBoundaryPositionAttempts)
        {
            return;
        }

        ScheduleBoundaryPositionPass(
            row,
            boundary,
            focusGrid,
            targetHorizontalOffset,
            generation,
            attempt + 1,
            delayedStablePass);
    }

    private void ScheduleBoundaryPositionPass(
        TRow row,
        DataGridRowViewportBoundary boundary,
        bool focusGrid,
        double targetHorizontalOffset,
        int generation,
        int attempt,
        int delayedStablePass)
    {
        RowsGrid.Dispatcher.InvokeAsync(
            () => TryPositionBoundaryRow(
                row,
                boundary,
                focusGrid,
                targetHorizontalOffset,
                generation,
                attempt,
                delayedStablePass),
            DispatcherPriority.ContextIdle);
    }

    private void AlignRowToViewportBottom(ScrollViewer scrollViewer, TRow row)
    {
        if (RowsGrid.ItemContainerGenerator.ContainerFromItem(row) is not DataGridRow dataGridRow)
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

    private bool IsBoundaryPositionStable(
        ScrollViewer scrollViewer,
        TRow row,
        DataGridRowViewportBoundary boundary,
        double targetHorizontalOffset)
    {
        if (!Equals(RowsGrid.SelectedItem, row)
            || !Equals(RowsGrid.CurrentCell.Item, row)
            || RowsGrid.ItemContainerGenerator.ContainerFromItem(row) is not DataGridRow dataGridRow)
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

    private static IEnumerable<T> FindDescendants<T>(DependencyObject dependencyObject)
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
