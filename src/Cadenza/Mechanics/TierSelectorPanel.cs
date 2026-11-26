using System.Windows;
using System.Windows.Controls;

namespace Cadenza;

// Fits the tier buttons into one row and gives longer labels the space they need within that row.
public sealed class TierSelectorPanel : Panel
{
    private (UIElement Button, double PreferredWidth)[] buttons = [];

    protected override Size MeasureOverride(Size availableSize)
    {
        var naturalSize = new Size(double.PositiveInfinity, availableSize.Height);
        buttons = InternalChildren.Cast<UIElement>()
            .Where(button => button.Visibility != Visibility.Collapsed)
            .Select(button =>
            {
                button.Measure(naturalSize);
                return (button, button.DesiredSize.Width);
            })
            .ToArray();

        var preferredWidth = buttons.Sum(button => button.PreferredWidth);
        var width = Math.Min(availableSize.Width, preferredWidth);
        if (width < preferredWidth)
        {
            // Measure wrapping at the assigned widths so the row can grow vertically.
            var widths = AllocateWidths(width);
            for (var index = 0; index < buttons.Length; index++)
            {
                buttons[index].Button.Measure(new Size(widths[index], availableSize.Height));
            }
        }

        var height = buttons.Select(button => button.Button.DesiredSize.Height).DefaultIfEmpty().Max();
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var widths = AllocateWidths(finalSize.Width);
        var left = 0d;
        for (var index = 0; index < buttons.Length; index++)
        {
            var right = index == buttons.Length - 1 ? finalSize.Width : left + widths[index];
            buttons[index].Button.Arrange(new Rect(left, 0, Math.Max(0, right - left), finalSize.Height));
            left = right;
        }

        return finalSize;
    }

    private double[] AllocateWidths(double width)
    {
        if (buttons.Length == 0)
        {
            return [];
        }

        var allLabelsFit = buttons.Sum(button => button.PreferredWidth) <= width;
        var preferredWidths = buttons.Select(button => button.PreferredWidth);
        var orderedWidths = allLabelsFit ? preferredWidths.OrderDescending() : preferredWidths.Order();
        var remainingWidth = width;
        var remainingButtons = buttons.Length;
        foreach (var preferredWidth in orderedWidths)
        {
            var equalShare = remainingWidth / remainingButtons;
            // Reserve space for long labels when possible. If wrapping is needed, keep short labels whole first.
            if (remainingButtons == 1 || (allLabelsFit ? preferredWidth <= equalShare : preferredWidth >= equalShare))
            {
                break;
            }

            remainingWidth -= preferredWidth;
            remainingButtons--;
        }

        var share = remainingWidth / remainingButtons;
        return preferredWidths.Select(preferredWidth => allLabelsFit
            ? Math.Max(preferredWidth, share)
            : Math.Min(preferredWidth, share)).ToArray();
    }
}
