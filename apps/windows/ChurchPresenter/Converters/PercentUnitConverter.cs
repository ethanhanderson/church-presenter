using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace ChurchPresenter.Converters;

/// <summary>Maps a 0–1 unit value to a 0–100 percent for compact inspector fields.</summary>
public sealed class PercentUnitConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is double d && !double.IsNaN(d))
            return Math.Clamp(d, 0, 1) * 100;
        return 0d;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        if (value is double d && !double.IsNaN(d))
            return Math.Clamp(d, 0, 100) / 100;
        return DependencyProperty.UnsetValue;
    }
}
