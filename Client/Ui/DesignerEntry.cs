using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AionDPS.Ui;

/// <summary>
/// The button of the normal view that opens the overlay designer: a round overlay symbol with the key that does the same. It sits where the player put it (the "+" of the
/// designer is the same button and is dragged there), takes clicks only while Alt is held and is click-through otherwise. Whether it shows at all is a setting.
/// </summary>
internal sealed class DesignerEntry : Window
{
    public const double Fab = 46, Pad = 14;

    internal static readonly Brush Disc = new SolidColorBrush(Color.FromArgb(0xF2, 0x0F, 0x1C, 0x27));

    private readonly Action _toggle;
    private readonly TextBlock _keys = new();

    public DesignerEntry(Action toggle)
    {
        _toggle = toggle;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        AltTabHidden.Apply(this);
        Title = "Aion DPS Designer Button";
        Content = new Border { Margin = new Thickness(Pad), Child = Face(_keys, hand: true) };
        MouseLeftButtonUp += (_, _) =>
        {
            if (AltMode.Held && !OverlayDesigner.Active)
            {
                _toggle();
            }
        };
        ToolTip = LocalizationManager.Instance["Designer.ButtonTip"];
        AltMode.Start();
        AltMode.Changed += ApplyClickThrough;
        Closed += (_, _) => AltMode.Changed -= ApplyClickThrough;
        SourceInitialized += (_, _) => ApplyClickThrough();
        Reload();
    }

    /// <summary>The round face: the overlay symbol over the small key label. Shared with the "+" of the designer.</summary>
    internal static Border Face(TextBlock keys, bool hand)
    {
        // a dark disc with a thin gold rim: the two sliders of the overlay symbol with the key (the hotkey text of the player's language) between their lines
        static Grid Slider(bool knobRight)
        {
            var grid = new Grid { Width = 32, Height = 9, HorizontalAlignment = HorizontalAlignment.Center };
            grid.Children.Add(new Border { Height = 1.5, Background = OverlayDesigner.Orange, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(1) });
            grid.Children.Add(new Border
            {
                Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Disc, BorderBrush = OverlayDesigner.Orange, BorderThickness = new Thickness(1.5),
                HorizontalAlignment = knobRight ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(knobRight ? 0 : 6, 0, knobRight ? 6 : 0, 0), VerticalAlignment = VerticalAlignment.Center,
            });
            return grid;
        }

        keys.FontSize = 7;
        keys.FontWeight = FontWeights.SemiBold;
        keys.Foreground = Brushes.White;
        keys.HorizontalAlignment = HorizontalAlignment.Center;
        keys.TextAlignment = TextAlignment.Center;
        keys.Margin = new Thickness(0, 1, 0, 1);
        keys.Text = HotkeyBinding.Parse(MeterSettings.Load().HotkeyDesigner).ToString();
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(Slider(knobRight: true));
        stack.Children.Add(keys);
        stack.Children.Add(Slider(knobRight: false));
        return new Border
        {
            Width = Fab, Height = Fab, CornerRadius = new CornerRadius(Fab / 2), Background = Disc, BorderBrush = OverlayDesigner.Orange, BorderThickness = new Thickness(1.5), Child = stack,
            Cursor = hand ? Cursors.Hand : Cursors.Arrow,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.55 },
        };
    }

    /// <summary>The top left corner of the round button on the screen, as the player put it (or the upper left corner by default).</summary>
    internal static Point FabPosition(MeterSettings s)
    {
        Rect area = WindowPlacement.Primary();
        double left = s.DesignerButtonLeft ?? area.Left + 24, top = s.DesignerButtonTop ?? area.Top + 24; // top left: the bag and the storage of the game are lower right
        return new Point(Math.Clamp(left, area.Left, Math.Max(area.Left, area.Right - Fab)), Math.Clamp(top, area.Top, Math.Max(area.Top, area.Bottom - Fab)));
    }

    internal static void SavePosition(double left, double top)
    {
        var s = MeterSettings.Load();
        s.DesignerButtonLeft = left;
        s.DesignerButtonTop = top;
        s.Save();
    }

    /// <summary>Puts the window where the settings say.</summary>
    public void Reload()
    {
        Point p = FabPosition(MeterSettings.Load());
        Left = p.X - Pad;
        Top = p.Y - Pad;
        _keys.Text = HotkeyBinding.Parse(MeterSettings.Load().HotkeyDesigner).ToString();
    }

    private void ApplyClickThrough()
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        if (handle != IntPtr.Zero)
        {
            using var native = new NativeOverlay(this);
            native.SetClickThrough(!AltMode.Held);
        }
    }

    public void Present(bool visible)
    {
        if (!visible)
        {
            if (IsVisible)
            {
                Hide();
            }

            return;
        }

        if (!IsVisible)
        {
            Reload();
            Show();
            ApplyClickThrough();
        }
    }

    public void RaiseToFront() => NativeOverlay.KeepOnTop(new System.Windows.Interop.WindowInteropHelper(this).Handle);
}
