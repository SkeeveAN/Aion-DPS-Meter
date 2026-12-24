using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AionDPS.Aion2;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>
/// The balance over time: the Kinah stacked (bound below, unbound on top) and under them the Abyss Points, each with its own scale and its highest value written at its place. Under the pointer: when that
/// was and how much there was.
/// </summary>
internal sealed class WalletChart : FrameworkElement
{
    // the colours of the game's coins; the blue is clear enough of the silver for colour-blind eyes too
    private static readonly Color Gold = Color.FromRgb(0xFF, 0xBA, 0x42), Silver = Color.FromRgb(0x9F, 0xB6, 0xC8), Blue = Color.FromRgb(0x3A, 0xA0, 0xFF);
    private const double Left = 50, Top = 8, Axis = 20, Between = 14;

    /// <summary>One of the two pictures: its values per pixel column and where it stands.</summary>
    private sealed record Strip((long Total, long Bound)[] Curve, bool Points, double Top, double High)
    {
        public long Most { get; } = Math.Max(1, Curve.Max(c => c.Total));

        public double Y(long value) => Top + High - (double)value / Most * High;
    }

    private readonly IReadOnlyList<WalletEntry> _entries;
    private readonly DateTime _from, _to;
    private readonly WalletCurrency? _only;
    private readonly CultureInfo _words = CultureInfo.GetCultureInfo(LocalizationManager.Instance.Language);
    private List<Strip> _strips = new();
    private double _pointer;

    /// <param name="only">The one currency to show; null shows all.</param>
    /// <param name="pointer">For the pictures: where the pointer stands.</param>
    public WalletChart(IReadOnlyList<WalletEntry> entries, DateTime from, DateTime to, WalletCurrency? only, double pointer = -1)
    {
        (_entries, _from, _to, _only, _pointer) = (entries, from, to, only, pointer);
        MouseMove += (_, e) => Point(e.GetPosition(this).X);
        MouseLeave += (_, _) => Point(-1);
    }

    private void Point(double x)
    {
        _pointer = x;
        InvalidateVisual();
    }

    private static string Loc(string key) => LocalizationManager.Instance[key];

    private static long Ms(DateTime local) => new DateTimeOffset(local).ToUnixTimeMilliseconds();

    /// <summary>A coin's colour on this theme: darker on a light card.</summary>
    private static Color On(Color coin) => ThemeManager.IsDark(Tone("Brush.Panel")) ? coin : ThemeManager.Mix(coin, Colors.Black, 0.28);

    private FormattedText Words(string text, string brush, double size = 11, bool bold = false) => new(text, _words, FlowDirection.LeftToRight,
        new Typeface((FontFamily)GetValue(TextElement.FontFamilyProperty), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, Solid(Tone(brush)), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// <summary>A round value at most as high as the highest one, for the upper line of a scale (84 million: 80).</summary>
    private static long RoundBelow(long most)
    {
        double power = Math.Pow(10, Math.Floor(Math.Log10(most)));
        return (long)(new[] { 8, 6, 5, 4, 3, 2, 1.5, 1.2, 1 }.First(f => f * power <= most) * power);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = Math.Floor(ActualWidth), right = width - 1, bottom = ActualHeight - Axis;
        int columns = (int)(width - Left);
        if (columns < 60 || bottom < 40)
        {
            return;
        }

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // the pointer is seen on the empty parts too
        bool kinah = _only != WalletCurrency.AbyssPoints, points = _only is null or WalletCurrency.AbyssPoints;
        double room = bottom - Top - (kinah && points ? Between : 0), upper = !kinah ? 0 : points ? Math.Round(room * 0.68) : room;
        if (_strips.Count == 0 || _strips[0].Curve.Length != columns || _strips[^1].Top + _strips[^1].High != bottom)
        {
            (long, long)[] Curve(Func<WalletCurrency, bool> include) => WalletModel.Curve(_entries, include, Ms(_from), Ms(_to), columns);
            _strips = new List<Strip>();
            if (kinah)
            {
                _strips.Add(new Strip(Curve(c => _only is null ? c != WalletCurrency.AbyssPoints : c == _only), false, Top, upper));
            }

            if (points)
            {
                _strips.Add(new Strip(Curve(c => c == WalletCurrency.AbyssPoints), true, bottom - (room - upper), room - upper));
            }
        }

        double X(DateTime at) => Left + (at - _from).TotalSeconds / (_to - _from).TotalSeconds * (columns - 1);
        DrawDays(dc, X, right, bottom);
        foreach (Strip strip in _strips)
        {
            DrawStrip(dc, strip, X, right);
        }

        if (_pointer >= Left && _pointer <= right)
        {
            DrawPointed(dc, (int)(_pointer - Left), columns, right, bottom);
        }
    }

    /// <summary>The days along the bottom: every one with its name while there is room, else every second, every week ... with its date.</summary>
    private void DrawDays(DrawingContext dc, Func<DateTime, double> x, double right, double bottom)
    {
        double day = (right - Left) / (_to - _from).TotalDays;
        int step = new[] { 1, 2, 4, 7, 14, 30, 91, 365 }.FirstOrDefault(s => s * day >= 50, 730);
        var line = new Pen(Alpha(Tone("Brush.TextMuted"), 0x16), 1);
        for (DateTime at = _from.Date.AddDays(1); at < _to; at = at.AddDays(step))
        {
            double from = Math.Round(x(at)) + 0.5;
            dc.DrawLine(line, new Point(from, Top), new Point(from, bottom));
            string text = step > 1 ? at.ToString(_words.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM"), _words) : at.ToString(_words.TwoLetterISOLanguageName == "de" ? "ddd d'.'" : "ddd d", _words);
            FormattedText words = Words(text, "Brush.TextMuted");
            double left = (step > 1 ? from : x(at.AddHours(12))) - words.Width / 2;
            if (left >= Left && left + words.Width <= right)
            {
                dc.DrawText(words, new Point(left, bottom + 5));
            }
        }
    }

    private void DrawStrip(DrawingContext dc, Strip s, Func<DateTime, double> x, double right)
    {
        int peak = Array.FindIndex(s.Curve, c => c.Total == s.Most); // none: there never was anything
        long scale = peak < 0 ? 0 : RoundBelow(s.Most);
        var grid = new Pen(Alpha(Tone("Brush.TextMuted"), 0x30), 1);
        foreach (long value in new[] { 0, s.Points ? 0 : scale / 2, scale }.Distinct())
        {
            double y = Math.Round(s.Y(value)) + 0.5;
            dc.DrawLine(grid, new Point(Left, y), new Point(right, y));
            FormattedText words = Words(WalletModel.Big(value, Loc("Wallet.Million"), CultureInfo.CurrentCulture), "Brush.TextMuted");
            dc.DrawText(words, new Point(Left - 7 - words.Width, y - words.Height / 2));
        }

        // the ground up to the bound part, the rest of the total above it
        void Area(Func<int, long> low, Func<int, long> high, Color color, byte above, byte below)
        {
            var shape = new StreamGeometry();
            using (StreamGeometryContext draw = shape.Open())
            {
                draw.BeginFigure(new Point(Left, s.Y(low(0))), true, true);
                draw.PolyLineTo(Enumerable.Range(0, s.Curve.Length).Select(i => new Point(Left + i, s.Y(high(i)))).Concat(Enumerable.Range(0, s.Curve.Length).Reverse().Select(i => new Point(Left + i, s.Y(low(i))))).ToList(), false, false);
            }

            shape.Freeze();
            dc.DrawGeometry(Fixed(new LinearGradientBrush(Color.FromArgb(above, color.R, color.G, color.B), Color.FromArgb(below, color.R, color.G, color.B), 90)), null, shape);
            var line = new StreamGeometry();
            using (StreamGeometryContext draw = line.Open())
            {
                draw.BeginFigure(new Point(Left, s.Y(high(0))), false, false);
                draw.PolyLineTo(Enumerable.Range(1, s.Curve.Length - 1).Select(i => new Point(Left + i, s.Y(high(i)))).ToList(), true, true);
            }

            line.Freeze();
            dc.DrawGeometry(null, new Pen(Solid(color), 1.6) { LineJoin = PenLineJoin.Round }, line);
        }

        if (s.Points)
        {
            Area(_ => 0, i => s.Curve[i].Total, On(Blue), 0x80, 0x1F);
        }
        else
        {
            if (_only != WalletCurrency.KinahBound)
            {
                Area(i => s.Curve[i].Bound, i => s.Curve[i].Total, On(Gold), 0x80, 0x29);
            }

            if (_only != WalletCurrency.KinahFree)
            {
                Area(_ => 0, i => s.Curve[i].Bound, On(Silver), 0x9E, 0x4D);
            }
        }

        // the highest value at its place, beside the point where there is room
        Rect said = Rect.Empty;
        if (peak >= 0)
        {
            FormattedText words = Words(string.Format(Loc("Wallet.Peak"), s.Most.ToString("N0", CultureInfo.CurrentCulture)), "Brush.Text", bold: true);
            double at = Left + peak;
            said = new Rect(at + 8 + words.Width <= right ? at + 8 : at - 8 - words.Width, s.Top + 3, words.Width, words.Height); // under a line that stays up there
            dc.DrawEllipse(Solid(Tone("Brush.Text")), null, new Point(at, s.Top), 3, 3);
            dc.DrawRoundedRectangle(Alpha(Tone("Brush.Panel"), 0xB4), null, new Rect(said.X - 3, said.Y, said.Width + 6, said.Height + 1), 4, 4); // a line may run through it
            dc.DrawText(words, said.Location);
        }

        if (!s.Points)
        {
            return;
        }

        // the weekly reset of the Abyss Points
        var dashed = new Pen(Solid(Tone("Brush.TextSubtle")), 1) { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) };
        foreach (DateTime reset in WalletModel.WeeklyResets(_from, _to))
        {
            double at = Math.Round(x(reset)) + 0.5;
            dc.DrawLine(dashed, new Point(at, s.Top - 4), new Point(at, s.Top + s.High));
            FormattedText words = Words(string.Format(Loc("Wallet.ResetMark"), reset.ToString("ddd HH:mm", _words)), "Brush.TextSubtle");
            var place = new Rect(at - 6 - words.Width, s.Top + 3, words.Width, words.Height);
            if (place.Left >= Left && !place.IntersectsWith(said) && (right - Left) / (_to - _from).TotalDays * 7 > words.Width + 20)
            {
                dc.DrawText(words, place.Location);
            }
        }
    }

    /// <summary>The moment under the pointer and what there was then.</summary>
    private void DrawPointed(DrawingContext dc, int column, int columns, double right, double bottom)
    {
        double x = Left + column + 0.5;
        dc.DrawLine(new Pen(Solid(Tone("Brush.TextMuted")), 1), new Point(x, Top), new Point(x, bottom));
        DateTime at = _from + (_to - _from) * ((double)column / (columns - 1));
        var lines = new List<(FormattedText Words, Color? Dot)> { (Words(at.ToString("ddd HH:mm", _words) + ", " + at.ToString("M", _words), "Brush.Text", 12, true), null) };
        foreach (Strip s in _strips)
        {
            (long total, long bound) = s.Curve[Math.Clamp(column, 0, s.Curve.Length - 1)];
            void Add(long value, string name, Color color) => lines.Add((Words($"{value.ToString("N0", CultureInfo.CurrentCulture)} {Loc(name)}", "Brush.Text", 12), On(color)));
            if (s.Points)
            {
                Add(total, "Wallet.Ap", Blue);
            }
            else
            {
                if (_only != WalletCurrency.KinahBound)
                {
                    Add(total - bound, "Wallet.Free", Gold);
                }

                if (_only != WalletCurrency.KinahFree)
                {
                    Add(bound, "Wallet.Bound", Silver);
                }
            }

            dc.DrawEllipse(Solid(Tone("Brush.Text")), null, new Point(x, s.Y(total)), 3, 3);
        }

        double wide = lines.Max(l => l.Words.Width + (l.Dot is null ? 0 : 14)) + 20, high = lines.Sum(l => l.Words.Height + 2) + 14;
        var box = new Rect(x + 12 + wide <= right ? x + 12 : x - 12 - wide, Top + 6, wide, high);
        dc.DrawRoundedRectangle(Solid(Tone("Brush.Control")), new Pen(Solid(Tone("Brush.Border")), 1), box, 7, 7);
        double y = box.Top + 7;
        foreach ((FormattedText words, Color? dot) in lines)
        {
            if (dot is { } color)
            {
                dc.DrawEllipse(Solid(color), null, new Point(box.Left + 14, y + words.Height / 2), 4, 4);
            }

            dc.DrawText(words, new Point(box.Left + (dot is null ? 10 : 24), y));
            y += words.Height + 2;
        }
    }
}
