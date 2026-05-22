using System.Globalization;
using System.Windows.Data;

namespace LocalVoiceAssistant.Converters;

/// <summary>
/// Inverts a boolean value for WPF binding.
/// Used to disable the push-to-talk button while processing.
/// </summary>
public class BoolInvertConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
            return !boolValue;
        return true;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
            return !boolValue;
        return true;
    }
}
