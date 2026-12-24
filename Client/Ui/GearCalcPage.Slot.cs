using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The view of one piece: what it is and what the best one would be, the craft chain, the lines of its soul binding against the guide, the stones.</summary>
public sealed partial class GearCalcPage
{
    private Grid SlotPage(Sheet v, SlotView s)
    {
        var page = new Grid();
        void Add(FrameworkElement card, bool fill = false)
        {
            page.RowDefinitions.Add(new RowDefinition { Height = fill ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            SetRow(card, page.Children.Count);
            card.Margin = new Thickness(0, page.Children.Count == 0 ? 0 : CardGap, 0, 0);
            page.Children.Add(card);
        }

        Add(PieceCard(v, s));
        Add(ChainCard(v, s));
        Add(BindingCard(v, s), true);
        Add(StonesCard(s));
        return page;
    }

    // ---------------------------------------------------------------- your piece and the best one

    private Border PieceCard(Sheet v, SlotView s)
    {
        bool small = RoomNow == Room.Small, wide = RoomNow == Room.Wide;
        double size = wide ? 84 : 58;
        Brush gold = Ink("Brush.Accent"), green = Ink("Brush.Heal");
        FrameworkElement Side(string caption, Brush tone, FrameworkElement icon, string name, string below, bool wraps = false)
        {
            Grid side = Columns(0, -1);
            Put(side, icon, 0);
            var words = new StackPanel { Margin = new Thickness(wide ? 18 : 15, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Words(caption, tone, 12.5));
            TextBlock title = HubLook.Text(name, "Brush.Text", wide ? 17 : 15, true);
            title.TextWrapping = TextWrapping.Wrap;
            title.LineHeight = wide ? 22 : 19;
            title.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            title.MaxHeight = title.LineHeight * 3;
            title.Margin = new Thickness(0, 1, 0, 2);
            title.ToolTip = name;
            words.Children.Add(title);
            TextBlock line = HubLook.Text(below, "Brush.TextSubtle", 13);
            line.TextWrapping = wraps ? TextWrapping.Wrap : TextWrapping.NoWrap;
            words.Children.Add(line);
            Put(side, words, 1);
            return side;
        }

        string About(int level, GearItem? item) => string.Format(Loc("GearCalc.LevelKind"), level, Loc("GearCalc.Kind." + (item?.Kind ?? "other")));
        FrameworkElement own;
        if (s.Piece is { } piece)
        {
            own = Side(Loc("GearCalc.YourPiece"), gold, LargeIcon(piece.ItemId, size, piece.Enchant), NameOf(piece.ItemId), About(s.Level, s.Own));
        }
        else
        {
            var empty = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(12), Background = Solid(Tone("Brush.Inset")), Child = HubLook.Icon("dots", 26, "Brush.IconDim", 2.2), VerticalAlignment = VerticalAlignment.Center };
            own = Side(Loc("GearCalc.YourPiece"), gold, empty, Loc("GearCalc.NotRead.Title"), Loc("GearCalc.NotRead.Text") + " " + Loc("GearCalc.NotRead.New"), true);
        }

        int rise = s.Best is null || s.Piece is null || s.Level == 0 ? 0 : s.Best.Level - s.Level;
        FrameworkElement best = s.Best is { } target
            ? Side(Loc("GearCalc.BestOption") + (small && rise > 0 ? $" · +{rise} {Loc("GearCalc.Levels")}" : ""), green, LargeIcon(s.BestId, size, 0), NameOf(s.BestId), About(target.Level, target))
            : HubLook.Text(Loc("GearCalc.NoBest"), "Brush.TextSubtle", 13);

        var content = new StackPanel();
        if (small)
        {
            best.Margin = new Thickness(0, 16, 0, 0);
            content.Children.Add(own);
            content.Children.Add(best);
        }
        else
        {
            Grid sides = Columns(-1, wide ? 100 : 78, -1);
            Put(sides, own, 0);
            Put(sides, Way(s, rise, green), 1);
            Put(sides, best, 2);
            content.Children.Add(sides);
        }

        // the notes under a line
        var notes = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        void Add(FrameworkElement note)
        {
            note.Margin = new Thickness(0, 3, 14, 3);
            notes.Children.Add(note);
        }

        FrameworkElement Noted(string name, string tier)
        {
            var pair = new StackPanel { Orientation = Orientation.Horizontal };
            TextBlock what = HubLook.Text(name, "Brush.TextSubtle", 13);
            what.Margin = new Thickness(0, 0, 7, 0);
            pair.Children.Add(what);
            pair.Children.Add(TierBadge(tier, 38, 27, 16));
            return pair;
        }

        if (s.Rating is { } rating)
        {
            Add(Noted(Loc("GearCalc.Item"), rating.ItemTier));
            if (rating.Total > 0)
            {
                Add(Noted(Loc("GearCalc.Rolls"), rating.RollTier));
                Add(Tag(string.Format(Loc("GearCalc.LinesInGuide"), rating.InGuide, rating.Total), rating.InGuide == rating.Total ? "Brush.Heal" : "Brush.Accent"));
                if (rating.WisdomUsed || rating.WisdomFree)
                {
                    Add(Tag(Loc(rating.WisdomUsed ? "GearCalc.Wisdom.Used" : "GearCalc.Wisdom.Free"), rating.WisdomUsed ? "Brush.Heal" : "Brush.Accent", rating.WisdomFree ? Loc("GearCalc.Wisdom.Hint") : null));
                }
            }
            else
            {
                Add(Tag(Loc("GearCalc.NoLinesRead"), "Brush.Accent"));
            }
        }

        TextBlock? has = s.Best is { } b ? HubLook.Text(string.Format(Loc(s.Jewelry ? "GearCalc.BestLines.Soul" : "GearCalc.BestLines.Mana"), b.Lines, b.Mana), "Brush.Text", 13) : null;
        if (has is not null && RoomNow != Room.Wide)
        {
            Add(has);
            has = null;
        }

        Grid foot = Columns(-1, 0);
        Put(foot, notes, 0);
        if (has is not null)
        {
            Put(foot, has, 1);
        }

        Color text = Tone("Brush.Text");
        content.Children.Add(new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Alpha(text, 0x18), Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(0, 9, 0, 0), Child = foot });

        Border card = HubLook.Card(content, new Thickness(20, 18, 20, 10));
        Color middle = Tone("Brush.Panel");
        card.Background = Fixed(new LinearGradientBrush(new GradientStopCollection { new(Deep("Brush.Accent"), 0), new(middle, 0.38), new(middle, 0.62), new(Deep("Brush.Heal"), 1) }, new Point(0, 0.35), new Point(1, 0.65)));
        return card;
    }

    /// <summary>Between the two pieces: how many item levels lie between them, or a check mark when the best one is worn.</summary>
    private static FrameworkElement Way(SlotView s, int rise, Brush green)
    {
        if (s.Reached)
        {
            return HubLook.Icon("check", 38, "Brush.Heal", 2.4);
        }

        var way = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        if (rise > 0)
        {
            TextBlock number = HubLook.Number("+" + rise.ToString(CultureInfo.CurrentCulture), 26);
            number.Foreground = green;
            number.HorizontalAlignment = HorizontalAlignment.Center;
            TextBlock levels = HubLook.Text(Loc("GearCalc.Levels"), "Brush.TextSubtle", 12.5);
            levels.HorizontalAlignment = HorizontalAlignment.Center;
            way.Children.Add(number);
            way.Children.Add(levels);
        }

        way.Children.Add(new Path { Data = Geometry.Parse("M1,6 H60 M54,1 L60,6 L54,11"), Stroke = green, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) });
        return way;
    }

    /// <summary>A short fact on a faint layer of its colour.</summary>
    private static Grid Tag(string text, string tone, string? tip = null)
    {
        TextBlock words = Words(text, Ink(tone), 12.5, true);
        words.Margin = new Thickness(12, 0, 12, 1);
        Grid tag = HubLook.OnTint(words, tone, 12, height: 24);
        tag.ToolTip = tip;
        return tag;
    }

    // ---------------------------------------------------------------- the craft chain

    private Border ChainCard(Sheet v, SlotView s)
    {
        // the chains of the weapons go by the kind of weapon, not by the slot
        GearClassDef cls = v.Data.Classes[v.Char.ClassKey];
        string key = s.Slot.Key == "weapon" ? cls.Weapons.FirstOrDefault("") : s.Slot.Key == "offhand" ? cls.Offhand.FirstOrDefault("") : s.Slot.Key;
        var card = new StackPanel();
        if (v.Data.Chains.GetValueOrDefault(v.Char.Race)?.GetValueOrDefault(key) is not { Count: > 0 } steps)
        {
            card.Children.Add(HubLook.Heading(Loc("GearCalc.Chain")));
            TextBlock none = Note(Loc("GearCalc.NoChain"));
            none.Margin = new Thickness(0, 6, 0, 0);
            card.Children.Add(none);
            return HubLook.Card(card, new Thickness(16, 12, 16, 12));
        }

        // a normal piece and its splendent version after it stand together under the name of the set
        var sets = new List<List<GearChainStep>>();
        foreach (GearChainStep step in steps)
        {
            if (step.Shiny && sets.LastOrDefault() is [{ Shiny: false } plain] && step.Level - plain.Level <= 8)
            {
                sets[^1].Add(step);
            }
            else
            {
                sets.Add(new List<GearChainStep> { step });
            }
        }

        List<string> names = sets.Select(set => NameOf(set[0].Id)).ToList();
        (int front, int back) = CommonWords(names);
        string first = names[0];
        card.Children.Add(HubLook.Heading(Loc("GearCalc.Chain"), front + back > 0 ? first[..front] + "…" + first[^back..] : null));

        bool wide = RoomNow == Room.Wide, inChain = s.Piece is { } worn && steps.Any(x => x.Ids.Contains(worn.ItemId));
        var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        for (int i = 0; i < sets.Count; i++)
        {
            List<GearChainStep> set = sets[i];
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = set.Count == 1 && wide ? new GridLength(132) : new GridLength(set.Count == 1 ? 0.6 : 1, GridUnitType.Star) });
            var nodes = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            foreach (GearChainStep step in set)
            {
                bool here = s.Piece is not null && step.Ids.Contains(s.Piece.ItemId), last = ReferenceEquals(step, steps[^1]);
                nodes.Children.Add(ChainNode(step, here, last, !here && !last && step.Level <= s.Level));
            }

            var column = new StackPanel();
            column.Children.Add(nodes);
            if (RoomNow != Room.Small)
            {
                Border line = HubLook.RowLine();
                line.Margin = new Thickness(6, 3, 6, 4);
                TextBlock label = HubLook.Text(front + back < names[i].Length ? names[i][front..^back] : names[i], "Brush.TextSubtle", 12);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                label.Margin = new Thickness(4, 0, 4, 0);
                label.ToolTip = names[i];
                column.Children.Add(line);
                column.Children.Add(label);
            }

            Put(row, column, i);
        }

        card.Children.Add(row);

        TextBlock note = Note("");
        note.Margin = new Thickness(0, 8, 0, 0);
        if (s.Piece is not null && s.Level > 0 && !inChain)
        {
            note.Inlines.Add(new Run(string.Format(Loc("GearCalc.OffChain"), s.Level) + " ") { FontWeight = FontWeights.SemiBold, Foreground = Solid(Tone("Brush.TextSubtle")) });
        }

        if (v.Data.Craft.TryGetValue(key, out GearCraftInfo? craft))
        {
            note.Inlines.Add(new Run(string.Format(Loc("GearCalc.CraftStart"), Loc("Craft.Cat." + craft.Category), craft.FirstMastery) + " "));
        }

        note.Inlines.Add(new Run(Loc("GearCalc.CraftNote")));
        card.Children.Add(note);
        return HubLook.Card(card, new Thickness(16, 12, 16, 12));
    }

    private FrameworkElement ChainNode(GearChainStep step, bool here, bool last, bool past)
    {
        double size = RoomNow == Room.Small ? 30 : 40;
        string? tone = last ? "Brush.Heal" : here ? "Brush.Accent" : null;
        FrameworkElement icon = ItemIcon(step.Id, size, 8, 1, tone is null ? null : Tone(tone));
        if (tone is not null)
        {
            icon = OnGlow(icon, Tone(tone), 8, 14, 0.45);
        }

        icon.HorizontalAlignment = HorizontalAlignment.Center;
        TextBlock level = HubLook.Number((step.Shiny ? "★ " : "") + step.Level.ToString(CultureInfo.CurrentCulture), size < 40 ? 12 : 14, "Brush.TextSubtle");
        level.HorizontalAlignment = HorizontalAlignment.Center;
        level.Margin = new Thickness(0, 5, 0, 0);
        TextBlock mark = HubLook.Text(here ? Loc("GearCalc.YouAreHere") : last ? Loc("GearCalc.BestOption") : "", "Brush.Text", 11);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        mark.MinHeight = 15;
        mark.Margin = new Thickness(-9, 0, -9, 0); // may be wider than the picture above it
        mark.Visibility = RoomNow == Room.Small ? Visibility.Collapsed : Visibility.Visible; // the colour of the ring says it there
        if (tone is not null)
        {
            level.Foreground = mark.Foreground = Ink(tone);
        }

        var node = new StackPanel { Opacity = past ? 0.45 : 1, Background = Brushes.Transparent, ToolTip = NameOf(step.Id) };
        node.Children.Add(icon);
        node.Children.Add(level);
        node.Children.Add(mark);
        return node;
    }

    /// <summary>How many letters all the names share at the front and at the back, in whole words ("Großschwert des |Weisen Drachenkönigs", "|Wise| Dragon Lord Greatsword"): only the rest tells the sets apart.</summary>
    private static (int Front, int Back) CommonWords(IReadOnlyList<string> names)
    {
        string first = names[0];
        int least = names.Min(n => n.Length), front = 0, back = 0;
        if (names.Distinct().Count() < 2)
        {
            return (0, 0);
        }

        while (front < least && names.All(n => n[front] == first[front]))
        {
            front++;
        }

        front = front == 0 ? 0 : first.LastIndexOf(' ', front - 1) + 1;
        while (back < least - front && names.All(n => n[^(back + 1)] == first[^(back + 1)]))
        {
            back++;
        }

        int cut = first.IndexOfAny(new[] { ' ', 'の' }, first.Length - back); // Japanese has no spaces: "真龍王|のグレートソード"
        return (front, cut < 0 ? 0 : first.Length - cut);
    }

    // ---------------------------------------------------------------- the soul binding

    /// <summary>A line the piece has or one it lacks. <paramref name="Place"/>: 1 for the guide's Must, from 2 its Prio, 0 when the guide does not want it. <paramref name="Skill"/>: the number of the skill whose level it raises.</summary>
    private sealed record Wish(string Key, int Place, string Name, double Worth, string Range, string Chance, int Skill, GearLine? Own);

    /// <summary>What fits into the table of the lines: everything, without the bars, or only the most important columns.</summary>
    private enum TableShape { Short, Plain, Full }

    private sealed record TableWidths(double State, double Place, double Roll, double Worth, double Range, double Chance)
    {
        public Grid Row() => Columns(State, Place, -1, Roll, Worth, Range, Chance);

        public double Fixed => State + Place + Roll + Worth + Range + Chance;
    }

    private TableShape ShapeNow => Table().Shape;

    /// <summary>The words of a reached limit fit behind every stat that has one (41: the flag, the mark of the Philosopher's Stone and the margin). If not, the flags stand alone and the words beside the title.</summary>
    private bool CapWords => _sheet?.Data is { } data && _width - 32 - Table().Widths.Fixed
        >= data.Stats.Keys.Where(t => data.CapsOf(t).Length > 0).Max(t => Wide(data.StatName(t, UiLanguage), 13, true)) + Wide(" " + Loc("GearCalc.AtCap"), 11.5) + 41;

    private (TableShape Shape, TableWidths Widths) Table()
    {
        double inner = _width - 32;
        double place = Math.Max(66, Math.Max(Wide(Loc("GearCalc.Must"), 12, true) + 24, Math.Max(Wide(Loc("GearCalc.NoGuide"), 12), Wide(string.Format(Loc("GearCalc.PrioN"), 6), 12)) + 8));
        double chance = Math.Max(48, Wide(Loc("GearCalc.Col.Chance"), 12, true) + 4);
        double state = Math.Max(74, Math.Max(Wide(Loc("GearCalc.Has"), 12.5, true), Wide(Loc("GearCalc.Missing"), 12.5, true)) + 28);
        double worth = Math.Max(84, Wide(Loc("GearCalc.Col.Worth"), 12, true) + 10), roll = 158, range = 116;
        var full = new TableWidths(state, place, roll, worth, range, chance);
        if (inner - (state + place + roll + worth + range + chance) >= 150)
        {
            return (TableShape.Full, full);
        }

        return inner - (state + place + 80 + range + chance) >= 130
            ? (TableShape.Plain, new TableWidths(state, place, 80, 0.01, range, chance))
            : (TableShape.Short, new TableWidths(22, place, Math.Max(68, Wide(Loc("GearCalc.Col.Roll").Split(" · ")[0], 12, true) + 8), 0.01, 0.01, chance));
    }

    private Border BindingCard(Sheet v, SlotView s)
    {
        // first what belongs on the piece, a line for every place it has, in the guide's order: when all of them are there, it is finished
        List<Wish> wishes = Wishes(v, s);
        IReadOnlyList<string> belongs = v.Plan.Belongs(s.Slot.Key, s.Index, (s.Own ?? s.Best)?.Lines ?? 0, s.Rating?.Lines ?? Array.Empty<GearLine>());
        List<Wish> first = wishes.Where(w => belongs.Contains(w.Key)).ToList(), rest = wishes.Except(first).ToList();
        bool read = wishes.Any(w => w.Own is not null); // of a piece whose lines are not known nothing is "missing"
        GearPlanStep? next = v.Plan.Steps.FirstOrDefault(x => x.Piece.Index == s.Index);
        (TableShape shape, TableWidths widths) = Table();

        var top = new StackPanel();
        Grid head = Columns(-1, 0);
        Put(head, HubLook.Heading(Loc("GearCalc.Binding")), 0);
        var legend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (wishes.Any(w => w.Own is { Wisdom: true }))
        {
            legend.Children.Add(WisdomMark());
            legend.Children.Add(HubLook.Text(Loc("GearCalc.Wisdom.Line"), "Brush.TextMuted", 12));
        }

        if (!CapWords && wishes.FirstOrDefault(w => AtCap(v, w.Key)) is { } full)
        {
            TextBlock limit = HubLook.Text("", "Brush.TextMuted", 12);
            MarkCap(limit, v, full.Key);
            legend.Children.Add(limit);
        }

        top.Children.Add(head);
        if (RoomNow == Room.Small)
        {
            legend.Margin = new Thickness(legend.Children.Count > 1 ? 0 : -7, 5, 0, 0); // no room beside the title, and a flag alone starts right under it
            top.Children.Add(legend);
        }
        else
        {
            Put(head, legend, 1);
        }

        FrameworkElement? advice = Advice(v, s, next, first.FirstOrDefault(w => w.Own is null));
        if (advice is not null)
        {
            var box = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 7, 12, 8), Margin = new Thickness(0, 8, 0, 0), Background = Solid(Tone("Brush.Inset")), Child = advice };
            top.Children.Add(box);
        }

        // the names of the columns
        Grid names = widths.Row();
        names.Margin = new Thickness(0, 9, 0, 2);
        string roll = Loc("GearCalc.Col.Roll");
        string[] heads =
        {
            "", Loc("GearCalc.Col.Guide"), Loc("GearCalc.Col.Stat"), shape == TableShape.Full ? roll : roll.Split(" · ")[0], shape == TableShape.Full ? Loc("GearCalc.Col.Worth") : "",
            shape == TableShape.Short || s.Best is null ? "" : string.Format(Loc("GearCalc.Col.RangeAt"), s.Best.Level), Loc("GearCalc.Col.Chance"),
        };
        for (int i = 0; i < heads.Length; i++)
        {
            Put(names, HubLook.Text(heads[i], "Brush.TextMuted", 12, true), i);
        }

        top.Children.Add(names);

        void Block(string? title, string tone, IEnumerable<Wish> lines)
        {
            if (title is not null)
            {
                TextBlock words = Words(title, Ink(tone), 13, true);
                words.Margin = new Thickness(0, 5, 0, 4);
                top.Children.Add(words);
            }

            foreach (Wish w in lines)
            {
                top.Children.Add(WishRow(v, w, shape, widths, read && first.Contains(w), w.Own is not null ? ReferenceEquals(w.Own, next?.Line) ? "Brush.Danger" : null : next is not null && next.Target.Token == w.Key ? "Brush.Heal" : null));
            }
        }

        Block(s.Piece is not null && advice is null && !read ? Loc("GearCalc.NoLinesRead") : null, "Brush.Accent", first);
        foreach (IGrouping<bool, Wish> others in rest.GroupBy(w => w.Own is null).OrderBy(g => g.Key))
        {
            Block(Loc(others.Key ? "GearCalc.MoreOptions" : "GearCalc.AlsoOn"), "Brush.TextSubtle", others);
        }

        // at the bottom of the card: what else can come
        var bottom = new StackPanel { Margin = new Thickness(0, 9, 0, 0) };
        if (wishes.Any(w => w.Chance.EndsWith('*')))
        {
            bottom.Children.Add(Note(Loc("GearCalc.PassiveNote")));
        }

        var placed = wishes.Select(w => w.Key).ToHashSet();
        if (s.Best?.Pool.Where(p => !placed.Contains(p.Token)).OrderByDescending(p => p.Weight).ToList() is { Count: > 0 } further)
        {
            TextBlock title = HubLook.Text(Loc("GearCalc.OtherLines"), "Brush.TextMuted", 12);
            title.Margin = new Thickness(0, bottom.Children.Count > 0 ? 7 : 0, 0, 3);
            title.HorizontalAlignment = HorizontalAlignment.Left;
            bottom.Children.Add(title);
            var wrap = new WrapPanel();
            foreach (GearPoolEntry e in further)
            {
                TextBlock other = Sentence(v.Data.StatName(e.Token, UiLanguage) + "  {0}", 12, "Brush.TextSubtle", (ChanceText(e.Weight, s.Best.TotalWeight), Solid(Tone("Brush.Text"))));
                other.Margin = new Thickness(0, 0, 16, 3);
                wrap.Children.Add(other);
            }

            bottom.Children.Add(wrap);
        }

        var content = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        content.Children.Add(top);
        content.Children.Add(bottom);
        return HubLook.Card(content, new Thickness(16, 12, 16, 9));
    }

    /// <summary>The lines the piece has and the ones the guide wants that it lacks, both with the most important first.</summary>
    private static List<Wish> Wishes(Sheet v, SlotView s)
    {
        GearCalcData data = v.Data;
        GearPrio prio = data.Prios.GetValueOrDefault(s.Slot.Key) ?? new GearPrio();
        GearClassDef cls = data.Classes[v.Char.ClassKey];
        IReadOnlyList<GearLine> lines = s.Rating?.Lines ?? Array.Empty<GearLine>();
        double all = s.Best?.TotalWeight ?? 0, passives = cls.Passives.Sum(p => p[1]);
        GearPoolEntry? InPool(string token) => s.Best?.Pool.Where(p => p.Token == token).Select(p => (GearPoolEntry?)p).FirstOrDefault();
        string SkillChance(int skill) => prio.Passives && cls.Passives.FirstOrDefault(p => p[0] == skill) is { } passive ? ChanceText(passive[1], passives) + "*" : "–"; // only its share among the skills is known

        var have = new List<Wish>();
        foreach (GearLine line in lines)
        {
            // the role of a line: "must", "p2", "p3", … by the guide's list, "pass1", … one of the class's best passives, "skill" a skill level where the guide wants them, "" not wanted
            int place = line.Role is "must" or "skill" ? 1 : line.Role.StartsWith("pass", StringComparison.Ordinal) ? prio.List.Count + 1 + int.Parse(line.Role[4..], CultureInfo.InvariantCulture)
                : line.Role.Length > 1 ? int.Parse(line.Role[1..], CultureInfo.InvariantCulture) : 0;
            string key = GearWeights.KeyOf(line);
            GearPoolEntry? entry = InPool(line.Token);
            have.Add(new Wish(key, place, line.Label, v.Plan.Weights.Of(s.Slot.Key, key),
                entry is { } e ? RangeText(data, e) : place > 1 ? Loc("GearCalc.Level1") : "–", entry is { } e2 ? ChanceText(e2.Weight, all) : place > 1 ? SkillChance(line.StatId) : "–", line.Kind == GearLineKind.Skill ? line.StatId : 0, line));
        }

        var lack = new List<Wish>();
        int skills = lines.Count(l => l.Kind == GearLineKind.Skill);
        void Lack(string key, int place, string name, string range, string chance, int skill = 0)
        {
            if (lack.All(w => w.Key != key))
            {
                lack.Add(new Wish(key, place, name, v.Plan.Weights.Of(s.Slot.Key, key), range, chance, skill, null));
            }
        }

        foreach ((string[] group, int i) in prio.List.Prepend(prio.Must).Select((g, i) => (g, i)))
        {
            foreach (string token in group.Where(t => lines.All(l => l.Token != t)))
            {
                if (GearWeights.IsSkillLevels(token))
                {
                    // the guide wants levels of skills and does not say which: every skill line of the piece fulfils one of these wishes
                    if (skills-- <= 0)
                    {
                        Lack(token, i + 1, string.Format(Loc("GearCalc.SkillLevel"), token["SkillsLevel".Length..]), Loc("GearCalc.Level1"), "–");
                    }
                }
                else if (InPool(token) is { } entry)
                {
                    Lack(token, i + 1, data.StatName(token, UiLanguage), RangeText(data, entry), ChanceText(entry.Weight, all));
                }
            }
        }

        if (prio.Passives)
        {
            for (int i = 0; i < cls.Best.Length; i++)
            {
                int skill = cls.Best[i];
                if (lines.All(l => l.Kind != GearLineKind.Skill || l.StatId != skill))
                {
                    Lack(GearWeights.SkillKey(skill), prio.List.Count + 2 + i, Aion2SkillNames.Display(Aion2SkillNames.NameOf(skill)), Loc("GearCalc.Level1"), SkillChance(skill), skill);
                }
            }
        }

        return have.Concat(lack).OrderBy(w => w.Place == 0).ThenBy(w => w.Place).ThenByDescending(w => w.Worth).ToList();
    }

    /// <summary>One sentence about the piece: the next change, or why there is none.</summary>
    private static FrameworkElement? Advice(Sheet v, SlotView s, GearPlanStep? next, Wish? missing)
    {
        Brush green = Ink("Brush.Heal"), red = Ink("Brush.Danger");
        if (next is not null)
        {
            Grid row = Columns(-1, 0);
            Put(row, Sentence(Loc("GearCalc.Swap"), 13.5, "Brush.Text", (next.Line.Label, red), (v.Data.StatName(next.Target.Token, UiLanguage), green)), 0);
            TextBlock goal = Sentence(Loc("GearCalc.GoalChange"), 13, "Brush.TextSubtle", (Percent(next.From), Solid(Tone("Brush.TextSubtle"))), (Percent(next.To), green));
            goal.Margin = new Thickness(14, 0, 0, 0);
            Put(row, goal, 1);
            return row;
        }

        TextBlock Say(string text, string tone)
        {
            TextBlock line = tone == "Brush.Text" ? HubLook.Text(text, tone, 13.5) : Words(text, Ink(tone), 13.5);
            line.TextWrapping = TextWrapping.Wrap;
            return line;
        }

        if (s.Piece is null || s.Own is null)
        {
            return null; // nothing is known about the piece
        }

        if (GearPlan.IsQuestBracelet(s.Slot.Key, s.Own))
        {
            return Say(Loc("GearCalc.Tip.Quest"), "Brush.Text");
        }

        if (s.Goal is null)
        {
            return s.Rating is { Total: 0 } ? Say(Loc("GearCalc.Unbound"), "Brush.Accent") : null;
        }

        if (s.Level < v.Data.FromLevel)
        {
            return Say(string.Format(Loc("GearCalc.Swap.Low"), v.Data.FromLevel), "Brush.Accent");
        }

        return missing is not null
            ? Say(string.Format(Loc("GearCalc.Swap.Unknown"), missing.Name), "Brush.Text")
            : Say(Loc("GearCalc.Swap.None"), "Brush.Heal");
    }

    private Grid WishRow(Sheet v, Wish w, TableShape shape, TableWidths widths, bool belongs, string? mark)
    {
        Grid row = widths.Row();
        row.Height = 25;
        if (mark is not null)
        {
            Color tone = Tone(mark);
            row.Background = Fixed(new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb(0x30, tone.R, tone.G, tone.B), 0), new(Color.FromArgb(0, tone.R, tone.G, tone.B), 0.8) }, 0));
        }

        Border line = HubLook.RowLine();
        SetColumnSpan(line, 7);
        row.Children.Add(line);

        // does the piece have it: a tick or a cross only for what belongs there
        if (belongs || w.Own is not null)
        {
            string tone = !belongs ? "Brush.TextMuted" : w.Own is null ? "Brush.Danger" : "Brush.Heal", says = Loc(w.Own is null ? "GearCalc.Missing" : "GearCalc.Has");
            var state = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, ToolTip = says };
            if (belongs)
            {
                state.Children.Add(HubLook.Icon(w.Own is null ? "close" : "check", 14, tone, 3));
            }

            if (shape != TableShape.Short)
            {
                TextBlock word = Words(says, Ink(tone), 12.5, belongs);
                word.Margin = new Thickness(belongs ? 4 : 18, 0, 0, 1);
                state.Children.Add(word);
            }

            Put(row, state, 0);
        }

        // its place in the guide
        if (w.Place == 1)
        {
            TextBlock must = HubLook.Text(Loc("GearCalc.Must"), "Brush.OnAccent", 12, true);
            must.Margin = new Thickness(0, 0, 0, 1);
            Put(row, new Border { CornerRadius = new CornerRadius(9.5), Height = 19, Padding = new Thickness(9, 0, 9, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Background = Solid(Tone("Brush.Accent")), Child = must }, 1);
        }
        else
        {
            Put(row, w.Place > 0 ? HubLook.Text(string.Format(Loc("GearCalc.PrioN"), w.Place), "Brush.TextSubtle", 12) : HubLook.Text(Loc("GearCalc.NoGuide"), "Brush.TextMuted", 12), 1);
        }

        // the stat
        var name = new DockPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        if (w.Skill > 0)
        {
            RoundedBox icon = SkillPicture(w.Skill, 20, 5);
            icon.Margin = new Thickness(0, 1, 8, 0);
            name.Children.Add(icon);
        }

        if (w.Own is { Wisdom: true })
        {
            name.Children.Add(WisdomMark());
        }

        TextBlock label = HubLook.Text(w.Name, "Brush.Text", 13, true);
        label.ToolTip = w.Name;
        MarkCap(label, v, w.Key, CapWords);
        name.Children.Add(label);
        Put(row, name, 2);

        // the roll of the own line and how good it is
        if (w.Own is not { } own)
        {
            Put(row, HubLook.Text("–", "Brush.TextMuted", 13), 3);
        }
        else if (own.Quality is { } quality)
        {
            string tone = GoalTone(quality, 40);
            if (shape == TableShape.Full)
            {
                Grid roll = Columns(54, 44, -1);
                Put(roll, HubLook.Text(own.Value, "Brush.Text", 13, true), 0);
                Grid bar = HubLook.Bar(Math.Max(quality, 3) / 100, tone, 6);
                bar.VerticalAlignment = VerticalAlignment.Center;
                Put(roll, bar, 1);
                TextBlock percent = Words(Percent(quality), Ink(tone), 12);
                percent.Margin = new Thickness(9, 0, 0, 0);
                Put(roll, percent, 2);
                Put(row, roll, 3);
            }
            else
            {
                TextBlock value = Words(own.Value, Ink(tone), 13, true);
                value.ToolTip = Percent(quality);
                Put(row, value, 3);
            }
        }
        else
        {
            Put(row, HubLook.Text(own.Value, "Brush.Text", 13, true), 3);
        }

        if (shape == TableShape.Full)
        {
            Put(row, BarAndNumber(w.Worth, 48), 4);
        }

        if (shape != TableShape.Short)
        {
            Put(row, HubLook.Text(w.Range, "Brush.TextSubtle", 13), 5);
        }

        Put(row, HubLook.Text(w.Chance, "Brush.TextSubtle", 13), 6);
        return row;
    }

    /// <summary>Marks the line of the Philosopher's Stone in the purple the game writes it in.</summary>
    internal static Border WisdomMark() => new()
    {
        Width = 7, Height = 7, CornerRadius = new CornerRadius(3.5), Margin = new Thickness(1, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center, Background = Solid(ThemeManager.Readable(TierColors["S"])), ToolTip = Loc("GearCalc.Wisdom.Line"),
    };

    // ---------------------------------------------------------------- the stones

    private Border StonesCard(SlotView s)
    {
        var row = new WrapPanel();
        TextBlock title = HubLook.Text(Loc(s.Jewelry ? "GearCalc.Stones.Soul" : "GearCalc.Stones.Mana"), "Brush.Text", 13.5, true);
        title.Margin = new Thickness(0, 0, 15, 2);
        row.Children.Add(title);
        foreach (Aion2Stone stone in (s.Piece?.Stones ?? Array.Empty<Aion2Stone>()).Where(x => x.StatId > 0))
        {
            Grid gem = Gem(stone, 13);
            gem.Margin = new Thickness(0, 0, 15, 2);
            gem.ToolTip = Loc("Profile.Grade." + stone.Tier);
            row.Children.Add(gem);
        }

        if (row.Children.Count == 1)
        {
            row.Children.Add(HubLook.Text(Loc("GearCalc.Stones.None"), "Brush.TextMuted", 13));
        }

        var card = new StackPanel();
        card.Children.Add(row);
        card.Children.Add(Note(Loc("GearCalc.SuccessionNote")));
        return HubLook.Card(card, new Thickness(16, 11, 16, 11));
    }

    /// <summary>A stone: a gem in the colour of its grade (white, green, blue, gold) and the stat it gives. An empty place is only the outline of one.</summary>
    internal static Grid Gem(Aion2Stone stone, double size)
    {
        bool empty = stone.StatId <= 0;
        Color tone = empty ? Tone("Brush.TextMuted") : stone.Tier switch { <= 1 => Color.FromRgb(0xDC, 0xDF, 0xE0), 2 => Tone("Brush.Heal"), 3 => Color.FromRgb(0x68, 0xA6, 0xD3), _ => TierColors["S+"] };
        Color ink = ThemeManager.Readable(tone);
        Grid gem = Columns(20, -1);
        gem.Background = Brushes.Transparent;
        Put(gem, new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Margin = new Thickness(2, 1, 9, 0), Background = empty ? null : Solid(tone), BorderBrush = Solid(ink), BorderThickness = new Thickness(empty || ink != tone ? 1 : 0), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(45), VerticalAlignment = VerticalAlignment.Center }, 0);
        Put(gem, new Fitted(Words(empty ? Loc("Profile.Item.Empty") : GearCalcData.Load()?.NameOf(stone.StatId, UiLanguage) ?? "", Solid(ink), size)), 1);
        return gem;
    }
}
