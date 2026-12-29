using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AionDPS.History;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>
/// The stays of a day on a clock: instances as blocks, maps as a line under them, the chosen one in the accent colour. A click picks a stay, dragging or the wheel moves the time, the wheel with Ctrl
/// changes how many hours are seen. Drawn by hand, so a week of stays costs nothing. The page keeps the hours (<see cref="From"/>, <see cref="Hours"/>); the strip only asks for others.
/// </summary>
internal sealed class FightStrip : FrameworkElement
{
    internal static readonly int[] Spans = { 24, 12, 6, 1 };

    private const double AxisRoom = 22, Drag = 4;

    private IReadOnlyList<SessionInfo> _stays = Array.Empty<SessionInfo>();
    private int? _chosen;
    private DateTime _pressedFrom;
    private Point _down;
    private bool _pressed, _dragging;
    private SessionInfo? _hover;

    public FightStrip(double height)
    {
        Height = height;
        ClipToBounds = true;
        Focusable = false;
    }

    /// <summary>The first moment that is seen.</summary>
    public DateTime From { get; private set; }

    public double Hours { get; private set; } = 6;

    /// <summary>A stay was clicked.</summary>
    public event Action<SessionInfo>? Picked;

    /// <summary>The player moved to other hours (their start) or to another span.</summary>
    public event Action<DateTime, double>? Moved;

    public void Show(IReadOnlyList<SessionInfo> stays, int? chosen, DateTime from, double hours)
    {
        (_stays, _chosen, From, Hours) = (stays, chosen, from, hours);
        InvalidateVisual();
    }

    private double X(DateTime at) => (at - From).TotalHours / Hours * ActualWidth;

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, high = ActualHeight - AxisRoom - 4;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // the whole strip takes the mouse
        if (width < 20)
        {
            return;
        }

        Color ground = Tone("Brush.Panel");
        Brush block = Solid(ThemeManager.Mix(FightLook.Steel, ground, 0.12)), over = Solid(ThemeManager.Mix(FightLook.Steel, Tone("Brush.Text"), 0.35)), map = Solid(ThemeManager.Mix(FightLook.Teal, ground, 0.25)), gold = Solid(FightLook.Gold), muted = Solid(Tone("Brush.TextMuted"));
        DateTime now = DateTime.Now, to = From.AddHours(Hours);
        foreach (SessionInfo stay in _stays)
        {
            DateTime end = stay.End ?? now;
            if (end < From || stay.Start > to)
            {
                continue;
            }

            double x1 = Math.Max(-4, X(stay.Start)), x2 = Math.Min(width + 4, X(end));
            bool chosen = stay.Number == _chosen, hover = ReferenceEquals(stay, _hover);
            if (stay.Kind == SessionKind.Map)
            {
                dc.DrawRoundedRectangle(chosen ? gold : hover ? over : map, null, new Rect(x1, high + 6.5, Math.Max(3, x2 - x1), hover ? 4.5 : 3.5), 2, 2);
            }
            else
            {
                dc.DrawRoundedRectangle(chosen ? gold : hover ? over : block, null, new Rect(x1 + 1, 4, Math.Max(3, x2 - x1 - 2), high), 3, 3);
            }
        }

        if (now > From && now < to)
        {
            dc.DrawLine(new Pen(Solid(FightLook.Bad), 1.5), new Point(X(now), 0), new Point(X(now), high + 11));
        }

        // the hours; a day's beginning carries its name
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double every = Hours <= 1 ? 1.0 / 6 : Hours <= 6 ? 1 : Hours <= 12 ? 2 : 4;
        while (every * width / Hours < 46)
        {
            every *= 2;
        }

        for (DateTime at = From.Date.AddHours(Math.Ceiling((From - From.Date).TotalHours / every - 1e-6) * every); at <= to; at = at.AddHours(every))
        {
            string words = at.TimeOfDay == TimeSpan.Zero && Hours > 6 ? at.ToString("ddd", TimeText.Words) : FightLook.Time(at.AddSeconds(1));
            var text = new FormattedText(words, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 12, muted, dip);
            double x = X(at) - text.Width / 2;
            if (x >= 0 && x + text.Width <= width)
            {
                dc.DrawText(text, new Point(x, ActualHeight - text.Height - 0.5));
            }
        }
    }

    private SessionInfo? At(Point p)
    {
        DateTime at = From.AddHours(p.X / Math.Max(1, ActualWidth) * Hours);
        double slack = 2 * Hours / Math.Max(1, ActualWidth);
        bool map = p.Y > ActualHeight - AxisRoom + 1;
        IEnumerable<SessionInfo> there = _stays.Where(s => s.Start.AddHours(-slack) <= at && at <= (s.End ?? DateTime.Now).AddHours(slack));
        return there.OrderBy(s => (s.Kind == SessionKind.Map) == map ? 0 : 1).ThenByDescending(s => s.Start).FirstOrDefault();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        (_down, _pressed, _dragging, _pressedFrom) = (e.GetPosition(this), true, false, From);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Point at = e.GetPosition(this);
        if (_pressed)
        {
            if (!_dragging && Math.Abs(at.X - _down.X) > Drag)
            {
                _dragging = true;
                Cursor = Cursors.SizeWE;
            }

            if (_dragging)
            {
                From = _pressedFrom.AddHours(-(at.X - _down.X) / Math.Max(1, ActualWidth) * Hours);
                InvalidateVisual();
            }

            return;
        }

        SessionInfo? over = At(at);
        if (!ReferenceEquals(over, _hover))
        {
            _hover = over;
            Cursor = over is null ? Cursors.Arrow : Cursors.Hand;
            ToolTip = over is null ? null : $"{SessionLabels.NameOf(over)}\n{SessionLabels.TimeSpanOf(over)}{(over.IsSaved ? $"\n★ {FightLook.Loc("Sessions.FilterSaved")}" : "")}";
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_pressed)
        {
            return;
        }

        bool moved = _dragging;
        _pressed = _dragging = false;
        Cursor = Cursors.Arrow;
        ReleaseMouseCapture();
        if (moved)
        {
            Moved?.Invoke(From, Hours);
        }
        else if (At(_down) is { } stay)
        {
            Picked?.Invoke(stay);
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (_hover is not null && !_pressed)
        {
            _hover = null;
            ToolTip = null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            int at = Array.FindIndex(Spans, s => s <= Hours);
            double hours = Spans[Math.Clamp((at < 0 ? Spans.Length - 1 : at) + (e.Delta > 0 ? 1 : -1), 0, Spans.Length - 1)];
            Moved?.Invoke(From.AddHours((Hours - hours) / 2), hours);
        }
        else
        {
            Moved?.Invoke(From.AddHours(Hours * (e.Delta > 0 ? -0.15 : 0.15)), Hours);
        }
    }
}
