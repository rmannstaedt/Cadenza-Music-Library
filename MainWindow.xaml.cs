using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary
{
    public partial class MainWindow : Window
    {
        private readonly MainWindowViewModel viewModel;

        public MainWindow(MainWindowViewModel viewModel)
        {
            this.viewModel = viewModel;
            DataContext = viewModel;
            InitializeComponent();
            RestoreWindowBounds();
            Loaded += OnLoaded;
            Closing += OnClosing;
            LibraryRowsGrid.AddHandler(
                Thumb.DragCompletedEvent,
                new DragCompletedEventHandler(OnLibraryRowsGridColumnResizeCompleted));
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoaded;
            await viewModel.InitializeAsync();
        }

        private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            SaveWindowBounds();
        }

        private void RestoreWindowBounds()
        {
            var bounds = MainWindowViewModel.LoadUiState()?.WindowBounds;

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
                var state = MainWindowViewModel.LoadUiState() ?? new MainWindowViewModel.StoredUiState();
                state.WindowBounds = new MainWindowViewModel.StoredWindowBounds(
                    restoreBounds.Left,
                    restoreBounds.Top,
                    restoreBounds.Width,
                    restoreBounds.Height,
                    WindowState == WindowState.Maximized);

                MainWindowViewModel.SaveUiState(state);
            }
            catch
            {
            }
        }

        private static bool IsVisibleOnCurrentScreens(MainWindowViewModel.StoredWindowBounds bounds)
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
                viewModel.SaveColumnWidth(columnName, header.Column.Width);
            }
        }

        private void OnLibraryRowsGridColumnResizeCompleted(object sender, DragCompletedEventArgs e)
        {
            SaveVisibleColumnWidths();
        }

        private void SaveVisibleColumnWidths()
        {
            SaveColumnWidth(LibraryRowsGrid.Columns[0], "DiscIndex");
            SaveColumnWidth(LibraryRowsGrid.Columns[1], "Title");
            SaveColumnWidth(LibraryRowsGrid.Columns[2], "Opus");
            SaveColumnWidth(LibraryRowsGrid.Columns[3], "Conductor");
            SaveColumnWidth(LibraryRowsGrid.Columns[4], "Orchestra");
            SaveColumnWidth(LibraryRowsGrid.Columns[5], "Artist");
            SaveColumnWidth(LibraryRowsGrid.Columns[6], "Genre");
        }

        private void SaveColumnWidth(DataGridColumn column, string columnName)
        {
            if (column.Visibility != Visibility.Visible)
            {
                return;
            }

            viewModel.SaveColumnWidth(columnName, column.Width);
        }

        private bool TryGetColumnName(DataGridColumn column, out string columnName)
        {
            if (column == LibraryRowsGrid.Columns[0])
            {
                columnName = "DiscIndex";
                return true;
            }

            if (column == LibraryRowsGrid.Columns[1])
            {
                columnName = "Title";
                return true;
            }

            if (column == LibraryRowsGrid.Columns[2])
            {
                columnName = "Opus";
                return true;
            }

            if (column == LibraryRowsGrid.Columns[3])
            {
                columnName = "Conductor";
                return true;
            }

            if (column == LibraryRowsGrid.Columns[4])
            {
                columnName = "Orchestra";
                return true;
            }

            if (column == LibraryRowsGrid.Columns[5])
            {
                columnName = "Artist";
                return true;
            }

            if (column == LibraryRowsGrid.Columns[6])
            {
                columnName = "Genre";
                return true;
            }

            columnName = string.Empty;
            return false;
        }

        private bool ExecuteEditSelectionCommand()
        {
            if (!viewModel.EditSelectionCommand.CanExecute(null))
            {
                return false;
            }

            viewModel.EditSelectionCommand.Execute(null);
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
