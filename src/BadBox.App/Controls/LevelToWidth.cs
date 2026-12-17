using System.Globalization;
using Avalonia.Data.Converters;

namespace BadBox.App.Controls;

/// <summary>Microphone level (0..1) to a meter width in a 120 px bar, on a dB-ish curve so quiet humming still shows.</summary>
public sealed class LevelToWidth : IValueConverter
{
    public static readonly LevelToWidth Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double level = value is double d ? d : 0;
        double db = 20 * Math.Log10(Math.Max(level, 1e-4)); // -80..0
        return Math.Clamp((db + 60) / 60, 0, 1) * 120;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
