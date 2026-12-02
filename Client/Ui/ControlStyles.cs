using System.Windows;

namespace AionDPS.Ui;

/// <summary>The dark control styles of the program (button, combo box, check box, scroll bar, tooltip, menu), kept in Styles/ControlStyles.xaml. Windows that do not get them from the
/// application take them from here; no window owns them.</summary>
internal static class ControlStyles
{
    private static ResourceDictionary? _dictionary;

    public static ResourceDictionary Dictionary => _dictionary ??= (ResourceDictionary)Application.LoadComponent(new Uri("/Ui/Styles/ControlStyles.xaml", UriKind.Relative));

    /// <summary>The style for a control type, or null when there is none.</summary>
    public static Style? Of(Type controlType) => Dictionary[controlType] as Style;
}
