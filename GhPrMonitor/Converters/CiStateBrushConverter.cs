using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using GhPrMonitor.Models;

namespace GhPrMonitor.Converters;

public sealed class CiStateBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is CiState s) return s.Brush();
        return new SolidColorBrush(Color.FromRgb(0x6E, 0x77, 0x81));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
