using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AionDPS.Ui;

/// <summary>
/// A short line over the game that says what a hotkey did, for the hotkeys whose work is not seen anywhere else (the network log). Click-through, never takes the focus, gone by
/// itself after a few seconds; a new line takes the place of the one before.
/// </summary>
internal sealed class HotkeyNotice : Window
{
    private static HotkeyNotice? _open;

    private readonly DispatcherTimer _timer;

    private HotkeyNotice(string text, bool good)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        AltTabHidden.Apply(this);
        Title = "Aion DPS Notice";
        Content = Face(text, good);
        SourceInitialized += (_, _) =>
        {
            using var native = new NativeOverlay(this);
            native.SetClickThrough(true);
        };
        Loaded += (_, _) =>
        {
            Rect area = WindowPlacement.Primary();
            Left = area.Left + (area.Width - ActualWidth) / 2;
            Top = area.Top + area.Height * 0.2;
        };
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(good ? 4 : 7) };
        _timer.Tick += (_, _) => Close();
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>The line itself: gold rim when it worked, red when it did not.</summary>
    internal static Border Face(string text, bool good) => new()
    {
        Background = DesignerEntry.Disc, BorderBrush = good ? OverlayDesigner.Orange : Brushes.IndianRed, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(6), Padding = new Thickness(16, 9, 16, 9),
        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 560 },
    };

    public static void Say(string text, bool good)
    {
        if (AppCore.Headless)
        {
            return;
        }

        _open?.Close();
        var notice = new HotkeyNotice(text, good);
        _open = notice;
        notice.Closed += (_, _) =>
        {
            if (ReferenceEquals(_open, notice))
            {
                _open = null;
            }
        };
        notice.Show();
        notice._timer.Start();
    }
}
