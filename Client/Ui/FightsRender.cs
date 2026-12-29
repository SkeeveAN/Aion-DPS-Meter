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
                double scale = double.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_SCALE"), System.Globalization.CultureInfo.InvariantCulture, out double wished) ? wished : 1; // 2 for the pictures of the website
                var bitmap = new RenderTargetBitmap((int)(wh[0] * scale), (int)(wh[1] * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                bitmap.Render(frame);
                var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
                string path = Path.Combine(into, $"{state.Replace(':', '-').Replace('*', 'x')}_{size}_{language}.png");
                using (FileStream file = File.Create(path))
                {
                    encoder.Save(file);
                }

                Console.WriteLine($"render-fights: {Path.GetFileName(path)} in {clock.ElapsedMilliseconds} ms");
                page.Stop();
            }
        }

        Environment.Exit(0);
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
