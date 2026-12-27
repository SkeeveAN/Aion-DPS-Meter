using System.Diagnostics;
using System.IO;
using AionDPS.Aion2;
using AionDPS.Aion2.Capture;
using AionDPS.Aion2.Protocol;

namespace AionDPS;

/// <summary>
/// <c>aion2-view-check &lt;recording.jsonl&gt; [...]</c>: plays real recordings (see aion2-record) through the main window's
/// refresh logic - a window that is never shown, with a throw-away data folder, nothing sent and nothing written to the
/// real history - and then works out every view of the list (damage, heal, taken, all in one, each picked target and
/// run) twice: the way the meter does it, and by the full rescan of all events (<c>ForceFullRefresh</c>). The two must give
/// the same rows to the last digit; the report says where they do not, and what each way costs.
/// </summary>
internal static class ViewCheck
{
    private const int ServerPort = 13328;

    public static void Run(string[] args)
    {
        var files = args.Skip(1).Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && !(i > 0 && args[i].StartsWith("--", StringComparison.Ordinal))).ToList();
        if (files.Count == 0)
        {
            Console.WriteLine("Usage: AionDPS aion2-view-check <recording.jsonl> [more recordings] [--targets N] [--tick SECONDS]");
            return;
        }

        int maxTargets = OptionValue(args, "--targets", 6);
        int tickSeconds = OptionValue(args, "--tick", 2);

        string dataDir = Path.Combine(Path.GetTempPath(), "aiondps-view-check");
        Directory.CreateDirectory(dataDir);
        Environment.SetEnvironmentVariable("AIONDPS_DATA_DIR", dataDir);
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
        string report = Path.Combine(Path.GetTempPath(), "aion2-view-check.txt");
        using var file = new StreamWriter(report, false) { AutoFlush = true };
        void Say(string line)
        {
            Console.WriteLine(line);
            file.WriteLine(line);
        }

        var app = new System.Windows.Application();
        var settings = Ui.MeterSettings.Load();
        Ui.ThemeManager.Apply(app, settings.Theme, settings.FontSize);
        Ui.AppCore.Headless = true;

        int failures = 0;
        foreach (string path in files)
        {
            failures += CheckRecording(path, maxTargets, tickSeconds, Say);
        }

        Say(failures == 0 ? "aion2-view-check: ALL VIEWS EQUAL" : $"aion2-view-check: {failures} VIEW(S) DIFFER");
        Say($"aion2-view-check: report also in {report}");
        Environment.Exit(failures == 0 ? 0 : 1);
    }

    /// <summary><c>aion2-livemeter-picture &lt;recording.jsonl&gt; &lt;out.png&gt; [--look Compact|Chips|Own] [--tick SECONDS]</c>: plays the recording to the moment with most events and draws the live meter
    /// widget as the interface and the overlay show it (real rows, never a window, throw-away data folder).</summary>
    public static void RunLiveMeterPicture(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("Usage: AionDPS aion2-livemeter-picture <recording.jsonl> <out.png> [--look Compact|Chips|Own] [--tick SECONDS]");
            return;
        }

        string look = args.SkipWhile(a => a != "--look").Skip(1).FirstOrDefault() ?? "Compact";
        int tickSeconds = OptionValue(args, "--tick", 2);
        string dataDir = Path.Combine(Path.GetTempPath(), "aiondps-livemeter-picture");
        Directory.CreateDirectory(dataDir);
        Environment.SetEnvironmentVariable("AIONDPS_DATA_DIR", dataDir);
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        Ui.AppCore.Headless = true;
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add((System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        settings.OverlayStyle = look;
        settings.Save();
        Ui.ThemeManager.Apply(app, settings);
        if (Environment.GetEnvironmentVariable("AIONDPS_LANG") is { Length: > 0 } language)
        {
            Ui.LocalizationManager.Instance.Language = language;
        }

        Ui.AppCore played = PlayToPeak(args[1], tickSeconds);
        var type = typeof(Ui.AppCore);
        var view = played.Hub.BuildMeterView(false);
        var panel = new System.Windows.Controls.Border { Width = 440, Padding = new System.Windows.Thickness(14), Child = view };
        panel.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Brush.Panel");
        var host = new System.Windows.Controls.ContentControl { Content = panel };
        host.Measure(new System.Windows.Size(440, double.PositiveInfinity));
        host.Arrange(new System.Windows.Rect(host.DesiredSize));
        host.UpdateLayout();
        int w = (int)Math.Ceiling(host.DesiredSize.Width), h = (int)Math.Ceiling(host.DesiredSize.Height);
        int scale = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_SCALE"), out int sc) && sc is >= 1 and <= 4 ? sc : 2;
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w * scale, h * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(host);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(args[2]))
        {
            encoder.Save(file);
        }

        var rows = (System.Collections.IList)type.GetField("_rows", Flags)!.GetValue(played)!;
        Console.WriteLine($"aion2-livemeter-picture: {rows.Count} rows, look {look}, wrote {args[2]}");
        Environment.Exit(0);
    }

    /// <summary><c>aion2-core-check</c>: the core without a window of the program - the message sink (what hotkeys and the tray symbol hang on) gets a handle, the hotkey listener
    /// attaches to it, the core is made and stopped. Nothing is registered with Windows, nothing is shown.</summary>
    public static void RunCoreCheck()
    {
        string dataDir = Path.Combine(Path.GetTempPath(), "aiondps-core-check");
        Directory.CreateDirectory(dataDir);
        Environment.SetEnvironmentVariable("AIONDPS_DATA_DIR", dataDir);
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        Ui.AppCore.Headless = true;
        bool ok = true;
        void Check(string what, bool good)
        {
            Console.WriteLine($"  -> {what}: {good}");
            ok &= good;
        }

        using (var sink = new Ui.MessageSink())
        {
            Check("the message sink has a handle and no window of the program is open", sink.Handle != IntPtr.Zero && (System.Windows.Application.Current?.Windows.Count ?? 0) == 0);
            using var hotkeys = new Ui.GlobalHotkeys(sink);
            Check("the hotkey listener attaches to the sink", true);
        }

        new Ui.MeterSettings { DebugRecording = true }.Save();
        var core = new Ui.AppCore();
        Check("the core is made without a window and has its dispatcher", core.Dispatcher is not null && core.OwnerWindow is null);
        Check("a run without windows records no network traffic, whatever the settings say", !DebugRecording.Enabled);

        // an update in the middle of an instance, the list still empty: the game names the players in sight only once, so the next start has to know them
        string restart = Path.Combine(dataDir, "restart.aiondps");
        ((Aion2.Aion2EntityDirectory)core._liveSource!.Entities).Register(7180, "Somebody");
        core.TrayUpdates.SaveRestartSnapshot(restart);
        var next = new Ui.AppCore();
        next.TrayUpdates.TryRestoreRestartSnapshot(restart);
        Check("after an update with an empty list the players keep their names", ((Aion2.Aion2EntityDirectory)next._liveSource!.Entities).NameFor(7180) == "Somebody" && !File.Exists(restart));

        // an error in the list must not leave it standing still: with a broken row in it, the next hits still come in
        var broken = new Ui.AppCore();
        ((Aion2.Aion2EntityDirectory)broken._liveSource!.Entities).Register(7180, "Somebody");
        ((Aion2.Aion2EntityDirectory)broken._liveSource!.Entities).NoteClass(7180, "Gladiator");
        void Hit(int second) => broken.MeterRows.ApplyBatch(new Combat.Sources.CombatBatch(new[] { new Combat.DamageEvent(DateTime.Now.AddSeconds(second), 7180, 30410, 1000, IsHeal: false, Skill: "Rending Blow") }, Array.Empty<Combat.Sources.AvoidEvent>(), Array.Empty<Combat.Sources.KillEvent>()));
        Hit(0);
        Hit(1);
        bool counted = broken._rows.Count == 1 && broken._rows[0].Damage == 2000;
        broken._rowsByObjectId[7180] = null!;
        Hit(2);
        Hit(3);
        Check($"after an error in the damage list it goes on counting ({counted}, {broken._rows.Count} row, {broken._rows.FirstOrDefault()?.Damage})", counted && broken._rows.Count == 1 && broken._rows[0].Damage == 4000);
        broken.Stop();

        // the training dummy: strangers are left out until the switch is on; the group counts, also when it is known only later; every other target counts for everybody
        var training = new Ui.AppCore();
        var near = (Aion2.Aion2EntityDirectory)training._liveSource!.Entities;
        foreach ((int id, string name) in new[] { (7001, "Myself"), (7002, "Friend"), (7003, "Stranger"), (7004, "Passerby") })
        {
            near.Register(id, name);
            near.NoteClass(id, "Gladiator");
        }

        near.LocalPlayerId = 7001;
        near.RegisterNpc(30500, 2300229); // Training Scarecrow
        near.RegisterNpc(30501, 2000000); // Punching Bag
        void Train(int from, int at, long amount, bool heal = false) => training.MeterRows.ApplyBatch(new Combat.Sources.CombatBatch(
            new[] { new Combat.DamageEvent(DateTime.Now.AddSeconds(-1), from, at, amount, IsHeal: heal, Skill: "Rending Blow"), new Combat.DamageEvent(DateTime.Now, from, at, amount, IsHeal: heal, Skill: "Rending Blow") }, Array.Empty<Combat.Sources.AvoidEvent>(), Array.Empty<Combat.Sources.KillEvent>()));
        string Shown() => string.Join(" ", training._rows.OrderBy(r => r.ObjectId).Select(r => $"{r.Name}={r.Damage}"));
        Train(7001, 30500, 1000);
        Train(7002, 30500, 2000);
        Train(7003, 30500, 3000);
        Train(7003, 30501, 500);
        Train(7003, 7003, 50, heal: true);
        Train(7004, 30410, 4000);
        string alone = Shown();
        near.NoteParty(new[] { "Myself", "Friend" }, DateTime.Now);
        training.RefreshRows();
        string grouped = Shown();
        training.ForceFullRefresh = true;
        training.RefreshRows();
        string rescanned = Shown();
        training.ForceFullRefresh = false;
        training._showDummyStrangers = true;
        training.RefreshRows();
        string everybody = Shown();
        training._showDummyStrangers = false;
        training.RefreshRows();
        Check($"at the training dummy strangers are left out ({alone} | {grouped} | {everybody})", alone == "Myself=2000 Passerby=8000" && grouped == "Myself=2000 Friend=4000 Passerby=8000"
            && rescanned == grouped && everybody == "Myself=2000 Friend=4000 Stranger=7000 Passerby=8000" && Shown() == grouped && training._aggregator.Events.Count == 12);
        training.Stop();

        // closed by hand in the middle of an instance: the next start knows the players again, its list is empty as after every normal start
        string closed = Path.Combine(dataDir, "closed.aiondps");
        next._aggregator.IngestEvents(new[] { new Combat.DamageEvent(DateTime.Now, 7180, 30410, 1234, IsHeal: false, Skill: "Rending Blow") });
        next.Stop(closed);
        var reopened = new Ui.AppCore();
        reopened.TrayUpdates.TryRestoreRestartSnapshot(closed);
        Check("closed by hand and started again, the players keep their names and the list is empty",
            ((Aion2.Aion2EntityDirectory)reopened._liveSource!.Entities).NameFor(7180) == "Somebody" && reopened._aggregator.Events.Count == 0);
        reopened.Stop();
        core.Stop(closed);
        Check("the end of a restart leaves alone what the restart saved", !File.Exists(closed));
        Check("the core stops again", true);
        bool ownFolder = DebugRecording.FolderPath.StartsWith(dataDir, StringComparison.OrdinalIgnoreCase);
        Check("with a data folder of its own the recordings lie in it", ownFolder);
        if (ownFolder)
        {
            // the program ends in the middle of its work: more than the writer's buffer holds, and no second has passed since the last flush
            DebugRecording.Enabled = true;
            for (uint i = 0; i < 100; i++)
            {
                DebugRecording.Add(new TcpSegment(DateTime.Now, "1.2.3.4:13328", "10.0.0.2:5000", i, new byte[1400], true));
            }

            Thread.Sleep(300);
            string recording = DebugRecording.CurrentPath!;
            AppDomain.CurrentDomain.ProcessExit += (_, _) => // comes after the recording's own handler
            {
                using var written = new StreamReader(new FileStream(recording, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
                Check("the end of the program closes the recording: its last line is whole", written.ReadToEnd().EndsWith('\n'));
                Console.WriteLine(ok ? "aion2-core-check: ALL CHECKS PASSED" : "aion2-core-check: FAILED");
                Environment.ExitCode = ok ? 0 : 1;
            };
        }

        Environment.Exit(1);
    }

    private static int OptionValue(string[] args, string name, int fallback)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out int value) ? value : fallback;
    }

    private const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;

    /// <summary>The program's core fed with a recording up to the moment with most events: the real rows for a picture.</summary>
    internal static Ui.AppCore PlayToPeak(string path, int tickSeconds = 2)
    {
        var scout = Play(path, tickSeconds, int.MaxValue, _ => { });
        scout.Source.Dispose();
        return Play(path, tickSeconds, scout.PeakTick, _ => { }).Window;
    }

    /// <summary>A window fed with the recording up to tick <paramref name="stopAtTick"/>; also the tick at which the list of events was longest
    /// (a map change empties it, so the end of a recording is rarely the interesting part).</summary>
    private static (Ui.AppCore Window, Aion2PacketCombatSource Source, int PeakTick, int PeakCount, long Segments) Play(string path, int tickSeconds, int stopAtTick, Action<string> say)
    {
        var type = typeof(Ui.AppCore);
        var window = new Ui.AppCore();
        // The constructor starts the real capture; this run reads the recording only.
        (type.GetField("_liveSource", Flags)!.GetValue(window) as IDisposable)?.Dispose();
        var source = new Aion2PacketCombatSource(Aion2Protocol.Load());
        type.GetField("_source", Flags)!.SetValue(window, source);
        type.GetField("_liveSource", Flags)!.SetValue(window, source);
        var tick = type.GetMethod("OnPollTimerTick", Flags)!;
        var aggregator = type.GetField("_aggregator", Flags)!.GetValue(window)!;
        var events = (System.Collections.IList)aggregator.GetType().GetProperty("Events")!.GetValue(aggregator)!;

        DateTime bucketStart = DateTime.MinValue;
        long segments = 0;
        int ticks = 0, peakTick = 0, peak = 0;
        void Tick()
        {
            tick.Invoke(window, new object?[] { null, EventArgs.Empty });
            ticks++;
            if (events.Count > peak)
            {
                peak = events.Count;
                peakTick = ticks;
            }
        }

        foreach (TcpSegment segment in SegmentRecording.Read(path))
        {
            bool fromServer = segment.Source.EndsWith(":" + ServerPort, StringComparison.Ordinal);
            if (!fromServer && !segment.Destination.EndsWith(":" + ServerPort, StringComparison.Ordinal))
            {
                continue;
            }

            segments++;
            source.Ingest(segment with { FromServer = fromServer });
            if (bucketStart == DateTime.MinValue)
            {
                bucketStart = segment.Timestamp;
            }
            else if ((segment.Timestamp - bucketStart).TotalSeconds >= tickSeconds)
            {
                Tick();
                bucketStart = segment.Timestamp;
                if (ticks >= stopAtTick)
                {
                    return (window, source, peakTick, peak, segments);
                }
            }
        }

        Tick();
        return (window, source, peakTick, peak, segments);
    }

    private static int CheckRecording(string path, int maxTargets, int tickSeconds, Action<string> say)
    {
        say($"=== {Path.GetFileName(path)} ({new FileInfo(path).Length / 1048576.0:F1} MB)");
        var type = typeof(Ui.AppCore);
        var load = Stopwatch.StartNew();
        var scout = Play(path, tickSeconds, int.MaxValue, say);
        scout.Source.Dispose();
        if (scout.PeakCount == 0)
        {
            say("no combat events in this recording, nothing to compare");
            return 0;
        }

        // Second pass: stop where the list was longest.
        var (window, source, _, _, segments) = Play(path, tickSeconds, scout.PeakTick, say);
        var refresh = type.GetMethod("RefreshRows", Flags)!;
        var rows = (System.Collections.Generic.IEnumerable<Ui.PlayerRow>)type.GetField("_rows", Flags)!.GetValue(window)!;
        var aggregator = type.GetField("_aggregator", Flags)!.GetValue(window)!;
        var events = (System.Collections.IList)aggregator.GetType().GetProperty("Events")!.GetValue(aggregator)!;
        say($"loaded: {segments} segments up to the longest stay, {events.Count} events in {load.Elapsed.TotalSeconds:F1} s (two passes), heap {GC.GetTotalMemory(true) / 1048576.0:F0} MB");

        // The entries of the target list: "All" has no tag; the others carry target and, for a numbered run, its window.
        System.Windows.Controls.ComboBox filter = window.MobBossFilter;
        var items = filter.Items.OfType<System.Windows.Controls.ComboBoxItem>().ToList();
        var allItem = items.FirstOrDefault(i => i.Tag is null);
        var picked = items.Where(i => i.Tag is not null).Take(maxTargets).ToList();
        say($"target list: {items.Count - (allItem is null ? 0 : 1)} entries, {picked.Count} checked");

        var modeField = type.GetField("_mode", Flags)!;
        var modeType = modeField.FieldType;
        var forceFull = type.GetProperty("ForceFullRefresh", Flags)!;
        long Slot(Func<object?> body)
        {
            // best of three: the first run pays for the JIT and the caches
            long best = long.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                var watch = Stopwatch.StartNew();
                body();
                best = Math.Min(best, watch.ElapsedTicks);
            }

            return best * 1000 / Stopwatch.Frequency;
        }

        var snapshotProps = new[] { "Damage", "Dps", "Healing", "Absorbed", "DamageTaken", "IsEstimated", "Deaths", "Rank", "SharePercent", "FillPercent", "AbsorbedFillPercent", "Name", "ClassName", "Faction", "ShareDisplay", "TakenDisplay", "RateOrHealDisplay", "TotalOrTakenCompact" };
        var props = snapshotProps.Select(n => typeof(Ui.PlayerRow).GetProperty(n)!).ToArray();
        List<string> Snapshot() => rows.OrderBy(r => r.ObjectId).Select(r => r.ObjectId + "|" + string.Join("|", props.Select(p => Format(p.GetValue(r))))).ToList();

        int differing = 0;
        say("view | rows | differ | ms now | ms rescan");
        foreach (string mode in new[] { "Damage", "Heal", "Taken", "All", "AllCompact" })
        {
            var choices = new List<(string Name, System.Windows.Controls.ComboBoxItem? Item)>();
            choices.Add(("all targets", allItem));
            choices.AddRange(picked.Select(i => ($"{i.Content}", (System.Windows.Controls.ComboBoxItem?)i)));

            foreach (var (name, item) in choices)
            {
                modeField.SetValue(window, Enum.Parse(modeType, mode));
                filter.SelectedItem = item ?? allItem; // fires the window's own selection handler
                forceFull.SetValue(window, false);
                refresh.Invoke(window, null);
                long nowMs = Slot(() => refresh.Invoke(window, null));
                var fast = Snapshot();
                forceFull.SetValue(window, true);
                refresh.Invoke(window, null);
                long fullMs = Slot(() => refresh.Invoke(window, null));
                var full = Snapshot();
                forceFull.SetValue(window, false);

                int different = fast.Count != full.Count ? Math.Max(fast.Count, full.Count) : fast.Zip(full).Count(pair => pair.First != pair.Second);
                string label = $"{mode} / {Truncate(name, 38)}";
                say($"{label,-56} | {fast.Count,4} | {different,6} | {nowMs,6} | {fullMs,9}");
                if (different > 0)
                {
                    differing++;
                    foreach (string line in DescribeDifferences(fast, full).Take(4))
                    {
                        say("    " + line);
                    }
                }
            }
        }

        modeField.SetValue(window, Enum.Parse(modeType, "Damage"));
        source.Dispose();
        return differing;
    }

    private static string Format(object? value) => value switch
    {
        double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        null => "null",
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };

    private static string Truncate(string text, int length) => text.Length <= length ? text : text[..length];

    private static IEnumerable<string> DescribeDifferences(List<string> fast, List<string> full)
    {
        var byId = full.ToDictionary(l => l.Split('|')[0]);
        foreach (string line in fast)
        {
            string id = line.Split('|')[0];
            if (!byId.TryGetValue(id, out string? other))
            {
                yield return $"row {id} only in the meter's list";
            }
            else if (other != line)
            {
                yield return $"row {id}: meter  {line}";
                yield return $"        rescan {other}";
            }
        }

        foreach (string id in byId.Keys.Except(fast.Select(l => l.Split('|')[0])))
        {
            yield return $"row {id} only in the rescan";
        }
    }
}
