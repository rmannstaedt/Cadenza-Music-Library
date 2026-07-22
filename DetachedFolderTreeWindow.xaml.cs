using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

public partial class DetachedFolderTreeWindow : Window
{
    private readonly Func<bool> isOverMainTabStrip;
    private readonly Action<bool> setDropHighlight;
    private bool allowClose;

    public DetachedFolderTreeWindow(
        FolderTreePaneViewModel pane,
        Func<bool> isOverMainTabStrip,
        Action<bool> setDropHighlight)
    {
        this.isOverMainTabStrip = isOverMainTabStrip;
        this.setDropHighlight = setDropHighlight;
        DataContext = pane;
        InitializeComponent();
    }

    public event EventHandler? ReattachRequested;

    public void CloseFromCoordinator()
    {
        allowClose = true;
        Close();
    }

    private void OnTitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 1 || e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        DragMove();
        var shouldReattach = isOverMainTabStrip();
        setDropHighlight(false);

        if (shouldReattach)
        {
            ReattachRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnLocationChanged(object? sender, EventArgs e)
    {
        setDropHighlight(isOverMainTabStrip());
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        ReattachRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (allowClose)
        {
            setDropHighlight(false);
            return;
        }

        e.Cancel = true;
        _ = Dispatcher.BeginInvoke(() => ReattachRequested?.Invoke(this, EventArgs.Empty));
    }
}
