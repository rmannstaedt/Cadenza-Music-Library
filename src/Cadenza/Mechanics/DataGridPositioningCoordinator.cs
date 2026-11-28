using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Cadenza;

// Coordinates measured, generation-aware DataGrid positioning across WPF layout and container events.
internal sealed class DataGridPositioningCoordinator<TRow>
    where TRow : class
{
    private readonly DataGrid rowsGrid;
    private PositionOperation? activeOperation;
    private TRow? guardedTarget;
    private bool isAdvancing;
    private bool stateChangedDuringAdvance;
    private bool allowBringIntoView;
    private int generation;

    // Subscribes to the grid's lifecycle, layout, and user input so pending placement can advance or cancel.
    public DataGridPositioningCoordinator(DataGrid rowsGrid)
    {
        this.rowsGrid = rowsGrid;
        rowsGrid.Loaded += OnLayoutStateChanged;
        rowsGrid.Unloaded += OnUnloaded;
        rowsGrid.LayoutUpdated += OnLayoutUpdated;
        rowsGrid.ItemContainerGenerator.StatusChanged += OnGeneratorStatusChanged;
        rowsGrid.SelectionChanged += OnSelectionChanged;
        rowsGrid.PreviewMouseDown += OnDirectPointerInteraction;
        rowsGrid.PreviewMouseWheel += OnDirectPointerInteraction;
        rowsGrid.AddHandler(
            FrameworkElement.RequestBringIntoViewEvent,
            new RequestBringIntoViewEventHandler(OnRequestBringIntoView),
            handledEventsToo: true);
    }

    // Starts a new placement generation and completes it only after its target condition is stable.
    public Task<bool> Start(
        TRow target,
        Action prepare,
        Func<bool> tryPosition,
        bool retainBringIntoViewGuard,
        CancellationToken cancellationToken = default)
    {
        CancelCurrent();

        unchecked
        {
            generation++;
        }

        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var operation = new PositionOperation(
            generation,
            target,
            tryPosition,
            retainBringIntoViewGuard,
            completion);
        activeOperation = operation;
        guardedTarget = target;
        SetAutomationStatus($"Positioning rows {generation}");

        if (cancellationToken.IsCancellationRequested)
        {
            Cancel(operation, cancellationToken);
            return completion.Task;
        }

        if (cancellationToken.CanBeCanceled)
        {
            operation.CancellationRegistration = cancellationToken.Register(
                () => RequestCancellation(operation, cancellationToken));
        }

        try
        {
            isAdvancing = true;
            prepare();
        }
        catch (Exception exception)
        {
            CompleteWithException(operation, exception);
            return completion.Task;
        }
        finally
        {
            isAdvancing = false;
        }

        Advance(operation);
        return completion.Task;
    }

    // Cancels the active request and releases the late framework scrolling guard.
    public void CancelCurrent()
    {
        if (activeOperation is { } operation)
        {
            activeOperation = null;
            operation.CancellationRegistration.Dispose();
            operation.Completion.TrySetResult(false);
        }

        guardedTarget = null;
    }

    // Advances only as selection, realization, or viewport evidence changes enough to retry the target position.
    private void Advance(PositionOperation operation)
    {
        if (!ReferenceEquals(activeOperation, operation))
        {
            return;
        }

        if (isAdvancing)
        {
            return;
        }

        if (!rowsGrid.IsLoaded || !rowsGrid.IsVisible)
        {
            return;
        }

        if (!rowsGrid.Items.Cast<object>().Any(
                item => ReferenceEquals(item, operation.Target)))
        {
            Complete(operation, success: false);
            return;
        }

        isAdvancing = true;
        allowBringIntoView = true;
        stateChangedDuringAdvance = false;
        var stateBeforeAttempt = CaptureState(operation.Target);
        var positioned = false;
        try
        {
            positioned = operation.TryPosition();
        }
        catch (InvalidOperationException)
        {
            // Pixel virtualization can recycle a row between observation and
            // measurement. Container/layout events will retry the same predicate.
        }
        catch (Exception exception)
        {
            CompleteWithException(operation, exception);
        }
        finally
        {
            allowBringIntoView = false;
            isAdvancing = false;
        }

        if (!ReferenceEquals(activeOperation, operation))
        {
            return;
        }

        var stateAfterAttempt = CaptureState(operation.Target);
        if (positioned)
        {
            if (operation.PendingConfirmationState == stateAfterAttempt)
            {
                Complete(operation, success: true);
                return;
            }

            operation.PendingConfirmationState = stateAfterAttempt;
            ScheduleConfirmation(operation);
            return;
        }

        operation.PendingConfirmationState = null;
        if (stateChangedDuringAdvance)
        {
            if (stateAfterAttempt != stateBeforeAttempt
                && stateAfterAttempt != operation.LastDeferredState)
            {
                operation.LastDeferredState = stateAfterAttempt;
                _ = rowsGrid.Dispatcher.InvokeAsync(
                    () => Advance(operation),
                    DispatcherPriority.Loaded);
            }
        }
    }

    // Confirms the measured placement on an idle dispatcher turn before reporting success.
    private void ScheduleConfirmation(PositionOperation operation)
    {
        if (!ReferenceEquals(activeOperation, operation)
            || operation.ConfirmationScheduled)
        {
            return;
        }

        operation.ConfirmationScheduled = true;
        _ = rowsGrid.Dispatcher.InvokeAsync(
            () =>
            {
                operation.ConfirmationScheduled = false;
                Advance(operation);
            },
            DispatcherPriority.ContextIdle);
    }

    private void Complete(PositionOperation operation, bool success)
    {
        if (!ReferenceEquals(activeOperation, operation))
        {
            return;
        }

        activeOperation = null;
        operation.CancellationRegistration.Dispose();
        if (!success || !operation.RetainBringIntoViewGuard)
        {
            guardedTarget = null;
        }

        SetAutomationStatus(success
            ? $"Rows positioned {operation.Generation}"
            : $"Row positioning unavailable {operation.Generation}");
        operation.Completion.TrySetResult(success);
    }

    private void CompleteWithException(PositionOperation operation, Exception exception)
    {
        if (!ReferenceEquals(activeOperation, operation))
        {
            return;
        }

        activeOperation = null;
        guardedTarget = null;
        operation.CancellationRegistration.Dispose();
        SetAutomationStatus($"Row positioning failed {operation.Generation}");
        operation.Completion.TrySetException(exception);
    }

    private void Cancel(PositionOperation operation, CancellationToken cancellationToken)
    {
        if (!ReferenceEquals(activeOperation, operation))
        {
            return;
        }

        activeOperation = null;
        guardedTarget = null;
        operation.CancellationRegistration.Dispose();
        SetAutomationStatus($"Row positioning cancelled {operation.Generation}");
        operation.Completion.TrySetCanceled(cancellationToken);
    }

    private void RequestCancellation(
        PositionOperation operation,
        CancellationToken cancellationToken)
    {
        if (rowsGrid.Dispatcher.CheckAccess())
        {
            Cancel(operation, cancellationToken);
            return;
        }

        _ = rowsGrid.Dispatcher.InvokeAsync(
            () => Cancel(operation, cancellationToken),
            DispatcherPriority.Send);
    }

    private void OnLayoutStateChanged(object sender, RoutedEventArgs e)
    {
        RequestAdvance();
    }

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        RequestAdvance();
    }

    private void OnGeneratorStatusChanged(object? sender, EventArgs e)
    {
        RequestAdvance();
    }

    private void RequestAdvance()
    {
        if (activeOperation is not { } operation)
        {
            return;
        }

        if (operation.ConfirmationScheduled)
        {
            stateChangedDuringAdvance = true;
            return;
        }

        if (isAdvancing)
        {
            stateChangedDuringAdvance = true;
            return;
        }

        Advance(operation);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (activeOperation is not null || guardedTarget is null)
        {
            return;
        }

        if (!ReferenceEquals(rowsGrid.SelectedItem, guardedTarget))
        {
            guardedTarget = null;
        }
    }

    private void OnDirectPointerInteraction(object sender, InputEventArgs e)
    {
        CancelCurrent();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        CancelCurrent();
    }

    // Suppresses late framework scrolling for the exact positioned row while its guard remains current.
    private void OnRequestBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        if (allowBringIntoView
            || guardedTarget is null
            || !ReferenceEquals(rowsGrid.SelectedItem, guardedTarget))
        {
            return;
        }

        var source = e.TargetObject ?? e.OriginalSource as DependencyObject;
        var row = FindAncestor<DataGridRow>(source);
        if (row is not null && ReferenceEquals(row.Item, guardedTarget))
        {
            e.Handled = true;
        }
    }

    private void SetAutomationStatus(string status)
    {
        AutomationProperties.SetItemStatus(rowsGrid, status);
    }

    // Captures the realized row and viewport geometry used to detect new or stable layout evidence.
    private PositioningState CaptureState(TRow target)
    {
        var scrollViewer = FindDescendant<ScrollViewer>(rowsGrid);
        var targetRow = DataGridRowRealization.TryGet(rowsGrid, target, out var realizedRow)
            ? realizedRow
            : null;
        var targetTop = double.NaN;
        if (scrollViewer is not null && targetRow is not null)
        {
            try
            {
                targetTop = targetRow
                    .TransformToAncestor(scrollViewer)
                    .Transform(new Point(0, 0))
                    .Y;
            }
            catch (InvalidOperationException)
            {
            }
        }

        return new PositioningState(
            rowsGrid.ItemContainerGenerator.Status,
            targetRow is not null,
            ReferenceEquals(rowsGrid.SelectedItem, target),
            ReferenceEquals(rowsGrid.CurrentCell.Item, target),
            scrollViewer?.VerticalOffset ?? double.NaN,
            scrollViewer?.ScrollableHeight ?? double.NaN,
            scrollViewer?.ViewportHeight ?? double.NaN,
            targetTop,
            targetRow?.ActualHeight ?? double.NaN);
    }

    private static T? FindAncestor<T>(DependencyObject? dependencyObject)
        where T : DependencyObject
    {
        while (dependencyObject is not null)
        {
            if (dependencyObject is T match)
            {
                return match;
            }

            dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
        }

        return null;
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

            if (FindDescendant<T>(child) is { } descendant)
            {
                return descendant;
            }
        }

        return null;
    }

    // Holds the exact target, generation, and layout evidence for one visual positioning attempt.
    private sealed class PositionOperation(
        int generation,
        TRow target,
        Func<bool> tryPosition,
        bool retainBringIntoViewGuard,
        TaskCompletionSource<bool> completion)
    {
        public int Generation { get; } = generation;

        public TRow Target { get; } = target;

        public Func<bool> TryPosition { get; } = tryPosition;

        public bool RetainBringIntoViewGuard { get; } = retainBringIntoViewGuard;

        public TaskCompletionSource<bool> Completion { get; } = completion;

        public CancellationTokenRegistration CancellationRegistration { get; set; }

        public PositioningState? LastDeferredState { get; set; }

        public PositioningState? PendingConfirmationState { get; set; }

        public bool ConfirmationScheduled { get; set; }
    }

    // Records the selection, realization, and measured geometry used to confirm positioning.
    private sealed record PositioningState(
        System.Windows.Controls.Primitives.GeneratorStatus GeneratorStatus,
        bool IsTargetRealized,
        bool IsTargetSelected,
        bool IsTargetCurrent,
        double VerticalOffset,
        double ScrollableHeight,
        double ViewportHeight,
        double TargetTop,
        double TargetHeight);
}
