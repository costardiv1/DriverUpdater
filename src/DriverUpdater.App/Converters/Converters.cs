using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DriverUpdater.App.Converters;

/// <summary>True quando o driver tem mais que N anos (parâmetro, padrão 3).</summary>
public sealed class IsOldDriverConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var limit = double.TryParse(parameter as string, NumberStyles.Any, CultureInfo.InvariantCulture, out var p) ? p : 3;
        return value is double age && age > limit;
    }
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value is true) ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
