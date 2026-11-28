using System.Windows;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Shows the incremental import review and passes an explicit continuation decision to the caller.
public partial class IncrementalBackupPreviewWindow : Window
{
    // Binds the prepared review and exposes the legacy identity controls only in the relevant stage.
    public IncrementalBackupPreviewWindow(IncrementalImportReviewViewModel review)
    {
        WindowResizeHitTarget.Attach(this);
        DataContext = review;
        InitializeComponent();
        LegacyMatchColumn.Visibility = review.CanReviewLegacyMatches ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnApplyClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
