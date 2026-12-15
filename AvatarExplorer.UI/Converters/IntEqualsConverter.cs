using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace AvatarExplorer.UI.Converters;

public class IntEqualsConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || parameter is null) return false;
        return System.Convert.ToInt32(value, culture) == System.Convert.ToInt32(parameter, culture);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return BindingOperations.DoNothing;
    }
}
