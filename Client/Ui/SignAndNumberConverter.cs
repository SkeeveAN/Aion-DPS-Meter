using System.Globalization;
using System.Windows.Data;

namespace AionDPS.Ui;

/// <summary>The sign (parameter 0) or the number (parameter 1) of a text like "⚔ 188.214" or "Active 66 %", so the two can stand in columns of their own.</summary>
public sealed class SignAndNumberConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string text = value as string ?? "";
        int gap = text.IndexOf(' ');
        return parameter as string == "0" ? (gap < 0 ? "" : text[..gap]) : text[(gap + 1)..];
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
