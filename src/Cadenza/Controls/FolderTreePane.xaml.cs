using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Owns the physical-file grid's WPF input, selection positioning, and state restoration for any pane host.
public partial class FolderTreePane : UserControl
{
    private readonly FolderTreeRowsGridViewManager rowsGridViewManager;
    private readonly DispatcherTimer discIdJumpTimer = new();
    private CancellationTokenSource? selectionPositioningCancellation;
    private FolderTreePaneViewModel? subscribedViewModel;
    private string discIdJumpText = string.Empty;

    // Installs the shared grid mechanics and the event handlers needed for live pane reuse.
    public FolderTreePane()
    {
        InitializeComponent();
        rowsGridViewManager = new FolderTreeRowsGridViewManager(RowsGrid);
        RowsGrid.AddHandler(
            Thumb.DragCompletedEvent,
            new DragCompletedEventHandler(OnColumnResizeCompleted),
            handledEventsToo: true);
        discIdJumpTimer.Interval = TypedJumpTiming.BufferInterval;
        discIdJumpTimer.Tick += OnDiscIdJumpTimerTick;
        DataContextChanged += OnDataContextChanged;
    }

    private FolderTreePaneViewModel? ViewModel => DataContext as FolderTreePaneViewModel;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        ActivateViewModel(viewModel);
    }

    // Moves view-state ownership and subscriptions when a loaded reusable control receives a new pane.
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        ClearDiscIdJumpText();
        if (!IsLoaded || e.NewValue is not FolderTreePaneViewModel viewModel)
        {
            return;
        }

        CancelSelectionPositioning();
        PersistViewState(subscribedViewModel);
        ActivateViewModel(viewModel);
    }

    private void ActivateViewModel(FolderTreePaneViewModel viewModel)
    {
        if (!ReferenceEquals(subscribedViewModel, viewModel))
        {
            if (subscribedViewModel is not null)
            {
                subscribedViewModel.SelectionRequested -= OnSelectionRequested;
            }

            subscribedViewModel = viewModel;
            subscribedViewModel.SelectionRequested += OnSelectionRequested;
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

        ApplySortDirections(viewModel);
        ApplyPendingSelection(viewModel);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ClearDiscIdJumpText();
        CancelSelectionPositioning();
        PersistViewState(subscribedViewModel);
        if (subscribedViewModel is null)
        {
            return;
        }

        subscribedViewModel.SelectionRequested -= OnSelectionRequested;
        subscribedViewModel = null;
    }

    private void PersistViewState(FolderTreePaneViewModel? viewModel)
    {
        if (viewModel is null)
        {
            return;
        }

        if (FindScrollViewer(RowsGrid) is { } scrollViewer)
        {
            viewModel.VerticalOffset = scrollViewer.VerticalOffset;
            viewModel.HorizontalOffset = scrollViewer.HorizontalOffset;
        }
    }

    private void CancelSelectionPositioning()
    {
        selectionPositioningCancellation?.Cancel();
        selectionPositioningCancellation?.Dispose();
        selectionPositioningCancellation = null;
        rowsGridViewManager.CancelCurrentPositioning();
    }

    private void OnSelectionRequested(object? sender, EventArgs e)
    {
        if (sender is FolderTreePaneViewModel viewModel)
        {
            ApplyPendingSelection(viewModel);
        }
    }

    // Replays a pending selection if its pane is active and no newer visual attempt has taken over.
    private void ApplyPendingSelection(FolderTreePaneViewModel viewModel)
    {
        if (!IsLoaded
            || !viewModel.TryGetPendingSelection(out var row, out var requestId)
            || row is null)
        {
            return;
        }

        selectionPositioningCancellation?.Cancel();
        selectionPositioningCancellation?.Dispose();
        selectionPositioningCancellation = new CancellationTokenSource();
        _ = ApplyPendingSelectionAsync(
            viewModel,
            row,
            requestId,
            selectionPositioningCancellation);
    }

    // Confirms file positioning only after WPF reports that the exact current request reached its viewport target.
    private async Task ApplyPendingSelectionAsync(
        FolderTreePaneViewModel viewModel,
        FolderTreeRowViewModel row,
        long requestId,
        CancellationTokenSource cancellation)
    {
        try
        {
            var success = await rowsGridViewManager.SelectAndAlignGroupAtTopAsync(
                row,
                focusGrid: true,
                cancellation.Token);
            if (!cancellation.IsCancellationRequested)
            {
                viewModel.CompletePendingSelection(requestId, success);
            }
        }
        catch (OperationCanceledException)
        {
            // A tab unload is not a failed request. The ViewModel retains the target
            // so the next loaded pane can complete the same visual selection.
        }
        finally
        {
            if (ReferenceEquals(selectionPositioningCancellation, cancellation))
            {
                selectionPositioningCancellation.Dispose();
                selectionPositioningCancellation = null;
            }
        }
    }

    private void OnPanePreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (TryHandleEditKey(e) || TryHandleNavigationKey(e) || TryHandleDiscIdJumpKey(e))
        {
            e.Handled = true;
        }
    }

    private bool TryHandleEditKey(KeyEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        if (e.Key != Key.Enter || Keyboard.Modifiers is not ModifierKeys.None
            || (!ReferenceEquals(source, RowsGrid) && source is not DataGridRow
                && FindAncestor<DataGridCell>(source) is null))
        {
            return false;
        }

        if (ViewModel?.EditCatalogEntryCommand is { } command && command.CanExecute(null))
        {
            command.Execute(null);
        }

        // Keep Enter from advancing the grid when the selected file has no editor target.
        return true;
    }

    // Routes supported vertical browsing keys to the physical grid while text controls keep their input.
    public bool TryHandleNavigationKey(KeyEventArgs e)
    {
        if (FindAncestor<TextBoxBase>(e.OriginalSource as DependencyObject) is not null
            || FindAncestor<ComboBox>(e.OriginalSource as DependencyObject) is not null)
        {
            return false;
        }

        return rowsGridViewManager.HandleNavigationKey(e);
    }

    // Buffers an unmodified digit sequence for the pane's catalog-number prefix jump.
    public bool TryHandleDiscIdJumpKey(KeyEventArgs e)
    {
        if (Keyboard.Modifiers is not ModifierKeys.None
            || FindAncestor<TextBoxBase>(e.OriginalSource as DependencyObject) is not null
            || FindAncestor<ComboBox>(e.OriginalSource as DependencyObject) is not null
            || !TryGetDigitText(e.Key == Key.System ? e.SystemKey : e.Key, out var text))
        {
            return false;
        }

        discIdJumpText += text;
        discIdJumpTimer.Stop();
        discIdJumpTimer.Start();
        return true;
    }

    private void OnDiscIdJumpTimerTick(object? sender, EventArgs e)
    {
        var prefix = discIdJumpText;
        ClearDiscIdJumpText();
        if (ViewModel is not { } viewModel
            || viewModel.FindFirstDiscIdMatch(prefix) is not { } row)
        {
            return;
        }

        _ = viewModel.RequestSelectionAsync(row);
    }

    private void ClearDiscIdJumpText()
    {
        discIdJumpTimer.Stop();
        discIdJumpText = string.Empty;
    }

    private static bool TryGetDigitText(Key key, out string text)
    {
        if (key is >= Key.D0 and <= Key.D9)
        {
            text = ((char)('0' + key - Key.D0)).ToString();
            return true;
        }

        if (key is >= Key.NumPad0 and <= Key.NumPad9)
        {
            text = ((char)('0' + key - Key.NumPad0)).ToString();
            return true;
        }

        text = string.Empty;
        return false;
    }

    private void OnSearchBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        rowsGridViewManager.CancelCurrentPositioning();

        if (e.Key != Key.Escape)
        {
            return;
        }

        if (ViewModel?.ClearSearchCommand.CanExecute(null) == true)
        {
            ViewModel.ClearSearchCommand.Execute(null);
        }

        FocusRowsGrid();
        e.Handled = true;
    }

    private void OnClearSearchButtonClick(object sender, RoutedEventArgs e)
    {
        FocusRowsGrid();
    }

    private void FocusRowsGrid()
    {
        if (RowsGrid.SelectedItem is FolderTreeRowViewModel row)
        {
            rowsGridViewManager.SelectAndPositionRow(row, focusGrid: true);
            return;
        }

        RowsGrid.Focus();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel?.SetSelectedRows(RowsGrid.SelectedItems.Cast<FolderTreeRowViewModel>());
    }

    private void OnRowsGridMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left
            || FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject)?.Item
                is not FolderTreeRowViewModel row
            || (row.Location is null && !row.IsRepairRow)
            || ViewModel is not { } viewModel)
        {
            return;
        }

        SelectSingleRow(row, viewModel);
        if (viewModel.EditCatalogEntryCommand.CanExecute(null))
        {
            viewModel.EditCatalogEntryCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void SelectSingleRow(FolderTreeRowViewModel row, FolderTreePaneViewModel viewModel)
    {
        if (RowsGrid.SelectedItems.Count != 1
            || !ReferenceEquals(RowsGrid.SelectedItem, row))
        {
            RowsGrid.SelectedItems.Clear();
            RowsGrid.SelectedItem = row;
        }

        viewModel.SetSelectedRows([row]);
    }

    // Persists a physical column width after the drag gesture finishes.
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

    private static T? FindAncestor<T>(DependencyObject? dependencyObject)
        where T : DependencyObject
    {
        while (dependencyObject is not null)
        {
            if (dependencyObject is T match)
            {
                return match;
            }

            dependencyObject = System.Windows.Media.VisualTreeHelper.GetParent(dependencyObject);
        }

        return null;
    }

}
