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
    private static readonly Dictionary<(int Number, DateTime? End), IReadOnlyList<BossAttempt>> Attempts = new();

    public static ToolPage Build(string page, DashboardSources src)
    {
        if (page is not ("fights" or "best" or "updates" or "news" or "stats"))
        {
            var board = new DashboardBoard(src);
            if (Environment.GetEnvironmentVariable("AIONDPS_DASHMOCK") == "1")
            {
                return new ToolPage { Content = board.WithSheetOpen(), Cleanup = board.Stop };
            }

            return new ToolPage { Content = board, Cleanup = board.Stop };
        }

        var wrap = new WrapPanel { Margin = new Thickness(8, 8, 8, 20) };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(page is "updates" or "news" ? 5 : 1) };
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
        timer.Tick += (_, _) => Refresh();
        timer.Start();
        return new ToolPage { Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = wrap }, Cleanup = timer.Stop };
    }

    // ───────────────────────────── overview ─────────────────────────────

    /// <summary>The widgets of the overview: id, title key, the page the arrow leads to (null: none), what it shows and its first size.</summary>
    internal sealed record Widget(string Id, string TitleKey, string? Opens, double W, double H, bool Static);

    internal static readonly Widget[] Widgets =
    {
        new("meter", "Hub.LiveMeter", null, 390, 220, true),
        new("todo", "Hub.Dash.TodoTitle", "checklist", 420, 260, false),
        new("checkall", "Hub.Dash.CheckAll", null, 820, 400, false),
        new("soon", "Hub.Dash.Soon", "timetable", 520, 290, false),
        new("bosses", "Settings.Nav.Boss", "boss", 520, 250, false),
        new("figures", "Hub.Dash.Figures", null, 420, 210, false),
        new("last", "Hub.Dash.Last", "sessions", 520, 260, false),
        new("update", "Hub.Dash.Update", null, 420, 190, true),
        new("announcements", "Hub.Dash.Announcements", null, 420, 170, true),
        new("drops", "Hub.Dash.Drops", null, 420, 170, true),
        new("targetpower", "Hub.Dash.TargetPower", null, 380, 64, false),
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
    internal static bool MeterForOverlay { get; private set; }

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

            case "targetpower": return TargetPowerView.Body(TargetPowerView.Provider?.Invoke(), loc);
            case "ludraguide": return LudraGuideView.Body(LudraGuideView.Provider?.Invoke() ?? Array.Empty<GuideEntry>(), loc, FarmMapView.ForOverlay && (OverlayDesigner.Active || !MeterSettings.Load().WidgetOverlaysLocked));
            case "debuffself": return DebuffSelfView.Body(DebuffSelfView.Provider?.Invoke() ?? Array.Empty<DebuffSelfRow>(), loc, FarmMapView.ForOverlay && (OverlayDesigner.Active || !MeterSettings.Load().WidgetOverlaysLocked));
            case "debuffspread": return DebuffSpreadView.Body(DebuffSpreadView.Provider?.Invoke() ?? Array.Empty<DebuffSpreadRow>(), loc, FarmMapView.ForOverlay && (OverlayDesigner.Active || !MeterSettings.Load().WidgetOverlaysLocked));
            case "killedby": return KilledByView.Body(KilledByView.Provider?.Invoke(), loc, FarmMapView.ForOverlay && (OverlayDesigner.Active || !MeterSettings.Load().WidgetOverlaysLocked));
            case ClockView.LocalId or ClockView.ServerId: return ClockView.Body(id, loc);
            case "farmmap": return FarmMapView.Body();
            case "farmlegend": return FarmMapView.LegendBody();
            case "todo": return Todo(loc, src.OpenTool);
            case "checkall": return ChecklistOverview.Build(overlay);
            case "soon":
            {
                var (active, soon) = EventSchedule.Evaluate(EventSchedule.Events, now, TimeSpan.FromHours(3));
                return Events(active, soon, now, loc);
            }

            case "bosses": return Bosses(now, loc);
            case "figures":
            {
                var sessions = FightHistory.All(src.Sessions());
                var attempts = sessions.SelectMany(s => s.Attempts).ToList();
                var total = TimeSpan.FromSeconds(sessions.Sum(s => (s.End - s.Start).TotalSeconds));
                var bestDps = attempts.Where(a => a.Duration.TotalSeconds >= 10).Select(a => (double?)(a.Counted / a.Duration.TotalSeconds)).DefaultIfEmpty(null).Max();
                var figures = new StackPanel();
                if (sessions.Count == 0)
                {
                    figures.Children.Add(MockTag());
                    figures.Children.Add(Line(loc["Hub.Dash.Recording"], WorldBossText.Duration(TimeSpan.FromMinutes(72.5))));
                    figures.Children.Add(Line(loc["Hub.Dash.Sessions"], "4"));
                    figures.Children.Add(Line(loc["Hub.Dash.BossFights"], "3"));
                    figures.Children.Add(Line(loc["Hub.Dash.BestDps"], 220478.ToString("N0")));
                    return figures;
                }

                figures.Children.Add(Line(loc["Hub.Dash.Recording"], WorldBossText.Duration(total)));
                figures.Children.Add(Line(loc["Hub.Dash.Sessions"], sessions.Count.ToString()));
                figures.Children.Add(Line(loc["Hub.Dash.BossFights"], attempts.Count.ToString()));
                figures.Children.Add(Line(loc["Hub.Dash.BestDps"], bestDps is double d ? d.ToString("N0") : "–"));
                return figures;
            }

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

    /// <summary>The checklist widget: the elements of the checklist that the player switched on there (the small switch in front of each element); by default the Odyle energy and the four entry counters.</summary>
    private static UIElement Todo(LocalizationManager loc, Action<string> openTool)
    {
        var stack = new StackPanel();
        TicketCharacter? me = null;
        try
        {
            // the character in the game, else the one the checklist saw last (its counters are kept on disk)
            var known = Aion2Tickets.Snapshot();
            me = known.FirstOrDefault(c => string.Equals(c.Name, Aion2Tickets.CurrentName, StringComparison.OrdinalIgnoreCase)) ?? known.OrderByDescending(c => c.SavedAt).FirstOrDefault() ?? GameLog.LastKnownCharacter();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // the checklist reads what the game sent; with nothing sent the card stays empty
        }

        TicketDef? ode = Aion2Tickets.Find(Aion2Tickets.OdyleId);
        bool mock = me is null;
        // the cap is the member's one while the membership runs (Odyle energy 840, else 560), as the checklist counts it; with no word on the membership it counts as running
        bool premium = me is null || Aion2Tickets.HasPremium(me, DateTime.UtcNow) != false;
        string language = loc.Language;
        int shown = 0;
        if (mock)
        {
            stack.Children.Add(MockTag());
            if (ode is not null)
            {
                int odeCap = premium && ode.SubscribeMax > ode.Max ? ode.SubscribeMax : ode.Max;
                stack.Children.Add(Line(ode.ShortIn(language), OdyleSummary(Math.Max(1, odeCap * 6 / 10), Math.Max(1, odeCap / 10), Math.Max(1, odeCap / 5), 13)));
                shown++;
            }

            int[] sample = { 3, 2, 5, 1 };
            int n = 0;
            foreach (int id in new[] { 1, 4, 8, 101 })
            {
                if (Aion2Tickets.Find(id) is { } def)
                {
                    stack.Children.Add(Line(def.ShortIn(language), $"{sample[n++]} / {(premium && def.SubscribeMax > def.Max ? def.SubscribeMax : def.Max)}", false, "Brush.Accent"));
                    shown++;
                }
            }
        }
        else
        {
            DateTime now = DateTime.Now;
            DateTime seenAt = me!.SavedAt.ToLocalTime();
            if (ode is not null && ChecklistRows.IsPicked("odyle") && me.Tickets.TryGetValue(ode.Id, out TicketValue o))
            {
                int odeCap = premium && ode.SubscribeMax > ode.Max ? ode.SubscribeMax : ode.Max;
                // the items count only for the character in the game (the item lists are its own)
                int? items = string.Equals(me.Name, Aion2Tickets.CurrentName, StringComparison.OrdinalIgnoreCase) ? Aion2.Aion2Stock.OdyleItemEnergy() : null;
                stack.Children.Add(Line(ode.ShortIn(language), OdyleSummary(o.Count, o.Bonus, items, 13)));
                var bar = new ProgressBar { Height = 8, Maximum = 100, Value = odeCap > 0 ? Math.Min(100.0, o.Count * 100.0 / odeCap) : 0, BorderThickness = new Thickness(0), Margin = new Thickness(0, 2, 0, 8) };
                bar.SetResourceReference(Control.ForegroundProperty, "Brush.Accent");
                bar.SetResourceReference(Control.BackgroundProperty, "Brush.Control");
                stack.Children.Add(bar);
                shown++;
            }

            foreach (ChecklistRow r in ChecklistRows.Build(me, seenAt, now, premium, language).Where(r => ChecklistRows.IsPicked(r.Key)))
            {
                // used / maximum, the extra tickets in brackets behind it (the same reading as in the checklist)
                bool open = r.State == ChecklistState.Open;
                string text = (r.Estimated ? "~" : "") + r.Used + " / " + r.Cap + (r.Extra > 0 ? $" (+{r.Extra})" : "");
                stack.Children.Add(Line(r.Label, text, false, open ? "Brush.Accent" : "Brush.TextMuted"));
                shown++;
            }

            // membership, pet auto-loot, access times and the Daeva passes
            foreach ((string key, string label, string text, bool open) in TimeRows(me, now, loc))
            {
                if (ChecklistRows.IsPicked(key))
                {
                    stack.Children.Add(Line(label, text, false, open ? "Brush.Accent" : "Brush.TextMuted"));
                    shown++;
                }
            }
        }

        if (shown == 0)
        {
            stack.Children.Add(Text(loc["Hub.Dash.TodoNone"], false, "Brush.TextMuted"));
        }

        var link = new TextBlock { Text = loc["Hub.Dash.ToChecklist"], Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 8, 0, 0) };
        link.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
        link.MouseLeftButtonUp += (_, _) => openTool("checklist");
        stack.Children.Add(link);
        return stack;
    }

    /// <summary>The time based elements of the checklist as (key, name, text, still running): membership, pet auto-loot, access times, Daeva passes (the experience of the week).</summary>
    private static List<(string Key, string Label, string Text, bool Open)> TimeRows(TicketCharacter me, DateTime now, LocalizationManager loc)
    {
        var rows = new List<(string, string, string, bool)>();
        if (Aion2Stones.Get(me.Name) is { } stones)
        {
            long total = stones.Inventory + stones.CharacterStorage + (Aion2Stones.AccountStorage() ?? stones.AccountStorage);
            rows.Add(("stones", Aion2.Protocol.Aion2ItemNames.NameOf(Aion2Stones.ItemId, loc.Language) ?? "Enhance Stone", total.ToString("N0", System.Globalization.CultureInfo.CurrentCulture), true));
        }

        if (me.Tickets.TryGetValue(Aion2Tickets.PremiumId, out TicketValue member) && member.TimeMs > 0)
        {
            TimeSpan left = DateTimeOffset.FromUnixTimeMilliseconds(member.TimeMs).LocalDateTime - now;
            rows.Add(("sub:premium", loc["Checklist.Premium"], left > TimeSpan.Zero ? ChecklistWindow.LeftText(left) : "–", left > TimeSpan.Zero));
        }

        if (me.Tickets.TryGetValue(Aion2Tickets.AutoLootId, out TicketValue loot))
        {
            TimeSpan left = loot.TimeMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(loot.TimeMs).LocalDateTime - now : TimeSpan.Zero;
            rows.Add(("sub:autoloot", loc["Checklist.AutoLoot"], left > TimeSpan.Zero ? ChecklistWindow.LeftText(left) : "–", left > TimeSpan.Zero));
        }

        foreach (int id in new[] { 3 })
        {
            if (Aion2Tickets.Find(id) is { } def && !Aion2Tickets.IsLocked(me, id) && me.Tickets.TryGetValue(id, out TicketValue t))
            {
                TimeSpan left = TimeSpan.FromMilliseconds(t.TimeMs);
                rows.Add(("time:" + id, def.NameIn(loc.Language), $"{(int)left.TotalHours}:{left.Minutes:00}", left > TimeSpan.Zero));
            }
        }

        foreach (Aion2Tickets.PassDef pass in Aion2Tickets.Passes.Where(p => me.Tickets.ContainsKey(p.TicketId)))
        {
            int week = Math.Min(me.Tickets[pass.TicketId].Bonus, pass.WeeklyLimit);
            rows.Add(("pass:" + pass.TicketId, pass.NameFor(me.ServerId, loc.Language), $"{week:N0} / {pass.WeeklyLimit:N0}", week < pass.WeeklyLimit));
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
            stack.Children.Add(Line(o.Event.NameIn(language), WorldBossText.Duration(o.Start - now) + "  ·  " + o.Start.ToString("HH:mm")));
        }

        if (stack.Children.Count == 0)
        {
            stack.Children.Add(Text(loc["Hub.Dash.NothingSoon"], false, "Brush.TextMuted"));
        }

        return stack;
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
            stack.Children.Add(Line(row.Name, row.Text, row.Now, row.Now ? "Brush.Heal" : "Brush.Accent"));
        }

        if (rows.Count == 0)
        {
            stack.Children.Add(MockTag());
            var first = Aion2FieldBosses.Maps.SelectMany(m => m.Bosses.Select(b => b.NameIn(language))).Distinct().Take(4).ToList();
            string[] times = { "in 12 min 30 s", "in 47 min 05 s", "in 2 h 10 min", "in 5 h 28 min" };
            for (int i = 0; i < first.Count; i++)
            {
                stack.Children.Add(Line(first[i], times[i], false));
            }

            stack.Children.Add(Text(loc["Hub.Dash.BossesNone"], false, "Brush.TextMuted", 11));
        }

        return stack;
    }

    private static UIElement LastFight(List<AttemptRecord> attempts, LocalizationManager loc)
    {
        var stack = new StackPanel();
        AttemptRecord? last = attempts.OrderByDescending(a => a.End).FirstOrDefault();
        if (last is null)
        {
            stack.Children.Add(MockTag());
            stack.Children.Add(Line("Transcendent Bakarma", loc["Hub.Dash.Killed"], true, "Brush.Heal"));
            stack.Children.Add(Line(loc["Hub.Dash.Duration"], WorldBossText.Duration(TimeSpan.FromSeconds(127))));
            stack.Children.Add(Line(loc["Hub.Dash.Damage"], 28000755L.ToString("N0")));
            stack.Children.Add(Line("DPS", 220478.ToString("N0")));
            stack.Children.Add(Line(loc["Hub.Dash.When"], DateTime.Now.AddMinutes(-42).ToString("dd.MM. HH:mm")));
            return stack;
        }

        stack.Children.Add(Line(last.Boss, last.Killed ? loc["Hub.Dash.Killed"] : loc["Hub.Dash.NotKilled"], true, last.Killed ? "Brush.Heal" : "Brush.Danger"));
        stack.Children.Add(Line(loc["Hub.Dash.Duration"], WorldBossText.Duration(last.Duration)));
        stack.Children.Add(Line(loc["Hub.Dash.Damage"], last.Counted.ToString("N0")));
        stack.Children.Add(Line("DPS", last.Duration.TotalSeconds >= 1 ? (last.Counted / last.Duration.TotalSeconds).ToString("N0") : "–"));
        stack.Children.Add(Line(loc["Hub.Dash.When"], last.End.ToString("dd.MM. HH:mm")));
        return stack;
    }

    // ───────────────────────────── fights, best ─────────────────────────────

    private static IReadOnlyList<BossAttempt> AttemptsOf(SessionInfo session)
    {
        // an open stay is not analysed (it is still growing); a closed one once
        if (session.IsOpen)
        {
            return Array.Empty<BossAttempt>();
        }

        var key = (session.Number, session.End);
        if (!Attempts.TryGetValue(key, out var list))
        {
            try
            {
                list = SessionAnalyzer.Analyze(session).Attempts;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                list = Array.Empty<BossAttempt>();
            }

            Attempts[key] = list;
        }

        return list;
    }

    private static void Fights(WrapPanel wrap, DashboardSources src, DateTime now)
    {
        var loc = LocalizationManager.Instance;
        var stack = new StackPanel();
        var sessions = FightHistory.All(src.Sessions());
        foreach (StayRecord s in sessions.Take(60))
        {
            string where = s.ZoneId == 0 ? loc["Sessions.UnknownMap"] : Aion2.Protocol.Aion2Zones.NameOf(s.ZoneId, loc.Language)
                ?? string.Format(loc[s.Kind == SessionKind.Instance ? "Sessions.UnknownInstance" : "Sessions.UnknownZone"], s.ZoneId);
            string when = (s.Start.Date == DateTime.Today ? s.Start.ToString("HH:mm") : s.Start.ToString("dd.MM. HH:mm")) + " – " + s.End.ToString("HH:mm");
            string detail = (s.Kind == SessionKind.Instance ? loc["Sessions.KindInstance"] : loc["Sessions.KindMap"]) + "  ·  " + WorldBossText.Duration(s.End - s.Start)
                + (s.Attempts.Count > 0 ? "  ·  " + s.Attempts.Count + " " + loc["Hub.Dash.BossFights"] : "");
            var row = Line(where + "   " + when, detail, true);
            row.Cursor = System.Windows.Input.Cursors.Hand;
            row.MouseLeftButtonUp += (_, _) => src.OpenSessions();
            stack.Children.Add(row);
            foreach (AttemptRecord a in s.Attempts.OrderBy(x => x.Start))
            {
                var sub = Line("      " + a.Boss, (a.Killed ? "✓ " : "✗ ") + WorldBossText.Duration(a.Duration) + "  ·  " + a.Counted.ToString("N0"), false, a.Killed ? "Brush.Heal" : "Brush.Danger");
                stack.Children.Add(sub);
            }
        }

        if (sessions.Count == 0)
        {
            stack.Children.Add(MockTag());
            DateTime t = DateTime.Now;
            (string Name, string Detail, (string Boss, bool Killed, string Text)[] Fights)[] sample =
            {
                ("Draupnir   " + t.AddMinutes(-42).ToString("HH:mm") + " – " + t.AddMinutes(-31).ToString("HH:mm"), loc["Sessions.KindInstance"] + "  ·  11 min  ·  4 " + loc["Hub.Dash.BossFights"],
                    new[] { ("Predator Saraswati", true, "1 min 26 s  ·  18.591.030"), ("Phantasmal Lakshmi", true, "1 min 14 s  ·  18.583.016"), ("Transcendent Bakarma", false, "1 min 48 s  ·  22.846.804"), ("Transcendent Bakarma", true, "2 min 07 s  ·  28.000.755") }),
                ("Verteron   " + t.AddMinutes(-70).ToString("HH:mm") + " – " + t.AddMinutes(-44).ToString("HH:mm"), loc["Sessions.KindMap"] + "  ·  26 min", Array.Empty<(string, bool, string)>()),
            };
            foreach (var (name, detail, fights) in sample)
            {
                stack.Children.Add(Line(name, detail, true));
                foreach (var (boss, killed, text) in fights)
                {
                    stack.Children.Add(Line("      " + boss, (killed ? "✓ " : "✗ ") + text, false, killed ? "Brush.Heal" : "Brush.Danger"));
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
            .GroupBy(a => a.Boss).Select(g => g.OrderByDescending(a => a.Counted / a.Duration.TotalSeconds).First())
            .OrderByDescending(a => a.Counted / a.Duration.TotalSeconds).Take(20).ToList();
        foreach (AttemptRecord a in best)
        {
            stack.Children.Add(Line(a.Boss + "   " + a.End.ToString("dd.MM. HH:mm"), (a.Counted / a.Duration.TotalSeconds).ToString("N0") + " DPS  ·  " + WorldBossText.Duration(a.Duration), a.Killed, a.Killed ? "Brush.Heal" : "Brush.Accent"));
        }

        if (best.Count == 0)
        {
            stack.Children.Add(MockTag());
            stack.Children.Add(Line("Transcendent Bakarma   " + DateTime.Now.AddMinutes(-42).ToString("dd.MM. HH:mm"), "220.478 DPS  ·  2 min 07 s", true, "Brush.Heal"));
            stack.Children.Add(Line("Predator Saraswati   " + DateTime.Now.AddMinutes(-55).ToString("dd.MM. HH:mm"), "216.246 DPS  ·  1 min 26 s", true, "Brush.Heal"));
            stack.Children.Add(Line("Phantasmal Lakshmi   " + DateTime.Now.AddMinutes(-48).ToString("dd.MM. HH:mm"), "251.122 DPS  ·  1 min 14 s", true, "Brush.Heal"));
        }

        wrap.Children.Add(Card(loc["Hub.Dash.Best"], stack, 1100));
    }

    private static string _statCharacter = "";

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

                var bosses = g.GroupBy(r => r.Boss).Select(b => new BossStat(b.Key, b.Count(), b.Max(r => r.Idps))).OrderByDescending(b => b.Fights).ToList();
                result.Add(new InstanceStat(g.Key, runs, bosses));
            }

            return result.OrderByDescending(r => r.Runs).ToList();
        }

        source = Upload.RunStatsClient.Allowed() ? loc["Hub.Stats.SourceLocalAsking"] : loc["Hub.Stats.SourceLocal"];
        if (mock)
        {
            source = loc["Hub.Dash.Mock"];
        }

        return localInstances.GroupBy(s => s.ZoneId).Select(g => new InstanceStat(ZoneName(g.Key, SessionKind.Instance, loc), g.Count(),
            g.SelectMany(s => s.Attempts).GroupBy(a => a.Boss).Select(b => new BossStat(b.Key, b.Count(), b.Where(a => a.Duration.TotalSeconds >= 10).Select(a => a.Counted / a.Duration.TotalSeconds).DefaultIfEmpty(0).Max())).OrderByDescending(b => b.Fights).ToList()))
            .OrderByDescending(r => r.Runs).ToList();
    }

    private static UIElement Bar(double share, string brush = "Brush.Accent", double width = 360)
    {
        var track = new Border { Height = 10, Width = width, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center };
        track.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        var fill = new Border { Height = 10, Width = Math.Max(3, width * share), CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Left };
        fill.SetResourceReference(Border.BackgroundProperty, brush);
        track.Child = fill;
        return track;
    }

    /// <summary>The instances as bars, the most run on top: ten at first, the rest behind "show all".</summary>
    private static UIElement InstanceBars(List<InstanceStat> stats, LocalizationManager loc, bool mock, string source)
    {
        var stack = new StackPanel();
        if (mock)
        {
            stack.Children.Add(MockTag());
        }

        stack.Children.Add(Text(source, false, "Brush.TextMuted", 11));
        if (stats.Count == 0)
        {
            stack.Children.Add(Text(loc["Hub.Dash.NoFights"], false, "Brush.TextMuted"));
            return stack;
        }

        int most = stats.Max(s => s.Runs);
        var shown = _allInstances ? stats : stats.Take(10).ToList();
        foreach (InstanceStat s in shown)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            var name = Text(s.Name, false);
            var bar = Bar(most == 0 ? 0 : (double)s.Runs / most);
            Grid.SetColumn(bar, 1);
            var count = Text($"×{s.Runs}", true, "Brush.Accent");
            count.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(count, 2);
            row.Children.Add(name);
            row.Children.Add(bar);
            row.Children.Add(count);
            stack.Children.Add(row);
        }

        if (stats.Count > 10)
        {
            var more = Text(_allInstances ? "▴ " + loc["Hub.Stats.Fewer"] : "▾ " + string.Format(loc["Hub.Stats.ShowAll"], stats.Count), true, "Brush.Accent");
            more.Cursor = System.Windows.Input.Cursors.Hand;
            more.Margin = new Thickness(0, 6, 0, 0);
            more.MouseLeftButtonUp += (_, _) => _allInstances = !_allInstances;
            stack.Children.Add(more);
        }

        return stack;
    }

    /// <summary>The bosses grouped by instance: each instance one line that opens to its bosses (fights and best iDPS with a bar) - a hundred bosses stay readable.</summary>
    private static UIElement BossGroups(List<InstanceStat> stats, LocalizationManager loc, bool mock)
    {
        var stack = new StackPanel();
        if (mock)
        {
            stack.Children.Add(MockTag());
        }

        foreach (InstanceStat s in stats.Where(s => s.Bosses.Count > 0).Take(40))
        {
            bool open = OpenInstances.Contains(s.Name);
            var head = new Grid { Margin = new Thickness(0, 4, 0, 2), Background = System.Windows.Media.Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = Text((open ? "▾ " : "▸ ") + s.Name, true);
            var info = Text($"{s.Bosses.Count} {loc["Hub.Stats.Bosses"]}  ·  {s.Bosses.Sum(b => b.Fights)} {loc["Hub.Dash.BossFights"]}", false, "Brush.TextMuted", 12);
            Grid.SetColumn(info, 1);
            head.Children.Add(title);
            head.Children.Add(info);
            string key = s.Name;
            head.MouseLeftButtonUp += (_, _) =>
            {
                if (!OpenInstances.Remove(key))
                {
                    OpenInstances.Add(key);
                }
            };
            stack.Children.Add(head);
            if (!open)
            {
                continue;
            }

            double best = s.Bosses.Max(b => b.BestIdps);
            foreach (BossStat b in s.Bosses)
            {
                var row = new Grid { Margin = new Thickness(18, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
                var bar = Bar(best <= 0 ? 0 : b.BestIdps / best, "Brush.Heal", 300);
                Grid.SetColumn(bar, 1);
                var right = Text($"×{b.Fights}   {(b.BestIdps > 0 ? b.BestIdps.ToString("N0") + " iDPS" : "")}", false, "Brush.Accent");
                right.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(right, 2);
                row.Children.Add(Text(b.Name, false));
                row.Children.Add(bar);
                row.Children.Add(right);
                stack.Children.Add(row);
            }
        }

        if (stack.Children.Count == (mock ? 1 : 0))
        {
            stack.Children.Add(Text(loc["Hub.Dash.NoFights"], false, "Brush.TextMuted"));
        }

        return stack;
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
        var chips = new WrapPanel { Margin = new Thickness(8, 8, 8, 0), Width = 1100 };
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

        // the time line: one line per character (gear score), or for the chosen one gear score and combat power; made-up lines until a character has two looks
        var lines = new List<TimelineChart.Series>();
        var lineNames = _statCharacter.Length > 0 ? new List<string> { _statCharacter } : names;
        for (int i = 0; i < lineNames.Count; i++)
        {
            // looks at the character itself (worn pieces, boards, combat power) when there are two or more, else the gear scores the logins listed
            var own = GameLog.Snapshots(lineNames[i]);
            var points = own.Count >= 2 ? own : GameLog.GearScores(lineNames[i]);
            if (points.Count >= 2)
            {
                lines.Add(new TimelineChart.Series(lineNames[i], TimelineChart.Palette[i % TimelineChart.Palette.Length], points));
            }
        }

        var timeline = new StackPanel();
        if (lines.Count == 0)
        {
            timeline.Children.Add(MockTag());
            lines.Add(new TimelineChart.Series(_statCharacter.Length > 0 ? _statCharacter : "Veyra", TimelineChart.Palette[0], TimelineChart.Sample()));
        }

        timeline.Children.Add(TimelineChart.Build(lines, withPower: lines.Count == 1));
        wrap.Children.Add(Card(loc["Hub.Stats.Timeline"], timeline, 1110));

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
            overview.Children.Add(Line(loc["Hub.Stats.Period"], siteRuns.Min(r => r.At).ToString("dd.MM.yyyy") + " – " + siteRuns.Max(r => r.At).ToString("dd.MM.yyyy")));
            overview.Children.Add(Text(loc["Hub.Stats.ThisPc"] + ": " + instances.Count + " " + loc["Hub.Stats.Instances"] + ", " + attempts.Count + " " + loc["Hub.Dash.BossFights"], false, "Brush.TextMuted", 11));
        }
        else
        {
            overview.Children.Add(Line(loc["Hub.Stats.InstanceRuns"], instances.Count.ToString(), true));
            overview.Children.Add(Line(loc["Hub.Stats.MapStays"], (shown.Count - instances.Count).ToString()));
            overview.Children.Add(Line(loc["Hub.Stats.Time"], WorldBossText.Duration(TimeSpan.FromSeconds(shown.Sum(s => (s.End - s.Start).TotalSeconds)))));
            overview.Children.Add(Line(loc["Hub.Stats.Kills"], attempts.Count(a => a.Killed).ToString(), false, "Brush.Heal"));
            overview.Children.Add(Line(loc["Hub.Stats.Wipes"], attempts.Count(a => !a.Killed).ToString(), false, "Brush.Danger"));
        }

        wrap.Children.Add(Card(loc["Hub.Stats.Overview"], overview, 520));
        wrap.Children.Add(Card(loc["Hub.Stats.Instances"], InstanceBars(stats, loc, mock, source), 1110));
        wrap.Children.Add(Card(loc["Hub.Stats.Bosses"], BossGroups(stats, loc, mock), 1110));

        var progress = new StackPanel();
        foreach (var d in developments.Where(d => _statCharacter.Length == 0 || d.Name == _statCharacter))
        {
            progress.Children.Add(Line(d.Name, string.Format(loc["Hub.Stats.Since"], d.Since.ToString("dd.MM.yyyy")), true));
            progress.Children.Add(Line("      " + loc["Hub.Stats.Level"], d.FirstLevel == d.Level ? d.Level.ToString() : $"{d.FirstLevel} → {d.Level}"));
            progress.Children.Add(Line("      " + loc["Hub.Stats.ItemLevel"], d.FirstItemLevel == d.ItemLevel ? d.ItemLevel.ToString() : $"{d.FirstItemLevel} → {d.ItemLevel}"));
        }

        if (progress.Children.Count == 0)
        {
            progress.Children.Add(MockTag());
            progress.Children.Add(Line("Veyra", string.Format(loc["Hub.Stats.Since"], DateTime.Now.AddDays(-20).ToString("dd.MM.yyyy")), true));
            progress.Children.Add(Line("      " + loc["Hub.Stats.Level"], "43 → 45"));
            progress.Children.Add(Line("      " + loc["Hub.Stats.ItemLevel"], "2780 → 3011"));
        }

        wrap.Children.Add(Card(loc["Hub.Stats.Progress"], progress, 520));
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

    private static async Task CheckUpdateAsync(TextBlock status, LocalizationManager loc)
    {
        try
        {
            var info = await UpdateService.CheckAsync();
            status.Text = info is null ? loc["Hub.Dash.UpToDate"] : string.Format(loc["Hub.Dash.Available"], info.TargetFullRelease.Version);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            status.Text = loc["Hub.Dash.CheckFailed"];
        }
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
        var stack = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var caption = new TextBlock { Text = title.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold };
        caption.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
        if (open is not null)
        {
            var link = new TextBlock { Text = "↗", Cursor = System.Windows.Input.Cursors.Hand, FontSize = 14 };
            link.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
            link.MouseLeftButtonUp += (_, _) => open();
            DockPanel.SetDock(link, Dock.Right);
            head.Children.Add(link);
        }

        head.Children.Add(caption);
        stack.Children.Add(head);
        stack.Children.Add(body);
        var card = new Border { Width = width, Margin = new Thickness(8), Padding = new Thickness(16, 12, 16, 14), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top, Child = stack };
        card.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        return card;
    }

    internal static TextBlock Text(string text, bool bold = false, string brush = "Brush.Text", double size = 13)
    {
        var block = new TextBlock { Text = text, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = size < 13 || brush == "Brush.TextMuted" ? TextWrapping.Wrap : TextWrapping.NoWrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    private static readonly System.Windows.Media.Brush OdyleStonesBrush = Frozen(System.Windows.Media.Color.FromRgb(0x6C, 0xB4, 0xFF));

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

    private static Grid Line(string left, UIElement right)
    {
        var grid = Line(left, "");
        grid.Children.RemoveAt(1);
        if (right is FrameworkElement fe)
        {
            fe.Margin = new Thickness(12, 0, 0, 0);
        }

        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return grid;
    }

    private static Grid Line(string left, string right, bool strong = false, string rightBrush = "Brush.Accent")
    {
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 4), Background = System.Windows.Media.Brushes.Transparent };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var l = Text(left, strong);
        var r = Text(right, true, rightBrush);
        r.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(r, 1);
        grid.Children.Add(l);
        grid.Children.Add(r);
        return grid;
    }
}
