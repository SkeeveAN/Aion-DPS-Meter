using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AionDPS.Aion2;
using AionDPS.History;
using AionDPS.Schedule;
using AionDPS.Update;
using AionDPS.Upload;

namespace AionDPS.Ui;

/// <summary>What the dashboard pages read from the running meter.</summary>
/// <summary>A page of the app a dashboard can take as a widget: its id, the group it belongs to and its name.</summary>
public sealed record HubPageInfo(string Id, string Group, string Title);

public sealed record DashboardSources(Func<HubStatus> Status, Action<string> OpenTool, Func<IReadOnlyList<SessionInfo>> Sessions, Action OpenSessions, string Version,
    Func<IReadOnlyList<HubPageInfo>> Pages, Func<string, ToolPage?> BuildPage, Func<UIElement?>? MeterView = null);

/// <summary>
/// The pages of the Dashboard tab of the new interface, all on real data and drawn again every second: the overview (game and character, today's checklist, what is on now,
/// the world bosses, the figures of the recorded fights, shortcuts), the fights of the recording, the best fights, the update and the news.
/// </summary>
public static class HubDashboard
{

    public static ToolPage Build(string page, DashboardSources src)
    {
        if (page is not ("fights" or "best" or "updates" or "news" or "stats"))
        {
            return new DashboardBoard(src).Page(withSheet: Environment.GetEnvironmentVariable("AIONDPS_DASHMOCK") == "1");
        }

        var wrap = new WrapPanel { Margin = new Thickness(9, 9, 9, 20) };
        var timer = new SharedTimer { Interval = TimeSpan.FromSeconds(page is "updates" or "news" ? 5 : 1) };
        bool built = false;
        void Refresh()
        {
            // the update and news pages ask the network once; they are not drawn again every second
            if (built && page is "updates" or "news")
            {
                return;
            }

            built = true;
            wrap.Children.Clear();
            DateTime now = DateTime.Now;
            switch (page)
            {
                case "fights": Fights(wrap, src, now); break;
                case "best": Best(wrap, src); break;
                case "stats": Stats(wrap, src); break;
                case "updates": Updates(wrap, src); break;
                case "news": News(wrap, src); break;
                default: break;
            }
        }

        Refresh();
        if (page == "stats")
        {
            wrap.SizeChanged += (_, e) =>
            {
                if (e.WidthChanged)
                {
                    wrap.Dispatcher.BeginInvoke(new Action(Refresh)); // its cards are as wide as the window lets them
                }
            };
        }

        timer.Tick += (_, _) => Refresh();
        timer.Start();
        return new ToolPage { Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = wrap }, Cleanup = timer.Stop };
    }

    // ───────────────────────────── overview ─────────────────────────────

    /// <summary>The widgets of the overview: id, title key, the page the arrow leads to (null: none), its first size as an overlay or a window, whether it is built only once, and its
    /// first size on a dashboard (0: the same).</summary>
    internal sealed record Widget(string Id, string TitleKey, string? Opens, double W, double H, bool Static, double BoardW = 0, double BoardH = 0);

    internal static readonly Widget[] Widgets =
    {
        new("meter", "Hub.LiveMeter", null, 390, 220, true, 552, 472),
        new("todo", "Hub.Dash.TodoTitle", "checklist", 420, 260, false, 340, 360),
        new("checkall", "Hub.Dash.CheckAll", null, 820, 400, false, 1260, 466),
        new("soon", "Hub.Dash.Soon", "timetable", 520, 290, false, 376, 300),
        new("bosses", "Settings.Nav.Boss", "boss", 520, 250, false, 520, 300),
        new("figures", "Hub.Dash.Figures", null, 420, 210, false, 376, 232),
        new("last", "Hub.Dash.Last", "sessions", 520, 260, false, 340, 472),
        new("update", "Hub.Dash.Update", null, 420, 190, true),
        new("announcements", "Hub.Dash.Announcements", null, 420, 170, true),
        new("drops", "Hub.Dash.Drops", null, 420, 170, true),
        new("targetpower", "Hub.Dash.TargetPower", null, 380, 64, false, 376, 130),
        new("ludraguide", "Settings.Combat.LudraGuide", null, 380, 150, false),
        new("farmmap", "Settings.FarmMap.Title", null, 560, 460, false),
        new("farmlegend", "Settings.FarmMap.LegendTitle", null, 380, 460, false),
        new(DebuffSelfView.Id, "Hub.Dash.DebuffSelf", null, 380, 90, false),
        new(DebuffSpreadView.Id, "Hub.Dash.DebuffSpread", null, 380, 90, false),
        new(KilledByView.Id, "Hub.Dash.KilledBy", null, 380, 90, false),
        new(ClockView.LocalId, "Hub.Dash.ClockLocal", null, 200, 90, false),
        new(ClockView.ServerId, "Hub.Dash.ClockServer", null, 200, 90, false),
        // the widgets of tools that also have an overlay of their own (their bodies come from the tool, see ExtraBodies); each is built once
        new("bosshp", "Settings.Combat.CardBossHp", null, 380, 90, true),
        new("bosscast", "Settings.Combat.CardBossCast", null, 380, 90, true),
        new("targetoftarget", "Combat.Element.TargetOfTarget", null, 380, 110, true),
        new("assist", "Main.MenuTools.Assist", null, 420, 260, true),
        new("loot", "Main.MenuTools.Loot", null, 420, 260, true),
        new("craft", "Main.MenuTools.Craft", null, 520, 320, true),
        new("dummy", "Main.MenuTools.DummyTest", null, 520, 320, true),
        new("network", "Settings.Nav.Network", null, 440, 260, true),
        new("petmap", "Designer.MapName", null, 520, 420, true),
        new("petlist", "Designer.PetListName", null, 420, 420, true),
    };

    /// <summary>The bodies of the widgets that the tools bring along (set by the main window); a tool that is not ready gives null.</summary>
    internal static readonly Dictionary<string, Func<UIElement?>> ExtraBodies = new();

    /// <summary>The widgets that can also stand over the game as an overlay (the other widgets, and the widgets of tools that have an overlay of their own, cannot).</summary>
    internal static readonly HashSet<string> OverlayCapable = new()
    {
        "meter", "todo", "checkall", "targetpower", "ludraguide", "farmmap", "farmlegend", DebuffSelfView.Id, DebuffSpreadView.Id, KilledByView.Id, ClockView.LocalId, ClockView.ServerId,
    };

    /// <summary>The body of one widget, drawn from the live data.</summary>
    /// <summary>Set while the body of the live meter is built for an overlay over the game (not for the dashboard): the meter reads its own whose-damage choice then.</summary>
    internal static bool MeterForOverlay { get; set; }

    internal static UIElement WidgetBody(string id, DashboardSources src, DateTime now, bool overlay = false)
    {
        var loc = LocalizationManager.Instance;
        if (ExtraBodies.TryGetValue(id, out var extra))
        {
            return extra() ?? new TextBlock { Text = "–" };
        }

        switch (id)
        {
            case "meter":
                MeterForOverlay = overlay;
                try
                {
                    return src.MeterView?.Invoke() ?? new TextBlock { Text = "–" };
                }
                finally
                {
                    MeterForOverlay = false;
                }

            case "targetpower": return TargetPowerView.Body(TargetPowerView.Provider?.Invoke(), loc, card: !overlay);
            case "ludraguide": return LudraGuideView.Body(LudraGuideView.Provider?.Invoke() ?? Array.Empty<GuideEntry>(), loc, FarmMapView.ForOverlay && (OverlayDesigner.Active || !MeterSettings.Load().WidgetOverlaysLocked));
            case "debuffself": return DebuffSelfView.Body(DebuffSelfView.Provider?.Invoke() ?? Array.Empty<DebuffSelfRow>(), loc, FarmMapView.ForOverlay && (OverlayDesigner.Active || !MeterSettings.Load().WidgetOverlaysLocked));
            case "debuffspread": return DebuffSpreadView.Body(DebuffSpreadView.Provider?.Invoke() ?? Array.Empty<DebuffSpreadRow>(), loc, FarmMapView.ForOverlay && (OverlayDesigner.Active || !MeterSettings.Load().WidgetOverlaysLocked));
            case "killedby": return KilledByView.Body(KilledByView.Provider?.Invoke(), loc, FarmMapView.ForOverlay && (OverlayDesigner.Active || !MeterSettings.Load().WidgetOverlaysLocked));
            case ClockView.LocalId or ClockView.ServerId: return ClockView.Body(id, loc);
            case "farmmap": return FarmMapView.Body();
            case "farmlegend": return FarmMapView.LegendBody();
            case "todo": return Todo(loc, src.OpenTool, overlay);
            case "checkall": return ChecklistOverview.Build(overlay);
            case "soon":
            {
                var (active, soon) = EventSchedule.Evaluate(EventSchedule.Events, now, TimeSpan.FromHours(3));
                return Events(active, soon, now, loc);
            }

            case "bosses": return Bosses(now, loc);
            case "figures": return Figures(FightHistory.All(src.Sessions()), loc);
            case "last": return LastFight(FightHistory.All(src.Sessions()).SelectMany(s => s.Attempts).ToList(), loc);
            case "update": return UpdateBody(src, loc);
            case "announcements":
                return NewsCard(loc["Hub.Dash.AnnouncementsText"], Announcements.AnnouncementsClient.PageUrl, async () =>
                {
                    long? latest = await Announcements.AnnouncementsClient.GetLatestAsync();
                    return latest is null ? loc["Hub.Dash.CheckFailed"] : Announcements.AnnouncementsClient.IsNew(latest, MeterSettings.Load().AnnouncementsSeen) ? loc["Hub.Dash.NewOnes"] : loc["Hub.Dash.NothingNew"];
                }, loc);
            default:
                return NewsCard(loc["Hub.Dash.DropsText"], Announcements.TwitchDropsClient.PageUrl, async () =>
                {
                    var status = await Announcements.TwitchDropsClient.GetStatusAsync();
                    return status is null ? loc["Hub.Dash.CheckFailed"] : status.Value.Running ? loc["Hub.Dash.DropsRunning"] : loc["Hub.Dash.NothingNew"];
                }, loc);
        }
    }

    /// <summary>The tag every sample shows: where there is nothing real yet, the card shows how it could look and says so.</summary>
    internal static TextBlock MockTag()
    {
        var tag = new TextBlock { Text = "◈ " + LocalizationManager.Instance["Hub.Mock"], FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        tag.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
        return tag;
    }

    /// <summary>The character the checklist widget is about: the one in the game, else the one the checklist saw last (its counters are kept on disk).</summary>
    private static TicketCharacter? ShownCharacter()
    {
        try
        {
            var known = Aion2Tickets.Snapshot();
            return known.FirstOrDefault(c => string.Equals(c.Name, Aion2Tickets.CurrentName, StringComparison.OrdinalIgnoreCase)) ?? known.OrderByDescending(c => c.SavedAt).FirstOrDefault() ?? GameLog.LastKnownCharacter();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null; // the checklist reads what the game sent; with nothing sent the card shows a sample
        }
    }

    /// <summary>The Odyle energy of the character in the game: the energy now, the part already charged and the part still lying in items in the inventory and the storages (null while that is not known); null while it was not read.</summary>
    internal static (int Count, int Bonus, int? Items)? OdyleNow()
    {
        if (ShownCharacter() is not { } me || Aion2Tickets.Find(Aion2Tickets.OdyleId) is not { } def || !me.Tickets.TryGetValue(def.Id, out TicketValue value))
        {
            return null;
        }

        // the item lists are those of the character in the game; before they were read, what its last login left
        int? items = string.Equals(me.Name, Aion2Tickets.CurrentName, StringComparison.OrdinalIgnoreCase) ? Aion2.Aion2Stock.OdyleItemEnergy() : null;
        return (value.Count, value.Bonus, items ?? (int?)Aion2OdyleItems.Energy(me.Name, DateTime.UtcNow));
    }

    /// <summary>What stands behind the title of a widget: the checklist says whose it is.</summary>
    internal static string? SubtitleOf(string id) => id == "todo" ? ShownCharacter()?.Name : null;

    /// <summary>One line of the checklist widget: "used / maximum" with the extra tickets behind it, how much is used (null: a line without a bar), whether something is left.
    /// The Odyle energy brings its three parts instead: the energy now, the part already charged, the part in items.</summary>
    private sealed record TodoLine(string Label, string Text, int Extra, double? Share, bool Open, (int Count, int Bonus, int? Items)? Odyle = null);

    /// <summary>The lines of the checklist widget: the elements of the checklist that the player switched on there (the small switch in front of each element); by default the Odyle energy and the four entry counters.</summary>
    private static (List<TodoLine> Lines, bool Sample) TodoLines(LocalizationManager loc)
    {
        var lines = new List<TodoLine>();
        TicketCharacter? me = ShownCharacter();
        TicketDef? ode = Aion2Tickets.Find(Aion2Tickets.OdyleId);
        // the cap is the member's one while the membership runs (Odyle energy 840, else 560), as the checklist counts it; with no word on the membership it counts as running
        bool premium = me is null || Aion2Tickets.HasPremium(me, DateTime.UtcNow) != false;
        int Cap(TicketDef def) => premium && def.SubscribeMax > def.Max ? def.SubscribeMax : def.Max;
        string language = loc.Language;
        TodoLine Energy(TicketDef def, int count, int bonus, int? items) => new(def.ShortIn(language), "", 0, Cap(def) > 0 ? (double)count / Cap(def) : 0, true, (count, bonus, items));
        if (me is null)
        {
            if (ode is not null)
            {
                lines.Add(Energy(ode, Math.Max(1, Cap(ode) * 6 / 10), Math.Max(1, Cap(ode) / 10), Math.Max(1, Cap(ode) / 5)));
            }

            foreach ((int id, int used) in new[] { (1, 3), (4, 2), (8, 5), (101, 1) })
            {
                if (Aion2Tickets.Find(id) is { } def)
                {
                    lines.Add(new TodoLine(def.ShortIn(language), $"{used} / {Cap(def)}", 0, (double)used / Math.Max(1, Cap(def)), used < Cap(def)));
                }
            }

            return (lines, true);
        }

        DateTime now = DateTime.Now;
        if (ode is not null && ChecklistRows.IsPicked("odyle") && me.Tickets.TryGetValue(ode.Id, out TicketValue o))
        {
            // the items count only for the character in the game (the item lists are its own)
            lines.Add(Energy(ode, o.Count, o.Bonus, string.Equals(me.Name, Aion2Tickets.CurrentName, StringComparison.OrdinalIgnoreCase) ? Aion2.Aion2Stock.OdyleItemEnergy() : null));
        }

        foreach (ChecklistRow r in ChecklistRows.Build(me, me.SavedAt.ToLocalTime(), now, premium, language).Where(r => ChecklistRows.IsPicked(r.Key)))
        {
            lines.Add(new TodoLine(r.Label, (r.Estimated ? "~" : "") + r.Used + " / " + r.Cap, r.Extra, r.Cap > 0 ? (double)r.Used / r.Cap : null, r.State == ChecklistState.Open));
        }

        // membership, pet auto-loot, access times and the Daeva passes
        lines.AddRange(TimeRows(me, now, loc).Where(t => ChecklistRows.IsPicked(t.Key)).Select(t => new TodoLine(t.Label, t.Text, 0, t.Share, t.Open)));
        return (lines, false);
    }

    /// <summary>The checklist widget. On the dashboard every line has a bar; over the game (<paramref name="overlay"/>) the lines are dense.</summary>
    private static UIElement Todo(LocalizationManager loc, Action<string> openTool, bool overlay)
    {
        (List<TodoLine> lines, bool sample) = TodoLines(loc);
        var rows = new StackPanel();
        if (sample)
        {
            rows.Children.Add(MockTag());
        }

        foreach (TodoLine line in lines)
        {
            rows.Children.Add(overlay ? OverlayTodoRow(line, !sample) : TodoRow(line));
        }

        if (lines.Count == 0)
        {
            rows.Children.Add(Text(loc["Hub.Dash.TodoNone"], false, "Brush.TextMuted"));
        }

        if (overlay)
        {
            var words = new TextBlock { Text = loc["Hub.Dash.ToChecklist"], Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 8, 0, 0) };
            words.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
            words.MouseLeftButtonUp += (_, _) => openTool("checklist");
            rows.Children.Add(words);
            return rows;
        }

        TextBlock link = HubLook.Link(loc["Hub.Dash.ToChecklist"], () => openTool("checklist"));
        link.Margin = new Thickness(0, 8, 0, 0);
        // the way to the checklist stands at the bottom of the card, or behind the last line of a list that scrolls
        var body = new DockPanel();
        DockPanel.SetDock(link, Dock.Bottom);
        link.VerticalAlignment = VerticalAlignment.Bottom;
        body.Children.Add(link);
        body.Children.Add(rows);
        return new QuietScroll(body);
    }

    private static Grid TodoRow(TodoLine line)
    {
        TextBlock value = HubLook.Text(line.Odyle is { } parts ? Digits(parts.Count) : line.Text, line.Open ? "Brush.Text" : "Brush.TextMuted");
        value.FontWeight = FontWeights.Bold;
        void Extra(int? amount, System.Windows.Media.Brush? brush)
        {
            if (amount is not > 0)
            {
                return;
            }

            var run = new System.Windows.Documents.Run(" +" + Digits(amount.Value)) { FontWeight = FontWeights.SemiBold };
            if (brush is not null)
            {
                run.Foreground = brush;
            }
            else
            {
                run.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Brush.Accent");
            }

            value.Inlines.Add(run);
        }

        Extra(line.Odyle?.Bonus, new System.Windows.Media.SolidColorBrush(ThemeManager.Readable(((System.Windows.Media.SolidColorBrush)OdyleStonesBrush).Color)));
        Extra(line.Odyle?.Items, null);
        Extra(line.Extra, null);
        var stack = new StackPanel { Margin = new Thickness(0, 5, 0, 5) };
        stack.Children.Add(HubLook.Row(HubLook.Text(line.Label, line.Open ? "Brush.TextSubtle" : "Brush.TextMuted"), value, 0, false));
        if (line.Share is double share)
        {
            Grid bar = HubLook.Bar(share, line.Open ? "Brush.Accent" : "Brush.Heal");
            bar.Margin = new Thickness(0, 5, 0, 0);
            stack.Children.Add(bar);
        }

        var row = new Grid();
        row.Children.Add(HubLook.RowLine());
        row.Children.Add(stack);
        return row;
    }

    private static UIElement OverlayTodoRow(TodoLine line, bool withBar)
    {
        if (line.Odyle is not { } parts)
        {
            return OverlayLine(line.Label, Text(line.Text + (line.Extra > 0 ? $" (+{line.Extra})" : ""), true, line.Open ? "Brush.Accent" : "Brush.TextMuted"));
        }

        var stack = new StackPanel();
        stack.Children.Add(OverlayLine(line.Label, OdyleSummary(parts.Count, parts.Bonus, parts.Items, 13)));
        if (withBar)
        {
            var bar = new ProgressBar { Height = 8, Maximum = 1, Value = Math.Min(1, line.Share ?? 0), BorderThickness = new Thickness(0), Margin = new Thickness(0, 2, 0, 8) };
            bar.SetResourceReference(Control.ForegroundProperty, "Brush.Accent");
            bar.SetResourceReference(Control.BackgroundProperty, "Brush.Control");
            stack.Children.Add(bar);
        }

        return stack;
    }

    private static Grid OverlayLine(string left, FrameworkElement right)
    {
        Grid row = HubLook.Row(Text(left), right, 0, false);
        row.Margin = new Thickness(0, 4, 0, 4);
        return row;
    }

    private static string Digits(long value) => value.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>The time based elements of the checklist as (key, name, text, still running): membership, pet auto-loot, access times, Daeva passes (the experience of the week).</summary>
    private static List<(string Key, string Label, string Text, bool Open, double? Share)> TimeRows(TicketCharacter me, DateTime now, LocalizationManager loc)
    {
        var rows = new List<(string, string, string, bool, double?)>();
        if (Aion2Stones.Get(me.Name) is { } stones)
        {
            long total = stones.Inventory + stones.CharacterStorage + (Aion2Stones.AccountStorage() ?? stones.AccountStorage);
            rows.Add(("stones", Aion2.Protocol.Aion2ItemNames.NameOf(Aion2Stones.ItemId, loc.Language) ?? "Enhance Stone", Digits(total), true, null));
        }

        if (me.Tickets.TryGetValue(Aion2Tickets.PremiumId, out TicketValue member) && member.TimeMs > 0)
        {
            TimeSpan left = DateTimeOffset.FromUnixTimeMilliseconds(member.TimeMs).LocalDateTime - now;
            rows.Add(("sub:premium", loc["Checklist.Premium"], left > TimeSpan.Zero ? ChecklistWindow.LeftText(left) : "–", left > TimeSpan.Zero, null));
        }

        if (me.Tickets.TryGetValue(Aion2Tickets.AutoLootId, out TicketValue loot))
        {
            TimeSpan left = loot.TimeMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(loot.TimeMs).LocalDateTime - now : TimeSpan.Zero;
            rows.Add(("sub:autoloot", loc["Checklist.AutoLoot"], left > TimeSpan.Zero ? ChecklistWindow.LeftText(left) : "–", left > TimeSpan.Zero, null));
        }

        foreach (int id in new[] { 3 })
        {
            if (Aion2Tickets.Find(id) is { } def && !Aion2Tickets.IsLocked(me, id) && me.Tickets.TryGetValue(id, out TicketValue t))
            {
                TimeSpan left = TimeSpan.FromMilliseconds(t.TimeMs);
                rows.Add(("time:" + id, def.NameIn(loc.Language), $"{(int)left.TotalHours}:{left.Minutes:00}", left > TimeSpan.Zero, null));
            }
        }

        foreach (Aion2Tickets.PassDef pass in Aion2Tickets.Passes.Where(p => me.Tickets.ContainsKey(p.TicketId)))
        {
            int week = Math.Min(me.Tickets[pass.TicketId].Bonus, pass.WeeklyLimit);
            rows.Add(("pass:" + pass.TicketId, pass.NameFor(me.ServerId, loc.Language), $"{Digits(week)} / {Digits(pass.WeeklyLimit)}", week < pass.WeeklyLimit, pass.WeeklyLimit > 0 ? (double)week / pass.WeeklyLimit : null));
        }

        return rows;
    }

    private static UIElement Events(List<EventOccurrence> active, List<EventOccurrence> soon, DateTime now, LocalizationManager loc)
    {
        var stack = new StackPanel();
        string language = loc.Language;
        foreach (EventOccurrence o in active.Where(a => !a.IsAlways).Take(4))
        {
            stack.Children.Add(Line(o.Event.NameIn(language), string.Format(loc["Hub.Dash.Until"], o.End.ToString("HH:mm")), true, "Brush.Heal"));
        }

        foreach (EventOccurrence o in soon.Take(6))
        {
            stack.Children.Add(Line(o.Event.NameIn(language), TimeText.Duration(o.Start - now) + "  ·  " + o.Start.ToString("HH:mm")));
        }

        if (stack.Children.Count == 0)
        {
            stack.Children.Add(Text(loc["Hub.Dash.NothingSoon"], false, "Brush.TextMuted"));
        }

        return new QuietScroll(stack);
    }

    private static UIElement Bosses(DateTime now, LocalizationManager loc)
    {
        var stack = new StackPanel();
        string language = loc.Language;
        var rows = new List<(string Name, string Text, bool Now, DateTime At)>();
        foreach (var map in Aion2FieldBosses.Maps)
        {
            foreach (var boss in map.Bosses)
            {
                BossStatus st = Aion2FieldBosses.StatusOf(boss, now);
                // "there now" counts only when it is fresh: a fixed window that is open, or a list the game sent a few minutes ago (a boss seen alive hours ago may be long dead)
                bool fresh = boss.Rule is not null || (st.SeenAt is DateTime seen && now - seen < TimeSpan.FromMinutes(10));
                if (st.Phase == BossPhase.Unknown || (st.Phase == BossPhase.Now && !fresh))
                {
                    continue;
                }

                rows.Add(($"{boss.NameIn(language)}  (X {boss.X / 100:0}, Y {boss.Y / 100:0})", WorldBossText.Of(st, now), st.Phase == BossPhase.Now, st.At ?? DateTime.MaxValue));
            }
        }

        foreach (var row in rows.OrderBy(r => r.Now ? 0 : 1).ThenBy(r => r.At).Take(8))
        {
            stack.Children.Add(Line(row.Name, row.Text, row.Now, row.Now ? "Brush.Heal" : "Brush.Text"));
        }

        if (rows.Count == 0)
        {
            stack.Children.Add(MockTag());
            var first = Aion2FieldBosses.Maps.SelectMany(m => m.Bosses.Select(b => b.NameIn(language))).Distinct().Take(4).ToList();
            int[] seconds = { 750, 2825, 7800, 19680 };
            for (int i = 0; i < first.Count; i++)
            {
                stack.Children.Add(Line(first[i], string.Format(loc["Boss.In"], TimeText.Duration(TimeSpan.FromSeconds(seconds[i]))), false));
            }

            stack.Children.Add(Text(loc["Hub.Dash.BossesNone"], false, "Brush.TextMuted", 11));
        }

        return new QuietScroll(stack);
    }

    /// <summary>The last boss fight: a picture of the boss, its name and how it ended, the damage per second, below it the damage, the time and the date.</summary>
    private static UIElement LastFight(List<AttemptRecord> attempts, LocalizationManager loc)
    {
        AttemptRecord? last = attempts.MaxBy(a => a.End);
        bool sample = last is null;
        last ??= new AttemptRecord("Transcendent Bakarma", DateTime.Now.AddMinutes(-44), DateTime.Now.AddMinutes(-44).AddSeconds(127), 28_000_755, true);

        string rate = last.Duration.TotalSeconds >= 1 ? Digits((long)Math.Round(last.Counted / last.Duration.TotalSeconds)) : "–";
        StackPanel Head(double size)
        {
            string boss = ShownNames.Boss(last.Boss);
            TextBlock name = HubLook.Number(boss, boss.Length > 13 ? Math.Min(size, 19) : size, "Brush.Text");
            name.TextWrapping = TextWrapping.Wrap;
            name.ToolTip = boss;
            Grid ending = last.Killed ? HubLook.Pill(loc["Hub.Dash.Killed"], "Brush.Heal", "check") : HubLook.Pill(loc["Hub.Dash.NotKilled"], "Brush.Danger", "close");
            var stack = new StackPanel();
            if (sample)
            {
                stack.Children.Add(MockTag());
            }

            stack.Children.Add(HubLook.Row(name, ending, 0, false));
            return stack;
        }

        StackPanel Facts(double pad)
        {
            var stack = new StackPanel();
            stack.Children.Add(Line(loc["Hub.Dash.Damage"], Digits(last.Counted), pad: pad));
            stack.Children.Add(Line(loc["Hub.Dash.Duration"], TimeText.Duration(last.Duration), pad: pad));
            stack.Children.Add(Line(loc["Hub.Dash.When"], TimeText.DayAndTime(last.End), pad: pad));
            return stack;
        }

        TextBlock dps = HubLook.Number(rate, 38);
        dps.Margin = new Thickness(0, 6, 0, 0);
        dps.Effect = Glow();
        StackPanel top = Head(24), facts = Facts(5);
        top.Children.Add(dps);
        top.Children.Add(HubLook.Text("DPS", "Brush.TextMuted", 13));

        // the three lines stand at the bottom of the card; in a very high one not too far below the number
        var info = new Grid();
        info.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        info.RowDefinitions.Add(new RowDefinition { MinHeight = 10, MaxHeight = 160 });
        info.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        info.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.0001, GridUnitType.Star) });
        Grid.SetRow(facts, 2);
        info.Children.Add(top);
        info.Children.Add(facts);

        // a low card: the number becomes a line like the others
        StackPanel low = Head(19);
        low.Children.Add(HubLook.Row(HubLook.Text("DPS", "Brush.TextSubtle", 14), HubLook.Number(rate, 19), 2));
        low.Children.Add(Facts(3));
        var either = new FirstThatFits();
        either.Children.Add(info);
        either.Children.Add(low);
        if (BossPicture(last.Boss) is not { } picture)
        {
            return either;
        }

        var card = new PictureStack();
        card.Children.Add(picture);
        card.Children.Add(either);
        return card;
    }

    /// <summary>A soft light behind the big number, in the accent colour.</summary>
    private static System.Windows.Media.Effects.Effect Glow() => new System.Windows.Media.Effects.DropShadowEffect
    {
        BlurRadius = 30, ShadowDepth = 0, Opacity = 0.22, Color = (ThemeManager.Resolve("Brush.Accent", System.Windows.Media.Colors.Orange) as System.Windows.Media.SolidColorBrush)?.Color ?? System.Windows.Media.Colors.Orange,
    };

    private static (string Path, System.Windows.Media.ImageSource Image)? _bossPicture;

    /// <summary>The picture of a boss, cut to the room it gets; null when there is none.</summary>
    private static Border? BossPicture(string boss)
    {
        if (Aion2.Protocol.Aion2Artwork.BossCardPath(boss) is not { } path)
        {
            return null;
        }

        if (_bossPicture?.Path != path)
        {
            // kept: the widget is drawn again every second
            try
            {
                var image = new System.Windows.Media.Imaging.BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                _bossPicture = (path, image);
            }
            catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or UriFormatException)
            {
                return null;
            }
        }

        var picture = new Border { CornerRadius = new CornerRadius(10), Background = new System.Windows.Media.ImageBrush(_bossPicture!.Value.Image) { Stretch = System.Windows.Media.Stretch.UniformToFill } };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(picture, System.Windows.Media.BitmapScalingMode.HighQuality);
        return picture;
    }

    /// <summary>The figures of the recorded fights as four tiles.</summary>
    private static UIElement Figures(List<StayRecord> sessions, LocalizationManager loc)
    {
        var attempts = sessions.SelectMany(s => s.Attempts).ToList();
        bool sample = sessions.Count == 0;
        var total = sample ? TimeSpan.FromMinutes(72.5) : TimeSpan.FromSeconds(sessions.Sum(s => s.Time.TotalSeconds));
        double? best = sample ? 220478 : attempts.Where(a => a.Duration.TotalSeconds >= 10).Select(a => (double?)(a.Counted / a.Duration.TotalSeconds)).DefaultIfEmpty(null).Max();

        TextBlock time = HubLook.Number(total.TotalHours >= 1 ? TimeText.Hours(Digits((long)total.TotalHours)) : TimeText.Minutes(total.Minutes), 26);
        if (total.TotalHours >= 1)
        {
            var minutes = new System.Windows.Documents.Run(" " + TimeText.Minutes(total.Minutes)) { FontSize = 18 };
            minutes.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Brush.TextMuted");
            time.Inlines.Add(minutes);
        }

        var tiles = new TileGrid { MinTile = 96 };
        void Tile(string name, TextBlock value)
        {
            // in a small card the tile's writing gets smaller, nothing is cut off
            Border tile = HubLook.Tile(name, value, padding: new Thickness(14, 4, 14, 4));
            UIElement writing = tile.Child;
            tile.Child = null;
            tile.Child = new Viewbox { Child = writing, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
            tiles.Children.Add(tile);
        }

        Tile(loc["Hub.Dash.Recording"], time);
        Tile(loc["Hub.Dash.Sessions"], HubLook.Number(Digits(sample ? 4 : sessions.Count), 26));
        Tile(loc["Hub.Dash.BossFights"], HubLook.Number(Digits(sample ? 3 : attempts.Count), 26));
        Tile(loc["Hub.Dash.BestDps"], HubLook.Number(best is double d ? Digits((long)Math.Round(d)) : "–", 26));
        if (!sample)
        {
            return tiles;
        }

        var body = new DockPanel();
        TextBlock tag = MockTag();
        DockPanel.SetDock(tag, Dock.Top);
        body.Children.Add(tag);
        body.Children.Add(tiles);
        return body;
    }

    // ───────────────────────────── fights, best ─────────────────────────────

    /// <summary>"Boss fights: 4": the number stands behind the word, so the word is right for every number in every language.</summary>
    private static string Counted(string key, int number) => LocalizationManager.Instance[key] + HubLook.Marks.Colon + number.ToString("N0");

    private static void Fights(WrapPanel wrap, DashboardSources src, DateTime now)
    {
        var loc = LocalizationManager.Instance;
        var stack = new StackPanel();
        var sessions = FightHistory.All(src.Sessions());
        foreach (StayRecord s in sessions.Take(60))
        {
            string where = s.ZoneId == 0 ? loc["Sessions.UnknownMap"] : Aion2.Protocol.Aion2Zones.NameOf(s.ZoneId, loc.Language)
                ?? string.Format(loc[s.Kind == SessionKind.Instance ? "Sessions.UnknownInstance" : "Sessions.UnknownZone"], s.ZoneId);
            string when = (s.Start.Date == DateTime.Today ? s.Start.ToString("HH:mm") : TimeText.DayAndTime(s.Start)) + " – " + s.End.ToString("HH:mm");
            string detail = (s.Kind == SessionKind.Instance ? loc["Sessions.KindInstance"] : loc["Sessions.KindMap"]) + "  ·  " + TimeText.Duration(s.Time)
                + (s.Attempts.Count > 0 ? "  ·  " + Counted("Hub.Dash.BossFights", s.Attempts.Count) : "");
            var row = Line(where + "   " + when, detail, true, "Brush.TextSubtle");
            row.Cursor = System.Windows.Input.Cursors.Hand;
            row.MouseLeftButtonUp += (_, _) => src.OpenSessions();
            stack.Children.Add(row);
            foreach (AttemptRecord a in s.Attempts.OrderBy(x => x.Start))
            {
                var sub = Line("      " + ShownNames.Boss(a.Boss), (a.Killed ? "✓ " : "✗ ") + TimeText.Duration(a.Duration) + "  ·  " + a.Counted.ToString("N0"), false, a.Killed ? "Brush.Heal" : "Brush.Danger");
                stack.Children.Add(sub);
            }
        }

        if (sessions.Count == 0)
        {
            stack.Children.Add(MockTag());
            DateTime t = DateTime.Now;
            string Stay(string zone, int from, int to) => $"{Aion2.Protocol.Aion2Zones.LocalName(zone, loc.Language) ?? zone}   {t.AddMinutes(-from):HH:mm} – {t.AddMinutes(-to):HH:mm}";
            string Took(int seconds) => TimeText.Duration(TimeSpan.FromSeconds(seconds));
            (string Name, string Detail, (string Boss, bool Killed, int Seconds, long Damage)[] Fights)[] sample =
            {
                (Stay("Draupnir", 42, 31), loc["Sessions.KindInstance"] + "  ·  " + Took(660) + "  ·  " + Counted("Hub.Dash.BossFights", 4),
                    new[] { ("Predator Saraswati", true, 86, 18_591_030L), ("Phantasmal Lakshmi", true, 74, 18_583_016L), ("Transcendent Bakarma", false, 108, 22_846_804L), ("Transcendent Bakarma", true, 127, 28_000_755L) }),
                (Stay("Verteron", 70, 44), loc["Sessions.KindMap"] + "  ·  " + Took(1560), Array.Empty<(string, bool, int, long)>()),
            };
            foreach (var (name, detail, fights) in sample)
            {
                stack.Children.Add(Line(name, detail, true, "Brush.TextSubtle"));
                foreach (var (boss, killed, seconds, damage) in fights)
                {
                    stack.Children.Add(Line("      " + ShownNames.Boss(boss), (killed ? "✓ " : "✗ ") + Took(seconds) + "  ·  " + Digits(damage), false, killed ? "Brush.Heal" : "Brush.Danger"));
                }
            }
        }

        wrap.Children.Add(Card(loc["Hub.Dash.Fights"], stack, 1100, src.OpenSessions));
    }

    private static void Best(WrapPanel wrap, DashboardSources src)
    {
        var loc = LocalizationManager.Instance;
        var stack = new StackPanel();
        var best = FightHistory.All(src.Sessions()).SelectMany(s => s.Attempts).Where(a => a.Duration.TotalSeconds >= 10)
            .GroupBy(a => ShownNames.Boss(a.Boss)).Select(g => g.OrderByDescending(a => a.Counted / a.Duration.TotalSeconds).First())
            .OrderByDescending(a => a.Counted / a.Duration.TotalSeconds).Take(20).ToList();
        foreach (AttemptRecord a in best)
        {
            stack.Children.Add(Line(ShownNames.Boss(a.Boss) + "   " + TimeText.DayAndTime(a.End), (a.Counted / a.Duration.TotalSeconds).ToString("N0") + " DPS  ·  " + TimeText.Duration(a.Duration), a.Killed, a.Killed ? "Brush.Heal" : "Brush.Accent"));
        }

        if (best.Count == 0)
        {
            stack.Children.Add(MockTag());
            foreach (var (boss, ago, dps, seconds) in new[] { ("Transcendent Bakarma", 42, 220_478, 127), ("Predator Saraswati", 55, 216_246, 86), ("Phantasmal Lakshmi", 48, 251_122, 74) })
            {
                stack.Children.Add(Line(ShownNames.Boss(boss) + "   " + TimeText.DayAndTime(DateTime.Now.AddMinutes(-ago)), Digits(dps) + " DPS  ·  " + TimeText.Duration(TimeSpan.FromSeconds(seconds)), true, "Brush.Heal"));
            }
        }

        wrap.Children.Add(Card(loc["Hub.Dash.Best"], stack, 1100));
    }

    private static string _statCharacter = Environment.GetEnvironmentVariable("AIONDPS_STAT_CHAR") ?? ""; // the variable: for a picture of one character

    private sealed record BossStat(string Name, int Fights, double BestIdps);

    private sealed record InstanceStat(string Name, int Runs, List<BossStat> Bosses);

    private static readonly HashSet<string> OpenInstances = new();
    private static bool _allInstances;

    private static string ServerOf(string character)
    {
        var known = Aion2Tickets.Snapshot().FirstOrDefault(c => string.Equals(c.Name, character, StringComparison.OrdinalIgnoreCase));
        return known is null ? "" : Aion2.Protocol.Aion2Servers.NameOf(known.ServerId);
    }

    private static List<InstanceStat> InstanceStats(List<StayRecord> local, List<StayRecord> localInstances, List<string> names, bool mock, out string source, out List<SiteRun>? siteOut)
    {
        siteOut = null;
        var loc = LocalizationManager.Instance;
        // the website's runs of the chosen character (or of every known one, at most six)
        var who = _statCharacter.Length > 0 ? new List<string> { _statCharacter } : names.Take(6).ToList();
        var site = new List<SiteRun>();
        bool any = false;
        foreach (string name in who)
        {
            if (Upload.RunStatsClient.Get(name, ServerOf(name), null) is { } runs)
            {
                site.AddRange(runs);
                any = true;
            }
        }

        if (any && site.Count > 0)
        {
            siteOut = site;
            source = loc["Hub.Stats.SourceSite"];
            var result = new List<InstanceStat>();
            foreach (var g in site.GroupBy(r => r.Instance))
            {
                // a run: the fights in one instance that follow each other within 45 minutes
                int runs = 0;
                DateTime lastAt = DateTime.MinValue;
                foreach (SiteRun r in g.OrderBy(r => r.At))
                {
                    if (r.At - lastAt > TimeSpan.FromMinutes(45))
                    {
                        runs++;
                    }

                    lastAt = r.At;
                }

                string place = Aion2.Protocol.Aion2Zones.BaseName(g.Key);
                var bosses = g.GroupBy(r => r.Boss).Select(b => new BossStat(Aion2.Protocol.Aion2Npcs.NameOf(Aion2.Protocol.Aion2BossCatalog.IdOf(b.Key, place), loc.Language) ?? ShownNames.Boss(b.Key), b.Count(), b.Max(r => r.Idps))).OrderByDescending(b => b.Fights).ToList();
                result.Add(new InstanceStat(BestFightsPage.InstanceText(g.Key, loc.Language), runs, bosses));
            }

            return result.OrderByDescending(r => r.Runs).ToList();
        }

        source = Upload.RunStatsClient.Allowed() ? loc["Hub.Stats.SourceLocalAsking"] : loc["Hub.Stats.SourceLocal"];
        if (mock)
        {
            source = loc["Hub.Mock"];
        }

        // one entry per name, like the website: the steps of an instance are zones of their own with the same name
        return localInstances.GroupBy(s => ZoneName(s.ZoneId, SessionKind.Instance, loc)).Select(g => new InstanceStat(g.Key, g.Count(),
            g.SelectMany(s => s.Attempts).GroupBy(a => ShownNames.Boss(a.Boss)).Select(b => new BossStat(b.Key, b.Count(), b.Where(a => a.Duration.TotalSeconds >= 10).Select(a => a.Counted / a.Duration.TotalSeconds).DefaultIfEmpty(0).Max())).OrderByDescending(b => b.Fights).ToList()))
            .OrderByDescending(r => r.Runs).ToList();
    }

    /// <summary>A bar in the middle column of a statistics row.</summary>
    private static UIElement Bar(double share, string brush = "Brush.Accent")
    {
        Grid bar = HubLook.Bar(share, brush, 8);
        bar.VerticalAlignment = VerticalAlignment.Center;
        return bar;
    }

    /// <summary>The instances with a bar for how often each was run; one with boss fights opens to its bosses (fights and best iDPS).</summary>
    private static UIElement InstanceList(List<InstanceStat> stats, LocalizationManager loc, bool mock, string source)
    {
        var stack = new StackPanel();
        stack.Children.Add(mock ? MockTag() : Text(source, false, "Brush.TextMuted", 11));
        if (stats.Count == 0)
        {
            stack.Children.Add(Text(loc["Hub.Dash.NoFights"], false, "Brush.TextMuted"));
            return stack;
        }

        int most = Math.Max(1, stats.Max(s => s.Runs));
        foreach (InstanceStat s in _allInstances ? stats : stats.Take(12).ToList())
        {
            bool bosses = s.Bosses.Count > 0, open = bosses && OpenInstances.Contains(s.Name);
            Grid row = Measured(Text((bosses ? open ? "▾ " : "▸ " : "    ") + s.Name, open), Bar((double)s.Runs / most), Text($"×{s.Runs}", true, "Brush.Accent"), 90, 4);
            stack.Children.Add(row);
            if (bosses)
            {
                string key = s.Name;
                row.Background = System.Windows.Media.Brushes.Transparent;
                row.Cursor = System.Windows.Input.Cursors.Hand;
                row.ToolTip = Counted("Hub.Stats.Bosses", s.Bosses.Count) + "  ·  " + Counted("Hub.Dash.BossFights", s.Bosses.Sum(b => b.Fights));
                row.MouseLeftButtonUp += (_, _) =>
                {
                    if (!OpenInstances.Remove(key))
                    {
                        OpenInstances.Add(key);
                    }
                };
            }

            if (open)
            {
                double best = s.Bosses.Max(b => b.BestIdps);
                foreach (BossStat b in s.Bosses)
                {
                    Grid boss = Measured(Text(b.Name, false, "Brush.TextSubtle"), Bar(best <= 0 ? 0 : b.BestIdps / best, "Brush.Heal"), Text($"×{b.Fights}{(b.BestIdps > 0 ? "   " + b.BestIdps.ToString("N0") + " iDPS" : "")}", false, "Brush.TextSubtle"), 170, 2);
                    boss.Margin = new Thickness(20, 2, 0, 2);
                    stack.Children.Add(boss);
                }
            }
        }

        if (stats.Count > 12)
        {
            var more = Text(_allInstances ? "▴ " + loc["Hub.Stats.Fewer"] : "▾ " + string.Format(loc["Hub.Stats.ShowAll"], stats.Count), true, "Brush.Accent");
            more.Cursor = System.Windows.Input.Cursors.Hand;
            more.Margin = new Thickness(0, 8, 0, 0);
            more.MouseLeftButtonUp += (_, _) => _allInstances = !_allInstances;
            stack.Children.Add(more);
        }

        return stack;
    }

    /// <summary>A name, a bar and a figure in one line; name and bar share the room.</summary>
    private static Grid Measured(TextBlock name, UIElement bar, TextBlock figure, double figureWidth, double pad)
    {
        var row = new Grid { Margin = new Thickness(0, pad, 0, pad) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.7, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(figureWidth) });
        figure.HorizontalAlignment = HorizontalAlignment.Right;
        HubLook.Put(row, new Fitted(name) { Margin = new Thickness(0, 0, 10, 0) }, 0);
        HubLook.Put(row, bar, 1);
        HubLook.Put(row, figure, 2);
        return row;
    }

    private static string ZoneName(int zone, SessionKind kind, LocalizationManager loc) => zone == 0 ? loc["Sessions.UnknownMap"]
        : Aion2.Protocol.Aion2Zones.NameOf(zone, loc.Language) ?? string.Format(loc[kind == SessionKind.Instance ? "Sessions.UnknownInstance" : "Sessions.UnknownZone"], zone);

    /// <summary>The personal statistics: instances run (per character, per instance), boss fights and kills, and how the characters developed - all from the kept history.</summary>
    private static void Stats(WrapPanel wrap, DashboardSources src)
    {
        var loc = LocalizationManager.Instance;
        var all = FightHistory.All(src.Sessions());
        var developments = GameLog.Developments();
        // a character the login list no longer has was deleted (or renamed): it drops out of the chips and the time line, its old log stays on disk
        var alive = Aion2Tickets.Snapshot().Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var names = all.Select(s => s.Character).Concat(developments.Select(d => d.Name)).Where(n => n.Length > 0 && (alive.Count == 0 || alive.Contains(n))).Distinct().ToList();
        // in the order of the checklist (the player drags the characters there); one that is not in it yet comes last, by name
        List<string> chosenOrder = CharacterOrder.Sort(Aion2Tickets.Snapshot()).Select(c => c.Name).ToList();
        names = names.OrderBy(n => chosenOrder.IndexOf(n) is var at && at >= 0 ? at : int.MaxValue).ThenBy(n => n, StringComparer.Ordinal).ToList();
        if (_statCharacter.Length > 0 && !names.Contains(_statCharacter))
        {
            _statCharacter = "";
        }

        // the character to look at: a chip each
        var chips = new WrapPanel { Margin = new Thickness(8, 8, 8, 0), Width = Math.Max(700, (wrap.ActualWidth > 0 ? wrap.ActualWidth : 1124) - 16) };
        foreach (string who in new[] { "" }.Concat(names))
        {
            string chosen = who;
            var label = new TextBlock { Text = who.Length == 0 ? loc["Hub.Stats.All"] : who, FontWeight = who == _statCharacter ? FontWeights.SemiBold : FontWeights.Normal };
            label.SetResourceReference(TextBlock.ForegroundProperty, who == _statCharacter ? "Brush.Accent" : "Brush.TextMuted");
            var chip = new Border { Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 6), CornerRadius = new CornerRadius(15), BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand, Child = label, Background = System.Windows.Media.Brushes.Transparent };
            chip.SetResourceReference(Border.BorderBrushProperty, who == _statCharacter ? "Brush.Accent" : "Brush.Border");
            chip.MouseLeftButtonUp += (_, _) => _statCharacter = chosen;
            chips.Children.Add(chip);
        }

        wrap.Children.Add(chips);

        // the time line: one line per character, or the chosen one with its pieces; made-up lines until a character has two looks. One seen only once has a line, but no steps
        List<TimelineChart.Series> lines = new(), seen = new();
        var lineNames = _statCharacter.Length > 0 ? new List<string> { _statCharacter } : names;
        for (int i = 0; i < lineNames.Count; i++)
        {
            // looks at the character itself (worn pieces, boards, combat power) when there are two or more, else the gear scores the logins listed
            var own = GameLog.Snapshots(lineNames[i]);
            var points = own.Count >= 2 ? CharacterSteps.Steady(own) : GameLog.GearScores(lineNames[i]);
            if (points.Any(p => p.ItemLevel > 0))
            {
                var line = new TimelineChart.Series(lineNames[i], lineNames.Count == 1 ? TimelineChart.Palette[0] : TimelineChart.Palette[i % TimelineChart.Palette.Length], points);
                seen.Add(line);
                if (points.Count >= 2)
                {
                    lines.Add(line);
                }
            }
        }

        bool sample = lines.Count == 0;
        if (sample)
        {
            lines.Add(new TimelineChart.Series(_statCharacter.Length > 0 ? _statCharacter : "Veyra", TimelineChart.Palette[0], TimelineChart.Sample()));
            seen = lines;
        }

        // the page takes the width of the window: the time line across, below it the steps on the left and the figures on the right (all under each other in a narrow window)
        double room = Math.Max(700, (wrap.ActualWidth > 0 ? wrap.ActualWidth : 1124) - 14);
        bool wide = room >= 1000;
        double rightWidth = wide ? Math.Clamp(room * 0.42, 430, 640) : room, leftWidth = wide ? room - rightWidth - 14 : room;

        // the time line and the single steps behind it; both cards are kept over the redraws of the page
        if (wrap.Tag is not (TimelineCard timeline, StepsCard steps) || steps.Language != loc.Language)
        {
            (timeline, steps) = (new TimelineCard(), new StepsCard(leftWidth));
            wrap.Tag = (timeline, steps);
        }

        timeline.Show(seen, sample);
        timeline.View.Width = room;
        timeline.View.Margin = steps.View.Margin;
        wrap.Children.Add(timeline.View);
        steps.Show(lines, sample);
        steps.View.Width = leftWidth;
        if (steps.View.Parent is Panel before)
        {
            before.Children.Remove(steps.View); // the column of the last redraw
        }

        var left = new StackPanel { Children = { steps.View } };
        var right = new StackPanel();
        foreach (StackPanel column in wide ? new[] { left, right } : new[] { right, left })
        {
            wrap.Children.Add(column);
        }

        var shown = all.Where(s => _statCharacter.Length == 0 || s.Character == _statCharacter).ToList();
        bool mock = shown.Count == 0;
        if (mock)
        {
            DateTime t = DateTime.Now;
            shown = new List<StayRecord>
            {
                new(t.AddHours(-3), t.AddHours(-3).AddMinutes(12), 600093, SessionKind.Instance, 5000, new List<AttemptRecord> { new("Predator Saraswati", t.AddHours(-3), t.AddHours(-3).AddMinutes(2), 18_591_030, true), new("Transcendent Bakarma", t.AddHours(-3).AddMinutes(4), t.AddHours(-3).AddMinutes(6), 28_000_755, true) }, "Veyra"),
                new(t.AddDays(-1), t.AddDays(-1).AddMinutes(15), 600093, SessionKind.Instance, 6000, new List<AttemptRecord> { new("Phantasmal Lakshmi", t.AddDays(-1), t.AddDays(-1).AddMinutes(2), 18_583_016, true) }, "Veyra"),
                new(t.AddDays(-2), t.AddDays(-2).AddMinutes(9), 600033, SessionKind.Instance, 3000, new List<AttemptRecord>(), "Mirune"),
            };
        }

        var instances = shown.Where(s => s.Kind == SessionKind.Instance).ToList();
        var attempts = shown.SelectMany(s => s.Attempts).ToList();

        // instances and bosses: from the website when the player has the uploads on (all uploads of the character), else from this computer's history
        var stats = InstanceStats(shown, instances, names, mock, out string source, out List<SiteRun>? siteRuns);
        var overview = new StackPanel();
        if (mock && siteRuns is null)
        {
            overview.Children.Add(MockTag());
        }

        if (siteRuns is not null)
        {
            // what the website holds: every upload of the character, not only what this computer saw
            overview.Children.Add(Line(loc["Hub.Stats.UploadedFights"], siteRuns.Count.ToString("N0"), true));
            overview.Children.Add(Line(loc["Hub.Stats.InstanceRunsSite"], stats.Sum(x => x.Runs).ToString("N0")));
            overview.Children.Add(Line(loc["Hub.Stats.DistinctInstances"], stats.Count.ToString()));
            overview.Children.Add(Line(loc["Hub.Stats.DistinctBosses"], siteRuns.Select(r => r.Boss).Distinct().Count().ToString()));
            overview.Children.Add(Line(loc["Hub.Stats.Period"], siteRuns.Min(r => r.At).ToString("d") + " – " + siteRuns.Max(r => r.At).ToString("d")));
            overview.Children.Add(Text(loc["Hub.Stats.ThisPc"] + "  ·  " + Counted("Hub.Stats.Instances", instances.Count) + "  ·  " + Counted("Hub.Dash.BossFights", attempts.Count), false, "Brush.TextMuted", 11));
        }
        else
        {
            overview.Children.Add(Line(loc["Hub.Stats.InstanceRuns"], instances.Count.ToString(), true));
            overview.Children.Add(Line(loc["Hub.Stats.MapStays"], (shown.Count - instances.Count).ToString()));
            overview.Children.Add(Line(loc["Hub.Stats.Time"], TimeText.Duration(TimeSpan.FromSeconds(shown.Sum(s => s.Time.TotalSeconds)))));
            overview.Children.Add(Line(loc["Hub.Stats.Kills"], attempts.Count(a => a.Killed).ToString(), false, "Brush.Heal"));
            overview.Children.Add(Line(loc["Hub.Stats.Wipes"], attempts.Count(a => !a.Killed).ToString(), false, "Brush.Danger"));
        }

        right.Children.Add(Card(loc["Hub.Stats.Overview"], overview, rightWidth));
        right.Children.Add(Card(loc["Hub.Stats.Instances"], InstanceList(stats, loc, mock, source), rightWidth));

        var progress = new StackPanel();
        foreach (var d in developments.Where(d => _statCharacter.Length == 0 || d.Name == _statCharacter))
        {
            progress.Children.Add(Line(d.Name, string.Format(loc["Hub.Stats.Since"], d.Since.ToString("d")), true));
            progress.Children.Add(Line("      " + loc["Hub.Stats.Level"], d.FirstLevel == d.Level ? d.Level.ToString() : $"{d.FirstLevel} → {d.Level}"));
            progress.Children.Add(Line("      " + loc["Hub.Stats.ItemLevel"], d.FirstItemLevel == d.ItemLevel ? d.ItemLevel.ToString() : $"{d.FirstItemLevel} → {d.ItemLevel}"));
        }

        if (progress.Children.Count == 0)
        {
            progress.Children.Add(MockTag());
            progress.Children.Add(Line("Veyra", string.Format(loc["Hub.Stats.Since"], DateTime.Now.AddDays(-20).ToString("d")), true));
            progress.Children.Add(Line("      " + loc["Hub.Stats.Level"], "43 → 45"));
            progress.Children.Add(Line("      " + loc["Hub.Stats.ItemLevel"], "2780 → 3011"));
        }

        right.Children.Add(Card(loc["Hub.Stats.Progress"], progress, rightWidth));
    }

    // ───────────────────────────── update, news ─────────────────────────────

    private static void Updates(WrapPanel wrap, DashboardSources src)
    {
        var loc = LocalizationManager.Instance;
        wrap.Children.Add(Card(loc["Hub.Dash.Update"], UpdateBody(src, loc), 520));
    }

    private static UIElement UpdateBody(DashboardSources src, LocalizationManager loc)
    {
        var stack = new StackPanel();
        stack.Children.Add(Line(loc["Hub.Dash.Version"], src.Version));
        var status = Text(UpdateService.CanUpdate ? loc["Hub.Dash.UpdateAsk"] : loc["Hub.Dash.NotInstalled"], false, "Brush.TextMuted");
        status.Margin = new Thickness(0, 6, 0, 6);
        stack.Children.Add(status);
        var buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var check = new Button { Content = loc["Hub.Dash.CheckNow"], Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 0, 8, 6), IsEnabled = UpdateService.CanUpdate };
        var install = new Button { Content = loc["Hub.Dash.InstallRestart"], Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 0, 8, 6), Visibility = Visibility.Collapsed };
        Velopack.UpdateInfo? found = null;
        var changesHost = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; // what the offered version changes (the same list the update question shows)
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            status.Text = loc["Hub.Dash.Checking"];
            changesHost.Children.Clear();
            try
            {
                found = await UpdateService.CheckAsync();
                status.Text = found is null ? loc["Hub.Dash.UpToDate"] : string.Format(loc["Hub.Dash.Available"], found.TargetFullRelease.Version);
                install.Visibility = found is null ? Visibility.Collapsed : Visibility.Visible;
                if (found is not null)
                {
                    var changes = await ChangelogClient.GetAsync(src.Version, found.TargetFullRelease.Version.ToString(), loc.Language);
                    if (changes.Count > 0)
                    {
                        var heading = Text(string.Format(loc["Main.Update.WhatsNew"], src.Version), false, "Brush.Text");
                        heading.FontWeight = FontWeights.SemiBold;
                        heading.Margin = new Thickness(0, 0, 0, 6);
                        changesHost.Children.Add(heading);
                        changesHost.Children.Add(UpdateWindow.BuildList(changes));
                    }
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                status.Text = loc["Hub.Dash.CheckFailed"];
            }

            check.IsEnabled = true;
        };
        install.Click += async (_, _) =>
        {
            if (found is null)
            {
                return;
            }

            install.IsEnabled = false;
            try
            {
                await UpdateService.DownloadAsync(found, percent => Application.Current.Dispatcher.Invoke(() => status.Text = string.Format(loc["Hub.Dash.Downloading"], percent)));
                UpdateService.ApplyAndRestart(found);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                status.Text = loc["Hub.Dash.CheckFailed"];
                install.IsEnabled = true;
            }
        };
        buttons.Children.Add(check);
        buttons.Children.Add(install);
        var changelog = new Button { Content = loc["Hub.Dash.Changelog"], Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 0, 8, 6) };
        changelog.Click += (_, _) => OpenUrl("https://aiondps.com/changelog");
        buttons.Children.Add(changelog);
        stack.Children.Add(buttons);
        stack.Children.Add(changesHost);
        // the page looks by itself when it is opened: a version the top bar already announces is shown at once with what it changes and the install button
        bool looked = false;
        stack.Loaded += (_, _) =>
        {
            if (!looked && UpdateService.CanUpdate)
            {
                looked = true;
                check.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }
        };
        return stack;
    }

    private static void News(WrapPanel wrap, DashboardSources src)
    {
        var loc = LocalizationManager.Instance;
        wrap.Children.Add(Card(loc["Hub.Dash.Announcements"], WidgetBody("announcements", src, DateTime.Now), 520));
        wrap.Children.Add(Card(loc["Hub.Dash.Drops"], WidgetBody("drops", src, DateTime.Now), 520));
    }

    private static UIElement NewsCard(string text, string url, Func<Task<string>> ask, LocalizationManager loc)
    {
        var stack = new StackPanel();
        stack.Children.Add(Text(text, false, "Brush.TextMuted", 12));
        var state = Text(loc["Hub.Dash.Checking"], true, "Brush.Accent");
        state.Margin = new Thickness(0, 8, 0, 8);
        stack.Children.Add(state);
        _ = Fill(state, ask, loc);
        var open = new Button { Content = loc["Hub.Dash.OpenPage"], Padding = new Thickness(14, 4, 14, 4), HorizontalAlignment = HorizontalAlignment.Left };
        open.Click += (_, _) =>
        {
            if (url == Announcements.AnnouncementsClient.PageUrl)
            {
                NewsWindow.ShowAnnouncements();
            }
            else
            {
                NewsWindow.ShowDrops();
            }
        };
        stack.Children.Add(open);
        return stack;
    }

    private static async Task Fill(TextBlock target, Func<Task<string>> ask, LocalizationManager loc)
    {
        try
        {
            target.Text = await ask();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            target.Text = loc["Hub.Dash.CheckFailed"];
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // no browser: nothing to open
        }
    }

    // ───────────────────────────── building blocks ─────────────────────────────

    internal static Border Card(string title, UIElement body, double width, Action? open = null)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, -5, 10) };
        if (open is not null)
        {
            Border link = HubLook.HeadIcon("link", LocalizationManager.Instance["Hub.Dash.OpenPage"], open);
            DockPanel.SetDock(link, Dock.Right);
            head.Children.Add(link);
        }

        head.Children.Add(HubLook.Text(title, "Brush.Text", 15, true));
        var stack = new StackPanel();
        stack.Children.Add(head);
        stack.Children.Add(body);
        Border card = HubLook.Card(stack);
        card.Width = width;
        card.Margin = new Thickness(7);
        card.VerticalAlignment = VerticalAlignment.Top;
        return card;
    }

    internal static TextBlock Text(string text, bool bold = false, string brush = "Brush.Text", double size = 13)
    {
        var block = new TextBlock { Text = text, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = size < 13 || brush == "Brush.TextMuted" ? TextWrapping.Wrap : TextWrapping.NoWrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    internal static readonly System.Windows.Media.Brush OdyleStonesBrush = Frozen(System.Windows.Media.Color.FromRgb(0x6C, 0xB4, 0xFF));

    private static System.Windows.Media.Brush Frozen(System.Windows.Media.Color c)
    {
        var b = new System.Windows.Media.SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    /// <summary>The Odyle energy the way the guild list of the website shows it: "60 (+1.595) (+3.880)" - the energy now, the part already charged (blue), the part still lying in items in the inventory and the storages (gold). A part of 0 or an unknown one is left out.</summary>
    internal static TextBlock OdyleSummary(int count, int bonus, int? items, double size)
    {
        var block = new TextBlock { FontSize = size, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        block.Inlines.Add(new System.Windows.Documents.Run(count.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)));
        if (bonus > 0)
        {
            block.Inlines.Add(new System.Windows.Documents.Run($" (+{bonus.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)})") { Foreground = OdyleStonesBrush });
        }

        if (items is > 0)
        {
            var run = new System.Windows.Documents.Run($" (+{items.Value.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)})");
            run.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Brush.Accent");
            block.Inlines.Add(run);
        }

        return block;
    }

    /// <summary>A line of a card: a thin line above it, the name on the left, the value on the right.</summary>
    private static Grid Line(string left, string right, bool strong = false, string rightBrush = "Brush.Text", double pad = 5)
    {
        TextBlock value = HubLook.Text(right, rightBrush, 14, true);
        return HubLook.Row(HubLook.Text(left, strong ? "Brush.Text" : "Brush.TextSubtle", 14, strong), value, pad);
    }
}
