using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using AionDPS.History;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The tab "skills": the numbers of a player and one line per skill, for the damage, the healing and what hit them.</summary>
internal sealed partial class FightsPage
{
    /// <summary>One line of the table.</summary>
    private sealed record SkillLine(string Name, string From, int SkillId, long Amount, double Share, int Count, FightRates Rates, long Min, double Average, long Max, bool Deadly, int FromId = 0);

    /// <summary>A column at the right of the bar: its name, its width and what stands in it; the brightness compares with the player's own average.</summary>
    private sealed record SkillColumn(string Id, string Name, double Width, Func<SkillLine, double> Value, Func<double, string> Words, double? Own = null, bool Strong = false, bool Bright = false);

    private (string Column, bool Up) _sort = ("amount", false);
    private double _skillsAt;

    private static (List<SkillLine> Lines, int Count) LinesOf(FightModel m, FightPlayer p, FightMode mode)
    {
        IReadOnlyList<DamageEvent> events = p.Events(mode);
        long all = Math.Max(1, p.Amount(mode));
        var deadly = p.Deaths.Select(d => (d.KillerId, d.SkillId)).Where(d => d.SkillId > 0).ToHashSet();
        Func<DamageEvent, string?> attacker = Combat.Deaths.AttackerNames(events, id => NameIn(m, id));
        var groups = mode == FightMode.Taken ? events.GroupBy(e => (From: attacker(e) is { } from ? ShownNames.Boss(from) : Loc("Details.Monster"), Name: Aion2SkillNames.DisplayOf(e)))
            : events.GroupBy(e => (From: "", Name: Aion2SkillNames.DisplayOf(e)));
        List<SkillLine> lines = groups.Select(g =>
        {
            List<DamageEvent> same = g.ToList(), hits = same.Where(e => mode == FightMode.Heal || !e.IsTick).ToList(), counted = hits.Count > 0 ? hits : same;
            long sum = same.Sum(e => e.Amount);
            return new SkillLine(g.Key.Name, g.Key.From, same.Select(e => e.SkillId).FirstOrDefault(id => id != 0), sum, 100.0 * sum / all, counted.Count, FightRates.Of(same), counted.Min(e => e.Amount),
                counted.Average(e => (double)e.Amount), counted.Max(e => e.Amount), mode == FightMode.Taken && same.Any(e => deadly.Contains((e.SourceObjectId, e.SkillId))), same[0].SourceObjectId);
        }).OrderByDescending(l => l.Amount).ToList();
        return (lines, lines.Sum(l => l.Count));
    }

    private FrameworkElement SkillsTab(FightModel m, FightPlayer p, double height)
    {
        FightMode mode = _last.Mode;
        Border modes = Choice(new[] { (FightMode.Damage, Loc("Main.ModeDamage")), (FightMode.Heal, Loc("Main.ModeHeal")), (FightMode.Taken, Loc("Fights.Taken")) }.Select(x => ((string?)null, x.Item2, x.Item1 == mode, (Action)(() =>
        {
            _last.Mode = x.Item1;
            _sort = ("amount", false);
            _skillsAt = 0;
            RenderCards(m);
            RenderTab(m);
        }))), 31, 14);
        var parts = new Grid();
        parts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        parts.RowDefinitions.Add(new RowDefinition());
        parts.Children.Add(TabHead(m, p, Legend(mode), modes));
        FrameworkElement body = p.Events(mode).Count == 0 ? Empty(mode == FightMode.Heal ? "heart" : mode == FightMode.Taken ? "shield" : "swords", Loc(mode == FightMode.Heal ? "Fights.NoHeal" : mode == FightMode.Taken ? "Fights.NoTaken" : "Fights.NoDamage"),
            mode == FightMode.Taken ? Loc("Details.NoDeath") : "") : SkillsBody(m, p, mode, height - 13 - 49);
        SetRow(body, 1);
        parts.Children.Add(body);
        return parts;
    }

    private static FrameworkElement Legend(FightMode mode)
    {
        var first = new StackPanel { Orientation = Orientation.Horizontal, Children = { new Border { Width = 2.5, Height = 12, CornerRadius = new CornerRadius(1), Background = Solid(Tone("Brush.Text")), Margin = new Thickness(6, 1, 8, 0) }, Text(Loc("Fights.Legend.Others"), "Brush.TextMuted", 12.5) } };
        if (mode == FightMode.Heal)
        {
            return new Border(); // nothing on this sheet is compared with the others
        }

        if (mode != FightMode.Damage)
        {
            return first;
        }

        TextBlock bright = Text(Loc("Fights.Legend.Bright") + " ", "Brush.Text", 12.5, true);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { first, new StackPanel { Orientation = Orientation.Horizontal, Children = { bright, Text(Loc("Fights.Legend.Above"), "Brush.TextMuted", 12.5) } } } };
    }

    private FrameworkElement SkillsBody(FightModel m, FightPlayer p, FightMode mode, double height)
    {
        (List<SkillLine> lines, int count) = LinesOf(m, p, mode);
        FightRates own = FightRates.Of(p.Events(mode));
        List<FightRates> others = m.Players.Where(q => !ReferenceEquals(q, p) && q.Events(mode).Count > 0).Select(q => FightRates.Of(q.Events(mode))).ToList();
        double? Others(Func<FightRates, double> rate) => others.Count > 0 ? others.Average(rate) / 100 : null;
        double span = p.PerSecond(mode) > 0 ? p.Amount(mode) / p.PerSecond(mode) : 1;
        Border Rate(string name, Func<FightRates, double> rate) => NumberTile(name, Percent(rate(own)), rate(own) / 100, Others(rate), Others(rate) is { } o ? $"{Loc("Fights.Legend.Others")}: {Percent(100 * o)}" : null);

        // on top the numbers of the player
        Border crit = Rate(Loc("Compare.Crit"), r => r.Crit);
        FrameworkElement tiles = mode switch
        {
            FightMode.Heal => TileRow(new[] { 1.15, 1, 1, 1.1, 1.2 }, new FrameworkElement[]
            {
                NumberTile(Loc("Main.ModeHeal"), Short(p.Healing, 2), null, null, TargetsTip(m, p, mode), "users"), NumberTile(Loc("Details.Tile.Hps"), RateOf(p, mode)), NumberTile(Loc("Fights.Heals"), Num(count)),
                NumberTile(Loc("Fights.StrongestHeal"), Num(lines.Max(l => l.Max))), NumberTile(Loc("Fights.ShareOfGroup"), Percent(m.Share(p, mode)), m.Share(p, mode) / 100),
            }),
            FightMode.Taken => TileRow(new[] { 1.15, 1, 0.9, 1.1, 1, 1, 1 }, new FrameworkElement[]
            {
                NumberTile(Loc("Fights.Taken"), Short(p.Taken, 2)), NumberTile(Loc("Details.Tile.Dtps"), RateOf(p, mode)), NumberTile(Loc("Compare.Hits"), Num(count)), NumberTile(Loc("Fights.Medal.Strongest"), Num(lines.Max(l => l.Max))),
                Rate(Loc("Compare.Parry"), r => r.Parry), Rate(Loc("Details.Col.Back"), r => r.Back), NumberTile(Loc("Compare.Deaths"), p.Deaths.Count > 0 ? $"{p.Deaths.Count}  ·  {Clock(p.DeadSeconds)}" : "0", null, null, OwnDeaths(m, p)),
            }),
            _ => TileRow(new[] { 1.15, 1, 0.9, 1.3, 1, 1, 1, 1, 1 }, new FrameworkElement[]
            {
                NumberTile(Loc("Compare.Damage"), Short(p.Damage, 2), null, null, TargetsTip(m, p, mode), "target"), NumberTile("iDPS", RateOf(p, mode), null, null, Loc("Best.Foot")), NumberTile(Loc("Compare.Hits"), Num(count)),
                NumberTile(Loc("Fights.HitsPerSecond"), Part(count / span, 1)), crit, Rate(Loc("Details.Col.Back"), r => r.Back), Rate(Loc("Details.Col.Perfect"), r => r.Perfect), Rate(Loc("Details.Col.Double"), r => r.Double),
                Rate(Loc("Details.Col.Multi"), r => r.Multi),
            }),
        };
        if (mode != FightMode.Heal)
        {
            TextBlock note = Text(Loc("Details.Crit.Note"));
            (note.TextWrapping, note.MaxWidth) = (TextWrapping.Wrap, 420);
            crit.ToolTip = new StackPanel { Children = { Text(crit.ToolTip as string ?? ""), note } };
        }

        // the table
        SkillColumn Rated(string id, string key, double width, Func<FightRates, double> rate) => new(id, Loc(key), width, l => rate(l.Rates), v => Percent(v), rate(own));
        var columns = new List<SkillColumn> { new("share", Loc("Compare.Share"), 54, l => l.Share, v => Percent(v, 1), null, true), new("count", Loc(mode == FightMode.Heal ? "Fights.Heals" : "Compare.Hits"), mode == FightMode.Heal ? 78 : 52, l => l.Count, Num, null, false, true) };
        columns.AddRange(mode switch
        {
            FightMode.Heal => Array.Empty<SkillColumn>(), // the game marks no heal as a critical one
            FightMode.Taken => new[] { Rated("crit", "Compare.Crit", 48, r => r.Crit), Rated("parry", "Compare.Parry", 54, r => r.Parry), Rated("back", "Details.Col.Back", 54, r => r.Back), Rated("front", "Details.Col.Front", 48, r => r.Front) },
            _ => new[]
            {
                Rated("crit", "Compare.Crit", 48, r => r.Crit), Rated("back", "Details.Col.Back", 54, r => r.Back), Rated("front", "Details.Col.Front", 48, r => r.Front), Rated("perfect", "Details.Col.Perfect", 54, r => r.Perfect),
                Rated("double", "Details.Col.Double", 56, r => r.Double), Rated("multi", "Details.Col.Multi", 46, r => r.Multi),
            },
        });
        columns.AddRange(new SkillColumn[] { new("min", Loc("Details.Col.Min"), 58, l => l.Min, Num), new("average", Loc("Compare.Avg"), 60, l => l.Average, Num), new("max", Loc("Details.Col.Max"), 64, l => l.Max, Num, null, false, true) });

        SkillColumn? by = columns.FirstOrDefault(c => c.Id == _sort.Column);
        Func<SkillLine, double> key = by?.Value ?? (l => l.Amount);
        lines = (_sort.Up ? lines.OrderBy(key) : lines.OrderByDescending(key)).ThenByDescending(l => l.Amount).ToList();
        double name = mode == FightMode.Taken ? 262 : 178;
        double[] widths = new[] { 32.0, 7, name, 7, -1 }.Concat(columns.SelectMany(c => new[] { 7, c.Width })).ToArray();
        long most = Math.Max(1, lines.Max(l => l.Amount));

        var rows = new StackPanel();
        foreach (SkillLine line in lines)
        {
            rows.Children.Add(SkillRowOf(m, line, columns, widths, most, mode));
        }

        var list = new QuietScroll(new Border { Padding = new Thickness(0, 0, 14, 0), Child = rows }, 10);
        list.ScrollToVerticalOffset(_skillsAt);
        list.ScrollChanged += (_, _) => _skillsAt = list.VerticalOffset;

        var body = new Grid();
        foreach (double row in new[] { 0.0, 25, -1, 0 })
        {
            body.RowDefinitions.Add(new RowDefinition { Height = row < 0 ? new GridLength(1, GridUnitType.Star) : row == 0 ? GridLength.Auto : new GridLength(row) });
        }

        FrameworkElement? foot = mode == FightMode.Damage && p.Hits.Count > 0 ? BuffStrip(m, p) : null;
        void Add(FrameworkElement? part, int row)
        {
            if (part is not null)
            {
                SetRow(part, row);
                body.Children.Add(part);
            }
        }

        Add(tiles, 0);
        Add(SkillHead(m, columns, widths, mode), 1);
        Add(list, 2);
        Add(foot, 3);
        return body;
    }

    private FrameworkElement SkillHead(FightModel m, List<SkillColumn> columns, double[] widths, FightMode mode)
    {
        Grid head = Columns(widths);
        head.Margin = new Thickness(0, 0, 14, 0);
        Put(head, Text(Loc(mode == FightMode.Taken ? "Fights.Attack" : "Fights.Skill"), "Brush.TextMuted", 12.5), 2);
        void Name(string id, string words, int column, bool right)
        {
            bool on = _sort.Column == id;
            TextBlock text = Text(words, on ? "Brush.Accent" : "Brush.TextMuted", 12.5, on);
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, Children = { text } };
            if (on)
            {
                Path arrow = Icon("chevron", 12, "Brush.Accent", 2.6);
                arrow.LayoutTransform = new RotateTransform(_sort.Up ? 180 : 0);
                line.Children.Add(arrow);
            }

            var button = new PlainButton(new Border { Background = Brushes.Transparent, Child = line }, words, () =>
            {
                _sort = (id, on && !_sort.Up);
                _skillsAt = 0;
                RenderTab(m);
            }) { ToolTip = Loc("Details.SortTooltip"), Margin = new Thickness(right ? -20 : 0, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Put(head, button, column);
        }

        Name("amount", Loc(mode == FightMode.Heal ? "Main.ModeHeal" : "Compare.Damage"), 4, false);
        for (int i = 0; i < columns.Count; i++)
        {
            Name(columns[i].Id, columns[i].Name, 6 + 2 * i, true);
        }

        return head;
    }

    private static readonly Brush HitBar = Fixed(new LinearGradientBrush(Color.FromRgb(0x27, 0x50, 0x6F), Color.FromRgb(0x4A, 0x90, 0xD9), 0)), HealBar = Fixed(new LinearGradientBrush(Color.FromRgb(0x1F, 0x5B, 0x45), Color.FromRgb(0x46, 0xB5, 0x7E), 0)),
        BlowBar = Fixed(new LinearGradientBrush(Color.FromRgb(0x6B, 0x2B, 0x2A), Color.FromRgb(0xD8, 0x5F, 0x55), 0));

    private static FrameworkElement SkillRowOf(FightModel m, SkillLine line, List<SkillColumn> columns, double[] widths, long most, FightMode mode)
    {
        Grid row = Columns(widths);
        row.Height = 34;
        Put(row, EffectPicture(line.SkillId) is { } picture ? PictureBox(picture, 30, 6) : mode == FightMode.Taken ? Face(m, line.FromId, 30) : SkillPicture(line.SkillId, 30, 6), 0); // an attack without a picture shows who struck
        var name = new Fitted(Text(line.Name, "Brush.Text", 14.5, true)) { VerticalAlignment = VerticalAlignment.Center };
        if (mode == FightMode.Taken)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
            if (line.From.Length > 0)
            {
                TextBlock from = Text(line.From, "Brush.TextMuted", 11.5);
                (from.TextTrimming, from.Margin) = (TextTrimming.CharacterEllipsis, new Thickness(0, -3, 0, 0));
                words.Children.Add(from);
            }

            Grid who = Columns(-1, 0);
            Put(who, words, 0);
            if (line.Deadly)
            {
                Path skull = InkIcon("skull", 16, Bad, 2);
                skull.ToolTip = Loc("Fights.Deadly");
                Put(who, skull, 1);
            }

            Put(row, who, 2);
        }
        else
        {
            Put(row, name, 2);
        }

        var bar = new Grid { Height = 25, VerticalAlignment = VerticalAlignment.Center };
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(5), Background = Solid(Tone("Brush.Inset")) });
        Grid part = Columns(-Math.Max(0.0001, (double)line.Amount / most), -Math.Max(0.0001, 1 - (double)line.Amount / most));
        Put(part, new Border { CornerRadius = new CornerRadius(5), Background = mode switch { FightMode.Heal => HealBar, FightMode.Taken => BlowBar, _ => HitBar } }, 0);
        bar.Children.Add(part);
        TextBlock amount = Number(Num(line.Amount), 14.5, "Brush.Text");
        (amount.Margin, amount.VerticalAlignment, amount.HorizontalAlignment) = (new Thickness(9, 3, 0, 0), VerticalAlignment.Center, HorizontalAlignment.Left);
        if (line.Amount > most * 0.5)
        {
            amount.Foreground = Solid(OnPicture);
        }

        bar.Children.Add(amount);
        Put(row, bar, 4);
        for (int i = 0; i < columns.Count; i++)
        {
            SkillColumn c = columns[i];
            double value = c.Value(line);
            bool bright = c.Strong || c.Bright || c.Own is { } own && value >= own;
            TextBlock cell = Number(c.Words(value), 14.5, c.Strong ? "Brush.Text" : bright ? "Brush.Text" : "Brush.TextMuted");
            cell.FontWeight = c.Strong ? FontWeights.Bold : FontWeights.SemiBold;
            (cell.HorizontalAlignment, cell.VerticalAlignment, cell.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Center, new Thickness(-20, 3, 0, 0));
            Put(row, cell, 6 + 2 * i);
        }

        return new StackPanel { Children = { RowLine(), row } };
    }

    /// <summary>What was hit (or healed), and what a player's summons did: behind the number of the damage.</summary>
    private static object? TargetsTip(FightModel m, FightPlayer p, FightMode mode)
    {
        IReadOnlyList<DamageEvent> events = p.Events(mode);
        long all = Math.Max(1, p.Amount(mode));
        var targets = events.GroupBy(e => m.Stay.Names.GetValueOrDefault(e.TargetObjectId) ?? "").Select(g => (Name: g.Key.Length > 0 ? mode == FightMode.Heal ? ShownNames.Player(g.Key) : ShownNames.Boss(g.Key) : Loc("Details.Monster"), Sum: g.Sum(e => e.Amount)))
            .OrderByDescending(t => t.Sum).Take(12).ToList();
        long summons = events.Where(e => e.ViaSummon).Sum(e => e.Amount);
        Grid table = Columns(-1, 24, 0, 16, 0);
        void Line(string name, long sum, string brush)
        {
            int row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock first = Text(name, brush, 13), number = Number(Num(sum), 13, "Brush.Text"), share = Number(Percent(100.0 * sum / all, 1), 13, "Brush.TextSubtle");
            number.HorizontalAlignment = share.HorizontalAlignment = HorizontalAlignment.Right;
            foreach ((TextBlock cell, int column) in new[] { (first, 0), (number, 2), (share, 4) })
            {
                cell.Margin = new Thickness(0, 2, 0, 2);
                SetRow(cell, row);
                Put(table, cell, column);
            }
        }

        foreach ((string name, long sum) in targets)
        {
            Line(name, sum, "Brush.Text");
        }

        if (summons > 0 && mode == FightMode.Damage)
        {
            Line(Loc("Compare.Summon"), summons, "Brush.TextMuted");
        }

        return table;
    }

    private static object OwnDeaths(FightModel m, FightPlayer p) => p.Deaths.Count == 0 ? Loc("Details.NoDeath") : string.Join("\n", p.Deaths.Select(d =>
    {
        string by = d.SkillId > 0 ? string.Format(Loc("Details.KilledBy"), ShownNames.Boss(KillerOf(m, d)), Aion2SkillNames.DisplayOf(d.SkillId), Num(d.Amount)) : Loc("Details.Died");
        return $"{Clock(d.At)}  {by}  ·  {Say("Details.DeadFor", Clock(d.Until - d.At))}";
    }));

    /// <summary>The effects that helped the player, as rings that show how long: a look at the tab "buffs".</summary>
    private FrameworkElement BuffStrip(FightModel m, FightPlayer p)
    {
        var line = new Grid { Height = 64, Margin = new Thickness(-18, 0, -18, 0) };
        line.SetResourceReference(BackgroundProperty, "Brush.RowAlt");
        Border edge = RowLine();
        edge.VerticalAlignment = VerticalAlignment.Top;
        line.Children.Add(edge);
        Grid row = Columns(0, 15, -1, 0);
        row.Margin = new Thickness(18, 0, 18, 0);
        TextBlock title = Text(p.IsYou ? Loc("Fights.BuffsOnYou") : Say("Fights.BuffsOn", ShownNames.Player(p.Name)), "Brush.Text", 14, true), small = Text(Loc(m.IsRun ? "Fights.InRun" : "Fights.HowLong"), "Brush.TextSubtle", 13);
        Put(row, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, small } }, 0);
        var seen = new HashSet<string>();
        List<EffectRow> effects = m.BuffsOf(p).Where(e => e.Uptime is > 5 and < 99 && EffectPicture(e.SkillId) is { } picture && seen.Add(picture)).ToList();
        if (effects.Count == 0)
        {
            Put(row, Text(Loc("Fights.NoBuffs"), "Brush.TextMuted", 13.5), 2);
        }
        else
        {
            var rings = new ChipRow { Gap = 15 };
            foreach (EffectRow e in effects)
            {
                TextBlock share = Number(Percent(e.Uptime), 14, "Brush.Text");
                (share.Margin, share.VerticalAlignment) = (new Thickness(7, 0, 0, 0), VerticalAlignment.Center);
                rings.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, ToolTip = e.Names, Children = { Ring(e), share } });
            }

            rings.Children.Add(new Grid()); // the row keeps its last two places for buttons that are not needed here
            rings.Children.Add(new Grid());
            Put(row, rings, 2);
            var all = new StackPanel { Orientation = Orientation.Horizontal, Children = { Text(Loc("Fights.AllBuffs"), "Brush.Accent", 13, true), Icon("next", 15, "Brush.Accent", 2) } };
            Put(row, new PlainButton(new Border { Background = Brushes.Transparent, Padding = new Thickness(10, 6, 0, 6), Child = all }, Loc("Fights.AllBuffs"), () => ShowTab("buffs")) { VerticalAlignment = VerticalAlignment.Center }, 3);
        }

        line.Children.Add(row);
        return line;
    }

    /// <summary>The picture of an effect: of the skill that gives it, or of the scroll or potion it comes from.</summary>
    private static string? EffectPicture(int id) => Aion2SkillIcons.PathFor(id) ?? Aion2Artwork.EffectIconPath(id);

    private static FrameworkElement Ring(EffectRow e)
    {
        const double size = 38, r = 17;
        double angle = 2 * Math.PI * Math.Min(0.9999, e.Uptime / 100);
        var arc = new StreamGeometry();
        using (StreamGeometryContext c = arc.Open())
        {
            c.BeginFigure(new Point(size / 2, size / 2 - r), false, false);
            c.ArcTo(new Point(size / 2 + r * Math.Sin(angle), size / 2 - r * Math.Cos(angle)), new Size(r, r), 0, angle > Math.PI, SweepDirection.Clockwise, true, false);
        }

        arc.Freeze();
        return new Grid
        {
            Width = size, Height = size,
            Children =
            {
                new Ellipse { Margin = new Thickness(0.25), Stroke = Solid(Tone("Brush.Inset")), StrokeThickness = 3.5 },
                new Path { Data = arc, Stroke = Solid(Good), StrokeThickness = 3.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round },
                PictureBox(EffectPicture(e.SkillId), 28, 14),
            },
        };
    }
}
