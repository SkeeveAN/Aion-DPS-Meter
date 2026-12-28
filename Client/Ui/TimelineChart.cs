using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using AionDPS.History;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>
/// The time line of the statistics: one line with one value a day, gear score or combat power. For one character the pieces changed on its strongest days stand at the line; several characters get
/// a line each with name, value and gain at its end. Under the pointer: the day, its value and what was changed.
/// </summary>
internal sealed class TimelineChart : Canvas
{
    internal const double High = 272;

    private const double Left = 62, Top = 14, Axis = 24, BoxHigh = 60, Picture = 34;
    private const int MostBoxes = 6, MostPictures = 3;

    private static readonly Color Gold = Color.FromRgb(0xff, 0xba, 0x42);

    /// <summary>One line of the chart: a character with its looks over time.</summary>
    public sealed record Series(string Name, Color Color, IReadOnlyList<GameLog.Snapshot> Points);

    /// <summary>A value of a line; the first one of a period may stand for an earlier day and has no gain.</summary>
    private sealed record Mark(DateTime At, int Value, int? Gain);

    private sealed record Line(string Name, Color Color, List<Mark> Marks)
    {
        public int Gain => Marks[^1].Value - Marks[0].Value;
    }

    public static readonly Color[] Palette =
    {
        Gold, Color.FromRgb(0x4e, 0xa0, 0xff), Color.FromRgb(0x5f, 0xd3, 0x9a), Color.FromRgb(0xc0, 0x8a, 0xf5), Color.FromRgb(0xff, 0x6b, 0x6b), Color.FromRgb(0x7e, 0xe0, 0xe0), Color.FromRgb(0xf5, 0x8a, 0xc8), Color.FromRgb(0xb7, 0xd9, 0x4c), Color.FromRgb(0xb8, 0xc4, 0xd0), Color.FromRgb(0xd9, 0x82, 0x3b),
    };

    private readonly CultureInfo _words = CultureInfo.GetCultureInfo(LocalizationManager.Instance.Language);
    private readonly List<Line> _lines = new();
    private readonly bool _single;
    private readonly DateTime _from, _to = DateTime.Now;
    private readonly double _low, _high, _step;
    private readonly ILookup<DateTime, CharacterStep> _steps;
    private readonly List<(Point From, Point To)> _stems = new();
    private readonly Layer _front;
    private double _pointer = -1;

    /// <param name="days">The last so many days; 0 = everything there is.</param>
    public TimelineChart(IReadOnlyList<Series> series, bool power, int days)
    {
        Height = High;
        Background = Brushes.Transparent; // the pointer is seen on the empty parts too
        _single = series.Count == 1;
        var all = series.Select(s => (s.Name, s.Color, Daily: CharacterSteps.Daily(s.Points, power))).Where(s => s.Daily.Count > 0).ToList();
        DateTime first = all.Count == 0 ? _to : all.Min(s => s.Daily[0].At);
        _from = days > 0 && _to.AddDays(-days) > first ? _to.AddDays(-days) : first;
        if (_to - _from < TimeSpan.FromHours(1))
        {
            _from = _to.AddHours(-1);
        }

        foreach (var (name, color, daily) in all)
        {
            var marks = new List<Mark>();
            int before = daily.FindLastIndex(d => d.At < _from);
            if (before >= 0)
            {
                marks.Add(new Mark(_from, daily[before].Value, null));
            }

            for (int i = before + 1; i < daily.Count; i++)
            {
                marks.Add(new Mark(daily[i].At, daily[i].Value, i == 0 ? null : daily[i].Value - daily[i - 1].Value));
            }

            _lines.Add(new Line(name, ThemeManager.IsDark(Tone("Brush.Panel")) ? color : ThemeManager.Mix(color, Colors.Black, 0.28), marks)); // darker on a light card
        }

        _steps = (_single ? CharacterSteps.Of(series[0].Name, series[0].Points) : new List<CharacterStep>()).Where(s => power || s.Kind != StepKind.Board).ToLookup(s => s.At.Date);
        var values = _lines.SelectMany(l => l.Marks).Select(m => (double)m.Value).DefaultIfEmpty(0).ToList();
        (_low, _high, _step) = Scale(_single ? values.Min() : 0, values.Max());
        _front = new Layer(DrawPointed) { IsHitTestVisible = false };
        SetZIndex(_front, 1);
        SizeChanged += (_, _) => Arrange();
        MouseMove += (_, e) => PointAt(e.GetPosition(this).X);
        MouseLeave += (_, _) => PointAt(-1);
    }

    /// <summary>Value and gain of the one character in the period and since when; null when there is nothing or there are several.</summary>
    internal (int Value, int Gain, DateTime Since)? Sum => _single && _lines.Count == 1 ? (_lines[0].Marks[^1].Value, _lines[0].Gain, _lines[0].Marks[0].At) : null;

    /// <summary>For the pictures: the pointer at a share of the width.</summary>
    internal double PointerAt { get; init; } = -1;

    internal static string Signed(int gain) => (gain < 0 ? "−" : "+") + Math.Abs(gain).ToString("N0", CultureInfo.CurrentCulture);

    internal static string GainTone(int gain) => gain < 0 ? "Brush.Danger" : "Brush.Heal";

    /// <summary>Round values around the lowest and the highest one, about three steps apart.</summary>
    private static (double Low, double High, double Step) Scale(double low, double high)
    {
        double missing = high * 0.02 - (high - low);
        if (low > 0 && missing > 0)
        {
            (low, high) = (low - missing / 2, high + missing / 2); // a line that hardly moves runs through the middle
        }

        double raw = Math.Max(1, (high - low) / 3), power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double step = Math.Ceiling(new[] { 1, 2, 2.5, 5, 10 }.First(f => f * power >= raw * 0.8) * power);
        double from = Math.Floor(low / step) * step, to = Math.Ceiling(high / step) * step;
        return (from, to > from ? to : from + step, step);
    }

    private double Right => ActualWidth - (_single ? 10 : EndRoom);

    /// <summary>The room for name, value and gain at the end of the lines.</summary>
    private double EndRoom => 14 + NameRoom + 12 + ValueRoom + 12 + GainRoom;

    private double NameRoom => _lines.Select(l => Words(l.Name, "Brush.Text", 14, true).Width).DefaultIfEmpty(0).Max();

    private double ValueRoom => _lines.Select(l => Figure(Told(l.Marks[^1].Value), "Brush.Text", 15).Width).DefaultIfEmpty(0).Max();

    private double GainRoom => _lines.Select(l => Figure(Signed(l.Gain), "Brush.Text", 14).Width).DefaultIfEmpty(0).Max();

    private double X(DateTime at) => Left + (at - _from) / (_to - _from) * (Right - Left);

    private double Y(double value) => Top + (_high - value) / (_high - _low) * (High - Top - Axis);

    private static string Told(double value) => value.ToString("N0", CultureInfo.CurrentCulture);

    private string Day(DateTime at) => at.ToString(_words.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM"), _words);

    private FormattedText Words(string text, string brush, double size = 12, bool bold = false) => Written(text, new Typeface((FontFamily)GetValue(TextElement.FontFamilyProperty), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), brush, size);

    private FormattedText Figure(string text, string brush, double size) => Written(text, new Typeface(Numbers, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), brush, size);

    private FormattedText Written(string text, Typeface face, string brush, double size) => new(text, _words, FlowDirection.LeftToRight, face, size, Solid(Tone(brush)), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void PointAt(double x)
    {
        _pointer = x;
        _front.InvalidateVisual();
    }

    // ───────────────────────────── the pieces at the line ─────────────────────────────

    private void Arrange()
    {
        Children.Clear();
        _stems.Clear();
        if (Right - Left >= 200 && _single && _lines.Count == 1)
        {
            PlaceBoxes(_lines[0]);
        }

        _front.Width = ActualWidth;
        _front.Height = High;
        Children.Add(_front);
        _pointer = PointerAt >= 0 ? PointerAt * ActualWidth : -1;
        InvalidateVisual();
    }

    /// <summary>The days that brought the most, the strongest first; one whose box finds no free place gets none (its pieces are still told under the pointer).</summary>
    private void PlaceBoxes(Line line)
    {
        var path = line.Marks.Select(m => new Point(X(m.At), Y(m.Value))).Append(new Point(X(_to), Y(line.Marks[^1].Value))).ToList();
        double least = (line.Marks.Max(m => m.Value) - line.Marks.Min(m => m.Value)) * 0.03;
        var taken = new List<Rect>();
        foreach (Mark m in line.Marks.Where(m => m.Gain > least && _steps.Contains(m.At.Date)).OrderByDescending(m => m.Gain).Take(Math.Min(MostBoxes, (int)((Right - Left) / 150))))
        {
            List<CharacterStep> steps = _steps[m.At.Date].OrderBy(s => s.Kind).ThenByDescending(s => s.At).ToList();
            int shown = Math.Min(MostPictures, steps.Count), more = steps.Count - shown;
            TextBlock day = Text(Day(m.At), "Brush.TextMuted", 12), gain = Number(Signed(m.Gain!.Value), 14, GainTone(m.Gain.Value));
            day.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            gain.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double wide = Math.Ceiling(Math.Max(10 + shown * (Picture + 2) + (more > 0 ? 22 : 0), day.DesiredSize.Width + gain.DesiredSize.Width + 24));
            var at = new Point(X(m.At), Y(m.Value));
            if (FreePlace(at, wide, path, taken) is not { } place)
            {
                continue;
            }

            taken.Add(place);
            _stems.Add((at, StemEnd(at, place)));
            Children.Add(Box(place, steps, shown, more, day, gain));
        }
    }

    private static Point StemEnd(Point at, Rect box) => new(Math.Clamp(at.X, box.Left + 10, box.Right - 10), box.Top > at.Y ? box.Top : box.Bottom);

    /// <summary>The free place nearest to the point: above or below the line, apart from the other boxes, their stems and their days.</summary>
    private Rect? FreePlace(Point at, double wide, List<Point> path, List<Rect> taken)
    {
        double LineAt(double x)
        {
            int i = path.FindIndex(p => p.X >= x);
            if (i <= 0)
            {
                return i == 0 ? path[0].Y : path[^1].Y;
            }

            (Point a, Point b) = (path[i - 1], path[i]);
            return b.X - a.X < 0.01 ? b.Y : a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X);
        }

        Rect? best = null;
        double cost = double.MaxValue;
        for (double x = Math.Max(Left + 4, at.X - wide - 90); x <= Math.Min(ActualWidth - wide, at.X + 90); x += 6)
        {
            // the highest and the lowest place of the line over the width of the box, its corners included
            var over = Enumerable.Range(0, 9).Select(k => LineAt(x + k * wide / 8)).Concat(path.Where(p => p.X >= x && p.X <= x + wide).Select(p => p.Y)).ToList();
            double upper = over.Min(), lower = over.Max();
            for (double y = 2; y <= High - Axis - BoxHigh; y += 6)
            {
                var box = new Rect(x, y, wide, BoxHigh);
                bool above = box.Bottom + 10 < upper;
                if (!above && box.Top - 10 < lower)
                {
                    continue;
                }

                double far = Math.Abs(x + wide / 2 - at.X) * 1.2 + (above ? at.Y - box.Bottom : box.Top - at.Y + 15);
                Point end = StemEnd(at, box);
                Rect roomy = Rect.Inflate(box, 7, 6);
                bool steep = Math.Abs(end.X - at.X) <= Math.Abs(end.Y - at.Y) * 0.8; // a flat stem would run along the line, over its neighbours
                if (steep && far < cost && !_stems.Any(s => Meet(at, end, s.From, s.To)) && !taken.Any(t => t.IntersectsWith(roomy) || Crosses(at, end, t)) && !_stems.Any(s => Crosses(s.From, s.To, roomy)))
                {
                    (best, cost) = (box, far);
                }
            }
        }

        return best;
    }

    private static bool Crosses(Point a, Point b, Rect box) => Enumerable.Range(0, 25).Any(i => box.Contains(a + (b - a) * (i / 24.0)));

    /// <summary>Whether two stems cross, or the end of one lies on the other.</summary>
    private static bool Meet(Point a, Point b, Point c, Point d)
    {
        double Side(Point p, Point q, Point r) => Vector.CrossProduct(q - p, r - p);
        return Side(a, b, c) * Side(a, b, d) <= 0 && Side(c, d, a) * Side(c, d, b) <= 0;
    }

    private static Border Box(Rect place, List<CharacterStep> steps, int shown, int more, TextBlock day, TextBlock gain)
    {
        var pictures = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 3, 4, 0), Height = Picture };
        foreach (CharacterStep step in steps.Take(shown))
        {
            FrameworkElement picture = StepsCard.PictureOf(step, Picture, 7);
            picture.Margin = new Thickness(0, 0, 2, 0);
            pictures.Children.Add(picture);
        }

        if (more > 0)
        {
            pictures.Children.Add(Text("+" + more, "Brush.TextMuted", 12));
        }

        gain.HorizontalAlignment = HorizontalAlignment.Right;
        var below = new Grid { Margin = new Thickness(7, 1, 7, 0) };
        below.Children.Add(day);
        below.Children.Add(gain);
        var stack = new StackPanel();
        stack.Children.Add(pictures);
        stack.Children.Add(below);
        var box = new Border { Width = place.Width, Height = place.Height, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = stack };
        box.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
        box.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        SetLeft(box, place.Left);
        SetTop(box, place.Top);
        return box;
    }

    // ───────────────────────────── the lines ─────────────────────────────

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double right = Right, bottom = High - Axis;
        if (right - Left < 60 || _lines.Count == 0)
        {
            return;
        }

        var grid = new Pen(Alpha(Tone("Brush.TextMuted"), 0x30), 1);
        for (double value = _low; value <= _high + _step / 2; value += _step)
        {
            double y = Math.Round(Y(value)) + 0.5;
            dc.DrawLine(grid, new Point(Left, y), new Point(right, y));
            FormattedText words = Words(Told(value), "Brush.TextMuted");
            dc.DrawText(words, new Point(Left - 10 - words.Width, y - words.Height / 2));
        }

        DrawDays(dc, right, bottom);
        foreach (Line line in _lines)
        {
            var path = line.Marks.Select(m => new Point(X(m.At), Y(m.Value))).Append(new Point(X(_to), Y(line.Marks[^1].Value))).ToList();
            if (_single)
            {
                Color c = line.Color;
                dc.DrawGeometry(Fixed(new LinearGradientBrush(Color.FromArgb(0x48, c.R, c.G, c.B), Color.FromArgb(0x05, c.R, c.G, c.B), 90)), null, Shape(path.Prepend(new Point(path[0].X, bottom)).Append(new Point(path[^1].X, bottom)).ToList(), true));
            }

            dc.DrawGeometry(null, new Pen(Solid(line.Color), 2.5) { LineJoin = PenLineJoin.Round }, Shape(path, false));
        }

        var stem = new Pen(Solid(Tone("Brush.TextMuted")), 1.2);
        foreach ((Point from, Point to) in _stems)
        {
            dc.DrawLine(stem, from, to);
            Dot(dc, from, _lines[0].Color);
        }

        foreach (Line line in _lines)
        {
            Dot(dc, new Point(X(_to), Y(line.Marks[^1].Value)), line.Color);
        }

        if (!_single)
        {
            DrawEnds(dc, right);
        }
    }

    private static void Dot(DrawingContext dc, Point at, Color color) => dc.DrawEllipse(Solid(color), new Pen(Solid(Tone("Brush.Panel")), 2), at, 5.5, 5.5);

    private static StreamGeometry Shape(List<Point> points, bool filled)
    {
        var shape = new StreamGeometry();
        using (StreamGeometryContext draw = shape.Open())
        {
            draw.BeginFigure(points[0], filled, filled);
            draw.PolyLineTo(points.Skip(1).ToList(), !filled, true);
        }

        shape.Freeze();
        return shape;
    }

    /// <summary>The dates along the bottom, as many as there is room for.</summary>
    private void DrawDays(DrawingContext dc, double right, double bottom)
    {
        double day = (right - Left) / (_to - _from).TotalDays;
        int step = new[] { 1, 2, 4, 7, 14, 30, 91, 182, 365 }.FirstOrDefault(s => s * day >= 90, 730);
        for (DateTime at = _to.Date; at >= _from; at = at.AddDays(-step))
        {
            FormattedText words = Words(Day(at), "Brush.TextMuted");
            double left = Math.Min(X(at) - words.Width / 2, right - words.Width);
            if (left >= Left)
            {
                dc.DrawText(words, new Point(left, bottom + 7));
            }
        }
    }

    /// <summary>Name, value and gain at the end of every line, moved apart where the lines end close to each other.</summary>
    private void DrawEnds(DrawingContext dc, double right)
    {
        const double apart = 20;
        var ends = _lines.Select(l => (Line: l, Y: Y(l.Marks[^1].Value))).OrderBy(e => e.Y).ToList();
        for (int i = 1; i < ends.Count; i++)
        {
            ends[i] = (ends[i].Line, Math.Max(ends[i].Y, ends[i - 1].Y + apart));
        }

        double most = High - 9; // the last one stays inside, the ones above it make room
        for (int i = ends.Count - 1; i >= 0; i--, most -= apart)
        {
            ends[i] = (ends[i].Line, Math.Min(ends[i].Y, most));
        }

        double names = right + 14, values = names + NameRoom + 12 + ValueRoom;
        foreach ((Line line, double y) in ends)
        {
            void Put(FormattedText words, double x) => dc.DrawText(words, new Point(x, y - words.Height / 2));
            Put(Words(line.Name, "Brush.Text", 14, true), names);
            FormattedText value = Figure(Told(line.Marks[^1].Value), "Brush.Text", 15);
            Put(value, values - value.Width);
            if (line.Gain != 0)
            {
                FormattedText gain = Figure(Signed(line.Gain), GainTone(line.Gain), 14);
                Put(gain, ActualWidth - gain.Width);
            }
        }
    }

    // ───────────────────────────── under the pointer ─────────────────────────────

    private void DrawPointed(DrawingContext dc)
    {
        double right = Right;
        if (_pointer < Left || _pointer > right + 6 || _lines.Count == 0)
        {
            return;
        }

        var lines = new List<(FormattedText Words, FormattedText? Gain, Color? Dot)>();
        var dots = new List<(Point At, Color Color)>();
        double x;
        if (_single)
        {
            Mark mark = _lines[0].Marks.MinBy(m => Math.Abs(X(m.At) - _pointer))!;
            x = X(mark.At);
            dots.Add((new Point(x, Y(mark.Value)), _lines[0].Color));
            lines.Add((Words(mark.At.ToString("ddd", _words) + ", " + mark.At.ToString("M", _words), "Brush.TextMuted"), null, null));
            lines.Add((Figure(Told(mark.Value), "Brush.Text", 16), mark.Gain is { } gain && gain != 0 ? Figure(Signed(gain), GainTone(gain), 15) : null, null));
            List<CharacterStep> steps = mark.Gain is null ? new() : _steps[mark.At.Date].ToList();
            lines.AddRange(steps.Take(8).Select(s => (Words(StepsCard.TitleOf(s), "Brush.Text"), (FormattedText?)null, (Color?)null)));
            if (steps.Count > 8)
            {
                lines.Add((Words("+" + (steps.Count - 8), "Brush.TextMuted"), null, null));
            }
        }
        else
        {
            x = Math.Min(_pointer, right);
            DateTime at = _from + (_to - _from) * ((x - Left) / (right - Left));
            lines.Add((Words(at.ToString("ddd", _words) + ", " + at.ToString("M", _words), "Brush.TextMuted"), null, null));
            foreach (Line line in _lines.OrderByDescending(l => l.Marks[^1].Value))
            {
                // the value of that day, also before the hour of its look
                if (line.Marks.LastOrDefault(m => m.At.Date <= at.Date) is { } mark)
                {
                    lines.Add((Words(line.Name + "  " + Told(mark.Value), "Brush.Text"), null, line.Color));
                }
            }
        }

        dc.DrawLine(new Pen(Solid(Tone("Brush.TextMuted")), 1) { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) }, new Point(x, Top), new Point(x, High - Axis));
        foreach ((Point at, Color color) in dots)
        {
            dc.DrawEllipse(Solid(Tone("Brush.Text")), new Pen(Solid(color), 2.5), at, 5, 5);
        }

        double wide = lines.Max(l => l.Words.Width + (l.Gain is null ? 0 : l.Gain.Width + 10) + (l.Dot is null ? 0 : 14)) + 24, high = lines.Sum(l => l.Words.Height + 2) + 14;
        var box = new Rect(x + 12 + wide <= ActualWidth ? x + 12 : x - 12 - wide, Math.Max(0, Math.Min(Top + 4, High - high)), wide, high);
        dc.DrawRoundedRectangle(Solid(Tone("Brush.Control")), new Pen(Solid(Tone("Brush.Border")), 1), box, 8, 8);
        double y = box.Top + 7;
        foreach ((FormattedText words, FormattedText? gain, Color? dot) in lines)
        {
            if (dot is { } color)
            {
                dc.DrawEllipse(Solid(color), null, new Point(box.Left + 16, y + words.Height / 2), 4, 4);
            }

            double left = box.Left + (dot is null ? 12 : 26);
            dc.DrawText(words, new Point(left, y));
            if (gain is not null)
            {
                dc.DrawText(gain, new Point(left + words.Width + 10, y + (words.Height - gain.Height) / 2));
            }

            y += words.Height + 2;
        }
    }

    /// <summary>What lies over the pieces.</summary>
    private sealed class Layer(Action<DrawingContext> draw) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => draw(dc);
    }

    /// <summary>Made-up looks for a character without a log yet: how the line and its pieces could look.</summary>
    public static List<GameLog.Snapshot> Sample()
    {
        DateTime t = DateTime.Now.AddDays(-28);
        string boards(int a) => $"11:{a};12:{a / 2};";
        return new List<GameLog.Snapshot>
        {
            new(t, 2780, 61_000, "1:110130051:12;2:115030053:12;", boards(5)),
            new(t.AddDays(5), 2840, 66_500, "1:110130051:15;2:115030053:12;", boards(5)),
            new(t.AddDays(11), 2910, 72_400, "1:110130051:15;2:115030053:16;", boards(20)),
            new(t.AddDays(17), 2965, 80_100, "1:110130051:18;2:115030053:16;", boards(20)),
            new(t.AddDays(23), 3011, 89_800, "1:110130051:20;2:115030053:18;", boards(34)),
            new(t.AddDays(28), 3090, 97_300, "1:110130051:20;2:115030053:20;", boards(34)),
        };
    }
}
