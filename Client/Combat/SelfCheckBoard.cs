using System.Windows;
using System.Windows.Controls;
using AionDPS.Ui;

namespace AionDPS.Combat;

/// <summary>The size of what a page shows never follows the size of the window.</summary>
public static class SelfCheckBoard
{
    public static bool Run()
    {
        Console.WriteLine("[selftest] Pages: their size when the window changes:");
        double[] widths = new[] { 1000.0, 1500, 1926, 2560 }.Select(window =>
        {
            var content = new Border();
            var page = new FixedPage(content);
            page.Measure(new Size(window, 900));
            page.Arrange(new Rect(0, 0, window, 900));
            page.UpdateLayout();
            return content.ActualWidth;
        }).ToArray();
        bool kept = widths.All(w => w == FixedPage.PageWidth);
        Console.WriteLine($"  -> a page is as wide in a small window as in a large one ({string.Join(" ", widths)}): {kept}");
        return kept;
    }
}
