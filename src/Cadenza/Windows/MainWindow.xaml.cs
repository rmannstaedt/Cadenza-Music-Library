using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Cadenza.Application.Models;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza
{
    // Hosts the shell and implements WPF-only routing, grid realization, docking, and detached window mechanics.
    public partial class MainWindow : Window
    {
        private readonly MainWindowViewModel viewModel;
        private readonly IUserSettingsStore userSettingsStore;
        private readonly LibraryRowsGridViewManager libraryRowsGridViewManager;
        private readonly EditorViewportFollowSession editorViewportFollowSession = new();
        private readonly TaskCompletionSource initialWorkspaceLoaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly DispatcherTimer categoryJumpTimer = new();
        private readonly Dictionary<FolderTreePaneViewModel, DetachedFolderTreeWindow> detachedFolderTreeWindows = new();
        private readonly HashSet<FolderTreeWorkspaceViewModel> subscribedFolderTreeWorkspaces = [];
        private HwndSource? windowMessageSource;
        private EditorWindow? editorWindow;
        private EditorBrowserReloadRequest? pendingEditorBrowserReload;
        private LibraryViewRow? lastFollowedEditorSavedRow;
        private LibraryViewRow? pendingEditorCloseSelectionRestore;
        private string categoryJumpText = string.Empty;
        private int userViewSettlementGeneration;
        private bool closeConfirmed;
        private bool isShuttingDown;

        // Connects shell view-model state to WPF controls, window ownership, sizing, and native input.
        public MainWindow(MainWindowViewModel viewModel, IUserSettingsStore userSettingsStore)
        {
            WindowResizeHitTarget.Attach(this);
            this.viewModel = viewModel;
            this.userSettingsStore = userSettingsStore;
            TypographyResources.Apply(System.Windows.Application.Current.Resources, viewModel.TextSize.Offset);
            DataContext = viewModel;
            InitializeComponent();
            libraryRowsGridViewManager = new LibraryRowsGridViewManager(
                LibraryRowsGrid,
                () => viewModel.Browser.SelectedRow,
                ShouldPreserveGroupHeaders);
            categoryJumpTimer.Interval = TypedJumpTiming.BufferInterval;
            categoryJumpTimer.Tick += OnCategoryJumpTimerTick;
            ApplyLibraryRowsGridColumnLayout();
            viewModel.Browser.SelectedViewChanged += OnBrowserSelectedViewChanged;
            viewModel.Browser.SelectedRowRestored += OnBrowserSelectedRowRestored;
            viewModel.Browser.SelectedRowAlignedToTopRequested += OnBrowserSelectedRowAlignedToTopRequested;
            viewModel.Browser.RowsViewportResetRequested += OnBrowserRowsViewportResetRequested;
            viewModel.Browser.RowsLoaded += OnBrowserRowsLoaded;
            viewModel.Browser.PropertyChanged += OnBrowserPropertyChanged;
            viewModel.EditorBrowserReloadStarting += OnEditorBrowserReloadStarting;
            viewModel.EditorBrowserReloadCompleted += OnEditorBrowserReloadCompleted;
            viewModel.EditorActivationRequested += OnEditorActivationRequested;
            viewModel.Editor.PropertyChanged += OnEditorPropertyChanged;
            viewModel.TextSize.PropertyChanged += OnTextSizePropertyChanged;
            viewModel.FolderTreeWorkspacesChanged += OnFolderTreeWorkspacesChanged;
            OnFolderTreeWorkspacesChanged(this, EventArgs.Empty);
            RestoreWindowBounds();
            Loaded += OnLoaded;
            Closing += OnClosing;
            LibraryRowsGrid.AddHandler(
                Thumb.DragCompletedEvent,
                new DragCompletedEventHandler(OnLibraryRowsGridColumnResizeCompleted),
                true);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            windowMessageSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            windowMessageSource?.AddHook(OnWindowMessage);
        }

        protected override void OnClosed(EventArgs e)
        {
            if (windowMessageSource is not null)
            {
                windowMessageSource.RemoveHook(OnWindowMessage);
                windowMessageSource = null;
            }

            base.OnClosed(e);
        }

        internal Task InitialWorkspaceLoaded => initialWorkspaceLoaded.Task;

        internal CultureInfo MusicIndexComparisonCulture => viewModel.Browser.LibraryRowsView.Culture ?? CultureInfo.CurrentCulture;

        // Finishes first-view initialization and signals readiness for background index maintenance.
        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoaded;
            await viewModel.InitializeAsync();
            ApplyLibraryRowsGridColumnLayout();
            initialWorkspaceLoaded.TrySetResult();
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
            viewModel.TextSize.PropertyChanged -= OnTextSizePropertyChanged;
            isShuttingDown = true;
            CloseDetachedFolderTreeWindows();
            viewModel.FolderTreeWorkspacesChanged -= OnFolderTreeWorkspacesChanged;
            foreach (var workspace in subscribedFolderTreeWorkspaces.ToArray())
            {
                DetachFolderTreeWorkspaceHandlers(workspace);
            }
            viewModel.Browser.SelectedRowRestored -= OnBrowserSelectedRowRestored;
            viewModel.Browser.SelectedRowAlignedToTopRequested -= OnBrowserSelectedRowAlignedToTopRequested;
            viewModel.Browser.RowsViewportResetRequested -= OnBrowserRowsViewportResetRequested;
            viewModel.Browser.RowsLoaded -= OnBrowserRowsLoaded;
            viewModel.Browser.PropertyChanged -= OnBrowserPropertyChanged;
            viewModel.EditorBrowserReloadStarting -= OnEditorBrowserReloadStarting;
            viewModel.EditorBrowserReloadCompleted -= OnEditorBrowserReloadCompleted;
            viewModel.EditorActivationRequested -= OnEditorActivationRequested;
            SaveWindowBounds();
            if (viewModel.Editor.IsEditorOpen)
            {
                viewModel.Editor.CloseEditor();
            }

            CloseEditorWindowFromViewModel();
        }

        private void OnTextSizePropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TextSizeSettingsViewModel.Offset))
            {
                TypographyResources.Apply(System.Windows.Application.Current.Resources, viewModel.TextSize.Offset);
            }
        }

        private void OnFolderTreeTabPreviewMouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (FindAncestor<TabItem>(e.OriginalSource as DependencyObject)?.DataContext
                is FolderTreePaneViewModel pane
                && viewModel.FolderTree is not null)
            {
                DetachFolderTreePane(viewModel.FolderTree, pane);
                e.Handled = true;
            }
        }

        private void OnFolderTreeTabsPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (FindVisualDescendant<FolderTreePane>(FolderTreeTabs) is { } pane
                && pane.TryHandleNavigationKey(e))
            {
                e.Handled = true;
            }
        }

        private void OnFolderTreeWorkspacesChanged(object? sender, EventArgs e)
        {
            foreach (var workspace in subscribedFolderTreeWorkspaces.Except(viewModel.FolderTreeWorkspaces).ToArray())
            {
                DetachFolderTreeWorkspaceHandlers(workspace);
            }
            foreach (var workspace in viewModel.FolderTreeWorkspaces.Where(subscribedFolderTreeWorkspaces.Add))
            {
                workspace.DetachRequested += OnFolderTreeDetachRequested;
                workspace.ReattachRequested += OnFolderTreeReattachRequested;
                workspace.PaneActivationRequested += OnFolderTreePaneActivationRequested;
                workspace.TransformationPreviewRequested += OnFolderTransformationPreviewRequested;
                workspace.ManagedNotesPreviewRequested += OnManagedNotesPreviewRequested;
            }
        }

        private void DetachFolderTreeWorkspaceHandlers(FolderTreeWorkspaceViewModel workspace)
        {
            subscribedFolderTreeWorkspaces.Remove(workspace);
            workspace.DetachRequested -= OnFolderTreeDetachRequested;
            workspace.ReattachRequested -= OnFolderTreeReattachRequested;
            workspace.PaneActivationRequested -= OnFolderTreePaneActivationRequested;
            workspace.TransformationPreviewRequested -= OnFolderTransformationPreviewRequested;
            workspace.ManagedNotesPreviewRequested -= OnManagedNotesPreviewRequested;
        }

        private void OnFolderTreeDetachRequested(object? sender, FolderTreePaneViewModel pane)
        {
            if (sender is FolderTreeWorkspaceViewModel workspace)
            {
                DetachFolderTreePane(workspace, pane);
            }
        }

        private void OnFolderTreeReattachRequested(object? sender, FolderTreePaneViewModel pane)
        {
            if (sender is FolderTreeWorkspaceViewModel workspace)
            {
                ReattachFolderTreePane(workspace, pane);
            }
        }

        private void OnFolderTreePaneActivationRequested(object? sender, FolderTreePaneViewModel pane)
        {
            if (detachedFolderTreeWindows.TryGetValue(pane, out var window))
            {
                window.Activate();
            }
        }

        private void OnFolderTransformationPreviewRequested(
            object? sender,
            AudioFolderTransformationPreviewRequestedEventArgs e)
        {
            var previewWindow = new FolderTransformationPreviewWindow(e.Preview)
            {
                Owner = this
            };
            previewWindow.ShowDialog();
        }

        private void OnManagedNotesPreviewRequested(
            object? sender,
            ManagedNotesPreviewRequestedEventArgs e)
        {
            var previewWindow = new ManagedNotesPreviewWindow(e.Preview)
            {
                Owner = this
            };
            previewWindow.ShowDialog();
        }

        private void DetachFolderTreePane(
            FolderTreeWorkspaceViewModel workspace,
            FolderTreePaneViewModel pane)
        {
            if (detachedFolderTreeWindows.ContainsKey(pane))
            {
                return;
            }

            workspace.Detach(pane);
            var window = new DetachedFolderTreeWindow(
                pane,
                IsPointerOverFolderTreeTabStrip,
                SetFolderTreeDropHighlight);
            window.ReattachRequested += (_, _) => ReattachFolderTreePane(workspace, pane);
            detachedFolderTreeWindows.Add(pane, window);
            window.Show();
            window.Activate();
        }

        private void ReattachFolderTreePane(
            FolderTreeWorkspaceViewModel workspace,
            FolderTreePaneViewModel pane)
        {
            workspace.Reattach(pane);
            if (detachedFolderTreeWindows.Remove(pane, out var window))
            {
                window.CloseFromCoordinator();
            }
        }

        private void CloseDetachedFolderTreeWindows()
        {
            foreach (var window in detachedFolderTreeWindows.Values.ToArray())
            {
                window.CloseFromCoordinator();
            }

            detachedFolderTreeWindows.Clear();
        }

        private bool IsPointerOverFolderTreeTabStrip()
        {
            if (isShuttingDown || !viewModel.IsFolderTreeActive || !GetCursorPos(out var point))
            {
                return false;
            }

            var localPoint = FolderTreeTabs.PointFromScreen(new Point(point.X, point.Y));
            return localPoint.X >= 0
                && localPoint.Y >= 0
                && localPoint.X <= FolderTreeTabs.ActualWidth
                && localPoint.Y <= 36;
        }

        private void SetFolderTreeDropHighlight(bool isVisible)
        {
            FolderTreeTabs.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty,
                isVisible ? "Cadenza.BronzeBrush" : "Cadenza.ControlBorderBrush");
            FolderTreeTabs.BorderThickness = isVisible ? new Thickness(3) : new Thickness(1);
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out NativePoint point);

        // Matches the Win32 point layout used to read the native pointer position for tab docking.
        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DiscEditorWorkspaceViewModel.IsEditorOpen))
            {
                UpdateEditorWindowState();

                if (viewModel.Editor.IsEditorOpen)
                {
                    var sourceDiscId = viewModel.Editor.ViewportFollowSourceDiscId;
                    editorViewportFollowSession.Start(
                        sourceDiscId,
                        sourceDiscId is int discId
                            && libraryRowsGridViewManager.IsDiscVisible(discId),
                        viewModel.Editor.EditorSessionVersion);
                    lastFollowedEditorSavedRow = null;
                }
                else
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

        private void OnEditorActivationRequested(object? sender, EventArgs e) => ShowEditorWindow();

        private void ShowEditorWindow()
        {
            if (editorWindow is not null)
            {
                if (editorWindow.WindowState == WindowState.Minimized)
                {
                    editorWindow.WindowState = WindowState.Normal;
                }

                editorWindow.Activate();
                return;
            }

            editorWindow = new EditorWindow(viewModel.Editor, viewModel.ConfirmEditorWindowCloseAsync);
            RestoreEditorWindowBounds(editorWindow);
            editorWindow.Closing += OnEditorWindowClosing;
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
            window.Closing -= OnEditorWindowClosing;
            window.Closed -= OnEditorWindowClosed;
            SaveEditorWindowBounds(window);
            window.CloseFromViewModel();
        }

        private void OnEditorWindowClosing(object? sender, CancelEventArgs e)
        {
            if (!e.Cancel && sender is EditorWindow window)
            {
                SaveEditorWindowBounds(window);
            }
        }

        private void OnEditorWindowClosed(object? sender, EventArgs e)
        {
            if (sender is EditorWindow window)
            {
                window.Closing -= OnEditorWindowClosing;
                window.Closed -= OnEditorWindowClosed;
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

        private void OnBrowserSelectedViewChanged(object? sender, LibraryViewOption e)
        {
            BeginUserViewChange();
            ClearCategoryJumpText();
            ApplyLibraryRowsGridColumnLayout();

            if (viewModel.Browser.IsFolderTreeView)
            {
                ScheduleUserViewChangeSettlement();
            }
        }

        private void OnBrowserSelectedRowRestored(object? sender, LibraryViewRow row)
        {
            if (pendingEditorBrowserReload is { } request
                && row.DiscId == request.DiscId
                && row.TrackId == request.TrackId
                && editorViewportFollowSession.TryAcceptSavedRow(
                    request,
                    targetRowIsAvailable: true))
            {
                lastFollowedEditorSavedRow = row;
                pendingEditorCloseSelectionRestore = row;
                libraryRowsGridViewManager.PositionEditorSavedRow(row);
                return;
            }

            if (viewModel.Editor.IsEditorOpen)
            {
                pendingEditorCloseSelectionRestore = row;
                PositionLibraryRowsGridRow(row);
                return;
            }

            RestoreLibraryRowsGridSelectionAfterBinding(row, focusGrid: false);
        }

        private void OnEditorBrowserReloadStarting(
            object? sender,
            EditorBrowserReloadRequest request)
        {
            pendingEditorBrowserReload = request;
        }

        private void OnEditorBrowserReloadCompleted(
            object? sender,
            EditorBrowserReloadCompletedEventArgs e)
        {
            if (!ReferenceEquals(pendingEditorBrowserReload, e.Request))
            {
                return;
            }

            if (!e.RestoredTargetRow)
            {
                _ = editorViewportFollowSession.TryAcceptSavedRow(
                    e.Request,
                    targetRowIsAvailable: false);
            }

            pendingEditorBrowserReload = null;
        }

        private void OnBrowserRowsLoaded(object? sender, EventArgs e)
        {
            ScheduleUserViewChangeSettlement();
        }

        private void OnBrowserRowsViewportResetRequested(object? sender, EventArgs e)
        {
            libraryRowsGridViewManager.ScheduleViewportReset();
        }

        private void OnBrowserPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(LibraryBrowserViewModel.DataScope))
            {
                BeginUserViewChange();
            }
        }

        private void OnBrowserSelectedRowAlignedToTopRequested(object? sender, LibraryViewRow row)
        {
            if (viewModel.Editor.IsEditorOpen)
            {
                pendingEditorCloseSelectionRestore = row;
            }

            libraryRowsGridViewManager.CancelPendingViewportReset();
            SelectLibraryRow(row);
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
            if (e.ChangedButton != MouseButton.Left
                || FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject)?.Item
                    is not LibraryViewRow row)
            {
                return;
            }

            SelectSingleLibraryRow(row);
            if (ExecuteCommandIfAvailable(viewModel.CatalogRowDoubleClickCommand))
            {
                e.Handled = true;
            }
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
            if (viewModel.IsFolderTreeActive)
            {
                HandleFolderTreeRowsNavigationKey(e);
                return;
            }

            if (!viewModel.IsCatalogViewActive)
            {
                return;
            }

            HandleLibraryRowsNavigationKey(e);
        }

        private void OnNavigationTreePreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not TreeView treeView)
            {
                return;
            }

            var position = e.GetPosition(treeView);
            var treeViewItem = FindTreeViewItemAtRowPosition(treeView, position);

            if (treeViewItem is null)
            {
                return;
            }

            if (IsNavigationTreeExpanderHit(
                treeView,
                treeViewItem,
                e.OriginalSource as DependencyObject,
                position))
            {
                e.Handled = true;
                if (treeViewItem.DataContext is LibraryNavigationItem navigationItem)
                {
                    viewModel.Browser.ToggleNavigationCategoryExpansion(navigationItem);
                }

                return;
            }

            treeViewItem.IsSelected = true;
            treeViewItem.Focus();
            e.Handled = true;
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            var originalSource = e.OriginalSource as DependencyObject;

            if (TryHandleStandardMediaPlayPause(e))
            {
                ClearCategoryJumpText();
                e.Handled = true;
                return;
            }

            if (TryHandleMainWindowShortcut(e))
            {
                ClearCategoryJumpText();
                e.Handled = true;
                return;
            }

            if (IsTextEntryControl(originalSource) || PersistentErrorTextBox.IsKeyboardFocusWithin)
            {
                return;
            }

            if (viewModel.IsFolderTreeActive
                && HandleFolderTreeRowsNavigationKey(e))
            {
                return;
            }

            if (viewModel.IsCatalogViewActive
                && HandleLibraryRowsNavigationKey(e))
            {
                return;
            }

            if (Keyboard.Modifiers is ModifierKeys.None
                && e.Key is Key.Enter or Key.Return
                && !IsCommandControl(originalSource)
                && ExecuteEditSelectionCommand())
            {
                e.Handled = true;
                return;
            }

            if (viewModel.IsFolderTreeActive)
            {
                if (HandleFolderTreeDiscIdJumpKey(e))
                {
                    e.Handled = true;
                }

                return;
            }

            if (Keyboard.Modifiers is not ModifierKeys.None
                || !TryGetTypedJumpText(e.Key == Key.System ? e.SystemKey : e.Key, out var text))
            {
                return;
            }

            if (TryHandleCategoryJumpText(text))
            {
                e.Handled = true;
            }
        }

        private bool TryHandleMainWindowShortcut(KeyEventArgs e)
        {
            if (Keyboard.Modifiers is not ModifierKeys.Control)
            {
                return false;
            }

            var key = e.Key == Key.System ? e.SystemKey : e.Key;

            switch (key)
            {
                case Key.F:
                    SearchBox.Focus();
                    SearchBox.SelectAll();
                    return true;
                case Key.D:
                    ExecuteCommandIfAvailable(viewModel.Editor.StartNewDiscCommand);
                    return true;
                case Key.T:
                    ExecuteCommandIfAvailable(viewModel.Editor.StartNewTrackCommand);
                    return true;
                case Key.E:
                    ExecuteCommandIfAvailable(viewModel.Editor.EditSelectionCommand);
                    return true;
                case Key.P:
                    TryPlayCurrentContext();
                    return true;
                case Key.L when viewModel.IsCatalogViewActive:
                    ExecuteCommandIfAvailable(viewModel.ListDiscFilesCommand);
                    return true;
                case Key.O:
                    ExecuteCommandIfAvailable(viewModel.IsFolderTreeActive
                        ? viewModel.FolderTree?.SelectedPane?.RevealInFileManagerCommand
                        : viewModel.OpenDiscFolderCommand);
                    return true;
                default:
                    return false;
            }
        }

        private bool TryHandleStandardMediaPlayPause(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;

            return IsActive
                && MediaKeyInputRouting.IsStandardMediaPlayPause(
                    key,
                    Keyboard.Modifiers,
                    viewModel.InteractionSettings.UseAlternateMediaKeyHandling)
                && TryPlayCurrentContext();
        }

        private IntPtr OnWindowMessage(
            IntPtr windowHandle,
            int message,
            IntPtr wordParameter,
            IntPtr longParameter,
            ref bool handled)
        {
            if (IsActive
                && MediaKeyInputRouting.IsNativeMediaPlayPause(message, longParameter)
                && TryPlayCurrentContext())
            {
                handled = true;
                // WM_APPCOMMAND requires TRUE when handled; zero lets DefWindowProc
                // forward the same media command to the Windows shell.
                return new IntPtr(1);
            }

            return IntPtr.Zero;
        }

        // Invokes the active pane or catalog playback command and reports whether it accepted the input.
        private bool TryPlayCurrentContext()
        {
            return ExecuteCommandIfAvailable(viewModel.IsFolderTreeActive
                ? viewModel.FolderTree?.SelectedPane?.PlayInMusicPlayerCommand
                : viewModel.PlayDiscCommand);
        }

        private static bool ExecuteCommandIfAvailable(ICommand? command)
        {
            if (command?.CanExecute(null) != true)
            {
                return false;
            }

            command.Execute(null);
            return true;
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

        private void OnSearchBoxTextChanged(object sender, TextChangedEventArgs e)
        {
            BeginUserViewChange();
        }

        private void OnClearSearchButtonClick(object sender, RoutedEventArgs e)
        {
            FocusLibraryRowsGrid();
        }

        private void OnSettingsButtonClick(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { ContextMenu: { } contextMenu } button)
            {
                return;
            }

            contextMenu.PlacementTarget = button;
            contextMenu.Placement = PlacementMode.Bottom;
            contextMenu.IsOpen = true;
        }

        // Passes deliberate grid selection to the shell while keeping restoration and scope publication from reopening the editor.
        private async void OnLibraryRowsGridSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            libraryRowsGridViewManager.NotifySelectionChanged();
            await viewModel.SelectRowsAndRefreshSelectionEditorAsync(GetSelectedTrackRows());
        }

        private void OnLibraryRowsGridPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            BeginUserViewChange();

            if ((Keyboard.Modifiers & ModifierKeys.Shift) != ModifierKeys.Shift
                || FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject)?.Item is not LibraryViewRow row)
            {
                return;
            }

            if (libraryRowsGridViewManager.SelectRangeToRow(row))
            {
                e.Handled = true;
            }
        }

        private IReadOnlyCollection<LibraryViewRow> GetSelectedTrackRows()
        {
            return LibraryRowsGrid.SelectedItems
                .OfType<LibraryViewRow>()
                .Where(row => row.TrackId is not null)
                .ToArray();
        }

        private void SelectSingleLibraryRow(LibraryViewRow row)
        {
            if (LibraryRowsGrid.SelectedItems.Count != 1
                || !ReferenceEquals(LibraryRowsGrid.SelectedItem, row))
            {
                LibraryRowsGrid.SelectedItems.Clear();
                LibraryRowsGrid.SelectedItem = row;
            }

            viewModel.Browser.SelectedRow = row;
            viewModel.SelectRows([row]);
        }

        private void FocusLibraryRowsGrid()
        {
            libraryRowsGridViewManager.FocusAndPositionSelectedRow();
        }

        private void OnViewNavigationPreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (viewModel.IsFolderTreeActive
                || IsTextEntryControl(e.OriginalSource as DependencyObject))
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

        private static bool IsCommandControl(DependencyObject? dependencyObject)
        {
            return FindAncestor<ButtonBase>(dependencyObject) is not null
                || FindAncestor<MenuItem>(dependencyObject) is not null;
        }

        private void OnLibraryRowsGridPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            ScheduleUserViewChangeSettlement();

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

        private void OnLibraryRowsGridPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            BeginUserViewChange();
            ScheduleUserViewChangeSettlement();
        }

        private void OnLibraryRowsGridColumnResizeCompleted(object sender, DragCompletedEventArgs e)
        {
            SaveVisibleColumnWidths();
        }

        private void OnLibraryRowsGridSorting(object sender, DataGridSortingEventArgs e)
        {
            BeginUserViewChange();
            e.Handled = true;
            libraryRowsGridViewManager.ResetRangeSelection();

            if (!TryGetColumnName(e.Column, out var columnName))
            {
                return;
            }

            var direction = viewModel.Browser.SortRowsByColumn(columnName);
            ApplyLibraryRowsGridSortDirections();
            e.Column.SortDirection = direction;
            ScheduleUserViewChangeSettlement();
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

        // Rebuilds columns for the new layout so WPF cannot carry stale column state across views.
        private void ApplyLibraryRowsGridColumnLayout()
        {
            libraryRowsGridViewManager.ResetRangeSelection();
            LibraryRowsGrid.Columns.Clear();

            foreach (var columnName in viewModel.ColumnLayout.GetVisibleColumnNames())
            {
                LibraryRowsGrid.Columns.Add(CreateLibraryRowsGridColumn(columnName));
            }

            ApplyLibraryRowsGridSortDirections();
            libraryRowsGridViewManager.ScheduleViewportReset();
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

        private void ApplyLibraryRowsGridSortDirections()
        {
            foreach (var column in LibraryRowsGrid.Columns)
            {
                column.SortDirection = TryGetColumnName(column, out var columnName)
                    && string.Equals(columnName, viewModel.Browser.ActiveSortColumnName, StringComparison.Ordinal)
                        ? viewModel.Browser.ActiveSortDirection
                        : null;
            }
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

        private bool HandleLibraryRowsNavigationKey(KeyEventArgs e)
        {
            if (!libraryRowsGridViewManager.HandleNavigationKey(e))
            {
                return false;
            }

            e.Handled = true;
            BeginUserViewChange();
            ScheduleUserViewChangeSettlement();
            return true;
        }

        private bool HandleFolderTreeRowsNavigationKey(KeyEventArgs e)
        {
            if (FindVisualDescendant<FolderTreePane>(FolderTreeSurface) is not { } pane
                || !pane.TryHandleNavigationKey(e))
            {
                return false;
            }

            e.Handled = true;
            BeginUserViewChange();
            ScheduleUserViewChangeSettlement();
            return true;
        }

        private bool HandleFolderTreeDiscIdJumpKey(KeyEventArgs e)
        {
            return FindVisualDescendant<FolderTreePane>(FolderTreeSurface) is { } pane
                && pane.TryHandleDiscIdJumpKey(e);
        }

        private bool ExecuteEditSelectionCommand() =>
            ExecuteCommandIfAvailable(viewModel.IsFolderTreeActive
                ? viewModel.FolderTree?.SelectedPane?.EditCatalogEntryCommand
                : viewModel.Editor.EditSelectionCommand);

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

            libraryRowsGridViewManager.CancelPendingViewportReset();
            SelectLibraryRow(row, focusGrid: true);
            return true;
        }

        private void SelectLibraryRow(LibraryViewRow row, bool focusGrid = false)
        {
            libraryRowsGridViewManager.SelectAndPositionRowForJump(row, focusGrid);
        }

        private void PositionLibraryRowsGridRow(LibraryViewRow row)
        {
            libraryRowsGridViewManager.PositionRowWithoutSelectionChange(row);
        }

        private void RestoreLibraryRowsGridSelectionAfterEditorCloses()
        {
            var row = pendingEditorCloseSelectionRestore ?? viewModel.Browser.SelectedRow;
            pendingEditorCloseSelectionRestore = null;

            if (row is null)
            {
                EndEditorViewportFollow();
                return;
            }

            viewModel.SelectRows(new[] { row });

            if (lastFollowedEditorSavedRow is { } savedRow
                && editorViewportFollowSession.IsActive
                && savedRow.DiscId == editorViewportFollowSession.FollowedDiscId
                && savedRow.DiscId == row.DiscId
                && savedRow.TrackId == row.TrackId)
            {
                libraryRowsGridViewManager.RestoreEditorSavedRow(savedRow, focusGrid: true);
            }
            else
            {
                RestoreLibraryRowsGridSelection(row, focusGrid: true);
            }

            EndEditorViewportFollow();
        }

        private void BeginUserViewChange()
        {
            editorViewportFollowSession.MarkUserViewChange();
        }

        private void ScheduleUserViewChangeSettlement()
        {
            if (!editorViewportFollowSession.IsActive)
            {
                return;
            }

            var generation = ++userViewSettlementGeneration;
            _ = Dispatcher.InvokeAsync(
                () =>
                {
                    if (generation != userViewSettlementGeneration
                        || !editorViewportFollowSession.IsActive)
                    {
                        return;
                    }

                    var followedDiscId = editorViewportFollowSession.FollowedDiscId;
                    editorViewportFollowSession.SettleUserViewChange(
                        followedDiscId is int discId
                            && libraryRowsGridViewManager.IsDiscVisible(discId));
                },
                DispatcherPriority.ContextIdle);
        }

        private void EndEditorViewportFollow()
        {
            userViewSettlementGeneration++;
            pendingEditorBrowserReload = null;
            lastFollowedEditorSavedRow = null;
            editorViewportFollowSession.End();
        }

        private void RestoreLibraryRowsGridSelection(LibraryViewRow row, bool focusGrid)
        {
            libraryRowsGridViewManager.RestoreSingleRowSelection(row, focusGrid);
        }

        private void RestoreLibraryRowsGridSelectionAfterBinding(LibraryViewRow row, bool focusGrid)
        {
            // A browser reload can publish its restored row before WPF has applied the
            // replacement ItemsSource. Let data binding and item generation settle so
            // the grid can establish a real selection as well as a viewport anchor.
            _ = LibraryRowsGrid.Dispatcher.InvokeAsync(
                () =>
                {
                    if (ReferenceEquals(viewModel.Browser.SelectedRow, row))
                    {
                        RestoreLibraryRowsGridSelection(row, focusGrid);
                    }
                },
                DispatcherPriority.Loaded);
        }

        private LibraryViewRow? FindCategoryJumpRow(string prefix)
        {
            return LibraryRowTypedJump.FindFirstMatch(
                viewModel.Browser.LibraryRowsView.Cast<LibraryViewRow>(),
                prefix,
                ShouldJumpUseCategory(),
                viewModel.ColumnLayout.GetVisibleColumnNames().FirstOrDefault());
        }

        private bool ShouldJumpUseCategory()
        {
            return LibraryGridLayout.IsCategorizedIndexView(viewModel.Browser.SelectedView)
                || LibraryGridLayout.ShouldGroupByCategory(viewModel.Browser.SelectedView);
        }

        private bool ShouldPreserveGroupHeaders()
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

        private static T? FindVisualDescendant<T>(DependencyObject dependencyObject)
            where T : DependencyObject
        {
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(dependencyObject); index++)
            {
                var child = VisualTreeHelper.GetChild(dependencyObject, index);
                if (child is T match)
                {
                    return match;
                }

                if (FindVisualDescendant<T>(child) is { } descendant)
                {
                    return descendant;
                }
            }

            return null;
        }

        private static bool IsNavigationTreeExpanderHit(
            TreeView treeView,
            TreeViewItem item,
            DependencyObject? originalSource,
            Point position)
        {
            if (!item.HasItems)
            {
                return false;
            }

            if (FindAncestor<ToggleButton>(originalSource) is not null)
            {
                return true;
            }

            // The Windows theme can draw the glyph outside PART_Header and report the
            // TreeViewItem itself as the original source. The leading lane of a parent
            // item is the stable visual location reserved for its expansion affordance.
            var itemLeft = item
                .TransformToAncestor(treeView)
                .Transform(new Point(0, 0))
                .X;
            if (position.X >= itemLeft && position.X < itemLeft + 20)
            {
                return true;
            }

            if (item.Template.FindName("Expander", item) is not FrameworkElement expander
                || !expander.IsVisible)
            {
                return false;
            }

            var topLeft = expander.TransformToAncestor(treeView).Transform(new Point(0, 0));
            var bounds = new Rect(topLeft, expander.RenderSize);
            return bounds.Contains(position);
        }

        private static TreeViewItem? FindTreeViewItemAtRowPosition(TreeView treeView, Point position)
        {
            return EnumerateDescendants<TreeViewItem>(treeView)
                .Where(item => item.IsVisible)
                .Where(item => item.DataContext is not LibraryNavigationItem { IsSeparator: true })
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
