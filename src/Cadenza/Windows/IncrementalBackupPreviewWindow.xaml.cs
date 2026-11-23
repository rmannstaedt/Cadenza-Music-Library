using System.Windows;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

public partial class IncrementalBackupPreviewWindow : Window
{
    public IncrementalBackupPreviewWindow(IncrementalImportReviewViewModel review)
    {
        WindowResizeHitTarget.Attach(this);
        DataContext = review;
        InitializeComponent();
        LegacyMatchColumn.Visibility = review.CanReviewLegacyMatches ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnApplyClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
