using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MusicLibrary.Presentation.Services;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary
{
    public partial class MainWindow : Window
    {
        private readonly MainWindowViewModel viewModel;
        private readonly IUserSettingsStore userSettingsStore;

        public MainWindow(MainWindowViewModel viewModel, IUserSettingsStore userSettingsStore)
        {
            this.viewModel = viewModel;
            this.userSettingsStore = userSettingsStore;
            DataContext = viewModel;
            InitializeComponent();
            ApplyLibraryRowsGridColumnLayout();
            viewModel.ColumnLayout.PropertyChanged += OnColumnLayoutPropertyChanged;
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

        private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            SaveWindowBounds();
        }

        private void OnColumnLayoutPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            ApplyLibraryRowsGridColumnLayout();
        }

        private void RestoreWindowBounds()
        {
            var bounds = userSettingsStore.LoadUiState()?.WindowBounds;

            if (bounds is null || !IsVisibleOnCurrentScreens(bounds))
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
                var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
                state.WindowBounds = new StoredWindowBounds(
                    restoreBounds.Left,
                    restoreBounds.Top,
                    restoreBounds.Width,
                    restoreBounds.Height,
                    WindowState == WindowState.Maximized);

                userSettingsStore.SaveUiState(state);
            }
            catch
            {
            }
        }

        private static bool IsVisibleOnCurrentScreens(StoredWindowBounds bounds)
        {
            if (bounds.Width < 1060 || bounds.Height < 640)
            {
                return false;
            }

            var virtualScreen = new Rect(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight);
            var savedBounds = new Rect(bounds.Left, bounds.Top, bounds.Width, bounds.Height);

            return virtualScreen.Contains(savedBounds);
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
            if (e.Key != Key.Enter)
            {
                return;
            }

            if (ExecuteEditSelectionCommand())
            {
                e.Handled = true;
            }
        }

        private void OnLibraryRowsGridPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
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
            var namedColumns = LibraryRowsGrid.Columns
                .Select(column => new
                {
                    Column = column,
                    HasName = TryGetColumnName(column, out var columnName),
                    ColumnName = columnName
                })
                .Where(column => column.HasName)
                .OrderBy(column => viewModel.ColumnLayout.GetDisplayIndex(column.ColumnName))
                .ToArray();

            foreach (var namedColumn in namedColumns)
            {
                namedColumn.Column.DisplayIndex = viewModel.ColumnLayout.GetDisplayIndex(namedColumn.ColumnName);
                namedColumn.Column.Visibility = viewModel.ColumnLayout.IsColumnVisible(namedColumn.ColumnName)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                namedColumn.Column.CanUserResize = true;
            }

            foreach (var namedColumn in namedColumns)
            {
                if (namedColumn.Column.Visibility != Visibility.Visible)
                {
                    continue;
                }

                namedColumn.Column.Width = viewModel.ColumnLayout.GetWidth(namedColumn.ColumnName);
            }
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
    }
}
