using System.Windows;

namespace AionDPS.Ui;

/// <summary>The rows of the live meter (the widget in the interface and the overlay over the game): the templates live in Styles/Shared.xaml; where the program has not merged that file
/// (the test modes), it is loaded from there once.</summary>
internal static class MeterRowTemplates
{
    private static ResourceDictionary? _own;

    private static DataTemplate Find(string key)
    {
        if (Application.Current?.TryFindResource(key) is DataTemplate found)
        {
            return found;
        }

        _own ??= (ResourceDictionary)Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative));
        return (DataTemplate)_own[key];
    }

    /// <summary>The look with one chip per player.</summary>
    public static DataTemplate Chip => Find("Meter.ChipRow");

    /// <summary>The same in the look of the main window (the widget there, not the overlay over the game).</summary>
    public static DataTemplate Card => Find("Meter.CardRow");

    /// <summary>The look with one dense line per player.</summary>
    public static DataTemplate Compact => Find("Meter.CompactRow");
}
