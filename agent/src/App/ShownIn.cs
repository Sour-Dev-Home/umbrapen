using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Umbrapen.App;

/// <summary>
/// Shows a part while a value is one of the parameter's, which commas part. Without a parameter: while there is a value.
/// </summary>
public sealed class ShownIn : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (parameter is string names ? names.Split(',').Contains(value?.ToString()) : value is not null)
            ? Visibility.Visible
            : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
