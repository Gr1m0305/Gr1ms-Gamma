using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Gr1msGamma.Core.Config;

namespace Gr1msGamma.App.Views;

/// <summary>true → Visible, false → Collapsed (pass "invert" as parameter to flip).</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value is true) != (parameter is "invert") ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Non-empty string / non-null → Visible, else Collapsed.</summary>
public sealed class NotEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null || value is string { Length: 0 } ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>"Ctrl+Alt+G" → ["Ctrl", "Alt", "G"] for key caps; empty → ["None"].</summary>
public sealed class HotkeyPartsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        string text when HotkeyGesture.TryParse(text, out var gesture) => gesture.DisplayParts,
        string { Length: > 0 } text => text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        _ => new[] { "None" },
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
