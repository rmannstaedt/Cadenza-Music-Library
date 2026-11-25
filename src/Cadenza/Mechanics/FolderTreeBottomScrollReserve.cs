using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Cadenza;

// Adds temporary scroll extent for Folder Tree's group-at-top command, including the final physical group.
public static class FolderTreeBottomScrollReserve
{
    private const double VisibleContextAllowance = 80;

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(FolderTreeBottomScrollReserve),
        new FrameworkPropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) =>
        (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) =>
        element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
    {
        if (dependencyObject is not DataGrid grid)
        {
            return;
        }

        grid.Loaded -= OnGridLayoutAvailable;
        grid.SizeChanged -= OnGridSizeChanged;
        if (e.NewValue is true)
        {
            grid.Loaded += OnGridLayoutAvailable;
            grid.SizeChanged += OnGridSizeChanged;
        }

        Apply(grid);
    }

    private static void OnGridLayoutAvailable(object sender, RoutedEventArgs e)
    {
        if (sender is DataGrid grid)
        {
            Apply(grid);
        }
    }

    private static void OnGridSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is DataGrid grid)
        {
            Apply(grid);
        }
    }

    // Applies the reserve to the virtualizing panel so recycling the final row leaves the scroll extent intact.
    private static void Apply(DataGrid grid)
    {
        grid.ApplyTemplate();
        if (FindDescendant<VirtualizingStackPanel>(grid) is not { } panel)
        {
            return;
        }

        var bottom = GetIsEnabled(grid)
            ? Math.Max(0, grid.ActualHeight - VisibleContextAllowance)
            : 0;
        panel.Margin = new Thickness(0, 0, 0, bottom);
    }

    private static T? FindDescendant<T>(DependencyObject dependencyObject)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(dependencyObject); index++)
        {
            var child = VisualTreeHelper.GetChild(dependencyObject, index);
            if (child is T match)
            {
                return match;
            }

            if (FindDescendant<T>(child) is { } descendant)
            {
                return descendant;
            }
        }

        return null;
    }
}
