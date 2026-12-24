using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>
/// The week points page (Planning, below the checklist). On top how far the week is, what is missing to the next reward and what it brings; below it the quickest way to the points in the time the
/// player has, beside it everything else that gives points (<see cref="WeekPlanner"/>). Drawn again when a counter or a boss time comes in, and every half minute for the times.
/// </summary>
public sealed class WeekPointsPage : Grid
{
    private static readonly int[] Budgets = { 60, 120, 150, 180, 0 };
    private static int _budget; // the minutes the player has, 0: until the reset

    // Edge: the free margin at the right of a list, wide enough for its scroll bar
    private const double SideWidth = 462, SideRow = 41, GroupHead = 30, Edge = 19;

    private readonly TextBlock _title = Text("", "Brush.Text", 20, true), _stand = Text("", "Brush.TextMuted", 13);
    private readonly WrapPanel _names = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _head = new(), _planHead = new(), _planFoot = new(), _othersHead = new(), _othersMore = new();
    private readonly QuietScroll _planRows = new(null, Edge), _othersRows = new(null, Edge), _all = new(null, 16);
    private readonly Border _plan, _others;
    private readonly Grid _body = Columns(-1, CardGap, SideWidth);
    private readonly SharedTimer _tick = new() { Interval = TimeSpan.FromSeconds(30) };
    private bool? _wasWide;
    private WeekPlan? _shown;

    // what is looked at: the character (null: the one in the game), all the other missions or only the first ones
    private string? _picked;
    private bool _every;

    public WeekPointsPage()
    {
        Margin = new Thickness(16, CardGap, 16, 8);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        Grid top = Columns(0, -1, 0);
        top.RowDefinitions.Add(new RowDefinition { MinHeight = 34 });
        top.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Put(top, _title, 0);
        Put(top, _names, 1);
        Put(top, _stand, 2);
        Children.Add(top);
        _plan = List(_planHead, _planRows, _planFoot);
        _others = List(_othersHead, _othersRows, _othersMore);
        SetRow(_head, 1);
        SetRow(_body, 2);
        SetRow(_all, 1);
        SetRowSpan(_all, 2);
        _body.Margin = new Thickness(0, CardGap, 0, 0);
        _all.Margin = new Thickness(0, CardGap, -16, 0); // its bar stands in the margin of the page

        SizeChanged += (_, _) => Render();
        _othersRows.SizeChanged += (_, e) =>
        {
            if (e.HeightChanged && Wide && !_every)
            {
                ShowOthers(); // as many as have room
            }
        };
        _tick.Tick += (_, _) => Tick();
        _tick.Start();
        Aion2Tickets.Changed += OnChanged;
        Aion2FieldBosses.Changed += OnChanged;
        LocalizationManager.Instance.PropertyChanged += OnLanguage;
        Render();
    }

    public void Stop()
    {
        _tick.Stop();
        Aion2Tickets.Changed -= OnChanged;
        Aion2FieldBosses.Changed -= OnChanged;
        LocalizationManager.Instance.PropertyChanged -= OnLanguage;
    }

    /// <summary>A card with a head and a foot that stay and a list between them that scrolls when it is longer than the card (the bar stands in the free margin on the right).</summary>
    private static Border List(Border head, QuietScroll rows, Border foot)
    {
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        rows.VerticalAlignment = VerticalAlignment.Top;
        return Card(new DockPanel { Margin = new Thickness(0, 0, Edge, 0), Children = { head, foot, rows } }, new Thickness(0, 12, 0, 0));
    }

    private void OnChanged() => Dispatcher.BeginInvoke(Render);

    private void OnLanguage(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(Render);

    private void Tick()
    {
        if (!TooltipOpen())
        {
            Render();
        }
    }

    /// <summary>Room for the plan and the other missions beside each other.</summary>
    private bool Wide => ActualWidth >= 1240 && ActualHeight >= 620;

    private static LocalizationManager Texts => LocalizationManager.Instance;

    private static string Loc(string key) => Texts["WeekPoints." + key];

    private static string Say(string key, params object[] parts) => string.Format(CultureInfo.CurrentCulture, Loc(key), parts);

    private static string Num(int n) => n.ToString("N0", CultureInfo.CurrentCulture);

    // ---------------------------------------------------------------- the page

    private void Render()
    {
        if (ActualWidth == 0)
        {
            return;
        }

        DateTime now = DateTime.Now;
        List<TicketCharacter> all = CharacterOrder.Sort(Aion2Tickets.Snapshot()).Where(c => WeekPlanner.Concerns(c) || c.Name == _picked || c.Name == Aion2Tickets.CurrentName).ToList();
        TicketCharacter? me = all.Find(c => c.Name == _picked) ?? all.Find(c => c.Name == Aion2Tickets.CurrentName) ?? all.FirstOrDefault();
        _title.Text = Texts["Main.MenuTools.WeekPoints"];
        _stand.Text = me is null ? "" : Stand(me);
        _names.Children.Clear();
        foreach (TicketCharacter c in all)
        {
            _names.Children.Add(NameChip(c.Name, c == me, () => Show(c.Name), WeekPlanner.Collected(c, now) is { } points ? Num(points) : null));
        }

        // in a narrow window the names get a line of their own
        SetRow(_names, Wide ? 0 : 1);
        SetColumn(_names, Wide ? 1 : 0);
        SetColumnSpan(_names, Wide ? 1 : 3);
        _names.Margin = Wide ? new Thickness(14, 0, 14, 0) : new Thickness(0, 6, 0, 0);

        _shown = me is null ? null : WeekPlanner.Build(me, now, _budget, npc => Aion2FieldBosses.ServerStatusOf(npc, now));
        if (_shown is not { HasData: true } plan)
        {
            Place(null);
            TextBlock none = Text(me is null ? Texts["Checklist.Empty"] : Loc("NoData"), "Brush.TextSubtle");
            none.TextWrapping = TextWrapping.Wrap;
            Border card = Card(none);
            card.VerticalAlignment = VerticalAlignment.Top;
            _all.Content = card;
            return;
        }

        Place(Wide);
        _head.Child = Head(plan, now);
        double room = Wide ? ActualWidth - SideWidth - CardGap : ActualWidth;
        ShowPlan(plan, now, room);
        ShowOthers();
    }

    private void Show(string character)
    {
        (_picked, _every) = (character, false);
        _planRows.ScrollToTop();
        _othersRows.ScrollToTop();
        Render();
    }

    /// <summary>Puts the cards beside each other, in a narrow window one below the other in a list that scrolls as a whole; null: only the list, for a message.</summary>
    private void Place(bool? wide)
    {
        if (_wasWide == wide && Children.Count > 1)
        {
            return;
        }

        foreach (FrameworkElement card in new FrameworkElement[] { _head, _plan, _others })
        {
            (card.Parent as Panel)?.Children.Remove(card);
            card.Margin = new Thickness();
        }

        Children.Remove(_body);
        Children.Remove(_all);
        _all.Content = null;
        _wasWide = wide;
        if (wide == true)
        {
            _head.Margin = new Thickness(0, CardGap, 0, 0);
            SetRow(_head, 1);
            Children.Add(_head);
            Put(_body, _plan, 0);
            Put(_body, _others, 2);
            SetRow(_plan, 0);
            SetRow(_others, 0);
            Children.Add(_body);
        }
        else
        {
            _all.Content = wide is null ? null : Below(-1, _head, _plan, _others);
            Children.Add(_all);
        }
    }

    /// <summary>When the numbers were read: at the last login, for the character in the game with its last change.</summary>
    private static string Stand(TicketCharacter c)
    {
        DateTime at = c.SavedAt.ToLocalTime();
        return at.Date != DateTime.Today ? string.Format(CultureInfo.CurrentCulture, Texts["Profile.Stand.Date"], at.ToString("g", CultureInfo.CurrentCulture))
            : string.Format(CultureInfo.CurrentCulture, Texts[c.Name == Aion2Tickets.CurrentName ? "Profile.Stand.Live" : "Profile.Stand.Today"], at.ToString("t", CultureInfo.CurrentCulture));
    }

    // ---------------------------------------------------------------- how far the week is

    private FrameworkElement Head(WeekPlan plan, DateTime now)
    {
        double room = ActualWidth - 40;
        bool roomy = room >= 1100;
        int max = Aion2Tickets.WeeklyPointsMax;
        WeeklyReward? next = Aion2Missions.Rewards.FirstOrDefault(r => r.Points > plan.Claimed);

        TextBlock of = Text(Say("Of", Num(max)), "Brush.TextSubtle", roomy ? 19 : 15, true);
        of.VerticalAlignment = VerticalAlignment.Bottom;
        of.Margin = new Thickness(9, 0, 0, roomy ? 7 : 4);
        var have = new StackPanel { Orientation = Orientation.Horizontal, Children = { Number(Num(plan.Claimed), roomy ? 50 : 38, "Brush.Text"), of } };
        FrameworkElement collected = Block(Loc("Got"), have, plan.Waiting > 0 ? $"+{Num(plan.Waiting)} {Loc("Waiting")}" : plan.Claimed < max ? Say("Lacks", Num(max - plan.Claimed)) : "", plan.Waiting > 0 ? "Brush.Heal" : "Brush.TextMuted");

        string hint = "";
        if (next is not null)
        {
            List<PlanRow> lines = plan.Rows.Where(r => r.State is PlanState.Waiting or PlanState.Plan).ToList();
            int with = lines.FindIndex(r => r.StandAfter >= next.Points) + 1;
            hint = with == 1 ? Loc("FirstOne") : with > 1 ? Say("First", with) : lines.Count > 0 ? Say("Short", Num(next.Points - plan.Final)) : "";
        }

        FrameworkElement missing = Block(Loc("ToNext"), Number(next is null ? Loc("AllSteps") : Say("Still", Num(next.Points - plan.Claimed)), roomy ? 34 : 26, next is null ? "Brush.Heal" : "Brush.Accent"), hint);
        Grid week = Block(Loc("NewWeek"), Number(Say("In", ChecklistTable.Left(plan.Reset - now)), roomy ? 34 : 26, "Brush.Text"), Day(plan.Reset) + " " + plan.Reset.ToString("t", CultureInfo.CurrentCulture));
        foreach (FrameworkElement line in week.Children)
        {
            line.HorizontalAlignment = HorizontalAlignment.Right;
        }

        Grid row = Columns(0, 0, -1, 0);
        missing.Margin = new Thickness(28, 0, 28, 0);
        Put(row, collected, 0);
        Put(row, missing, 1);
        Put(row, week, 3);
        var card = new StackPanel { Children = { row } };
        if (next is not null)
        {
            // with the names of the things when there is room, else only their pictures; in a narrow window in a line of its own
            row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double left = room - row.DesiredSize.Width - 56;
            FrameworkElement things = Things(next, 42, 23, true), bare = Things(next, 42, 23, false);
            FrameworkElement? fits = new[] { things, bare }.FirstOrDefault(t => roomy && WidthOf(t) <= left);
            if (fits is not null)
            {
                var get = new StackPanel { Children = { Text(Loc("YouGet"), "Brush.TextSubtle", 14, true), fits } };
                fits.Margin = new Thickness(0, 6, 0, 0);
                var part = new Border { BorderThickness = new Thickness(1, 0, 0, 0), BorderBrush = Alpha(Tone("Brush.Text"), 0x26), Padding = new Thickness(28, 0, 0, 0), Child = get };
                Put(row, part, 2);
            }
            else
            {
                var get = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
                TextBlock name = Text(Loc("YouGet"), "Brush.TextSubtle", 14, true);
                name.Margin = new Thickness(0, 0, 14, 0);
                get.Children.Add(name);
                FrameworkElement line = Things(next, 26, 15, true, true);
                get.Children.Add(line.DesiredSize.Width > 0 || WidthOf(line) <= room - WidthOf(name) - 14 ? line : Things(next, 26, 15, false, true));
                card.Children.Add(get);
            }
        }

        FrameworkElement parts = Parts(plan, room, next);
        parts.Margin = new Thickness(0, 15, 0, 0);
        card.Children.Add(parts);
        var ground = new Border { CornerRadius = new CornerRadius(CardRadius), Background = WhoCard.Ground(), Padding = new Thickness(20, 16, 20, 14), Child = card };
        ground.SetResourceReference(Border.BorderBrushProperty, "Brush.CardEdge");
        ground.SetResourceReference(Border.BorderThicknessProperty, "Thickness.CardEdge");
        return ground;
    }

    /// <summary>A number with its title above and a line below; beside each other the lines of all of them stand at one height.</summary>
    private static Grid Block(string title, FrameworkElement value, string small, string brush = "Brush.TextMuted")
    {
        var block = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition(), new RowDefinition { Height = GridLength.Auto } } };
        TextBlock head = Text(title, "Brush.TextSubtle", 14, true), below = Text(small, brush, 13.5);
        value.VerticalAlignment = VerticalAlignment.Center;
        value.Margin = new Thickness(0, -4, 0, -4); // the font has much air above and below its numbers
        SetRow(value, 1);
        SetRow(below, 2);
        block.Children.Add(head);
        block.Children.Add(value);
        block.Children.Add(below);
        return block;
    }

    private static double WidthOf(FrameworkElement e)
    {
        e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return e.DesiredSize.Width;
    }

    /// <summary>The way to 8,000 in the five steps of the reward, each with what it brings: reached ones green with a check mark, the next one framed.</summary>
    private static FrameworkElement Parts(WeekPlan plan, double room, WeeklyReward? next)
    {
        IReadOnlyList<WeeklyReward> rewards = Aion2Missions.Rewards;
        var grid = new Grid();
        double each = (room - 6 * (rewards.Count - 1)) / Math.Max(1, rewards.Count > 0 ? rewards[^1].Points : 1);
        // the pictures only when every step has room for its own
        bool Fits(double size) => rewards.Select((r, i) => WidthOf(Things(r, size, size / 2 + 1, false, true)) + WidthOf(Number(Num(r.Points), 18)) + (r.Points <= plan.Claimed ? 50 : 23) <= each * (r.Points - (i == 0 ? 0 : rewards[i - 1].Points))).All(x => x);
        double pictures = new[] { 26d, 22d }.FirstOrDefault(Fits);
        int before = 0;
        for (int i = 0; i < rewards.Count; i++)
        {
            WeeklyReward r = rewards[i];
            double Share(int points) => Math.Clamp((points - before) / (double)(r.Points - before), 0, 1);
            double have = Share(plan.Claimed), with = Share(plan.Claimed + plan.Waiting);
            bool reached = have >= 1, isNext = r == next;
            var way = new RoundedBox { Height = 14, CornerRadius = new CornerRadius(5), Background = Solid(Tone("Brush.Inset")) };
            Grid fill = Columns(-Math.Max(have, 1e-6), -Math.Max(with - have, 1e-6), -Math.Max(1 - with, 1e-6));
            Put(fill, new Border { Background = Solid(Tone(reached ? "Brush.Heal" : "Brush.Accent")) }, 0);
            Put(fill, new Border { Background = Alpha(Tone("Brush.Heal"), 0x80) }, 1);
            way.Child = fill;

            Grid words = Columns(0, 0, -1, 0);
            if (reached)
            {
                FrameworkElement check = Check();
                check.Margin = new Thickness(0, 0, 7, 0);
                Put(words, check, 0);
            }

            Put(words, Number(Num(r.Points), 18, reached ? "Brush.Heal" : "Brush.Text"), 1);
            if (pictures > 0)
            {
                FrameworkElement things = Things(r, pictures, pictures / 2 + 1, false, true);
                things.Opacity = reached ? 0.55 : 1;
                Put(words, things, 3);
            }

            words.Opacity = reached || isNext ? 1 : 0.7;
            var below = new Border { Height = 40, Margin = new Thickness(0, 7, 0, 0), Padding = new Thickness(isNext ? 8.5 : 10, 0, isNext ? 8.5 : 10, 0), CornerRadius = new CornerRadius(8), Child = words };
            if (isNext)
            {
                below.BorderThickness = new Thickness(1.5);
                below.BorderBrush = Ink("Brush.Accent");
                below.Background = Alpha(Tone("Brush.Accent"), 0x22);
            }

            var part = new StackPanel { Children = { way, below }, Background = Brushes.Transparent, ToolTip = Num(r.Points) + Marks.Colon + string.Join(Marks.Comma, r.Items.Select(x => $"{Num(x.Count)} × {NameOf(x.Item, false)}")) };
            part.Margin = new Thickness(i == 0 ? 0 : 6, 0, 0, 0);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(r.Points - before, GridUnitType.Star) });
            Put(grid, part, i);
            before = r.Points;
        }

        return grid;
    }

    /// <summary>The things of a reward with their numbers; with their names under the number, or behind it in one line.</summary>
    private static FrameworkElement Things(WeeklyReward reward, double picture, double number, bool names, bool line = false)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach ((int item, int count) in reward.Items)
        {
            FrameworkElement image = PictureBox(Aion2Artwork.ItemIconPath(item), picture, 0);
            image.Margin = new Thickness(0, 0, line ? 3 : 9, 0);
            var words = new StackPanel { Orientation = line ? Orientation.Horizontal : Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Number(Num(count), number, "Brush.Text"));
            if (names)
            {
                TextBlock name = Text((line ? "× " : "") + NameOf(item, true), "Brush.TextSubtle", line ? 13 : 13.5);
                name.Margin = new Thickness(line ? 4 : 0, 0, 0, 0);
                words.Children.Add(name);
            }

            row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(row.Children.Count == 0 ? 0 : !line ? 20 : picture < 24 ? 8 : 12, 0, 0, 0), Background = Brushes.Transparent, ToolTip = $"{Num(count)} × {NameOf(item, false)}", Children = { image, words } });
        }

        return row;
    }

    /// <summary>The game's name of a thing; the short one without "(bound)" and without what a chest is for.</summary>
    private static string NameOf(int item, bool brief)
    {
        string name = Aion2ItemNames.NameOf(item, Texts.Language) ?? "#" + item;
        return brief ? Regex.Replace(name, @"\s*[(（][^()（）]*[)）]\s*$", "").Split(": ")[0] : name;
    }

    private static FrameworkElement Check() => OnTint(Icon("check", 13, "Brush.Heal", 3), "Brush.Heal", 10, 20, 20, 0.2);

    private static string Day(DateTime at) => CultureInfo.GetCultureInfo(Texts.Language).DateTimeFormat.GetDayName(at.DayOfWeek);

    private static string Duration(double minutes)
    {
        int m = Math.Max(1, (int)Math.Round(minutes));
        return m < 60 ? Say("Mins", m) : m % 60 == 0 ? Say("Hours", m / 60) : Say("HoursMinutes", m / 60, m % 60);
    }

    // ---------------------------------------------------------------- the quickest way

    private void ShowPlan(WeekPlan plan, DateTime now, double room)
    {
        List<PlanRow> lines = plan.Rows.Where(r => r.State is PlanState.Waiting or PlanState.Plan).ToList();
        bool bars = room >= 860;
        var head = new StackPanel { Margin = new Thickness(18, 0, 0, 0) };
        TextBlock title = Text(Loc("Fastest"), "Brush.Text", 17, true);
        var chips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        TextBlock label = Text(Loc("TimeLabel"), "Brush.TextMuted", 13);
        label.Margin = new Thickness(0, 0, 6, 0);
        chips.Children.Add(label);
        chips.Visibility = plan.Claimed >= Aion2Tickets.WeeklyPointsMax ? Visibility.Collapsed : Visibility.Visible;
        foreach (int minutes in Budgets)
        {
            chips.Children.Add(NameChip(minutes == 0 ? Say("Until", Day(plan.Reset)) : Duration(minutes), minutes == _budget, () =>
            {
                _budget = minutes;
                _planRows.ScrollToTop();
                Render();
            }));
        }

        if (WidthOf(title) + WidthOf(chips) + 40 <= room)
        {
            Grid line = Columns(-1, 0);
            Put(line, title, 0);
            Put(line, chips, 1);
            head.Children.Add(line);
        }
        else
        {
            chips.Margin = new Thickness(0, 4, 0, 0);
            head.Children.Add(title);
            head.Children.Add(chips);
        }

        int max = Aion2Tickets.WeeklyPointsMax;
        TextBlock sum = Text("", "Brush.TextSubtle", 13.5);
        sum.TextWrapping = TextWrapping.Wrap;
        sum.Margin = new Thickness(0, 3, 0, 6);
        if (lines.Count > 0)
        {
            var first = new Run(lines.Count == 1 ? Say("SumOne", Duration(plan.PlannedMinutes)) : Say("Sum", lines.Count, Duration(plan.PlannedMinutes))) { FontWeight = FontWeights.SemiBold };
            first.SetResourceReference(TextElement.ForegroundProperty, "Brush.Text");
            sum.Inlines.Add(first);
            sum.Inlines.Add(new Run(" " + (plan.Final >= max ? Say("SumFull", Num(max)) : Say("SumTo", Num(plan.Final)))));
        }
        else if (plan.Claimed < max)
        {
            sum.Text = Loc("NothingFits");
        }

        head.Children.Add(sum);
        if (lines.Count > 0)
        {
            Grid names = Line(bars);
            names.Margin = new Thickness(0, 0, 0, 3);
            string[] keys = { "Mission", "Progress", "Points", "Effort", "When" };
            for (int i = 0; i < keys.Length; i++)
            {
                TextBlock name = Text(Loc("Col." + keys[i]), "Brush.TextMuted", 12);
                name.HorizontalAlignment = i < 2 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                Put(names, name, i + 1);
            }

            head.Children.Add(names);
        }

        _planHead.Child = head;
        var rows = new StackPanel();
        double words = room - 18 - Edge - Line(bars).ColumnDefinitions.Sum(c => c.Width.IsAbsolute ? c.Width.Value : 0) - 10;
        int stand = plan.Claimed;
        foreach (PlanRow r in lines)
        {
            rows.Children.Add(PlanLine(r, now, words, bars));
            foreach (WeeklyReward reached in Aion2Missions.Rewards.Where(w => w.Points > stand && w.Points <= r.StandAfter))
            {
                rows.Children.Add(Milestone(reached, room));
            }

            stand = r.StandAfter;
        }

        if (plan.Claimed >= max && lines.Count == 0)
        {
            FrameworkElement check = OnTint(Icon("check", 30, "Brush.Heal", 3), "Brush.Heal", 28, 56, 56, 0.2);
            TextBlock full = Text(Say("AllFull", Num(max)), "Brush.Text", 17, true);
            full.Margin = new Thickness(0, 14, 0, 0);
            check.HorizontalAlignment = full.HorizontalAlignment = HorizontalAlignment.Center;
            rows.Children.Add(new StackPanel { Margin = new Thickness(18, 90, 0, 90), Children = { check, full } });
        }

        _planRows.Content = rows;
        _planFoot.Child = Foot(plan, now);
    }

    /// <summary>The columns of the plan: symbol, mission, progress, points, how long, when.</summary>
    private static Grid Line(bool bars) => Columns(46, -1, bars ? 200 : 106, 90, 140, 106);

    private static FrameworkElement PlanLine(PlanRow r, DateTime now, double room, bool bars)
    {
        Grid line = Line(bars);
        line.MinHeight = 44;
        line.Margin = new Thickness(18, 1, 0, 0);
        Put(line, Symbol(r.Mission, 34), 0);

        // the game's own words; what is too long for the line gets a second one
        string language = Texts.Language;
        TextBlock text = Text(r.Step.TextIn(language), "Brush.Text", 14.5, true);
        if (WidthOf(text) > room)
        {
            text.FontSize = 13.5;
            text.TextWrapping = TextWrapping.Wrap;
            text.TextTrimming = TextTrimming.None;
        }

        TextBlock small = Text("", "Brush.TextMuted", 12);
        var tab = new Run(Aion2Missions.TabName(r.Mission.Tab, language) + " · ");
        small.Inlines.Add(tab);
        small.Inlines.Add(new Run(r.Step.TitleIn(language)));
        if (!r.Mission.Weekly)
        {
            small.Inlines.Add(new Run("   " + Loc("Once")) { Foreground = ChecklistTable.Blue, FontWeight = FontWeights.SemiBold });
            if (WidthOf(small) > room)
            {
                small.Inlines.Remove(tab); // the symbol tells it too
            }
        }

        Put(line, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 10, 4), Children = { text, small } }, 1);

        Grid progress = Columns(bars ? 105 : 0, -1);
        bool done = r.State == PlanState.Waiting;
        if (bars)
        {
            Grid bar = Bar((double)r.Count / r.Target, done ? "Brush.Heal" : "Brush.Accent", 6);
            bar.Width = 96;
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            Put(progress, bar, 0);
        }

        TextBlock counter = Text("", "Brush.TextMuted", 13);
        var count = new Run(Num(Math.Min(r.Count, r.Target))) { FontWeight = FontWeights.SemiBold };
        count.SetResourceReference(TextElement.ForegroundProperty, "Brush.Text");
        counter.Inlines.Add(count);
        counter.Inlines.Add(new Run(" / " + Target(r)));
        Put(progress, new Fitted(counter), 1);
        Put(line, progress, 2);

        TextBlock points = Number("+" + Num(r.Points), 18), then = Text(Say("Then", Num(r.StandAfter)), "Brush.TextMuted", 12);
        points.HorizontalAlignment = then.HorizontalAlignment = HorizontalAlignment.Right;
        Put(line, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { points, then } }, 3);

        TextBlock effort = Text(Effort(r), done || r.Passive || r.With ? "Brush.Heal" : "Brush.Text", 13, done);
        effort.HorizontalAlignment = HorizontalAlignment.Right;
        Put(line, new Fitted(effort) { Margin = new Thickness(8, 0, 0, 0) }, 4);
        TextBlock when = Text(done ? Loc("Now") : r.When is { } at ? ChecklistTable.When(at, now) : Texts["Timetable.Always"], r.When is null ? "Brush.TextMuted" : "Brush.Accent", 13, r.When is not null);
        when.HorizontalAlignment = HorizontalAlignment.Right;
        Put(line, new Fitted(when) { Margin = new Thickness(8, 0, 0, 0) }, 5);
        return new Grid { Children = { RowLine(), line } };
    }

    /// <summary>The place where the plan reaches the next step of the reward.</summary>
    private static FrameworkElement Milestone(WeeklyReward reward, double room)
    {
        Color panel = Tone("Brush.Panel"), green = Tone("Brush.Heal");
        var ground = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        ground.GradientStops.Add(new GradientStop(ThemeManager.Mix(panel, green, 0.36), 0));
        ground.GradientStops.Add(new GradientStop(ThemeManager.Mix(panel, green, 0.12), 0.6));
        ground.GradientStops.Add(new GradientStop(panel, 1));
        TextBlock words = Text(Say("Reached", Num(reward.Points)), "Brush.Text", 15, true);
        words.Foreground = Ink("Brush.Heal");
        words.Margin = new Thickness(8, 0, 16, 1);
        FrameworkElement things = Things(reward, 24, 14, true, true);
        if (WidthOf(things) + WidthOf(words) + 60 > room)
        {
            things = Things(reward, 24, 14, false, true);
        }

        return new Border { Height = 38, Background = Fixed(ground), Padding = new Thickness(25, 0, 0, 0), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { Check(), words, things } } };
    }

    /// <summary>What no longer works out this week and why, and where the numbers come from.</summary>
    private static FrameworkElement Foot(WeekPlan plan, DateTime now)
    {
        TextBlock text = Text("", "Brush.TextMuted", 12.5);
        text.TextWrapping = TextWrapping.Wrap;
        string language = Texts.Language;
        // a boss has its name in the title of its mission
        string Name(PlanRow r) => (r.Mission is { Kind: "KillNpc", Tab: "Abyss" } ? Regex.Replace(r.Step.TitleIn(language), @"\s+[IVXⅠ-Ⅻ]+$", "") + (r.Target > 1 ? $" ({r.Target}×)" : "") : r.Step.TextIn(language)) + (r.When is { } at ? $" ({ChecklistTable.When(at, now)})" : "");
        List<PlanRow> over = plan.Rows.Where(r => r.State == PlanState.Blocked && r.Why != "unknown").ToList(), unknown = plan.Rows.Where(r => r.State == PlanState.Blocked && r.Why == "unknown").ToList();
        if (over.Count > 0)
        {
            var first = new Run(Say("NotBefore", Day(plan.Reset))) { FontWeight = FontWeights.SemiBold };
            first.SetResourceReference(TextElement.ForegroundProperty, "Brush.TextSubtle");
            text.Inlines.Add(first);
            text.Inlines.Add(new Run(" " + string.Join(Marks.Comma, over.Select(Name)) + Marks.Stop + (over.Any(r => r.Why == "rare") ? " " + Loc("Rare") : "")));
            text.Inlines.Add(new LineBreak());
        }

        if (unknown.Count > 0)
        {
            text.Inlines.Add(new Run(Say("Unknown", string.Join(Marks.Comma, unknown.Select(Name)))));
            text.Inlines.Add(new LineBreak());
        }

        text.Inlines.Add(new Run(Loc("Note")));
        text.Margin = new Thickness(18, 9, 0, 10);
        return new Grid { Children = { RowLine(), text } };
    }

    // ---------------------------------------------------------------- what else gives points

    private void ShowOthers()
    {
        if (_shown is not { HasData: true } plan)
        {
            return;
        }

        DateTime now = DateTime.Now;
        List<PlanRow> weekly = plan.Rows.Where(r => r.State == PlanState.Spare && r.Mission.Weekly).ToList(), season = plan.Rows.Where(r => r.State == PlanState.Spare && !r.Mission.Weekly).ToList();
        int all = weekly.Count + season.Count, most = Wide && _othersRows.ActualHeight > 0 ? Math.Max(2, (int)((RoomForOthers() - 2 * GroupHead) / SideRow)) : 16;
        bool every = _every || most >= all;
        int ofWeek = every ? weekly.Count : Math.Min(weekly.Count, Math.Max(most - season.Count, (int)Math.Ceiling(most * 0.56))), ofSeason = every ? season.Count : Math.Min(season.Count, most - ofWeek);

        Grid head = Columns(0, -1);
        head.Margin = new Thickness(18, 0, 0, 4);
        head.MinHeight = 30;
        Put(head, Text(Loc("Others"), "Brush.Text", 17, true), 0);
        TextBlock number = Text(Say("OthersCount", all), "Brush.TextMuted", 12.5);
        number.HorizontalAlignment = HorizontalAlignment.Right;
        Put(head, new Fitted(number) { Margin = new Thickness(12, 1, 0, 0) }, 1);
        _othersHead.Child = head;

        var rows = new StackPanel();
        void Add(string title, string? sub, IEnumerable<PlanRow> part)
        {
            bool first = true;
            foreach (PlanRow r in part)
            {
                if (first)
                {
                    TextBlock name = Text("", "Brush.TextMuted", 12.5);
                    var words = new Run(title) { FontWeight = FontWeights.SemiBold, FontSize = 13 };
                    words.SetResourceReference(TextElement.ForegroundProperty, "Brush.Accent");
                    name.Inlines.Add(words);
                    if (sub is not null)
                    {
                        name.Inlines.Add(new Run("   " + sub));
                    }

                    name.Margin = new Thickness(18, 0, 0, 0);
                    rows.Children.Add(new Border { Height = GroupHead, Child = name });
                }

                rows.Children.Add(OtherLine(r, now, !first));
                first = false;
            }
        }

        Add(Loc("EveryWeek"), null, weekly.Take(ofWeek));
        Add(Loc("InSeason"), Loc("CountsToo"), season.Take(ofSeason));
        _othersRows.Content = rows;
        if (most >= all)
        {
            _othersMore.Child = null;
            return;
        }

        TextBlock more = Link(_every ? Texts["Wallet.Less"] : Say("ShowAll", all), () =>
        {
            _every = !_every;
            _othersRows.ScrollToTop();
            ShowOthers();
        });
        more.HorizontalAlignment = HorizontalAlignment.Center;
        more.Margin = new Thickness(0, 7, 0, 10);
        _othersMore.Child = more;
    }

    /// <summary>The height the list of the other missions has at most: the card without its head and the link below.</summary>
    private double RoomForOthers() => _body.RowDefinitions.Count == 0 ? Math.Max(0, _body.ActualHeight - 12 - 34 - 38) : 0;

    private static FrameworkElement OtherLine(PlanRow r, DateTime now, bool line)
    {
        Grid row = Columns(40, -1, 0);
        row.MinHeight = SideRow;
        row.Margin = new Thickness(16, 0, 0, 0);
        Put(row, Symbol(r.Mission, 28), 0);
        TextBlock text = Text("", "Brush.Text", 13);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new Thickness(0, 3, 10, 3);
        text.Inlines.Add(new Run(r.Step.TextIn(Texts.Language)));
        if (!Costly(r))
        {
            var count = new Run($"   {Num(Math.Min(r.Count, r.Target))}\u00A0/\u00A0{Target(r).Replace(' ', '\u00A0')}") { FontSize = 12 };
            count.SetResourceReference(TextElement.ForegroundProperty, "Brush.TextMuted");
            text.Inlines.Add(count);
        }

        Put(row, text, 1);
        TextBlock points = Number("+" + Num(r.Points), 15, "Brush.Text");
        points.HorizontalAlignment = HorizontalAlignment.Right;
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { points } };
        if ((r.When is { } at ? ChecklistTable.When(at, now) : Effort(r)) is { Length: > 0 } how)
        {
            TextBlock small = Text(how, r.When is not null ? "Brush.Accent" : r.Passive || r.With ? "Brush.Heal" : "Brush.TextMuted", 12, r.When is not null);
            small.HorizontalAlignment = HorizontalAlignment.Right;
            right.Children.Add(small);
        }

        Put(row, right, 2);
        return line ? new Grid { Children = { RowLine(), row } } : row;
    }

    /// <summary>Extract ten arcana, craft one: it costs arcana, not time, and the game counts only that it is done, not the ten.</summary>
    private static bool Costly(PlanRow r) => r.Mission.Kind == "ArcanaExtract";

    /// <summary>How long it takes; empty where nobody can say it: what costs arcana, and of the season's missions a given dungeon at a given difficulty, players of a high rank, half a million Abyss Points.</summary>
    private static string Effort(PlanRow r) => r.State == PlanState.Waiting ? Loc("Collect") : r.Passive ? Loc("Along") : r.With ? Loc("With") : Costly(r) || r.Mission is { Weekly: false, Kind: "ClearAchievement" or "KillPCAbyssGrade" or "GetItem" } ? "" : "~" + Duration(r.Minutes);

    private static string Target(PlanRow r) => r.Passive ? Say("Mins", Num(r.Target)) : Num(r.Target);

    /// <summary>The game's symbol of what the mission is about; it is drawn for a dark ground.</summary>
    private static FrameworkElement Symbol(SeasonMission mission, double size)
    {
        RoundedBox symbol = PictureBox(AssetStore.Path("aion2", "season", mission.Symbol + ".png"), size, 8);
        symbol.HorizontalAlignment = HorizontalAlignment.Left;
        if (!ThemeManager.IsDark(Tone("Brush.Panel")))
        {
            symbol.Background = Solid(Color.FromRgb(0x22, 0x31, 0x3D));
        }

        return symbol;
    }

    /// <summary>For the pictures: another character, another time, all the other missions.</summary>
    internal void ChooseForRender(string? character, string? minutes, string? every)
    {
        _picked = character;
        _budget = int.TryParse(minutes, out int m) ? m : 0;
        _every = every == "1";
    }
}
