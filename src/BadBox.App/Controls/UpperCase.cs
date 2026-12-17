using System.Globalization;
using Avalonia.Data.Converters;

namespace BadBox.App.Controls;

/// <summary>Shows text in capitals ("Midnight Neon" → "MIDNIGHT NEON"), for the hardware-style labels.</summary>
public sealed class UpperCase : IValueConverter
{
    public static readonly UpperCase Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.ToUpper(culture);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
