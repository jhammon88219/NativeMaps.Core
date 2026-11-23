using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using NativeMaps.Core.Styles;
using Windows.UI;

namespace NativeMaps.Sample.MapSettings;

/// <summary>Turns a map palette colour into a brush, for the theme previews.</summary>
public sealed class ColorRgbaToBrushConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, string language) =>
        value is ColorRgba c
            ? new SolidColorBrush(Color.FromArgb(ToByte(c.A), ToByte(c.R), ToByte(c.G), ToByte(c.B)))
            : null;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();

    private static byte ToByte(float channel) => (byte)Math.Round(Math.Clamp(channel, 0, 1) * 255);
}
