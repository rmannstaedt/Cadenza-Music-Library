using System.ComponentModel;
using System.Windows;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Hosts the tier-name draft and closes only after a confirmed commit or cancellation.
public partial class TierNamesWindow : Window
{
    private readonly TierNamesViewModel editor;

    public TierNamesWindow(TierNamesViewModel editor, Window owner)
    {
        this.editor = editor;
        InitializeComponent();
        Owner = owner;
        DataContext = editor;
        Loaded += (_, _) => CuratedName.Focus();
        editor.Committed += OnCommitted;
    }

    protected override void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args);
        args.Cancel |= editor.IsBusy;
    }

    protected override void OnClosed(EventArgs args)
    {
        editor.Committed -= OnCommitted;
        base.OnClosed(args);
    }

    private void OnCommitted(object? sender, EventArgs args) => DialogResult = true;
}
