using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Combat;
using AionDPS.History;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The tab "buffs": what helped a player, what hindered them and what the group put on the boss; when, how long and from whom.</summary>
internal sealed partial class FightsPage
{
    private const double EffectRowHigh = 34;

    private static readonly double[] EffectColumns = { 66, 62, 42, 98 };

    private string _sheet = "buffs";
    private double _buffsAt;

    private FrameworkElement BuffsTab(FightModel m, FightPlayer p, double height)
    {
        List<EffectRow> buffs = m.BuffsOf(p), debuffs = m.DebuffsOf(p), boss = m.OnBoss();
        var parts = new Grid();
        parts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        parts.RowDefinitions.Add(new RowDefinition());
        string sheet = _sheet == "boss" && boss.Count == 0 ? "buffs" : _sheet;
        FrameworkElement head, body;
        if (buffs.Count == 0 && debuffs.Count == 0 && sheet != "boss")
        {
            head = TabHead(m, p, null, boss.Count > 0 ? Sheets() : null);
            body = Empty("spark", p.IsYou ? Loc("Fights.Buffs.EmptyYou") : Say("Fights.Buffs.Empty", ShownNames.Player(p.Name)), Loc(m.Extras is null ? "Fights.OnlyHits" : "Fights.Buffs.EmptyWhy"));
        }
        else
        {
            head = TabHead(m, p, null, Sheets());
            body = EffectSheet(m, p, sheet, sheet switch { "debuffs" => debuffs, "boss" => boss, _ => buffs });
        }

        parts.Children.Add(head);
        SetRow(body, 1);
        parts.Children.Add(body);
        return parts;

        Border Sheets()
        {
            var all = new List<(string Id, string Words, int Count)> { ("buffs", Loc("Fights.Buffs.Buffs"), buffs.Count), ("debuffs", Loc("Fights.Buffs.Debuffs"), debuffs.Count) };
            if (boss.Count > 0)
            {
                all.Add(("boss", Loc("Fights.Buffs.OnBoss"), boss.Count));
            }

            return Choice(all.Select(s => ((string?)null, $"{s.Words}  {s.Count}", s.Id == sheet, (Action)(() =>
            {
                (_sheet, _buffsAt) = (s.Id, 0);
                RenderTab(m);
            }))), 31, 13.5);
        }
    }

    private FrameworkElement EffectSheet(FightModel m, FightPlayer p, string sheet, List<EffectRow> effects)
    {
        bool boss = sheet == "boss";
        List<EffectRow> always = boss ? new() : effects.Where(e => e.Uptime >= 99).ToList(), timed = effects.Except(always).ToList();
        double lane = LaneWide;
        var axis = new FightAxis(m, p, lane);

        var rows = new StackPanel();
        foreach (EffectRow e in timed)
        {
            Grid line = LaneRow(EffectSign(e, 28, 6), e.Name, lane, EffectColumns, e.Skill);
            line.Height = EffectRowHigh;
            Put(line, Cell(Percent(e.Uptime), true), 5);
            Put(line, Cell(boss ? "" : e.Beside > 0 ? Percent(e.Beside) : "–", false), 7);
            Put(line, Cell(Num(e.Spans.Count), false), 9);
            var from = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(9, 0, 0, 0) };
            foreach (int giver in e.Givers.Select(g => OneOf(m, g)).Distinct().Take(4))
            {
                FrameworkElement face = Face(m, giver, 23);
                face.Margin = new Thickness(0, 0, 4, 0);
                from.Children.Add(face);
            }

            Put(line, from, 11);
            rows.Children.Add(line);
        }

        FrameworkElement field;
        if (timed.Count == 0)
        {
            TextBlock none = Text(Loc(always.Count > 0 ? "Fights.Buffs.OnlyAlways" : boss ? "Fights.Buffs.BossNothing" : sheet == "debuffs" ? "Fights.Buffs.NoDebuff" : "Fights.Buffs.NoBuff"), "Brush.TextMuted", 14);
            none.Margin = new Thickness(3, 18, 0, 0);
            field = none;
        }
        else
        {
            double high = EffectRowHigh * timed.Count;
            Color others = sheet == "debuffs" ? Bad : Color.FromRgb(0x7F, 0xA6, 0xBF);
            var lanes = new Drawn(lane, high, (dc, _) =>
            {
                axis.Ground(dc, high);
                for (int i = 0; i < timed.Count; i++)
                {
                    List<string> classes = timed[i].Givers.Select(g => m.Find(g)?.ClassName ?? "").Distinct().ToList();
                    Brush ink = Solid(classes.Count == 1 && classes[0].Length > 0 ? OfClass(classes[0]) : others);
                    foreach ((double a, double b) in timed[i].Spans)
                    {
                        double wide = Math.Max(1.6, axis.X(b - a) - 0.6), round = Math.Min(3.5, wide / 2);
                        dc.DrawRoundedRectangle(ink, null, new Rect(axis.X(a), EffectRowHigh * i + 9.5, wide, 15), round, round);
                    }
                }
            });
            SetZIndex(lanes, -1);
            field = new Grid { Children = { rows, Lay(lanes, LaneLeft) } };
        }

        var list = new QuietScroll(field, 10);
        list.ScrollToVerticalOffset(_buffsAt);
        list.ScrollChanged += (_, _) => _buffsAt = list.VerticalOffset;

        Grid names = LaneHead(Loc(sheet == "buffs" ? "Fights.Buffs.Buff" : "Fights.Buffs.Debuff"), axis, EffectColumns,
            new[] { Loc("Fights.Buffs.Uptime"), boss ? "" : Loc(sheet == "debuffs" ? "Fights.Buffs.Group" : p.IsYou ? "Fights.Buffs.FromYou" : "Fights.Buffs.Self"), Loc("Fights.Buffs.Times"), Loc("Fights.Buffs.By") });
        ((FrameworkElement)names.Children[^4]).ToolTip = Loc("Fights.Buffs.Uptime.Tip");
        ((FrameworkElement)names.Children[^3]).ToolTip = boss ? null : Loc(sheet == "debuffs" ? "Fights.Buffs.Group.Tip" : "Fights.Buffs.Self.Tip");
        ((FrameworkElement)names.Children[^1]).HorizontalAlignment = HorizontalAlignment.Left;
        ((FrameworkElement)names.Children[^1]).Margin = new Thickness(9, 0, 0, 0);

        var body = new Grid();
        foreach (double row in new[] { 0, FightAxis.High, -1, 0 })
        {
            body.RowDefinitions.Add(new RowDefinition { Height = row < 0 ? new GridLength(1, GridUnitType.Star) : row == 0 ? GridLength.Auto : new GridLength(row) });
        }

        foreach ((FrameworkElement? part, int row) in new[] { (GiverTiles(m, p, sheet, effects), 0), (names, 1), (list, 2), (always.Count > 0 ? AlwaysStrip(m, always) : null, 3) })
        {
            if (part is not null)
            {
                SetRow(part, row);
                body.Children.Add(part);
            }
        }

        return body;
    }

    /// <summary>Who gave the effects: a tile per player with the pictures of what came from them; for debuffs the monsters.</summary>
    private FrameworkElement? GiverTiles(FightModel m, FightPlayer p, string sheet, List<EffectRow> effects)
    {
        var from = new Dictionary<int, List<EffectRow>>();
        foreach (EffectRow e in effects.OrderBy(e => e.Uptime >= 99).ThenByDescending(e => e.Uptime))
        {
            foreach (int id in e.Givers.Select(g => OneOf(m, g)).Distinct())
            {
                (from.TryGetValue(id, out List<EffectRow>? list) ? list : from[id] = new List<EffectRow>()).Add(e);
            }
        }

        List<int> who = sheet == "debuffs" ? from.Keys.Where(id => m.Find(id) is null).OrderBy(id => id == 0).ThenByDescending(id => from[id].Count).Take(4).ToList()
            : m.Players.Count <= 6 ? m.Order.Select(q => q.Id).ToList() : from.Keys.Where(id => m.Find(id) is not null).OrderByDescending(id => id == m.You?.Id).ThenByDescending(id => from[id].Count).Take(6).ToList();
        if (who.Count == 0)
        {
            return null;
        }

        int columns = Math.Max(3, who.Count);
        double wide = (TabRoom - 8 * (columns - 1)) / columns;
        int places = Math.Max(2, (int)((wide - 20 - 44 + 4) / 25));
        Grid row = Columns(Enumerable.Range(0, columns).SelectMany(i => i == 0 ? new[] { -1.0 } : new[] { 8, -1.0 }).ToArray());
        for (int i = 0; i < who.Count; i++)
        {
            List<EffectRow> all = from.GetValueOrDefault(who[i]) ?? new(), seen = all.Where(e => sheet == "debuffs" || EffectPicture(e.SkillId) is not null).ToList();
            var pictures = new StackPanel { Orientation = Orientation.Horizontal, Height = 23, Margin = new Thickness(0, 2, 0, 0) };
            int shown = seen.Count <= places ? seen.Count : places - 1;
            foreach (EffectRow e in seen.Take(shown))
            {
                FrameworkElement sign = EffectSign(e, 21, 5);
                (sign.Margin, sign.ToolTip) = (new Thickness(0, 0, 4, 0), $"{e.Names}  {Percent(e.Uptime)}");
                pictures.Children.Add(sign);
            }

            if (seen.Count != shown || seen.Count == 0)
            {
                TextBlock rest = Text(seen.Count == 0 ? Loc("Fights.Buffs.Nothing") : $"+{seen.Count - shown}", "Brush.TextMuted", 12.5);
                rest.ToolTip = seen.Count == 0 ? null : string.Join("\n", seen.Skip(shown).Select(e => $"{e.Names}  {Percent(e.Uptime)}"));
                pictures.Children.Add(rest);
            }

            FightPlayer? giver = m.Find(who[i]);
            string name = who[i] == 0 ? Loc("Fights.Buffs.Other") : giver is { IsYou: true } ? Loc("Fights.Buffs.FromYou") : Say("Fights.Buffs.From", giver is null ? ShownNames.BossShort(m.Stay.Names[who[i]]) : ShownNames.Player(giver.Name));
            Grid line = Columns(34, 10, -1);
            Put(line, Face(m, who[i], 34), 0);
            Put(line, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new Fitted(Text(name, "Brush.Text", 14.5, true)), pictures } }, 2);
            var tile = new Border { Height = 62, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 0, 10, 0), Child = line };
            tile.SetResourceReference(Border.BackgroundProperty, "Brush.Tile");
            Put(row, tile, 2 * i);
        }

        row.Margin = new Thickness(0, 0, 0, 9);
        return row;
    }

    /// <summary>One id for everything of the same name: the game gives a boss and what it calls up ids of their own. 0: a source without a name.</summary>
    private static int OneOf(FightModel m, int id) =>
        m.Find(id) is not null ? id : m.Stay.Names.GetValueOrDefault(id) is { Length: > 0 } name ? m.Stay.Names.Where(n => m.Find(n.Key) is null && ShownNames.BossShort(n.Value) == ShownNames.BossShort(name)).Min(n => n.Key) : 0;

    /// <summary>A round picture of who gave an effect: the emblem of a player's class, the face of a boss, a skull for a monster.</summary>
    private static FrameworkElement Face(FightModel m, int id, double size)
    {
        FrameworkElement face;
        string name = m.Stay.Names.GetValueOrDefault(id) ?? "";
        if (m.Find(id) is { } player)
        {
            (face, name) = (Emblem(player.ClassName, size), ShownNames.Player(player.Name));
        }
        else if (name.Length > 0 && BossCut(name, size, size, 0.27) is { } cut)
        {
            face = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = cut, BorderThickness = new Thickness(1.5), BorderBrush = Solid(Bad) };
            RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
            name = ShownNames.Boss(name);
        }
        else
        {
            face = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Solid(Lost), Child = InkIcon("skull", size - 8, Bad, 2) };
            name = name.Length > 0 ? ShownNames.Boss(name) : Loc("Fights.Buffs.Other");
        }

        (face.ToolTip, face.VerticalAlignment) = (name, VerticalAlignment.Center);
        return face;
    }

    /// <summary>The picture of an effect; one the game has no picture for gets a sign that says what it does.</summary>
    private static FrameworkElement EffectSign(EffectRow e, double size, double radius)
    {
        FrameworkElement sign;
        if (EffectPicture(e.SkillId) is { } picture)
        {
            sign = PictureBox(picture, size, radius);
        }
        else
        {
            string english = $"{Aion2.Protocol.Aion2SkillNames.EffectNameOf(e.SkillId, e.Part, "en")} {Aion2.Protocol.Aion2SkillNames.DisplayOf(e.SkillId, "en")}";
            bool Says(params string[] words) => words.Any(w => english.Contains(w, StringComparison.OrdinalIgnoreCase));
            string icon = Says("stun", "knock", "stagger") ? "spark" : Says("poison", "bleed", "burn", "gas") ? "flame" : e.Helpful ? "shield" : "down";
            sign = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), Background = Solid(ThemeManager.Mix(Tone("Brush.Window"), e.Helpful ? Good : Bad, 0.2)), Child = InkIcon(icon, size * 0.62, e.Helpful ? Good : Bad, 1.9) };
        }

        (sign.ToolTip, sign.VerticalAlignment) = (e.Names, VerticalAlignment.Center);
        return sign;
    }

    /// <summary>What was on all the time needs no lane: its pictures in one strip at the bottom.</summary>
    private FrameworkElement AlwaysStrip(FightModel m, List<EffectRow> always)
    {
        var line = new Grid { Height = 56, Margin = new Thickness(-18, 6, -18, 0) };
        line.SetResourceReference(BackgroundProperty, "Brush.RowAlt");
        Border edge = RowLine();
        edge.VerticalAlignment = VerticalAlignment.Top;
        line.Children.Add(edge);
        Grid row = Columns(0, 18, 0, 6, -1);
        row.Margin = new Thickness(18, 0, 18, 0);
        Put(row, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(Loc("Fights.Buffs.Always"), "Brush.Text", 14, true), Text(Loc(m.IsRun ? "Fights.Buffs.Always.Run" : "Fights.Buffs.Always.Fight"), "Brush.TextSubtle", 12.5) } }, 0);
        var pictures = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        List<EffectRow> seen = always.Where(e => EffectPicture(e.SkillId) is not null).ToList();
        int places = (int)((TabRoom - 330) / 36);
        foreach (EffectRow e in seen.Take(places))
        {
            FrameworkElement sign = EffectSign(e, 28, 6);
            sign.Margin = new Thickness(0, 0, 8, 0);
            pictures.Children.Add(sign);
        }

        Put(row, pictures, 2);
        List<string> rest = seen.Skip(places).Concat(always.Except(seen)).Select(e => e.Name).ToList();
        if (rest.Count > 0)
        {
            TextBlock words = Text(string.Join(", ", rest), "Brush.TextMuted", 13);
            (words.TextTrimming, words.ToolTip, words.VerticalAlignment) = (TextTrimming.CharacterEllipsis, string.Join("\n", rest), VerticalAlignment.Center);
            Put(row, words, 4);
        }

        line.Children.Add(row);
        return line;
    }
}
