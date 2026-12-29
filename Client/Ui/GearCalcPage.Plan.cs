using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The view of the plan: how much of the guide's goal the whole equipment reaches, the first change in large, all changes in their order, what every stat is worth and what else is to do.</summary>
public sealed partial class GearCalcPage
{
    /// <summary>The book that resets a soul binding (the client's own name for it).</summary>
    private const int ResetBook = 535200001;

    private StackPanel PlanPage(Sheet v)
    {
        var page = new StackPanel();
        page.Children.Add(StandCard(v));
        if (v.Plan.Steps.Count > 0)
        {
            Border order = OrderCard(v);
            order.Margin = new Thickness(0, CardGap, 0, 0);
            page.Children.Add(order);
        }

        Border worth = WorthCard(v);
        worth.Margin = new Thickness(0, CardGap, 0, 0);
        List<Hint> hints = Hints(v);
        if (hints.Count == 0)
        {
            page.Children.Add(worth);
            return page;
        }

        Border also = HintCard(hints);
        also.Margin = worth.Margin;
        if (RoomNow != Room.Wide)
        {
            page.Children.Add(also);
            page.Children.Add(worth);
            return page;
        }

        Grid pair = Columns(-1.95, CardGap, -1);
        Put(pair, worth, 0);
        Put(pair, also, 2);
        page.Children.Add(pair);
        return page;
    }

    /// <summary>Where the character stands, and beside it the first change (or why there is none).</summary>
    private Border StandCard(Sheet v)
    {
        GearPlan plan = v.Plan;
        Brush green = Ink("Brush.Heal"), soft = Solid(Tone("Brush.TextSubtle"));
        FrameworkElement right;
        if (plan.Steps.FirstOrDefault() is { } first)
        {
            string target = v.Data.StatName(first.Target.Token, UiLanguage);
            GearPiece piece = v.Char.Pieces.First(p => p.SlotIndex == first.Piece.Index);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) };
            TextBlock which = Words(string.Format(Loc("GearCalc.Plan.First"), NameOf(first.Piece.ItemId)), Ink("Brush.Accent"), 13);
            TextBlock swap = Sentence(Loc("GearCalc.Plan.Swap"), 17, "Brush.Text", (LineText(first.Line), Ink("Brush.Danger")), (target, green));
            which.TextWrapping = TextWrapping.Wrap;
            swap.FontWeight = FontWeights.SemiBold;
            swap.Margin = new Thickness(0, 2, 0, 3);
            MarkCap(swap, v, first.Target.Token);
            TextBlock how = HubLook.Text(string.Format(Loc("GearCalc.Plan.InGame"), target), "Brush.TextSubtle", 13);
            how.TextWrapping = TextWrapping.Wrap;
            words.Children.Add(which);
            words.Children.Add(swap);
            words.Children.Add(how);
            TextBlock cost = HubLook.Text(CostText(first), "Brush.TextSubtle", 13);
            cost.TextWrapping = TextWrapping.Wrap;
            words.Children.Add(cost);
            Grid row = Columns(0, -1);
            row.Background = Brushes.Transparent;
            Put(row, LargeIcon(first.Piece.ItemId, 64, piece.Enchant), 0);
            Put(row, words, 1);
            right = new PlainButton(row, swap.Inlines.OfType<Run>().Aggregate(which.Text + ". ", (all, run) => all + run.Text), () => Select(KeyOf(first.Piece)));
        }
        else
        {
            // nothing to swap: everything is good, there is no gold piece to work on, or no binding yet
            bool ready = plan.Pieces.Count > 0, unbound = v.Slots.Any(IsUnbound);
            string title = ready ? "GearCalc.Plan.Done" : unbound ? "GearCalc.NoLinesRead" : "GearCalc.Plan.Low";
            string text = ready ? string.Format(Loc("GearCalc.Plan.DoneText"), Percent(GearPlan.LeastGain)) : unbound ? Loc("GearCalc.NotRead.Text") : Loc("GearCalc.Plan.LowText");
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Words(Loc(title), Ink(ready ? "Brush.Heal" : "Brush.Accent"), 17, true));
            TextBlock line = HubLook.Text(text, "Brush.TextSubtle", 13);
            line.TextWrapping = TextWrapping.Wrap;
            line.Margin = new Thickness(0, 3, 0, 0);
            words.Children.Add(line);
            right = words;
        }

        FrameworkElement content = right;
        if (plan.Pieces.Count > 0)
        {
            var stand = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stand.Children.Add(Words(Loc("GearCalc.Plan.Now"), soft, 13));
            TextBlock now = HubLook.Number(Percent(plan.Now), 46);
            now.Foreground = green;
            now.HorizontalAlignment = HorizontalAlignment.Left;
            stand.Children.Add(now);
            stand.Children.Add(Words(string.Format(Loc("GearCalc.Plan.Of"), Percent(plan.Then)), soft, 13));
            var line = new Border { Background = Alpha(Tone("Brush.Text"), 0x1C) };
            if (RoomNow == Room.Small)
            {
                line.Height = 1;
                line.Margin = new Thickness(0, 14, 0, 16);
                content = new StackPanel { Children = { stand, line, right } };
            }
            else
            {
                Grid sides = Columns(0, 1, -1);
                line.Margin = new Thickness(0);
                stand.Margin = new Thickness(0, 0, 26, 0);
                right.Margin = new Thickness(26, 0, 0, 0);
                Put(sides, stand, 0);
                Put(sides, line, 1);
                Put(sides, right, 2);
                content = sides;
            }
        }

        Border card = HubLook.Card(content, new Thickness(22, 11, 22, 13));
        card.Background = Fixed(new LinearGradientBrush(new GradientStopCollection { new(Deep("Brush.Heal"), 0), new(Tone("Brush.Panel"), 0.6) }, new Point(0, 0.3), new Point(1, 0.7)));
        return card;
    }

    private static string KeyOf(GearPlanPiece piece) => piece.Slot + ":" + piece.Index;

    private static string LineText(GearLine line) => line.Label + " " + line.Value;

    private static string Stones(double count) => count.ToString("N0", CultureInfo.CurrentCulture);

    /// <summary>The Sync Stones a change takes on average, and how much sooner any line of the guide comes.</summary>
    private static string CostText(GearPlanStep step) => string.Format(Loc("GearCalc.Plan.Cost"), Stones(step.Stones))
        + (Stones(step.AnyStones) == Stones(step.Stones) ? "" : " " + string.Format(Loc("GearCalc.Plan.CostAny"), Stones(step.AnyStones)));

    private static bool IsUnbound(SlotView s) => s is { Piece: not null, Own.Lines: > 0, Rating.Total: 0 } && !s.DeadEnd && !GearPlan.IsQuestBracelet(s.Slot.Key, s.Own);

    /// <summary>A piece to replace before its lines are worth anything. Bracelets do not count: the good ones come from the raid only.</summary>
    private static bool EndsHere(SlotView s) => s.DeadEnd && s.Slot.Key != "bracelet";

    /// <summary>Why a piece has no share of the goal: the sentence of its hint.</summary>
    internal static string WhyNoGoal(SlotView s) => Loc(EndsHere(s) ? "GearCalc.Swap.Low" : s.Own is null ? "GearCalc.Tip.NoData" : GearPlan.IsQuestBracelet(s.Slot.Key, s.Own) ? "GearCalc.Tip.Quest" : "GearCalc.NoLinesRead");

    // ---------------------------------------------------------------- the order of the changes

    private Border OrderCard(Sheet v)
    {
        Room room = RoomNow;
        TextBlock Range(GearPlanStep step)
        {
            // a skill that is not required says so: its importance alone looks like a required one
            string prio = GearWeights.IsSkill(step.Target.Token) && v.Data.PlaceOf(step.Piece.Slot, step.Target.Token) is > 1 and int place ? string.Format(Loc("GearCalc.PrioN"), place) + " · " : "";
            TextBlock range = HubLook.Text(prio + RangeText(v.Data, step.Target), "Brush.TextSubtle", 12);
            MarkCap(range, v, step.Target.Token);
            return range;
        }

        // no new target is cut: its column is at least as wide as the longest one
        double goals = Math.Min(200, 14 + v.Plan.Steps.Max(s => Math.Max(Wide("→ " + v.Data.StatName(s.Target.Token, UiLanguage), 13, true), Wide(Range(s)))));
        Grid Row()
        {
            Grid row = room switch { Room.Wide => Columns(22, 42, -1.7, -1, 80, 100, 48), Room.Medium => Columns(22, 44, -1, 168, 92, 48), _ => Columns(22, 42, -1, 44) };
            row.ColumnDefinitions[3].MinWidth = room == Room.Small ? 0 : goals;
            return row;
        }

        int reached = room == Room.Wide ? 5 : room == Room.Medium ? 4 : 3, stones = room == Room.Wide ? 6 : 5;
        var card = new StackPanel();

        Grid title = Columns(0, -1);
        StackPanel heading = HubLook.Heading(Loc("GearCalc.Plan.Order"), Loc("GearCalc.Plan.OrderSub"));
        Put(title, heading, 0);
        card.Children.Add(title);

        Grid head = Row();
        head.Margin = new Thickness(0, 6, 0, 3);
        void Head(string text, int column) => Put(head, HubLook.Text(text, "Brush.TextMuted", 12, true), column);
        Head(Loc("GearCalc.Plan.Col.Old"), 2);
        if (room != Room.Small)
        {
            Head(Loc("GearCalc.Plan.Col.New"), 3);
            Head(Loc("GearCalc.Plan.Col.Reached"), reached);
            Head(Loc("GearCalc.Col.Stones"), stones);
        }

        if (room == Room.Wide)
        {
            Head(Loc("GearCalc.Col.Worth"), 4);
        }

        card.Children.Add(head);

        Brush green = Ink("Brush.Heal"), red = Ink("Brush.Danger"), soft = Solid(Tone("Brush.TextSubtle"));
        for (int i = 0; i < v.Plan.Steps.Count; i++)
        {
            GearPlanStep step = v.Plan.Steps[i];
            string piece = NameOf(step.Piece.ItemId), target = v.Data.StatName(step.Target.Token, UiLanguage);
            Grid row = Row();
            row.Height = 32;
            row.Background = Brushes.Transparent;
            Border line = HubLook.RowLine();
            SetColumnSpan(line, row.ColumnDefinitions.Count);
            row.Children.Add(line);
            TextBlock number = HubLook.Number((i + 1).ToString(CultureInfo.CurrentCulture), 16);
            number.Foreground = green;
            number.HorizontalAlignment = HorizontalAlignment.Center;
            Put(row, number, 0);
            RoundedBox icon = ItemIcon(step.Piece.ItemId, 29, 7);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.Margin = new Thickness(room == Room.Small ? 8 : 10, 0, 0, 0);
            Put(row, icon, 1);

            StackPanel Pair(UIElement upper, UIElement lower) => new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), Children = { upper, lower } };
            TextBlock what = HubLook.Text(piece, "Brush.Text", 12.5, true);
            what.ToolTip = piece;
            TextBlock old = Words(LineText(step.Line), red, 12);
            old.ToolTip = LineText(step.Line);
            if (room == Room.Small)
            {
                old.Inlines.Clear();
                old.Inlines.Add(new Run(LineText(step.Line)));
                old.Inlines.Add(new Run(" → " + target) { Foreground = green, FontWeight = FontWeights.SemiBold });
                old.ToolTip = LineText(step.Line) + " → " + target;
                MarkCap(old, v, step.Target.Token, words: false);
            }

            GearPiece worn = v.Char.Pieces.First(p => p.SlotIndex == step.Piece.Index);
            if (v.Char.Pieces.Any(p => p.ItemId == worn.ItemId && p.Enchant != worn.Enchant))
            {
                old.Inlines.InsertBefore(old.Inlines.FirstInline, new Run($"+{worn.Enchant}  ") { Foreground = Ink("Brush.Accent"), FontWeight = FontWeights.SemiBold }); // two of the same: which of them
            }

            Put(row, Pair(what, old), 2);
            TextBlock gain = Sentence(room == Room.Small ? "{0}" : "{1} → {0}", 13, "Brush.TextSubtle", (Percent(step.To), green), (Percent(step.From), soft));
            gain.TextWrapping = TextWrapping.NoWrap;
            foreach (Run from in gain.Inlines.OfType<Run>().Where(r => ReferenceEquals(r.Foreground, soft)))
            {
                from.FontWeight = FontWeights.Normal;
            }

            Put(row, gain, reached);
            if (room != Room.Small)
            {
                TextBlock goal = Words("→ " + target, green, 13, true);
                goal.ToolTip = target;
                Put(row, Pair(goal, Range(step)), 3);
                TextBlock count = HubLook.Text(Stones(step.Stones), "Brush.TextSubtle", 13);
                count.ToolTip = CostText(step);
                Put(row, count, stones);
            }

            if (room == Room.Wide)
            {
                Put(row, BarAndNumber(step.Worth, 46), 4);
            }

            var button = new PlainButton(row, $"{i + 1}. {piece}: {LineText(step.Line)} → {target}{(AtCap(v, step.Target.Token) ? Marks.Comma + Loc("GearCalc.AtCap") : "")}", () => Select(KeyOf(step.Piece)));
            button.MouseEnter += (_, _) => row.Background = Solid(Tone("Brush.Control"));
            button.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            card.Children.Add(button);
        }

        TextBlock note = Note(Loc("GearCalc.Plan.StonesNote"));
        if (room == Room.Wide)
        {
            // there is room beside the title
            note.TextWrapping = TextWrapping.NoWrap;
            note.ToolTip = note.Text;
            note.HorizontalAlignment = HorizontalAlignment.Right;
            note.Margin = new Thickness(18, 1, 0, 0);
            Put(title, note, 1);
        }
        else
        {
            note.Margin = new Thickness(0, 6, 0, 4);
            card.Children.Add(note);
        }

        return HubLook.Card(card, new Thickness(16, 12, 16, 4));
    }

    // ---------------------------------------------------------------- what a stat is worth, what else is to do

    private Border WorthCard(Sheet v)
    {
        // the skills have their own places on every piece and the bracelets' stats are on nothing else: the list has what stands on several pieces
        var stats = v.Plan.Weights.Overall.Where(o => o.Worth > 0 && v.Data.Stats.ContainsKey(o.Key) && v.Plan.Weights.SlotsWanting(o.Key).Any(slot => slot != "bracelet")).ToList();
        int columns = RoomNow == Room.Small ? 1 : Broad ? 3 : 2, rows = (stats.Count + columns - 1) / columns;
        List<TextBlock> names = stats.Select(o =>
        {
            string stat = v.Data.StatName(o.Key, UiLanguage);
            TextBlock name = HubLook.Text(stat, "Brush.TextSubtle", 12.5);
            name.ToolTip = stat;
            MarkCap(name, v, o.Key, words: false);
            return name;
        }).ToList();
        Grid table = columns == 1 ? Columns(-1, 0) : Columns(Enumerable.Repeat(new[] { -0.001, -1, 0 }, columns).SelectMany(part => part).Skip(1).ToArray());
        for (int column = 0; columns > 1 && column < Math.Min(columns, stats.Count); column++)
        {
            table.ColumnDefinitions[column * 3].MaxWidth = names.Where((_, i) => i % columns == column).Max(Wide); // the bars stand beside the names, not at the far end
            if (column > 0)
            {
                table.ColumnDefinitions[column * 3 - 1].MinWidth = 16;
            }
        }

        for (int i = 0; i < rows; i++)
        {
            table.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
        }

        for (int i = 0; i < stats.Count; i++)
        {
            StackPanel worth = BarAndNumber(stats[i].Worth, 34);
            worth.MinWidth = 66;
            worth.Margin = new Thickness(9, 0, 0, 0);
            SetRow(names[i], i / columns);
            SetRow(worth, i / columns);
            Put(table, names[i], i % columns * 3);
            Put(table, worth, i % columns * 3 + 1);
        }

        var card = new StackPanel();
        StackPanel heading = HubLook.Heading(Loc("GearCalc.Plan.Worth"), Loc("GearCalc.Plan.WorthSub"));
        heading.Margin = new Thickness(0, 0, 0, 7);
        card.Children.Add(heading);
        card.Children.Add(table);
        TextBlock note = Note(Loc("GearCalc.Plan.WorthNote"));
        note.Margin = new Thickness(0, 7, 0, 0);
        card.Children.Add(note);
        return HubLook.Card(card, new Thickness(16, 12, 16, 11));
    }

    /// <summary>Something else to do. A hint about one piece opens that piece.</summary>
    private sealed record Hint(string Head, string Text, SlotView? About = null, string? Tip = null, bool Flag = false);

    private Border HintCard(List<Hint> hints)
    {
        var card = new StackPanel();
        card.Children.Add(HubLook.Heading(Loc("GearCalc.Also")));
        foreach (Hint hint in hints)
        {
            TextBlock words = HubLook.Text("", "Brush.TextSubtle", 12.5);
            words.TextWrapping = TextWrapping.Wrap;
            if (hint.Flag)
            {
                words.Inlines.Add(CapFlag(new Thickness(0, 0, 5, 0)));
            }

            words.Inlines.Add(new Run(hint.Head + Marks.Colon) { FontWeight = FontWeights.SemiBold, Foreground = Solid(Tone("Brush.Text")) });
            words.Inlines.Add(new Run(hint.Text));
            words.ToolTip = hint.Tip;
            FrameworkElement line = hint.About is { } slot ? new PlainButton(words, hint.Head + Marks.Colon + hint.Text, () => Select(slot.Key)) : words;
            line.Margin = new Thickness(0, 6, 0, 0);
            card.Children.Add(line);
        }

        return HubLook.Card(card, new Thickness(16, 12, 16, 11));
    }

    /// <summary>What the changes of single lines do not cover: pieces to bind first, pieces a reset is better for, free Philosopher's Stones, pieces that are too low, and how much of a stat is enough.</summary>
    private static List<Hint> Hints(Sheet v)
    {
        GearCalcData data = v.Data;
        string Place(SlotView s) => Loc("Details.Seen.Cat." + s.Slot.Key switch { "weapon" => "MainHand", "offhand" => "SubHand", "helm" => "Helmet", var key => char.ToUpperInvariant(key[0]) + key[1..] });
        string N(double value) => value.ToString("N0", CultureInfo.CurrentCulture);
        List<Hint> hints = v.Slots.Where(IsUnbound).Select(s => new Hint(Place(s), Loc("GearCalc.Unbound"), s, NameOf(s.Piece!.ItemId))).ToList();

        // a piece far from the goal with mostly wrong lines: rolling all of them again is cheaper than changing one after the other
        foreach (SlotView s in v.Slots.Where(s => s.Goal is { } goal && GoalTone(goal.Now) == "Brush.Danger"))
        {
            List<GearLine> open = s.Goal!.Rating.Lines.Where(l => !l.Wisdom).ToList();
            int unwanted = open.Count(l => !l.InGuide);
            if (unwanted * 2 > open.Count && data.ResetCost.TryGetValue(Aion2ItemNames.GradeOf(s.Goal.ItemId), out int[]? cost) && cost.Length == 2)
            {
                hints.Add(new Hint(Place(s), string.Format(Loc("GearCalc.Also.Reset"), unwanted, open.Count, N(cost[0]), cost[1]), s, $"{NameOf(s.Goal.ItemId)}\n{cost[1]} × {NameOf(ResetBook)}"));
            }
        }

        if (v.Plan.Pieces.Count(p => p.Rating.WisdomFree) is > 0 and int free)
        {
            hints.Add(new Hint(Loc("GearCalc.Wisdom.Name"), string.Format(Loc("GearCalc.Also.Wisdom"), free, v.Plan.Pieces.Count), null, Loc("GearCalc.Wisdom.Hint")));
        }

        List<SlotView> worn = v.Slots.Where(s => s.Level > 0 && s.Slot.Key != "bracelet").ToList();
        if (worn.Count(EndsHere) is > 0 and int low)
        {
            hints.Add(new Hint(Loc("GearCalc.Also.LowHead"), string.Format(Loc("GearCalc.Also.Low"), low, worn.Count)));
        }

        foreach (IGrouping<bool, string> caps in data.Caps.Keys.GroupBy(t => AtCap(v, t)).OrderBy(g => g.Key))
        {
            hints.Add(caps.Key ? new Hint(Loc("GearCalc.AtCap"), string.Format(Loc("GearCalc.AtCap.Text"), CapsText(v, caps)), Flag: true) : new Hint(Loc("GearCalc.Also.CapsHead"), CapsText(v, caps) + Marks.Stop));
        }

        return hints;
    }
}
