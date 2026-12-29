using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AionDPS.Combat;
using AionDPS.History;

namespace AionDPS.Ui;

/// <summary>
/// Pictures of the page of the fights inside the hub, without a window: "render-fights &lt;folder with saved stays&gt; &lt;folder for the pictures&gt; 1680x1174;1500x900 list;fight:3:Name:skills".
/// "window:3:0:Name" draws the window a double click on that player in the damage list opens, over that fight.
/// Several states in one run, so the stays are only read once. The language and the design are chosen as for "render-tool" (AIONDPS_LANG, AIONDPS_THEME, AIONDPS_CULTURE).
/// </summary>
internal static class FightsRender
{
    public static void Run(string from, string into, string sizes, string states)
    {
        var app = new Application();
        app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        MeterSettings settings = MeterSettings.Load();
        string language = Environment.GetEnvironmentVariable("AIONDPS_LANG") is { Length: > 0 } forced ? forced : "de";
        var culture = new System.Globalization.CultureInfo(language);
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
        if (Environment.GetEnvironmentVariable("AIONDPS_THEME") is { Length: > 0 } theme)
        {
            settings.Theme = theme;
        }

        ThemeManager.Apply(app, settings);
        AppCore.Headless = true;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        _ = new AppCore();
        LocalizationManager.Instance.Language = language;
        foreach (Type type in new[] { typeof(Button), typeof(ComboBox), typeof(ComboBoxItem), typeof(CheckBox) })
        {
            if (ControlStyles.Of(type) is Style style)
            {
                app.Resources[type] = style;
            }
        }

        var clock = Stopwatch.StartNew();
        var recorder = new SessionRecorder(_ => SessionKind.Map);
        foreach (string file in Directory.EnumerateFiles(from, "*" + SessionFile.Extension).OrderBy(f => f, StringComparer.Ordinal))
        {
            recorder.Import(SessionFile.Load(file));
        }

        Console.WriteLine($"render-fights: {recorder.Sessions.Count} stays read in {clock.ElapsedMilliseconds} ms");
        FightHistory.Changed += () => { };
        Directory.CreateDirectory(into);
        string known = Path.Combine(from, "..", "spieler"); // what the website holds of the players, for the tab "player": <name>.json (the answer of its interface) and <name>.png
        foreach (string size in sizes.Split(';'))
        {
            int[] wh = size.Split('x').Select(int.Parse).ToArray();
            foreach (string state in states.Split(';'))
            {
                clock.Restart();
                if (state.StartsWith("window:", StringComparison.Ordinal))
                {
                    PlayerDetailsWindow player = WindowOf(recorder, state.Split(':'));
                    var shown = (FrameworkElement)player.Content;
                    player.Content = null;
                    shown.Resources.MergedDictionaries.Add(player.Resources); // the control styles hang on the window
                    var pane = new Border { Width = wh[0], Height = wh[1], Background = (Brush)app.Resources["Brush.Window"], Child = shown };
                    System.Windows.Documents.TextElement.SetForeground(pane, player.Foreground);
                    System.Windows.Documents.TextElement.SetFontFamily(pane, player.FontFamily);
                    System.Windows.Documents.TextElement.SetFontSize(pane, player.FontSize);
                    Settle(pane, wh[0], wh[1]);
                    Save(pane, wh, state, size, language);
                    continue;
                }

                FightsPage.Forget();
                FightsPage? page = null;
                var services = new FightServices(s => s.Extras, s => s.Extras?.Deaths, _ => { }, ReplayOf, () => null, null, (name, server) => Task.FromResult(HeldOf(name, server, known)));
                var hub = new HubWindow(id => id == "hub.sessions" ? new ToolPage { Content = page = new FightsPage(recorder, services), Cleanup = () => page!.Stop() } : null, _ => { }, () => { }, () => { }, () => new HubStatus(true, "Veyra", "Gladiator", "Kaisinel (EU)"))
                {
                    Width = wh[0], Height = wh[1],
                };
                hub.SelectForRender("combat", "sessions");
                var content = (FrameworkElement)hub.Content;
                hub.Content = null;
                var frame = new Border { Width = wh[0], Height = wh[1], Background = (Brush)app.Resources["Brush.Window"], Child = content };
                System.Windows.Documents.TextElement.SetForeground(frame, hub.Foreground);
                System.Windows.Documents.TextElement.SetFontFamily(frame, hub.FontFamily);
                Settle(frame, wh[0], wh[1]);
                page!.ChooseForRender(state);
                Settle(frame, wh[0], wh[1]);
                Save(frame, wh, state, size, language);
                page.Stop();
            }
        }

        Environment.Exit(0);

        void Save(FrameworkElement drawn, int[] wh, string state, string size, string language)
        {
            double scale = double.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_SCALE"), System.Globalization.CultureInfo.InvariantCulture, out double wished) ? wished : 1; // 2 for the pictures of the website
            var bitmap = new RenderTargetBitmap((int)(wh[0] * scale), (int)(wh[1] * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(drawn);
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
            string path = Path.Combine(into, $"{state.Replace(':', '-').Replace('*', 'x')}_{size}_{language}.png");
            using (FileStream file = File.Create(path))
            {
                encoder.Save(file);
            }

            Console.WriteLine($"render-fights: {Path.GetFileName(path)} in {clock.ElapsedMilliseconds} ms");
        }
    }

    /// <summary>The window of one player over one fight, filled as <see cref="CopyService"/> does it for a double click in the damage list.</summary>
    private static PlayerDetailsWindow WindowOf(SessionRecorder recorder, string[] state)
    {
        SessionInfo stay = recorder.Sessions.OrderBy(s => s.Start).ElementAt(int.Parse(state[1]));
        BossAttempt fight = SessionAnalyzer.Analyze(stay).Attempts[int.Parse(state[2])];
        int player = stay.Names.First(n => n.Value == state[3] && stay.Classes.ContainsKey(n.Key)).Key;
        List<DamageEvent> all = FightModel.ScopedEvents(stay, fight, FightMode.Damage).Where(e => !e.IsHeal).ToList();
        return new PlayerDetailsWindow(state[3], stay.Classes[player], "", all.Where(e => e.SourceObjectId == player).ToList(), id => stay.Names.GetValueOrDefault(id) ?? (id == fight.TargetId ? fight.Name : null),
            fightEvents: all, extras: stay.Extras, playerId: player, fightStart: fight.Start, fightEnd: fight.End, replay: stay.Extras is { } extras ? ReplayOf(stay, fight, extras) : null);
    }

    private static Upload.RemoteCharacter? HeldOf(string name, int server, string folder)
    {
        string file = Path.GetFullPath(Path.Combine(folder, name + ".json")), picture = Path.ChangeExtension(file, ".png");
        if (File.Exists(picture))
        {
            WhoCard.SetPortrait(name, server, picture);
        }

        return File.Exists(file) ? Upload.RemoteCharacterClient.Parse(System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)).RootElement) : null;
    }

    private static Combat.ReplayData? ReplayOf(SessionInfo stay, BossAttempt? fight, Combat.FightExtras extras)
    {
        List<DamageEvent> all = FightModel.ScopedEvents(stay, fight, FightMode.Damage).Where(e => !e.IsHeal).ToList();
        return all.Count == 0 ? null : Combat.ReplayBuilder.Build(SessionLabels.NameOf(stay), extras, all, fight?.Start ?? all.Min(e => e.Timestamp), fight?.End ?? all.Max(e => e.Timestamp),
            id => (stay.Names.GetValueOrDefault(id) ?? "", stay.Classes.GetValueOrDefault(id) ?? "", stay.Classes.ContainsKey(id)), _ => null, id => Aion2.Protocol.Aion2SkillNames.DisplayOf(id)) with { ZoneId = stay.ZoneId };
    }

    /// <summary>Lays the page out and lets what it asked for on other threads come back.</summary>
    private static void Settle(FrameworkElement shown, int width, int height)
    {
        for (int pass = 0; pass < 4; pass++)
        {
            shown.Measure(new Size(width, height));
            shown.Arrange(new Rect(0, 0, width, height));
            shown.UpdateLayout();
            var answer = new DispatcherFrame();
            var over = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Background, (_, _) => answer.Continue = false, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(answer);
            over.Stop();
        }
    }
}
