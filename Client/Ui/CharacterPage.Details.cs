using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The pages behind the tiles of the profile: all stats, the equipment piece by piece, the Daevanion boards, species knowledge and the arcana.</summary>
public sealed partial class CharacterPage
{
    // ---------------------------------------------------------------- all stats

    private sealed record SheetRow(Dictionary<string, string> Names, string Fmt, int Id, int Mult, int Div, List<(int Id, double Weight)>? Sum, bool Ceil = false);

    private sealed record SheetGroup(string Id, List<SheetRow> Rows);

    private static List<SheetGroup>? _sheet;
    private bool _statsRelevantOnly = Environment.GetEnvironmentVariable("AIONDPS_STATS_ALL") is null; // the picture mode can ask for the full list

    /// <summary>The layout of the game's own stat window (assets/aion2/stats/stat_sheet.json, made by Tools/aion2-dat/build_stat_sheet.py).</summary>
    private static List<SheetGroup> Sheet()
    {
        if (_sheet is not null)
        {
            return _sheet;
        }

        var groups = new List<SheetGroup>();
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(AssetStore.Path("aion2", "stats", "stat_sheet.json")));
            foreach (System.Text.Json.JsonElement g in doc.RootElement.GetProperty("groups").EnumerateArray())
            {
                var rows = new List<SheetRow>();
                foreach (System.Text.Json.JsonElement r in g.GetProperty("rows").EnumerateArray())
                {
                    var names = r.GetProperty("names").EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetString() ?? "");
                    List<(int, double)>? sum = r.TryGetProperty("sum", out var sumElement)
                        ? sumElement.EnumerateArray().Select(e => (e[0].GetInt32(), e[1].GetDouble())).ToList()
                        : null;
                    rows.Add(new SheetRow(names, r.GetProperty("fmt").GetString() ?? "n", r.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
                        r.TryGetProperty("mult", out var mult) && mult.ValueKind == System.Text.Json.JsonValueKind.Number ? mult.GetInt32() : 0,
                        r.TryGetProperty("div", out var div) ? div.GetInt32() : 1, sum, r.TryGetProperty("ceil", out var ceil) && ceil.GetBoolean()));
                }

                groups.Add(new SheetGroup(g.GetProperty("id").GetString() ?? "", rows));
            }
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // no stat sheet: the card stays empty
        }

        return _sheet = groups;
    }

    /// <summary>A row's number: the frame's value, or the parts put together the way the game does (checked against the stat window of Aahz on 13 November 2026), without the unit.</summary>
    private static double SheetValue(SheetRow row, IReadOnlyDictionary<int, int> stats)
    {
        double V(int id) => stats.GetValueOrDefault(id);
        double value = row.Sum is null ? V(row.Id) : row.Sum.Sum(t => t.Weight * V(t.Id));
        if (row.Mult != 0)
        {
            value *= 1 + V(row.Mult) / 10000.0;
            value = row.Fmt == "n" ? (row.Ceil ? Math.Ceiling(value - 1e-9) : Math.Floor(value)) : value; // the game rounds HP and MP up and the others down (checked on one character)
        }

        return value / row.Div;
    }

    /// <summary>One of the totals on top of the stat window by its English name ("Accuracy"), as the game shows it; null when the values were never read.</summary>
    internal static double? StatTotal(string englishName, IReadOnlyDictionary<int, int>? stats) =>
        stats is { Count: > 0 } && Sheet().FirstOrDefault(g => g.Id == "total")?.Rows.FirstOrDefault(r => r.Names.GetValueOrDefault("en") == englishName) is { } row
            ? Math.Round(SheetValue(row, stats), MidpointRounding.AwayFromZero)
            : null;

    private static string SheetText(SheetRow row, double value) => row.Fmt == "p" ? OneDigit(value / 100.0) : Whole(Math.Round(value, MidpointRounding.AwayFromZero));

    private static string SheetName(SheetRow row) => row.Names.GetValueOrDefault(UiLanguage) ?? row.Names.GetValueOrDefault("en") ?? "?";

    /// <summary>A value of the stat window by its English name: its name in the language of the tool and the number as the game shows it.</summary>
    private static (string Name, string Value) StatOf(string englishName, IReadOnlyDictionary<int, int> stats) =>
        Sheet().SelectMany(g => g.Rows).FirstOrDefault(r => r.Names.GetValueOrDefault("en") == englishName) is { } row ? (SheetName(row), SheetText(row, SheetValue(row, stats))) : (englishName, "–");

    /// <summary>The ring, with where a value comes from in its tooltip, and the stat window of the game in full.</summary>
    private FrameworkElement StatsPage(Shown v)
    {
        var relevant = new CheckBox { Content = Loc("Character.StatRelevant"), IsChecked = _statsRelevantOnly, VerticalAlignment = VerticalAlignment.Center };
        relevant.SetResourceReference(Control.ForegroundProperty, "Brush.TextSubtle");
        relevant.Click += (_, _) =>
        {
            _statsRelevantOnly = relevant.IsChecked == true;
            Render();
        };
        Grid head = PageHead(Loc("Character.StatSheet"), v.Stats is { Count: > 0 } ? relevant : null);
        var cards = new List<FrameworkElement>();
        if (v.Attributes is { } values)
        {
            var ring = new StackPanel();
            ring.Children.Add(BuildRing(values, node => AttributeSources(v, node.Id, values.GetValueOrDefault(node.Id)), null));
            TextBlock caption = Wrapped(Loc("Profile.Ring.Title"), "Brush.TextSubtle", 12);
            caption.TextAlignment = TextAlignment.Center;
            caption.Margin = new Thickness(0, 6, 0, 0);
            ring.Children.Add(caption);
            cards.Add(Card(ring, new Thickness(14, 12, 14, 12)));
        }

        foreach (SheetGroup group in v.Stats is { Count: > 0 } ? Sheet() : new())
        {
            var list = new StackPanel();
            foreach (SheetRow row in group.Rows)
            {
                double value = SheetValue(row, v.Stats!);
                if (value != 0 || !_statsRelevantOnly)
                {
                    list.Children.Add(StatLine(SheetName(row), SheetText(row, value), false));
                }
            }

            if (list.Children.Count > 0)
            {
                cards.Add(Section(group.Id == "total" ? Loc("Hub.Overview") : Loc("Character.Stat." + group.Id), null, null, list, new Thickness(16, 10, 16, 10), 4));
            }
        }

        return cards.Count == 0 ? Below(-1, head, Message(Loc("Profile.Unknown"))) : Below(-1, head, new FlowColumns(CardGap, RoomNow switch { Room.Small => 360, _ => 468 }, cards));
    }

    /// <summary>Where an attribute's number comes from, as far as the stream shows it: the rolled bonuses of the worn items (one line each), and the rest (base value of the level, points, titles, Daevanion ...), which the game does not send apart.</summary>
    private static string AttributeSources(Shown v, int statId, int total)
    {
        var lines = v.Gear.Concat(v.Arcana).Select(g => (Item: g, Gives: CharacterProfile.Gives(g.Item, statId))).Where(x => x.Gives != 0).OrderByDescending(x => x.Gives)
            .Select(x => $"{x.Gives:+0;-0}  {ItemName(x.Item)}").ToList();
        int rest = total - v.Gear.Concat(v.Arcana).Sum(g => CharacterProfile.Gives(g.Item, statId));
        if (rest != 0 || lines.Count == 0)
        {
            lines.Add($"{rest:+0;-0;0}  {Loc("Character.Source.Rest")}");
        }

        lines.Add($"= {total}");
        return string.Join("\n", lines);
    }

    // ---------------------------------------------------------------- the equipment

    private static string ItemName(GearRow g) => Aion2ItemNames.NameOf(g.Item.ItemId, UiLanguage) ?? g.Info?.Name ?? $"#{g.Item.ItemId}";

    /// <summary>The plain enchant of a piece: +15 for the gold ones (Unique), +20 for the Epic ones (grade 5 and above).</summary>
    private static int PlainCap(int grade) => grade >= 5 ? 20 : 15;

    /// <summary>The 1..5 Zenit ("Amplify") stages above the plain cap of the piece's grade; anything else is the plain level.</summary>
    private static int ZenithStage(GearRow g) => PlainCap(g.Info?.Grade ?? 0) is var cap && g.Item.Enchant > cap && g.Item.Enchant <= cap + 5 ? g.Item.Enchant - cap : 0;

    /// <summary>The bonus the game shows behind the item level, " (+42)": what the entry carries as the shown level minus the piece's own level; empty when it was not read.</summary>
    private static string LevelText(GearRow g) => g.Info is not { ItemLevel: > 0 } info ? "" : Say("PetFarm.Level", info.ItemLevel) + (g.Item.ItemLevel > info.ItemLevel ? $" (+{g.Item.ItemLevel - info.ItemLevel})" : "");

    /// <summary>What a piece is: item level, grade, tier.</summary>
    private static string ItemKind(GearRow g) =>
        string.Join(" · ", new[] { LevelText(g), g.Info is { Grade: >= 1 and <= 7 } i ? Loc("Profile.Grade." + i.Grade) : "", g.Info is { Tier: > 0 } t ? Say("Profile.Item.Tier", t.Tier) : "" }.Where(x => x.Length > 0));

    private static string StatValueText(long value, bool percent) => (value > 0 ? "+" : "") + (percent ? OneDigit(value / 100.0) : Whole(value));

    /// <summary>The lines of a piece with their names, values and, where the client's data has the range, how good the roll is.</summary>
    private static IReadOnlyList<GearLine> LinesOf(Aion2EquippedItem item) =>
        GearCalcData.Load() is { } data && GearScoring.Rate(data, "", "", item.ItemId, item.Stats, item.SkillBonuses, UiLanguage) is { } rating ? rating.Lines : Array.Empty<GearLine>();

    /// <summary>What a piece carries: the lines of its soul binding with the quality of the roll, its skill levels, its stones and the god stone.</summary>
    private static StackPanel ItemLines(GearRow g)
    {
        var list = new StackPanel();
        foreach (GearLine line in LinesOf(g.Item))
        {
            bool skill = line.Kind == GearLineKind.Skill;
            Grid row = Columns(-1, 0, 0);
            row.Margin = new Thickness(0, 2, 0, 0);
            Put(row, skill ? SkillWords(line.StatId, 18, "Brush.TextSubtle") : Text(line.Label, "Brush.TextSubtle", 12.5), 0);
            TextBlock value = Text(skill ? Say("PetFarm.Level", line.Value) : line.Value, "Brush.Text", 12.5, true);
            value.Margin = new Thickness(14, 0, 0, 0);
            Put(row, value, 1);
            if (line.Quality is { } quality)
            {
                TextBlock roll = Text(OneDigit(Math.Round(quality)), "Brush.Text", 12);
                roll.Foreground = Ink(GoalTone(quality, 40));
                roll.Width = 46;
                roll.TextAlignment = TextAlignment.Right;
                Put(row, roll, 2);
            }

            list.Children.Add(row);
        }

        var stones = new StackPanel { Margin = new Thickness(0, list.Children.Count > 0 ? 7 : 0, 0, 0) };
        foreach (Grid stone in StonesOf(g.Item).Append(GodStone(g.Item)).OfType<Grid>())
        {
            stones.Children.Add(stone);
        }

        list.Children.Add(stones);
        return list;
    }

    private static IEnumerable<Grid> StonesOf(Aion2EquippedItem item) => (item.Stones ?? Array.Empty<Aion2Stone>()).Select(stone => GearCalcPage.Gem(stone, 12.5));

    /// <summary>The god stone of a weapon.</summary>
    private static Grid? GodStone(Aion2EquippedItem item)
    {
        if (item.GodstoneId <= 0)
        {
            return null;
        }

        Grid god = Columns(20, -1);
        Put(god, new Ellipse { Width = 10, Height = 10, Fill = Ink("Brush.Accent"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1, 1, 0, 0) }, 0);
        Put(god, Text(Aion2ItemNames.NameOf(item.GodstoneId, UiLanguage) ?? $"{Loc("Profile.Item.Godstone")} #{item.GodstoneId}", "Brush.Text", 12.5), 1);
        return god;
    }

    /// <summary>A skill with its small picture in a line of text.</summary>
    private static Grid SkillWords(int skillId, double size, string brush)
    {
        Grid words = Columns(size + 7, -1);
        RoundedBox icon = SkillPicture(skillId, size, 5);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        Put(words, icon, 0);
        string name = Aion2SkillNames.DisplayOf(skillId);
        Put(words, new Fitted(Text(name, brush, 12.5)) { ToolTip = name }, 1);
        return words;
    }

    /// <summary>The tooltip of a worn piece: name with enchant, what it is, and all it carries.</summary>
    private static StackPanel ItemTooltip(GearRow g, bool opens = false)
    {
        var tip = new StackPanel { MaxWidth = 340, MinWidth = 220 };
        TextBlock name = Wrapped(ItemName(g) + (g.Item.Enchant > 0 ? $" +{g.Item.Enchant}" : ""), "Brush.Text", 13.5);
        name.FontWeight = FontWeights.SemiBold;
        tip.Children.Add(name);
        tip.Children.Add(Wrapped(ItemKind(g) + (ZenithStage(g) is > 0 and int stage ? " · " + Say("Profile.Item.Zenith", stage) : ""), "Brush.TextSubtle", 12.5));
        StackPanel lines = ItemLines(g);
        if (lines.Children.Count > 0)
        {
            lines.Margin = new Thickness(0, 5, 0, 0);
            tip.Children.Add(lines);
        }

        if (opens)
        {
            TextBlock click = Wrapped(Loc("Profile.Gear.Click"), "Brush.TextMuted", 12);
            click.Margin = new Thickness(0, 8, 0, 0);
            tip.Children.Add(click);
        }

        return tip;
    }

    /// <summary>Every worn piece in a row: on the left as in the list of the gear calculator, behind it all it carries, the lines the guide wants first and those it would swap in red. A click opens the
    /// piece in the gear calculator, which says what to do about it.</summary>
    private FrameworkElement EquipmentPage(Shown v)
    {
        if (v.Gear.Count == 0)
        {
            return Below(-1, PageHead(Loc("Profile.Gear")), Message(Loc("Profile.Unknown")));
        }

        const double left = 372, right = 310;
        bool small = RoomNow == Room.Small, extra = false;
        Action<string?>? open = _openGearCalc is null || v.Remote || v.Plan is null ? null : key => _openGearCalc(v.Name, key);
        Grid Table() => small ? Columns(-1) : Columns(left, 16, -1, 12, right);
        var list = new StackPanel();
        List<GearRow> bare = v.Gear.Where(g => v.Guide?.Slots.Any(s => s.Index == g.Item.SlotIndex) != true && g.Item is { Stats: not { Count: > 0 }, SkillBonuses: not { Count: > 0 }, Stones: not { Count: > 0 } }).ToList();
        foreach ((string title, int[] slots) in LeftSlots.Concat(RightSlots).Append(("", v.Gear.Select(g => g.Item.SlotIndex).Where(slot => !SlotKinds.ContainsKey(slot)).ToArray()))) // last a slot of a later patch
        {
            bool first = true;
            foreach (GearRow g in slots.Select(slot => v.Gear.FirstOrDefault(g => g.Item.SlotIndex == slot)).OfType<GearRow>().Except(bare))
            {
                if (first)
                {
                    Grid head = Columns(-1, 38, 46), wrap = Table();
                    head.Margin = new Thickness(8, 5, 6, 2);
                    Put(head, Text(title.Length > 0 ? Loc(title) : "", "Brush.TextMuted", 12.5, true), 0);
                    if (list.Children.Count == 0)
                    {
                        if (v.Plan is not null)
                        {
                            GearCalcPage.PutHeads(head);
                        }

                        foreach ((string words, int column) in small ? Array.Empty<(string, int)>() : new[] { ("GearCalc.Binding", 2), ("GearCalc.Col.Stones", 4) })
                        {
                            Put(wrap, Text(Loc(words), "Brush.TextMuted", 12.5, true), column);
                        }
                    }

                    Put(wrap, head, 0);
                    list.Children.Add(wrap);
                    first = false;
                }

                GearCalcPage.SlotView? slot = v.Guide?.Slots.FirstOrDefault(s => s.Index == g.Item.SlotIndex);
                IReadOnlyList<GearLine> lines = slot?.Rating?.Lines ?? LinesOf(g.Item);
                extra |= lines.Any(l => l.Wisdom);
                List<GearLine> swaps = v.Plan?.Steps.Where(s => s.Piece.Index == g.Item.SlotIndex).Select(s => s.Line).ToList() ?? new();
                double Worth(GearLine line) => slot is null ? 0 : v.Plan!.Weights.Of(slot.Slot.Key, GearWeights.KeyOf(line));

                FrameworkElement piece = GearCalcPage.PieceRow(g.Item.ItemId, g.Item.Enchant, new[] { new Run(ItemKind(g)) }, slot?.Rating?.ItemTier, slot?.Goal?.Now,
                    slot is null ? null : Loc(slot.Own is { } own && GearPlan.IsQuestBracelet(slot.Slot.Key, own) ? "GearCalc.Tip.Quest" : "GearCalc.NoLinesRead"));
                UniformGrid carries = Cells(RoomNow == Room.Medium || _width < 900 ? 2 : 3, lines.OrderBy(swaps.Contains).ThenByDescending(Worth).Select(l => LineCell(l, swaps.Contains(l))));
                var stones = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { small ? Cells(3, StonesOf(g.Item)) : InTwo(StonesOf(g.Item).ToList(), right) } };
                if (GodStone(g.Item) is { } god)
                {
                    stones.Children.Add(Cells(1, new[] { god }));
                }

                Grid row = Table();
                if (small)
                {
                    row = Below(-1, piece, carries, stones);
                    carries.Margin = stones.Margin = new Thickness(46, 3, 0, 0);
                }
                else
                {
                    Put(row, piece, 0);
                    Put(row, carries, 2);
                    Put(row, stones, 4);
                }

                list.Children.Add(RowLine());
                Action? click = open is null || slot is null ? null : () => open(slot.Key);
                list.Children.Add(Clickable(row, ItemName(g), click, 38, Brushes.Transparent, ItemTooltip(g, click is not null)));
            }
        }

        // belt, amulet and runes carry nothing: side by side
        if (bare.Count > 0)
        {
            TextBlock title = Text(string.Join(" · ", bare.Select(g => SlotName(g.Info?.Slot ?? SlotKinds.GetValueOrDefault(g.Item.SlotIndex), v.ClassName)).Distinct()), "Brush.TextMuted", 12.5, true);
            title.Margin = new Thickness(8, 5, 6, 2);
            list.Children.Add(title);
            list.Children.Add(RowLine());
            var row = new UniformGrid { Columns = small ? 2 : 4 };
            foreach (GearRow g in bare)
            {
                row.Children.Add(Clickable(GearCalcPage.PieceRow(g.Item.ItemId, g.Item.Enchant, new[] { new Run(ItemKind(g)) }, null, null, null), ItemName(g), null, 38, Brushes.Transparent, ItemTooltip(g)));
            }

            list.Children.Add(row);
        }

        // on top the way to the plan, as in the gear calculator, and beside it what the marks and the notes mean
        if (v.Guide is { } guide)
        {
            var marks = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            void Mark(FrameworkElement mark, string words)
            {
                TextBlock text = Text(words, "Brush.TextMuted", 12);
                text.Margin = new Thickness(5, 0, 16, 0);
                marks.Children.Add(mark);
                marks.Children.Add(text);
            }

            Mark(Icon("check", 13, "Brush.Heal", 3), Loc("Profile.Gear.Wanted"));
            Mark(Icon("close", 12, "Brush.Danger", 3), Loc("Profile.Gear.Weak"));
            if (extra)
            {
                Mark(GearCalcPage.WisdomMark(), Loc("GearCalc.Wisdom.Line"));
            }

            var legend = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, ToolTip = Say("GearCalc.Source", guide.Data.GuideDate), Children = { marks, GearCalcPage.TierNotes() } };
            FrameworkElement? plan = open is null ? null : Clickable(GearCalcPage.PlanEntry(guide.Plan), Loc("GearCalc.Plan.Title"), () => open(null), 42, Alpha(Tone("Brush.Heal"), 0x14));
            if (small || plan is null)
            {
                legend.Margin = new Thickness(6, plan is null ? 2 : 8, 0, 2);
                list.Children.Insert(0, legend);
                if (plan is not null)
                {
                    list.Children.Insert(0, plan);
                }
            }
            else
            {
                Grid top = Columns(left + 5, 16, -1);
                Put(top, plan, 0);
                Put(top, legend, 2);
                list.Children.Insert(0, top);
            }
        }

        return Below(-1, PageHead(Loc("Profile.Gear")), Card(list, new Thickness(8)));
    }

    private static UniformGrid Cells(int columns, IEnumerable<FrameworkElement> cells)
    {
        var grid = new UniformGrid { Columns = columns, VerticalAlignment = VerticalAlignment.Center };
        foreach (FrameworkElement cell in cells)
        {
            cell.Height = 17;
            cell.Margin = new Thickness(0, 0, 11, 0);
            grid.Children.Add(cell);
        }

        return grid;
    }

    /// <summary>The stones of a piece in two columns; a long name on the left takes its room from the one beside it. While that one would lose its end, the longest name moves to a line of its own.</summary>
    internal static Grid InTwo(List<Grid> stones, double room)
    {
        const double Left = 144, Fixed = 20 + 11; // the gem and the gap behind the name keep their size
        double Longest(int column) => stones.Where((_, i) => i % 2 == column).Select(stone => stone.DesiredSize.Width).DefaultIfEmpty().Max();
        foreach (Grid stone in stones)
        {
            stone.Margin = new Thickness(0, 0, 11, 0);
            stone.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }

        Grid grid = Columns(0, -1);
        grid.ColumnDefinitions[0].MinWidth = Left;
        void Line(Grid stone, int column, bool alone = false)
        {
            if (column == 0)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(17) });
            }

            SetRow(stone, grid.RowDefinitions.Count - 1);
            SetColumnSpan(stone, alone ? 2 : 1);
            Put(grid, stone, column);
        }

        while (Math.Max(Left, Longest(0)) + Fixed + (Longest(1) - Fixed) * Fitted.Least > room)
        {
            Grid longest = stones.MaxBy(stone => stone.DesiredSize.Width)!;
            stones.Remove(longest);
            Line(longest, 0, alone: true);
        }

        for (int i = 0; i < stones.Count; i++)
        {
            Line(stones[i], i % 2);
        }

        return grid;
    }

    /// <summary>A line of the soul binding: a tick when the guide wants it, red with a cross when it is one of those to swap.</summary>
    private static Grid LineCell(GearLine line, bool swap)
    {
        Grid cell = Columns(18, 0, -1, 0);
        if (swap || line.InGuide)
        {
            System.Windows.Shapes.Path mark = Icon(swap ? "close" : "check", swap ? 11 : 12, swap ? "Brush.Danger" : "Brush.Heal", 3);
            mark.HorizontalAlignment = HorizontalAlignment.Left;
            Put(cell, mark, 0);
        }

        var signs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (line.Wisdom)
        {
            signs.Children.Add(GearCalcPage.WisdomMark());
        }

        if (line.Kind == GearLineKind.Skill)
        {
            RoundedBox icon = SkillPicture(line.StatId, 17, 4);
            icon.Margin = new Thickness(0, 0, 6, 0);
            signs.Children.Add(icon);
        }

        Put(cell, signs, 1);
        TextBlock name = Text(line.Label, "Brush.TextSubtle", 12.5), value = Text(line.Value, "Brush.Text", 12.5, true);
        value.Margin = new Thickness(6, 0, 0, 0);
        if (swap)
        {
            name.Foreground = value.Foreground = Ink("Brush.Danger");
        }

        Put(cell, new Fitted(name), 2);
        Put(cell, value, 3);
        return cell;
    }

    /// <summary>A row of a list that lights up under the pointer and can be clicked; without <paramref name="click"/> it is only a row.</summary>
    private static FrameworkElement Clickable(UIElement content, string name, Action? click, double height, Brush rest, object? tip = null)
    {
        var frame = new Border { MinHeight = height, CornerRadius = new CornerRadius(8), Padding = new Thickness(5, 1, 7, 1), Background = rest, Child = content, ToolTip = tip };
        if (click is null)
        {
            return frame;
        }

        var button = new PlainButton(frame, name, click);
        button.MouseEnter += (_, _) => frame.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        button.MouseLeave += (_, _) => frame.Background = rest;
        return button;
    }

    // ---------------------------------------------------------------- the Daevanion boards

    /// <summary>The board that is shown.</summary>
    private int _board;

    private FrameworkElement BoardsPage(Shown v)
    {
        Grid head = PageHead(Loc("Profile.Daevanion"));
        if (v.Boards.Count == 0)
        {
            return Below(-1, head, Message(Loc(HasNoBoards(v) ? "Profile.Boards.None" : "Profile.Unknown")));
        }

        _board = Math.Clamp(_board, 0, v.Boards.Count - 1);
        Aion2DaevanionBoard board = v.Boards[_board];
        Aion2DaevanionCatalog.BoardSummary sum = Aion2DaevanionCatalog.Summarize(board.BoardId, board.NodeIds);
        FrameworkElement map = BoardMap(board, v.ClassName);
        map.HorizontalAlignment = HorizontalAlignment.Center;
        map.VerticalAlignment = VerticalAlignment.Top;

        var skills = new StackPanel();
        foreach ((int skill, int levels) in sum.SkillBonuses.OrderByDescending(s => s.Value).ThenBy(s => Aion2SkillNames.DisplayOf(s.Key), StringComparer.CurrentCultureIgnoreCase))
        {
            skills.Children.Add(NameAndLevels(skill, levels));
        }

        var stats = new StackPanel();
        foreach ((string token, int value) in sum.Stats.OrderBy(s => NodeStat(s.Key), StringComparer.CurrentCultureIgnoreCase))
        {
            stats.Children.Add(StatLine(NodeStat(token), StatValueText(value, CharacterProfile.IsPercent(token)), false));
        }

        var lists = new List<FrameworkElement>();
        void List(string title, StackPanel rows)
        {
            if (rows.Children.Count > 0)
            {
                lists.Add(Section(Loc(title), null, null, rows, new Thickness(16, 12, 16, 12)));
            }
        }

        List("Profile.Boards.Skills", skills);
        List("Profile.Boards.Stats", stats);
        FrameworkElement chooser = Card(BoardRow(v, _board), new Thickness(16, 10, 16, 8)), mapCard = Card(map, new Thickness(16, 14, 16, 14));
        if (RoomNow == Room.Small)
        {
            return Below(-1, new[] { head, chooser, mapCard }.Concat(lists).ToArray());
        }

        Grid two = Columns(0, CardGap, -1);
        Put(two, mapCard, 0);
        mapCard.VerticalAlignment = VerticalAlignment.Top;
        Put(two, Below(-1, lists.ToArray()), 2);
        return Below(-1, head, chooser, two);
    }

    /// <summary>A skill with its picture and the levels it gets.</summary>
    private static Grid NameAndLevels(int skillId, int levels)
    {
        Grid line = Columns(-1, 0);
        line.Height = 30;
        Border above = RowLine();
        SetColumnSpan(above, 2);
        line.Children.Add(above);
        Put(line, SkillWords(skillId, 22, "Brush.TextSubtle"), 0);
        TextBlock number = Text(Say("PetFarm.Level", "+" + levels), "Brush.Text", 12.5, true);
        number.Margin = new Thickness(10, 0, 0, 0);
        Put(line, number, 1);
        return line;
    }

    /// <summary>The name of a stat of a node; the game's names of a few end with a plus or minus sign that stands for the number behind it.</summary>
    private static string NodeStat(string token) => Aion2AttributeTable.Text("stat." + token, UiLanguage).TrimEnd(' ', '+', '−', '-');

    /// <summary>One board as the game draws it: every node with the game's tile by rarity, the dark one while it is not set, and the start tile of the class.</summary>
    private static FrameworkElement BoardMap(Aion2DaevanionBoard board, string className)
    {
        const double Cell = 38;
        IReadOnlyList<Aion2DaevanionNode> nodes = Aion2DaevanionCatalog.NodesOfBoard(board.BoardId);
        int r0 = nodes.Select(n => n.Row).DefaultIfEmpty().Min(), r1 = nodes.Select(n => n.Row).DefaultIfEmpty().Max(), c0 = nodes.Select(n => n.Col).DefaultIfEmpty().Min(), c1 = nodes.Select(n => n.Col).DefaultIfEmpty().Max();
        var set = board.NodeIds.ToHashSet();
        var map = new Canvas { Width = (c1 - c0 + 1) * Cell, Height = (r1 - r0 + 1) * Cell };
        foreach (Aion2DaevanionNode node in nodes)
        {
            bool on = node.Type == "Start" || set.Contains(node.Id);
            string art = node.Type == "Start" ? Aion2Artwork.BoardStartTile(className) : node.Grade.ToLowerInvariant() switch { "rare" => "rare", "legend" => "legend", "unique" => "unique", _ => "common" } + (on ? "" : "-off");
            FrameworkElement tile = OverlayPictures.Load(Aion2Artwork.BoardTilePath(art)) is { } image
                ? new Image { Source = image, Stretch = Stretch.Uniform }
                : new Border { CornerRadius = new CornerRadius(4), Background = Solid(Tone(on ? "Brush.Accent" : "Brush.Control")) };
            tile.Width = tile.Height = Cell - 4;
            string gives = node.Type switch
            {
                "Start" => Loc("Profile.Node.Start"),
                "SkillLevel" => $"{(int.TryParse(node.Key, out int skillId) ? Aion2SkillNames.DisplayOf(skillId) : node.Key)} {Say("PetFarm.Level", "+" + node.Value)}",
                _ => $"{NodeStat(node.Key)} {StatValueText(node.Value, CharacterProfile.IsPercent(node.Key))}",
            };
            tile.ToolTip = on ? gives : $"{gives} ({Loc("Profile.Node.Off")})";
            Canvas.SetLeft(tile, (node.Col - c0) * Cell + 2);
            Canvas.SetTop(tile, (node.Row - r0) * Cell + 2);
            map.Children.Add(tile);
        }

        // the game's tiles are made for a dark ground
        Color window = Tone("Brush.Window");
        return new Border { Padding = new Thickness(10), CornerRadius = new CornerRadius(10), Background = Solid(ThemeManager.IsDark(window) ? ThemeManager.Mix(window, Colors.Black, 0.3) : Color.FromRgb(0x17, 0x22, 0x2C)), Child = map };
    }

    // ---------------------------------------------------------------- species knowledge

    private static readonly Dictionary<string, string> PetGlyphs = new()
    {
        ["cognia"] = "M30,40 l6,-10 8,6 8,-6 6,10 -6,14 H36 z",
        ["fera"] = "M44,28 l14,26 H30 z",
        ["natura"] = "M32,44 a12,12 0 1 0 24,0 a12,12 0 1 0 -24,0 z",
        ["varia"] = "M44,28 a16,16 0 1 0 0,32 a12,12 0 1 1 0,-24 z",
        ["specia"] = "M44,26 l6,14 14,4 -14,4 -6,14 -6,-14 -14,-4 14,-4 z",
    };

    /// <summary>The symbol in the middle of a species' circle.</summary>
    internal static string? SpeciesGlyph(int speciesId) => PetGlyphs.GetValueOrDefault(Aion2Artwork.SpeciesKey(speciesId));

    /// <summary>The circle of a species as the game shows it: a disc with the species' glyph and one dot per effect place in the colour of its quality (dark while there is none). The right side of the ring stays open.</summary>
    private static Viewbox SpeciesCircle(int speciesId, IReadOnlyList<int> kinds)
    {
        var canvas = new Canvas { Width = 88, Height = 88 };
        var disc = new Ellipse { Width = 84, Height = 84, Fill = Solid(Tone("Brush.Control")), Stroke = Solid(Tone("Brush.Border")), StrokeThickness = 1 };
        Canvas.SetLeft(disc, 2);
        Canvas.SetTop(disc, 2);
        canvas.Children.Add(disc);
        if (SpeciesGlyph(speciesId) is { } glyph)
        {
            canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(glyph), Fill = Solid(Tone("Brush.TextMuted")) });
        }

        for (int i = 0; i < Math.Max(9, kinds.Count); i++)
        {
            int kind = kinds.ElementAtOrDefault(i);
            double angle = (double)i / 12 * Math.PI * 2 - Math.PI / 2 - 0.4;
            var dot = new Ellipse { Width = 8.4, Height = 8.4, Fill = Solid(kind is >= 1 and <= 5 ? QualityColor(kind) : Tone("Brush.Border")) };
            Canvas.SetLeft(dot, 44 - 34 * Math.Cos(angle) - 4.2);
            Canvas.SetTop(dot, 44 + 34 * Math.Sin(angle) - 4.2);
            canvas.Children.Add(dot);
        }

        return new Viewbox { Width = 96, Height = 96, Child = canvas };
    }

    private FrameworkElement SpeciesPage(Shown v)
    {
        // what the colours say, from the weakest to the best
        Grid head = PageHead(Loc("Hub.Species"), Enumerable.Range(1, 5).Select(kind =>
        {
            Grid quality = Columns(17, 0);
            quality.Margin = new Thickness(0, 0, 16, 0);
            Put(quality, QualityMark(kind), 0);
            Put(quality, Text(Loc("Profile.Grade." + kind), "Brush.TextMuted", 12.5), 1);
            return (FrameworkElement)quality;
        }).ToArray());
        if (v.Species.Count == 0)
        {
            return Below(-1, head, Message(Loc("Profile.Unknown")));
        }

        List<FrameworkElement> cards = v.Species.OrderBy(s => s.SpeciesId).Select(k =>
        {
            var body = new StackPanel();
            Aion2Pet? pet = v.Pets.FirstOrDefault(p => p.SpeciesId == k.SpeciesId);
            Viewbox circle = SpeciesCircle(k.SpeciesId, pet?.Kinds ?? Places(k).Select(e => e.Kind).ToList());
            circle.HorizontalAlignment = HorizontalAlignment.Center;
            circle.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(circle);
            Grid title = Columns(-1, 0);
            Put(title, Text(Aion2Artwork.SpeciesName(k.SpeciesId, UiLanguage), "Brush.Text", 15, true), 0);
            Put(title, Text(Say("PetFarm.Level", k.Level), "Brush.Text", 13.5, true), 1);
            body.Children.Add(title);
            bool full = k.Level >= TopSpeciesLevel;
            TextBlock progress = Text(full ? Loc("Checklist.AllDone") : $"{Loc("WeekPoints.Col.Progress")}{Marks.Colon}{Whole(k.Progress)}", full ? "Brush.Heal" : "Brush.TextMuted", 12.5);
            progress.Margin = new Thickness(0, 1, 0, 8);
            body.Children.Add(progress);
            foreach (Aion2SpeciesEffect e in Places(k))
            {
                (string name, bool percent) = Aion2Artwork.SpeciesStat(e.StatId, UiLanguage);
                Grid line = Columns(18, -1, 0);
                line.Height = 27;
                Border above = RowLine();
                SetColumnSpan(above, 3);
                line.Children.Add(above);
                Put(line, QualityMark(e.Kind), 0);
                name = name.TrimEnd(' ', '+');
                Put(line, new Fitted(Text(name, "Brush.TextSubtle", 12.5)) { ToolTip = name }, 1);
                TextBlock value = Text(StatValueText(e.Value, percent), "Brush.Text", 12.5, true);
                value.Margin = new Thickness(8, 0, 0, 0);
                Put(line, value, 2);
                body.Children.Add(line);
            }

            return (FrameworkElement)Card(body, new Thickness(16, 14, 16, 10));
        }).ToList();

        return Below(-1, head, new FlowColumns(CardGap, RoomNow switch { Room.Wide => 270, Room.Medium => 238, _ => 240 }, cards));
    }

    // ---------------------------------------------------------------- the arcana

    /// <summary>The set effect, the Lord values and every piece as the game's window shows it, with the sum of all their skill levels.</summary>
    private FrameworkElement ArcanaPage(Shown v)
    {
        Grid head = PageHead(Loc("Hub.Arcana"));
        if (v.Arcana.Count == 0)
        {
            return Below(-1, head, Message(Loc(v.Gear.Count == 0 ? "Profile.Unknown" : "Profile.Arcana.None")));
        }

        List<FrameworkElement> sets = v.Arcana.GroupBy(a => Aion2ArcanaCatalog.SetOf(a.Item.ItemId)).Select(g => (Set: Aion2ArcanaCatalog.SetFor(g.First().Item.ItemId), Count: g.Count())).Where(x => x.Set is not null).OrderByDescending(x => x.Count).Select(x =>
        {
            var effects = new StackPanel();
            foreach (Aion2ArcanaSetEffect effect in x.Set!.Effects)
            {
                effects.Children.Add(SetEffect(effect, x.Count >= effect.Pieces, 12.5, true));
            }

            return (FrameworkElement)Section(Say("Profile.Arcana.Set", Aion2ArcanaCatalog.Pick(x.Set.Name, UiLanguage), x.Count, ArcanaPlaces), null, null, effects, new Thickness(16, 12, 16, 12), 4);
        }).ToList();

        bool small = RoomNow == Room.Small;
        var lords = new UniformGrid { Columns = small ? 3 : 2, Margin = new Thickness(0, 0, -14, 0), VerticalAlignment = VerticalAlignment.Top };
        foreach (IGrouping<int, Aion2GodStat> lord in v.Arcana.SelectMany(a => a.Item.Arcana?.Gods ?? Enumerable.Empty<Aion2GodStat>()).GroupBy(g => g.Id))
        {
            if (LordLine(lord.Key, Whole(lord.Sum(g => g.Value)), false) is { } line)
            {
                line.Margin = new Thickness(0, 0, 14, 0);
                lords.Children.Add(line);
            }
        }

        var sum = new StackPanel();
        foreach ((int skill, int levels) in v.FromArcana.OrderByDescending(s => s.Value).ThenBy(s => Aion2SkillNames.DisplayOf(s.Key), StringComparer.CurrentCultureIgnoreCase))
        {
            sum.Children.Add(NameAndLevels(skill, levels));
        }

        // three pieces side by side under their sets, the sums of all in a column beside them; a small window has two, and the sums over the whole width
        bool aside = !small && lords.Children.Count + sum.Children.Count > 0;
        int across = small ? 2 : 3;
        Grid page = Beside(Enumerable.Repeat(1.0, aside ? across + 1 : across).ToArray());
        void Set(FrameworkElement card, int row, int column, int columns, int rows = 1)
        {
            card.Margin = new Thickness(0, row == 0 ? 0 : CardGap, 0, 0);
            SetRow(card, row);
            SetRowSpan(card, rows);
            SetColumn(card, column * 2);
            SetColumnSpan(card, columns * 2 - 1);
            page.Children.Add(card);
        }

        int top = 0;
        foreach (FrameworkElement[] some in sets.Chunk(across))
        {
            Set(Beside(some.Select(_ => 1.0).ToArray(), some), top++, 0, across);
        }

        if (lords.Children.Count > 0)
        {
            Border card = Section(Loc("Character.AttrLords"), null, null, lords, new Thickness(16, 12, 16, 8));
            Set(card, aside ? 0 : top, aside ? across : 0, aside ? 1 : across, aside ? Math.Max(1, top) : 1);
            top = aside ? Math.Max(1, top) : top + 1;
        }

        int rows = (v.Arcana.Count + across - 1) / across;
        for (int i = 0; i < v.Arcana.Count; i++)
        {
            Set(ArcanumCard(v, v.Arcana[i]), top + i / across, i % across, 1);
        }

        if (sum.Children.Count > 0)
        {
            Border card = Section(Loc("Arcana.SkillSum"), null, null, sum, new Thickness(16, 12, 16, 12));
            Set(card, aside ? top : top + rows, aside ? across : 0, aside ? 1 : across, aside ? rows : 1);
        }

        for (int row = 0; row <= top + rows; row++)
        {
            // the rows of the pieces are equally high
            page.RowDefinitions.Add(new RowDefinition { Height = row >= top && row < top + rows ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        }

        return Below(-1, head, page);
    }

    /// <summary>A Lord value: its symbol, its name and how much; null for a value that is none of a Lord.</summary>
    private static Grid? LordLine(int statId, string value, bool withLord)
    {
        if (Aion2AttributeTable.Nodes.FirstOrDefault(n => n.Id == statId && n.Lord) is not { } node)
        {
            return null;
        }

        string attribute = Loc("Character.Attr." + node.Key), lord = $" ({Loc("Character.Lord." + node.Key)})";
        Grid line = Columns(29, -1, 0);
        line.Height = 30;
        line.ToolTip = attribute + lord;
        line.Background = Brushes.Transparent;
        Border above = RowLine();
        SetColumnSpan(above, 3);
        line.Children.Add(above);
        Put(line, new Grid { Width = 22, Height = 22, HorizontalAlignment = HorizontalAlignment.Left, Children = { RingIcon(node, 22, Solid(Tone("Brush.TextSubtle"))) } }, 0);
        TextBlock words = Text("", "Brush.Text", 13, true);
        words.Inlines.Add(new Run(attribute));
        if (withLord)
        {
            words.Inlines.Add(new Run(lord) { FontWeight = FontWeights.Normal, Foreground = Solid(Tone("Brush.TextMuted")) });
        }

        Put(line, new Fitted(words), 1);
        TextBlock number = Text(value, "Brush.Text", 13, true);
        number.Margin = new Thickness(10, 0, 0, 0);
        Put(line, number, 2);
        return line;
    }

    private static FrameworkElement ArcanumCard(Shown v, GearRow g)
    {
        Color grade = GradeColor(g.Info?.Grade ?? 1);
        Grid head = Columns(50, -1, 0);
        Put(head, ItemPicture(g.Item.ItemId, grade, 50, 10), 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 8, 0) };
        TextBlock name = Wrapped(ItemName(g), "Brush.Text", 13.5, 17);
        name.FontWeight = FontWeights.SemiBold;
        name.Foreground = Solid(ThemeManager.Readable(grade));
        words.Children.Add(name);
        words.Children.Add(Text(string.Join(" · ", new[] { LevelText(g), g.Info is { Grade: >= 1 and <= 7 } i ? Loc("Profile.Grade." + i.Grade) : "" }.Where(x => x.Length > 0)), "Brush.TextMuted", 12));
        Put(head, words, 1);
        TextBlock plus = Number("+" + g.Item.Enchant, 18);
        plus.Foreground = Ink("Brush.Accent");
        Put(head, plus, 2);
        var body = new StackPanel { Children = { head } };
        if (g.Item.Arcana is not { } details)
        {
            return Card(body, new Thickness(14, 12, 14, 12));
        }

        // the way to the next level; the last level comes from the game's table
        int? next = Aion2ArcanaCatalog.ExpToNext(g.Item.ItemId, g.Info?.Grade ?? 0, g.Item.Enchant);
        bool full = Aion2ArcanaCatalog.MaxLevel(g.Info?.Grade ?? 0) is { } last && g.Item.Enchant >= last;
        Grid amount = Columns(-1, 0);
        amount.Margin = new Thickness(0, 10, 0, 4);
        Put(amount, Text(Loc("Arcana.Reinforcement"), "Brush.TextMuted", 12), 0);
        Put(amount, Text(full ? Loc("Arcana.Max") : next is { } goal ? $"{Whole(details.EnchantExp)} / {Whole(goal)}" : Whole(details.EnchantExp), full ? "Brush.Heal" : "Brush.Text", 12, true), 1);
        body.Children.Add(amount);
        body.Children.Add(Bar(full ? 1 : next is > 0 ? (double)details.EnchantExp / next.Value : 0, full ? "Brush.Heal" : "Brush.Accent", 5));

        var lines = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (Aion2GodStat god in details.Gods)
        {
            if (LordLine(god.Id, god.Value.ToString("+0;-0", CultureInfo.CurrentCulture), true) is { } line)
            {
                lines.Children.Add(line);
            }
        }

        foreach (Aion2SkillBonus bonus in details.SkillBonuses)
        {
            Grid line = NameAndLevels(bonus.SkillId, bonus.Level);
            line.ToolTip = v.Skills.FirstOrDefault(s => s.SkillId == bonus.SkillId) is { } skill ? SkillTooltip(v, skill, v.Skills) : null;
            lines.Children.Add(line);
        }

        body.Children.Add(lines);
        return Card(body, new Thickness(14, 12, 14, 12));
    }
}
