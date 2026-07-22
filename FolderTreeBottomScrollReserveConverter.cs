using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MusicLibrary;

public sealed class FolderTreeBottomScrollReserveConverter : IValueConverter
{
    private const double VisibleContextAllowance = 80;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var viewportHeight = value is double height && double.IsFinite(height)
            ? height
            : 0;
        return new Thickness(0, 0, 0, Math.Max(0, viewportHeight - VisibleContextAllowance));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
