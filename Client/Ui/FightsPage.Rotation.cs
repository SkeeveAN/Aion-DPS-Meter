using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AionDPS.Combat;
using AionDPS.History;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The tab "rotation": when which skill was used. The lanes show the whole fight, the magnifier over them seventeen seconds of it with the pictures of the skills; the white window on
/// the lanes says which seconds these are.</summary>
internal sealed partial class FightsPage
{
    private const double LaneLeft = 252, LaneRest = 566, LensHigh = 103, WedgeHigh = 11, CurveHigh = 34, UseRow = 27, GroupRow = 23, PerSecond = 62;

    private static readonly Color Dealing = Color.FromRgb(0x5A, 0xA9, 0xFF), Plain = Color.FromRgb(0x5D, 0x76, 0x87);

    private bool _passives;
    private (string Key, double From, double Scroll) _lens = ("", 0, 0);

    /// <summary>The columns at the right of the lanes of the rotation.</summary>
    private static readonly double[] UseColumns = { 54, 54, 54, 46, 58 };

    private double LaneWide => TabRoom - LaneRest;

    private FrameworkElement RotationTab(FightModel m, FightPlayer p, double height)
    {
        IReadOnlyList<SkillPress> all = m.PressesOf(p);
        List<SkillPress> pressed = all.Where(u => u.Kind == PressKind.Skill).ToList();
        var parts = new Grid();
        parts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        parts.RowDefinitions.Add(new RowDefinition());
        FrameworkElement head, body;
        if (pressed.Count < 3)
        {
            head = TabHead(m, p);
            body = Empty("clock", p.IsYou ? Loc("Fights.Rot.EmptyYou") : Say("Fights.Rot.Empty", ShownNames.Player(p.Name)), Loc(m.Extras is null ? "Fights.OnlyHits" : "Fights.Rot.EmptyWhy"));
        }
        else
        {
            var legend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            void Entry(Border sign, string words)
            {
                sign.VerticalAlignment = VerticalAlignment.Center;
                TextBlock text = Text(words, "Brush.TextSubtle", 12.5);
                text.Margin = new Thickness(6, 0, 13, 1);
                legend.Children.Add(sign);
                legend.Children.Add(text);
            }

            Entry(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(2), BorderBrush = Solid(Good) }, Loc("Fights.Rot.NoDamage"));
            if (pressed.Any(u => u.Chain is { After: null }))
            {
                Entry(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Solid(Bad) }, Loc("Fights.Rot.Missed"));
            }

            head = TabHead(m, p, legend, all.Any(u => u.Kind == PressKind.Passive) ? OnOff(Loc("Fights.Rot.Passives"), _passives, on =>
            {
                _passives = on;
                RenderTab(m);
            }) : null);
            body = RotationBody(m, p, all, pressed);
        }

        parts.Children.Add(head);
        SetRow(body, 1);
        parts.Children.Add(body);
        return parts;
    }

    private FrameworkElement RotationBody(FightModel m, FightPlayer p, IReadOnlyList<SkillPress> all, List<SkillPress> pressed)
    {
        double room = TabRoom, lane = LaneWide, seen = room / PerSecond;
        string key = $"{m.Stay.Number}/{m.Start.Ticks}/{p.Id}";
        double start = pressed[0].At < 8 ? -0.35 : pressed[0].At - 1.5;
        if (_lens.Key != key)
        {
            _lens = (key, start, 0);
        }

        var axis = new FightAxis(m, p, lane);
        List<(double Start, double End)> pauses = m.PausesOf(p);
        List<SkillPress> active = all.Where(u => u.Kind != PressKind.Passive).ToList(), chains = pressed.Where(u => u.Chain is not null).ToList(), missed = chains.Where(u => u.Chain!.After is null).ToList();
        IReadOnlyList<(double Start, double End)> present = m.PresenceOf(p);
        double[] course = m.Course(p, 5);
        double most = Math.Max(1, course.Max());
        Color own = OfClass(p.ClassName);
        var opener = pressed.Take(8).ToHashSet(ReferenceEqualityComparer.Instance);
        Dictionary<string, SkillLine> dealt = LinesOf(m, p, FightMode.Damage).Lines.ToDictionary(l => l.Name);
        bool Deals(SkillPress u) => u.Kind == PressKind.Skill && dealt.ContainsKey(u.Name);

        // the row under the magnifier an icon stands in: the first one that is free
        var rowOf = new int[active.Count];
        var free = new[] { -9.0, -9.0, -9.0 };
        for (int i = 0; i < active.Count; i++)
        {
            int row = Array.FindIndex(free, f => f <= active[i].At);
            row = row >= 0 ? row : Array.IndexOf(free, free.Min());
            (rowOf[i], free[row]) = (row, active[i].At + 28 / PerSecond);
        }

        // ---- the parts that move with the window
        var over = new Canvas { IsHitTestVisible = false };
        var tip = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(13, 8, 13, 10), Visibility = Visibility.Collapsed };
        tip.SetResourceReference(Border.BackgroundProperty, "Brush.ControlHover");
        tip.SetResourceReference(Border.BorderBrushProperty, "Brush.CheckBorderHover");
        var lens = new Drawn(room, LensHigh, (dc, d) => DrawLens(dc, d, m, p, _lens.From, active, rowOf, opener, Deals, pauses, course, most, own));
        var wedge = new Drawn(room, WedgeHigh, (dc, _) =>
        {
            double a = LaneLeft + axis.X(Math.Max(0, _lens.From)), b = LaneLeft + axis.X(Math.Min(m.Seconds, _lens.From + seen));
            var shape = new StreamGeometry();
            using (StreamGeometryContext c = shape.Open())
            {
                c.BeginFigure(new Point(0, 0), true, true);
                c.PolyLineTo(new[] { new Point(room, 0), new Point(b, WedgeHigh), new Point(a, WedgeHigh) }, true, true);
            }

            dc.DrawGeometry(Solid(Clear(Tone("Brush.Text"), 0.08)), new Pen(Solid(Clear(Tone("Brush.Text"), 0.35)), 1), shape);
        });
        var window = new Border { BorderThickness = new Thickness(1.5, 0, 1.5, 1.5), CornerRadius = new CornerRadius(0, 0, 5, 5), Background = Solid(Clear(Tone("Brush.Text"), 0.08)), BorderBrush = Solid(Tone("Brush.Text")), IsHitTestVisible = false };
        PlainButton left = null!, right = null!;
        var windowPlace = new Canvas { IsHitTestVisible = false, ClipToBounds = false };
        windowPlace.Children.Add(window);
        void Go(double from)
        {
            from = Math.Max(-0.35, Math.Min(Math.Max(-0.35, m.Seconds - seen + 0.35), from));
            _lens = (key, from, _lens.Scroll);
            lens.InvalidateVisual();
            wedge.InvalidateVisual();
            double a = LaneLeft + axis.X(Math.Max(0, from)), b = LaneLeft + axis.X(Math.Min(m.Seconds, from + seen));
            Canvas.SetLeft(window, a);
            window.Width = Math.Max(3, b - a);
            left.Visibility = from <= -0.3 ? Visibility.Collapsed : Visibility.Visible;
            right.Visibility = from + seen >= m.Seconds ? Visibility.Collapsed : Visibility.Visible;
            tip.Visibility = Visibility.Collapsed;
        }

        // ---- the magnifier: arrows, wheel, dragging, and what an icon says under the mouse
        PlainButton Arrow(string icon, string name, HorizontalAlignment side, double step)
        {
            Path sign = Icon(icon, 20, "Brush.TextSubtle", 2.4);
            var ground = new Border { Width = 26, Height = LensHigh, Child = sign, Background = Sideways(side == HorizontalAlignment.Left ? new[] { (FightAxis.Lane, 0.0), (FightAxis.Lane, 0.55), (Clear(FightAxis.Lane, 0), 1) } : new[] { (Clear(FightAxis.Lane, 0), 0.0), (FightAxis.Lane, 0.45), (FightAxis.Lane, 1) }) };
            var button = new PlainButton(ground, name, () => Go(_lens.From + step)) { ToolTip = name, HorizontalAlignment = side };
            button.MouseEnter += (_, _) => sign.SetResourceReference(Shape.StrokeProperty, "Brush.Accent");
            button.MouseLeave += (_, _) => sign.SetResourceReference(Shape.StrokeProperty, "Brush.TextSubtle");
            return button;
        }

        left = Arrow("back", Loc("Fights.Earlier"), HorizontalAlignment.Left, -seen * 0.85);
        right = Arrow("next", Loc("Fights.Later"), HorizontalAlignment.Right, seen * 0.85);
        var lensBox = new RoundedBox { Height = LensHigh, CornerRadius = new CornerRadius(9), Child = new Grid { Children = { lens, left, right } }, BorderThickness = new Thickness(1), Cursor = Cursors.SizeWE };
        lensBox.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        (double X, double From)? grip = null;
        lens.MouseLeftButtonDown += (_, e) => (grip, _) = ((e.GetPosition(lens).X, _lens.From), lens.CaptureMouse());
        lens.MouseLeftButtonUp += (_, _) => lens.ReleaseMouseCapture();
        lens.LostMouseCapture += (_, _) => grip = null;
        lens.MouseWheel += (_, e) =>
        {
            Go(_lens.From - e.Delta / 120.0 * 2);
            e.Handled = true;
        };
        lens.MouseLeave += (_, _) => tip.Visibility = Visibility.Collapsed;
        lens.MouseMove += (_, e) =>
        {
            Point at = e.GetPosition(lens);
            if (grip is { } held)
            {
                Go(held.From - (at.X - held.X) / PerSecond);
                return;
            }

            int hit = -1;
            for (int i = active.Count - 1; i >= 0 && hit < 0; i--)
            {
                double x = (active[i].At - _lens.From) * PerSecond, y = 18 + 28 * rowOf[i];
                hit = at.X >= x && at.X <= x + 27 && at.Y >= y && at.Y <= y + 27 ? i : -1;
            }

            ShowUse(hit);
        };
        void ShowUse(int i)
        {
            if (i < 0)
            {
                tip.Visibility = Visibility.Collapsed;
                return;
            }

            SkillPress u = active[i];
            tip.Child = UseTip(u, i > 0 ? u.At - active[i - 1].At : null, course[Math.Min(course.Length - 1, (int)Math.Round(u.At))]);
            tip.Visibility = Visibility.Visible;
            tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(tip, Math.Clamp((u.At - _lens.From) * PerSecond + 34, 0, Math.Max(0, room - tip.DesiredSize.Width)));
            Canvas.SetTop(tip, 18 + 28 * rowOf[i] + 8);
        }

        // ---- the numbers on top
        double minutes = Math.Max(0.05, (m.IsRun && present.Count > 0 ? present.Sum(a => a.End - a.Start) : m.Seconds) / 60);
        int AtBoss(List<SkillPress> uses) => m.IsRun && present.Count > 0 ? uses.Count(u => present.Any(a => a.Start - 3 <= u.At && u.At <= a.End + 1)) : uses.Count;
        var first = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        foreach (SkillPress u in pressed.Take(8))
        {
            first.Children.Add(new Border
            {
                BorderThickness = new Thickness(1.5), BorderBrush = Solid(Gold), CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 3, 0), ToolTip = $"{Clock(u.At)}  {u.Name}", Child = PictureBox(EffectPicture(u.SkillId), 28, 5.5),
            });
        }

        var openerTile = new Border { Height = 62, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 3, 4, 0), Child = new StackPanel { Children = { new Fitted(Text(Loc("Fights.Rot.Opener"), "Brush.TextSubtle", 12.5)), first } } };
        openerTile.SetResourceReference(Border.BackgroundProperty, "Brush.Tile");
        int atPause = -1, atChain = -1;
        List<(double Start, double End)> longest = pauses.OrderByDescending(a => a.End - a.Start).Take(12).ToList();
        FrameworkElement pauseTile = longest.Count == 0 ? NumberTile(Loc("Fights.Rot.Pause"), Loc("Fights.None"), null, null, Loc("Fights.Rot.NoPause"))
            : JumpTile(NumberTile(Loc("Fights.Rot.Pause"), TimeText.Seconds(Part(longest[0].End - longest[0].Start, 1)), null, null, Loc("Fights.Rot.JumpPause"), "search"), Say("Fights.Rot.At", Clock(longest[0].Start)), () =>
            {
                atPause = (atPause + 1) % longest.Count;
                Go(longest[atPause].Start - 3);
            });
        FrameworkElement chainTile = chains.Count == 0 ? NumberTile(Loc("Fights.Rot.Chains"), Loc("Fights.None"))
            : JumpTile(NumberTile(Loc("Fights.Rot.Chains"), Num(chains.Count - missed.Count), (double)(chains.Count - missed.Count) / chains.Count, null, missed.Count > 0 ? Loc("Fights.Rot.JumpChain") : null, missed.Count > 0 ? "search" : null), Say("Fights.Rot.Of", chains.Count),
                missed.Count == 0 ? null : () =>
                {
                    atChain = (atChain + 1) % missed.Count;
                    Go(missed[atChain].At - seen / 2);
                });
        Grid tiles = TileRow(new[] { 3.04, 1.5, 1.6, 1.9, 2 }, new[] { openerTile, NumberTile(Loc("Fights.Rot.Uses"), Num(pressed.Count)), NumberTile(Loc(m.IsRun ? "Fights.Rot.PerMinuteBoss" : "Fights.Rot.PerMinute"), Num(AtBoss(pressed) / minutes)), pauseTile, chainTile });
        tiles.Margin = new Thickness(0, 0, 0, 8);

        // ---- one row per skill: what deals damage by its share, then the rest by how often, then the passives
        var groups = all.GroupBy(u => u.Name).Select(g => (Name: g.Key, Uses: g.ToList())).ToList();
        var with = groups.Where(g => Deals(g.Uses[0])).OrderByDescending(g => dealt[g.Name].Share).ToList();
        var without = groups.Where(g => g.Uses[0].Kind != PressKind.Passive && !Deals(g.Uses[0])).OrderBy(g => (int)g.Uses[0].Kind).ThenByDescending(g => g.Uses.Count).ToList();
        var passive = _passives ? groups.Where(g => g.Uses[0].Kind == PressKind.Passive).OrderByDescending(g => g.Uses.Count).ToList() : new();
        var rows = new StackPanel();
        var marks = new List<(double Y, List<SkillPress> Uses, bool Deals)>();
        double y = 0;
        void Title(string words)
        {
            TextBlock text = Text(words, "Brush.TextMuted", 12);
            (text.Margin, text.VerticalAlignment) = (new Thickness(3, 0, 0, 3), VerticalAlignment.Bottom);
            rows.Children.Add(new Border { Height = GroupRow, Child = text });
            y += GroupRow;
        }

        void Row((string Name, List<SkillPress> Uses) g)
        {
            List<SkillPress> uses = g.Uses;
            bool deals = Deals(uses[0]);
            marks.Add((y, uses, deals));
            Grid line = LaneRow(PictureBox(EffectPicture(uses[0].SkillId), 25, 5), g.Name, lane, UseColumns);
            line.Height = UseRow;
            double gap = uses.Count > 1 ? (uses[^1].At - uses[0].At) / (uses.Count - 1) : 0;
            string[] cells = { Num(uses.Count), Part(AtBoss(uses) / minutes, 1), gap > 0 ? TimeText.Seconds(Part(gap, 1)) : "–", Clock(uses[0].At), deals ? Percent(dealt[g.Name].Share, 1) : "–" };
            for (int i = 0; i < cells.Length; i++)
            {
                Put(line, Cell(cells[i], i is 0 or 4), 5 + 2 * i);
            }

            rows.Children.Add(line);
            y += UseRow;
        }

        with.ForEach(Row);
        if (without.Count > 0)
        {
            Title(Loc("Fights.Rot.NoDamage"));
            without.ForEach(Row);
        }

        if (passive.Count > 0)
        {
            Title(Loc("Fights.Rot.PassiveTitle"));
            passive.ForEach(Row);
        }

        double stroke = m.Seconds < 260 ? 2.4 : 1.2;
        var lanes = new Drawn(lane, y, (dc, _) =>
        {
            axis.Ground(dc, y);
            Brush blue = Solid(Dealing), green = Solid(Good), grey = Solid(Plain), gold = Solid(Gold);
            foreach ((double top, List<SkillPress> uses, bool deals) in marks)
            {
                double best = Math.Max(1, uses.Max(u => u.Damage));
                Brush ink = uses[0].Kind == PressKind.Passive ? grey : deals ? blue : green;
                foreach (SkillPress u in uses)
                {
                    bool early = opener.Contains(u);
                    double high = deals ? 5 + 13 * u.Damage / best : 9, wide = early ? stroke + 0.4 : stroke;
                    dc.DrawRoundedRectangle(early ? gold : ink, null, new Rect(axis.X(u.At) - wide / 2, top + 24 - high, wide, high), wide / 2, wide / 2);
                }
            }
        });
        var field = new Grid { Children = { rows, Lay(lanes, LaneLeft) } };
        SetZIndex(lanes, -1);
        var list = new QuietScroll(field, 10);
        list.ScrollToVerticalOffset(_lens.Scroll);
        list.ScrollChanged += (_, _) => _lens = (_lens.Key, _lens.From, list.VerticalOffset);

        var curve = new Drawn(lane, CurveHigh, (dc, _) =>
        {
            axis.Ground(dc, CurveHigh);
            int every = Math.Max(1, (int)(m.Seconds / lane));
            FightAxis.Curve(dc, course.Where((_, i) => i % every == 0 && i <= m.Seconds).Select((v, i) => new Point(axis.X(i * every), CurveHigh - 1 - (CurveHigh - 5) * v / most)).ToList(), CurveHigh, own);
        });
        Grid curveRow = LaneRow(null, Loc("Fights.DamagePerSecond"), lane, UseColumns);
        curveRow.Height = CurveHigh;
        Put(curveRow, curve, 3);
        TextBlock perSecond = Text("iDPS ", "Brush.TextSubtle", 13), value = Number(RateOf(p, FightMode.Damage), 15, "Brush.Text");
        var sum = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Children = { perSecond, value } };
        value.Margin = new Thickness(0, 3, 0, 0);
        SetColumnSpan(sum, 9);
        Put(curveRow, sum, 5);

        // ---- put together
        var lower = new Grid { Background = Brushes.Transparent };
        foreach (double row in new[] { FightAxis.High, CurveHigh, -1 })
        {
            lower.RowDefinitions.Add(new RowDefinition { Height = row < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(row) });
        }

        Grid names = LaneHead(Loc("Fights.Skill"), axis, UseColumns, new[] { "ColUses", "ColMinute", "ColGap", "ColFirst" }.Select(k => Loc("Fights.Rot." + k)).Append(Loc("Compare.Share")).ToArray());
        ((FrameworkElement)names.Children[^3]).ToolTip = Loc("Fights.Rot.ColGap.Tip");
        SetRow(curveRow, 1);
        SetRow(list, 2);
        SetRowSpan(windowPlace, 3);
        lower.Children.Add(names);
        lower.Children.Add(curveRow);
        lower.Children.Add(list);
        lower.Children.Add(windowPlace);
        lower.SizeChanged += (_, _) => window.Height = Math.Min(lower.ActualHeight, FightAxis.High + CurveHigh + y);
        bool dragging = false;
        void Point(MouseEventArgs e)
        {
            double t = (e.GetPosition(lower).X - LaneLeft) / lane * m.Seconds;
            if (dragging || t >= 0 && t <= m.Seconds)
            {
                Go(t - seen / 2);
            }
        }

        lower.MouseLeftButtonDown += (_, e) =>
        {
            double x = e.GetPosition(lower).X;
            if (x >= LaneLeft && x <= LaneLeft + lane)
            {
                dragging = lower.CaptureMouse();
                Point(e);
            }
        };
        lower.MouseMove += (_, e) =>
        {
            if (dragging)
            {
                Point(e);
            }
        };
        lower.MouseLeftButtonUp += (_, _) => lower.ReleaseMouseCapture();
        lower.LostMouseCapture += (_, _) => dragging = false;

        over.Children.Add(tip);
        var body = new Grid();
        foreach (double row in new[] { 70, LensHigh, WedgeHigh, -1 })
        {
            body.RowDefinitions.Add(new RowDefinition { Height = row < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(row) });
        }

        foreach ((FrameworkElement part, int row) in new (FrameworkElement, int)[] { (tiles, 0), (lensBox, 1), (wedge, 2), (lower, 3), (over, 1) })
        {
            SetRow(part, row);
            body.Children.Add(part);
        }

        SetRowSpan(over, 3);
        Go(_lens.From);
        if (_showUse >= 0 && _showUse < active.Count)
        {
            ShowUse(_showUse);
        }

        return body;
    }

    /// <summary>The use whose words are shown without a mouse (for the pictures).</summary>
    internal int _showUse = -1;

    private static void DrawLens(DrawingContext dc, Drawn place, FightModel m, FightPlayer p, double from, List<SkillPress> uses, int[] rowOf, HashSet<object> opener, Func<SkillPress, bool> deals, List<(double Start, double End)> pauses, double[] course, double most, Color own)
    {
        double room = place.Width, seen = room / PerSecond, to = from + seen;
        double X(double t) => (t - from) * PerSecond;
        Color muted = Tone("Brush.TextMuted"), soft = Tone("Brush.TextSubtle");
        dc.DrawRectangle(Solid(FightAxis.Lane), null, new Rect(0, 0, room, LensHigh));
        var hill = new List<Point>();
        for (int s = Math.Max(0, (int)Math.Floor(from)); s <= Math.Min(course.Length - 1, to + 1); s++)
        {
            hill.Add(new Point(X(s), LensHigh - 1 - 78 * course[s] / most));
        }

        if (hill.Count > 1)
        {
            dc.PushOpacity(0.45);
            FightAxis.Curve(dc, hill, LensHigh, own, 0.01);
            dc.Pop();
        }

        foreach (double at in m.Staggers.Where(t => t < to && t + FightModel.StaggerSeconds > from))
        {
            dc.DrawRectangle(Solid(Clear(Gold, 0.15)), null, new Rect(X(at), 0, FightModel.StaggerSeconds * PerSecond, LensHigh));
            place.Write(dc, Loc("Fights.BossStaggered"), 12.5, ThemeManager.Mix(Gold, Tone("Brush.Text"), 0.3), new Point(Math.Max(X(at), 30) + 6, 0), 0, false);
        }

        foreach (FightDeath d in p.Deaths.Where(d => d.At < to && d.Until > from))
        {
            dc.DrawRectangle(Solid(Clear(Bad, 0.22)), null, new Rect(X(d.At), 0, Math.Max(1, (d.Until - d.At) * PerSecond), LensHigh));
            place.Write(dc, Loc("Fights.Dead"), 15, ThemeManager.Mix(Bad, Tone("Brush.Text"), 0.4), new Point((Math.Max(X(d.At), 0) + Math.Min(X(d.Until), room)) / 2, 48), 0.5, false);
        }

        List<double> bosses = m.IsRun ? m.Fights.Select(f => (f.Start - m.Start).TotalSeconds).ToList() : new();
        var line = new Pen(Solid(ThemeManager.Mix(FightAxis.Lane, Tone("Brush.Border"), 0.75)), 1);
        for (int s = Math.Max(0, (int)Math.Ceiling(from)); s < to && s <= m.Seconds; s++)
        {
            dc.DrawLine(line, new Point(X(s), s % 2 == 0 ? 15 : 11), new Point(X(s), LensHigh));
            if (s % 2 == 0 && (X(s) >= 34 || s == 0) && X(s) <= room - 44 && !m.Staggers.Concat(bosses).Any(t => s >= t - 0.6 && s <= t + 2))
            {
                place.Write(dc, Clock(s), 12, muted, new Point(X(s) + 4, 1));
            }
        }

        foreach (BossAttempt fight in m.IsRun ? m.Fights : Array.Empty<BossAttempt>())
        {
            double at = (fight.Start - m.Start).TotalSeconds;
            if (at > from && at < to)
            {
                dc.DrawLine(new Pen(Solid(Good), 1.5) { DashStyle = new DashStyle(new[] { 3.0, 3 }, 0) }, new Point(X(at), 0), new Point(X(at), LensHigh));
                place.Write(dc, ShownNames.BossShort(fight.Name), 12.5, Good, new Point(X(at) + 5, 0), 0, false);
            }
        }

        foreach ((double a, double b) in pauses.Where(q => q.Start < to && q.End > from))
        {
            double x = X(a) + 30, wide = X(b) - x - 4;
            if (wide <= 12)
            {
                continue;
            }

            dc.DrawRoundedRectangle(Solid(Clear(Tone("Brush.Text"), 0.04)), new Pen(Solid(Clear(Tone("Brush.Text"), 0.2)), 1) { DashStyle = new DashStyle(new[] { 4.0, 4 }, 0) }, new Rect(x, 19, wide, 81), 7, 7);
            double left = Math.Max(x, 26), right = Math.Min(x + wide, room - 26);
            string length = TimeText.Seconds(Part(b - a, 1));
            if (right - left > 34)
            {
                place.Write(dc, right - left > 100 ? Say("Fights.Rot.PauseWord", length) : length, 12.5, soft, new Point((left + right) / 2, 50), 0.5, false);
            }
        }

        for (int i = 0; i < uses.Count; i++)
        {
            SkillPress u = uses[i];
            double x = X(u.At), y = 18 + 28 * rowOf[i];
            if (x < -30 || x > room)
            {
                continue;
            }

            Color frame = opener.Contains(u) ? Gold : deals(u) ? Tone("Brush.ControlHoverStrong") : Good;
            dc.DrawRoundedRectangle(Solid(frame), null, new Rect(x - 0.5, y - 0.5, 27, 27), 6.5, 6.5);
            var inner = new Rect(x + 1.5, y + 1.5, 23, 23);
            if (OverlayPictures.Load(EffectPicture(u.SkillId)) is { } picture)
            {
                dc.PushClip(new RectangleGeometry(inner, 5, 5));
                dc.DrawImage(picture, inner);
                dc.Pop();
            }

            if (u.Chain is { After: null })
            {
                dc.DrawEllipse(Solid(Bad), new Pen(Solid(FightAxis.Lane), 1.5), new Point(x + 25, y + 2), 4.5, 4.5);
            }
        }
    }

    private static FrameworkElement UseTip(SkillPress u, double? after, double perSecond)
    {
        var stack = new StackPanel { Children = { Text(u.Name, "Brush.Text", 15, true) } };
        void Line(string words, Color? ink = null)
        {
            TextBlock text = Text(words, "Brush.TextSubtle", 13);
            text.Margin = new Thickness(0, 1, 0, 0);
            if (ink is { } own)
            {
                text.Foreground = Solid(own);
            }

            stack.Children.Add(text);
        }

        Line(Say("Fights.Rot.Tip.At", Clock(u.At), u.Number, u.OfTotal));
        Line(u.Damage > 0 ? Say("Fights.Rot.Tip.Damage", Num(u.Damage)) : Loc("Fights.Rot.NoDamage"));
        if (after is { } gap)
        {
            Line(Say("Fights.Rot.Tip.After", TimeText.Seconds(Part(gap, 1))));
        }

        Line(Say("Fights.Rot.Tip.Dps", Num(perSecond)));
        if (u.Chain is { } chain)
        {
            string next = Aion2.Protocol.Aion2SkillNames.DisplayOf(chain.SkillId);
            Line(chain.After is { } taken ? Say("Fights.Rot.Tip.Taken", next, TimeText.Seconds(Part(taken, 1))) : Say("Fights.Rot.Tip.Missed", next), chain.After is null ? Bad : Good);
        }

        return stack;
    }

    /// <summary>A tile whose click jumps somewhere, with a second word at its right.</summary>
    private static FrameworkElement JumpTile(Border tile, string beside, Action? jump)
    {
        TextBlock small = Text(beside, "Brush.TextSubtle", 13);
        (small.HorizontalAlignment, small.VerticalAlignment, small.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 24, 0, 0));
        ((Grid)tile.Child).Children.Add(small);
        if (jump is null)
        {
            return tile;
        }

        var button = new PlainButton(tile, beside, jump);
        button.MouseEnter += (_, _) => tile.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        button.MouseLeave += (_, _) => tile.SetResourceReference(Border.BackgroundProperty, "Brush.Tile");
        return button;
    }

    // ---- what the lanes of the rotation and of the buffs share

    private static FrameworkElement Lay(FrameworkElement part, double left)
    {
        (part.HorizontalAlignment, part.VerticalAlignment, part.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(left, 0, 0, 0));
        return part;
    }

    /// <summary>A row beside a lane: picture, name (and small under it <paramref name="under"/>), the lane's place (column 3), then the columns at 5, 7, 9 …</summary>
    private static Grid LaneRow(FrameworkElement? picture, string name, double lane, double[] columns, string under = "")
    {
        Grid row = Columns(new[] { 32, LaneLeft - 39, 7, lane }.Concat(columns.SelectMany(c => new[] { 7, c })).ToArray());
        row.HorizontalAlignment = HorizontalAlignment.Left;
        TextBlock words = Text(name, "Brush.Text", 14, true);
        (words.TextTrimming, words.ToolTip, words.VerticalAlignment, words.Margin) = (TextTrimming.CharacterEllipsis, name, VerticalAlignment.Center, new Thickness(picture is null ? 3 : 7, 0, 0, 1));
        FrameworkElement label = words;
        if (under.Length > 0)
        {
            TextBlock small = Text(under, "Brush.TextMuted", 11.5);
            (small.TextTrimming, small.ToolTip, small.Margin) = (TextTrimming.CharacterEllipsis, under, new Thickness(words.Margin.Left, -3.5, 0, 0));
            label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1), Children = { words, small } };
        }

        if (picture is not null)
        {
            Put(row, picture, 0);
            Put(row, label, 1);
        }
        else
        {
            SetColumnSpan(label, 2);
            Put(row, label, 0);
        }

        Border line = RowLine();
        line.VerticalAlignment = VerticalAlignment.Bottom;
        SetColumnSpan(line, 4 + 2 * columns.Length);
        Put(row, line, 0);
        return row;
    }

    private static TextBlock Cell(string value, bool strong)
    {
        TextBlock cell = Number(value, 14, strong ? "Brush.Text" : "Brush.TextSubtle");
        cell.FontWeight = strong ? FontWeights.Bold : FontWeights.SemiBold;
        (cell.HorizontalAlignment, cell.VerticalAlignment, cell.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Center, new Thickness(-12, 3, 0, 0)); // the digits stand higher in their line than the words
        return cell;
    }

    /// <summary>The names over the lanes and the columns.</summary>
    private static Grid LaneHead(string first, FightAxis axis, double[] columns, string[] names)
    {
        Grid head = Columns(new[] { LaneLeft - 7, 7, axis.Width }.Concat(columns.SelectMany(c => new[] { 7, c })).ToArray());
        head.HorizontalAlignment = HorizontalAlignment.Left;
        head.Height = FightAxis.High;
        Put(head, Text(first, "Brush.TextMuted", 12.5), 0);
        Put(head, axis.Labels(), 2);
        for (int i = 0; i < names.Length; i++)
        {
            Put(head, new Fitted(Text(names[i], "Brush.TextMuted", 12.5)) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center }, 4 + 2 * i);
        }

        return head;
    }
}
