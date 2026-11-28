using System.Windows;
using System.Windows.Input;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Hosts the import-only mapping choices and returns to the caller before the change review.
public partial class GenreImportTierMappingWindow : Window
{
    private readonly GenreImportTierMappingViewModel editor;

    public GenreImportTierMappingWindow(GenreImportTierMappingViewModel editor, Window owner)
    {
        this.editor = editor;
        InitializeComponent();
        Owner = owner;
        DataContext = editor;
        Loaded += (_, _) => MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        editor.Confirmed += OnConfirmed;
    }

    protected override void OnClosed(EventArgs args)
    {
        editor.Confirmed -= OnConfirmed;
        base.OnClosed(args);
    }

    private void OnConfirmed(object? sender, EventArgs args) => DialogResult = true;
}
