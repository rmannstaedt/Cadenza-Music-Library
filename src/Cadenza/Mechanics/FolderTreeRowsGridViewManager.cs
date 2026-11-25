using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Applies shared row navigation to physical files while preserving their disc and folder headings.
internal sealed class FolderTreeRowsGridViewManager : DataGridRowsViewManagerBase<FolderTreeRowViewModel>
{
    // Group headers are not data-row containers and may be virtualized during a jump.
    // These small reserves keep the one- or two-level grouping context in view.
    private const double NestedGroupHeaderReserve = 40;
    private const double SingleGroupHeaderReserve = 24;
    private const double FallbackRowHeight = 22;
    private readonly DataGrid rowsGrid;

    // Wires direct pointer input to clear a stale positioning request and the special scroll reserve.
    public FolderTreeRowsGridViewManager(DataGrid rowsGrid)
        : base(rowsGrid)
    {
        this.rowsGrid = rowsGrid;
        rowsGrid.PreviewMouseDown += OnDirectPointerInteraction;
        rowsGrid.PreviewMouseWheel += OnDirectPointerInteraction;
    }

    // Selects and reveals the target file while retaining the surrounding group context.
    public void SelectAndPositionRow(FolderTreeRowViewModel row, bool focusGrid)
    {
        _ = StartPositionOperation(
            row,
            () => CompleteSingleRowSelection(row, focusGrid),
            () => TryEnsureRowVisibleWithGroupContext(row));
    }

    // Aligns the selected occurrence's disc group to the top and awaits verified placement.
    public Task<bool> SelectAndAlignGroupAtTopAsync(
        FolderTreeRowViewModel row,
        bool focusGrid,
        CancellationToken cancellationToken)
    {
        var firstGroupRow = GetFirstGroupingRow(row);
        var firstGroupRowIndex = rowsGrid.Items.IndexOf(firstGroupRow);
        var anchorRow = firstGroupRowIndex > 0
            ? rowsGrid.Items[firstGroupRowIndex - 1] as FolderTreeRowViewModel
            : null;

        return StartPositionOperation(
            row,
            () =>
            {
                FolderTreeBottomScrollReserve.SetIsEnabled(rowsGrid, true);
                CompleteSingleRowSelection(row, focusGrid);
            },
            () => TryAlignGroupAtTop(row, firstGroupRow, anchorRow),
            cancellationToken: cancellationToken);
    }

    // Cancels placement owned by this pane when it is reused, hidden, or superseded.
    public void CancelCurrentPositioning()
    {
        CancelPositionOperation();
    }

    // Resolves ordinary physical-grid navigation through the shared vertical and boundary rules.
    public bool HandleNavigationKey(KeyEventArgs e)
    {
        if (rowsGrid.Items.Count == 0
            || !TryGetVerticalNavigationRequest(
                e,
                GetSelectedIndex(),
                FallbackRowHeight,
                out var request))
        {
            return false;
        }

        if (rowsGrid.Items[request.TargetIndex] is not FolderTreeRowViewModel row)
        {
            return false;
        }

        if (request.Boundary != DataGridRowViewportBoundary.None)
        {
            SelectAndPositionBoundaryRow(
                row,
                request.Boundary,
                focusGrid: true,
                resetHorizontalOffset: request.ResetHorizontalOffset);
            return true;
        }

        SelectAndPositionRow(row, focusGrid: true);
        return true;
    }

    protected override void OnPositionOperationStarting()
    {
        FolderTreeBottomScrollReserve.SetIsEnabled(rowsGrid, false);
    }

    private bool TryEnsureRowVisibleWithGroupContext(FolderTreeRowViewModel row)
    {
        rowsGrid.ScrollIntoView(row);
        rowsGrid.UpdateLayout();

        if (FindDescendant<ScrollViewer>(rowsGrid) is not { } scrollViewer
            || !TryGetRealizedRow(row, out var targetDataGridRow))
        {
            return false;
        }

        var anchor = GetContextAnchor(row);
        if (!TryGetRealizedRow(anchor, out var anchorDataGridRow))
        {
            rowsGrid.ScrollIntoView(anchor);
            return false;
        }

        var anchorTop = anchorDataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var minimumAnchorTop = GetRowsViewportTop(scrollViewer) + GetGroupHeaderReserve(anchor);
        if (anchorTop < minimumAnchorTop - 1)
        {
            var targetOffset = scrollViewer.VerticalOffset + anchorTop - minimumAnchorTop;
            scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
            rowsGrid.UpdateLayout();

            if (!TryGetRealizedRow(anchor, out var positionedAnchor))
            {
                return false;
            }

            anchorTop = positionedAnchor
                .TransformToAncestor(scrollViewer)
                .Transform(new Point(0, 0))
                .Y;
            if (anchorTop < minimumAnchorTop - 1)
            {
                return false;
            }
        }

        var targetTop = targetDataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var targetBottom = targetTop + targetDataGridRow.ActualHeight;
        return targetTop >= GetRowsViewportTop(scrollViewer) - 1
            && targetBottom <= GetRowsViewportBottom(scrollViewer) + 1;
    }

    // Uses the previous realized row and measured height to place the first heading at the viewport top.
    private bool TryAlignGroupAtTop(
        FolderTreeRowViewModel targetRow,
        FolderTreeRowViewModel firstGroupRow,
        FolderTreeRowViewModel? anchorRow)
    {
        rowsGrid.UpdateLayout();
        if (FindDescendant<ScrollViewer>(rowsGrid) is not { } scrollViewer)
        {
            rowsGrid.ScrollIntoView(targetRow);
            return false;
        }

        if (anchorRow is null)
        {
            scrollViewer.ScrollToTop();
            rowsGrid.ScrollIntoView(targetRow);
            rowsGrid.UpdateLayout();
            return IsStableAlignment(targetRow, firstGroupRow, scrollViewer);
        }

        rowsGrid.ScrollIntoView(anchorRow);
        rowsGrid.UpdateLayout();
        if (!TryGetRealizedRow(anchorRow, out var anchorDataGridRow))
        {
            return false;
        }

        AlignRowToViewportTop(scrollViewer, anchorDataGridRow);
        rowsGrid.UpdateLayout();
        if (TryGetRealizedRow(anchorRow, out var realizedAnchor))
        {
            anchorDataGridRow = realizedAnchor;
        }

        var anchorHeight = anchorDataGridRow.ActualHeight > 0
            ? anchorDataGridRow.ActualHeight
            : FallbackRowHeight;
        scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset + anchorHeight);
        rowsGrid.UpdateLayout();
        return IsStableAlignment(targetRow, firstGroupRow, scrollViewer);
    }

    // Checks that the displayed group and selected file meet the measured group-at-top requirement.
    private bool IsStableAlignment(
        FolderTreeRowViewModel targetRow,
        FolderTreeRowViewModel firstGroupRow,
        ScrollViewer scrollViewer)
    {
        if (!ReferenceEquals(rowsGrid.SelectedItem, targetRow)
            || !ReferenceEquals(rowsGrid.CurrentCell.Item, targetRow)
            || !TryGetRealizedRow(targetRow, out var targetDataGridRow)
            || !TryGetRealizedRow(firstGroupRow, out var firstGroupDataGridRow))
        {
            return false;
        }

        if (targetRow.HasTrailingViewportReserve
            && !FolderTreeBottomScrollReserve.GetIsEnabled(rowsGrid))
        {
            return false;
        }

        var expectedFirstRowTop = GetRowsViewportTop(scrollViewer) + GetGroupHeaderReserve(firstGroupRow);
        var firstRowTop = firstGroupDataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var targetTop = targetDataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var targetBottom = targetTop + targetDataGridRow.ActualHeight;

        return Math.Abs(firstRowTop - expectedFirstRowTop) <= 2
            && targetTop >= GetRowsViewportTop(scrollViewer) - 1
            && targetBottom <= GetRowsViewportBottom(scrollViewer) + 1;
    }

    private FolderTreeRowViewModel GetContextAnchor(FolderTreeRowViewModel row)
    {
        var rowIndex = rowsGrid.Items.IndexOf(row);
        if (rowIndex <= 0
            || rowsGrid.Items[rowIndex - 1] is not FolderTreeRowViewModel previousRow
            || !HasSameGrouping(previousRow, row))
        {
            return row;
        }

        return previousRow;
    }

    private FolderTreeRowViewModel GetFirstGroupingRow(FolderTreeRowViewModel row)
    {
        var rowIndex = rowsGrid.Items.IndexOf(row);
        if (rowIndex <= 0)
        {
            return row;
        }

        var firstGroupRow = row;
        for (var index = rowIndex - 1; index >= 0; index--)
        {
            if (rowsGrid.Items[index] is not FolderTreeRowViewModel previousRow
                || !HasSameGrouping(previousRow, row))
            {
                break;
            }

            firstGroupRow = previousRow;
        }

        return firstGroupRow;
    }

    private void OnDirectPointerInteraction(object sender, InputEventArgs e)
    {
        FolderTreeBottomScrollReserve.SetIsEnabled(rowsGrid, false);
    }

    private static double GetGroupHeaderReserve(FolderTreeRowViewModel row) =>
        string.IsNullOrWhiteSpace(row.FolderCategory)
            ? SingleGroupHeaderReserve
            : NestedGroupHeaderReserve;

    private static bool HasSameGrouping(FolderTreeRowViewModel left, FolderTreeRowViewModel right) =>
        string.Equals(left.Category, right.Category, StringComparison.Ordinal)
        && string.Equals(left.FolderCategory, right.FolderCategory, StringComparison.Ordinal);

}
