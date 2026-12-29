using System.Windows;
using System.Windows.Controls;

namespace AionDPS.Ui;

/// <summary>
/// The place of a page in the main window: every page is laid out at one width, so pulling the window never makes anything on it larger or smaller. A wider window leaves the rest free,
/// a narrower one is reached with the scroll bar at the bottom. A page with a step gets more room in a wider window, for more of the same (one more card beside the others, all columns of a table), never for larger ones.
/// </summary>
internal sealed class FixedPage : ScrollViewer
{
    /// <summary>The main window opens so wide that this fits beside its menu.</summary>
    public const double PageWidth = 1272;

    private readonly Grid _place = new() { Width = PageWidth, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly double _step, _least;

    /// <param name="page">What is shown.</param>
    /// <param name="step">0: always the same width. Else the page grows by whole steps of this many pixels: the width of one more card, or 1 for tables that take all there is.</param>
    /// <param name="least">How narrow the page may get before it scrolls sideways: for a page that fits itself in beside the wider menu of some languages.</param>
    public FixedPage(UIElement page, double step = 0, double least = PageWidth)
    {
        _least = least;
        _step = step;
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled; // up and down the page scrolls itself
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        Focusable = false;
        _place.Children.Add(page);
        Content = _place;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        double more = double.IsInfinity(constraint.Width) ? 0 : constraint.Width - PageWidth;
        _place.Width = _step > 0 && more > 0 ? PageWidth + Math.Floor(more / _step) * _step : Math.Clamp(PageWidth + more, _least, PageWidth);
        return base.MeasureOverride(constraint);
    }
}
