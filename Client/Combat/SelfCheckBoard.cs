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

        // a page with a step grows by whole steps only: one more card, never larger ones; in a small window it is as wide as the others
        double[] grown = new[] { 1000.0, 1272, 1671, 1680, 2100 }.Select(window =>
        {
            var content = new Border();
            var page = new FixedPage(content, 408);
            page.Measure(new Size(window, 900));
            page.Arrange(new Rect(0, 0, window, 900));
            page.UpdateLayout();
            return content.ActualWidth;
        }).ToArray();
        bool stepped = grown.SequenceEqual(new[] { 1272.0, 1272, 1272, 1680, 2088 });
        Console.WriteLine($"  -> a page of cards gets room for whole cards only ({string.Join(" ", grown)}): {stepped}");

        // the bar at the foot of the checklist moves the columns, and they move the bar (in a window that is never shown)
        var bar = new System.Windows.Controls.Primitives.ScrollBar { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
        var lanes = new StackPanel { Width = 1000, Height = 50 };
        var side = new ChecklistTable.SideScroll(lanes, bar) { Width = 400, Height = 50 };
        bool moves;
        using (var hidden = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("selftest", 400, 50) { WindowStyle = unchecked((int)0x80000000) }) { RootVisual = side })
        {
            void Settle() => side.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Settle();
            bool seen = bar.Visibility == Visibility.Visible && bar.Maximum == 600;
            bar.Value = 250;
            Settle();
            bool pulled = side.HorizontalOffset == 250;
            side.ScrollToHorizontalOffset(400);
            Settle();
            bool followed = bar.Value == 400;
            lanes.Width = 300;
            Settle();
            moves = seen && pulled && followed && bar.Visibility == Visibility.Collapsed;
            Console.WriteLine($"  -> the bar of the checklist: there {seen}, moves the columns {pulled}, follows them {followed}, gone when all fit {bar.Visibility == Visibility.Collapsed}");
        }

        return kept && stepped && moves;
    }
}
