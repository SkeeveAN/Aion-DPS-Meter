using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AionDPS.Ui;

/// <summary>
/// The overlay designer (2.0): a hotkey puts the program into a mode in which every overlay can be moved, scaled and cropped at once. The game behind is dimmed, a grid
/// is drawn, a small bar says how to leave, and a round "+" lists the overlays that are off. Right-click on an overlay sets how clear its content and its background are.
/// While the mode is on the "locked" flags of all overlays read as unlocked (<see cref="Override"/>); they are never written to the file that way (<see cref="RestoreLocks"/>).
/// </summary>
public static class OverlayDesigner
{
    private static readonly string[] LockFlags =
    {
        "AssistOverlayLocked", "NetworkOverlayLocked", "LootOverlayLocked", "CraftOverlayLocked", "DummyOverlayLocked", "CombatOverlayLocked",
        "CombatCastOverlayLocked", "CombatHpOverlayLocked", "PetFarmLocked", "PetInfoLocked", "BossOverlayLocked", "TimetableLocked", "PetListLocked", "HotkeyOverlayLocked", "WidgetOverlaysLocked", "OwnBarsOverlayLocked",
    };

    private static readonly PropertyInfo[] LockProps = LockFlags.Select(n => typeof(MeterSettings).GetProperty(n)!).ToArray();
    private static object?[]? _saved;
    private static DesignerBackdrop? _backdrop;
    private static DesignerBar? _bar;
    private static DesignerPlus? _plus;
    private static Window? _panel;
    private static Action? _refresh;
    private static System.Windows.Threading.DispatcherTimer? _tick;
    private static readonly DesignerGroups Groups = new();

    /// <summary>Overlay windows that are not <see cref="MovableOverlay"/>s (the timetable, the pet counter); set by the main window.</summary>
    public static Func<IEnumerable<Window>>? Extra { get; set; }

    internal static IEnumerable<Window> OverlayWindows() =>
        MovableOverlay.All.Cast<Window>().Concat(Extra?.Invoke() ?? Enumerable.Empty<Window>()).Where(w => w.IsVisible);

    /// <summary>The name an overlay has in the designer's tags (by its window title).</summary>
    internal static string NameOf(string title)
    {
        if (WidgetKind.IsOverlayTitle(title))
        {
            string widgetId = WidgetKind.IdOfTitle(title);
            return widgetId == "targetpower" ? LocalizationManager.Instance["Designer.PlayerInfo"] : WidgetKind.TitleOf(widgetId) ?? title;
        }

        string? key = title switch
        {
            OverlayPlaces.BossHp => "Settings.Combat.CardBossHp",
            OverlayPlaces.OwnBars => "Settings.OwnBars",
            OverlayPlaces.BossCast => "Settings.Combat.CardBossCast",
            OverlayPlaces.TargetOfTarget => "Combat.Element.TargetOfTarget",
            OverlayPlaces.PetMap => "Designer.MapName",
            OverlayPlaces.PetList => "Designer.PetListName",
            OverlayPlaces.PetInfo => "Designer.PetInfo",
            OverlayPlaces.Loot => "Main.MenuTools.Loot",
            OverlayPlaces.Craft => "Main.MenuTools.Craft",
            OverlayPlaces.Network => "Settings.Nav.Network",
            OverlayPlaces.Assist => "Main.MenuTools.Assist",
            OverlayPlaces.Dummy => "Main.MenuTools.DummyTest",
            OverlayPlaces.Timetable => "Settings.Nav.Timetable",
            OverlayPlaces.WorldBoss => "Settings.Nav.Boss",
            OverlayPlaces.Hotkeys => "Settings.Hotkey.HotkeyOverlay",
            _ => null,
        };
        return key is null ? title : LocalizationManager.Instance[key];
    }

    public static bool Active { get; private set; }

    /// <summary>For pictures of the designer's buttons without the designer: pretends it is on.</summary>
    internal static void ShowAsActiveForPicture(bool on) => Active = on;

    /// <summary>The designer came on or went off (the live meter widget shows its mode buttons only while it is on).</summary>
    public static event Action? ActiveChanged;

    /// <summary>Switches the mode on or off. <paramref name="refresh"/> makes the overlays read the settings again (called after every change).</summary>
    public static void Toggle(Action refresh)
    {
        if (Active)
        {
            End();
        }
        else
        {
            Begin(refresh);
        }
    }

    private static void Begin(Action refresh)
    {
        var disk = MeterSettings.LoadRaw();
        _saved = LockProps.Select(p => p.GetValue(disk)).ToArray();
        _refresh = refresh;
        Active = true;
        ActiveChanged?.Invoke();
        _backdrop = new DesignerBackdrop();
        _bar = new DesignerBar(refresh);
        _plus = new DesignerPlus(refresh);
        _backdrop.Show();
        _backdrop.TakeForeground();
        refresh();
        _bar.Show();
        _plus.Show();
        OverlayDocking.GuideChanged += OnGuide;
        _tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _tick.Tick += (_, _) =>
        {
            _backdrop?.UpdateTags(OverlayWindows().ToList());
            Groups.Refresh();
        };
        _tick.Start();
        _backdrop.TakeForeground(); // the designer is in the foreground, not the game ...
        BringToFront(); // ... and the overlays and the designer's own windows stand above the dimming again (the foreground window of the topmost band is the one on top)
    }

    /// <summary>Set when the designer was started by a click in the hub: what to do when it ends (true: the "Done" button was clicked, the hub comes back to the front; false: it ended another way, the hub only gets its state back and does not move).</summary>
    public static Action<bool>? ReturnTo { get; set; }

    private static void End()
    {
        Action<bool>? back = ReturnTo;
        ReturnTo = null;
        back?.Invoke(false);
        Active = false;
        ActiveChanged?.Invoke();
        OverlayDocking.GuideChanged -= OnGuide;
        _tick?.Stop();
        _tick = null;
        Groups.CloseAll();
        _panel?.Close();
        _panel = null;
        _bar?.Close();
        _plus?.Close();
        _backdrop?.Close();
        _bar = null;
        _plus = null;
        _backdrop = null;
        _saved = null;
        _refresh?.Invoke();
    }

    private static void OnGuide(Rect? line) => _backdrop?.ShowGuide(line);

    /// <summary>The overlays above the dimming, the bar and the "+" above the overlays.</summary>
    public static void BringToFront()
    {
        foreach (Window overlay in OverlayWindows().ToList())
        {
            NativeOverlay.KeepOnTop(new System.Windows.Interop.WindowInteropHelper(overlay).Handle);
        }

        RaiseChrome();
    }

    /// <summary>The designer's own windows above all overlays (the main window raises the overlays once a second and calls this after it).</summary>
    public static void RaiseChrome()
    {
        if (!Active)
        {
            return;
        }

        Groups.RaiseAll();
        _bar?.RaiseToFront();
        _plus?.RaiseToFront();
        if (_panel is { IsLoaded: true } p)
        {
            NativeOverlay.KeepOnTop(new System.Windows.Interop.WindowInteropHelper(p).Handle);
        }
    }

    /// <summary>The name of the settings flag that locks an overlay (null: none known).</summary>
    private static string? LockFlagOf(string title) => title switch
    {
        OverlayPlaces.Assist => "AssistOverlayLocked", OverlayPlaces.Network => "NetworkOverlayLocked", OverlayPlaces.Loot => "LootOverlayLocked", OverlayPlaces.Craft => "CraftOverlayLocked",
        OverlayPlaces.Dummy => "DummyOverlayLocked", OverlayPlaces.WorldBoss => "BossOverlayLocked", OverlayPlaces.Hotkeys => "HotkeyOverlayLocked", OverlayPlaces.Timetable => "TimetableLocked",
        OverlayPlaces.PetMap => "PetFarmLocked", OverlayPlaces.PetList => "PetListLocked", OverlayPlaces.PetInfo => "PetInfoLocked", OverlayPlaces.BossCast => "CombatCastOverlayLocked",
        OverlayPlaces.BossHp => "CombatHpOverlayLocked", OverlayPlaces.TargetOfTarget => "CombatOverlayLocked", OverlayPlaces.OwnBars => "OwnBarsOverlayLocked",
        _ when WidgetKind.IsOverlayTitle(title) => "WidgetOverlaysLocked",
        _ => null,
    };

    /// <summary>Whether the overlay is locked as the player set it (the designer's unlocked reading is not what counts here).</summary>
    internal static bool GetLocked(string title)
    {
        string? flag = LockFlagOf(title);
        if (flag is null)
        {
            return false;
        }

        int i = Array.IndexOf(LockFlags, flag);
        MeterSettings s = Active && _saved is not null ? MeterSettings.LoadRaw() : MeterSettings.Load();
        object? value = Active && _saved is not null && i >= 0 ? _saved[i] : typeof(MeterSettings).GetProperty(flag)!.GetValue(s);
        if (value is bool b)
        {
            return b;
        }

        // an unset flag follows the one it falls back on
        string? fallback = flag switch { "HotkeyOverlayLocked" => "PetFarmLocked", "PetListLocked" => "PetFarmLocked", "CombatCastOverlayLocked" or "CombatHpOverlayLocked" => "CombatOverlayLocked", _ => null };
        return fallback is null || (bool)typeof(MeterSettings).GetProperty(fallback)!.GetValue(s)!;
    }

    /// <summary>Locks or unlocks an overlay (while the designer is on, the real value waits in the saved ones until it ends).</summary>
    internal static void SetLocked(string title, bool locked)
    {
        string? flag = LockFlagOf(title);
        if (flag is null)
        {
            return;
        }

        int i = Array.IndexOf(LockFlags, flag);
        if (Active && _saved is not null && i >= 0)
        {
            _saved[i] = locked;
            return;
        }

        MeterSettings s = MeterSettings.Load();
        typeof(MeterSettings).GetProperty(flag)!.SetValue(s, locked);
        s.Save();
    }

    /// <summary>Called by a settings file that was just read: while the mode is on, every overlay reads as unlocked.</summary>
    public static void Override(MeterSettings s)
    {
        if (!Active)
        {
            return;
        }

        foreach (PropertyInfo p in LockProps)
        {
            p.SetValue(s, p.PropertyType == typeof(bool?) ? (bool?)false : false);
        }
    }

    /// <summary>Called before a settings file is written: the real values of the locks go to the file, not the unlocked reading.</summary>
    public static void RestoreLocks(MeterSettings s)
    {
        if (!Active || _saved is null)
        {
            return;
        }

        for (int i = 0; i < LockProps.Length; i++)
        {
            LockProps[i].SetValue(s, _saved[i]);
        }
    }

    // ───────────────────────────── the overlays and what "off" means for each ─────────────────────────────

    /// <summary>One overlay as the "+" lists it: its name, whether it is on, how to switch it on.</summary>
    private sealed record Entry(string NameKey, Func<MeterSettings, bool> On, Action<MeterSettings> SwitchOn, string Title = "", Action<MeterSettings>? SwitchOff = null);

    private static readonly Entry[] Entries =
    {
        new("Designer.MapName", s => s.PetMapShowMap, s => s.PetMapShowMap = true, OverlayPlaces.PetMap, s => s.PetMapShowMap = false),
        new("Designer.PetListName", s => s.PetMapShowList, s => s.PetMapShowList = true, OverlayPlaces.PetList, s => s.PetMapShowList = false),
        new("Designer.PetInfo", s => s.ShowPetFarm, s => s.ShowPetFarm = true, OverlayPlaces.PetInfo, s => s.ShowPetFarm = false),
        new("Settings.Combat.CardBossHp", s => s.ShowBossHp, s => s.ShowBossHp = true, OverlayPlaces.BossHp, s => s.ShowBossHp = false),
        new("Settings.Combat.CardBossCast", s => s.CombatShowBossCast, s => s.CombatShowBossCast = true, OverlayPlaces.BossCast, s => s.CombatShowBossCast = false),
        new("Combat.Element.TargetOfTarget", s => s.CombatShowTargetOfTarget, s => s.CombatShowTargetOfTarget = true, OverlayPlaces.TargetOfTarget, s => s.CombatShowTargetOfTarget = false),
        new("Settings.OwnBars", s => s.ShowOwnBars, s => s.ShowOwnBars = true, OverlayPlaces.OwnBars, s => s.ShowOwnBars = false),
        new("Main.MenuTools.Loot", s => s.ShowLootOverlay, s => s.ShowLootOverlay = true, OverlayPlaces.Loot, s => s.ShowLootOverlay = false),
        new("Main.MenuTools.Craft", s => s.ShowCraftOverlay, s => s.ShowCraftOverlay = true, OverlayPlaces.Craft, s => s.ShowCraftOverlay = false),
        new("Settings.Nav.Network", s => s.ShowNetworkOverlay, s => s.ShowNetworkOverlay = true, OverlayPlaces.Network, s => s.ShowNetworkOverlay = false),
        new("Main.MenuTools.Assist", s => s.ShowAssistOverlay, s => s.ShowAssistOverlay = true, OverlayPlaces.Assist, s => s.ShowAssistOverlay = false),
        new("Main.MenuTools.DummyTest", s => s.ShowDummyOverlay, s => s.ShowDummyOverlay = true, OverlayPlaces.Dummy, s => s.ShowDummyOverlay = false),
        new("Settings.Nav.Timetable", s => s.ShowTimetable, s => s.ShowTimetable = true, OverlayPlaces.Timetable, s => s.ShowTimetable = false),
        new("Settings.Nav.Boss", s => s.ShowBossOverlay, s => s.ShowBossOverlay = true, OverlayPlaces.WorldBoss, s => s.ShowBossOverlay = false),
        new("Settings.Hotkey.HotkeyOverlay", s => s.ShowHotkeyOverlay, s => s.ShowHotkeyOverlay = true, OverlayPlaces.Hotkeys, s => s.ShowHotkeyOverlay = false),
    };

    /// <summary>The tools that are switched off do not appear in the "+" (their overlays cannot be on).</summary>
    private static readonly Dictionary<string, string> ToolOfName = new()
    {
        ["Designer.MapName"] = "petmap", ["Designer.PetListName"] = "petmap", ["Designer.PetInfo"] = "petmap",
        ["Settings.Combat.CardBossHp"] = "combat", ["Settings.Combat.CardBossCast"] = "combat", ["Combat.Element.TargetOfTarget"] = "combat", ["Settings.OwnBars"] = "combat",
        ["Main.MenuTools.Loot"] = "loot", ["Main.MenuTools.Craft"] = "craft", ["Settings.Nav.Network"] = "network", ["Main.MenuTools.Assist"] = "assist",
        ["Main.MenuTools.DummyTest"] = "dummy", ["Settings.Nav.Timetable"] = "timetable", ["Settings.Nav.Boss"] = "boss",
    };

    /// <summary>Takes an overlay off the screen (the "Hide" of its panel); it comes back with the "+".</summary>
    internal static void Hide(string title)
    {
        if (WidgetKind.IsOverlayTitle(title))
        {
            WidgetOverlayWindow.SetOn(WidgetKind.IdOfTitle(title), false);
            _refresh?.Invoke();
            BringToFront();
            return;
        }

        Entry? entry = Entries.FirstOrDefault(e => e.Title == title);
        if (entry?.SwitchOff is null)
        {
            return;
        }

        var fresh = MeterSettings.Load();
        entry.SwitchOff(fresh);
        fresh.Save();
        _refresh?.Invoke();
        BringToFront();
    }

    /// <summary>What the "+" lists: the overlays that are off, then the widgets of the dashboard and the pages of the app that are not yet over the game. Group 0 = overlays, 1 = widgets, 2 = pages.
    /// A name that an overlay already has is not listed again as a widget or page (the world boss overlay and the world boss widget, the update widget and the update page).</summary>
    internal static List<(string Name, Action SwitchOn, int Group, string? Info)> Off()
    {
        var s = MeterSettings.Load();
        var loc = LocalizationManager.Instance;
        var list = new List<(string, Action, int, string?)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Entry e in Entries)
        {
            names.Add(loc[e.NameKey]);
            if (e.On(s))
            {
                continue;
            }

            Entry entry = e;
            string? info = e.NameKey == "Settings.Nav.Timetable" ? loc["Designer.Info.Timetable"]
                : ToolOfName.TryGetValue(e.NameKey, out string? tool) ? loc["Tool.Desc." + tool] : null;
            list.Add((loc[e.NameKey], () =>
            {
                var fresh = MeterSettings.Load();
                entry.SwitchOn(fresh);
                fresh.Save();
                _refresh?.Invoke();
                BringToFront();
            }, 0, info));
        }

        void AddWidget(string id, string name, int group)
        {
            // the widget "Timetable" is the timetable (the same list of events): the "+" offers it once, as the timetable
            // the name is taken first, even when this one is already on: a later group (the pages) must not offer the same name again; the overlay wins over the widget, the widget over the page
            bool fresh = names.Add(name);
            if (id == "soon" || WidgetOverlayWindow.IsOn(s, id) || !fresh)
            {
                return;
            }

            list.Add((name, () =>
            {
                WidgetOverlayWindow.SetOn(id, true);
                _refresh?.Invoke();
                BringToFront();
                if (id == "meter")
                {
                    // the live meter asks which mode it should show
                    MovableOverlay? added = MovableOverlay.All.FirstOrDefault(w => w.Title == WidgetKind.OverlayPrefix + "meter" && w.IsVisible);
                    if (added is not null)
                    {
                        ShowOverlaySettings(added);
                    }
                }
            }, group, null));
        }

                // only these widgets are offered, as overlays (the other widgets of the dashboard are not offered over the game)
        string[] asOverlay = { "meter", "todo", "checkall", "targetpower", "ludraguide", "farmmap", "farmlegend", DebuffSelfView.Id, DebuffSpreadView.Id, KilledByView.Id, ClockView.LocalId, ClockView.ServerId };
        foreach (HubDashboard.Widget widget in HubDashboard.Widgets)
        {
            if (asOverlay.Contains(widget.Id))
            {
                AddWidget(widget.Id, widget.Id == "targetpower" ? loc["Designer.PlayerInfo"] : loc[widget.TitleKey], 0);
            }
        }

        // the pages of the app are not offered any more (only the overlays and the widgets)
        // the order of the "+" (the rest keeps its place at the end)
        string[] order =
        {
            loc["Hub.LiveMeter"], loc["Hub.Dash.TodoTitle"], loc["Designer.PetInfo"], loc["Designer.PlayerInfo"], loc["Designer.MapName"], loc["Designer.PetListName"], loc["Settings.FarmMap.Title"],
            loc["Settings.FarmMap.LegendTitle"], loc["Settings.OwnBars"], loc["Settings.Combat.CardBossHp"], loc["Settings.Combat.CardBossCast"], loc["Settings.Combat.LudraGuide"],
            loc["Combat.Element.TargetOfTarget"], loc["Settings.Nav.Timetable"], loc["Settings.Nav.Boss"], loc["Main.MenuTools.Craft"], loc["Main.MenuTools.Assist"],
            loc["Main.MenuTools.Loot"], loc["Settings.Nav.Network"], loc["Main.MenuTools.DummyTest"], loc["Settings.Hotkey.HotkeyOverlay"],
        };
        int Rank((string Name, Action SwitchOn, int Group, string? Info) item)
        {
            int i = Array.IndexOf(order, item.Name);
            return i < 0 ? order.Length : i;
        }

        return list.OrderBy(Rank).ToList();
    }

    // ───────────────────────────── the opacity of one overlay ─────────────────────────────

    /// <summary>The settings of the tool an overlay belongs to as a page (set by the hub controller); null where the tool has none.</summary>
    internal static Func<string, ToolPage?>? ToolSettings { get; set; }

    /// <summary>Makes every overlay read the settings again (for a change made outside the designer, with Alt held).</summary>
    internal static Action? RefreshAll { get; set; }

    /// <summary>Opens the general settings of the voice output (the boss cast bar's window points there with an arrow).</summary>
    internal static Action? OpenSpeechSettings { get; set; }

    private static string? ToolOf(string title) => title switch
    {
        OverlayPlaces.Network => "network", OverlayPlaces.Craft => "craft", OverlayPlaces.Assist => "assist", OverlayPlaces.BossCast => "combat.cast", OverlayPlaces.TargetOfTarget => "combat.target", OverlayPlaces.OwnBars => "combat.own",
        OverlayPlaces.Timetable => "timetable.events", OverlayPlaces.WorldBoss => "boss", OverlayPlaces.PetMap => "petmap.map", OverlayPlaces.PetList => "petmap.list", OverlayPlaces.PetInfo => "petmap.farm",
        _ => null,
    };

    /// <summary>The gear of an overlay: one window of its own with how the overlay looks (clearness, colours, reset, hide) above all the settings of its tool. Opens in the designer and while Alt is held.</summary>
    internal static void ShowOverlaySettings(Window overlay)
    {
        if (!Active && !AltMode.Overlays)
        {
            return;
        }

        _panel?.Close();
        Window win = BuildSettingsWindow(overlay.Title);
        win.Closed += (_, _) =>
        {
            if (ReferenceEquals(_panel, win))
            {
                _panel = null;
            }
        };
        _panel = win;
        // next to the overlay (right of it, else left of it), inside the screen
        Rect area = SystemParameters.WorkArea;
        double right = overlay.Left + overlay.ActualWidth + 8;
        win.Left = right + win.Width <= area.Right ? right : Math.Max(area.Left, overlay.Left - win.Width - 8);
        win.Top = Math.Clamp(overlay.Top, area.Top, Math.Max(area.Top, area.Bottom - 400));
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Show();
        NativeOverlay.KeepOnTop(new System.Windows.Interop.WindowInteropHelper(win).Handle);
    }

    /// <summary>The window of the gear, built but not shown (also for the pictures).</summary>
    internal static Window BuildSettingsWindow(string title)
    {
        var look = new OpacityPanel(title, Debounced);
        var card = (Border)look.Content;
        look.Content = null;
        card.Margin = new Thickness(0);
        card.Effect = null;
        card.CornerRadius = new CornerRadius(0);
        card.BorderThickness = new Thickness(0, 0, 0, 1);
        if (card.Child is StackPanel { Children.Count: > 0 } cardStack && cardStack.Children[0] is TextBlock)
        {
            cardStack.Children.RemoveAt(0); // the name is in the title bar
        }

        string? tool = ToolOf(title);
        ToolPage? page = tool is not null && (tool == "assist" || ToolSettingsPage.HasSettings(tool)) ? ToolSettings?.Invoke(tool == "assist" ? "cfg.assist" : "hub.cfg." + tool) : null;
        var dock = new DockPanel();
        if (title == OverlayPlaces.BossCast)
        {
            // the voice output is no part of this window: an arrow at the top right opens its general settings
            var arrow = Chip(LocalizationManager.Instance["Settings.Speech.Title"] + "  →");
            arrow.Margin = new Thickness(0);
            arrow.HorizontalAlignment = HorizontalAlignment.Right;
            arrow.VerticalAlignment = VerticalAlignment.Bottom;
            arrow.Click += (_, _) => OpenSpeechSettings?.Invoke();
            var host = new Grid();
            host.Children.Add(card);
            arrow.Margin = new Thickness(0, 0, 14, 14);
            host.Children.Add(arrow);
            DockPanel.SetDock(host, Dock.Top);
            dock.Children.Add(host);
        }
        else
        {
            DockPanel.SetDock(card, Dock.Top);
            dock.Children.Add(card);
        }
        if (page is not null)
        {
            dock.Children.Add(page.Content);
        }

        // a small window of its own in the game, in the look of the overlays (gold rim, a little see-through), not a window of the client
        string name = NameOf(title);
        var close = new TextBlock { Text = "✕", Foreground = Muted, FontSize = 13, Cursor = Cursors.Hand, Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        var heading = new TextBlock { Text = name, Foreground = Orange, FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        var header = new DockPanel { Margin = new Thickness(14, 8, 10, 8), Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(heading);
        var body = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        body.Children.Add(header);
        body.Children.Add(dock);
        var frame = new Border
        {
            Child = body, BorderBrush = Orange, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Margin = new Thickness(8), ClipToBounds = true,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.55 },
        };
        frame.SetResourceReference(Border.BackgroundProperty, "Brush.Window");
        double pageWidth = page is null ? 440 : tool == "timetable.events" ? 640 : tool == "assist" ? 720 : 540;
        var win = new Window
        {
            Title = name, Topmost = true, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize, Content = frame, Width = pageWidth + 16, Opacity = 0.93, SizeToContent = SizeToContent.Height,
            MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 80),
        };
        AltTabHidden.Apply(win);
        ThemedChrome.AddControlStyles(win);
        close.MouseLeftButtonUp += (_, _) => win.Close();
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                win.DragMove();
            }
        };
        look.Closed += (_, _) => win.Close(); // reset, hide and done of the look part close the whole window
        win.Closed += (_, _) => page?.Cleanup?.Invoke();
        return win;
    }

    private static System.Windows.Threading.DispatcherTimer? _debounce;

    /// <summary>A slider moves many times a second: the overlays read the settings again once it rests for a moment.</summary>
    private static void Debounced()
    {
        _debounce ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _debounce.Tick -= OnDebounce;
        _debounce.Tick += OnDebounce;
        _debounce.Stop();
        _debounce.Start();
    }

    private static void OnDebounce(object? sender, EventArgs e)
    {
        _debounce?.Stop();
        if (Active)
        {
            _refresh?.Invoke();
            BringToFront();
        }
        else
        {
            RefreshAll?.Invoke();
        }
    }

    /// <summary>The background opacity of an overlay as it is stored (a few overlays keep it in a field of their own).</summary>
    internal static double GetBackground(MeterSettings s, string title) => title switch
    {
        OverlayPlaces.BossHp => s.BossHpOpacity,
        OverlayPlaces.BossCast => s.CombatCastOpacity,
        OverlayPlaces.TargetOfTarget => s.CombatTargetOpacity,
        OverlayPlaces.PetMap => s.PetMapOpacity,
        OverlayPlaces.Timetable => s.TimetableOpacity ?? s.OverlayOpacity,
        _ => s.OverlayOpacities.GetValueOrDefault(title, 0.6),
    };

    /// <summary>The opacity of the background as the player set it; false when none was set (the overlay keeps its own dark colour).</summary>
    internal static bool TryGetBackground(MeterSettings s, string title, out double value)
    {
        if (title == OverlayPlaces.Timetable)
        {
            value = s.TimetableOpacity ?? s.OverlayOpacity;
            return true;
        }

        if (title == OverlayPlaces.PetInfo)
        {
            value = s.OverlayOpacities.GetValueOrDefault(title, s.OverlayOpacity);
            return true;
        }

        return s.OverlayOpacities.TryGetValue(title, out value);
    }

    /// <summary>How clear the text of an overlay is. Missing: 1 - but the target-of-target overlay, which faded as a whole before there were two sliders, keeps following its opacity until the text is set once.</summary>
    internal static double GetText(MeterSettings s, string title) =>
        s.OverlayForegrounds.TryGetValue(title, out double v) ? v : title == OverlayPlaces.TargetOfTarget ? GetBackground(s, title) : 1.0;

    internal static void SetBackground(MeterSettings s, string title, double value)
    {
        switch (title)
        {
            case OverlayPlaces.BossHp: s.BossHpOpacity = value; break;
            case OverlayPlaces.BossCast: s.CombatCastOpacity = value; break;
            case OverlayPlaces.TargetOfTarget: s.CombatTargetOpacity = value; break;
            case OverlayPlaces.PetMap: s.PetMapOpacity = value; break;
            case OverlayPlaces.Timetable: s.TimetableOpacity = value; break;
            default: s.OverlayOpacities[title] = value; break;
        }
    }

    /// <summary>Only the overlays that fade as a whole (the boss fight, the map, the timetable) have a single opacity; the others split content and background.</summary>
    internal static bool HasSplit(string title) => true;

    internal static readonly Brush Navy = Frozen(0x0f, 0x1c, 0x27, 0xee), Line = Frozen(0x29, 0x45, 0x57, 0xff), Orange = Frozen(0xff, 0xba, 0x42, 0xff), Ink = Frozen(0x1a, 0x12, 0x05, 0xff),
        Text = Frozen(0xea, 0xf2, 0xf8, 0xff), Muted = Frozen(0x9d, 0xb3, 0xc2, 0xff), Panel = Frozen(0x1b, 0x31, 0x42, 0xff);

    private static Brush Frozen(byte r, byte g, byte b, byte a)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    internal static Button Chip(string text, bool primary = false)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(11, 4, 11, 4),
            Margin = new Thickness(0, 0, 8, 0),
            Cursor = Cursors.Hand,
            Foreground = primary ? Ink : Text,
            Background = primary ? Orange : Panel,
            BorderBrush = primary ? Orange : Line,
            BorderThickness = new Thickness(1),
            FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
        };
        button.Template = ButtonTemplate();
        return button;
    }

    private static ControlTemplate ButtonTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    internal static Window BaseWindow()
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            SizeToContent = SizeToContent.WidthAndHeight,
        };
        AltTabHidden.Apply(w);
        return w;
    }
}

/// <summary>The dimming and the grid over the whole first monitor; clicks go through it to the game.</summary>
internal sealed class DesignerBackdrop : Window
{
    private readonly Canvas _marks = new() { IsHitTestVisible = false };
    private readonly Dictionary<string, Border> _tags = new();
    private readonly Rectangle _guide = new() { Fill = OverlayDesigner.Orange, RadiusX = 3, RadiusY = 3, Visibility = Visibility.Collapsed, IsHitTestVisible = false,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Color = Color.FromRgb(0xFF, 0xBA, 0x42), Opacity = 0.9 } };
    private readonly Border _guideLabel;
    private readonly Rect _area = WindowPlacement.Primary();

    public DesignerBackdrop()
    {
        _guideLabel = new Border
        {
            Background = OverlayDesigner.Orange,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 3, 10, 3),
            Visibility = Visibility.Collapsed,
            Child = new TextBlock { Text = LocalizationManager.Instance["Designer.Dock"], Foreground = OverlayDesigner.Ink, FontWeight = FontWeights.SemiBold },
        };
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = true;
        Topmost = true;
        AltTabHidden.Apply(this);
        Rect area = WindowPlacement.Primary();
        Left = area.Left;
        Top = area.Top;
        Width = area.Width;
        Height = area.Height;
        Background = new SolidColorBrush(Color.FromArgb(0x8C, 0x05, 0x0A, 0x10));
        var settings = MeterSettings.Load();
        double step = settings.OverlayGridSnap ? Math.Max(10, settings.OverlayGridSize) : 60;
        var grid = new Canvas { IsHitTestVisible = false, SnapsToDevicePixels = true, UseLayoutRounding = true };
        Brush lineBrush = new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xBA, 0x42));
        for (double x = 0; x < area.Width; x += step)
        {
            grid.Children.Add(new Rectangle { Width = 1, Height = area.Height, Fill = lineBrush, SnapsToDevicePixels = true, Margin = new Thickness(Math.Round(x), 0, 0, 0) });
        }

        for (double y = 0; y < area.Height; y += step)
        {
            grid.Children.Add(new Rectangle { Width = area.Width, Height = 1, Fill = lineBrush, SnapsToDevicePixels = true, Margin = new Thickness(0, Math.Round(y), 0, 0) });
        }

        _marks.Children.Add(_guide);
        _marks.Children.Add(_guideLabel);
        var layers = new Grid();
        layers.Children.Add(grid);
        layers.Children.Add(_marks);
        Content = layers;
        // the designer is in front and takes the mouse and the keys: a click on the empty dimmed screen reaches the tool, never the game behind it;
        // being activated, this window would stand above the overlays, so they are raised again every time
        Activated += (_, _) => OverlayDesigner.BringToFront();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                e.Handled = true;
                OverlayDesigner.Toggle(() => { });
            }
        };
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr handle);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint attach, uint to, bool on);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    /// <summary>Takes the foreground (from the game): the keys go to the designer too. Windows only lets a program take it when it shares the input of the window that has it, so the two input queues are joined for the moment.</summary>
    public void TakeForeground()
    {
        IntPtr mine = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        IntPtr current = GetForegroundWindow();
        uint theirThread = current == IntPtr.Zero ? 0 : GetWindowThreadProcessId(current, out _);
        uint myThread = GetCurrentThreadId();
        bool attached = theirThread != 0 && theirThread != myThread && AttachThreadInput(myThread, theirThread, true);
        // Windows hands the foreground only to a program that has just had input: a tap of the Alt key counts as that
        keybd_event(0x12, 0, 0, UIntPtr.Zero);
        keybd_event(0x12, 0, 2, UIntPtr.Zero);
        BringWindowToTop(mine);
        SetForegroundWindow(mine);
        if (attached)
        {
            AttachThreadInput(myThread, theirThread, false);
        }

        Activate();
    }

    /// <summary>A small orange tag with the name above every overlay that is on the screen.</summary>
    public void UpdateTags(List<Window> windows)
    {
        var seen = new HashSet<string>();
        foreach (Window w in windows)
        {
            string title = w.Title;
            seen.Add(title);
            if (!_tags.TryGetValue(title, out Border? tag))
            {
                tag = new Border
                {
                    Background = OverlayDesigner.Orange,
                    CornerRadius = new CornerRadius(5, 5, 0, 0),
                    Padding = new Thickness(9, 2, 9, 2),
                    Child = new TextBlock { Text = OverlayDesigner.NameOf(title), Foreground = OverlayDesigner.Ink, FontWeight = FontWeights.SemiBold, FontSize = 12 },
                };
                _tags[title] = tag;
                _marks.Children.Add(tag);
            }

            Canvas.SetLeft(tag, w.Left - _area.Left);
            Canvas.SetTop(tag, Math.Max(0, w.Top - _area.Top - 22));
        }

        foreach (string gone in _tags.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _marks.Children.Remove(_tags[gone]);
            _tags.Remove(gone);
        }
    }

    /// <summary>The glowing line along the edge two overlays are pulled together at, with "Dock" beside it (null: hidden).</summary>
    public void ShowGuide(Rect? line)
    {
        if (line is not { } r)
        {
            _guide.Visibility = Visibility.Collapsed;
            _guideLabel.Visibility = Visibility.Collapsed;
            return;
        }

        _guide.Width = r.Width;
        _guide.Height = r.Height;
        Canvas.SetLeft(_guide, r.X - _area.Left);
        Canvas.SetTop(_guide, r.Y - _area.Top);
        _guide.Visibility = Visibility.Visible;
        _guideLabel.Visibility = Visibility.Visible;
        _guideLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_guideLabel, r.X - _area.Left + (r.Width - _guideLabel.DesiredSize.Width) / 2);
        Canvas.SetTop(_guideLabel, r.Y - _area.Top - _guideLabel.DesiredSize.Height - 6);
    }
}

/// <summary>The bar at the bottom: how to leave, the grid switch, "Done". It can be dragged by its grip and folded to a small button.</summary>
internal sealed class DesignerBar : Window
{
    private readonly StackPanel _full = new() { Orientation = Orientation.Horizontal };

    public DesignerBar(Action refresh)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        AltTabHidden.Apply(this);
        var loc = LocalizationManager.Instance;
        var settings = MeterSettings.Load();
        var grip = new TextBlock { Text = "⋮⋮", Foreground = OverlayDesigner.Muted, FontSize = 18, Margin = new Thickness(2, 0, 10, 0), Cursor = Cursors.SizeAll, VerticalAlignment = VerticalAlignment.Center };
        grip.MouseLeftButtonDown += (_, _) => DragMove();
        var title = new TextBlock { Text = loc["Designer.Title"], Foreground = OverlayDesigner.Text, FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        string key = HotkeyBinding.Parse(settings.HotkeyDesigner).ToString();
        var hint = new TextBlock
        {
            Text = loc["Designer.Hint"] + "   ·   " + string.Format(loc["Designer.Exit"], key),
            Foreground = OverlayDesigner.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 0),
        };
        var gridButton = OverlayDesigner.Chip(loc["Designer.Grid"]);
        gridButton.Click += (_, _) =>
        {
            var s = MeterSettings.Load();
            s.OverlayGridSnap = !s.OverlayGridSnap;
            s.Save();
            gridButton.Background = s.OverlayGridSnap ? OverlayDesigner.Orange : OverlayDesigner.Panel;
            gridButton.Foreground = s.OverlayGridSnap ? OverlayDesigner.Ink : OverlayDesigner.Text;
            refresh();
        };
        if (settings.OverlayGridSnap)
        {
            gridButton.Background = OverlayDesigner.Orange;
            gridButton.Foreground = OverlayDesigner.Ink;
        }

        // the cell of the grid: a click goes through the sizes
        int[] cells = { 10, 20, 40, 80 };
        var cellButton = OverlayDesigner.Chip(settings.OverlayGridSize.ToString());
        cellButton.ToolTip = loc["Settings.OverlayGridSize"];
        cellButton.Click += (_, _) =>
        {
            var s = MeterSettings.Load();
            int next = cells.FirstOrDefault(c => c > s.OverlayGridSize);
            s.OverlayGridSize = next == 0 ? cells[0] : next;
            s.Save();
            cellButton.Content = s.OverlayGridSize.ToString();
            refresh();
        };
        var dockButton = OverlayDesigner.Chip(loc["Designer.Dock"]);
        dockButton.ToolTip = loc["Settings.OverlayDocking.Hint"];
        void ShowDock(bool on)
        {
            dockButton.Background = on ? OverlayDesigner.Orange : OverlayDesigner.Panel;
            dockButton.Foreground = on ? OverlayDesigner.Ink : OverlayDesigner.Text;
        }

        ShowDock(settings.OverlayDocking);
        dockButton.Click += (_, _) =>
        {
            var s = MeterSettings.Load();
            s.OverlayDocking = !s.OverlayDocking;
            s.Save();
            ShowDock(s.OverlayDocking);
            refresh();
        };
        var done = OverlayDesigner.Chip(loc["Designer.Done"], primary: true);
        done.Margin = new Thickness(0);
        done.Click += (_, _) =>
        {
            // only a click on "Done" brings the hub back (the hotkey and the other ways to end it leave every window where it is)
            Action<bool>? back = OverlayDesigner.ReturnTo;
            OverlayDesigner.ReturnTo = null;
            OverlayDesigner.Toggle(refresh);
            back?.Invoke(true);
        };
        _full.Children.Add(title);
        _full.Children.Add(hint);
        _full.Children.Add(dockButton);
        _full.Children.Add(gridButton);
        _full.Children.Add(cellButton);
        _full.Children.Add(done);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(grip);
        row.Children.Add(_full);
        var fold = new TextBlock { Text = "▾", Foreground = OverlayDesigner.Muted, FontSize = 16, Margin = new Thickness(12, 0, 2, 0), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
        fold.MouseLeftButtonUp += (_, _) =>
        {
            _full.Visibility = _full.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            fold.Text = _full.Visibility == Visibility.Visible ? "▾" : "▴";
        };
        row.Children.Add(fold);
        Content = new Border
        {
            Child = row,
            Background = OverlayDesigner.Navy,
            BorderBrush = OverlayDesigner.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8, 8, 10, 8),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.5 },
        };
        Rect area = WindowPlacement.Primary();
        Loaded += (_, _) =>
        {
            Left = area.Left + (area.Width - ActualWidth) / 2;
            Top = area.Bottom - ActualHeight - 24;
        };
    }

    public void RaiseToFront() => NativeOverlay.KeepOnTop(new System.Windows.Interop.WindowInteropHelper(this).Handle);
}

/// <summary>The round "+" at the bottom right and the list of the overlays that are off.</summary>
internal sealed class DesignerPlus : Window
{
    private readonly StackPanel _list = new();
    private readonly Border _palette;
    private readonly TextBlock _fab;
    private readonly Action _refresh;
    private Point _anchor;
    private StackPanel _root = new();
    private Border _fabDisc = new();
    private bool _listBelow;

    public DesignerPlus(Action refresh)
    {
        _refresh = refresh;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        AltTabHidden.Apply(this);
        var loc = LocalizationManager.Instance;
        var title = new TextBlock { Text = loc["Designer.Add"], Foreground = OverlayDesigner.Text, FontWeight = FontWeights.SemiBold, FontSize = 16 };
        var hint = new TextBlock { Text = loc["Designer.AddHint"], Foreground = OverlayDesigner.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8), MaxWidth = 330 };
        var stack = new StackPanel();
        stack.Children.Add(title);
        stack.Children.Add(hint);
        // the list can be long: it scrolls inside the palette instead of running off the screen
        stack.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(240, WindowPlacement.Primary().Height - 260) });
        _palette = new Border
        {
            Child = stack,
            Background = OverlayDesigner.Navy,
            BorderBrush = OverlayDesigner.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 0, 0, 10),
            Width = 360,
            Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        _fab = new TextBlock { Text = "+", FontSize = 23, FontWeight = FontWeights.SemiBold, Foreground = OverlayDesigner.Orange, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -3, 0, 0) };
        var fab = new Border
        {
            Width = DesignerEntry.Fab,
            Height = DesignerEntry.Fab,
            CornerRadius = new CornerRadius(DesignerEntry.Fab / 2),
            Background = DesignerEntry.Disc,
            BorderBrush = OverlayDesigner.Orange,
            BorderThickness = new Thickness(1.5),
            Child = _fab,
            Cursor = Cursors.SizeAll,
            HorizontalAlignment = HorizontalAlignment.Right,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.55 },
        };
        // a click opens the list; pulling it moves the button (the same one the normal view shows, there it opens the designer)
        Point? down = null;
        bool pulled = false;
        fab.MouseLeftButtonDown += (_, e) => { down = e.GetPosition(this); pulled = false; fab.CaptureMouse(); };
        fab.MouseMove += (_, e) =>
        {
            if (down is { } d && e.LeftButton == MouseButtonState.Pressed)
            {
                Point now = e.GetPosition(this);
                if (pulled || Math.Abs(now.X - d.X) + Math.Abs(now.Y - d.Y) > 5)
                {
                    pulled = true;
                    Left += now.X - d.X;
                    Top += now.Y - d.Y;
                }
            }
        };
        fab.MouseLeftButtonUp += (_, _) =>
        {
            fab.ReleaseMouseCapture();
            down = null;
            if (pulled)
            {
                Point p = FabScreenPosition();
                DesignerEntry.SavePosition(p.X, p.Y);
                _anchor = new Point(p.X + DesignerEntry.Fab + DesignerEntry.Pad, p.Y + DesignerEntry.Fab + DesignerEntry.Pad);
                if (_palette.Visibility == Visibility.Visible)
                {
                    Arrange();
                }

                return;
            }

            TogglePalette();
        };
        _fabDisc = fab;
        _root = new StackPanel { Margin = new Thickness(14) };
        _root.Children.Add(_palette);
        _root.Children.Add(fab);
        Content = _root;
        Point start = DesignerEntry.FabPosition(MeterSettings.Load());
        _anchor = new Point(start.X + DesignerEntry.Fab + DesignerEntry.Pad, start.Y + DesignerEntry.Fab + DesignerEntry.Pad);
        Loaded += (_, _) => Place();
        SizeChanged += (_, _) => Place();
    }

    /// <summary>Where the round button is on the screen now (its window ends 14 below and right of it).</summary>
    private Point FabScreenPosition() => new(Left + ActualWidth - DesignerEntry.Pad - DesignerEntry.Fab, _listBelow ? Top + DesignerEntry.Pad : Top + ActualHeight - DesignerEntry.Pad - DesignerEntry.Fab);

    private void Place()
    {
        Left = _anchor.X - ActualWidth;
        Top = _listBelow ? _anchor.Y - DesignerEntry.Fab - 2 * DesignerEntry.Pad : _anchor.Y - ActualHeight;
    }

    /// <summary>The list opens above the button; a button in the upper half of the screen opens it below (else it would run off the screen).</summary>
    private void Arrange()
    {
        Rect area = WindowPlacement.Primary();
        double fabTop = _anchor.Y - DesignerEntry.Fab - DesignerEntry.Pad;
        _listBelow = fabTop + DesignerEntry.Fab / 2 < area.Top + area.Height / 2;
        _root.Children.Clear();
        if (_listBelow)
        {
            _palette.Margin = new Thickness(0, 10, 0, 0);
            _root.Children.Add(_fabDisc);
            _root.Children.Add(_palette);
        }
        else
        {
            _palette.Margin = new Thickness(0, 0, 0, 10);
            _root.Children.Add(_palette);
            _root.Children.Add(_fabDisc);
        }

        UpdateLayout();
        Place();
    }

    /// <summary>For the picture of the designer: the palette of the plus opened.</summary>
    internal void OpenForPicture() => TogglePalette();

    private void TogglePalette()
    {
        bool open = _palette.Visibility != Visibility.Visible;
        _palette.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _fab.Text = open ? "×" : "+";
        if (open)
        {
            Fill();
            Arrange();
        }
    }

    private void Fill()
    {
        var loc = LocalizationManager.Instance;
        _list.Children.Clear();
        var off = OverlayDesigner.Off();
        if (off.Count == 0)
        {
            _list.Children.Add(new TextBlock { Text = loc["Designer.AddNone"], Foreground = OverlayDesigner.Muted, Margin = new Thickness(0, 4, 0, 4) });
            return;
        }

        string[] headings = { loc["Designer.GroupOverlays"], loc["Designer.GroupWidgets"], loc["Designer.GroupPages"] };
        int lastGroup = -1;
        foreach (var (name, switchOn, group, info) in off)
        {
            if (group != lastGroup)
            {
                lastGroup = group;
                _list.Children.Add(new TextBlock { Text = headings[group].ToUpperInvariant(), Foreground = OverlayDesigner.Muted, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, group == 0 ? 0 : 10, 0, 6) });
            }

            var row = new DockPanel();
            var add = new TextBlock { Text = loc["Designer.AddButton"], Foreground = OverlayDesigner.Orange, FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(add, Dock.Right);
            row.Children.Add(add);
            row.Children.Add(new TextBlock { Text = name, Foreground = OverlayDesigner.Text });
            if (info is not null)
            {
                // the little "i": what this overlay is (a tip on hover; a click on it does not add the overlay)
                var i = new Border
                {
                    Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Margin = new Thickness(8, 0, 0, 0),
                    BorderBrush = OverlayDesigner.Muted, BorderThickness = new Thickness(1), Cursor = Cursors.Help,
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                    Background = Brushes.Transparent,
                    Child = new TextBlock { Text = "i", Foreground = OverlayDesigner.Muted, FontSize = 11, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    ToolTip = new ToolTip { Content = new TextBlock { Text = info, TextWrapping = TextWrapping.Wrap, MaxWidth = 300 } },
                };
                ToolTipService.SetInitialShowDelay(i, 0);
                ToolTipService.SetShowDuration(i, 60000);
                i.MouseLeftButtonUp += (_, e) => e.Handled = true;
                row.Children.Add(i);
            }

            var item = new Border { Child = row, Background = OverlayDesigner.Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 6), Cursor = Cursors.Hand };
            item.MouseLeftButtonUp += (_, _) =>
            {
                switchOn();
                Fill();
            };
            _list.Children.Add(item);
        }
    }

    public void RaiseToFront() => NativeOverlay.KeepOnTop(new System.Windows.Interop.WindowInteropHelper(this).Handle);
}

/// <summary>The little window of a right-click on an overlay: how clear its content and its background are, reset, hide.</summary>
internal sealed class OpacityPanel : Window
{
    public OpacityPanel(string title, Action refresh)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        AltTabHidden.Apply(this);
        var loc = LocalizationManager.Instance;
        var settings = MeterSettings.Load();
        bool split = OverlayDesigner.HasSplit(title);
        var stack = new StackPanel { MinWidth = 300 };
        stack.Children.Add(new TextBlock { Text = OverlayDesigner.NameOf(title), Foreground = OverlayDesigner.Text, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) });
        if (split)
        {
            stack.Children.Add(Row(loc["Designer.Content"], OverlayDesigner.GetText(settings, title), v =>
            {
                var s = MeterSettings.Load();
                s.OverlayForegrounds[title] = v;
                s.Save();
                refresh();
            }));
        }

        stack.Children.Add(Row(split ? loc["Designer.Background"] : loc["Designer.Opacity"], OverlayDesigner.GetBackground(settings, title), v =>
        {
            var s = MeterSettings.Load();
            OverlayDesigner.SetBackground(s, title, v);
            s.Save();
            refresh();
        }));
        if (title == WidgetKind.OverlayPrefix + "meter" && WidgetKind.MeterMode is { } getMode && WidgetKind.SetMeterMode is { } setMode)
        {
            stack.Children.Insert(1, OpacityPanel.ModeRow(loc, getMode, setMode));
            stack.Children.Insert(2, OpacityPanel.StyleRow(loc));
            stack.Children.Insert(3, OpacityPanel.ScopeRow(loc));
            stack.Children.Insert(4, OpacityPanel.BossRow(loc));
        }

        if (split)
        {
            stack.Children.Add(ColorRow(title, loc["Designer.BackColor"], refresh));
        }

        // every overlay: the colour of its text (the swatch with the slash takes the overlay's own colours back)
        stack.Children.Add(ColorRow(title, loc["Designer.FontColor"], refresh, m => m.OverlayFontColors, FontColors, clearTip: loc["Designer.FontColorDefault"]));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var reset = OverlayDesigner.Chip(loc["Designer.Reset"]);
        reset.Click += (_, _) =>
        {
            OverlayPlaces.Reset(title);
            var s = MeterSettings.Load();
            s.OverlayForegrounds.Remove(title);
            s.OverlayBackColors.Remove(title);
            s.OverlayFontColors.Remove(title);
            s.Save();
            refresh();
            Close();
        };
        var hide = OverlayDesigner.Chip(loc["Designer.Hide"]);
        hide.Click += (_, _) =>
        {
            Close();
            OverlayDesigner.Hide(title);
        };
        var close = OverlayDesigner.Chip(loc["Designer.Done"], primary: true);
        close.Margin = new Thickness(0);
        close.Click += (_, _) => Close();
        buttons.Children.Add(reset);
        buttons.Children.Add(hide);
        buttons.Children.Add(close);
        stack.Children.Add(buttons);
        Content = new Border
        {
            Child = stack,
            Background = OverlayDesigner.Navy,
            BorderBrush = OverlayDesigner.Orange,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14),
            Margin = new Thickness(8),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.5 },
        };
    }

    /// <summary>What the live meter shows: the player picks the mode here (damage, healing, damage taken, all in one).</summary>
    internal static UIElement ModeRow(LocalizationManager loc, Func<int> getMode, Action<int> setMode)
    {
        var host = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        host.Children.Add(new TextBlock { Text = loc["Designer.MeterMode"], Foreground = OverlayDesigner.Muted, FontSize = 11, Margin = new Thickness(0, 0, 0, 4) });
        var chips = new WrapPanel();
        string[] names = { loc["Main.ModeDamage"], loc["Main.ModeHeal"], loc["Main.ModeTaken"], loc["Main.ModeAll"], loc["Main.ModeAllCompact"] };
        var buttons = new List<Button>();
        void Mark()
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                buttons[i].Background = i == getMode() ? OverlayDesigner.Orange : OverlayDesigner.Panel;
                buttons[i].Foreground = i == getMode() ? OverlayDesigner.Ink : OverlayDesigner.Text;
            }
        }

        for (int i = 0; i < names.Length; i++)
        {
            int mode = i;
            Button chip = OverlayDesigner.Chip(names[i]);
            chip.Margin = new Thickness(0, 0, 6, 6);
            chip.Click += (_, _) =>
            {
                setMode(mode);
                Mark();
            };
            buttons.Add(chip);
            chips.Children.Add(chip);
        }

        Mark();
        host.Children.Add(chips);
        // the window's chips set the same mode: these follow
        host.Loaded += (_, _) =>
        {
            WidgetKind.MeterModeChanged += Mark;
            Mark();
        };
        host.Unloaded += (_, _) => WidgetKind.MeterModeChanged -= Mark;
        return host;
    }

    /// <summary>How the DPS overlay looks: the compact list or one chip per player (the same choice as in the settings of the DPS meter).</summary>
    internal static UIElement StyleRow(LocalizationManager loc, bool forWidget = false)
    {
        var host = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        host.Children.Add(new TextBlock { Text = loc[forWidget ? "Designer.WidgetView" : "Settings.OverlayStyle"], Foreground = OverlayDesigner.Muted, FontSize = 11, Margin = new Thickness(0, 0, 0, 4) });
        var chips = new WrapPanel();
        string[] tags = { "Compact", "Chips", "Own" };
        string[] names = { loc["Settings.OverlayStyle.Compact"], loc["Settings.OverlayStyle.Chips"], loc["Settings.OverlayStyle.Own"] };
        var buttons = new List<Button>();
        void Mark()
        {
            var now = MeterSettings.Load();
            string current = forWidget ? now.WidgetStyleNow : now.OverlayStyle;
            for (int i = 0; i < buttons.Count; i++)
            {
                bool on = tags[i] == current;
                buttons[i].Background = on ? OverlayDesigner.Orange : OverlayDesigner.Panel;
                buttons[i].Foreground = on ? OverlayDesigner.Ink : OverlayDesigner.Text;
            }
        }

        for (int i = 0; i < tags.Length; i++)
        {
            string tag = tags[i];
            Button chip = OverlayDesigner.Chip(names[i]);
            chip.Margin = new Thickness(0, 0, 6, 6);
            chip.Click += (_, _) =>
            {
                var s = MeterSettings.Load();
                if (forWidget)
                {
                    s.WidgetStyle = tag;
                }
                else
                {
                    s.OverlayStyle = tag;
                }

                s.Save();
                Mark();
                OwnRowView.RaiseModesSaved(); // the overlay takes the look at once
                WidgetKind.RaiseMeterModeChanged();
            };
            buttons.Add(chip);
            chips.Children.Add(chip);
        }

        Mark();
        host.Children.Add(chips);
        host.Loaded += (_, _) =>
        {
            WidgetKind.MeterModeChanged += Mark;
            Mark();
        };
        host.Unloaded += (_, _) => WidgetKind.MeterModeChanged -= Mark;
        return host;
    }

    /// <summary>The on/off switch of the settings (orange track, knob), not a tick box.</summary>
    private static CheckBox Switch(bool on, string? tip)
    {
        var box = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, ToolTip = tip };
        if (Application.Current?.TryFindResource("SettingsSwitch") is Style style)
        {
            box.Style = style;
        }

        return box;
    }

    /// <summary>Whose damage the meter overlay shows: you, your group or everybody (the widget has its own choice).</summary>
    internal static UIElement ScopeRow(LocalizationManager loc, bool forWidget = false)
    {
        var host = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        host.Children.Add(new TextBlock { Text = loc["Designer.MeterScope"], Foreground = OverlayDesigner.Muted, FontSize = 11, Margin = new Thickness(0, 0, 0, 4) });
        var chips = new WrapPanel();
        string[] tags = { "Self", "Group", "All" };
        string[] names = { loc["Main.FilterSelf"], loc["Main.FilterGroup"], loc["Main.Scope.All"] };
        var buttons = new List<Button>();
        void Mark()
        {
            var now = MeterSettings.Load();
            string current = forWidget ? now.MeterScopeWidget : now.MeterScopeOverlay;
            for (int i = 0; i < buttons.Count; i++)
            {
                bool on = tags[i] == current;
                buttons[i].Background = on ? OverlayDesigner.Orange : OverlayDesigner.Panel;
                buttons[i].Foreground = on ? OverlayDesigner.Ink : OverlayDesigner.Text;
            }
        }

        for (int i = 0; i < tags.Length; i++)
        {
            string tag = tags[i];
            Button chip = OverlayDesigner.Chip(names[i]);
            chip.Margin = new Thickness(0, 0, 6, 6);
            chip.Click += (_, _) =>
            {
                var s = MeterSettings.Load();
                if (forWidget)
                {
                    s.MeterScopeWidget = tag;
                }
                else
                {
                    s.MeterScopeOverlay = tag;
                }

                s.Save();
                Mark();
                WidgetKind.RaiseMeterScopeChanged();
            };
            buttons.Add(chip);
            chips.Children.Add(chip);
        }

        Mark();
        host.Children.Add(chips);
        return host;
    }

    /// <summary>One line: the switch, the seconds field (open only while the switch is on) and the label; <paramref name="sub"/> is a second, muted line under the label.</summary>
    private static UIElement SecondsRow(string label, string? sub, string tip, bool isOn, int seconds, int min, Action<bool, int> save)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var check = Switch(isOn, tip);
        check.Margin = new Thickness(-12, 0, 0, 0); // the switch's own gap in front of its label is not wanted here
        var box = new TextBox
        {
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Right,
            MaxLength = 3, Text = Math.Clamp(seconds, min, 600).ToString(), Foreground = OverlayDesigner.Text, CaretBrush = OverlayDesigner.Text, ToolTip = tip,
        };
        // the "s" sits inside the field, fixed: it is not part of the text (as in the settings)
        var unit = new TextBlock { Text = LocalizationManager.Instance["Time.SecondsUnit"], Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Foreground = OverlayDesigner.Text };
        DockPanel.SetDock(unit, Dock.Right);
        var field = new Border
        {
            Width = 52, Height = 24, Margin = new Thickness(12, 0, 12, 0), CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), Background = OverlayDesigner.Panel, BorderBrush = OverlayDesigner.Line,
            Child = new DockPanel { Children = { unit, box } },
        };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = label, Foreground = OverlayDesigner.Text, TextWrapping = TextWrapping.Wrap, ToolTip = tip });
        if (sub is not null)
        {
            texts.Children.Add(new TextBlock { Text = sub, Foreground = OverlayDesigner.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0), ToolTip = tip });
        }

        Grid.SetColumn(field, 1);
        Grid.SetColumn(texts, 2);
        void Apply()
        {
            bool on = check.IsChecked == true;
            box.IsEnabled = on;
            field.Opacity = on ? 1 : 0.5;
        }

        void Save()
        {
            Apply();
            save(check.IsChecked == true, int.TryParse(box.Text, out int v) ? Math.Clamp(v, min, 600) : 10);
        }

        Apply();
        box.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
        box.TextChanged += (_, _) => Save();
        check.Click += (_, _) => Save();
        grid.Children.Add(check);
        grid.Children.Add(field);
        grid.Children.Add(texts);
        return grid;
    }

    /// <summary>The meter follows the boss being fought, and shows the whole session again after the seconds in the field: the same values as in the settings.</summary>
    internal static UIElement BossRow(LocalizationManager loc)
    {
        var settings = MeterSettings.Load();
        return SecondsRow(loc["Designer.BossOnly"], loc["Designer.BossBack"], loc["Settings.AutoBossView.Tooltip"], settings.AutoBossView, settings.AutoBossSeconds, 0, (on, seconds) =>
        {
            var s = MeterSettings.Load();
            s.AutoBossView = on;
            s.AutoBossSeconds = seconds;
            s.Save();
            WidgetKind.ApplyMeterSettings?.Invoke();
        });
    }

    private static readonly string[] BackColors = { "#000000", "#0E1820", "#1B3142", "#2B1B3D", "#3D1B1B", "#1B3D26", "#3D361B", "#FFFFFF" };

    /// <summary>The colour of the background: a row of swatches (black is the usual one); the opacity above says how clear it is.</summary>
    private static readonly string[] FontColors = { "#FFFFFF", "#FFD27A", "#9DB3C2", "#6EE7A8", "#5CC8FF", "#FF8A80", "#C9A6FF", "#000000" };

    private static UIElement ColorRow(string title, string label, Action refresh, Func<MeterSettings, Dictionary<string, string>>? store = null, string[]? palette = null, string? clearTip = null)
    {
        store ??= m => m.OverlayBackColors;
        palette ??= BackColors;
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock { Text = label, Foreground = OverlayDesigner.Text, VerticalAlignment = VerticalAlignment.Center });
        var swatches = new StackPanel { Orientation = Orientation.Horizontal };
        string current = store(MeterSettings.Load()).GetValueOrDefault(title, "");
        var rings = new List<(Border Ring, string Hex)>();
        void Mark()
        {
            foreach ((Border ring, string hex) in rings)
            {
                ring.BorderBrush = string.Equals(hex, current, StringComparison.OrdinalIgnoreCase) ? OverlayDesigner.Orange : OverlayDesigner.Line;
            }
        }

        if (clearTip is not null)
        {
            // "Standard": no colour of its own - a ring with a slash through it
            var none = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent,
                BorderThickness = new Thickness(2), BorderBrush = OverlayDesigner.Line, ToolTip = clearTip,
                Child = new System.Windows.Shapes.Line { X1 = 3, Y1 = 13, X2 = 13, Y2 = 3, Stroke = OverlayDesigner.Muted, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            rings.Add((none, ""));
            none.MouseLeftButtonUp += (_, _) =>
            {
                current = "";
                var s = MeterSettings.Load();
                store(s).Remove(title);
                s.Save();
                Mark();
                refresh();
            };
            swatches.Children.Add(none);
        }

        foreach (string hex in palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var swatch = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(color), BorderThickness = new Thickness(2), BorderBrush = OverlayDesigner.Line, ToolTip = hex,
            };
            rings.Add((swatch, hex));
            swatch.MouseLeftButtonUp += (_, _) =>
            {
                current = hex;
                var s = MeterSettings.Load();
                store(s)[title] = hex;
                s.Save();
                Mark();
                refresh();
            };
            swatches.Children.Add(swatch);
        }

        Mark();
        Grid.SetColumn(swatches, 1);
        grid.Children.Add(swatches);
        return grid;
    }

    private static UIElement Row(string label, double value, Action<double> changed)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        var name = new TextBlock { Text = label, Foreground = OverlayDesigner.Text, VerticalAlignment = VerticalAlignment.Center };
        var percent = new TextBlock { Foreground = OverlayDesigner.Text, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Text = Math.Round(value * 100) + " %" };
        var slider = new Slider { Minimum = 0, Maximum = 100, TickFrequency = 5, IsSnapToTickEnabled = true, Value = Math.Round(value * 100), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        if (Application.Current?.TryFindResource("ThemedSlider") is Style style)
        {
            slider.Style = style;
        }

        slider.ValueChanged += (_, e) =>
        {
            percent.Text = Math.Round(e.NewValue) + " %";
            changed(e.NewValue / 100.0);
        };
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(percent, 2);
        grid.Children.Add(name);
        grid.Children.Add(slider);
        grid.Children.Add(percent);
        return grid;
    }

    public void RaiseToFront() => NativeOverlay.KeepOnTop(new System.Windows.Interop.WindowInteropHelper(this).Handle);
}

/// <summary>The frames around groups of docked overlays: an orange outline with a label and handles that scale (corners) or crop (edges) the whole group.</summary>
internal sealed class DesignerGroups
{
    private readonly Dictionary<string, GroupFrame> _frames = new();

    /// <summary>A gesture is running: the frames are not rebuilt meanwhile.</summary>
    public bool Busy { get; set; }

    public void Refresh()
    {
        if (Busy)
        {
            return;
        }

        var keys = new HashSet<string>();
        foreach (List<string> group in OverlayDocking.Groups())
        {
            string key = string.Join("|", group.OrderBy(t => t));
            keys.Add(key);
            if (!_frames.TryGetValue(key, out GroupFrame? frame))
            {
                frame = new GroupFrame(group, this);
                _frames[key] = frame;
                frame.Show();
                frame.RaiseToFront();
            }

            frame.Fit();
        }

        foreach (string gone in _frames.Keys.Where(k => !keys.Contains(k)).ToList())
        {
            _frames[gone].Close();
            _frames.Remove(gone);
        }
    }

    public void RaiseAll()
    {
        foreach (GroupFrame f in _frames.Values)
        {
            f.RaiseToFront();
        }
    }

    public void CloseAll()
    {
        foreach (GroupFrame f in _frames.Values)
        {
            f.Close();
        }

        _frames.Clear();
    }
}

internal sealed class GroupFrame : Window
{
    private const double Pad = 14, Below = 30;
    private readonly List<string> _titles;
    private readonly DesignerGroups _owner;
    private readonly bool _scalable;
    private sealed record Member(MovableOverlay Overlay, double Scale, double W, double H, double L, double T);
    private List<Member> _start = new();
    private Rect _startBox;
    private Point _startMouse;

    public GroupFrame(List<string> titles, DesignerGroups owner)
    {
        _titles = titles;
        _owner = owner;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        AltTabHidden.Apply(this);
        _scalable = titles.All(t => MovableOverlay.All.Any(o => o.Title == t));

        var inner = new Grid { Margin = new Thickness(Pad - 6, Pad - 6, Pad - 6, Pad - 6 + Below) };
        inner.Children.Add(new Border { BorderBrush = OverlayDesigner.Orange, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(10), IsHitTestVisible = false });
        var label = new Border
        {
            Background = OverlayDesigner.Orange,
            CornerRadius = new CornerRadius(0, 0, 8, 8),
            Padding = new Thickness(12, 3, 12, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(10, 0, 0, -26),
            IsHitTestVisible = false,
            Child = new TextBlock { Text = string.Format(LocalizationManager.Instance["Designer.Group"], titles.Count), Foreground = OverlayDesigner.Ink, FontWeight = FontWeights.SemiBold },
        };
        inner.Children.Add(label);
        if (_scalable)
        {
            foreach (var (h, v) in new[] { (HorizontalAlignment.Left, VerticalAlignment.Top), (HorizontalAlignment.Right, VerticalAlignment.Top), (HorizontalAlignment.Left, VerticalAlignment.Bottom), (HorizontalAlignment.Right, VerticalAlignment.Bottom) })
            {
                inner.Children.Add(Handle(h, v, corner: true));
            }

            foreach (var (h, v) in new[] { (HorizontalAlignment.Left, VerticalAlignment.Center), (HorizontalAlignment.Right, VerticalAlignment.Center), (HorizontalAlignment.Center, VerticalAlignment.Top), (HorizontalAlignment.Center, VerticalAlignment.Bottom) })
            {
                inner.Children.Add(Handle(h, v, corner: false));
            }
        }

        Content = inner;
    }

    private Rect Box()
    {
        var members = OverlayDesigner.OverlayWindows().Where(w => _titles.Contains(w.Title)).ToList();
        if (members.Count == 0)
        {
            return Rect.Empty;
        }

        double x1 = members.Min(w => w.Left), y1 = members.Min(w => w.Top), x2 = members.Max(w => w.Left + w.ActualWidth), y2 = members.Max(w => w.Top + w.ActualHeight);
        return new Rect(x1, y1, x2 - x1, y2 - y1);
    }

    public void Fit() => Place(Box());

    private void Place(Rect box)
    {
        if (box.IsEmpty)
        {
            return;
        }

        Left = box.Left - Pad;
        Top = box.Top - Pad;
        Width = box.Width + 2 * Pad;
        Height = box.Height + 2 * Pad + Below;
    }

    public void RaiseToFront() => NativeOverlay.KeepOnTop(new System.Windows.Interop.WindowInteropHelper(this).Handle);

    private System.Windows.Controls.Primitives.Thumb Handle(HorizontalAlignment h, VerticalAlignment v, bool corner)
    {
        bool horizontalEdge = !corner && v != VerticalAlignment.Center; // top or bottom edge
        var square = new FrameworkElementFactory(typeof(Border));
        square.SetValue(FrameworkElement.WidthProperty, corner ? 14.0 : horizontalEdge ? 36.0 : 6.0);
        square.SetValue(FrameworkElement.HeightProperty, corner ? 14.0 : horizontalEdge ? 6.0 : 36.0);
        square.SetValue(Border.BackgroundProperty, OverlayDesigner.Orange);
        square.SetValue(Border.BorderBrushProperty, OverlayDesigner.Ink);
        square.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        square.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
        var grid = new FrameworkElementFactory(typeof(Grid));
        grid.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        grid.AppendChild(square);
        var thumb = new System.Windows.Controls.Primitives.Thumb
        {
            Template = new ControlTemplate(typeof(System.Windows.Controls.Primitives.Thumb)) { VisualTree = grid },
            Width = corner ? 22 : horizontalEdge ? 44 : 18,
            Height = corner ? 22 : horizontalEdge ? 18 : 44,
            HorizontalAlignment = h,
            VerticalAlignment = v,
            Margin = new Thickness(h == HorizontalAlignment.Left ? -11 : 0, v == VerticalAlignment.Top ? -11 : 0, h == HorizontalAlignment.Right ? -11 : 0, v == VerticalAlignment.Bottom ? -11 : 0),
            Cursor = corner ? (h == v.ToH() ? Cursors.SizeNWSE : Cursors.SizeNESW) : horizontalEdge ? Cursors.SizeNS : Cursors.SizeWE,
        };
        thumb.DragStarted += (_, _) => Begin();
        thumb.DragDelta += (_, _) => Move(h, v, corner);
        thumb.DragCompleted += (_, _) => End();
        return thumb;
    }

    private Point MouseOnScreen()
    {
        Point device = PointToScreen(Mouse.GetPosition(this));
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget is { } target ? target.TransformFromDevice.Transform(device) : device;
    }

    private void Begin()
    {
        _owner.Busy = true;
        OverlayDocking.BeginGroupGesture();
        _start = MovableOverlay.All.Where(o => _titles.Contains(o.Title) && o.IsVisible)
            .Select(o => { var (scale, w, h) = o.GroupStart(); return new Member(o, scale, w, h, o.Left, o.Top); }).ToList();
        _startBox = Box();
        _startMouse = MouseOnScreen();
    }

    private void Move(HorizontalAlignment h, VerticalAlignment v, bool corner)
    {
        Point m = MouseOnScreen();
        Rect b = _startBox;
        var moved = new List<Rect>();
        if (corner)
        {
            bool left = h == HorizontalAlignment.Left, top = v == VerticalAlignment.Top;
            double ax = left ? b.Right : b.Left, ay = top ? b.Bottom : b.Top;
            double d0 = Math.Max(12, Math.Sqrt((_startMouse.X - ax) * (_startMouse.X - ax) + (_startMouse.Y - ay) * (_startMouse.Y - ay)));
            double d1 = Math.Sqrt((m.X - ax) * (m.X - ax) + (m.Y - ay) * (m.Y - ay));
            double f = d1 / d0;
            f = Math.Max(f, _start.Max(s => 0.5 / s.Scale));
            f = Math.Min(f, _start.Min(s => 3.0 / s.Scale));
            foreach (Member s in _start)
            {
                double l = ax + (s.L - ax) * f, t = ay + (s.T - ay) * f;
                s.Overlay.GroupApply(s.Scale * f, null, null, l, t);
                moved.Add(new Rect(l, t, s.W * f, s.H * f));
            }
        }
        else if (v == VerticalAlignment.Center)
        {
            bool left = h == HorizontalAlignment.Left;
            double ax = left ? b.Right : b.Left;
            double fw = Math.Clamp((left ? ax - m.X : m.X - ax) / Math.Max(1, b.Width), 0.2, 6);
            foreach (Member s in _start)
            {
                double w = Math.Max(40, s.W * fw), l = ax + (s.L - ax) * fw;
                s.Overlay.GroupApply(s.Scale, w, null, l, s.T);
                moved.Add(new Rect(l, s.T, w, s.H));
            }
        }
        else
        {
            bool top = v == VerticalAlignment.Top;
            double ay = top ? b.Bottom : b.Top;
            double fh = Math.Clamp((top ? ay - m.Y : m.Y - ay) / Math.Max(1, b.Height), 0.2, 6);
            foreach (Member s in _start)
            {
                double hh = Math.Max(40, s.H * fh), t = ay + (s.T - ay) * fh;
                s.Overlay.GroupApply(s.Scale, null, hh, s.L, t);
                moved.Add(new Rect(s.L, t, s.W, hh));
            }
        }

        if (moved.Count > 0)
        {
            double x1 = moved.Min(r => r.Left), y1 = moved.Min(r => r.Top), x2 = moved.Max(r => r.Right), y2 = moved.Max(r => r.Bottom);
            Place(new Rect(x1, y1, x2 - x1, y2 - y1));
        }
    }

    private void End()
    {
        foreach (Member s in _start)
        {
            s.Overlay.CommitPlace();
        }

        OverlayDocking.EndGroupGesture(_titles);
        _owner.Busy = false;
    }
}

internal static class AlignExtensions
{
    /// <summary>The horizontal side that lies on the same diagonal as a vertical side (top-left and bottom-right are one diagonal).</summary>
    public static HorizontalAlignment ToH(this VerticalAlignment v) => v == VerticalAlignment.Top ? HorizontalAlignment.Left : HorizontalAlignment.Right;
}
