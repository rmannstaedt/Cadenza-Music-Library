using System.ComponentModel;
using System.Windows;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Hosts the common CSV and reset review, keeping the window open while SQL confirms the commit.
public partial class GenreConfigurationReviewWindow : Window
{
    private readonly GenreConfigurationReviewViewModel editor;
    private readonly Func<Window, Task<string?>>? exportCurrent;

    public GenreConfigurationReviewWindow(GenreConfigurationReviewViewModel editor, Window owner, string title,
        Func<Window, Task<string?>>? exportCurrent = null)
    {
        this.editor = editor;
        this.exportCurrent = exportCurrent;
        InitializeComponent();
        Owner = owner;
        Title = title;
        ExportCurrentButton.Visibility = exportCurrent is null ? Visibility.Collapsed : Visibility.Visible;
        DataContext = editor;
        Loaded += (_, _) => DetailsList.Focus();
        editor.Committed += OnCommitted;
    }

    protected override void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args);
        args.Cancel |= !editor.CanClose;
    }

    protected override void OnClosed(EventArgs args)
    {
        editor.Committed -= OnCommitted;
        base.OnClosed(args);
    }

    private void OnCommitted(object? sender, EventArgs args) => DialogResult = true;

    private async void OnExportCurrent(object sender, RoutedEventArgs args)
    {
        if (exportCurrent is not null)
        {
            await editor.ExportCurrentAsync(() => exportCurrent(this));
        }
    }
}
