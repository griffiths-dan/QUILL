using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Quill.App.Views;

public static class Converters
{
    public static readonly IValueConverter BoolToVisibility = new BooleanToVisibilityConverter();
    public static readonly IValueConverter InverseBool = new InverseBoolConverter();
    public static readonly IValueConverter InverseBoolToVisibility = new InverseBoolToVisibilityConverter();
    public static readonly IValueConverter StringToVisibility = new StringToVisibilityConverter();
    public static readonly IValueConverter NullToVisibility = new NullToVisibilityConverter();
    public static readonly IValueConverter ActiveToggleBrush = new ActiveToggleBrushConverter();
    public static readonly IValueConverter Uppercase = new UppercaseConverter();
}

/// <summary>Display-only uppercasing (e.g. date formats shown as MM/DD/YY).</summary>
public sealed class UppercaseConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture) =>
        value?.ToString()?.ToUpperInvariant() ?? "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true → translucent maize highlight (active toggle); false → transparent.</summary>
public sealed class ActiveToggleBrushConverter : IValueConverter
{
    // Theme.xaml's MaizeTintBrush; the literal is only the fallback for a host with no theme.
    private static readonly System.Windows.Media.Brush Fallback =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x59, 0xFF, 0xCB, 0x05));
    private static readonly System.Windows.Media.Brush Inactive = System.Windows.Media.Brushes.Transparent;

    static ActiveToggleBrushConverter() { Fallback.Freeze(); }

    private static System.Windows.Media.Brush Active =>
        Application.Current?.TryFindResource("MaizeTintBrush") as System.Windows.Media.Brush ?? Fallback;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b && b ? Active : Inactive;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture) =>
        value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b && !b;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b && !b;
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b && b ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class StringToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
