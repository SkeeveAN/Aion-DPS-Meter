using System.Windows;
using System.Windows.Controls;

namespace AionDPS.Ui;

/// <summary>
/// The place of a page in the main window: every page is laid out at one width, so pulling the window never makes anything on it larger or smaller. A wider window leaves the rest free,
/// a narrower one is reached with the scroll bar at the bottom.
/// </summary>
internal sealed class FixedPage : ScrollViewer
{
    /// <summary>The main window opens so wide that this fits beside its menu.</summary>
    public const double PageWidth = 1272;

    public FixedPage(UIElement page)
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled; // up and down the page scrolls itself
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        Focusable = false;
        Content = new Grid { Width = PageWidth, HorizontalAlignment = HorizontalAlignment.Left, Children = { page } };
    }
}
