using System.Globalization;
using System.Windows.Data;

namespace PetPilot.App.Converters;

public sealed class IsUserMessageConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var line = value as string;
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        return line.StartsWith("你：", StringComparison.Ordinal)
            || line.StartsWith("你:", StringComparison.Ordinal);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
