using System.Windows;
using System.Windows.Input;

namespace MusicLibrary;

public partial class QuickReferenceWindow : Window
{
    public QuickReferenceWindow()
    {
        WindowResizeHitTarget.Attach(this);
        InitializeComponent();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        e.Handled = true;
        Close();
    }

    private void OnCloseButtonClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
