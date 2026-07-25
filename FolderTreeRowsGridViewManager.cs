using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

internal sealed class FolderTreeRowsGridViewManager : DataGridRowsViewManagerBase<FolderTreeRowViewModel>
{
    // Group headers are not data-row containers and may be virtualized during a jump.
    // These small reserves keep the one- or two-level grouping context in view.
    private const double NestedGroupHeaderReserve = 40;
    private const double SingleGroupHeaderReserve = 24;
    private const double FallbackRowHeight = 22;
    private const int MaximumPositionAttempts = 6;
    private readonly DataGrid rowsGrid;
    private TaskCompletionSource<bool>? pendingAlignmentCompletion;

    public FolderTreeRowsGridViewManager(DataGrid rowsGrid)
        : base(rowsGrid)
    {
        this.rowsGrid = rowsGrid;
    }

    public void SelectAndPositionRow(FolderTreeRowViewModel row, bool focusGrid)
    {
        var generation = BeginPositionOperation();
        SelectSingleRow(row);
        TryEnsureRowVisibleWithGroupContext(row, generation, focusGrid, attempt: 1);
    }

    public Task<bool> SelectAndAlignGroupAtTopAsync(
        FolderTreeRowViewModel row,
        bool focusGrid,
        CancellationToken cancellationToken)
    {
        var generation = BeginPositionOperation();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        pendingAlignmentCompletion = completion;
        var cancellationRegistration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        _ = completion.Task.ContinueWith(
            _ => cancellationRegistration.Dispose(),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        if (cancellationToken.IsCancellationRequested)
        {
            return completion.Task;
        }

        var firstGroupRow = GetFirstGroupingRow(row);
        var firstGroupRowIndex = rowsGrid.Items.IndexOf(firstGroupRow);

        if (firstGroupRowIndex <= 0
            || rowsGrid.Items[firstGroupRowIndex - 1] is not FolderTreeRowViewModel anchorRow)
        {
            if (FindDescendant<ScrollViewer>(rowsGrid) is { } scrollViewer)
            {
                scrollViewer.ScrollToTop();
            }

            CompleteSingleRowSelection(row, focusGrid);
            ScheduleStableAlignmentVerification(
                row,
                anchorRow: null,
                generation,
                focusGrid,
                attempt: 1,
                stablePass: 1,
                completion,
                cancellationToken);
            return completion.Task;
        }

        // Group headers are not item containers. Realize the preceding physical row,
        // align it at the viewport top, then advance by its measured height so the
        // requested Disc/folder headings take its place. This mirrors the established
        // grouped-jump mechanics used by the ordinary catalog grid.
        SelectSingleRow(anchorRow);
        rowsGrid.ScrollIntoView(anchorRow);
        rowsGrid.Dispatcher.InvokeAsync(
            () => TryAlignGroupFromAnchor(
                row,
                anchorRow,
                generation,
                focusGrid,
                attempt: 1,
                completion,
                cancellationToken),
            DispatcherPriority.ContextIdle);
        return completion.Task;
    }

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

    private void TryEnsureRowVisibleWithGroupContext(
        FolderTreeRowViewModel row,
        int generation,
        bool focusGrid,
        int attempt)
    {
        if (!IsCurrentPositionOperation(generation))
        {
            return;
        }

        rowsGrid.UpdateLayout();
        rowsGrid.ScrollIntoView(row);
        rowsGrid.UpdateLayout();

        if (TryEnsureGroupContext(row))
        {
            rowsGrid.UpdateLayout();
            CompleteSingleRowSelection(row, focusGrid);
            return;
        }

        if (attempt >= MaximumPositionAttempts)
        {
            CompleteSingleRowSelection(row, focusGrid);
            return;
        }

        rowsGrid.Dispatcher.InvokeAsync(
            () => TryEnsureRowVisibleWithGroupContext(
                row,
                generation,
                focusGrid,
                attempt + 1),
            DispatcherPriority.ContextIdle);
    }

    private void TryAlignGroupFromAnchor(
        FolderTreeRowViewModel targetRow,
        FolderTreeRowViewModel anchorRow,
        int generation,
        bool focusGrid,
        int attempt,
        TaskCompletionSource<bool> completion,
        CancellationToken cancellationToken)
    {
        if (!IsCurrentPositionOperation(generation)
            || cancellationToken.IsCancellationRequested
            || completion.Task.IsCompleted)
        {
            return;
        }

        try
        {
            rowsGrid.UpdateLayout();
            rowsGrid.ScrollIntoView(anchorRow);
            rowsGrid.UpdateLayout();

            if (FindDescendant<ScrollViewer>(rowsGrid) is not { } scrollViewer
                || rowsGrid.ItemContainerGenerator.ContainerFromItem(anchorRow) is not DataGridRow anchorDataGridRow)
            {
                RetryGroupAlignment(
                    targetRow,
                    anchorRow,
                    generation,
                    focusGrid,
                    attempt,
                    completion,
                    cancellationToken);
                return;
            }

            AlignRowToViewportTop(scrollViewer, anchorDataGridRow);
            rowsGrid.UpdateLayout();

            anchorDataGridRow = rowsGrid.ItemContainerGenerator.ContainerFromItem(anchorRow) as DataGridRow
                ?? anchorDataGridRow;
            AlignRowToViewportTop(scrollViewer, anchorDataGridRow);
            rowsGrid.UpdateLayout();

            var anchorHeight = anchorDataGridRow.ActualHeight > 0
                ? anchorDataGridRow.ActualHeight
                : FallbackRowHeight;
            scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset + anchorHeight);
            rowsGrid.UpdateLayout();

            var firstGroupRow = GetFirstGroupingRow(targetRow);
            if (rowsGrid.ItemContainerGenerator.ContainerFromItem(firstGroupRow) is not DataGridRow firstGroupDataGridRow)
            {
                RetryGroupAlignment(
                    targetRow,
                    anchorRow,
                    generation,
                    focusGrid,
                    attempt,
                    completion,
                    cancellationToken);
                return;
            }

            var firstRowTop = firstGroupDataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
            var expectedFirstRowTop = GetRowsViewportTop(scrollViewer) + GetGroupHeaderReserve(firstGroupRow);
            if (Math.Abs(firstRowTop - expectedFirstRowTop) > 2)
            {
                RetryGroupAlignment(
                    targetRow,
                    anchorRow,
                    generation,
                    focusGrid,
                    attempt,
                    completion,
                    cancellationToken);
                return;
            }

            CompleteSingleRowSelection(targetRow, focusGrid);
            ScheduleStableAlignmentVerification(
                targetRow,
                anchorRow,
                generation,
                focusGrid,
                attempt,
                stablePass: 1,
                completion,
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            RetryGroupAlignment(
                targetRow,
                anchorRow,
                generation,
                focusGrid,
                attempt,
                completion,
                cancellationToken);
        }
    }

    private void RetryGroupAlignment(
        FolderTreeRowViewModel targetRow,
        FolderTreeRowViewModel anchorRow,
        int generation,
        bool focusGrid,
        int attempt,
        TaskCompletionSource<bool> completion,
        CancellationToken cancellationToken)
    {
        if (attempt >= MaximumPositionAttempts)
        {
            CompleteSingleRowSelection(targetRow, focusGrid);
            rowsGrid.ScrollIntoView(targetRow);
            CompleteAlignment(completion, success: false);
            return;
        }

        rowsGrid.Dispatcher.InvokeAsync(
            () => TryAlignGroupFromAnchor(
                targetRow,
                anchorRow,
                generation,
                focusGrid,
                attempt + 1,
                completion,
                cancellationToken),
            DispatcherPriority.ContextIdle);
    }

    private void ScheduleStableAlignmentVerification(
        FolderTreeRowViewModel targetRow,
        FolderTreeRowViewModel? anchorRow,
        int generation,
        bool focusGrid,
        int attempt,
        int stablePass,
        TaskCompletionSource<bool> completion,
        CancellationToken cancellationToken)
    {
        rowsGrid.Dispatcher.InvokeAsync(
            () =>
            {
                if (!IsCurrentPositionOperation(generation)
                    || cancellationToken.IsCancellationRequested
                    || completion.Task.IsCompleted)
                {
                    return;
                }

                try
                {
                    rowsGrid.UpdateLayout();
                    if (IsStableAlignment(targetRow))
                    {
                        if (stablePass >= 2)
                        {
                            CompleteAlignment(completion, success: true);
                            return;
                        }

                        ScheduleStableAlignmentVerification(
                            targetRow,
                            anchorRow,
                            generation,
                            focusGrid,
                            attempt,
                            stablePass + 1,
                            completion,
                            cancellationToken);
                        return;
                    }

                    RetryOrCompleteAlignment(
                        targetRow,
                        anchorRow,
                        generation,
                        focusGrid,
                        attempt,
                        completion,
                        cancellationToken);
                }
                catch (InvalidOperationException)
                {
                    RetryOrCompleteAlignment(
                        targetRow,
                        anchorRow,
                        generation,
                        focusGrid,
                        attempt,
                        completion,
                        cancellationToken);
                }
            },
            DispatcherPriority.ContextIdle);
    }

    private void RetryOrCompleteAlignment(
        FolderTreeRowViewModel targetRow,
        FolderTreeRowViewModel? anchorRow,
        int generation,
        bool focusGrid,
        int attempt,
        TaskCompletionSource<bool> completion,
        CancellationToken cancellationToken)
    {
        if (anchorRow is null || attempt >= MaximumPositionAttempts)
        {
            CompleteSingleRowSelection(targetRow, focusGrid);
            rowsGrid.ScrollIntoView(targetRow);
            CompleteAlignment(completion, success: false);
            return;
        }

        TryAlignGroupFromAnchor(
            targetRow,
            anchorRow,
            generation,
            focusGrid,
            attempt + 1,
            completion,
            cancellationToken);
    }

    private bool IsStableAlignment(FolderTreeRowViewModel targetRow)
    {
        if (!Equals(rowsGrid.SelectedItem, targetRow)
            || !Equals(rowsGrid.CurrentCell.Item, targetRow)
            || FindDescendant<ScrollViewer>(rowsGrid) is not { } scrollViewer
            || rowsGrid.ItemContainerGenerator.ContainerFromItem(targetRow) is not DataGridRow targetDataGridRow)
        {
            return false;
        }

        var firstGroupRow = GetFirstGroupingRow(targetRow);
        if (rowsGrid.ItemContainerGenerator.ContainerFromItem(firstGroupRow) is not DataGridRow firstGroupDataGridRow)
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

    private void CompleteAlignment(TaskCompletionSource<bool> completion, bool success)
    {
        if (ReferenceEquals(pendingAlignmentCompletion, completion))
        {
            pendingAlignmentCompletion = null;
        }

        completion.TrySetResult(success);
    }

    private bool TryEnsureGroupContext(FolderTreeRowViewModel row)
    {
        if (FindDescendant<ScrollViewer>(rowsGrid) is not { } scrollViewer)
        {
            return false;
        }

        var anchor = GetContextAnchor(row);
        if (rowsGrid.ItemContainerGenerator.ContainerFromItem(anchor) is not DataGridRow dataGridRow)
        {
            return false;
        }

        var rowTop = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
        var minimumRowTop = GetRowsViewportTop(scrollViewer) + GetGroupHeaderReserve(anchor);

        if (rowTop < minimumRowTop)
        {
            var targetOffset = scrollViewer.VerticalOffset + rowTop - minimumRowTop;
            scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
        }

        return true;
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

    protected override void OnPositionOperationStarting()
    {
        pendingAlignmentCompletion?.TrySetResult(false);
        pendingAlignmentCompletion = null;
    }

    private static double GetGroupHeaderReserve(FolderTreeRowViewModel row) =>
        string.IsNullOrWhiteSpace(row.FolderCategory)
            ? SingleGroupHeaderReserve
            : NestedGroupHeaderReserve;

    private static bool HasSameGrouping(FolderTreeRowViewModel left, FolderTreeRowViewModel right) =>
        string.Equals(left.Category, right.Category, StringComparison.Ordinal)
        && string.Equals(left.FolderCategory, right.FolderCategory, StringComparison.Ordinal);

}
