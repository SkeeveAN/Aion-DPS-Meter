using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Data;
using AionDPS.History;
using AionDPS.Update;

namespace AionDPS.Ui;

/// <summary>
/// The checklist of all characters as a page: a column per character, a line per content (energy, daily, weekly, what they own). On top, in the same columns, what counts
/// for the whole account and the time to the next resets. Red is what is being lost: a full counter whose next refill brings nothing. Every column has a fixed width: a wider
/// window shows more characters, never larger ones, and what has no room is reached by scrolling the characters' columns sideways.
/// </summary>
internal static class ChecklistTable
{
    /// <summary>The places of the upper block.</summary>
    private const int SharedPlaces = 5;

    /// <summary>The width of the names on the left, of a character's column (as narrow as its words allow, so that many characters stand side by side); a place of the upper block has the same width and so stands on a column.</summary>
    internal const double NamesWidth = 272;
    private const double ColumnWidth = 156, Inside = 10;

    private const double HeadHeight = 58, GroupHeight = 30, RowHeight = 62, SumHeight = 35;

    /// <summary>The hidden lines are listed under the table (kept when the page is drawn again).</summary>
    private static bool _showHidden = Environment.GetEnvironmentVariable("AIONDPS_CHECKLIST_HIDDEN") == "1"; // set by the picture mode

    /// <summary>Below this level nothing of the table is open to a character (the Shugofesta begins at 13): it stands in the line under the table.</summary>
    private const int SmallBelow = 13;

    /// <summary>How far the columns are scrolled to the side: kept when the page is drawn again.</summary>
    private static double _aside;

    /// <summary>What stands in one place of the table, and whether there is still something to do.</summary>
    private sealed record Cell(FrameworkElement View, bool Open);

    private static LocalizationManager Loc => LocalizationManager.Instance;

    private static string Say(string key, params object[] values) => string.Format(CultureInfo.CurrentCulture, Loc["Checklist." + key], values);

    private static string Digits(long value) => value.ToString("N0", CultureInfo.CurrentCulture);

    /// <param name="choose">Opens the page of one character.</param>
    /// <param name="reordered">The characters were dragged into another order.</param>
    /// <param name="redraw">Draws the page again (another choice in its head).</param>
    /// <param name="bar">The bar at the foot of the window that moves the characters' columns to the side.</param>
    internal static UIElement Build(Action<string> choose, Action reordered, Action redraw, ScrollBar bar)
    {
        DateTime now = DateTime.Now;
        List<TicketCharacter> all = CharacterOrder.Sort(Aion2Tickets.Snapshot());
        List<TicketCharacter> read = all.Where(c => c.Tickets.Count > 0).ToList();
        string? current = Aion2Tickets.CurrentName;
        bool Small(TicketCharacter c) => c.Level is > 0 and < SmallBelow && c.Name != current;
        List<TicketCharacter> shown = read.Where(c => !Small(c)).ToList();
        if (shown.Count == 0)
        {
            shown = read;
        }

        var page = new StackPanel { Margin = new Thickness(4, 0, 4, 0), HorizontalAlignment = HorizontalAlignment.Left };
        bool onlyOpen = MeterSettings.Load().ChecklistOnlyOpen;
        page.Children.Add(Head(onlyOpen, redraw));
        if (shown.Count == 0)
        {
            TextBlock empty = HubLook.Text(Loc["Checklist.Empty"], "Brush.TextMuted", 13);
            empty.TextWrapping = TextWrapping.Wrap;
            page.Children.Add(HubLook.Card(empty));
            return page;
        }

        Dictionary<string, List<ChecklistRow>> rows = shown.ToDictionary(c => c.Name, c => ChecklistRows.Build(c, c.SavedAt.ToLocalTime(), now, Premium(c), Loc.Language));
        // the shared counters stand on top once; with characters of two accounts they are lines of the table like the others
        bool oneAccount = shown.Select(c => c.Account).Where(a => !string.IsNullOrEmpty(a)).Distinct().Count() <= 1;
        page.Children.Add(Shared(shown, rows, now, oneAccount, out int places));
        // both blocks end at the same line: at the last character, or at the last place of the upper block when there are fewer characters
        int columns = Math.Max(shown.Count, places);
        page.MaxWidth = NamesWidth + columns * ColumnWidth;
        page.Children.Add(Table(shown, columns, rows, now, current, oneAccount, onlyOpen, choose, reordered, redraw, bar));
        AddNames(page, Say("Small", SmallBelow), read.Except(shown), choose);
        AddNames(page, Loc["Checklist.NotSeen"], all.Except(read), choose);
        return page;
    }

    private static bool Premium(TicketCharacter c) => Aion2Tickets.HasPremium(c, DateTime.UtcNow) != false;

    // ───────────────────────────── the frame ─────────────────────────────

    private static UIElement Head(bool onlyOpen, Action redraw)
    {
        void Set(bool on)
        {
            MeterSettings settings = MeterSettings.Load();
            settings.ChecklistOnlyOpen = on;
            settings.Save();
            redraw();
        }

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12), LastChildFill = false };
        TextBlock title = HubLook.Text(Loc["Hub.Dash.TodoTitle"], "Brush.Text", 20, true);
        head.Children.Add(title);
        Border choice = HubLook.Switch(new (string, bool, Action, string?)[]
        {
            (Loc["Assist.ShowAll"], !onlyOpen, () => Set(false), null),
            (Loc["Checklist.OnlyOpen"], onlyOpen, () => Set(true), null),
        }, 13);
        DockPanel.SetDock(choice, Dock.Right);
        head.Children.Add(choice);
        return head;
    }

    /// <summary>The names on the left and the columns on the right: both of a fixed width, the same in the upper block and the table, so they stand under each other.</summary>
    private static Grid Split(FrameworkElement left, FrameworkElement right)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(NamesWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        HubLook.Put(grid, left, 0);
        HubLook.Put(grid, right, 1);
        return grid;
    }

    /// <summary>Equal columns, one per character.</summary>
    private static Grid Lane(int columns)
    {
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        for (int i = 0; i < columns; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ColumnWidth) });
        }

        return grid;
    }

    private static RoundedBox Block(UIElement content)
    {
        var block = new RoundedBox { CornerRadius = new CornerRadius(HubLook.CardRadius), Child = content, Margin = new Thickness(0, 0, 0, HubLook.CardGap) };
        block.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        return block;
    }

    /// <summary>The columns: what has no room is reached by scrolling to the side. The wheel belongs to the page (with Shift to the columns).</summary>
    internal sealed class SideScroll : ScrollViewer
    {
        /// <param name="bar">The bar that moves the columns: it stands outside of the page that scrolls down, so it is always in sight. Without one the bar is under the columns.</param>
        public SideScroll(StackPanel lanes, ScrollBar? bar = null)
        {
            lanes.HorizontalAlignment = HorizontalAlignment.Left;
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            HorizontalScrollBarVisibility = bar is null ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
            Focusable = false;
            Content = lanes;
            if (bar is null)
            {
                return;
            }

            bool placed = false;
            void Pulled(object sender, RoutedPropertyChangedEventArgs<double> e) => ScrollToHorizontalOffset(e.NewValue);
            ScrollChanged += (_, e) =>
            {
                bar.Visibility = ScrollableWidth > 0 ? Visibility.Visible : Visibility.Collapsed;
                (bar.Maximum, bar.ViewportSize, bar.LargeChange, bar.SmallChange) = (ScrollableWidth, ViewportWidth, ViewportWidth, ColumnWidth);
                if (placed)
                {
                    _aside = bar.Value = e.HorizontalOffset;
                }
            };
            Loaded += (_, _) =>
            {
                ScrollToHorizontalOffset(_aside);
                UpdateLayout();
                placed = true;
                bar.Value = HorizontalOffset;
                bar.ValueChanged += Pulled;
            };
            Unloaded += (_, _) => bar.ValueChanged -= Pulled;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Shift && ScrollableWidth > 0)
            {
                ScrollToHorizontalOffset(HorizontalOffset - e.Delta);
                e.Handled = true;
            }
        }
    }

    // ───────────────────────────── on top: for all characters together ─────────────────────────────

    private static UIElement Shared(List<TicketCharacter> shown, Dictionary<string, List<ChecklistRow>> rows, DateTime now, bool oneAccount, out int places)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 10, 0) };
        words.Children.Add(new Fitted(HubLook.Text(Loc["Checklist.Shared"], "Brush.Text", 15, true)));
        words.Children.Add(new Fitted(HubLook.Text(Loc["Checklist.SharedSub"], "Brush.TextMuted", 12)));
        if (oneAccount && shown.Where(c => EndOf(c, Aion2Tickets.PremiumId) is not null).MaxBy(c => c.SavedAt) is { } member)
        {
            // the membership belongs to the account: once, under the words of the block (with characters of two accounts it is a line of the table)
            var premium = new DockPanel { Margin = new Thickness(0, 10, 0, 0), ToolTip = Loc["Checklist.Premium"] };
            var crown = new Border { Child = HubLook.Icon("crown", 24, "Brush.Accent", 1.6), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            premium.Children.Add(crown);
            var about = new StackPanel();
            about.Children.Add(new Fitted(HubLook.Text(Loc["Checklist.Premium"], "Brush.Text", 13, true)));
            about.Children.Add(RunsOut(member, Aion2Tickets.PremiumId, now).View);
            premium.Children.Add(about);
            words.Children.Add(premium);
        }

        Grid lane = Lane(SharedPlaces);
        lane.Height = oneAccount ? 116 : 60; // with two accounts only the times of the resets are left: a low bar with one beside the other
        int at = 0;
        void Add(FrameworkElement icon, string name, string sub, FrameworkElement below)
        {
            var place = new DockPanel { Margin = new Thickness(Inside, 9, Inside, 10) };
            // the name has the whole width of the column; the picture stands under it, beside the rest
            var title = new Fitted(HubLook.Text(name, "Brush.Text", 15, true)) { ToolTip = name, Height = 21, HorizontalAlignment = HorizontalAlignment.Left };
            DockPanel.SetDock(title, Dock.Top);
            place.Children.Add(title);
            if (sub.Length > 0)
            {
                var head = new DockPanel { Height = 26, Margin = new Thickness(0, 0, 0, 3) };
                (icon.Width, icon.Height, icon.Margin) = (24, 24, new Thickness(0, 0, 6, 0));
                head.Children.Add(icon);
                head.Children.Add(new Fitted(HubLook.Text(sub, "Brush.TextMuted", 12)) { VerticalAlignment = VerticalAlignment.Center });
                DockPanel.SetDock(head, Dock.Top);
                place.Children.Add(head);
            }
            else
            {
                (icon.Width, icon.Margin, icon.VerticalAlignment) = (24, new Thickness(0, 4, 8, 0), VerticalAlignment.Top);
                place.Children.Add(icon);
            }

            below.VerticalAlignment = VerticalAlignment.Top;
            place.Children.Add(below);
            HubLook.Put(lane, place, at++);
        }

        if (oneAccount)
        {
            // the character that can do the most speaks for the account (the numbers are the newest reading of any of them)
            TicketCharacter first = shown.MaxBy(c => c.Level)!;
            foreach ((int id, string icon) in SharedTickets)
            {
                if (Aion2Tickets.Find(id) is { } def)
                {
                    Add(Symbol(icon, 32), def.ShortIn(Loc.Language), Refill(def), Ticket(first, rows[first.Name], id, now).View);
                }
            }
        }

        // the gathering limit is one for the whole server; with characters of several servers it is a line of the table
        if (oneAccount && OneServer(shown) && rows.Values.SelectMany(r => r).FirstOrDefault(r => r.Key == "daily:gather") is { } gather)
        {
            Add(Picture(AssetStore.Path("aion2", "season", "gather.png"), 32), gather.Label, Say("PerDay", Digits(gather.Cap)), Progress(gather.Used, gather.Cap).View);
        }

        var resets = new StackPanel();
        foreach ((string key, DateTime? next) in new[] { ("DailyNew", DailyReset(now)), ("WeeklyNew", WeeklyReset(now)) })
        {
            if (next is { } time)
            {
                var line = new StackPanel { ToolTip = When(time, now), Background = Brushes.Transparent, Margin = new Thickness(0, 1, 0, 2) };
                line.Children.Add(new Fitted(HubLook.Text(Loc["Checklist." + key], "Brush.TextMuted", 12)));
                line.Children.Add(HubLook.Number(Left(time - now), 15, "Brush.Text"));
                if (oneAccount)
                {
                    resets.Children.Add(line);
                }
                else
                {
                    line.Margin = new Thickness(Inside, 0, Inside, 0);
                    line.VerticalAlignment = VerticalAlignment.Center;
                    HubLook.Put(lane, line, at++);
                }
            }
        }

        if (resets.Children.Count > 0)
        {
            Add(new Border { Child = HubLook.Icon("clock", 24, "Brush.TextMuted", 1.5) }, Loc["Checklist.Resets"], "", resets);
        }

        for (int empty = SharedPlaces; empty > at; empty--)
        {
            lane.ColumnDefinitions.RemoveAt(empty - 1);
        }

        places = at;
        var lanes = new StackPanel();
        lanes.Children.Add(lane);
        return Block(Split(words, new SideScroll(lanes)));
    }

    private static readonly (int Id, string Icon)[] SharedTickets = { (1, "shugofesta"), (8, "invasion"), (ChecklistRows.DailyDungeonTicket, "dailydungeon") };

    private static bool OneServer(List<TicketCharacter> shown) => shown.Select(c => c.ServerId).Distinct().Count() <= 1;

    private static DateTime? DailyReset(DateTime now) => Aion2Tickets.Find(4) is { } def ? Aion2Tickets.NextReset(def, now) : null;

    private static DateTime? WeeklyReset(DateTime now) => Aion2Tickets.Find(ChecklistRows.DailyDungeonTicket) is { } def ? Aion2Tickets.NextReset(def, now) : null;

    // ───────────────────────────── the table ─────────────────────────────

    private static UIElement Table(List<TicketCharacter> shown, int columns, Dictionary<string, List<ChecklistRow>> rows, DateTime now, string? current, bool oneAccount, bool onlyOpen, Action<string> choose, Action reordered, Action redraw, ScrollBar bar)
    {
        string language = Loc.Language;
        var labels = new StackPanel();
        var lanes = new StackPanel();
        // the character that is played, else the one that was played last
        string marked = shown.FirstOrDefault(c => c.Name == current)?.Name ?? shown.MaxBy(c => c.SavedAt)!.Name;

        var corner = new Border { Height = HeadHeight };
        corner.SetResourceReference(Border.BackgroundProperty, "Brush.Tile");
        labels.Children.Add(corner);
        Grid heads = Lane(columns);
        heads.Height = HeadHeight;
        var ground = new Border();
        ground.SetResourceReference(Border.BackgroundProperty, "Brush.Tile");
        Grid.SetColumnSpan(ground, heads.ColumnDefinitions.Count);
        heads.Children.Add(ground);
        for (int i = 0; i < shown.Count; i++)
        {
            HubLook.Put(heads, Who(shown[i], shown[i].Name == marked, shown[i].Name == current, now, choose, reordered), i);
        }

        lanes.Children.Add(heads);

        (string Title, string Sub)? group = null;
        void Group(string title, string sub) => group = (title, sub);

        List<string> hidden = MeterSettings.Load().ChecklistHidden;
        var away = new List<(string Key, FrameworkElement Icon, string Name)>();
        void Line(string key, FrameworkElement icon, string name, string? sub, Func<TicketCharacter, Cell> cell, long? sum = null, string? sumTip = null, bool low = false)
        {
            if (hidden.Contains(key))
            {
                away.Add((key, icon, name));
                return;
            }

            List<Cell> cells = shown.Select(cell).ToList();
            if (onlyOpen && !cells.Any(c => c.Open))
            {
                return;
            }

            if (group is { } title)
            {
                // the heading of a group comes with its first line, so an empty group has none
                group = null;
                StackPanel words = HubLook.Heading(title.Title, title.Sub, 13);
                ((TextBlock)words.Children[0]).SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
                ((TextBlock)words.Children[1]).FontSize = 12;
                var held = new Viewbox { Child = words, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(16, 6, 6, 0) };
                labels.Children.Add(Lined(held, GroupHeight));
                lanes.Children.Add(Lined(new Grid(), GroupHeight));
            }

            bool tall = sum is null && !low;
            double height = tall ? RowHeight : SumHeight;
            var label = new DockPanel { Margin = new Thickness(16, 0, 14, 0) };
            Border eye = HubLook.HeadIcon("eyeoff", Loc["Checklist.HideLine"], () => Hide(key, true, redraw), size: 16);
            eye.Visibility = Visibility.Collapsed; // takes no room from the name until it is needed
            DockPanel.SetDock(eye, Dock.Right);
            label.Children.Add(eye);
            icon.Margin = new Thickness(tall ? 0 : 4, 0, tall ? 12 : 16, 0);
            label.Children.Add(icon);
            if (sum is { } total)
            {
                TextBlock number = HubLook.Number(Digits(total), 16);
                number.Margin = new Thickness(8, 0, 0, 0);
                number.ToolTip = sumTip;
                DockPanel.SetDock(number, Dock.Right);
                label.Children.Add(number);
            }

            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (sum is not null && name.Length > 18)
            {
                // the sum stands beside it: a long name takes two small lines instead of being cut
                TextBlock two = HubLook.Text(name, "Brush.Text", 12.5, true);
                (two.TextWrapping, two.LineHeight, two.LineStackingStrategy, two.MaxHeight, two.ToolTip) = (TextWrapping.Wrap, 15, LineStackingStrategy.BlockLineHeight, 30, name);
                names.Children.Add(two);
            }
            else
            {
                names.Children.Add(new Fitted(HubLook.Text(name, "Brush.Text", 15, true)) { ToolTip = name });
            }

            if (sub is { Length: > 0 })
            {
                names.Children.Add(new Fitted(HubLook.Text(sub, "Brush.TextMuted", 12)) { ToolTip = sub });
            }

            label.Children.Add(names);
            Grid labelLine = Lined(label, height);
            labelLine.Background = Brushes.Transparent; // the eye comes with the mouse anywhere on the words of the line
            labelLine.MouseEnter += (_, _) => eye.Visibility = Visibility.Visible;
            labelLine.MouseLeave += (_, _) => eye.Visibility = Visibility.Collapsed;
            labels.Children.Add(labelLine);

            Grid lane = Lane(shown.Count);
            for (int i = 0; i < shown.Count; i++)
            {
                cells[i].View.VerticalAlignment = VerticalAlignment.Center;
                cells[i].View.Opacity = onlyOpen && !cells[i].Open ? 0.35 : 1;
                var place = new Border { Padding = new Thickness(Inside, 0, Inside, 0), Child = cells[i].View };
                if (shown[i].Name == marked)
                {
                    place.Background = HubLook.Alpha(Color.FromRgb(0x5C, 0xB8, 0xFF), 0x0D);
                }

                HubLook.Put(lane, place, i);
            }

            lanes.Children.Add(Lined(lane, height));
        }

        TicketDef? odyle = Aion2Tickets.Find(Aion2Tickets.OdyleId);
        if (odyle is not null)
        {
            bool quai = shown.Any(Premium);
            Group(Loc["Checklist.Energy"], Say("EveryHours", Aion2Tickets.OdyleStep, Aion2Tickets.OdyleHours));
            Line("odyle", Picture(AssetStore.Path("aion2", "items", "icons", "Icon_Item_Odenergy_A_001.png"), 32), odyle.ShortIn(language), Say(quai ? "CapQuai" : "Cap", quai ? odyle.SubscribeMax : odyle.Max), c => Odyle(c, odyle, now));
        }

        string dailyAt = DailyReset(now) is { } daily ? Say("New", When(daily, now)) : "";
        string weeklyAt = WeeklyReset(now) is { } weekly ? Say("New", When(weekly, now)) : "";
        void TicketLine(int id, string icon)
        {
            if (Aion2Tickets.Find(id) is { } def)
            {
                Line("ticket:" + id, Symbol(icon, 32), def.ShortIn(language), Refill(def), c => Ticket(c, rows[c.Name], id, now));
            }
        }

        Group(Loc["Checklist.Daily"], dailyAt);
        if (!oneAccount)
        {
            TicketLine(1, "shugofesta");
            TicketLine(8, "invasion");
        }

        TicketLine(4, "nightmare");
        // the mandatory tasks have a reset of their own (09:00 on the German clock)
        DateTime duties = Aion2Tickets.LastMissionsReset(now).AddDays(1);
        Line("daily:missions", Symbol("duties", 32), Loc["Checklist.Duties"], Say("PerDay", Aion2Tickets.MissionsPerDay) + " · " + Say("New", When(duties, now)), c => Count(c, rows[c.Name].Where(r => r.Key == "daily:missions"), "daily:missions"));

        // the plain counters: low lines with the number only; the name comes from the row of any character
        void Low(string key, FrameworkElement icon)
        {
            if (shown.SelectMany(c => rows[c.Name]).FirstOrDefault(r => r.Key == key) is { } any)
            {
                Line(key, icon, any.Label, null, c => Plain(c, rows[c.Name], key), low: true);
            }
        }

        FrameworkElement Season(string name) => Picture(AssetStore.Path("aion2", "season", name + ".png"), 24);
        FrameworkElement Wallet(string name) => Picture(AssetStore.Path("aion2", "wallet", name + ".png"), 24);
        Low("daily:supply", Wallet("supply"));
        Low("daily:kinah", Wallet("coin_free"));
        if (!oneAccount || !OneServer(shown))
        {
            Low("daily:gather", Season("gather"));
        }

        Group(Loc["Checklist.Weekly"], weeklyAt);
        if (!oneAccount)
        {
            TicketLine(ChecklistRows.DailyDungeonTicket, "dailydungeon");
        }

        TicketLine(80000001, "ascension");
        Line("corridors", Symbol("corridors", 32), Loc["Checklist.AllCorridors"], Say("New", When(ChecklistManual.NextCorridorReset(now), now)), c => Count(c, rows[c.Name].Where(r => r.Key.StartsWith("corridor:", StringComparison.Ordinal)), "corridor:entries"));
        if (Aion2Missions.EventRunning(DateTime.UtcNow))
        {
            Line("events", Symbol("events", 32), Loc["Checklist.EventAll"], Say("PerWeek", Aion2Missions.EventTargets.Length), c =>
            {
                List<ChecklistRow> events = rows[c.Name].Where(r => r.Key.StartsWith("weekly:event", StringComparison.Ordinal)).ToList();
                return Progress(events.Count(r => r.Used >= r.Cap), events.Count);
            });
        }

        Low("weekly:points", Wallet("season"));
        Low("weekly:supply", Wallet("supply"));
        Low("weekly:transcendence", Season("transcendence"));
        Low("weekly:shugofesta", Symbol("shugofesta", 24));
        Low("weekly:bosses", Season("boss"));
        Low("weekly:odyle", Season("gather"));
        Low("weekly:monsters", Season("monsters"));
        foreach ((int kind, _, _, _) in Aion2Limits.Arena)
        {
            Low("weekly:arena" + kind, Season("arena"));
        }

        Group(Loc["Checklist.DaevaPass"], weeklyAt);
        foreach (Aion2Tickets.PassDef pass in Aion2Tickets.Passes.Where(p => now < p.End && shown.Any(c => c.Tickets.ContainsKey(p.TicketId))))
        {
            // the pass of the season has the larger limit; the passes of the events come and go beside it
            string coin = pass.WeeklyLimit >= 50000 ? "icon_battlepass" : "icon_battlepass3";
            Line("pass:" + pass.TicketId, Picture(AssetStore.Path("aion2", "items", "icons", coin + ".png"), 32), pass.NameFor(shown[0].ServerId, language), Say("PassEnds", When(pass.End, now)), c => Pass(c, pass, now));
        }

        Group(Loc["Checklist.Subs"], "");
        if (!oneAccount && shown.Any(c => EndOf(c, Aion2Tickets.PremiumId) is not null))
        {
            Line("sub:premium", new Border { Width = 32, Child = HubLook.Icon("crown", 24, "Brush.Accent", 1.6) }, Loc["Checklist.Premium"], null, c => RunsOut(c, Aion2Tickets.PremiumId, now));
        }

        if (shown.Any(c => EndOf(c, Aion2Tickets.AutoLootId) is not null))
        {
            Line("sub:autoloot", Picture(AssetStore.Path("aion2", "items", "icons", "Icon_Ticket_Petpickup.png"), 32), Loc["Checklist.AutoLoot"], null, c => RunsOut(c, Aion2Tickets.AutoLootId, now));
        }

        if (!onlyOpen)
        {
            Group(Loc["Checklist.Owned"], Loc["Checklist.OwnedSub"]);
            int place = 0;
            foreach ((FrameworkElement icon, string name, Dictionary<string, long?> own, long account) in Owned(shown, language))
            {
                string? tip = account > 0 ? Loc["Checklist.StonesAccount"] + HubLook.Marks.Colon + Digits(account) : null;
                Line("own:" + ++place, icon, name, null, c => new Cell(own[c.Name] is { } v ? HubLook.Number(Digits(v), 16, v == 0 ? "Brush.TextDisabled" : "Brush.Text") : Unknown(), false), own.Values.Sum(v => v ?? 0) + account, tip);
            }
        }

        var table = new StackPanel();
        table.Children.Add(Split(labels, new SideScroll(lanes, bar)));
        if (away.Count > 0)
        {
            table.Children.Add(HiddenLines(away, redraw));
        }

        return Block(table);
    }

    private static void Hide(string key, bool hide, Action redraw)
    {
        MeterSettings settings = MeterSettings.Load();
        settings.ChecklistHidden.Remove(key);
        if (hide)
        {
            settings.ChecklistHidden.Add(key);
        }

        settings.Save();
        redraw();
    }

    /// <summary>The foot of the table: how many lines are hidden; a click lists them, each with an eye that brings it back.</summary>
    private static UIElement HiddenLines(List<(string Key, FrameworkElement Icon, string Name)> away, Action redraw)
    {
        var all = new StackPanel();
        var words = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0) };
        words.Children.Add(HubLook.Icon(_showHidden ? "chevron" : "next", 16, "Brush.TextMuted", 1.8));
        TextBlock count = HubLook.Text(Say("HiddenLines", away.Count), "Brush.TextMuted", 13, true);
        count.Margin = new Thickness(6, 0, 0, 0);
        count.VerticalAlignment = VerticalAlignment.Center;
        words.Children.Add(count);
        Grid head = Lined(words, SumHeight);
        head.Background = Brushes.Transparent;
        head.Cursor = Cursors.Hand;
        head.MouseLeftButtonUp += (_, _) =>
        {
            _showHidden = !_showHidden;
            redraw();
        };
        all.Children.Add(head);
        if (_showHidden)
        {
            var list = new WrapPanel { Margin = new Thickness(16, 0, 16, 8) };
            foreach ((string key, FrameworkElement icon, string name) in away)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 24, 2) };
                line.Children.Add(HubLook.HeadIcon("eye", Loc["Checklist.ShowLine"], () => Hide(key, false, redraw), size: 16));
                icon.Width = icon.Height = 20;
                icon.Margin = new Thickness(4, 0, 8, 0);
                line.Children.Add(icon);
                TextBlock text = HubLook.Text(name, "Brush.TextMuted", 14);
                text.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(text);
                list.Children.Add(line);
            }

            all.Children.Add(list);
        }

        return all;
    }

    /// <summary>A line of the table: its height, and the thin line above it.</summary>
    private static Grid Lined(UIElement content, double height)
    {
        var grid = new Grid { Height = height };
        grid.Children.Add(HubLook.RowLine());
        grid.Children.Add(content);
        return grid;
    }

    /// <summary>What the characters own. The storage of the account is counted once, in the sum only.</summary>
    private static IEnumerable<(FrameworkElement Icon, string Name, Dictionary<string, long?> Own, long Account)> Owned(List<TicketCharacter> shown, string language)
    {
        Dictionary<string, long?> Own(Func<string, long?> of) => shown.ToDictionary(c => c.Name, c => of(c.Name));
        FrameworkElement Coin(string kind) => Picture(AssetStore.Path("aion2", "wallet", $"coin_{kind}.png"), 24);
        string Item(int id, string fallback) => Aion2.Protocol.Aion2ItemNames.NameOf(id, language) ?? fallback;
        Aion2Kinah.Place? kinah = Aion2Kinah.AccountStorage();
        yield return (Coin("free"), Item(Aion2Kinah.UnboundId, "Kinah"), Own(n => Aion2Kinah.Get(n) is { } k ? k.Inventory.Unbound + k.CharacterStorage.Unbound : null), kinah?.Unbound ?? 0);
        yield return (Coin("bound"), Item(Aion2Kinah.BoundId, "Kinah"), Own(n => Aion2Kinah.Get(n) is { } k ? k.Inventory.Bound + k.CharacterStorage.Bound : null), kinah?.Bound ?? 0);
        List<WalletCharacter> ledger = WalletLog.Characters();
        yield return (Coin("ap"), Loc["Wallet.Ap"], Own(n => ledger.FirstOrDefault(w => w.Name == n) is { } w ? WalletLog.LastBalances(w.CharId)?[(int)WalletCurrency.AbyssPoints] : null), 0);
        yield return (Picture(Aion2Artwork.ItemIconPath(Aion2Stones.ItemId), 24), Item(Aion2Stones.ItemId, "Enhance Stone"), Own(n => Aion2Stones.Get(n) is { } s ? s.Inventory + s.CharacterStorage : null), Aion2Stones.AccountStorage() ?? 0);
        yield return (Symbol("cubekey", 24), ChecklistOverview.CubeName(Loc), Own(n => Aion2CubeKeys.Get(n) is { } k ? k.Valid + k.Storage : null), shown.Max(c => Aion2CubeKeys.Get(c.Name)?.Account ?? 0));

        // the coins of the shops: season, nightmare, Shugo Festa, Daeva Pass (at the end: a hidden line is remembered by its place); the name without ": Season 2", which would not fit
        var coins = shown.Select(c => Aion2Coins.Of(c.Name)).ToList();
        foreach (int coin in new[] { Aion2Coins.Current(Aion2Coins.Oath, coins), Aion2Coins.PhantasmalFragment, Aion2Coins.CenturyrootToken, Aion2Coins.Current(Aion2Coins.DaevaPass, coins) })
        {
            yield return (Picture(Aion2Artwork.ItemIconPath(coin), 24), Item(coin, "Coin").Split(':', '：')[0].Trim(), Own(n => Aion2Coins.Get(n, coin)), 0);
        }
    }

    /// <summary>The head of a column: a click opens the page of the character, dragging it moves the character.</summary>
    private static FrameworkElement Who(TicketCharacter c, bool marked, bool online, DateTime now, Action<string> choose, Action reordered)
    {
        string? className = ChecklistOverview.ClassOf(c);
        var line = new DockPanel { Margin = new Thickness(Inside, 0, 6, 0) };
        if (className is not null && new ClassIconConverter().Convert(className, typeof(ImageSource), null, CultureInfo.CurrentCulture) is ImageSource source)
        {
            var emblem = new Image { Source = source, Width = 32, Height = 32, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(emblem, BitmapScalingMode.HighQuality);
            line.Children.Add(emblem);
        }

        TextBlock name = HubLook.Text(c.Name, "Brush.Text", 16, true);
        if (className is not null)
        {
            name.Foreground = ClassBrushes.Name(className);
        }

        // the class is said by its emblem (and the tooltip): its name would make the column wider
        string? kind = className is null ? null : ClassCatalog.DisplayName(className, Loc.Language);
        TextBlock about = HubLook.Text(c.Level > 0 ? c.Level.ToString(CultureInfo.CurrentCulture) : "", "Brush.TextMuted", 12);
        if (online)
        {
            var here = new Run((about.Text.Length > 0 ? " · " : "") + Loc["Checklist.Online"]) { FontWeight = FontWeights.SemiBold };
            here.SetResourceReference(TextElement.ForegroundProperty, "Brush.Heal");
            about.Inlines.Add(here);
        }
        else if (c.LastOnlineMs > 0)
        {
            TimeSpan ago = now - DateTimeOffset.FromUnixTimeMilliseconds(c.LastOnlineMs).LocalDateTime;
            about.Inlines.Add(new Run((about.Text.Length > 0 ? " · " : "") + (ago.TotalDays >= 1 ? Say("AgoDays", (int)ago.TotalDays) : ago.TotalHours >= 1 ? Say("AgoHours", (int)ago.TotalHours) : Say("AgoMinutes", Math.Max(1, (int)ago.TotalMinutes)))));
        }

        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new Fitted(name));
        names.Children.Add(new Fitted(about));
        line.Children.Add(names);

        var grid = new Grid();
        if (marked)
        {
            var light = new Border { Background = HubLook.Alpha(Color.FromRgb(0x5C, 0xB8, 0xFF), 0x1F), IsHitTestVisible = false };
            grid.Children.Add(light);
            var foot = new Border { Height = 3, VerticalAlignment = VerticalAlignment.Bottom };
            foot.SetResourceReference(Border.BackgroundProperty, online ? "Brush.Heal" : "Brush.IconDim");
            grid.Children.Add(foot);
        }

        grid.Children.Add(line);
        var head = new Border { Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1), Child = grid, Cursor = Cursors.Hand, ToolTip = Say("OpenOne", c.Name) + (kind is null ? "" : "\n" + kind) + "\n" + Say("Seen", c.SavedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)) };
        head.MouseEnter += (_, _) => head.Background = HubLook.Alpha(Colors.White, 0x0A);
        head.MouseLeave += (_, _) => head.Background = Brushes.Transparent;
        CharacterOrder.Enable(head, c.Name, reordered);
        head.MouseLeftButtonUp += (_, _) => choose(c.Name);
        return head;
    }

    /// <summary>A line of names under the table, each opens its page.</summary>
    private static void AddNames(StackPanel page, string words, IEnumerable<TicketCharacter> characters, Action<string> choose)
    {
        List<TicketCharacter> list = characters.ToList();
        if (list.Count == 0)
        {
            return;
        }

        var line = new WrapPanel { Margin = new Thickness(16, 0, 16, 6) };
        line.Children.Add(HubLook.Text(words, "Brush.TextMuted", 13));
        foreach (TicketCharacter c in list)
        {
            string name = c.Name;
            TextBlock link = HubLook.Link(name, () => choose(name));
            link.FontSize = 13;
            link.Margin = new Thickness(10, 0, 0, 0);
            line.Children.Add(link);
        }

        page.Children.Add(line);
    }

    // ───────────────────────────── what stands in a place ─────────────────────────────

    /// <summary>The Odyle energy the way the dashboard and the guild list write it: the energy now, the part already charged (blue), the part still in items (gold).</summary>
    private static Cell Odyle(TicketCharacter c, TicketDef def, DateTime now)
    {
        if (Locked(c, null, def.Id) is { } locked)
        {
            return locked;
        }

        if (!c.Tickets.TryGetValue(def.Id, out TicketValue value))
        {
            return new(Unknown(), false);
        }

        int cap = Premium(c) ? Math.Max(def.Max, def.SubscribeMax) : def.Max;
        int count = Aion2Tickets.ExpectedOdyle(value.Count, c.SavedAt.ToLocalTime(), now, cap);
        bool full = count >= cap;
        TextBlock line = HubLook.Number(Digits(count), 19, full ? "Brush.Danger" : "Brush.Text");
        void Part(long amount, Brush? brush)
        {
            var run = new Run($"  (+{Digits(amount)})") { FontSize = 16 };
            if (brush is not null)
            {
                run.Foreground = brush;
            }
            else
            {
                run.SetResourceReference(TextElement.ForegroundProperty, "Brush.Accent");
            }

            line.Inlines.Add(run);
        }

        if (value.Bonus > 0)
        {
            Part(value.Bonus, Blue);
        }

        if (Aion2OdyleItems.Energy(c.Name, DateTime.UtcNow) is > 0 and long items)
        {
            Part(items, null);
        }

        string sub;
        string? tip = null;
        if (full)
        {
            sub = Loc["Checklist.FullStops"];
        }
        else
        {
            DateTime next = Aion2Tickets.NextOdyleRefill(now);
            int refills = (cap - count + Aion2Tickets.OdyleStep - 1) / Aion2Tickets.OdyleStep;
            sub = Say("FullAt", When(next.AddHours(Aion2Tickets.OdyleHours * (refills - 1)), now));
            tip = Say("PlusIn", Aion2Tickets.OdyleStep, Left(next - now)) + " · " + sub;
        }

        FrameworkElement view = Gauge(new Fitted(line), (double)count / Math.Max(1, cap), sub, full, tip);
        view.ToolTip = Loc["Checklist.OdyleSummaryHint"];
        return new(view, true);
    }

    /// <summary>An entry counter: one that refills every day as "how many are there", a weekly one as "how many are done".</summary>
    private static Cell Ticket(TicketCharacter c, List<ChecklistRow> rows, int id, DateTime now)
    {
        string key = "ticket:" + id;
        if (Locked(c, key, id) is { } locked)
        {
            return locked;
        }

        if (rows.FirstOrDefault(r => r.Key == key) is not { Def: { } def } row)
        {
            return new(Unknown(), false);
        }

        if (def.DailyCount <= 0)
        {
            int late = Aion2Tickets.FreeLostAtWeeklyReset(def, row.FreeLeft, now);
            return Progress(row.Used, row.Cap, row.Extra, late > 0 && WeeklyReset(now) is { } end ? Lost(late, end, now) : null);
        }

        int lost = Aion2Tickets.LostAtNextRefill(def, row.Count, Premium(c));
        bool full = row.Count >= row.Cap;
        string sub = full ? Loc["Checklist.Full"] : "";
        if (Aion2Tickets.NextReset(def, now) is { } next)
        {
            if (lost > 0)
            {
                sub = Lost(lost, next, now); // that it is full is said by the red bar
            }
            else if (!full)
            {
                int refills = (row.Cap - row.Count + def.DailyCount - 1) / def.DailyCount;
                sub = Say("FullAt", When(next.AddDays(refills - 1), now));
            }
        }

        return new(Gauge(Fraction(row.Count, row.Cap, row.Extra, lost > 0), (double)row.Count / Math.Max(1, row.Cap), sub, lost > 0), row.Count > 0);
    }

    /// <summary>A task counted up (the mandatory tasks, the corridors).</summary>
    private static Cell Count(TicketCharacter c, IEnumerable<ChecklistRow> rows, string key)
    {
        if (Locked(c, key, 0) is { } locked)
        {
            return locked;
        }

        List<ChecklistRow> counted = rows.Where(r => r.Cap > 0).ToList();
        return counted.Count == 0 ? new(Unknown(), false) : Progress(counted.Sum(r => r.Used), counted.Sum(r => r.Cap));
    }

    /// <summary>A plain counter in a low line: the number, in green with a tick when it is done.</summary>
    private static Cell Plain(TicketCharacter c, List<ChecklistRow> rows, string key)
    {
        if (Locked(c, key, 0) is { } locked)
        {
            return locked;
        }

        if (rows.FirstOrDefault(r => r.Key == key) is not { } row)
        {
            return new(Unknown(), false);
        }

        bool done = row.Used >= row.Cap;
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        TextBlock number = HubLook.Number(Digits(row.Used), 16, done ? "Brush.Heal" : row.Used == 0 ? "Brush.TextMuted" : "Brush.Text");
        var of = new Run(" /" + Digits(row.Cap)) { FontSize = 13, FontWeight = FontWeights.Normal };
        of.SetResourceReference(TextElement.ForegroundProperty, done ? "Brush.Heal" : "Brush.TextMuted");
        number.Inlines.Add(of);
        line.Children.Add(number);
        if (done)
        {
            FrameworkElement tick = HubLook.Icon("check", 15, "Brush.Heal", 2.4);
            tick.Margin = new Thickness(8, 0, 0, 0);
            line.Children.Add(tick);
        }

        return new(line, !done);
    }

    /// <summary>A Daeva pass: the experience of the week against its limit, and the level.</summary>
    private static Cell Pass(TicketCharacter c, Aion2Tickets.PassDef pass, DateTime now)
    {
        if (!c.Tickets.TryGetValue(pass.TicketId, out TicketValue value))
        {
            return new(Unknown(), false);
        }

        Aion2Tickets.PassLevel? level = Aion2Tickets.PassLevelOf(pass.TicketId, value.Count);
        Cell cell = Progress(Aion2Tickets.PassWeek(pass, value, now), pass.WeeklyLimit, words: level is { } l ? Say("Level", l.Level) : Say("PassTotal", Digits(value.Count)));
        cell.View.ToolTip = level is { } at ? Say("PassLevel", at.Level, Digits(at.Into), Digits(at.Need)) : null;
        return cell;
    }

    /// <summary>When a membership or a ticket that runs for a time ends (or ended); null when the character has none, or nothing is known.</summary>
    private static DateTime? EndOf(TicketCharacter c, int id) =>
        c.Tickets.TryGetValue(id, out TicketValue value) && value.TimeMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(value.TimeMs).LocalDateTime : null;

    /// <summary>What runs for a time: how long still, and until when. Red in the last days; a membership that is over stays red, a ticket that is over is only said.</summary>
    private static Cell RunsOut(TicketCharacter c, int id, DateTime now)
    {
        if (EndOf(c, id) is not { } end)
        {
            return new(Unknown(), false);
        }

        if (end <= now)
        {
            bool member = id == Aion2Tickets.PremiumId;
            return new(new Fitted(HubLook.Text(Say("PremiumEnded", end.ToString("d", CultureInfo.CurrentCulture)), member ? "Brush.Danger" : "Brush.TextDisabled", 12)), member);
        }

        bool soon = end - now < ChecklistWindow.SoonLeft;
        var stack = new StackPanel();
        stack.Children.Add(new Fitted(HubLook.Number(Left(end - now), 16, soon ? "Brush.Danger" : "Brush.Text")));
        stack.Children.Add(new Fitted(HubLook.Text(Say("Until", When(end, now)), soon ? "Brush.Danger" : "Brush.TextMuted", 12)));
        return new(stack, soon);
    }

    private static Cell Progress(int done, int all, int extra = 0, string? warning = null, string? words = null)
    {
        if (done >= all)
        {
            var tick = new Grid { Width = 26, Height = 26, Margin = new Thickness(0, 0, 8, 0) };
            var ring = new Border { CornerRadius = new CornerRadius(13), Opacity = 0.14 };
            ring.SetResourceReference(Border.BackgroundProperty, "Brush.Heal");
            tick.Children.Add(ring);
            tick.Children.Add(HubLook.Icon("check", 16, "Brush.Heal", 2.6));
            var said = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            said.Children.Add(new Fitted(HubLook.Text(Loc["Checklist.Finished"], "Brush.Heal", 14, true)));
            said.Children.Add(new Fitted(HubLook.Text(words ?? (extra > 0 ? Say("ExtraLeft", Digits(extra)) : Say("DoneOf", done, all)), "Brush.TextMuted", 12)));
            var line = new DockPanel();
            line.Children.Add(tick);
            line.Children.Add(said);
            return new(line, false); // the extra tickets do not run out
        }

        return new(Gauge(Fraction(done, all, extra, warning is not null), (double)done / Math.Max(1, all), warning ?? words ?? Say("AllOpen", all - done), warning is not null), true);
    }

    /// <summary>What the character is too low for, with what it takes; null when it is open to it.</summary>
    private static Cell? Locked(TicketCharacter c, string? key, int ticket)
    {
        (int level, int itemLevel) = key is null ? (0, 0) : ChecklistWindow.Requirement(key) ?? (0, 0);
        level = Math.Max(level, Aion2Tickets.UnlockLevel(ticket));
        int power = Aion2Tickets.UnlockCombatPower(ticket);
        string? why = c.Level > 0 && c.Level < level ? Say("FromLevel", level) : c.ItemLevel > 0 && c.ItemLevel < itemLevel ? Say("FromItemLevel", Digits(itemLevel))
            : c.CombatPower > 0 && c.CombatPower < power ? Say("FromCombatPower", Digits(power)) : null;
        if (why is null)
        {
            return null;
        }

        var line = new DockPanel();
        FrameworkElement icon = HubLook.Icon("lock", 17, "Brush.IconDim", 1.7);
        icon.Margin = new Thickness(0, 0, 8, 0);
        line.Children.Add(icon);
        line.Children.Add(new Fitted(HubLook.Text(why, "Brush.TextMuted", 13)));
        return new(line, false);
    }

    private static TextBlock Unknown() => HubLook.Text("–", "Brush.TextDisabled", 15);

    /// <summary>A number over a bar with a line of words below; <paramref name="bad"/> in red.</summary>
    private static FrameworkElement Gauge(FrameworkElement number, double share, string sub, bool bad, string? tip = null)
    {
        var stack = new StackPanel();
        stack.Children.Add(number);
        Grid bar = HubLook.Bar(share, bad ? "Brush.Danger" : "Brush.Accent");
        bar.Margin = new Thickness(0, 2, 0, 2);
        stack.Children.Add(bar);
        stack.Children.Add(new Fitted(HubLook.Text(sub, bad ? "Brush.Danger" : "Brush.TextMuted", 12)) { ToolTip = tip ?? sub });
        return stack;
    }

    /// <summary>"8 /14", and on the right the extra tickets.</summary>
    private static FrameworkElement Fraction(int count, int cap, int extra, bool bad)
    {
        var line = new DockPanel { LastChildFill = false };
        TextBlock number = HubLook.Number(Digits(count), 19, bad ? "Brush.Danger" : "Brush.Text");
        var of = new Run(" /" + Digits(cap)) { FontSize = 13, FontWeight = FontWeights.Normal };
        of.SetResourceReference(TextElement.ForegroundProperty, "Brush.TextMuted");
        number.Inlines.Add(of);
        line.Children.Add(number);
        if (extra > 0)
        {
            TextBlock more = HubLook.Text("+" + Digits(extra), "Brush.Text", 13, true);
            more.Foreground = Blue;
            more.ToolTip = Say("ExtraLeft", Digits(extra));
            DockPanel.SetDock(more, Dock.Right);
            line.Children.Add(more);
        }

        return line;
    }

    internal static Brush Blue => HubLook.Solid(ThemeManager.Readable(((SolidColorBrush)HubDashboard.OdyleStonesBrush).Color));

    private static FrameworkElement Symbol(string name, double size) => Picture(AssetStore.Path("aion2", "checklist", name + ".png"), size);

    private static FrameworkElement Picture(string? path, double size)
    {
        var picture = new Image { Width = size, Height = size, Source = OverlayPictures.Load(path), VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        return picture;
    }

    // ───────────────────────────── words ─────────────────────────────

    private static string Refill(TicketDef def) => def.DailyCount > 0 ? Say("PlusDaily", def.DailyCount) : Say("PerWeek", def.WeeklyCount);

    private static string Lost(int count, DateTime at, DateTime now)
    {
        string lost = Say(count == 1 ? "WarnLostOne" : "WarnLostMany", count), when = When(at, now);
        return Loc.Language is "ja" or "ko" or "zh" or "zh-TW" ? when + " " + lost : lost + " " + when;
    }

    /// <summary>"today 21:30", "tomorrow 08:00", "Wed 08:00", from a week on the date.</summary>
    internal static string When(DateTime at, DateTime now)
    {
        string time = at.ToString("t", CultureInfo.CurrentCulture);
        return (at.Date - now.Date).Days switch
        {
            <= 0 => Say("Today", time),
            1 => Say("Tomorrow", time),
            < 7 => WeekDay(at.DayOfWeek) + " " + time,
            _ => at.ToString("m", CultureInfo.GetCultureInfo(Loc.Language)) + " " + time,
        };
    }

    private static string WeekDay(DayOfWeek day) => CultureInfo.GetCultureInfo(Loc.Language).DateTimeFormat.GetAbbreviatedDayName(day).TrimEnd('.');

    /// <summary>"5 d 14 h", "14 h 49 min".</summary>
    internal static string Left(TimeSpan time)
    {
        int minutes = Math.Max(0, (int)Math.Ceiling(time.TotalMinutes));
        return minutes >= 1440 ? Say("DaysHours", minutes / 1440, minutes % 1440 / 60)
            : minutes >= 60 ? string.Format(CultureInfo.CurrentCulture, Loc["WeekPoints.HoursMinutes"], minutes / 60, minutes % 60)
            : string.Format(CultureInfo.CurrentCulture, Loc["WeekPoints.Mins"], minutes);
    }
}
