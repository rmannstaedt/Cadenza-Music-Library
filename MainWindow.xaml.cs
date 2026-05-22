using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.Services;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary
{
    public partial class MainWindow : Window
    {
        private readonly MainWindowViewModel viewModel;
        private readonly IUserSettingsStore userSettingsStore;
        private readonly DispatcherTimer categoryJumpTimer = new();
        private const double SingleGroupedHeaderReserve = 22;
        private const double NestedGroupedHeaderReserve = 38;
        private DispatcherOperation? pendingLibraryRowsGridViewportReset;
        private EditorWindow? editorWindow;
        private LibraryViewRow? pendingEditorCloseSelectionRestore;
        private string categoryJumpText = string.Empty;
        private bool closeConfirmed;

        public MainWindow(MainWindowViewModel viewModel, IUserSettingsStore userSettingsStore)
        {
            this.viewModel = viewModel;
            this.userSettingsStore = userSettingsStore;
            DataContext = viewModel;
            InitializeComponent();
            categoryJumpTimer.Interval = GetKeyboardRepeatDelay();
            categoryJumpTimer.Tick += OnCategoryJumpTimerTick;
            ApplyLibraryRowsGridColumnLayout();
            viewModel.Browser.SelectedViewChanged += OnBrowserSelectedViewChanged;
            viewModel.Browser.SelectedRowRestored += OnBrowserSelectedRowRestored;
            viewModel.Editor.PropertyChanged += OnEditorPropertyChanged;
            RestoreWindowBounds();
            Loaded += OnLoaded;
            Closing += OnClosing;
            LibraryRowsGrid.AddHandler(
                Thumb.DragCompletedEvent,
                new DragCompletedEventHandler(OnLibraryRowsGridColumnResizeCompleted),
                true);
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoaded;
            await viewModel.InitializeAsync();
            ApplyLibraryRowsGridColumnLayout();
            await Dispatcher.InvokeAsync(
                ApplyLibraryRowsGridColumnLayout,
                DispatcherPriority.ContextIdle);
        }

        private async void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!closeConfirmed
                && viewModel.Editor.IsEditorOpen
                && viewModel.Editor.HasUnsavedChanges)
            {
                e.Cancel = true;

                if (await viewModel.ConfirmEditorExternalCloseAsync())
                {
                    viewModel.Editor.CloseEditor();
                    closeConfirmed = true;
                    _ = Dispatcher.InvokeAsync(Close, DispatcherPriority.Background);
                }

                return;
            }

            viewModel.Editor.PropertyChanged -= OnEditorPropertyChanged;
            viewModel.Browser.SelectedRowRestored -= OnBrowserSelectedRowRestored;
            SaveWindowBounds();
            if (viewModel.Editor.IsEditorOpen)
            {
                viewModel.Editor.CloseEditor();
            }

            CloseEditorWindowFromViewModel();
        }

        private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DiscEditorWorkspaceViewModel.IsEditorOpen))
            {
                UpdateEditorWindowState();

                if (!viewModel.Editor.IsEditorOpen)
                {
                    RestoreLibraryRowsGridSelectionAfterEditorCloses();
                }
            }
        }

        private void UpdateEditorWindowState()
        {
            if (viewModel.Editor.IsEditorOpen)
            {
                ShowEditorWindow();
                return;
            }

            if (editorWindow?.IsClosing != true)
            {
                CloseEditorWindowFromViewModel();
            }
        }

        private void ShowEditorWindow()
        {
            if (editorWindow is not null)
            {
                editorWindow.Activate();
                return;
            }

            editorWindow = new EditorWindow(viewModel.Editor, viewModel.ConfirmEditorExternalCloseAsync);
            RestoreEditorWindowBounds(editorWindow);
            editorWindow.Closed += OnEditorWindowClosed;
            editorWindow.Show();
            editorWindow.Activate();
        }

        private void CloseEditorWindowFromViewModel()
        {
            if (editorWindow is null)
            {
                return;
            }

            var window = editorWindow;
            editorWindow = null;
            window.Closed -= OnEditorWindowClosed;
            SaveEditorWindowBounds(window);
            window.CloseFromViewModel();
        }

        private void OnEditorWindowClosed(object? sender, EventArgs e)
        {
            if (sender is EditorWindow window)
            {
                SaveEditorWindowBounds(window);
            }

            editorWindow = null;

            if (viewModel.Editor.IsEditorOpen)
            {
                viewModel.Editor.CloseEditor();
            }
        }

        private void RestoreEditorWindowBounds(EditorWindow window)
        {
            var bounds = WindowBoundsPlacement.FitToVirtualScreen(
                userSettingsStore.LoadUiState()?.EditorWindowBounds,
                GetVirtualScreen(),
                WindowBoundsPlacement.EditorMinimumWidth,
                WindowBoundsPlacement.EditorMinimumHeight);

            if (bounds is null)
            {
                CenterEditorWindowOverMainWindow(window);
                return;
            }

            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = bounds.Left;
            window.Top = bounds.Top;
            window.Width = bounds.Width;
            window.Height = bounds.Height;

            if (bounds.IsMaximized)
            {
                window.WindowState = WindowState.Maximized;
            }
        }

        private void CenterEditorWindowOverMainWindow(EditorWindow window)
        {
            var ownerWidth = ActualWidth > 0 ? ActualWidth : Width;
            var ownerHeight = ActualHeight > 0 ? ActualHeight : Height;
            var windowWidth = window.Width > 0 ? window.Width : WindowBoundsPlacement.EditorMinimumWidth;
            var windowHeight = window.Height > 0 ? window.Height : WindowBoundsPlacement.EditorMinimumHeight;
            var virtualScreen = GetVirtualScreen();

            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = ClampToRange(
                Left + ((ownerWidth - windowWidth) / 2),
                virtualScreen.Left,
                virtualScreen.Right - windowWidth);
            window.Top = ClampToRange(
                Top + ((ownerHeight - windowHeight) / 2),
                virtualScreen.Top,
                virtualScreen.Bottom - windowHeight);
        }

        private static double ClampToRange(double value, double min, double max)
        {
            return max < min ? min : Math.Clamp(value, min, max);
        }

        private void SaveEditorWindowBounds(EditorWindow window)
        {
            try
            {
                userSettingsStore.SaveUiState(WindowBoundsPlacement.CaptureEditorWindowBounds(
                    userSettingsStore.LoadUiState(),
                    window.RestoreBounds,
                    window.WindowState == WindowState.Maximized));
            }
            catch
            {
            }
        }

        private async void OnBrowserSelectedViewChanged(object? sender, LibraryViewOption e)
        {
            ClearCategoryJumpText();
            await Dispatcher.InvokeAsync(
                ApplyLibraryRowsGridColumnLayout,
                DispatcherPriority.ContextIdle);
        }

        private void OnBrowserSelectedRowRestored(object? sender, LibraryViewRow row)
        {
            if (viewModel.Editor.IsEditorOpen)
            {
                pendingEditorCloseSelectionRestore = row;
                return;
            }

            RestoreLibraryRowsGridSelection(row, focusGrid: false);
        }

        private void RestoreWindowBounds()
        {
            var bounds = WindowBoundsPlacement.FitToVirtualScreen(
                userSettingsStore.LoadUiState()?.WindowBounds,
                GetVirtualScreen());

            if (bounds is null)
            {
                return;
            }

            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = bounds.Left;
            Top = bounds.Top;
            Width = bounds.Width;
            Height = bounds.Height;

            if (bounds.IsMaximized)
            {
                WindowState = WindowState.Maximized;
            }
        }

        private void SaveWindowBounds()
        {
            try
            {
                var restoreBounds = RestoreBounds;
                userSettingsStore.SaveUiState(WindowBoundsPlacement.CaptureWindowBounds(
                    userSettingsStore.LoadUiState(),
                    restoreBounds,
                    WindowState == WindowState.Maximized));
            }
            catch
            {
            }
        }

        private static Rect GetVirtualScreen()
        {
            return new Rect(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight);
        }

        private void OnLibraryRowsGridMouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject) is null)
            {
                return;
            }

            ExecuteEditSelectionCommand();
        }

        private void OnLibraryRowsGridPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (HandleLibraryRowsNavigationKey(e))
            {
                return;
            }

            if (e.Key != Key.Enter)
            {
                return;
            }

            if (ExecuteEditSelectionCommand())
            {
                e.Handled = true;
            }
        }

        private void OnNavigationTreePreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!IsLibraryRowsNavigationKey(e))
            {
                return;
            }

            HandleLibraryRowsNavigationKey(e);
        }

        private void OnNavigationTreePreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not TreeView treeView
                || FindAncestor<ToggleButton>(e.OriginalSource as DependencyObject) is not null)
            {
                return;
            }

            var position = e.GetPosition(treeView);
            var treeViewItem = FindTreeViewItemAtRowPosition(treeView, position);

            if (treeViewItem is null)
            {
                return;
            }

            treeViewItem.IsSelected = true;
            treeViewItem.Focus();
            e.Handled = true;
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (IsTextEntryControl(e.OriginalSource as DependencyObject)
                || Keyboard.Modifiers is not ModifierKeys.None
                || !TryGetTypedJumpText(e.Key == Key.System ? e.SystemKey : e.Key, out var text))
            {
                return;
            }

            if (TryHandleCategoryJumpText(text))
            {
                e.Handled = true;
            }
        }

        private void OnSearchBoxPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape)
            {
                return;
            }

            if (viewModel.Browser.ClearSearchCommand.CanExecute(null))
            {
                viewModel.Browser.ClearSearchCommand.Execute(null);
            }

            FocusLibraryRowsGrid();
            e.Handled = true;
        }

        private void OnClearSearchButtonClick(object sender, RoutedEventArgs e)
        {
            FocusLibraryRowsGrid();
        }

        private async void OnLibraryRowsGridSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            await viewModel.SelectRowsAndRefreshSelectionEditorAsync(GetSelectedTrackRows());
        }

        private IReadOnlyCollection<LibraryViewRow> GetSelectedTrackRows()
        {
            return LibraryRowsGrid.SelectedItems
                .OfType<LibraryViewRow>()
                .Where(row => row.TrackId is not null)
                .ToArray();
        }

        private void FocusLibraryRowsGrid()
        {
            Dispatcher.InvokeAsync(
                () =>
                {
                    LibraryRowsGrid.Focus();

                    if (LibraryRowsGrid.SelectedItem is not null)
                    {
                        LibraryRowsGrid.ScrollIntoView(LibraryRowsGrid.SelectedItem);
                    }
                },
                DispatcherPriority.ContextIdle);
        }

        private void OnViewNavigationPreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (IsTextEntryControl(e.OriginalSource as DependencyObject))
            {
                return;
            }

            if (!TryHandleCategoryJumpText(e.Text))
            {
                return;
            }

            e.Handled = true;
        }

        private static bool IsTextEntryControl(DependencyObject? dependencyObject)
        {
            return FindAncestor<TextBoxBase>(dependencyObject) is not null
                || FindAncestor<ComboBox>(dependencyObject) is not null;
        }

        private void OnLibraryRowsGridPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject) is not null)
            {
                return;
            }

            var header = FindAncestor<DataGridColumnHeader>(e.OriginalSource as DependencyObject);

            if (header?.Column is null)
            {
                return;
            }

            if (TryGetColumnName(header.Column, out var columnName))
            {
                viewModel.ColumnLayout.SaveColumnWidth(columnName, header.Column.ActualWidth);
            }
        }

        private async void OnLibraryRowsGridColumnResizeCompleted(object sender, DragCompletedEventArgs e)
        {
            await Dispatcher.InvokeAsync(
                SaveVisibleColumnWidths,
                DispatcherPriority.ContextIdle);
        }

        private void SaveVisibleColumnWidths()
        {
            foreach (var column in LibraryRowsGrid.Columns)
            {
                if (TryGetColumnName(column, out var columnName))
                {
                    SaveColumnWidth(column, columnName);
                }
            }
        }

        private void SaveColumnWidth(DataGridColumn column, string columnName)
        {
            if (column.Visibility != Visibility.Visible)
            {
                return;
            }

            viewModel.ColumnLayout.SaveColumnWidth(columnName, column.ActualWidth);
        }

        private bool TryGetColumnName(DataGridColumn column, out string columnName)
        {
            columnName = column.SortMemberPath;
            return !string.IsNullOrWhiteSpace(columnName);
        }

        private void ApplyLibraryRowsGridColumnLayout()
        {
            LibraryRowsGrid.Columns.Clear();

            foreach (var columnName in viewModel.ColumnLayout.GetVisibleColumnNames())
            {
                LibraryRowsGrid.Columns.Add(CreateLibraryRowsGridColumn(columnName));
            }

            ScheduleLibraryRowsGridViewportReset();
        }

        private DataGridTextColumn CreateLibraryRowsGridColumn(string columnName)
        {
            var column = new DataGridTextColumn
            {
                Binding = new Binding(columnName),
                CanUserResize = true,
                Header = GetColumnHeader(columnName),
                MinWidth = LibraryGridLayout.MinimumStoredColumnWidth,
                SortMemberPath = columnName,
                Width = viewModel.ColumnLayout.GetWidth(columnName)
            };

            if (TryGetColumnElementStyle(columnName, out var elementStyle))
            {
                column.ElementStyle = elementStyle;
            }

            return column;
        }

        private string GetColumnHeader(string columnName)
        {
            return columnName switch
            {
                LibraryGridLayout.DiscIndexColumnName => "CD",
                LibraryGridLayout.TitleColumnName => viewModel.ColumnLayout.TitleColumnHeader,
                LibraryGridLayout.OpusColumnName => "opus",
                LibraryGridLayout.ConductorColumnName => "conductor",
                LibraryGridLayout.OrchestraColumnName => "orchestra",
                LibraryGridLayout.PerformedByColumnName => "performed by",
                LibraryGridLayout.GenreColumnName => "genre",
                _ => columnName
            };
        }

        private bool TryGetColumnElementStyle(string columnName, out Style? style)
        {
            var resourceKey = columnName switch
            {
                LibraryGridLayout.DiscIndexColumnName => "IndentedDiscIndexText",
                LibraryGridLayout.TitleColumnName => "IndentedRowText",
                LibraryGridLayout.OpusColumnName => "IndentedOpusText",
                LibraryGridLayout.ConductorColumnName => "IndentedConductorText",
                LibraryGridLayout.OrchestraColumnName => "IndentedOrchestraText",
                LibraryGridLayout.PerformedByColumnName => "IndentedPerformedByText",
                LibraryGridLayout.GenreColumnName => "IndentedGenreText",
                _ => null
            };

            style = resourceKey is null
                ? null
                : TryFindResource(resourceKey) as Style;

            return style is not null;
        }

        private void ResetLibraryRowsGridViewport()
        {
            pendingLibraryRowsGridViewportReset = null;
            LibraryRowsGrid.UpdateLayout();

            var scrollViewer = FindDescendant<ScrollViewer>(LibraryRowsGrid);

            if (scrollViewer is null)
            {
                return;
            }

            scrollViewer.ScrollToLeftEnd();
            scrollViewer.ScrollToTop();
        }

        private void ScheduleLibraryRowsGridViewportReset()
        {
            CancelPendingLibraryRowsGridViewportReset();
            pendingLibraryRowsGridViewportReset = Dispatcher.InvokeAsync(
                ResetLibraryRowsGridViewport,
                DispatcherPriority.Loaded);
        }

        private void CancelPendingLibraryRowsGridViewportReset()
        {
            if (pendingLibraryRowsGridViewportReset?.Status == DispatcherOperationStatus.Pending)
            {
                pendingLibraryRowsGridViewportReset.Abort();
            }

            pendingLibraryRowsGridViewportReset = null;
        }

        private bool HandleLibraryRowsNavigationKey(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var scrollViewer = FindDescendant<ScrollViewer>(LibraryRowsGrid);

            if (scrollViewer is null)
            {
                return false;
            }

            CancelPendingLibraryRowsGridViewportReset();

            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (key == Key.Home)
                {
                    SelectLibraryRowAt(0);
                    scrollViewer.ScrollToTop();
                    scrollViewer.ScrollToLeftEnd();
                    e.Handled = true;
                    return true;
                }

                if (key == Key.End)
                {
                    SelectLibraryRowAt(LibraryRowsGrid.Items.Count - 1);
                    scrollViewer.ScrollToBottom();
                    scrollViewer.ScrollToLeftEnd();
                    e.Handled = true;
                    return true;
                }
            }

            switch (key)
            {
                case Key.Up:
                    SelectAdjacentLibraryRow(-1);
                    e.Handled = true;
                    return true;
                case Key.Down:
                    SelectAdjacentLibraryRow(1);
                    e.Handled = true;
                    return true;
                case Key.Home:
                    SelectLibraryRowAt(0);
                    e.Handled = true;
                    return true;
                case Key.End:
                    SelectLibraryRowAt(LibraryRowsGrid.Items.Count - 1);
                    e.Handled = true;
                    return true;
                case Key.Left:
                    ScrollLibraryRowsHorizontally(scrollViewer, -1);
                    e.Handled = true;
                    return true;
                case Key.Right:
                    ScrollLibraryRowsHorizontally(scrollViewer, 1);
                    e.Handled = true;
                    return true;
                case Key.PageUp:
                    SelectAdjacentLibraryRow(-GetVisibleRowPageSize(scrollViewer));
                    e.Handled = true;
                    return true;
                case Key.PageDown:
                    SelectAdjacentLibraryRow(GetVisibleRowPageSize(scrollViewer));
                    e.Handled = true;
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsLibraryRowsNavigationKey(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;

            return key is Key.Up
                or Key.Down
                or Key.Left
                or Key.Right
                or Key.PageUp
                or Key.PageDown
                or Key.Home
                or Key.End;
        }

        private void SelectAdjacentLibraryRow(int offset)
        {
            if (LibraryRowsGrid.Items.Count == 0)
            {
                return;
            }

            var currentIndex = GetDisplayedSelectedRowIndex();
            var nextIndex = Math.Clamp(currentIndex + offset, 0, LibraryRowsGrid.Items.Count - 1);

            SelectLibraryRowAt(nextIndex);
        }

        private void SelectLibraryRowAt(int index)
        {
            if (LibraryRowsGrid.Items.Count == 0)
            {
                return;
            }

            var nextIndex = Math.Clamp(index, 0, LibraryRowsGrid.Items.Count - 1);

            LibraryRowsGrid.SelectedIndex = nextIndex;
            LibraryRowsGrid.ScrollIntoView(LibraryRowsGrid.SelectedItem);
        }

        private int GetDisplayedSelectedRowIndex()
        {
            if (viewModel.Browser.SelectedRow is null)
            {
                return 0;
            }

            for (var index = 0; index < LibraryRowsGrid.Items.Count; index++)
            {
                if (LibraryRowsGrid.Items[index] is LibraryViewRow row
                    && HasSameRowIdentity(row, viewModel.Browser.SelectedRow))
                {
                    return index;
                }
            }

            return 0;
        }

        private static bool HasSameRowIdentity(LibraryViewRow left, LibraryViewRow right)
        {
            return left.DiscId == right.DiscId
                && left.TrackId == right.TrackId;
        }

        private int GetVisibleRowPageSize(ScrollViewer scrollViewer)
        {
            return Math.Max(1, (int)Math.Floor(scrollViewer.ViewportHeight / Math.Max(1, LibraryRowsGrid.RowHeight)));
        }

        private void ScrollLibraryRowsHorizontally(ScrollViewer scrollViewer, int direction)
        {
            var step = LibraryRowsGrid.Columns
                .Where(column => column.Visibility == Visibility.Visible)
                .Select(column => column.ActualWidth)
                .FirstOrDefault(width => width > 0);

            scrollViewer.ScrollToHorizontalOffset(
                scrollViewer.HorizontalOffset + (direction * Math.Max(step, 80)));
        }

        private bool ExecuteEditSelectionCommand()
        {
            if (!viewModel.Editor.EditSelectionCommand.CanExecute(null))
            {
                return false;
            }

            viewModel.Editor.EditSelectionCommand.Execute(null);
            return true;
        }

        private static bool TryGetTypedJumpText(Key key, out string text)
        {
            if (key is >= Key.A and <= Key.Z)
            {
                text = key.ToString();
                return true;
            }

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

        private bool TryHandleCategoryJumpText(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Any(character => !char.IsLetterOrDigit(character)))
            {
                return false;
            }

            categoryJumpText += text;
            categoryJumpTimer.Stop();
            categoryJumpTimer.Start();
            return true;
        }

        private bool TrySelectCategory(string prefix)
        {
            var row = FindCategoryJumpRow(prefix);

            if (row is null)
            {
                return false;
            }

            CancelPendingLibraryRowsGridViewportReset();
            SelectLibraryRow(row);
            return true;
        }

        private void SelectLibraryRow(LibraryViewRow row)
        {
            Dispatcher.InvokeAsync(
                () => PositionLibraryRowsGridForCategoryJump(row),
                DispatcherPriority.Loaded);
        }

        private void RestoreLibraryRowsGridSelectionAfterEditorCloses()
        {
            var row = pendingEditorCloseSelectionRestore ?? viewModel.Browser.SelectedRow;
            pendingEditorCloseSelectionRestore = null;

            if (row is null)
            {
                return;
            }

            viewModel.SelectRows(new[] { row });
            RestoreLibraryRowsGridSelection(row, focusGrid: true);
        }

        private void RestoreLibraryRowsGridSelection(LibraryViewRow row, bool focusGrid)
        {
            Dispatcher.InvokeAsync(
                () =>
                {
                    PositionLibraryRowsGridForCategoryJump(row);
                    Dispatcher.InvokeAsync(
                        () =>
                        {
                            LibraryRowsGrid.SelectedItems.Clear();
                            LibraryRowsGrid.SelectedItem = row;
                            LibraryRowsGrid.SelectedItems.Add(row);

                            if (focusGrid)
                            {
                                LibraryRowsGrid.Focus();
                            }
                        },
                        DispatcherPriority.ContextIdle);
                },
                DispatcherPriority.Loaded);
        }

        private void PositionLibraryRowsGridForCategoryJump(LibraryViewRow row)
        {
            var shouldPreserveGroupHeaders = ShouldJumpPreserveGroupHeaders();

            if (shouldPreserveGroupHeaders)
            {
                PositionGroupedLibraryRowsGridForCategoryJump(row);
                return;
            }

            LibraryRowsGrid.ScrollIntoView(row);
            LibraryRowsGrid.UpdateLayout();

            if (FindDescendant<ScrollViewer>(LibraryRowsGrid) is not { } scrollViewer)
            {
                LibraryRowsGrid.SelectedItem = row;
                return;
            }

            AlignRowToTop(scrollViewer, row);
            LibraryRowsGrid.UpdateLayout();
            LibraryRowsGrid.SelectedItem = row;
        }

        private void PositionGroupedLibraryRowsGridForCategoryJump(LibraryViewRow row)
        {
            if (FindDescendant<ScrollViewer>(LibraryRowsGrid) is not { } scrollViewer)
            {
                LibraryRowsGrid.SelectedItem = row;
                return;
            }

            LibraryRowsGrid.SelectedItem = row;
            LibraryRowsGrid.ScrollIntoView(row);
            LibraryRowsGrid.UpdateLayout();
            Dispatcher.InvokeAsync(
                () => CompleteGroupedLibraryRowsGridPosition(row, scrollViewer),
                DispatcherPriority.ContextIdle);
        }

        private void CompleteGroupedLibraryRowsGridPosition(LibraryViewRow row, ScrollViewer scrollViewer)
        {
            LibraryRowsGrid.ScrollIntoView(row);
            LibraryRowsGrid.UpdateLayout();
            AlignGroupedRowBelowHeaders(scrollViewer, row);
            LibraryRowsGrid.UpdateLayout();
            LibraryRowsGrid.SelectedItem = row;
        }

        private void AlignGroupedRowBelowHeaders(ScrollViewer scrollViewer, LibraryViewRow row)
        {
            if (LibraryRowsGrid.ItemContainerGenerator.ContainerFromItem(row) is not DataGridRow dataGridRow)
            {
                return;
            }

            var rowTop = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
            var targetOffset = scrollViewer.VerticalOffset
                + rowTop
                - GetRowsViewportTop(scrollViewer)
                - GetGroupedHeaderReserve(row);

            scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
        }

        private static double GetGroupedHeaderReserve(LibraryViewRow row)
        {
            // Group headers are not data rows, so they are not always available as realized containers.
            // Keep these measured fallback reserves local to typed-jump positioning until a broader
            // grouped-header measurement pass is justified.
            return string.IsNullOrWhiteSpace(row.Subcategory)
                ? SingleGroupedHeaderReserve
                : NestedGroupedHeaderReserve;
        }

        private void AlignRowToTop(ScrollViewer scrollViewer, LibraryViewRow row)
        {
            if (LibraryRowsGrid.ItemContainerGenerator.ContainerFromItem(row) is not DataGridRow dataGridRow)
            {
                return;
            }

            var rowTop = dataGridRow.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
            var targetOffset = scrollViewer.VerticalOffset + rowTop - GetRowsViewportTop(scrollViewer);

            scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
        }

        private double GetRowsViewportTop(ScrollViewer scrollViewer)
        {
            if (FindDescendant<DataGridColumnHeadersPresenter>(LibraryRowsGrid) is FrameworkElement headersPresenter)
            {
                var headerTop = headersPresenter.TransformToAncestor(scrollViewer).Transform(new Point(0, 0)).Y;
                return headerTop + headersPresenter.ActualHeight;
            }

            return 0;
        }

        private LibraryViewRow? FindCategoryJumpRow(string prefix)
        {
            return LibraryRowTypedJump.FindNextMatch(
                viewModel.Browser.LibraryRowsView.Cast<LibraryViewRow>(),
                viewModel.Browser.SelectedRow,
                prefix,
                ShouldJumpUseCategory(),
                viewModel.ColumnLayout.GetVisibleColumnNames().FirstOrDefault());
        }

        private bool ShouldJumpUseCategory()
        {
            return LibraryGridLayout.IsCategorizedIndexView(viewModel.Browser.SelectedView)
                || LibraryGridLayout.ShouldGroupByCategory(viewModel.Browser.SelectedView);
        }

        private bool ShouldJumpPreserveGroupHeaders()
        {
            return ShouldJumpUseCategory();
        }

        private void OnCategoryJumpTimerTick(object? sender, EventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(categoryJumpText) && TrySelectCategory(categoryJumpText))
            {
            }

            ClearCategoryJumpText();
        }

        private void ClearCategoryJumpText()
        {
            categoryJumpTimer.Stop();
            categoryJumpText = string.Empty;
        }

        private static TimeSpan GetKeyboardRepeatDelay()
        {
            return TimeSpan.FromMilliseconds(Math.Max(500, (SystemParameters.KeyboardDelay + 1) * 250));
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

                var descendant = FindDescendant<T>(child);

                if (descendant is not null)
                {
                    return descendant;
                }
            }

            return null;
        }

        private static TreeViewItem? FindTreeViewItemAtRowPosition(TreeView treeView, Point position)
        {
            return EnumerateDescendants<TreeViewItem>(treeView)
                .Where(item => item.IsVisible)
                .Select(item => new { Item = item, Bounds = GetTreeViewItemHeaderBounds(treeView, item) })
                .FirstOrDefault(item => position.Y >= item.Bounds.Top && position.Y <= item.Bounds.Bottom)
                ?.Item;
        }

        private static Rect GetTreeViewItemHeaderBounds(TreeView treeView, TreeViewItem item)
        {
            item.ApplyTemplate();

            if (item.Template.FindName("PART_Header", item) is FrameworkElement header)
            {
                return new Rect(
                    header.TransformToAncestor(treeView).Transform(new Point(0, 0)),
                    new Size(treeView.ActualWidth, header.ActualHeight));
            }

            var topLeft = item.TransformToAncestor(treeView).Transform(new Point(0, 0));
            var headerHeight = Math.Min(item.ActualHeight, 20);

            return new Rect(topLeft, new Size(treeView.ActualWidth, headerHeight));
        }

        private static IEnumerable<T> EnumerateDescendants<T>(DependencyObject dependencyObject)
            where T : DependencyObject
        {
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(dependencyObject); index++)
            {
                var child = VisualTreeHelper.GetChild(dependencyObject, index);

                if (child is T match)
                {
                    yield return match;
                }

                foreach (var descendant in EnumerateDescendants<T>(child))
                {
                    yield return descendant;
                }
            }
        }
    }
}
