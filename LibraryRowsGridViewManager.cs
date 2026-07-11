using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MusicLibrary.Application.Models;

namespace MusicLibrary;

internal sealed class LibraryRowsGridViewManager
{
    private const double SingleGroupedHeaderReserve = 22;
    private const double NestedGroupedHeaderReserve = 38;
    private readonly DataGrid libraryRowsGrid;
    private readonly Func<LibraryViewRow?> getSelectedRow;
    private readonly Func<bool> shouldPreserveGroupHeaders;
    private DispatcherOperation? pendingViewportReset;
    private int positioningGeneration;
    private int? rangeSelectionAnchorIndex;
    private int? rangeSelectionEndIndex;
    private bool isApplyingRangeSelection;

    public LibraryRowsGridViewManager(
        DataGrid libraryRowsGrid,
        Func<LibraryViewRow?> getSelectedRow,
        Func<bool> shouldPreserveGroupHeaders)
    {
        this.libraryRowsGrid = libraryRowsGrid;
        this.getSelectedRow = getSelectedRow;
        this.shouldPreserveGroupHeaders = shouldPreserveGroupHeaders;
    }

    public void ScheduleViewportReset()
    {
        CancelPendingViewportReset();
        pendingViewportReset = libraryRowsGrid.Dispatcher.InvokeAsync(
            ResetViewport,
            DispatcherPriority.Loaded);
    }

    public void CancelPendingViewportReset()
    {
        if (pendingViewportReset?.Status == DispatcherOperationStatus.Pending)
        {
            pendingViewportReset.Abort();
        }

        pendingViewportReset = null;
    }

    public void FocusAndPositionSelectedRow()
    {
        libraryRowsGrid.Dispatcher.InvokeAsync(
            () =>
            {
                libraryRowsGrid.Focus();

                if (libraryRowsGrid.SelectedItem is LibraryViewRow row)
                {
                    PositionRow(
                        row,
                        LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext,
                        selectAfterPosition: false);
                }
            },
            DispatcherPriority.ContextIdle);
    }

    public bool HandleNavigationKey(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key is Key.LeftShift or Key.RightShift)
        {
            return false;
        }

        var isKeyboardRangeSelection = (e.KeyboardDevice.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift
            && (key is Key.Up or Key.Down);

        if (FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer)
        {
            return false;
        }

        CancelPendingViewportReset();

        if (isKeyboardRangeSelection)
        {
            SelectKeyboardRange(key == Key.Up ? -1 : 1);
            return true;
        }

        ResetRangeSelection();

        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (key == Key.Home)
            {
                SelectRowAt(0, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);
                scrollViewer.ScrollToLeftEnd();
                return true;
            }

            if (key == Key.End)
            {
                SelectRowAt(libraryRowsGrid.Items.Count - 1, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);
                scrollViewer.ScrollToLeftEnd();
                return true;
            }
        }

        switch (key)
        {
            case Key.Up:
                SelectAdjacentRow(-1, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);
                return true;
            case Key.Down:
                SelectAdjacentRow(1, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);
                return true;
            case Key.Home:
                SelectRowAt(0, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);
                return true;
            case Key.End:
                SelectRowAt(libraryRowsGrid.Items.Count - 1, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);
                return true;
            case Key.Left:
                ScrollHorizontally(scrollViewer, -1);
                return true;
            case Key.Right:
                ScrollHorizontally(scrollViewer, 1);
                return true;
            case Key.PageUp:
                SelectAdjacentRow(-GetVisibleRowPageSize(scrollViewer), LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);
                return true;
            case Key.PageDown:
                SelectAdjacentRow(GetVisibleRowPageSize(scrollViewer), LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);
                return true;
            default:
                return false;
        }
    }

    public void NotifySelectionChanged()
    {
        if (!isApplyingRangeSelection)
        {
            ResetRangeSelection();
        }
    }

    public void ResetRangeSelection()
    {
        rangeSelectionAnchorIndex = null;
        rangeSelectionEndIndex = null;
    }

    public bool SelectRangeToRow(LibraryViewRow row)
    {
        var rowIndex = GetDisplayedRowIndex(row);

        if (rowIndex < 0)
        {
            return false;
        }

        CancelPendingViewportReset();
        SelectRangeToIndex(rowIndex);
        libraryRowsGrid.Focus();
        return true;
    }

    public void SelectAndPositionRowForJump(LibraryViewRow row, bool focusGrid = false)
    {
        libraryRowsGrid.Dispatcher.InvokeAsync(
            () =>
            {
                PositionRow(row, LibraryRowsGridRowPosition.AlignToTop, selectAfterPosition: true);

                if (focusGrid)
                {
                    libraryRowsGrid.Focus();
                }
            },
            DispatcherPriority.Loaded);
    }

    public void PositionRowWithoutSelectionChange(LibraryViewRow row)
    {
        libraryRowsGrid.Dispatcher.InvokeAsync(
            () =>
            {
                CancelPendingViewportReset();
                PositionRow(row, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext, selectAfterPosition: false);
            },
            DispatcherPriority.Loaded);
    }

    public void RestoreSingleRowSelection(LibraryViewRow row, bool focusGrid)
    {
        libraryRowsGrid.Dispatcher.InvokeAsync(
            () =>
            {
                PositionRow(row, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext, selectAfterPosition: false);
                libraryRowsGrid.Dispatcher.InvokeAsync(
                    () =>
                    {
                        libraryRowsGrid.SelectedItems.Clear();
                        libraryRowsGrid.SelectedItem = row;
                        libraryRowsGrid.SelectedItems.Add(row);

                        if (focusGrid)
                        {
                            libraryRowsGrid.Focus();
                        }
                    },
                    DispatcherPriority.ContextIdle);
            },
            DispatcherPriority.Loaded);
    }

    private void ResetViewport()
    {
        pendingViewportReset = null;
        libraryRowsGrid.UpdateLayout();

        if (FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer)
        {
            return;
        }

        scrollViewer.ScrollToLeftEnd();
        scrollViewer.ScrollToTop();
    }

    private void SelectAdjacentRow(int offset, LibraryRowsGridRowPosition rowPosition)
    {
        if (libraryRowsGrid.Items.Count == 0)
        {
            return;
        }

        var currentIndex = GetAdjacentNavigationOriginIndex(offset);
        var nextIndex = Math.Clamp(currentIndex + offset, 0, libraryRowsGrid.Items.Count - 1);

        SelectRowAt(nextIndex, rowPosition);
    }

    private void SelectKeyboardRange(int offset)
    {
        if (libraryRowsGrid.Items.Count == 0)
        {
            return;
        }

        var currentIndex = GetDisplayedSelectedRowIndex();
        rangeSelectionAnchorIndex ??= currentIndex;
        rangeSelectionEndIndex ??= currentIndex;

        var nextIndex = Math.Clamp(
            rangeSelectionEndIndex.Value + offset,
            0,
            libraryRowsGrid.Items.Count - 1);

        SelectRangeToIndex(nextIndex);
    }

    private void SelectRangeToIndex(int targetIndex)
    {
        rangeSelectionAnchorIndex ??= GetDisplayedSelectedRowIndex();

        var nextIndex = Math.Clamp(targetIndex, 0, libraryRowsGrid.Items.Count - 1);

        if (libraryRowsGrid.Items[nextIndex] is not LibraryViewRow activeRow)
        {
            return;
        }

        rangeSelectionEndIndex = nextIndex;
        var firstIndex = Math.Min(rangeSelectionAnchorIndex.Value, nextIndex);
        var lastIndex = Math.Max(rangeSelectionAnchorIndex.Value, nextIndex);

        isApplyingRangeSelection = true;
        try
        {
            libraryRowsGrid.SelectedItems.Clear();
            libraryRowsGrid.SelectedItem = activeRow;

            for (var index = firstIndex; index <= lastIndex; index++)
            {
                if (index != nextIndex && libraryRowsGrid.Items[index] is LibraryViewRow row)
                {
                    libraryRowsGrid.SelectedItems.Add(row);
                }
            }
        }
        finally
        {
            isApplyingRangeSelection = false;
        }

        PositionRow(
            activeRow,
            LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext,
            selectAfterPosition: false);
    }

    private int GetAdjacentNavigationOriginIndex(int offset)
    {
        if (libraryRowsGrid.SelectedItems.Count <= 1)
        {
            return GetDisplayedSelectedRowIndex();
        }

        var selectedIndexes = libraryRowsGrid.SelectedItems
            .OfType<LibraryViewRow>()
            .Select(GetDisplayedRowIndex)
            .Where(index => index >= 0)
            .ToArray();

        if (selectedIndexes.Length == 0)
        {
            return GetDisplayedSelectedRowIndex();
        }

        return offset < 0 ? selectedIndexes.Min() : selectedIndexes.Max();
    }

    private void SelectRowAt(int index, LibraryRowsGridRowPosition rowPosition)
    {
        if (libraryRowsGrid.Items.Count == 0)
        {
            return;
        }

        var nextIndex = Math.Clamp(index, 0, libraryRowsGrid.Items.Count - 1);

        if (libraryRowsGrid.Items[nextIndex] is LibraryViewRow row)
        {
            PositionRow(row, rowPosition, selectAfterPosition: true);
            return;
        }

        libraryRowsGrid.SelectedIndex = nextIndex;
        libraryRowsGrid.ScrollIntoView(libraryRowsGrid.SelectedItem);
    }

    private int GetDisplayedSelectedRowIndex()
    {
        var selectedRow = libraryRowsGrid.SelectedItem as LibraryViewRow ?? getSelectedRow();

        if (selectedRow is null)
        {
            return 0;
        }

        for (var index = 0; index < libraryRowsGrid.Items.Count; index++)
        {
            if (libraryRowsGrid.Items[index] is LibraryViewRow row
                && HasSameRowIdentity(row, selectedRow))
            {
                return index;
            }
        }

        return 0;
    }

    private void PositionRow(
        LibraryViewRow row,
        LibraryRowsGridRowPosition rowPosition,
        bool selectAfterPosition)
    {
        var generation = BeginPositionOperation();

        if (shouldPreserveGroupHeaders())
        {
            if (rowPosition == LibraryRowsGridRowPosition.AlignToTop)
            {
                PositionGroupedRowAtTop(row, generation, selectAfterPosition);
                return;
            }

            EnsureGroupedRowVisibleWithContext(row, generation, selectAfterPosition);
            return;
        }

        if (rowPosition == LibraryRowsGridRowPosition.AlignToTop)
        {
            PositionFlatRowAtTop(row);
            if (selectAfterPosition)
            {
                libraryRowsGrid.SelectedItem = row;
            }

            return;
        }

        libraryRowsGrid.ScrollIntoView(row);
        if (selectAfterPosition)
        {
            libraryRowsGrid.SelectedItem = row;
        }
    }

    private void PositionGroupedRowAtTop(LibraryViewRow row, int generation, bool selectAfterPosition)
    {
        if (FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer)
        {
            if (selectAfterPosition)
            {
                libraryRowsGrid.SelectedItem = row;
            }

            return;
        }

        libraryRowsGrid.ScrollIntoView(row);
        libraryRowsGrid.UpdateLayout();
        if (TryAlignGroupedRowBelowHeaders(scrollViewer, row))
        {
            libraryRowsGrid.UpdateLayout();
            if (selectAfterPosition)
            {
                libraryRowsGrid.SelectedItem = row;
            }

            return;
        }

        libraryRowsGrid.Dispatcher.InvokeAsync(
            () => CompleteGroupedTopPosition(row, scrollViewer, generation, selectAfterPosition),
            DispatcherPriority.Render);
    }

    private void CompleteGroupedTopPosition(
        LibraryViewRow row,
        ScrollViewer scrollViewer,
        int generation,
        bool selectAfterPosition)
    {
        if (generation != positioningGeneration)
        {
            return;
        }

        libraryRowsGrid.ScrollIntoView(row);
        libraryRowsGrid.UpdateLayout();
        if (!TryAlignGroupedRowBelowHeaders(scrollViewer, row))
        {
            return;
        }

        libraryRowsGrid.UpdateLayout();
        if (selectAfterPosition)
        {
            libraryRowsGrid.SelectedItem = row;
        }
    }

    private void EnsureGroupedRowVisibleWithContext(LibraryViewRow row, int generation, bool selectAfterPosition)
    {
        if (FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer)
        {
            if (selectAfterPosition)
            {
                libraryRowsGrid.SelectedItem = row;
            }

            return;
        }

        libraryRowsGrid.ScrollIntoView(row);
        libraryRowsGrid.UpdateLayout();
        if (TryEnsureGroupedRowHeaderContext(scrollViewer, row))
        {
            libraryRowsGrid.UpdateLayout();
            if (selectAfterPosition)
            {
                libraryRowsGrid.SelectedItem = row;
            }

            return;
        }

        libraryRowsGrid.Dispatcher.InvokeAsync(
            () => CompleteGroupedContextPosition(row, scrollViewer, generation, selectAfterPosition),
            DispatcherPriority.Render);
    }

    private void CompleteGroupedContextPosition(
        LibraryViewRow row,
        ScrollViewer scrollViewer,
        int generation,
        bool selectAfterPosition)
    {
        if (generation != positioningGeneration)
        {
            return;
        }

        libraryRowsGrid.ScrollIntoView(row);
        libraryRowsGrid.UpdateLayout();
        if (!TryEnsureGroupedRowHeaderContext(scrollViewer, row))
        {
            return;
        }

        libraryRowsGrid.UpdateLayout();
        if (selectAfterPosition)
        {
            libraryRowsGrid.SelectedItem = row;
        }
    }

    private int BeginPositionOperation()
    {
        unchecked
        {
            positioningGeneration++;
        }

        return positioningGeneration;
    }

    private void PositionFlatRowAtTop(LibraryViewRow row)
    {
        libraryRowsGrid.ScrollIntoView(row);
        libraryRowsGrid.UpdateLayout();

        if (FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer)
        {
            libraryRowsGrid.SelectedItem = row;
            return;
        }

        AlignRowToTop(scrollViewer, row);
        libraryRowsGrid.UpdateLayout();
        libraryRowsGrid.SelectedItem = row;
    }

    private bool TryAlignGroupedRowBelowHeaders(ScrollViewer scrollViewer, LibraryViewRow row)
    {
        if (libraryRowsGrid.ItemContainerGenerator.ContainerFromItem(row) is not DataGridRow dataGridRow)
        {
            return false;
        }

        var rowTop = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var targetOffset = scrollViewer.VerticalOffset
            + rowTop
            - GetRowsViewportTop(scrollViewer)
            - GetGroupedHeaderReserve(row);

        scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
        return true;
    }

    private bool TryEnsureGroupedRowHeaderContext(ScrollViewer scrollViewer, LibraryViewRow row)
    {
        var anchorRow = GetGroupedContextAnchor(row);

        if (libraryRowsGrid.ItemContainerGenerator.ContainerFromItem(anchorRow) is not DataGridRow dataGridRow)
        {
            return false;
        }

        var rowTop = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var minimumRowTop = GetRowsViewportTop(scrollViewer) + GetGroupedHeaderReserve(anchorRow);

        if (rowTop >= minimumRowTop)
        {
            return true;
        }

        var targetOffset = scrollViewer.VerticalOffset + rowTop - minimumRowTop;
        scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
        return true;
    }

    private LibraryViewRow GetGroupedContextAnchor(LibraryViewRow row)
    {
        var rowIndex = GetDisplayedRowIndex(row);

        if (rowIndex <= 0 || libraryRowsGrid.Items[rowIndex - 1] is not LibraryViewRow previousRow)
        {
            return row;
        }

        return HasSameGrouping(previousRow, row) ? previousRow : row;
    }

    private int GetDisplayedRowIndex(LibraryViewRow rowToFind)
    {
        for (var index = 0; index < libraryRowsGrid.Items.Count; index++)
        {
            if (libraryRowsGrid.Items[index] is LibraryViewRow row
                && HasSameRowIdentity(row, rowToFind))
            {
                return index;
            }
        }

        return -1;
    }

    private static double GetGroupedHeaderReserve(LibraryViewRow row)
    {
        // Group headers are not data rows, so they are not always available as realized containers.
        // Keep these measured fallback reserves local to grouped-row positioning until a broader
        // grouped-header measurement pass is justified.
        return string.IsNullOrWhiteSpace(row.Subcategory)
            ? SingleGroupedHeaderReserve
            : NestedGroupedHeaderReserve;
    }

    private void AlignRowToTop(ScrollViewer scrollViewer, LibraryViewRow row)
    {
        if (libraryRowsGrid.ItemContainerGenerator.ContainerFromItem(row) is not DataGridRow dataGridRow)
        {
            return;
        }

        var rowTop = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var targetOffset = scrollViewer.VerticalOffset + rowTop - GetRowsViewportTop(scrollViewer);

        scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
    }

    private double GetRowsViewportTop(ScrollViewer scrollViewer)
    {
        if (FindDescendant<DataGridColumnHeadersPresenter>(libraryRowsGrid) is FrameworkElement headersPresenter)
        {
            var headerTop = headersPresenter.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
            return headerTop + headersPresenter.ActualHeight;
        }

        return 0;
    }

    private int GetVisibleRowPageSize(ScrollViewer scrollViewer)
    {
        return Math.Max(1, (int)Math.Floor(scrollViewer.ViewportHeight / Math.Max(1, libraryRowsGrid.RowHeight)));
    }

    private void ScrollHorizontally(ScrollViewer scrollViewer, int direction)
    {
        var step = libraryRowsGrid.Columns
            .Where(column => column.Visibility == Visibility.Visible)
            .Select(column => column.ActualWidth)
            .FirstOrDefault(width => width > 0);

        scrollViewer.ScrollToHorizontalOffset(
            scrollViewer.HorizontalOffset + (direction * Math.Max(step, 80)));
    }

    private static bool HasSameRowIdentity(LibraryViewRow left, LibraryViewRow right)
    {
        return left.DiscId == right.DiscId
            && left.TrackId == right.TrackId;
    }

    private static bool HasSameGrouping(LibraryViewRow left, LibraryViewRow right)
    {
        return string.Equals(left.Category, right.Category, StringComparison.Ordinal)
            && string.Equals(left.Subcategory, right.Subcategory, StringComparison.Ordinal);
    }

    private static T? FindDescendant<T>(DependencyObject dependencyObject)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(dependencyObject); index++)
        {
            var child = VisualTreeHelper.GetChild(dependencyObject, index);

            if (child is T match)
            {
                return match;
            }

            var descendant = FindDescendant<T>(child);

            if (descendant is not null)
            {
                return descendant;
            }
        }

        return null;
    }

    private enum LibraryRowsGridRowPosition
    {
        EnsureVisibleWithGroupContext,
        AlignToTop,
    }
}
