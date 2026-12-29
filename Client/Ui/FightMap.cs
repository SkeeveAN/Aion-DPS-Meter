using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>
/// The fight from above, on the game's own map where there is one: the players with the emblem of their class and the way of the last seconds, the boss with his face, the areas of the skills he winds
/// up (amber while he does, red as they land), a red ring on whom he hit, a skull on the dead. The places are the game's own readings, drawn straight between two of them. Dragging moves the map, the
/// wheel zooms, a double click fits it again.
/// </summary>
internal sealed class FightMap : FrameworkElement
{
    private const double TrailSeconds = 6, FlashSeconds = 0.6, LandSeconds = 0.45, Player = 32, Boss = 50;

    /// <summary>A place this many centimetres away from the ones around it is a wrong reading: nobody jumps away for a tenth of a second.</summary>
    private const double WrongPlace = 9000;

    private ReplayData? _data;
    private MapGround? _ground;
    private BitmapSource? _picture;
    private (double X, double Y, double Zoom, double Wide, double High) _pictureOf;
    private double _time;
    private bool _showNames = true, _fitted, _panning;
    private double _zoom = 1; // pixels of the view for one of the map
    private Point _middle; // the place of the map at the middle of the view
    private Point _panStart, _panFrom;

    public FightMap()
    {
        ClipToBounds = true;
        Cursor = Cursors.Hand;
    }

    /// <summary>The map keeps this much free at its left when it is fitted (for words that stand there).</summary>
    public double FreeLeft { get; init; }

    public void Show(ReplayData data)
    {
        Aion2MapInfo? map = Aion2Maps.OfZone(data.ZoneId);
        if (map?.Key != _ground?.Map.Key)
        {
            _ground = map is null ? null : new MapGround(map);
        }

        _data = data with { Entities = data.Entities.Select(e => e with { Track = Cleaned(e.Track) }).ToList() };
        (_fitted, _picture) = (false, null);
        InvalidateVisual();
    }

    public double Time
    {
        get => _time;
        set
        {
            _time = value;
            InvalidateVisual();
        }
    }

    public bool ShowNames
    {
        get => _showNames;
        set
        {
            _showNames = value;
            InvalidateVisual();
        }
    }

    public void Fit()
    {
        _fitted = false;
        InvalidateVisual();
    }

    /// <summary>Who has a place at a moment.</summary>
    internal static bool IsPlaced(ReplayData data, string player, double seconds) => data.Entities.Any(e => e.Role == ReplayRole.Player && e.Name == player && Place(data, e, seconds) is not null);

    /// <summary>The players whose way through the fight is known (more than a few places).</summary>
    internal static int Ways(ReplayData? data) => data?.Entities.Count(e => e.Role == ReplayRole.Player && Inside(data, e) > 12) ?? 0;

    private static int Inside(ReplayData data, ReplayEntity e)
    {
        double from = (e.Track.Start - data.Start).TotalMilliseconds;
        return e.Track.T.Count(t => t + from >= 0 && t + from <= data.DurationSeconds * 1000);
    }

    /// <summary>A place only where a reading lies near: a player who was out of sight is not drawn where they were last seen.</summary>
    private static (double X, double Y)? Place(ReplayData data, ReplayEntity e, double seconds)
    {
        if (e.At(data.Start, seconds) is not { } place)
        {
            return null;
        }

        if (e.Static)
        {
            return place;
        }

        double t = seconds * 1000 - (e.Track.Start - data.Start).TotalMilliseconds, near = (e.Role == ReplayRole.Player ? 12 : 60) * 1000;
        int after = Array.BinarySearch(e.Track.T, (int)t);
        after = after < 0 ? ~after : after;
        return after < e.Track.T.Length && e.Track.T[after] - t < near || after > 0 && t - e.Track.T[after - 1] < near ? place : null;
    }

    private static PositionTrack Cleaned(PositionTrack track)
    {
        int n = track.T.Length;
        if (n < 5)
        {
            return track;
        }

        static int Middle(int[] values, int at)
        {
            int[] near = values[Math.Max(0, at - 4)..Math.Min(values.Length, at + 5)];
            Array.Sort(near);
            return near[near.Length / 2];
        }

        List<int> good = Enumerable.Range(0, n).Where(i => Math.Max(Math.Abs(track.X[i] - Middle(track.X, i)), Math.Abs(track.Y[i] - Middle(track.Y, i))) < WrongPlace).ToList();
        return good.Count == n || good.Count < 2 ? track : track with { T = good.Select(i => track.T[i]).ToArray(), X = good.Select(i => track.X[i]).ToArray(), Y = good.Select(i => track.Y[i]).ToArray() };
    }

    // ---- from the world to the view

    private double Scale => _ground?.Map.Scale ?? 0.01;

    private Point OnMap(double x, double y) => _ground is { } g ? new Point(g.Map.OffsetX + g.Map.Scale * x, g.Map.OffsetY + g.Map.Scale * y) : new Point(0.01 * x, 0.01 * y);

    private Point View(double x, double y)
    {
        Point p = OnMap(x, y);
        return new Point(ActualWidth / 2 + (p.X - _middle.X) * _zoom, ActualHeight / 2 + (p.Y - _middle.Y) * _zoom);
    }

    /// <summary>Fits the view to the arena, where the walkable ground is one, else to where the group ran around the boss.</summary>
    private void FitNow()
    {
        _fitted = true;
        ReplayData data = _data!;
        var places = new List<Point>();
        Point? boss = null;
        foreach (ReplayEntity e in data.Entities.Where(e => e.Role != ReplayRole.Add))
        {
            double from = (e.Track.Start - data.Start).TotalMilliseconds;
            List<Point> own = Enumerable.Range(0, e.Track.T.Length).Where(i => e.Track.T[i] + from >= 0 && e.Track.T[i] + from <= data.DurationSeconds * 1000).Select(i => OnMap(e.Track.X[i], e.Track.Y[i])).ToList();
            if (own.Count == 0 && e.Role == ReplayRole.Boss && e.At(data.Start, 0) is { } stands)
            {
                own.Add(OnMap(stands.X, stands.Y));
            }

            if (own.Count == 0)
            {
                continue;
            }

            if (e.Role == ReplayRole.Boss)
            {
                boss ??= Median(own);
            }
            else
            {
                places.AddRange(own);
            }
        }

        if (places.Count == 0 && boss is null)
        {
            return;
        }

        double wide = Math.Max(50, ActualWidth - FreeLeft), high = Math.Max(50, ActualHeight);
        Point middle = boss ?? Median(places);
        List<double> far = places.Select(p => Math.Max(Math.Abs(p.X - middle.X) * high / wide, Math.Abs(p.Y - middle.Y))).OrderBy(d => d).ToList();
        double reach = far.Count == 0 ? 30 : Math.Max(0.3 / Scale * 0.1, far[Math.Min(far.Count - 1, (int)(far.Count * 0.97))] * 1.15 + 6);
        _zoom = high / 2 / Math.Max(reach, 12);
        _middle = middle;
        if (_ground?.Arena(middle.X, middle.Y, reach * 2.4) is { } arena && arena.Right - arena.Left > reach * 0.8)
        {
            // the whole arena, with a little air around it
            _zoom = Math.Min((high - 22) / (arena.Bottom - arena.Top), wide / (arena.Right - arena.Left));
            _middle = new Point((arena.Left + arena.Right) / 2, (arena.Top + arena.Bottom) / 2);
        }

        _middle.X -= FreeLeft / 2 / _zoom;

        static Point Median(List<Point> points) => new(points.Select(p => p.X).OrderBy(v => v).ElementAt(points.Count / 2), points.Select(p => p.Y).OrderBy(v => v).ElementAt(points.Count / 2));
    }

    // ---- drawing

    private void DrawGround(DrawingContext dc)
    {
        Color ground = Tone("Brush.Panel");
        dc.DrawRectangle(Solid(ground), null, new Rect(RenderSize));
        double left = _middle.X - ActualWidth / 2 / _zoom, top = _middle.Y - ActualHeight / 2 / _zoom;
        if (_ground is not null)
        {
            var wanted = (left, top, _zoom, ActualWidth, ActualHeight);
            if (_picture is null || _pictureOf != wanted)
            {
                double dots = VisualTreeHelper.GetDpi(this).DpiScaleX;
                _picture = _ground.Draw(left, top, _zoom * dots, (int)Math.Ceiling(ActualWidth * dots), (int)Math.Ceiling(ActualHeight * dots), ground, ThemeManager.IsDark(ground) ? Color.FromRgb(0xC9, 0xB2, 0x7A) : Color.FromRgb(0x8A, 0x76, 0x48));
                _pictureOf = wanted;
            }

            dc.DrawImage(_picture, new Rect(RenderSize));
            return;
        }

        // no map: a grid of ten metres tells the distances
        double step = 10;
        while (step * _zoom < 26)
        {
            step *= 2;
        }

        var line = new Pen(Solid(ThemeManager.Mix(ground, Tone("Brush.Border"), 0.7)), 1);
        for (double x = Math.Ceiling(left / step) * step; (x - left) * _zoom < ActualWidth; x += step)
        {
            dc.DrawLine(line, new Point(Math.Round((x - left) * _zoom) + 0.5, 0), new Point(Math.Round((x - left) * _zoom) + 0.5, ActualHeight));
        }

        for (double y = Math.Ceiling(top / step) * step; (y - top) * _zoom < ActualHeight; y += step)
        {
            dc.DrawLine(line, new Point(0, Math.Round((y - top) * _zoom) + 0.5), new Point(ActualWidth, Math.Round((y - top) * _zoom) + 0.5));
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_data is not { } data || ActualWidth < 20 || ActualHeight < 20)
        {
            return;
        }

        if (!_fitted)
        {
            FitNow();
        }

        DrawGround(dc);
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip, cm = Scale * _zoom;
        foreach (ReplayArea area in data.Areas.Where(a => _time >= a.Start && _time <= a.End + LandSeconds))
        {
            Point c = View(area.X, area.Y);
            double r = area.Radius * cm, progress = Math.Clamp((_time - area.Start) / Math.Max(0.05, area.End - area.Start), 0, 1);
            bool landing = _time > area.End;
            Color ink = landing ? Bad : Gold;
            var pen = new Pen(Solid(Clear(ink, 0.8)), 1.6) { DashStyle = area.RadiusCm is null ? DashStyles.Dash : DashStyles.Solid }; // dashed: nobody has measured this one, its size is a guess
            dc.DrawEllipse(Solid(Clear(ink, landing ? 0.5 * (1 - (_time - area.End) / LandSeconds) : 0.09 + 0.25 * progress)), pen, c, r, r);
            if (!landing && r > 8)
            {
                dc.DrawEllipse(null, new Pen(Solid(Clear(ink, 0.55)), 1), c, r * progress, r * progress);
            }
        }

        foreach (ReplayEntity add in data.Entities.Where(e => e.Role == ReplayRole.Add))
        {
            if (Place(data, add, _time) is { } at)
            {
                Point a = View(at.X, at.Y);
                dc.DrawEllipse(Solid(ThemeManager.Mix(Bad, Night, 0.35)), new Pen(Solid(Clear(Colors.White, 0.7)), 1), a, 5, 5);
                if (_showNames)
                {
                    Words(dc, add.ShownName, 10.5, new Point(a.X, a.Y + 6), 0.5, dip, Tone("Brush.TextSubtle"));
                }
            }
        }

        var taken = new List<Rect>();
        foreach (ReplayEntity boss in data.Entities.Where(e => e.Role == ReplayRole.Boss))
        {
            if (Place(data, boss, _time) is not { } at)
            {
                continue;
            }

            Point p = View(at.X, at.Y);
            const double r = Boss / 2;
            dc.DrawEllipse(Solid(Clear(Bad, 0.26)), null, p, r + 8, r + 8);
            ReplayArea? turned = data.Areas.LastOrDefault(a => a.Actor == boss.Id && a.Start <= _time && a.Start >= _time - 6);
            if (turned is not null)
            {
                // where he looks: a point at the edge of his ring
                double angle = turned.Facing * Math.PI / 180;
                Vector ahead = new(Math.Cos(angle), Math.Sin(angle)), aside = new(-ahead.Y, ahead.X);
                var tip = new StreamGeometry();
                using (StreamGeometryContext c = tip.Open())
                {
                    c.BeginFigure(p + ahead * (r + 13), true, true);
                    c.PolyLineTo(new[] { p + ahead * r + aside * 9, p + ahead * r - aside * 9 }, false, false);
                }

                dc.DrawGeometry(Solid(Bad), null, tip);
            }

            dc.DrawEllipse(Solid(Bad), null, p, r + 2, r + 2);
            dc.DrawEllipse(BossCut(boss.Name, Boss, Boss, 0.27) ?? Solid(ThemeManager.Mix(Bad, Night, 0.6)), null, p, r, r);
            taken.Add(new Rect(p.X - r, p.Y - r, Boss, Boss));
        }

        var players = data.Entities.Where(e => e.Role == ReplayRole.Player).Select(e => (Entity: e, Place: Place(data, e, _time))).Where(e => e.Place is not null).Select(e => (e.Entity, At: View(e.Place!.Value.X, e.Place.Value.Y))).ToList();
        foreach ((ReplayEntity e, Point _) in players)
        {
            var way = new StreamGeometry();
            using (StreamGeometryContext c = way.Open())
            {
                Point? before = null;
                for (double t = Math.Max(0, _time - TrailSeconds); t <= _time + 0.001; t += 0.25)
                {
                    if (Place(data, e, t) is { } place)
                    {
                        Point p = View(place.X, place.Y);
                        if (before is not { } last || (p - last).Length > 2500 * cm)
                        {
                            c.BeginFigure(p, false, false); // thrown or teleported: no line across the map
                        }
                        else
                        {
                            c.LineTo(p, true, true);
                        }

                        before = p;
                    }
                }
            }

            dc.DrawGeometry(null, new Pen(Solid(OfClass(e.ClassName)), 3) { DashStyle = new DashStyle(new[] { 0.01, 2.2 }, 0), DashCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, way);
        }

        foreach ((ReplayEntity e, Point p) in players.OrderBy(q => IsDead(data, q.Entity) ? 1 : 0))
        {
            const double r = Player / 2;
            if (OverlayPictures.Load(Aion2Artwork.ClassEmblemPath(e.ClassName)) is { } emblem)
            {
                dc.DrawImage(emblem, new Rect(p.X - r, p.Y - r, Player, Player));
            }
            else
            {
                dc.DrawEllipse(Solid(OfClass(e.ClassName)), new Pen(Solid(Night), 1.5), p, r - 4, r - 4);
            }

            if (IsDead(data, e))
            {
                dc.DrawEllipse(Solid(Bad), new Pen(Solid(Night), 2), p, r, r);
                System.Windows.Shapes.Path skull = InkIcon("skull", 24, Color.FromRgb(0x2B, 0x0B, 0x07), 2.2);
                dc.PushTransform(new MatrixTransform(20.0 / 24, 0, 0, 20.0 / 24, p.X - 10, p.Y - 10));
                dc.DrawGeometry(null, new Pen(skull.Stroke, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, skull.Data);
                dc.Pop();
            }
            else if (e.EstimatedAt(data.Start, _time))
            {
                dc.DrawEllipse(null, new Pen(Solid(Tone("Brush.Text")), 1.5) { DashStyle = DashStyles.Dash }, p, r + 3, r + 3); // the own place between two readings is an estimate
            }

            double flash = data.Hits.Where(h => h.Victim == e.Id && h.At <= _time && _time - h.At <= FlashSeconds).Select(h => 1 - (_time - h.At) / FlashSeconds).DefaultIfEmpty(0).Max();
            if (flash > 0)
            {
                dc.DrawEllipse(null, new Pen(Solid(Clear(Bad, flash)), 3), p, r + 1 + 9 * (1 - flash), r + 1 + 9 * (1 - flash));
            }
        }

        // the names, each on the side where nothing stands
        if (_showNames)
        {
            List<Rect> figures = players.Select(q => new Rect(q.At.X - 16, q.At.Y - 16, Player, Player)).ToList();
            var view = new Rect(4, 2, Math.Max(0, ActualWidth - 8), Math.Max(0, ActualHeight - 4));
            foreach ((ReplayEntity e, Point p) in players)
            {
                FormattedText text = Text(e.ShownName, 13, dip);
                double w = text.Width, h = text.Height;
                Rect best = new[] { new Rect(p.X + 20, p.Y - h / 2, w, h), new Rect(p.X - 20 - w, p.Y - h / 2, w, h), new Rect(p.X - w / 2, p.Y + 16, w, h), new Rect(p.X - w / 2, p.Y - 17 - h, w, h) }
                    .MinBy(place => taken.Concat(figures.Where(f => f.X != p.X - 16 || f.Y != p.Y - 16)).Sum(o => Rect.Intersect(o, place) is { IsEmpty: false } both ? both.Width * both.Height : 0) + (view.Contains(place) ? 0 : 99999));
                taken.Add(best);
                Words(dc, e.ShownName, 13, best.TopLeft, 0, dip, OnPicture);
            }
        }

        // ten metres (in the unit of the language)
        double bar = 1000 * cm;
        if (bar is > 14 and < 200)
        {
            var pen = new Pen(Solid(Tone("Brush.TextSubtle")), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(pen, new Point(ActualWidth - 14 - bar, ActualHeight - 12), new Point(ActualWidth - 14, ActualHeight - 12));
            Words(dc, DistanceText.Metres(10), 11.5, new Point(ActualWidth - 14 - bar / 2, ActualHeight - 30), 0.5, dip, Tone("Brush.TextSubtle"));
        }
    }

    private static readonly Color Night = Color.FromRgb(0x0A, 0x13, 0x1B), OnPicture = Color.FromRgb(0xF2, 0xF5, 0xF7);

    private bool IsDead(ReplayData data, ReplayEntity e) => data.Deaths.LastOrDefault(d => d.Entity == e.Id && d.At <= _time + 0.01) is { } death && (death.Until is not { } back || _time < back);

    private static readonly Typeface Face = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static FormattedText Text(string words, double size, double dip) => new(words, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, Brushes.White, dip);

    /// <summary>Words with a dark edge, so that they can be read on every ground.</summary>
    private void Words(DrawingContext dc, string words, double size, Point at, double align, double dip, Color ink)
    {
        FormattedText text = Text(words, size, dip);
        var place = new Point(at.X - align * text.Width, at.Y);
        bool dark = _ground is not null || ThemeManager.IsDark(Tone("Brush.Panel"));
        dc.DrawGeometry(null, new Pen(Solid(Clear(dark ? Night : Colors.White, 0.85)), 3) { LineJoin = PenLineJoin.Round }, text.BuildGeometry(place));
        text.SetForegroundBrush(Solid(dark ? ink : Tone("Brush.Text")));
        dc.DrawText(text, place);
    }

    // ---- the mouse

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        Point mouse = e.GetPosition(this), under = new(_middle.X + (mouse.X - ActualWidth / 2) / _zoom, _middle.Y + (mouse.Y - ActualHeight / 2) / _zoom);
        _zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.2 : 1 / 1.2), 0.1, 40);
        _middle = new Point(under.X - (mouse.X - ActualWidth / 2) / _zoom, under.Y - (mouse.Y - ActualHeight / 2) / _zoom);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2)
        {
            Fit();
            return;
        }

        (_panStart, _panFrom) = (e.GetPosition(this), _middle);
        _panning = CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_panning)
        {
            _middle = _panFrom - (e.GetPosition(this) - _panStart) / _zoom;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _panning = false;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        _fitted = false;
    }
}
