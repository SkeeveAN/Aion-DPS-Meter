using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AionDPS.Ui;

/// <summary>
/// Test mode <c>render-tool &lt;png&gt; &lt;tools|dummy|timetable|stream|hotkeys&gt;</c>: draws the tools window (with its list of tools and the checklist), the page of a tool inside that window, or the hotkey help into a picture, never showing a window.
/// Set AIONDPS_DATA_DIR to a throw-away folder; AIONDPS_LANG picks the language, AIONDPS_THEME picks a design, AIONDPS_RENDER_SCALE=2 makes the picture sharp, AIONDPS_RENDER_HEIGHT sets the height of a tool page picture.
/// </summary>
public static class ToolRender
{
    public static void Run(string path, string what)
    {
        if (Environment.GetEnvironmentVariable("AIONDPS_CULTURE") is { Length: > 0 } cultureName)
        {
            // numbers and dates of a language's country (en-US: 2,160), not the ones of this computer
            var culture = new System.Globalization.CultureInfo(cultureName);
            System.Globalization.CultureInfo.CurrentCulture = culture;
            System.Globalization.CultureInfo.CurrentUICulture = culture;
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
        }

        var app = new Application();
        app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        MeterSettings settings = MeterSettings.Load();
        string? forced = Environment.GetEnvironmentVariable("AIONDPS_LANG");
        void SetLanguage() => LocalizationManager.Instance.Language = !string.IsNullOrEmpty(forced) ? forced : settings.Language.Length > 0 ? settings.Language : "en";
        SetLanguage();
        if (Environment.GetEnvironmentVariable("AIONDPS_THEME") is { Length: > 0 } themeName)
        {
            settings.Theme = themeName; // pictures of one design
        }

        ThemeManager.Apply(app, settings);
        AppCore.Headless = true;
        int scale = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_SCALE"), out int sc) && sc is >= 1 and <= 4 ? sc : 1;
        // the styles the running meter takes from its main window (buttons, check boxes, combo boxes) are made to come from there, as the craft picture does
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext()); // as in the running program: what a page awaits comes back to this thread
        var hostWindow = new AppCore();
        SetLanguage(); // the core took the saved one
        foreach (var type in new[] { typeof(Button), typeof(ComboBox), typeof(ComboBoxItem), typeof(CheckBox) })
        {
            if (ControlStyles.Of(type) is Style style)
            {
                app.Resources[type] = style;
            }
        }

        var loc = LocalizationManager.Instance;
        Action none = () => { };
        Action<MeterSettings> applied = _ => { };
        Brush back = (Brush)app.Resources["Brush.Window"] ?? Brushes.Black;
        FrameworkElement shown;
        int width, height;
        switch (what)
        {
            case "newwidgets":
            {
                // the new tool widgets as the dashboard builds them (sample values), one under the other
                AppCore.Headless = true;
                var core = new AppCore();
                core.Overlays.EnsureRestrictableControllers();
                core._network ??= new NetworkOverlayController();
                core._loot ??= new LootOverlayController();
                core._craft ??= new CraftOverlayController(() => null);
                core.Hub.RegisterWidgetBodies();
                var column = new StackPanel { Margin = new Thickness(16) };
                foreach (string widgetId in new[] { "dummy", "loot", "craft" })
                {
                    column.Children.Add(new TextBlock { Text = widgetId, Foreground = Brushes.Gray, Margin = new Thickness(0, 10, 0, 4) });
                    var box = new Border { Background = (Brush)app.Resources["Brush.Panel"], CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Width = 520, HorizontalAlignment = HorizontalAlignment.Left, Child = HubDashboard.WidgetBody(widgetId, null!, DateTime.Now) };
                    column.Children.Add(box);
                }

                shown = new Border { Background = back, Child = column };
                width = 600;
                height = 2200;
                break;
            }

            case "network":
            {
                // the page of the network tool with its two switches per line (sample values; the overlay hides three lines, the widget none)
                var overlay = new NetworkOverlayWindow();
                overlay.RenderAll(NetworkOverlayRows.All(NetworkOverlayRows.Sample()), LocalizationManager.Instance["Hub.Sample.Generic"], new[] { "gateway", "internet", "load" }, Array.Empty<string>());
                var body = overlay.DetachBody()!;
                shown = new Border { Padding = new Thickness(24), Background = back, Child = new Border { Child = body, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 640 } };
                width = 0;
                height = 0;
                break;
            }

            case "hotkeys":
            {
                var overlay = new HotkeyOverlayWindow();
                overlay.Render(HotkeyOverlayWindow.RowsOf(new MeterSettings()));
                var body = overlay.DetachBody()!;
                // drawn on a game-like ground: the overlay is see-through in the game
                shown = new Border
                {
                    Padding = new Thickness(24), Background = new LinearGradientBrush(Color.FromRgb(0x3a, 0x4a, 0x3a), Color.FromRgb(0x24, 0x30, 0x40), 45),
                    Child = new Border { Child = body, HorizontalAlignment = HorizontalAlignment.Left },
                };
                width = 0;
                height = 0;
                break;
            }

            case "ownrows":
            {
                // the rows of the look Own with a template (AIONDPS_OWN_TEMPLATE), one without combat power, to see whether the columns end under each other
                string text = Environment.GetEnvironmentVariable("AIONDPS_OWN_TEMPLATE") is { Length: > 0 } t ? t : "%CLASS%  %NAME%(16,b) %POWER%\t %DAMAGE% (%DPS%(short,r8))";
                var parsed = OverlayTemplate.Parse(text);
                (string Name, string Class, long Damage, double Dps, int? Power)[] sample =
                {
                    ("Jinwoo", "Gladiator", 2_514_236, 8300, 212_145), ("Goku", "Templar", 2_168_400, 7100, 203_900), ("Player #10268", "Cleric", 10_616, 15_200, null),
                    ("Naruto", "Sorcerer", 934_200, 3900, 188_700), ("Tsubasa", "Assassin", 540_800, 2100, 172_500),
                };
                var rowsPanel = new StackPanel { Width = 520 };
                var views = new List<OwnRowView>();
                int place = 1;
                foreach (var r in sample)
                {
                    var data = new PlayerRow(place) { Name = r.Name, ClassName = r.Class, Damage = r.Damage, Dps = r.Dps, CombatPower = r.Power, FillPercent = 100.0 * r.Damage / 2_514_236, SharePercent = 20, Faction = place % 2 == 1 ? "Elyos" : "Asmodian", Rank = place++ };
                    var view = new OwnRowView { DataContext = data, Template = parsed, ShareBars = true, RightBlock = Environment.GetEnvironmentVariable("AIONDPS_OWN_RIGHT") == "1" };
                    views.Add(view);
                    rowsPanel.Children.Add(view);
                }

                for (int pass = 0; pass < 3; pass++)
                {
                    foreach (var view in views)
                    {
                        view.Redraw(); // the second pass sees the widest text of the first
                    }
                }

                shown = new Border { Padding = new Thickness(12), Background = back, Child = rowsPanel };
                width = 0;
                height = 0;
                break;
            }

            case "designeroverlay":
            {
                // an overlay in the designer: its frame, the eye and the gear (the Skill Assist overlay with real buffs, on a game-like ground)
                var overlay = new AssistOverlayWindow();
                overlay.Panel.Width = 300;
                overlay.Panel.Show(AssistPanel.Sample());
                var content = overlay.PictureContent();
                shown = new Border
                {
                    Padding = new Thickness(24), Background = new LinearGradientBrush(Color.FromRgb(0x3a, 0x4a, 0x3a), Color.FromRgb(0x24, 0x30, 0x40), 45),
                    Child = new Border { Child = content, HorizontalAlignment = HorizontalAlignment.Left },
                };
                width = 0;
                height = 0;
                break;
            }

            case "assist":
            {
                // the Skill Assist window with the own skills of a Ranger known (no game running): shows what the lists offer
                var dir = new Aion2.Aion2EntityDirectory();
                dir.SetLocalSkills(Enumerable.Range(1, 18).Select(i => new Aion2.Aion2SkillEntry(13000000 + i * 10000, 10, 10)).ToList());
                var assistWindow = new AssistWindow(() => dir);
                shown = (FrameworkElement)assistWindow.Content;
                assistWindow.Content = null;
                width = (int)assistWindow.Width;
                height = (int)assistWindow.Height;
                shown = new Border { Width = width, Height = height, Background = back, Child = shown };
                break;
            }

            case "designerplus":
            {
                // the plus of the overlay designer with its list opened (what can still be added: overlays, widgets, pages)
                var plus = new DesignerPlus(() => { });
                plus.OpenForPicture();
                shown = (FrameworkElement)plus.Content;
                plus.Content = null;
                width = 0;
                height = 0;
                break;
            }

            case "designerbar":
            case "designerpanel":
            {
                // the two parts of the overlay designer that are windows of their own: its bar and the panel of an overlay (its gear), drawn see-through for the pictures
                Window part = what == "designerbar" ? new DesignerBar(() => { }) : new OpacityPanel(OverlayPlaces.WorldBoss, () => { });
                shown = (FrameworkElement)part.Content;
                part.Content = null;
                width = 0;
                height = 0;
                break;
            }

            case "newsdrops":
            {
                // the Twitch drops window's content, filled from the live site (never shown as a window): what it draws, or the exception that left it empty
                const System.Reflection.BindingFlags nf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                var news = (NewsWindow)Activator.CreateInstance(typeof(NewsWindow), nf, null, new object[] { loc["Hub.Dash.Drops"] }, null)!;
                SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
                var fill = (Task)typeof(NewsWindow).GetMethod("FillDrops", nf)!.Invoke(news, null)!;
                var frame = new System.Windows.Threading.DispatcherFrame();
                _ = fill.ContinueWith(_ => frame.Continue = false);
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                if (fill.Exception is { } ex)
                {
                    Console.WriteLine("FillDrops failed: " + ex.GetBaseException());
                }

                var list = (StackPanel)typeof(NewsWindow).GetField("_list", nf)!.GetValue(news)!;
                Console.WriteLine("children: " + list.Children.Count);
                ((ScrollViewer)typeof(NewsWindow).GetField("_scroll", nf)!.GetValue(news)!).Content = null;
                list.Width = 900;
                shown = new Border { Padding = new Thickness(12), Background = back, Child = list };
                width = 0;
                height = 0;
                break;
            }

            case "networklog-notice":
            {
                // the four lines the hotkey of the network log shows, one below the other (in the program one at a time)
                var lines = new StackPanel();
                foreach ((string text, bool good) in new[] { (loc["NetworkLog.Notice.Sending"], true), (UploadCoordinator.NetworkLogNotice(3, null), true), (UploadCoordinator.NetworkLogNotice(0, null), true), (loc["NetworkLog.Notice.Off"], false), (UploadCoordinator.NetworkLogNotice(0, "offline"), false) })
                {
                    Border line = HotkeyNotice.Face(text, good);
                    line.HorizontalAlignment = HorizontalAlignment.Center;
                    line.Margin = new Thickness(0, 0, 0, 10);
                    lines.Children.Add(line);
                }

                shown = new Border { Padding = new Thickness(20, 20, 20, 10), Background = new LinearGradientBrush(Color.FromRgb(0x3a, 0x4a, 0x3a), Color.FromRgb(0x24, 0x30, 0x40), 45), Child = lines };
                width = 0;
                height = 0;
                break;
            }

            case "serverlost-notice":
            {
                // the two lines over the game: aiondps.com not reached for a longer time, and back
                var lines = new StackPanel();
                foreach ((string text, bool good) in new[] { (UploadCoordinator.ServerLostText(DateTime.UtcNow.AddMinutes(-10)), false), (loc["Upload.ServerBack"], true) })
                {
                    Border line = HotkeyNotice.Face(text, good);
                    line.HorizontalAlignment = HorizontalAlignment.Center;
                    line.Margin = new Thickness(0, 0, 0, 10);
                    lines.Children.Add(line);
                }

                shown = new Border { Padding = new Thickness(20, 20, 20, 10), Background = new LinearGradientBrush(Color.FromRgb(0x3a, 0x4a, 0x3a), Color.FromRgb(0x24, 0x30, 0x40), 45), Child = lines };
                width = 0;
                height = 0;
                break;
            }

            case "ludraguide-fight":
            {
                // the guide in the middle of a fight, the boss at 36 % (made-up timings, the real texts)
                ForecastRowData R(string m, double? secs, string badge, bool wipe, bool likely = false) => new(loc[$"Guide.Ludra.{m}.T"], loc[$"Guide.Ludra.{m}.A"], badge, secs, wipe, likely);
                var entries = new[]
                {
                    new GuideEntry(R("double-jump", null, "", false), GuideKind.Past),
                    new GuideEntry(R("run-out", 2.4, "", true), GuideKind.Now),
                    new GuideEntry(R("tornados", 7, "", false), GuideKind.Next),
                    new GuideEntry(R("orbs", 13, "", true, true), GuideKind.Next),
                    new GuideEntry(R("colors", null, string.Format(loc["Combat.Forecast.AtHp"], 33), true), GuideKind.Next),
                };
                var panel = new Border { Padding = new Thickness(4), Width = 380, Child = LudraGuideView.Body(entries, loc, false) };
                shown = new Border { Padding = new Thickness(16), Background = new LinearGradientBrush(Color.FromRgb(0x3a, 0x4a, 0x3a), Color.FromRgb(0x24, 0x30, 0x40), 45), Child = panel };
                width = 0;
                height = 0;
                break;
            }

            case "ludraguide":
            {
                // the Ludra guide as the overlay draws it in the designer (two sample lines), on a game-like ground
                var body = LudraGuideView.Body(Array.Empty<GuideEntry>(), loc, true);
                var panel = new Border { Padding = new Thickness(4), Width = 380, Child = body };
                shown = new Border { Padding = new Thickness(16), Background = new LinearGradientBrush(Color.FromRgb(0x3a, 0x4a, 0x3a), Color.FromRgb(0x24, 0x30, 0x40), 45), Child = panel };
                width = 0;
                height = 0;
                break;
            }

            case "targetpower":
            {
                // the target power widget as the overlay draws it: its window (380 x 64 by default) with the padding of the overlay, on a game-like ground
                var line = TargetPowerView.Body(new TargetPowerData("Pencilgon", "Assassin", 196105, 0.98), loc);
                var panel = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Width = 380, Height = 64, Child = new Border { Child = line } };
                panel.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
                shown = new Border { Padding = new Thickness(16), Background = new LinearGradientBrush(Color.FromRgb(0x3a, 0x4a, 0x3a), Color.FromRgb(0x24, 0x30, 0x40), 45), Child = panel };
                width = 0;
                height = 0;
                break;
            }

            case var toolPage when toolPage.StartsWith("page:", StringComparison.Ordinal):
            {
                // a tool page of the hub as the main window builds it, with no game running: what it shows without data
                AppCore.Headless = true;
                var mainWindow = new AppCore();
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                mainWindow.Overlays.EnsureRestrictableControllers();
                if (typeof(AppCore).GetField("_network", flags) is { } networkField && networkField.GetValue(mainWindow) is null)
                {
                    networkField.SetValue(mainWindow, new NetworkOverlayController()); // the main window makes it when the capture starts
                }

                var built = mainWindow.Hub.BuildToolPage(toolPage["page:".Length..], false);
                shown = built?.Content as FrameworkElement ?? new TextBlock { Text = "(no page)", Foreground = Brushes.Gray };
                width = 1100;
                height = 760;
                shown = new Border { Width = width, Height = height, Background = back, Padding = new Thickness(14), Child = shown };
                break;
            }

            case "placement":
            {
                // the question when a saved window place was on a monitor that is not there
                Window box = ThemedMessageBox.Build(null, loc["Placement.OffScreen.Text"], loc["Placement.OffScreen.Title"], MessageBoxButton.YesNo, MessageBoxImage.Question,
                    null, null, out _, (loc["Placement.OffScreen.Overwrite"], loc["Placement.OffScreen.Keep"], ""));
                shown = (FrameworkElement)box.Content;
                box.Content = null;
                shown.Width = 520;
                width = 0;
                height = 0;
                break;
            }

            case var hub when hub.StartsWith("hub", StringComparison.Ordinal):
            {
                // "hub", "hub:character:checklist": the new interface with a tab and a page of it
                string[] parts = hub.Split(':');
                if (Environment.GetEnvironmentVariable("AIONDPS_SERVER_STATE") is { Length: > 0 } serverState)
                {
                    // the footer's server status with a made-up answer (open, maintenance, unknown); never asks the site
                    var today = DateTime.Today;
                    Announcements.ServerStatusClient.PictureAnswer = serverState switch
                    {
                        "open" => new(Announcements.ServerStatusClient.LiveState.Open, today.AddHours(10), null),
                        "maintenance" => new(Announcements.ServerStatusClient.LiveState.Maintenance, today.AddHours(7.5), today.AddHours(10)),
                        _ => new(Announcements.ServerStatusClient.LiveState.Unknown, null, null),
                    };
                }

                if (parts.Length >= 4 && parts[3] == "warm")
                {
                    // the picture of the statistics with what the website says: ask first, wait for the answer
                    foreach (string name in new[] { "Veyra", "Mirune", "Brannoc", "Kaelith", "Torvald" })
                    {
                        Upload.RunStatsClient.Get(name, "Europe - Kaisinel", null);
                    }

                    System.Threading.Thread.Sleep(7000);
                }

                // the live meter as the main window builds it, for the picture of the Display tab and of the dashboard's widget: the rows of a recording (its path), or else the sample
                AppCore? meterWindow = null;
                bool played = false;
                if (Environment.GetEnvironmentVariable("AIONDPS_REAL_METER") is { Length: > 0 } recording)
                {
                    AppCore.Headless = true;
                    played = System.IO.File.Exists(recording);
                    meterWindow = played ? ViewCheck.PlayToPeak(recording) : new AppCore();
                    SetLanguage();
                }

                string? realName = Environment.GetEnvironmentVariable("AIONDPS_RENDER_REAL");
                if (realName is { Length: > 0 })
                {
                    // the widgets with the saved tickets of the data folder (a copy of the real ones), see ChecklistPage
                    Aion2.Aion2Tickets.Reset();
                    Aion2.Aion2Tickets.EnablePersistence();
                    Aion2.Aion2Tickets.NoteCharacter(realName, 1304, DateTime.Now);
                }

                var hubWindow = new HubWindow(id => id == "petmap" ? new ToolPage { Content = new TextBlock { Text = "(the map as it is shown)", Margin = new Thickness(20), Foreground = Brushes.Gray } } : id == "checklist" ? ChecklistPage() : id == "weekpoints" ? WeekPointsPage() : id == "timetable" ? TimetablePage(loc, none, applied) : id == "stream" ? StreamPage(loc, none, applied) : id == "dummy" ? DummyPage(false, false) : id == "hub.client.NavHotkeys" ? new ToolPage { Content = ClientHotkeysPage.Build(applied) } : id.StartsWith("hub.client.", StringComparison.Ordinal) ? SettingsPage(id["hub.client.".Length..]) : id == "hub.settings" ? SettingsPage(null) : id.StartsWith("hub.cfg.", StringComparison.Ordinal) ? ToolSettingsPage.Build(id["hub.cfg.".Length..], applied, PanelOfSettings, () => null, null) : id == "hub.live" ? LivePage() : id == "hub.sessions" ? SessionsPage() : id == "hub.compare" ? HubController.TakeWithStyles(new CompareWindow(new History.SessionRecorder(_ => History.SessionKind.Map), x => null, f => throw new InvalidOperationException(), null)) : FallbackPage(id), _ => { }, none, none,
                    () => new HubStatus(parts.Length < 4 || parts[3] != "off", realName is { Length: > 0 } ? realName : "Veyra", "Gladiator", "Kaisinel (EU)"));
                if (Environment.GetEnvironmentVariable("AIONDPS_HUB_SIZE") is { Length: > 0 } size && size.Split('x') is { Length: 2 } wh)
                {
                    hubWindow.Width = double.Parse(wh[0]);
                    hubWindow.Height = double.Parse(wh[1]);
                }

                if (Environment.GetEnvironmentVariable("AIONDPS_NAVCOLLAPSED") == "1")
                {
                    hubWindow.SetNavCollapsed(true, false);
                }

                hubWindow.MeterView = () => new TextBlock { Text = "(the list of the meter as it is shown)", Foreground = Brushes.Gray, Margin = new Thickness(0, 6, 0, 0) };
                if (meterWindow is not null)
                {
                    hubWindow.MeterSampleView = () => meterWindow.Hub.BuildMeterView(true);
                    hubWindow.MeterView = () => meterWindow.Hub.BuildMeterView(!played);
                }

                if (parts.Length >= 3)
                {
                    hubWindow.SelectForRender(parts[1], parts[2]);
                    if (parts.Length >= 4 && parts[3] == "settings")
                    {
                        hubWindow.SelectToolSettingsForRender();
                    }
                    else if (parts.Length >= 4 && parts[3] is "pets" or "gather")
                    {
                        hubWindow.SelectToolTabForRender("petmap." + parts[3]);
                    }
                }

                if (Environment.GetEnvironmentVariable("AIONDPS_RENDER_SERVERLOST") == "1")
                {
                    hubWindow.ShowServerLost(DateTime.UtcNow.AddMinutes(-25)); // the red line of the footer
                }

                shown = (FrameworkElement)hubWindow.Content;
                if (Environment.GetEnvironmentVariable("AIONDPS_OWN_INFO") is { Length: > 0 } infoPath)
                {
                    OwnLookEditor.SaveInfoPicture(shown, infoPath);
                }

                if (Environment.GetEnvironmentVariable("AIONDPS_OWN_TEST") is { Length: > 0 })
                {
                    OwnLookEditor.RunInteractionTest(shown);
                }

                hubWindow.Content = null;
                width = (int)hubWindow.Width;
                height = (int)hubWindow.Height;
                shown = new Border { Width = width, Height = height, Background = back, Child = shown };
                System.Windows.Documents.TextElement.SetForeground(shown, hubWindow.Foreground); // texts without a colour of their own take the window's
                break;
            }

            case var meter when meter.StartsWith("meter-overlay:", StringComparison.Ordinal):
            {
                // "meter-overlay:Compact:300[:404040]": the paused damage list over the game in a look and a width (and a background colour), with sample rows
                string[] look = meter.Split(':');
                var saved = MeterSettings.Load();
                saved.OverlayStyle = look[1];
                saved.Save();
                // AIONDPS_REAL_METER: a recording, played to its fullest moment, instead of the sample; AIONDPS_RUNNING=1: the sample without the pause
                AppCore core;
                bool real = Environment.GetEnvironmentVariable("AIONDPS_REAL_METER") is { Length: > 0 };
                if (real)
                {
                    AppCore.Headless = true;
                    core = ViewCheck.PlayToPeak(Environment.GetEnvironmentVariable("AIONDPS_REAL_METER")!);
                    SetLanguage();
                }
                else
                {
                    core = new AppCore();
                    core.SetPaused(Environment.GetEnvironmentVariable("AIONDPS_RUNNING") != "1");
                }

                HubDashboard.MeterForOverlay = true;
                UIElement list = core.Hub.BuildMeterView(!real);
                HubDashboard.MeterForOverlay = false;
                width = int.Parse(look[2]);
                height = 330;
                shown = new Border { Width = width, Height = height, Background = look.Length > 3 ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + look[3])) : back, Padding = new Thickness(6, 4, 6, 4), Child = list };
                break;
            }

            case var cfg when cfg.StartsWith("config:", StringComparison.Ordinal):
            {
                shown = (FrameworkElement)ConfigPage(cfg["config:".Length..], loc, none, applied).Content;
                width = 1100;
                height = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_HEIGHT"), out int cfgTall) && cfgTall > 0 ? cfgTall : 900;
                shown = new Border { Width = width, Height = height, Background = back, Child = shown };
                break;
            }

            default:
            {
                Func<string, ToolPage?> build = id => id switch
                {
                    "dummy" => DummyPage(what is "dummy-analyse" or "dummy-runs", what == "dummy-analyse"),
                    "timetable" => TimetablePage(loc, none, applied, what == "timetable"),
                    "stream" => StreamPage(loc, none, applied),
                    _ => ChecklistPage(),
                };
                string tool = what is "dummy" or "dummy-analyse" or "dummy-runs" or "timetable" or "stream" ? (what.StartsWith("dummy", StringComparison.Ordinal) ? "dummy" : what) : "checklist";
                var toolsWindow = new ToolsWindow(ToolsWindow.Groups(), build, _ => { });
                toolsWindow.Select(tool);
                shown = (FrameworkElement)toolsWindow.Content;
                toolsWindow.Content = null;
                width = (int)toolsWindow.Width;
                height = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_HEIGHT"), out int tall) && tall > 0 ? tall : (int)toolsWindow.Height;
                shown = new Border { Width = width, Height = height, Background = back, Child = shown };
                break;
            }
        }

        if (width == 0)
        {
            shown.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            width = (int)Math.Ceiling(shown.DesiredSize.Width);
            height = (int)Math.Ceiling(shown.DesiredSize.Height);
        }

        // a page that reads its data on a worker thread (the ledger, the best fights): the time its answer may take, in milliseconds (it comes back over the context set above)
        if (int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_WAIT"), out int wait) && wait > 0)
        {
            var answer = new System.Windows.Threading.DispatcherFrame();
            var over = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(wait) };
            over.Tick += (_, _) => answer.Continue = false;
            over.Start();
            System.Windows.Threading.Dispatcher.PushFrame(answer);
            over.Stop();
        }

        for (int pass = 0; pass < 3; pass++)
        {
            shown.Measure(new Size(width, height));
            shown.Arrange(new Rect(0, 0, width, height));
            shown.UpdateLayout();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        var bitmap = new RenderTargetBitmap(width * scale, height * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(shown);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (FileStream file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine($"render-tool: wrote {path} ({what}, {width}x{height} at x{scale})");
        Environment.Exit(0);
    }

    private static ToolPage SessionsPage()
    {
        if (Environment.GetEnvironmentVariable("AIONDPS_SESSIONS_RECORDING") is { Length: > 0 } recording)
        {
            // the stays of a recording, the newest (or AIONDPS_SESSIONS_PICK) chosen, and in it the player with the most damage
            string language = LocalizationManager.Instance.Language;
            AppCore played = ViewCheck.PlayToPeak(recording);
            LocalizationManager.Instance.Language = language;
            ToolPage real = played.Hub.BuildToolPage("hub.sessions")!;
            var root = (DependencyObject)real.Content;
            if (LogicalTreeHelper.FindLogicalNode(root, "SessionList") is ListBox stays && stays.Items.Count > 0)
            {
                stays.SelectedIndex = Math.Min(stays.Items.Count - 1, int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_SESSIONS_PICK"), out int pick) ? pick : 0);
            }

            if (LogicalTreeHelper.FindLogicalNode(root, "PlayersGrid") is DataGrid people && people.Items.Count > 0)
            {
                people.SelectedIndex = 0;
            }

            return real;
        }

        if (Environment.GetEnvironmentVariable("AIONDPS_SESSIONS_DEMO") is not { Length: > 0 })
        {
            return HubController.TakeWithStyles(new SessionManagerWindow(new History.SessionRecorder(_ => History.SessionKind.Map)));
        }

        // a day of invented stays with the second instance chosen, for the picture of the combat analyzer
        var recorder = Program.BuildSampleSessionRecorder();
        recorder.Sessions[1].IsSaved = true;
        var window = new SessionManagerWindow(recorder);
        window.AnalyzerFactory = (session, row, mode, boss) => Program.CreateSampleDetails("skills", row.Name, row.ClassName); // the sample skills of a Sorcerer, as the analyzer picture has them
        if (window.FindName("SessionList") is ListBox list && list.Items.Count > 1)
        {
            list.SelectedIndex = 1;
        }

        if (window.FindName("PlayersGrid") is DataGrid players && players.Items.Count > 1)
        {
            players.SelectedIndex = 1; // the Sorcerer: the sample skills are a Sorcerer's
        }

        return HubController.TakeWithStyles(window);
    }

    private static ToolPage LivePage()
    {
        var rows = new System.Collections.ObjectModel.ObservableCollection<PlayerRow>();
        (string Name, string Class, long Damage, double Dps, double Fill, double Share)[] sample =
        {
            ("Veyra", "Gladiator", 2_310_000, 48210, 100, 31.2), ("Kaelith", "Sorcerer", 1_910_000, 39874, 83, 25.8), ("Brannoc", "Assassin", 1_460_000, 30502, 63, 19.7), ("Mirune", "Cleric", 860_000, 17940, 37, 11.6),
        };
        int rank = 1;
        foreach (var p in sample)
        {
            // healing and damage taken for the pictures of the other views (only the cleric heals much)
            rows.Add(new PlayerRow(rank) { Name = p.Name, ClassName = p.Class, Damage = p.Damage, Dps = p.Dps, FillPercent = p.Fill, SharePercent = p.Share, Healing = p.Class == "Cleric" ? 1_820_000 : 120_000 * (5 - rank), DamageTaken = 900_000 + 310_000 * ((rank * 7) % 4), Rank = rank++ });
        }

        int mode = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_METER_MODE"), out int pictureMode) ? pictureMode : 0; // 0 damage, 1 heal, 2 damage taken, 3 all in one, 4 all in one compact
        // the right list with the bosses of a last instance, as a sample
        var last = new LastInstanceStore();
        PlayerRow Row(int n, string name, string cls, string faction, long damage, double dps, double fill, double share) => new(-n) { Name = name, ClassName = cls, Faction = faction, Damage = damage, Dps = dps, FillPercent = fill, SharePercent = share, Rank = n };
        last.Replace("Draupnir-Nest", new List<BossSnapshot>
        {
            new() { TargetId = 2, Name = "Draupnir", Start = DateTime.Today.AddHours(10).AddMinutes(53), End = DateTime.Today.AddHours(10).AddMinutes(58), Seconds = 292, Killed = true, Total = 18_583_817, EncounterId = 48219, Rows = new[]
                { Row(1, "Veyra", "Gladiator", "Elyos", 5_929_089, 20_304, 100, 31.9), Row(2, "Kaelith", "Sorcerer", "Elyos", 5_082_239, 17_405, 86, 27.3), Row(3, "Brannoc", "Assassin", "Elyos", 3_411_084, 11_682, 58, 18.4), Row(4, "Mirune", "Cleric", "Elyos", 1_762_211, 6_035, 30, 9.5) } },
            new() { TargetId = 1, Name = "Torwächter Kuri", Start = DateTime.Today.AddHours(10).AddMinutes(42), End = DateTime.Today.AddHours(10).AddMinutes(46), Seconds = 201, Killed = true, Total = 9_120_400, Rows = new[]
                { Row(1, "Kaelith", "Sorcerer", "Elyos", 3_100_000, 15_422, 100, 34.0), Row(2, "Veyra", "Gladiator", "Elyos", 2_900_000, 14_428, 93, 31.8), Row(3, "Mirune", "Cleric", "Elyos", 900_000, 4_478, 29, 9.9) } },
        });
        return LiveMeterPage.Build(rows, () => { }, () => mode, m => mode = m, last: last);
    }

    /// <summary>A panel of the settings window (the pets, the gathering) as a page takes it, with the styles of the window.</summary>
    /// <summary>Picture of the round button that opens the overlay designer, over a game-like ground (a second one with the "+" the designer shows).</summary>
    internal static void RenderDesignerButton(string path)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(28) };
        row.Children.Add(new Border { Margin = new Thickness(0, 0, 40, 0), Child = DesignerEntry.Face(new TextBlock(), hand: true) });
        var plus = DesignerEntry.Face(new TextBlock(), hand: true);
        plus.Child = new TextBlock { Text = "+", FontSize = 23, FontWeight = FontWeights.SemiBold, Foreground = OverlayDesigner.Orange, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -3, 0, 0) };
        row.Children.Add(plus);
        // AIONDPS_RENDER_SCALE: the picture magnified (to put it next to a screenshot taken on a high-resolution screen)
        double scale = double.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_SCALE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sc) && sc > 0 ? sc : 1.0;
        var root = new Border { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x24, 0x22, 0x1e)), Child = row, LayoutTransform = new ScaleTransform(scale, scale) };
        root.Measure(new Size(2000, 1000));
        root.Arrange(new Rect(0, 0, root.DesiredSize.Width, root.DesiredSize.Height));
        root.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(root.DesiredSize.Width), (int)Math.Ceiling(root.DesiredSize.Height), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var file = System.IO.File.Create(path);
        encoder.Save(file);
    }

    /// <summary>Picture of the window the gear of an overlay opens (the look part above all the settings of its tool); nothing is shown.</summary>
    internal static void RenderOverlaySettings(string path, string title)
    {
        Action<MeterSettings> applied = _ => { };
        OverlayDesigner.ToolSettings = module => module == "cfg.assist" ? new ToolPage { Content = ThemedChrome.TakeContent(new AssistWindow(() => null, compact: true)) ?? new Grid() } : ToolSettingsPage.Build(module["hub.cfg.".Length..], applied, PanelOfSettings, () => null, null);
        Window win = OverlayDesigner.BuildSettingsWindow(title);
        var inner = (FrameworkElement)win.Content;
        win.Content = null;
        var resources = win.Resources;
        var root = new Border { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3b, 0x4a, 0x3a)), Child = inner }; // a game-like ground behind it
        foreach (object key in resources.Keys)
        {
            root.Resources[key] = resources[key]; // the window's dark control styles, which the picture's root does not have
        }

        double width = double.IsNaN(win.Width) ? double.PositiveInfinity : win.Width;
        root.Measure(new Size(width, win.MaxHeight));
        double w = Math.Max(Math.Ceiling(root.DesiredSize.Width), win.MinWidth), h = Math.Ceiling(Math.Min(root.DesiredSize.Height, win.MaxHeight));
        root.Arrange(new Rect(0, 0, w, h));
        root.UpdateLayout();
        if (Environment.GetEnvironmentVariable("AIONDPS_DRAG") is { Length: > 0 } drag && drag.Split(',') is { Length: 2 } parts && Find(root) is { } rows)
        {
            rows.Grab(int.Parse(parts[0]), 0); // "2,-50": the third row held and pulled up by 50
            rows.DragTo(int.Parse(parts[1]));
            root.UpdateLayout();
        }

        static DragRows? Find(DependencyObject node)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(node); i++)
            {
                DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(node, i);
                if ((child as DragRows ?? Find(child)) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        root.Opacity = win.Opacity;
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)w, (int)h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var file = System.IO.File.Create(path);
        encoder.Save(file);
    }

    private static UIElement? PanelOfSettings(string name)
    {
        var window = new SettingsWindow(MeterSettings.Load(), null);
        UIElement? panel = window.TakePanel(name);
        if (panel is FrameworkElement element)
        {
            element.Resources.MergedDictionaries.Add(window.Resources);
        }

        return panel;
    }

    private static ToolPage SettingsPage(string? nav)
    {
        var window = new SettingsWindow(MeterSettings.Load(), null);
        return new ToolPage { Content = (nav is null ? window.TakeEmbedded() : window.TakeEmbeddedPage(nav)) ?? new Grid(), Cleanup = window.Close };
    }

    /// <summary>The checklist with made-up tickets of two characters, the way the render-checklist picture has it.</summary>
    private static ToolPage ChecklistPage()
    {
        if (Environment.GetEnvironmentVariable("AIONDPS_RENDER_REAL") is { Length: > 0 } real)
        {
            // the saved tickets of the data folder (AIONDPS_DATA_DIR holds a copy of the real ones) and the character named: the real numbers instead of the made-up ones
            Aion2.Aion2Tickets.EnablePersistence();
            Aion2.Aion2Tickets.NoteCharacter(real, 1304, DateTime.Now);
            return new ToolPage { Content = ThemedChrome.TakeContent(SampleChecklistWindow()) ?? new Grid() };
        }

        Aion2.Aion2Tickets.Reset();
        Aion2.Aion2Tickets.TryParseList(Convert.FromHexString(Combat.SelfCheckTickets.SampleLogin), out var entries);
        var t0 = DateTime.Now;
        AddSampleEventMissions(entries, t0);
        AddAccountCharacters(entries, t0);
        Aion2.Aion2Tickets.ReceiveList(entries, t0);
        Aion2.Aion2Tickets.NoteCharacter("Veyra", 1304, t0.AddSeconds(4), level: 45); // the character shown: level 45, the others of the account have their tabs too
        if (Environment.GetEnvironmentVariable("AIONDPS_CORRIDOR_OWN") is { Length: > 0 } ownList)
        {
            // the artifacts the Elyos side holds (e.g. "1002,1003"); the Asmodians hold the rest
            var mine = ownList.Split(',').Select(int.Parse).ToHashSet();
            Aion2.ChecklistManual.NoteServer("Veyra", 1304);
            Aion2.ChecklistManual.NoteCorridorOwners("Veyra", new[] { 1001, 1002, 1003 }.Select(a => (a, mine.Contains(a) ? 1 : 2)).ToArray(), new Dictionary<int, long>(), t0);
        }

        if (int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_CORRIDOR_VISITS"), out int visits))
        {
            for (int i = 0; i < visits; i++)
            {
                Aion2.ChecklistManual.NoteCorridorEntry("Veyra", 504013, t0.AddSeconds(i));
            }
        }

        return new ToolPage { Content = ThemedChrome.TakeContent(SampleChecklistWindow()) ?? new Grid() };
    }

    /// <summary>The event tab of the season missions with a part done (Elyos ids).</summary>
    private static void AddSampleEventMissions(List<Aion2.TicketReading> entries, DateTime t0)
    {
        if (Environment.GetEnvironmentVariable("AIONDPS_NO_EVENT_SAMPLE") == "1")
        {
            return; // the picture of a character whose counters no login has brought yet
        }

        long nowMs = new DateTimeOffset(t0).ToUnixTimeMilliseconds();
        int[] counts = { 4, 1, 0, 0, 1, 2, 0, 3, 0, 1 };
        for (int i = 0; i < counts.Length; i++)
        {
            entries.Add(new Aion2.TicketReading(Aion2.Aion2Missions.EventFirstElyos + i * Aion2.Aion2Missions.EventStep, new Aion2.TicketValue(counts[i], 0, nowMs)));
        }
    }

    /// <summary>The other characters of the made-up account (mock names), logged in before the one that is shown, so their tabs stand next to it in the pictures.</summary>
    private static void AddAccountCharacters(List<Aion2.TicketReading> entries, DateTime t0)
    {
        int minutes = 40;
        foreach ((string name, int level) in new[] { ("Brannoc", 42), ("Mirune", 38), ("Torvald", 33) })
        {
            DateTime at = t0.AddMinutes(-minutes);
            Aion2.Aion2Tickets.ReceiveList(entries, at);
            Aion2.Aion2Tickets.NoteCharacter(name, 1304, at.AddSeconds(4), level: level);
            minutes -= 10;
        }
    }

    /// <summary>The checklist window; AIONDPS_CHECKLIST_ALL=1 opens it on the entry "all characters".</summary>
    private static ChecklistWindow SampleChecklistWindow()
    {
        var window = new ChecklistWindow();
        if (Environment.GetEnvironmentVariable("AIONDPS_CHECKLIST_ALL") == "1")
        {
            window.ShowAll();
        }
        else if ((Environment.GetEnvironmentVariable("AIONDPS_CHECKLIST_CHAR") ?? Aion2.Aion2Tickets.CurrentName) is { Length: > 0 } one)
        {
            window.ShowCharacter(one);
        }

        return window;
    }

    private static AppCore? _pageHost;

    /// <summary>A page the way the running program builds it (no game running): for the tool pages and the character pages that render-tool has no sample of its own for.</summary>
    private static ToolPage? FallbackPage(string id)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        if (_pageHost is null)
        {
            AppCore.Headless = true;
            string language = LocalizationManager.Instance.Language;
            _pageHost = new AppCore();
            LocalizationManager.Instance.Language = language; // the core took the saved one
            _pageHost.Overlays.EnsureRestrictableControllers();
            if (typeof(AppCore).GetField("_network", flags) is { } networkField && networkField.GetValue(_pageHost) is null)
            {
                networkField.SetValue(_pageHost, new NetworkOverlayController());
            }
        }

        ToolPage? page = _pageHost.Hub.BuildToolPage(id, false);
        if (page?.Content is GearCalcPage gear)
        {
            // another character or piece than the first one: AIONDPS_GEAR_CHAR=Nunzio, AIONDPS_GEAR_SLOT=necklace:10
            gear.Choose(Environment.GetEnvironmentVariable("AIONDPS_GEAR_CHAR"), Environment.GetEnvironmentVariable("AIONDPS_GEAR_SLOT"));
        }

        if (page?.Content is CharacterPage profile)
        {
            // another character, page or preset, the pointer on a value of the ring: AIONDPS_PROFILE_CHAR=Nunzio, _TAB=skills, _PRESET=1, _POINT=str, _PORTRAIT=<file>, _POWER=263343
            string? Asked(string what) => Environment.GetEnvironmentVariable("AIONDPS_PROFILE_" + what);
            profile.ChooseForRender(Asked("CHAR"), Asked("TAB"), Asked("PRESET"), Asked("POINT"), Asked("PORTRAIT"), Asked("POWER"));
        }

        if (page?.Content is WalletPage wallet)
        {
            // what is looked at: AIONDPS_WALLET_CHAR=<name>, _DAYS=0, _ONLY=AbyssPoints, _PICK=growth:in:ap, _OPEN=ap, _POINT=400, _PORTRAIT=<file>
            string? Asked(string what) => Environment.GetEnvironmentVariable("AIONDPS_WALLET_" + what);
            wallet.ChooseForRender(Asked("CHAR"), Asked("DAYS"), Asked("ONLY"), Asked("PICK"), Asked("OPEN"), Asked("POINT"), Asked("PORTRAIT"));
        }

        if (page?.Content is BestFightsPage best)
        {
            // what is looked at: AIONDPS_BEST_CHAR=<name>, _BY=damage, _ONLY=expedition or new, _PICK=<English name of a boss>, _PORTRAIT=<file>
            string? Asked(string what) => Environment.GetEnvironmentVariable("AIONDPS_BEST_" + what);
            _ = best.ChooseForRender(Asked("CHAR"), Asked("BY"), Asked("ONLY"), Asked("PICK"), Asked("PORTRAIT"));
        }

        return page;
    }

    /// <summary>
    /// The week points page with made-up counters of a character (values as a player reads them off the season missions window) and boss times of the lower Abyss like a recording has them;
    /// with AIONDPS_RENDER_REAL the saved numbers of that character (a copy of the real data folder). AIONDPS_WEEK_CHAR, _BUDGET (minutes, 0 = until the reset), _EVERY=1 (all the other missions).
    /// </summary>
    private static ToolPage WeekPointsPage()
    {
        string? Asked(string what) => Environment.GetEnvironmentVariable("AIONDPS_WEEK_" + what);
        ToolPage Page()
        {
            var page = new WeekPointsPage();
            page.ChooseForRender(Asked("CHAR"), Asked("BUDGET"), Asked("EVERY"));
            return new ToolPage { Content = page, Cleanup = page.Stop };
        }

        if (Environment.GetEnvironmentVariable("AIONDPS_RENDER_REAL") is { Length: > 0 } real)
        {
            Aion2.Aion2Tickets.EnablePersistence();
            Aion2.Aion2FieldBosses.EnablePersistence();
            Aion2.Aion2Tickets.NoteCharacter(real, 1304, DateTime.Now);
            return Page();
        }

        Aion2.Aion2Tickets.Reset();
        Aion2.Aion2Tickets.TryParseList(Convert.FromHexString(Combat.SelfCheckTickets.SampleLogin), out var entries);
        var t0 = DateTime.Now;
        AddSampleEventMissions(entries, t0);
        AddAccountCharacters(entries, t0);
        Aion2.Aion2Tickets.ReceiveList(entries, t0);
        Aion2.Aion2Tickets.NoteCharacter("Veyra", 1304, t0.AddSeconds(4), level: 45);
        long fresh = Math.Max(new DateTimeOffset(t0.AddHours(-3)).ToUnixTimeMilliseconds(), new DateTimeOffset(Aion2.ChecklistManual.LastWeeklyReset(t0)).ToUnixTimeMilliseconds() + 1);
        // time in the Abyss and in the air, monsters, players, arena, Transcendence, Nightmare (the week's number and the stages of four bosses), officers
        var counters = new Dictionary<int, (int Count, int Level)>
        {
            [230410900] = (48, 0), [230311100] = (24, 0), [230411100] = (412, 2), [230411000] = (4, 0), [231410800] = (2, 0), [231410900] = (1, 1), [232410900] = (4, 1), [233410700] = (3, 0), [233410900] = (1, 1),
            [233311500] = (6, 6), [233311600] = (5, 5), [233311700] = (3, 3), [233311800] = (2, 2), [234410900] = (1, 0), [234411000] = (3, 0), [230311200] = (1290, 0), [231311400] = (11, 0),
        };
        var readings = new List<Aion2.TicketReading>();
        foreach (Aion2.SeasonMission mission in Aion2.Aion2Missions.Missions.Where(m => m.Race == "L"))
        {
            (int count, int level) = counters.GetValueOrDefault(mission.Id);
            readings.Add(new Aion2.TicketReading(mission.Id, new Aion2.TicketValue(count, level, count > 0 ? fresh : 0)));
        }

        readings.Add(new Aion2.TicketReading(Aion2.Aion2Tickets.WeeklyPointsId, new Aion2.TicketValue(3180, 0, fresh)));
        Aion2.Aion2Tickets.ReceiveUpdates(readings, t0.AddSeconds(10));
        long Ms(DateTime local) => new DateTimeOffset(local).ToUnixTimeMilliseconds();
        DateTime thursday = t0.Date.AddDays(((int)DayOfWeek.Thursday - (int)t0.DayOfWeek + 7) % 7).AddHours(21).AddMinutes(40);
        DateTime sunday = t0.Date.AddDays(((int)DayOfWeek.Sunday - (int)t0.DayOfWeek + 7) % 7).AddHours(21).AddMinutes(10);
        var slots = new List<Aion2.Aion2FieldBosses.Slot>();
        for (int n = 1; n <= 8; n++)
        {
            long time = n is 6 or 7 or 8 ? Ms(thursday) : n is 3 or 4 or 5 ? Ms(sunday) : 0;
            slots.Add(new Aion2.Aion2FieldBosses.Slot(n, false, 0, 0, time));
        }

        Aion2.Aion2FieldBosses.Update(20, slots);
        return Page();
    }

    private static ToolPage DummyPage(bool madeUp, bool analyse)
    {
        if (madeUp)
        {
            // made-up runs in the throw-away data folder, so the analysis page has something to choose from
            History.DummyStore.Save(History.DummyStore.DefaultPath, MadeUpDummyRuns());
        }

        var controller = new DummyTestController(() => null);
        var window = new DummyTestWindow(controller, () => { });
        if (analyse)
        {
            window.ShowAnalysisForRender(1, 2, 7);
        }

        return new ToolPage { Content = ThemedChrome.TakeContent(window) ?? new Grid(), CurrentTab = () => window.Tab };
    }

    /// <summary>Eight runs of a made-up caster: bursts every 30 s (a high DPS, a low iDPS) and a steady attack, one of another length and one at a boss.</summary>
    private static List<History.DummyRun> MadeUpDummyRuns()
    {
        var runs = new List<History.DummyRun>();
        var start = new DateTime(2026, 10, 30, 18, 0, 0);
        (string Note, int Seconds, string Target, double Burst, double Steady)[] spec =
        {
            ("Buffs first, skill X at 20", 60, "Punching Bag", 600_000, 0), ("Buffs after, skill X at 20", 60, "Punching Bag", 640_000, 0), ("Skill X at 18, Y at 20", 60, "Punching Bag", 560_000, 0),
            ("Skill X at 18, Y at 20, with potion", 60, "Punching Bag", 610_000, 0), ("Test with potion", 120, "Punching Bag", 600_000, 0), ("Boss, just for fun", 60, "Training Scarecrow", 0, 700),
            ("Skill Y at 20, Z at 15", 60, "Punching Bag", 570_000, 0), ("", 60, "Punching Bag", 540_000, 0),
        };
        for (int i = 0; i < spec.Length; i++)
        {
            var run = new History.DummyRun { Number = i + 1, Start = start.AddMinutes(i * 3), Planned = TimeSpan.FromSeconds(spec[i].Seconds), Length = TimeSpan.FromSeconds(spec[i].Seconds), Note = spec[i].Note, PlayerId = 1, Closed = true };
            var dice = new Random(100 + i);
            for (int at = 0; at < spec[i].Seconds; at += 30)
            {
                // a burst of twenty hits in ten seconds, two skills in turn; a hit rolls its damage and one in five is a crit (about x1.85)
                for (int h = 0; h < 20; h++)
                {
                    bool crit = dice.NextDouble() < 0.2;
                    double amount = spec[i].Burst / 20 * (0.9 + 0.2 * dice.NextDouble()) * (crit ? 1.85 : 1.0) / 1.17;
                    run.Events.Add(new Combat.DamageEvent(run.Start.AddSeconds(at + h * 0.5), 1, 100, (long)amount, false, h % 2 == 0 ? "Skill A" : "Skill B", IsCritical: crit, SkillId: h % 2 == 0 ? 11010340 : 11420340));
                }
            }

            if (spec[i].Steady > 0)
            {
                for (int at = 0; at < spec[i].Seconds; at++)
                {
                    run.Events.Add(new Combat.DamageEvent(run.Start.AddSeconds(at), 1, 100, (long)(spec[i].Steady * 100 * (0.9 + 0.2 * dice.NextDouble())), false, "Skill A", SkillId: 11010340));
                }
            }

            int[] levelOfSkillA = { 18, 20, 18, 18, 20, 18, 22, 18 };
            run.SkillLevels = new Dictionary<int, int> { [11010000] = levelOfSkillA[i], [11420000] = 10 };
            run.Names[100] = i == 5 ? "Gadioton" : "Punching Bag";
            runs.Add(run);
        }

        return runs;
    }

    private static ToolPage TimetablePage(LocalizationManager loc, Action hotkeys, Action<MeterSettings> applied, bool display = true)
    {
        var view = new TimetableWindow();
        UIElement body = view.DetachView();
        view.Refresh();
        var page = new ModulePage(loc["Settings.Nav.Timetable"], body, s => s.ShowTimetable, (s, v) => s.ShowTimetable = v, hotkeys, applied, view.Refresh, null, ToolConfigs.Timetable(applied));
        page.PopOut = () => { };
        return new ToolPage { Content = page };
    }

    /// <summary>The configuration tab of a tool (timetable, boss, combat, ...) on its own, for the test pictures.</summary>
    private static ToolPage ConfigPage(string tool, LocalizationManager loc, Action hotkeys, Action<MeterSettings> applied)
    {
        UIElement config = tool switch
        {
            "timetable" => ToolConfigs.Timetable(applied),
            "boss" => ToolConfigs.Boss(applied),
            "combat" => ToolConfigs.Combat(applied),
            _ => new Grid(),
        };
        var page = new ModulePage(tool, new TextBlock { Text = "…" }, s => false, (s, v) => { }, hotkeys, applied, null, null, config);
        page.SelectTabForRender(1);
        return new ToolPage { Content = page };
    }

    /// <summary>The stream page with the stream running and a made-up link (the key in it is not a real one).</summary>
    private static ToolPage StreamPage(LocalizationManager loc, Action hotkeys, Action<MeterSettings> applied)
    {
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), Text = "http://127.0.0.1:8920/overlay?key=0123456789abcdef\n" + string.Format(loc["Stream.Clients"], 1) };
        status.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        var copy = new Button { Content = loc["Settings.Stream.Copy"], HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 2, 10, 2) };
        var stack = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        stack.Children.Add(status);
        stack.Children.Add(copy);
        var page = new ModulePage(loc["Settings.Nav.Stream"], stack, s => s.StreamOverlayOn, (s, v) => s.StreamOverlayOn = v, hotkeys, applied);
        page.PopOut = () => { };
        return new ToolPage { Content = page };
    }
}
