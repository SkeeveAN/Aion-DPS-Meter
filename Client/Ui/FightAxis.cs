using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AionDPS.Combat;
using AionDPS.History;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>A place that is drawn by hand: many small marks cost nothing that way.</summary>
internal sealed class Drawn : FrameworkElement
{
    private readonly Action<DrawingContext, Drawn> _draw;

    public Drawn(double width, double height, Action<DrawingContext, Drawn> draw)
    {
        (Width, Height, _draw) = (width, height, draw);
        ClipToBounds = true;
    }

    private static readonly Typeface Words = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Digits = new(HubLook.Numbers, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    /// <summary>Writes words; <paramref name="align"/> says where <paramref name="at"/> lies in them (0 left, 0.5 middle, 1 right).</summary>
    internal double Write(DrawingContext dc, string words, double size, Color ink, Point at, double align = 0, bool digits = true)
    {
        var text = new FormattedText(words, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, digits ? Digits : Words, size, Solid(ink), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(at.X - align * text.Width, at.Y));
        return text.Width;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // the whole place takes the mouse
        _draw(dc, this);
    }
}

/// <summary>The time axis of the tabs "rotation" and "buffs" and of the replay: what stands over the lanes and what lies behind them.</summary>
internal sealed class FightAxis
{
    private readonly FightModel _m;
    private readonly FightPlayer? _who;

    internal const double High = 24;

    public FightAxis(FightModel model, FightPlayer? who, double width) => (_m, _who, Width) = (model, who, width);

    internal double Width { get; }

    internal double X(double seconds) => Width * seconds / _m.Seconds;

    /// <summary>A label (and a line) every so many seconds.</summary>
    internal double Step => _m.Seconds <= 80 ? 15 : _m.Seconds <= 420 ? 30 : 60 * Math.Ceiling(_m.Seconds / 60 / 14);

    internal static Color Lane => ThemeManager.Mix(Tone("Brush.Window"), Tone("Brush.Inset"), 0.6);

    private static Brush? _far;
    private static Color _farOf;

    /// <summary>The hatching of what was out of sight.</summary>
    internal static Brush Far
    {
        get
        {
            Color ground = Lane;
            if (_far is null || _farOf != ground)
            {
                var drawing = new DrawingGroup();
                using (DrawingContext dc = drawing.Open())
                {
                    dc.DrawRectangle(Solid(ground), null, new Rect(0, 0, 8, 8));
                    dc.DrawRectangle(Solid(Tone("Brush.Border")), null, new Rect(0, 0, 1.6, 8));
                }

                _far = Fixed(new DrawingBrush(drawing) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 8, 8), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 8, 8), ViewboxUnits = BrushMappingMode.Absolute, Transform = new RotateTransform(45) });
                _farOf = ground;
            }

            return _far;
        }
    }

    /// <summary>The labels: minutes with the signs for "boss staggered" and "dead"; a whole run has its bosses there.</summary>
    internal Canvas Labels()
    {
        var canvas = new Canvas { Width = Width, Height = High, ClipToBounds = true, Background = Brushes.Transparent };
        void Add(UIElement part, double x, double y)
        {
            Canvas.SetLeft(part, x);
            Canvas.SetTop(part, y);
            canvas.Children.Add(part);
        }

        if (_m.IsRun)
        {
            foreach (BossAttempt fight in _m.Fights)
            {
                double from = X((fight.Start - _m.Start).TotalSeconds), wide = Math.Max(3, X((fight.End - _m.Start).TotalSeconds) - from);
                var box = new Border { Width = wide, Height = 18, CornerRadius = new CornerRadius(Math.Min(4, wide / 2)), Background = Solid(ThemeManager.Mix(Tone("Brush.Window"), fight.Killed ? Good : Bad, 0.34)), ToolTip = $"{ShownNames.Boss(fight.Name)}  {Clock(fight.Duration.TotalSeconds)}" };
                if (wide > 24)
                {
                    string name = ShownNames.BossShort(fight.Name);
                    TextBlock words = Text(wide > 52 || name.Length < 4 ? name : name[..3], "Brush.Text", 11.5, true);
                    words.HorizontalAlignment = HorizontalAlignment.Center;
                    box.Child = new Fitted(words) { MaxWidth = wide - 4 };
                }

                Add(box, from, 3);
            }

            return canvas;
        }

        var taken = new List<double>();
        void Sign(double at, string icon, Color ink, string tip)
        {
            double x = Math.Clamp(X(at), 9, Width - 9);
            taken.Add(x);
            Add(new Border { Background = Brushes.Transparent, ToolTip = tip, Child = InkIcon(icon, 17, ink, 2.2) }, x - 8.5, 3);
        }

        foreach (double at in _m.Staggers)
        {
            Sign(Math.Min(at + FightModel.StaggerSeconds / 2, _m.Seconds), "spark", Gold, Loc("Fights.BossStaggered"));
        }

        foreach (FightDeath d in _who?.Deaths ?? Array.Empty<FightDeath>())
        {
            Sign(Math.Min((d.At + d.Until) / 2, d.At + 12), "skull", Bad, $"{Loc("Fights.Dead")}, {Clock(d.At)} – {Clock(d.Until)}");
        }

        for (double at = 0; at <= _m.Seconds; at += Step)
        {
            double x = X(at), middle = at > 0 ? x : 14;
            if (x > Width - 15 || taken.Any(t => Math.Abs(t - middle) < 25))
            {
                continue;
            }

            TextBlock label = Number(Clock(at), 12.5, "Brush.TextMuted");
            (label.Width, label.TextAlignment) = (44, at > 0 ? TextAlignment.Center : TextAlignment.Left);
            Add(label, at > 0 ? x - 22 : 1, 4);
        }

        return canvas;
    }

    /// <summary>What lies behind the lanes: the lines of the axis, the boss staggered (gold), dead (red), out of sight (hatched); in a run the time of the boss fights.</summary>
    internal void Ground(DrawingContext dc, double height)
    {
        dc.DrawRectangle(Solid(Lane), null, new Rect(0, 0, Width, height));
        if (_m.IsRun)
        {
            Brush there = Solid(ThemeManager.Mix(Lane, Tone("Brush.ControlHover"), 0.6));
            foreach (BossAttempt fight in _m.Fights)
            {
                double from = X((fight.Start - _m.Start).TotalSeconds);
                dc.DrawRectangle(there, null, new Rect(from, 0, Math.Max(1, X((fight.End - _m.Start).TotalSeconds) - from), height));
            }
        }
        else
        {
            var line = new Pen(Solid(ThemeManager.Mix(Lane, Tone("Brush.Border"), 0.75)), 1);
            for (double at = Step; at < _m.Seconds; at += Step)
            {
                double x = Math.Round(X(at)) + 0.5;
                dc.DrawLine(line, new Point(x, 0), new Point(x, height));
            }

            foreach (double at in _m.Staggers)
            {
                dc.DrawRectangle(Solid(Clear(Gold, 0.17)), null, new Rect(X(at), 0, X(Math.Min(FightModel.StaggerSeconds, Math.Max(0.1, _m.Seconds - at))), height));
            }
        }

        foreach (FightDeath d in _who?.Deaths ?? Array.Empty<FightDeath>())
        {
            dc.DrawRectangle(Solid(Clear(Bad, 0.3)), null, new Rect(X(d.At), 0, Math.Max(1.5, X(d.Until - d.At)), height));
        }

        foreach ((double from, double to) in _m.Gaps)
        {
            dc.DrawRectangle(Far, null, new Rect(X(from), 0, X(to - from), height));
        }
    }

    /// <summary>A course of values as a filled line; <paramref name="step"/> seconds lie between two of them.</summary>
    internal static void Curve(DrawingContext dc, IReadOnlyList<Point> points, double bottom, Color ink, double stroke = 1.6)
    {
        if (points.Count < 2)
        {
            return;
        }

        StreamGeometry Shape(bool closed)
        {
            var shape = new StreamGeometry();
            using (StreamGeometryContext c = shape.Open())
            {
                c.BeginFigure(closed ? new Point(points[0].X, bottom) : points[0], closed, closed);
                c.PolyLineTo(closed ? points.Append(new Point(points[^1].X, bottom)).ToList() : points.Skip(1).ToList(), !closed, true);
            }

            shape.Freeze();
            return shape;
        }

        dc.DrawGeometry(Fixed(new LinearGradientBrush(Clear(ink, 0.55), Clear(ink, 0.08), 90)), null, Shape(true));
        dc.DrawGeometry(null, new Pen(Solid(ink), stroke) { LineJoin = PenLineJoin.Round }, Shape(false));
    }
}
