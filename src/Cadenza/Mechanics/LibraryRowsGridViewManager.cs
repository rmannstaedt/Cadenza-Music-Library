using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Cadenza.Application.Models;

namespace Cadenza;

// Owns catalog-specific range selection, group-aware scrolling, and positioning around editor saves.
internal sealed class LibraryRowsGridViewManager : DataGridRowsViewManagerBase<LibraryViewRow>
{
    private const double SingleGroupedHeaderReserve = 22;
    private const double NestedGroupedHeaderReserve = 38;
    private const double FallbackRowHeight = 22;
    private readonly DataGrid libraryRowsGrid;
    private readonly Func<LibraryViewRow?> getSelectedRow;
    private readonly Func<bool> shouldPreserveGroupHeaders;
    private int? rangeSelectionAnchorIndex;
    private int? rangeSelectionEndIndex;
    private bool isApplyingRangeSelection;
    private bool isViewportResetActive;

    // Connects the catalog grid to the accepted selection and the active view's grouping rules.
    public LibraryRowsGridViewManager(
        DataGrid libraryRowsGrid,
        Func<LibraryViewRow?> getSelectedRow,
        Func<bool> shouldPreserveGroupHeaders)
        : base(libraryRowsGrid)
    {
        this.libraryRowsGrid = libraryRowsGrid;
        this.getSelectedRow = getSelectedRow;
        this.shouldPreserveGroupHeaders = shouldPreserveGroupHeaders;
        libraryRowsGrid.LayoutUpdated += OnLayoutUpdated;
        libraryRowsGrid.PreviewMouseDown += OnDirectPointerInteraction;
        libraryRowsGrid.PreviewMouseWheel += OnDirectPointerInteraction;
    }

    // Schedules a reset to the first viewport after a tier switch leaves no surviving selected disc.
    public void ScheduleViewportReset()
    {
        CancelPositionOperation();
        isViewportResetActive = true;
        TryResetViewport();
    }

    // Stops the pending reset when a more recent selection or user action owns the viewport.
    public void CancelPendingViewportReset()
    {
        isViewportResetActive = false;
    }

    // Returns keyboard focus to the catalog grid and reveals its selected row with group context.
    public void FocusAndPositionSelectedRow()
    {
        libraryRowsGrid.Focus();

        if (libraryRowsGrid.SelectedItem is LibraryViewRow row)
        {
            PositionRow(
                row,
                LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext,
                selectAfterPosition: false);
        }
    }

    // Routes vertical, range, and horizontal browse keys while preserving the catalog selection anchor.
    public bool HandleNavigationKey(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key is Key.LeftShift or Key.RightShift)
        {
            return false;
        }

        var isKeyboardRangeSelection = e.KeyboardDevice.Modifiers == ModifierKeys.Shift
            && (key is Key.Up or Key.Down);

        if (isKeyboardRangeSelection)
        {
            CancelPendingViewportReset();
            SelectKeyboardRange(key == Key.Up ? -1 : 1);
            return true;
        }

        if (TryGetVerticalNavigationRequest(
            e,
            GetVerticalNavigationOriginIndex(key),
            FallbackRowHeight,
            out var request))
        {
            CancelPendingViewportReset();
            ResetRangeSelection();
            if (libraryRowsGrid.Items[request.TargetIndex] is not LibraryViewRow row)
            {
                return false;
            }

            if (request.Boundary == DataGridRowViewportBoundary.None)
            {
                SelectRowAt(
                    request.TargetIndex,
                    LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);
            }
            else
            {
                SelectAndPositionBoundaryRow(
                    row,
                    request.Boundary,
                    focusGrid: false,
                    resetHorizontalOffset: request.ResetHorizontalOffset);
            }

            return true;
        }

        if (e.KeyboardDevice.Modifiers != ModifierKeys.None
            || FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer)
        {
            return false;
        }

        if (key is not Key.Left and not Key.Right)
        {
            return false;
        }

        CancelPendingViewportReset();
        CancelPositionOperation();
        ResetRangeSelection();
        ScrollHorizontally(scrollViewer, key == Key.Left ? -1 : 1);
        return true;
    }

    // Clears the range anchor when the selection was changed outside the current range operation.
    public void NotifySelectionChanged()
    {
        if (!isApplyingRangeSelection)
        {
            ResetRangeSelection();
        }
    }

    // Starts the next multi-row selection from the newly accepted single-row context.
    public void ResetRangeSelection()
    {
        rangeSelectionAnchorIndex = null;
        rangeSelectionEndIndex = null;
    }

    // Extends the current contiguous selection through the clicked visible row.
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

    // Selects a typed-jump result and aligns its row and headings to the top.
    public void SelectAndPositionRowForJump(LibraryViewRow row, bool focusGrid = false)
    {
        CancelPendingViewportReset();
        PositionRow(
            row,
            LibraryRowsGridRowPosition.AlignToTop,
            selectAfterPosition: true,
            focusGrid);
    }

    // Reveals a row for an external request while preserving the grid's accepted selection.
    public void PositionRowWithoutSelectionChange(LibraryViewRow row)
    {
        CancelPendingViewportReset();
        PositionRow(
            row,
            LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext,
            selectAfterPosition: false);
    }

    // Repositions the viewport around the saved track without changing selection.
    public void PositionEditorSavedRow(LibraryViewRow row)
    {
        PositionEditorSavedRow(row, selectAfterPosition: false, focusGrid: false);
    }

    // Restores a saved selection and keeps as much of its disc visible as the viewport permits.
    public void RestoreEditorSavedRow(LibraryViewRow row, bool focusGrid)
    {
        PositionEditorSavedRow(row, selectAfterPosition: true, focusGrid);
    }

    // Checks whether any realized row for a disc currently intersects the visible catalog viewport.
    public bool IsDiscVisible(int discId)
    {
        if (discId <= 0
            || !libraryRowsGrid.IsVisible
            || FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer)
        {
            return false;
        }

        var viewportTop = GetRowsViewportTop(scrollViewer);
        var viewportBottom = GetRowsViewportBottom(scrollViewer);

        foreach (var row in FindDescendants<DataGridRow>(libraryRowsGrid))
        {
            if (row.Item is not LibraryViewRow { DiscId: var rowDiscId }
                || rowDiscId != discId)
            {
                continue;
            }

            try
            {
                var rowTop = row.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
                var rowBottom = rowTop + row.ActualHeight;
                if (rowBottom > viewportTop && rowTop < viewportBottom)
                {
                    return true;
                }
            }
            catch (InvalidOperationException)
            {
                // Recycling can detach a row between enumeration and measurement.
            }
        }

        return false;
    }

    // Restores the requested catalog row after a reload or editor transition.
    public void RestoreSingleRowSelection(LibraryViewRow row, bool focusGrid)
    {
        CancelPendingViewportReset();
        PositionRow(
            row,
            LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext,
            selectAfterPosition: true,
            focusGrid);
    }

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (isViewportResetActive)
        {
            TryResetViewport();
        }
    }

    private void OnDirectPointerInteraction(object sender, InputEventArgs e)
    {
        CancelPendingViewportReset();
    }

    private void TryResetViewport()
    {
        if (!libraryRowsGrid.IsLoaded
            || FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer)
        {
            return;
        }

        scrollViewer.ScrollToLeftEnd();
        scrollViewer.ScrollToTop();
        libraryRowsGrid.UpdateLayout();

        if (scrollViewer.HorizontalOffset <= 1
            && scrollViewer.VerticalOffset <= 1)
        {
            isViewportResetActive = false;
        }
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

    private int GetVerticalNavigationOriginIndex(Key key)
    {
        if (libraryRowsGrid.SelectedItems.Count <= 1)
        {
            return TryGetDisplayedSelectedRowIndex() ?? -1;
        }

        var selectedIndexes = libraryRowsGrid.SelectedItems
            .OfType<LibraryViewRow>()
            .Select(GetDisplayedRowIndex)
            .Where(index => index >= 0)
            .ToArray();

        if (selectedIndexes.Length == 0)
        {
            return TryGetDisplayedSelectedRowIndex() ?? -1;
        }

        return key is Key.Up or Key.PageUp
            ? selectedIndexes.Min()
            : selectedIndexes.Max();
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

        CancelPositionOperation();
        libraryRowsGrid.SelectedIndex = nextIndex;
        libraryRowsGrid.ScrollIntoView(libraryRowsGrid.SelectedItem);
    }

    private int GetDisplayedSelectedRowIndex()
    {
        return TryGetDisplayedSelectedRowIndex() ?? 0;
    }

    private int? TryGetDisplayedSelectedRowIndex()
    {
        var selectedRow = libraryRowsGrid.SelectedItem as LibraryViewRow ?? getSelectedRow();

        if (selectedRow is null)
        {
            return null;
        }

        for (var index = 0; index < libraryRowsGrid.Items.Count; index++)
        {
            if (libraryRowsGrid.Items[index] is LibraryViewRow row
                && HasSameRowIdentity(row, selectedRow))
            {
                return index;
            }
        }

        return null;
    }

    private void PositionRow(
        LibraryViewRow row,
        LibraryRowsGridRowPosition rowPosition,
        bool selectAfterPosition,
        bool focusGrid = false)
    {
        var preserveGroupHeaders = shouldPreserveGroupHeaders();
        _ = StartPositionOperation(
            row,
            () =>
            {
                if (selectAfterPosition)
                {
                    CompleteSingleRowSelection(row, focusGrid);
                }
                else if (focusGrid)
                {
                    libraryRowsGrid.Focus();
                }
            },
            () => preserveGroupHeaders
                ? TryPositionGroupedRow(row, rowPosition)
                : TryPositionFlatRow(row, rowPosition));
    }

    private void PositionEditorSavedRow(
        LibraryViewRow row,
        bool selectAfterPosition,
        bool focusGrid)
    {
        var displayedRows = libraryRowsGrid.Items.OfType<LibraryViewRow>().ToArray();
        var groupedHeaderRows = shouldPreserveGroupHeaders()
            ? (int)Math.Ceiling(GetGroupedHeaderReserve(row) / FallbackRowHeight)
            : 0;
        var visibleItemCapacity = Math.Max(
            1,
            GetVisiblePageSize(FallbackRowHeight) - groupedHeaderRows);
        var window = LibraryDiscViewportWindowSelector.Select(
            displayedRows,
            row,
            visibleItemCapacity);

        if (window is null)
        {
            PositionRow(
                row,
                LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext,
                selectAfterPosition,
                focusGrid);
            return;
        }

        _ = StartPositionOperation(
            row,
            () =>
            {
                if (selectAfterPosition)
                {
                    CompleteSingleRowSelection(row, focusGrid);
                }
                else if (focusGrid)
                {
                    libraryRowsGrid.Focus();
                }
            },
            () => TryPositionEditorDiscWindow(window));
    }

    // Realizes a chosen viewport window and confirms it keeps the editor's saved row visible.
    private bool TryPositionEditorDiscWindow(LibraryDiscViewportWindow window)
    {
        libraryRowsGrid.ScrollIntoView(window.AnchorRow);
        libraryRowsGrid.UpdateLayout();

        if (FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer)
        {
            return false;
        }

        if (shouldPreserveGroupHeaders())
        {
            _ = TryAlignGroupedRowBelowHeaders(scrollViewer, window.AnchorRow);
        }
        else if (TryGetRealizedRow(window.AnchorRow, out var anchorRow))
        {
            AlignRowToViewportTop(scrollViewer, anchorRow);
        }

        libraryRowsGrid.UpdateLayout();

        if (!IsRowVisible(window.TargetRow, scrollViewer))
        {
            libraryRowsGrid.ScrollIntoView(window.TargetRow);
            libraryRowsGrid.UpdateLayout();

            if (shouldPreserveGroupHeaders())
            {
                _ = TryEnsureGroupedRowHeaderContext(scrollViewer, window.TargetRow);
            }
        }

        return IsRowVisible(window.TargetRow, scrollViewer);
    }

    private bool TryPositionGroupedRow(
        LibraryViewRow row,
        LibraryRowsGridRowPosition rowPosition)
    {
        libraryRowsGrid.ScrollIntoView(row);
        libraryRowsGrid.UpdateLayout();

        if (FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer)
        {
            return false;
        }

        return rowPosition == LibraryRowsGridRowPosition.AlignToTop
            ? TryAlignGroupedRowBelowHeaders(scrollViewer, row)
            : TryEnsureGroupedRowHeaderContext(scrollViewer, row);
    }

    private bool TryPositionFlatRow(
        LibraryViewRow row,
        LibraryRowsGridRowPosition rowPosition)
    {
        libraryRowsGrid.ScrollIntoView(row);
        libraryRowsGrid.UpdateLayout();

        if (FindDescendant<ScrollViewer>(libraryRowsGrid) is not { } scrollViewer
            || !TryGetRealizedRow(row, out var dataGridRow))
        {
            return false;
        }

        if (rowPosition == LibraryRowsGridRowPosition.AlignToTop)
        {
            AlignRowToViewportTop(scrollViewer, dataGridRow);
        }

        return IsRowVisible(row, scrollViewer)
            && (rowPosition != LibraryRowsGridRowPosition.AlignToTop
                || IsRowAlignedAtTop(dataGridRow, scrollViewer));
    }

    // Aligns grouped results below the headings using measured previous-row geometry.
    private bool TryAlignGroupedRowBelowHeaders(ScrollViewer scrollViewer, LibraryViewRow row)
    {
        if (!TryGetRealizedRow(row, out var dataGridRow))
        {
            return false;
        }

        var rowTop = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var expectedTop = GetRowsViewportTop(scrollViewer) + GetGroupedHeaderReserve(row);
        var targetOffset = scrollViewer.VerticalOffset + rowTop - expectedTop;
        scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
        libraryRowsGrid.UpdateLayout();

        if (!TryGetRealizedRow(row, out var positionedRow))
        {
            return false;
        }

        var positionedTop = positionedRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        return Math.Abs(positionedTop - expectedTop) <= 2
            || (scrollViewer.VerticalOffset <= 1 && positionedTop >= expectedTop - 2);
    }

    private bool TryEnsureGroupedRowHeaderContext(ScrollViewer scrollViewer, LibraryViewRow row)
    {
        var anchorRow = GetGroupedContextAnchor(row);

        if (!TryGetRealizedRow(anchorRow, out var dataGridRow))
        {
            libraryRowsGrid.ScrollIntoView(anchorRow);
            return false;
        }

        var rowTop = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var minimumRowTop = GetRowsViewportTop(scrollViewer) + GetGroupedHeaderReserve(anchorRow);

        if (rowTop < minimumRowTop - 1)
        {
            var targetOffset = scrollViewer.VerticalOffset + rowTop - minimumRowTop;
            scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
            libraryRowsGrid.UpdateLayout();

            if (!TryGetRealizedRow(anchorRow, out var positionedAnchor))
            {
                return false;
            }

            var positionedTop = positionedAnchor
                .TransformToAncestor(scrollViewer)
                .Transform(new Point(0, 0))
                .Y;
            if (positionedTop < minimumRowTop - 1)
            {
                return false;
            }
        }

        return IsRowVisible(row, scrollViewer);
    }

    private bool IsRowVisible(LibraryViewRow row, ScrollViewer scrollViewer)
    {
        if (!TryGetRealizedRow(row, out var dataGridRow))
        {
            return false;
        }

        var rowTop = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var rowBottom = rowTop + dataGridRow.ActualHeight;
        return rowTop >= GetRowsViewportTop(scrollViewer) - 1
            && rowBottom <= GetRowsViewportBottom(scrollViewer) + 1;
    }

    private bool IsRowAlignedAtTop(DataGridRow row, ScrollViewer scrollViewer)
    {
        var rowTop = row.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var expectedTop = GetRowsViewportTop(scrollViewer);
        return Math.Abs(rowTop - expectedTop) <= 2
            || (scrollViewer.VerticalOffset <= 1 && rowTop >= expectedTop - 2);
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

    // Distinguishes ordinary visibility from a jump that requires exact top alignment.
    private enum LibraryRowsGridRowPosition
    {
        EnsureVisibleWithGroupContext,
        AlignToTop,
    }
}
