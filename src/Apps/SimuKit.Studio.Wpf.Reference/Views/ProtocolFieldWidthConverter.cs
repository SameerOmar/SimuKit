using System.Globalization;
using System.Windows.Data;

namespace SimuKit.Studio.Views;

/// <summary>Maps a packet field's encoded byte width to a readable designer tile width.</summary>
public sealed class ProtocolFieldWidthConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int byteWidth) return Math.Max(96d, Math.Clamp(byteWidth, 1, 64) * 42d);
        return 84d;
    }

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException("Packet field visualization is one-way.");
}
