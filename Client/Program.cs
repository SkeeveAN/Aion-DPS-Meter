using System.IO;
using System.Runtime.InteropServices;
using AionDPS.Combat;
using AionDPS.Data;
using Velopack;

namespace AionDPS;

/// <summary>
/// Entry point: the meter window (no arguments), the self-check suite, and the Aion 2 tools
/// (recorder, replay, live and upload dry runs).
///
/// Everything the meter knows comes from Aion 2's network traffic, read passively through the Npcap
/// driver (see Aion2/). There is no access to the game process.
/// </summary>
internal static class Program
{
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    /// <summary>
    /// The meter window needs admin rights for the packet capture, and the manifest no longer
    /// demands them (see app.manifest): a plain start re-launches itself through the "runas" verb -
    /// the UAC prompt - and this instance ends. Only for a plain start: the command-line modes
    /// (selftest, recording, replays) run as they were started, and Velopack's hook runs never get
    /// here. Declining the prompt simply ends the meter, as the old manifest did.
    /// </summary>
    private static bool RelaunchElevatedIfNeeded(string[] args)
    {
        if (args.Length > 0)
        {
            return false;
        }

        using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
        {
            if (new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            {
                return false;
            }
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true,
                Verb = "runas",
            });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // UAC prompt declined: nothing to start.
        }

        return true;
    }

    [STAThread] // required for WPF (Ui/AppCore) -- Clipboard, drag-move etc. need the STA apartment.
    private static void Main(string[] args)
    {
        // The csproj builds this as WinExe (no automatic console), specifically so the GUI doesn't
        // pop up an empty terminal window next to the meter - found by the user. The CLI modes
        // (selftest/chatlog) still need visible Console.WriteLine output when launched from an
        // existing shell, so attach to whichever console started this process, if any; a no-op
        // when there is none.
        //
        // No arguments opens the GUI, always -- per the user: the installed exe should show the
        // meter with no parameters, and the CLI is what needs one. The rule therefore does not
        // depend on how the process was started: the installer's shortcuts (Velopack creates them
        // with no arguments), a double-click, and "Aion DPS" typed in a shell all open the
        // window.
        AttachConsole(AttachParentProcess);

        // Must run before anything else, and before any window exists: this is what handles
        // Velopack's own install/update/uninstall hook arguments, which the updater passes to a
        // freshly-swapped build. Getting a meter window on screen in those runs instead of doing
        // the hook's job is exactly how a self-updating app breaks its own update.
        //
        // No manual shortcut handling here on purpose: Velopack.Windows.Shortcuts is explicitly
        // marked obsolete ("Desktop and StartMenuRoot shortcuts are now created and removed
        // automatically when your app is installed / uninstalled"), and upstream issue #67
        // ("Shortcuts not updated when --packTitle or application icon changes", fixed by PR
        // #165) covers exactly the symptom the user reported (Start Menu still showing the old
        // app icon after an in-place update) -- already handled by Velopack itself on the 1.2.0
        // this project packs with (see AionDpsMeter's release.yml). If it recurs, suspect Windows'
        // own shell icon cache (a stale bitmap cached against the unchanged .lnk file) or a
        // locally installed build old enough to predate that upstream fix, not a gap here.
        VelopackApp.Build().Run();

        if (RelaunchElevatedIfNeeded(args))
        {
            return;
        }

        if (args.Length > 0 && args[0] == "selftest")
        {
            bool ok = SelfCheck.Run();
            Console.WriteLine(ok ? "\n[selftest] ALL CHECKS PASSED" : "\n[selftest] SOME CHECKS FAILED");
            Environment.Exit(ok ? 0 : 1);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-record")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS aion2-record <out.jsonl> [port[,port...]]");
                Console.WriteLine("  Records the raw TCP payloads exchanged with the Aion 2 game server (Npcap,");
                Console.WriteLine("  passive) into a JSON-lines file for protocol calibration - see");
                Console.WriteLine("  assets/aion2/protocol/opcodes.json. Without ports, every TCP stream is");
                Console.WriteLine("  recorded; type stop + Enter to end.");
                return;
            }

            // "--points": the recorder with debug points (see RunAion2RecordMode)
            string[] positional = args.Skip(1).Where(a => a != "--points").ToArray();
            RunAion2RecordMode(positional[0], positional.Length > 1 ? positional[1] : null, args.Contains("--points"));
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-opcode-census")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS aion2-opcode-census <recording.jsonl>... [--port=13328]");
                Console.WriteLine("  Replays recordings and lists the opcodes of the frames that the project neither documents nor decodes (what the recorder's debug points would beep for). No window.");
                return;
            }

            RunAion2OpcodeCensus(args.Skip(1).Where(a => !a.StartsWith("--port=", StringComparison.Ordinal)).ToArray(),
                args.Where(a => a.StartsWith("--port=", StringComparison.Ordinal)).Select(a => int.Parse(a[7..])).DefaultIfEmpty(13328).First());
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-view-check")
        {
            // aion2-view-check <recording.jsonl>...: the list's views from a real recording, the meter's way against a full rescan
            ViewCheck.Run(args);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-core-check")
        {
            ViewCheck.RunCoreCheck();
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-livemeter-picture")
        {
            // aion2-livemeter-picture <recording.jsonl> <out.png> [--look Compact|Chips|Own]: the live meter widget with the rows of a real recording
            ViewCheck.RunLiveMeterPicture(args);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-stagger-check")
        {
            // aion2-stagger-check <recording.jsonl>...: how much of each boss's stagger bar the attribution credits to players
            StaggerCheck.Run(args);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-session-sim")
        {
            // aion2-session-sim <recording.jsonl>: stay, change the map, fight, change back - what the list and the session menu show at each step
            SessionSim.Run(args);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-profile-upload")
        {
            // aion2-profile-upload <recording> <data-folder copy> <names> [--send]: puts the profile of looked-at players online after the fact
            ProfileUploadTool.Run(args);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-stress")
        {
            // aion2-stress [duel|raid] [stages, comma separated]: made-up game traffic through the real decoder and window logic
            StressTest.Run(args);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-ui-test")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS aion2-ui-test <recording.jsonl> [server-port]");
                Console.WriteLine("  Runs the REAL meter window logic (never shown) on a recording: plays part of it, presses");
                Console.WriteLine("  Clear (the red X), plays on, and prints how many rows the list has at each stage.");
                return;
            }

            RunAion2UiTestMode(args[1], args.Length > 2 ? int.Parse(args[2]) : 13328);
            return;
        }

        if (args.Length > 0 && args[0] == "render-bossoverlay")
        {
            RunRenderBossOverlayMode(args.Length > 1 ? args[1] : "bossoverlay.png", args.Length > 2 ? int.Parse(args[2]) : 0);
            return;
        }

        if (args.Length > 1 && args[0] == "render-drops")
        {
            var dropsApp = new System.Windows.Application();
            var dropsSettings = Ui.MeterSettings.Load();
            if (dropsSettings.Language.Length > 0)
            {
                Ui.LocalizationManager.Instance.Language = dropsSettings.Language;
            }

            Ui.ThemeManager.Apply(dropsApp, dropsSettings);
            Ui.AppCore.Headless = true;
            dropsApp.Resources.MergedDictionaries.Add((System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
            Ui.NewsWindow.RenderDrops(args[1]);
            Console.WriteLine("render-drops: wrote " + args[1]);
            return;
        }

        if (args.Length > 1 && args[0] == "render-ownrows")
        {
            RunRenderOwnRowsMode(args[1], Environment.GetEnvironmentVariable("AIONDPS_TEMPLATE") is { Length: > 0 } fromEnv ? fromEnv : Ui.OverlayTemplate.DefaultText);
            return;
        }

        if (args.Length > 1 && args[0] == "render-themeeditor")
        {
            RunRenderThemeEditorMode(args[1]);
            return;
        }

        if (args.Length > 1 && args[0] == "render-assist")
        {
            RunRenderAssistMode(args[1], args.Length > 2 ? args[2] : "");
            return;
        }

        if (args.Length > 0 && args[0] == "data-refresh")
        {
            // One run of the data delivery against the server (no window): AIONDPS_DATA_DIR = where the files go, AIONDPS_SHIPPED_DIR = another folder as the shipped set (both for tests).
            var outcome = Update.DataUpdateClient.RefreshAsync().GetAwaiter().GetResult();
            Console.WriteLine($"data-refresh: reached {outcome.Reached}, taken {outcome.Taken}, dropped {outcome.Removed}, failed {outcome.Failed}");
            return;
        }

        if (args.Length > 2 && args[0] == "render-updatewindow")
        {
            RunRenderUpdateWindowMode(args[1], args[2], args.Length > 3 ? args[3] : "");
            return;
        }

        if (args.Length > 1 && args[0] == "render-checklist")
        {
            RunRenderChecklistMode(args[1], args.Length > 2 ? args[2] : "");
            return;
        }

        if (args.Length > 1 && args[0] == "render-loot")
        {
            RunRenderLootMode(args[1], args.Length > 2 ? args[2] : "");
            return;
        }

        if (args.Length > 1 && args[0] == "render-statcalc")
        {
            RunRenderStatCalcMode(args[1], args.Length > 2 && args[2] == "expert", args.Length > 3 ? args[3] : "");
            return;
        }

        if (args.Length > 1 && args[0] == "render-gearcalc")
        {
            RunRenderGearCalcMode(args[1], args.Length > 2 ? args[2] : "", args.Length > 3 ? args[3] : "", args.Length > 4 && args[4] == "saved");
            return;
        }

        if (args.Length > 1 && args[0] == "render-attributes")
        {
            RunRenderAttributesMode(args[1], args.Length > 2 && args[2] == "stats", args.Length > 3 ? args[3] : "");
            return;
        }

        if (args.Length > 0 && args[0] == "render-network")
        {
            RunRenderNetworkMode(args.Length > 1 ? args[1] : "network.png", args.Length > 2 ? int.Parse(args[2]) : 2);
            return;
        }

        if (args.Length > 0 && args[0] == "render-combatoverlay")
        {
            RunRenderCombatOverlayMode(args.Length > 1 ? args[1] : "combatoverlay.png", args.Length > 2 ? args[2] : "live", args.Length > 3 ? int.Parse(args[3]) : 2);
            return;
        }

        if (args.Length > 0 && args[0] == "render-replay")
        {
            RunRenderReplayMode(args.Length > 1 ? args[1] : "replay.png", args.Length > 2 ? double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 14.0, args.Length > 3 ? int.Parse(args[3]) : 1);
            return;
        }

        if (args.Length > 0 && args[0] == "render-tool")
        {
            Ui.ToolRender.Run(args.Length > 1 ? args[1] : "tool.png", args.Length > 2 ? args[2] : "tools");
            return;
        }

        if (args.Length > 3 && args[0] == "render-fights")
        {
            Ui.FightsRender.Run(args[1], args[2], args[3], args.Length > 4 ? args[4] : "list");
            return;
        }

        if (args.Length > 0 && args[0] == "render-privacy")
        {
            Ui.PrivacyRender.Run(args.Length > 1 ? args[1] : "privacy.png", args.Length > 2 ? args[2] : "dialog");
            return;
        }

        if (args.Length > 0 && args[0] == "render-messagebox")
        {
            RunRenderMessageBoxMode(args.Length > 1 ? args[1] : "messagebox.png");
            return;
        }

        if (args.Length > 2 && args[0] == "render-farmview")
        {
            RunRenderFarmView(args[1], args[2], args.Length > 3 ? args[3] : null);
            return;
        }

        if (args.Length > 1 && args[0] == "render-designer-button")
        {
            var app = new System.Windows.Application();
            app.Resources.MergedDictionaries.Add((System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
            Ui.LocalizationManager.Instance.Language = Environment.GetEnvironmentVariable("AIONDPS_LANG") ?? "de";
            Ui.ThemeManager.Apply(app, Ui.MeterSettings.Load());
            Ui.AppCore.Headless = true;
            Ui.ToolRender.RenderDesignerButton(args[1]);
            Environment.Exit(0);
        }

        if (args.Length > 1 && args[0] == "render-overlay-settings")
        {
            var app = new System.Windows.Application();
            app.Resources.MergedDictionaries.Add((System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
            Ui.LocalizationManager.Instance.Language = Environment.GetEnvironmentVariable("AIONDPS_LANG") ?? "de";
            Ui.ThemeManager.Apply(app, Ui.MeterSettings.Load());
            Ui.AppCore.Headless = true;
            Ui.ToolRender.RenderOverlaySettings(args[1], args.Length > 2 ? args[2] : Ui.OverlayPlaces.BossHp);
            Console.WriteLine("render-overlay-settings: wrote " + args[1]);
            Environment.Exit(0);
        }

        if (args.Length > 1 && args[0] == "render-designer-panel")
        {
            RunRenderDesignerPanel(args[1], args.Length > 2 ? args[2] : "meter"); // the right-click panel of the overlay designer (no window)
            return;
        }

        if (args.Length > 1 && args[0] == "render-farmmap")
        {
            RunRenderFarmMap(args[1], args.Skip(2).ToArray()); // the farm map pictures of the saved character (no window)
            return;
        }

        if (args.Length > 0 && args[0] == "render-settings")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS render-settings <out.png> [Interface|Capture|Hotkeys|Timetable|Updates]");
                Console.WriteLine("  Draws the Settings window's content into a picture; no window is ever shown.");
                return;
            }

            RunRenderSettingsMode(args[1], args.Length > 2 ? args[2] : "Interface");
            return;
        }

        if (args.Length > 0 && args[0] == "render-character")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS render-character <out.png> [character|equipment|arcana|skills|board|species]");
                Console.WriteLine("  Draws the saved character's profile window into a picture; no window is ever shown.");
                return;
            }

            RunRenderCharacterMode(args[1], args.Length > 2 ? args[2] : "equipment");
            return;
        }

        if (args.Length > 0 && args[0] == "render-compare")
        {
            RunRenderCompareMode(args.Length > 1 ? args[1] : "compare.png", args.Length > 2 ? args[2] : null);
            return;
        }

        if (args.Length > 0 && args[0] == "render-details")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS render-details <out.png> [skills|rotation|buffs|taken]");
                Console.WriteLine("  Draws a player's details window with sample hits into a picture; no window is shown.");
                return;
            }

            RunRenderDetailsMode(args[1], args.Length > 2 ? args[2] : "skills");
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-upload-dryrun")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS aion2-upload-dryrun <recording.jsonl> [server-name] [server-port] [--send Boss@HH:mm ...]");
                Console.WriteLine("  Plays a recording through the meter's own window logic (no window is shown), then builds the");
                Console.WriteLine("  upload for every boss it recognised and prints it. Nothing is sent - unless --send names bosses");
                Console.WriteLine("  by name and UTC start minute (Thamon@15:14): exactly those fights are uploaded, to catch up on");
                Console.WriteLine("  runs that never went online.");
                return;
            }

            int sendAt = Array.IndexOf(args, "--send");
            string[] positional = sendAt >= 0 ? args[..sendAt] : args;
            RunAion2UploadDryRun(args[1], positional.Length > 2 ? positional[2] : "Europe - Kaisinel", positional.Length > 3 ? int.Parse(positional[3]) : 13328,
                sendAt >= 0 ? args[(sendAt + 1)..] : Array.Empty<string>());
            return;
        }

        if (args.Length > 1 && args[0] == "compare-online")
        {
            // Loads a public fight of aiondps.com the way the comparison window does and prints what it read (one GET each for the fight and every player).
            long id = History.CompareModel.EncounterIdOf(args[1]) ?? throw new ArgumentException("not an aiondps.com fight address");
            var fight = History.CompareModel.FetchFightAsync(id).GetAwaiter().GetResult();
            if (fight is null)
            {
                Console.WriteLine("compare-online: the fight could not be loaded");
                return;
            }

            Console.WriteLine($"compare-online: #{fight.EncounterId} {fight.BossName}, {fight.DurationSeconds:0.0} s, {fight.Players.Count} players");
            foreach (var player in fight.Players)
            {
                var entry = History.CompareModel.FetchEntryAsync(fight, player).GetAwaiter().GetResult();
                Console.WriteLine(entry is null
                    ? $"  {player.Name}: not loaded"
                    : $"  {entry.Player} ({entry.ClassName}) CP {entry.CombatPower}: {entry.TotalDamage:N0} dmg, {entry.Dps:N0} DPS, {entry.Skills.Count} skills, top {entry.Skills.FirstOrDefault()?.Skill} {entry.Skills.FirstOrDefault()?.Total:N0}, {entry.Buffs?.Count ?? 0} effects");
            }

            return;
        }

        if (args.Length > 1 && args[0] == "aion2-log-check")
        {
            RunAion2LogCheck(args[1], args.Length > 2 ? int.Parse(args[2]) : 13328);
            return;
        }

        if (args.Length > 1 && args[0] == "aion2-preset-check")
        {
            // aion2-preset-check <recording.jsonl> [more recordings...] [--store=<character file>]: the presets of every character that logs in; with --store the characters are read from and written to files like in the live tool
            string? store = args.FirstOrDefault(a => a.StartsWith("--store=", StringComparison.Ordinal))?[8..];
            RunAion2PresetCheck(args.Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray(), store, 13328);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-ui-live")
        {
            RunAion2UiLiveMode(args.Length > 1 ? int.Parse(args[1]) : 70);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-live")
        {
            RunAion2LiveMode(args.Length > 1 ? int.Parse(args[1]) : 20);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-skill-averages")
        {
            if (args.Length < 3)
            {
                Console.WriteLine("Usage: AionDPS aion2-skill-averages <out.json> <recording.jsonl> [more recordings...] [--port N]");
                Console.WriteLine("  Replays the recordings and writes the average hit of every skill (players' hits on monsters) to the table");
                Console.WriteLine("  the world boss estimate reads: assets/aion2/protocol/skill_hit_average.json. No game, no network, no window.");
                return;
            }

            RunAion2SkillAverages(args);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-character-selftest")
        {
            // only the character data checks (what is saved, and when, across a switch of character), no window
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            bool charOk = Combat.SelfCheckAion2.RunAion2CharacterStoreScenario() & Combat.SelfCheckAion2.RunAion2CharacterSwitchScenario() & Combat.SelfCheckNextCharacter.Run();
            Console.WriteLine(charOk ? "[selftest] CHARACTER CHECKS PASSED" : "[selftest] CHARACTER CHECKS FAILED");
            Environment.Exit(charOk ? 0 : 1);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-wallet-selftest")
        {
            // only the Kinah/AP ledger checks, no window
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            bool walletOk = Combat.SelfCheckWallet.Run();
            Console.WriteLine(walletOk ? "[selftest] WALLET CHECKS PASSED" : "[selftest] WALLET CHECKS FAILED");
            Environment.Exit(walletOk ? 0 : 1);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-stock-selftest")
        {
            // only the checks of the stock (list at login, sorts, moves), the crafting tool on top of it and the Kinah/AP ledger, no window
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            bool stockOk = Combat.SelfCheckStock.Run() & Combat.SelfCheckCraft.Run() & Combat.SelfCheckWallet.Run();
            Console.WriteLine(stockOk ? "[selftest] STOCK CHECKS PASSED" : "[selftest] STOCK CHECKS FAILED");
            Environment.Exit(stockOk ? 0 : 1);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-buff-selftest")
        {
            // only the buff-upload check, no window (the full selftest builds overlays)
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            bool buffOk = Combat.SelfCheckBuffUpload.Run();
            Console.WriteLine(buffOk ? "[selftest] BUFF CHECKS PASSED" : "[selftest] BUFF CHECKS FAILED");
            Environment.Exit(buffOk ? 0 : 1);
            return;
        }

        if (args.Length > 2 && args[0] == "aion2-buff-dump")
        {
            Combat.BuffDump.Run(args[1], args[2], 13328, args.Length > 3 ? args[3] : null);
            return;
        }

        if (args.Length > 1 && args[0] == "aion2-sitestats")
        {
            // aion2-sitestats <name> [server]: the runs aiondps.com holds for a character (a lookup of the exact name; for tests)
            var siteRuns = Upload.RunStatsClient.Fetch(args[1], args.Length > 2 ? args[2] : "").GetAwaiter().GetResult();
            Console.WriteLine(siteRuns is null ? "aion2-sitestats: nothing found" : $"aion2-sitestats: {siteRuns.Count} fights in {siteRuns.Select(r => r.Instance).Distinct().Count()} instances, {siteRuns.Select(r => r.Boss).Distinct().Count()} bosses");
            foreach (var g in (siteRuns ?? new()).GroupBy(r => r.Instance).OrderByDescending(g => g.Count()).Take(8))
            {
                Console.WriteLine($"  {g.Key}: {g.Count()} fights, {g.Select(r => r.Boss).Distinct().Count()} bosses");
            }

            return;
        }

        if (args.Length > 1 && args[0] == "aion2-history-add")
        {
            // aion2-history-add <stays.json>: puts the stays and the Kinah/AP rows of an aion2-history output into the fight history database (for tests; AIONDPS_DATA_DIR picks the folder)
            var added = System.Text.Json.JsonSerializer.Deserialize<History.HistoryBuilder.ChildResult>(File.ReadAllText(args[1]));
            Console.WriteLine($"aion2-history-add: {History.WalletLog.AddHistoric(added?.Wallet ?? new(), added?.WalletNames ?? new())} Kinah/AP row(s) added");
            History.GameLog.AddHistoric(added?.Characters ?? new());
            var stayList = added?.Stays ?? new();
            History.FightHistory.Add(stayList);
            Console.WriteLine($"aion2-history-add: {stayList.Count} stay(s), {added?.Characters.Count ?? 0} look(s); {History.FightHistory.All(Array.Empty<History.SessionInfo>()).Count} in the history");
            Aion2.Aion2Tickets.EnablePersistence();
            Aion2.Aion2FieldBosses.EnablePersistence();
            History.GameLog.WriteCharacters();
            History.GameLog.WriteBosses();
            History.GameLog.Maintain();
            var lastKnown = History.GameLog.LastKnownCharacter();
            Console.WriteLine($"aion2-history-add: log written; last known character {(lastKnown is null ? "none" : lastKnown.Name + " level " + lastKnown.Level + ", " + lastKnown.Tickets.Count + " counters")}");
            return;
        }

        if (args.Length > 2 && args[0] == "aion2-history")
        {
            // aion2-history <recording.jsonl> <out.json> [own character]: the stays and boss fights of a recording as JSON (started by the program itself for the fight history)
            Environment.Exit(History.HistoryBuilder.RunChild(args[1], args[2], args.Length > 3 ? args[3] : null));
            return;
        }

        if (args.Length > 2 && args[0] == "aion2-boss-check")
        {
            RunAion2BossCheck(args[1], int.Parse(args[2]), args.Length > 3 ? int.Parse(args[3]) : 13328, args.Length > 4 ? args[4] : null);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-replay")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS aion2-replay <recording.jsonl> [server-port] [own-character-name]");
                Console.WriteLine("  Replays an aion2-record file through the same reassembly and decoder the live meter");
                Console.WriteLine("  uses and prints damage/heal per actor and per skill. No game, no network, no window.");
                return;
            }

            RunAion2ReplayMode(args[1], args.Length > 2 ? int.Parse(args[2]) : 13328, args.Length > 3 ? args[3] : null);
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-frame-dump")
        {
            if (args.Length < 3)
            {
                Console.WriteLine("Usage: AionDPS aion2-frame-dump <recording.jsonl> <opcode hex, e.g. 058a, or ffff for all> [max frames] [--port=13328] [--from=HH:mm:ss] [--to=HH:mm:ss]");
                Console.WriteLine("  Prints the frames of one opcode (ffff: every opcode) of a recording as hex (opcode as the decoder reads it), only those inside the time window when given. No window.");
                return;
            }

            int max = args.Skip(3).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).Select(int.Parse).DefaultIfEmpty(5).First();
            int port = args.Where(a => a.StartsWith("--port=", StringComparison.Ordinal)).Select(a => int.Parse(a[7..])).DefaultIfEmpty(13328).First();
            string? from = args.Where(a => a.StartsWith("--from=", StringComparison.Ordinal)).Select(a => a[7..]).FirstOrDefault();
            string? to = args.Where(a => a.StartsWith("--to=", StringComparison.Ordinal)).Select(a => a[5..]).FirstOrDefault();
            RunAion2FrameDump(args[1], Convert.ToInt32(args[2], 16), max, port, from, to);
            return;
        }

        if (args.Length > 1 && args[0] == "aion2-weekplan")
        {
            // aion2-weekplan <recording.jsonl> [minutes] [--port=13328]: replays a recording and prints the week plan of every character it logged in, as of the end of the recording. No window.
            int minutes = args.Skip(2).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).Select(int.Parse).DefaultIfEmpty(150).First();
            int weekPort = args.Where(a => a.StartsWith("--port=", StringComparison.Ordinal)).Select(a => int.Parse(a[7..])).DefaultIfEmpty(13328).First();
            Aion2.Aion2Tickets.Reset();
            var weekProtocol = Aion2.Protocol.Aion2Protocol.Load();
            using var weekSource = new Aion2.Aion2PacketCombatSource(weekProtocol);
            DateTime recordingEnd = DateTime.MinValue;
            foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(args[1]))
            {
                bool fromServer = segment.Source.EndsWith(":" + weekPort, StringComparison.Ordinal);
                if (!fromServer && !segment.Destination.EndsWith(":" + weekPort, StringComparison.Ordinal))
                {
                    continue;
                }

                recordingEnd = segment.Timestamp;
                weekSource.Ingest(segment with { FromServer = fromServer });
                weekSource.Poll(false);
            }

            string weekLanguage = "de";
            foreach (Aion2.TicketCharacter c in Aion2.Aion2Tickets.Snapshot())
            {
                var weekPlan = Aion2.WeekPlanner.Build(c, recordingEnd, minutes, npc => Aion2.Aion2FieldBosses.ServerStatusOf(npc, recordingEnd));
                Console.WriteLine($"{c.Name} (server {c.ServerId}) at {recordingEnd:ddd dd.MM. HH:mm}: data={weekPlan.HasData} collected={weekPlan.Claimed} waiting={weekPlan.Waiting} reset={weekPlan.Reset:ddd dd.MM. HH:mm} planned in {weekPlan.PlannedMinutes:0} min, final={weekPlan.Final}");
                foreach (Aion2.PlanRow row in weekPlan.Rows)
                {
                    string when = row.When is { } at ? at.ToString("ddd HH:mm") : row.State == Aion2.PlanState.Blocked ? row.Why : "now";
                    Console.WriteLine($"  {row.State,-8} {(row.Mission.Weekly ? "week" : "season"),-6} {row.Step.TextIn(weekLanguage)}: {row.Count}/{row.Target} +{row.Points} {(row.Passive ? "along" : row.With ? "with" : row.Minutes.ToString("0") + " min")} {when} -> {row.StandAfter}");
                }
            }

            return;
        }

        if (args.Length > 0 && args[0] == "aion2-position-check")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS aion2-position-check <recording.jsonl>... [--port=13328]");
                Console.WriteLine("  Replays recordings and, at every exact own position, compares the previous exact place and the middle of the entities around with it. No window.");
                return;
            }

            RunAion2PositionCheckMode(args.Skip(1).Where(a => !a.StartsWith("--port=", StringComparison.Ordinal)).ToArray(),
                args.Where(a => a.StartsWith("--port=", StringComparison.Ordinal)).Select(a => int.Parse(a[7..])).DefaultIfEmpty(13328).First());
            return;
        }

        if (args.Length > 1 && args[0] == "aion2-position-dump")
        {
            // every exact own position of a recording (time, x, y), to compare the map's mapping with a screenshot of the game's own map
            var protocol = Aion2.Protocol.Aion2Protocol.Load();
            using var source = new Aion2.Aion2PacketCombatSource(protocol);
            var directory = (Aion2.Aion2EntityDirectory)source.Entities;
            DateTime clock = DateTime.MinValue, lastBest = DateTime.MinValue;
            var hits = new Dictionary<int, (DateTime First, DateTime Last, int Count, long Sum)>();
            directory.Clock = () => clock;
            directory.PositionProbe += p => Console.WriteLine($"{p.Now:HH:mm:ss.fff} {p.X:0} {p.Y:0} z {(directory.PlayerHeight is { } h ? h.Z.ToString("0") : "-")}");
            directory.SpawnProbe += (now, x, y) => Console.WriteLine($"{now:HH:mm:ss.fff} SPAWN {x:0} {y:0} z {(directory.PlayerHeight is { } h ? h.Z.ToString("0") : "-")}");
            foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(args[1]))
            {
                bool fromServer = segment.Source.EndsWith(":13328", StringComparison.Ordinal);
                if (!fromServer && !segment.Destination.EndsWith(":13328", StringComparison.Ordinal))
                {
                    continue;
                }

                clock = segment.Timestamp;
                source.Ingest(segment with { FromServer = fromServer });
                var polled = source.Poll(false);
                foreach (var ev in polled.Damage.Where(e => !e.IsHeal))
                {
                    hits[ev.TargetObjectId] = hits.TryGetValue(ev.TargetObjectId, out var h) ? (h.First, ev.Timestamp, h.Count + 1, h.Sum + ev.Amount) : (ev.Timestamp, ev.Timestamp, 1, ev.Amount);
                }

                if (Environment.GetEnvironmentVariable("AIONDPS_BEST") == "1" && (clock - lastBest).TotalSeconds >= 2 && directory.BestPosition is { } best)
                {
                    lastBest = clock;
                    Console.WriteLine($"{clock:HH:mm:ss.fff} BEST {best.X:0} {best.Y:0} age {(clock - best.At).TotalSeconds:0.0}s");
                }
            }

            if (Environment.GetEnvironmentVariable("AIONDPS_BOSS") == "1")
            {
                foreach ((int bossId, _) in directory.KnownBosses())
                {
                    long highest = directory.HitPoints.HighestSeen(bossId) ?? 0;
                    var resets = directory.HitPoints.ResetsOf(bossId);
                    Console.WriteLine($"BOSS {bossId} {directory.MonsterNameFor(bossId)} highest {highest:N0} readings {directory.HitPoints.ReadingCounts().GetValueOrDefault(bossId)} resets [{string.Join(", ", resets.Select(r => r.ToString("HH:mm:ss")))}] hits {(hits.TryGetValue(bossId, out var hh) ? $"{hh.First:HH:mm:ss}-{hh.Last:HH:mm:ss} n={hh.Count} sum={hh.Sum:N0}" : "none")}");
                    var samples = directory.HitPoints.SamplesAround(bossId, DateTime.MinValue, DateTime.MaxValue);
                    DateTime lastShown = DateTime.MinValue;
                    foreach (var smp in samples)
                    {
                        if ((smp.At - lastShown).TotalSeconds >= 4)
                        {
                            lastShown = smp.At;
                            Console.WriteLine($"   {smp.At:HH:mm:ss} hp {smp.Hp:N0} ({(highest > 0 ? 100.0 * smp.Hp / highest : 0):0.0}%)");
                        }
                    }
                }
            }

            return;
        }

        if (args.Length > 2 && args[0] == "aion2-meter-data")
        {
            // aion2-meter-data <recording.jsonl> <out.json> [from HH:mm:ss] [to HH:mm:ss]: the totals of all sessions and, per boss, the last attempt of the instance (for the design picture of two meters)
            RunAion2MeterDataMode(args[1], args[2], args.Length > 3 ? TimeSpan.Parse(args[3]) : TimeSpan.Zero, args.Length > 4 ? TimeSpan.Parse(args[4]) : TimeSpan.FromDays(1));
            return;
        }

        if (args.Length > 2 && args[0] == "aion2-pet-check")
        {
            // aion2-pet-check <recording.jsonl> <character file copy> [pet id ...]: replays with the saved character restored and prints the pets' progress at the end
            using var petSource = new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load(), null, null, args[2]);
            var petDir = (Aion2.Aion2EntityDirectory)petSource.Entities;
            DateTime petClock = DateTime.MinValue;
            petDir.Clock = () => petClock;
            Console.WriteLine("before: " + string.Join(", ", petDir.LocalPetStates.Where(p => args.Skip(3).Select(int.Parse).Contains(p.PetId)).Select(p => $"{p.PetId} L{p.Level} {p.Progress}")) + $" (list {petDir.LocalPetStates.Count})");
            foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(args[1]))
            {
                bool fromServer = segment.Source.EndsWith(":13328", StringComparison.Ordinal);
                if (!fromServer && !segment.Destination.EndsWith(":13328", StringComparison.Ordinal))
                {
                    continue;
                }

                petClock = segment.Timestamp;
                petSource.Ingest(segment with { FromServer = fromServer });
                petSource.Poll(false);
            }

            Console.WriteLine("after:  " + string.Join(", ", petDir.LocalPetStates.Where(p => args.Skip(3).Select(int.Parse).Contains(p.PetId)).Select(p => $"{p.PetId} L{p.Level} {p.Progress}")) + $" (list {petDir.LocalPetStates.Count}, character {petDir.LocalCharacter?.Name})");
            return;
        }

        if (args.Length > 3 && args[0] == "aion2-ui-trace")
        {
            // aion2-ui-trace <recording.jsonl> <from HH:mm:ss> <to HH:mm:ss>: the real window logic (never shown), fed in recording time, printing what the meter shows every 2 s
            RunAion2UiTraceMode(args[1], TimeSpan.Parse(args[2]), TimeSpan.Parse(args[3]));
            return;
        }

        if (args.Length > 1 && args[0] == "aion2-speech")
        {
            // aion2-speech <recording.jsonl | texts.txt> [language]: what the voice output announces in a recording (every kind switched on), or each line of a text file, and behind a tab the spelling the
            // voice is given when it differs. Nothing is spoken.
            RunAion2SpeechMode(args[1], args.Length > 2 ? args[2] : "de");
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-pvp-check")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS aion2-pvp-check <recording.jsonl>... [--port=13328]");
                Console.WriteLine("  Replays recordings through the PvP alert watch (Abyss) and prints zone, own faction, the enemies in view and every alert. No window.");
                return;
            }

            RunAion2PvpCheckMode(args.Skip(1).Where(a => !a.StartsWith("--port=", StringComparison.Ordinal)).ToArray(),
                args.Where(a => a.StartsWith("--port=", StringComparison.Ordinal)).Select(a => int.Parse(a[7..])).DefaultIfEmpty(13328).First());
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-cube-check")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS aion2-cube-check <recording.jsonl>... [--port=13328]");
                Console.WriteLine("  Replays recordings and, for every Hidden Cube, tells how long it was in sight and for how many of those seconds the own position was current (what the approach sound needs). No window.");
                return;
            }

            RunAion2CubeCheckMode(args.Skip(1).Where(a => !a.StartsWith("--port=", StringComparison.Ordinal)).ToArray(),
                args.Where(a => a.StartsWith("--port=", StringComparison.Ordinal)).Select(a => int.Parse(a[7..])).DefaultIfEmpty(13328).First());
            return;
        }

        if (args.Length > 0 && args[0] == "aion2-stock-check")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS aion2-stock-check <recording.jsonl> [server-port]");
                Console.WriteLine("  Replays a recording through the decoder and prints what the crafting tool would count: inventory, character storage, account storage. No window.");
                return;
            }

            RunAion2StockCheckMode(args[1], args.Length > 2 ? int.Parse(args[2]) : 13328);
            return;
        }

        if (args.Length > 0 && args[0] == "render-craft")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS render-craft <out.png> [recording.jsonl] [language]");
                Console.WriteLine("  Draws the crafting tool (page, overlay, configuration) with a made-up plan and the stock of a recording into one picture. No window is shown; set AIONDPS_DATA_DIR to a throw-away folder.");
                return;
            }

            RunRenderCraftMode(args[1], args.Length > 2 ? args[2] : "", args.Length > 3 ? args[3] : "");
            return;
        }

        if (args.Length > 0 && args[0] == "settings-dirty-check")
        {
            RunSettingsDirtyCheckMode();
            return;
        }

        if (args.Length > 0 && args[0] == "render-petmap")
        {
            RunRenderPetMapMode(args.Length > 1 ? args[1] : "petmap.png", args.Length > 2 ? args[2] : "verteron", args.Length > 4 ? double.Parse(args[3]) : -215789, args.Length > 4 ? double.Parse(args[4]) : 262953, args.Length > 5 && args[5] == "guards");
            return;
        }

        if (args.Length > 0 && args[0] == "render-petfarm")
        {
            RunRenderPetFarmMode(args.Length > 1 ? args[1] : "petfarm.png");
            return;
        }

        if (args.Length > 2 && args[0] == "render-shop-cards")
        {
            RunRenderShopCardsMode(args[1], args[2]);
            return;
        }

        if (args.Length > 0 && args[0] == "petfarm-read")
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: AionDPS petfarm-read <screenshot.png> [language]");
                Console.WriteLine("  Finds the red target plate in a picture, reads its name and says which pet it leads to. No window, nothing saved.");
                return;
            }

            RunPetFarmReadMode(args[1], args.Length > 2 ? args[2] : "de");
            return;
        }

        if (args.Length == 0 || args[0] == "gui")
        {
            // A second meter would capture the same traffic twice: bring the running one forward instead.
            if (!SingleInstance.TryBecomeFirst())
            {
                return;
            }

            // No App.xaml on purpose: an ApplicationDefinition item would generate its own Main
            // and collide with this one. Building System.Windows.Application by hand keeps the
            // console entry points and the GUI in the same exe without fighting over program entry.
            var app = new System.Windows.Application();
            CrashLog.Hook(app); // crash.log in the data folder: what an unhandled error was, for the next report
            // A screen reader, an overlay or a capture tool that reads the window through UI Automation
            // can ask a list item for its name just after the row behind it was replaced; WPF's own
            // ItemAutomationPeer.GetNameCore then throws a NullReferenceException from inside layout
            // (seen with v0.10.5: the meter closed with "konnte nicht starten"). It only concerns what
            // the accessibility tree reports, so it is skipped instead of ending the meter.
            app.DispatcherUnhandledException += (_, e) =>
            {
                if (CrashLog.IsRenderThreadFailure(e.Exception))
                {
                    e.Handled = true; // a graphics driver reset (see CrashLog): not worth ending the meter for
                    return;
                }

                if (e.Exception is NullReferenceException && e.Exception.StackTrace?.Contains("AutomationPeer", StringComparison.Ordinal) == true)
                {
                    e.Handled = true;
                    return;
                }

                // Every other error of a window, a timer tick or an event handler: noted in crash.log (see CrashLog.Hook) and skipped. The meter is a
                // helper next to a game; a failed refresh of one widget must not take the whole program, the running fight and the unsent uploads with it.
                // Only running out of memory still ends it: nothing can go on from there.
                if (e.Exception is not OutOfMemoryException)
                {
                    e.Handled = true;
                }
            };
            try
            {
                // Before the first window exists: every window's brushes resolve through the
                // theme dictionary this merges in (see Ui/ThemeManager). Shared.xaml is
                // theme-independent (DynamicResource brush refs only) and merged once here so any
                // window can reference its styles (e.g. ShareBar) via StaticResource without
                // redefining them.
                app.Resources.MergedDictionaries.Add(
                    (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
                Ui.MeterSettings startupSettings = Ui.MeterSettings.Load();
                Ui.AudioOutput.DeviceId = startupSettings.AudioDeviceId;
                Ui.ThemeManager.Apply(app, startupSettings);
                // no window of the program owns the program: the core runs it, the dashboard is opened by the core and is the window the player sees
                app.ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
                var core = new Ui.AppCore();
                app.Exit += (_, _) => core.Stop(Ui.TrayAndUpdateService.RestartSnapshotPath);
                SingleInstance.ListenForShow(core.Dispatcher);
                core.Start();
                app.Run();
            }
            catch (Exception ex)
            {
                // Without a console there is nowhere for an unhandled startup exception to show
                // up, so the failure looks like nothing happening at all -- put it on screen
                // instead of letting the process die silently.
                CrashLog.Write("the meter could not start", ex);
                string title = "Aion DPS could not start";
                try
                {
                    title = Ui.LocalizationManager.Instance["Main.StartFailed"];
                }
                catch (Exception)
                {
                    // the texts themselves may be what failed to load
                }

                System.Windows.MessageBox.Show(ex.ToString(), title,
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }

            return;
        }

        // Anything else is a typo far more often than it is an attempt at something real, so say
        // what the program accepts rather than failing silently or opening the window anyway.
        Console.WriteLine("Usage: AionDPS                       (no arguments: opens the meter window)");
        Console.WriteLine("       AionDPS selftest                     (runs the self-checks)");
        Console.WriteLine("       AionDPS aion2-record <out.jsonl> [ports]  (records Aion 2 game traffic for protocol calibration)");
    }

    /// <summary>
    /// Calibration recorder for the Aion 2 packet source (see Aion2/Protocol/Aion2Protocol.cs):
    /// captures the game-server TCP stream passively and writes it as JSON lines. The first real
    /// fight recorded this way is what turns opcodes.json from a template into a working layout,
    /// and then becomes a replayable SelfCheck fixture. Ports come from the argument, else from
    /// the shipped protocol file, else everything TCP is recorded.
    /// </summary>
    private static void RunAion2RecordMode(string outPath, string? portList, bool points = false)
    {
        var npcap = Aion2.Capture.NpcapAvailability.Detect();
        if (!npcap.IsInstalled)
        {
            Console.WriteLine($"aion2-record: Npcap is not installed - get it from {Aion2.Capture.NpcapAvailability.DownloadUrl}");
            Environment.Exit(1);
            return;
        }

        // "net:193.202.112.0/24" records every TCP port of that network instead of the game's ports.
        string? network = portList is not null && portList.StartsWith("net:", StringComparison.Ordinal) ? portList[4..] : null;
        List<int> ports = network is not null
            ? new List<int>()
            : portList is null
                ? Aion2.Protocol.Aion2Protocol.Load().ServerPorts.ToList()
                : portList.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();

        // Calibration defaults to every adapter (the game might run through a VPN adapter);
        // an explicit choice in Settings narrows it.
        string adapterId = Ui.MeterSettings.Load().CaptureAdapterId is { Length: > 0 } chosen ? chosen : Aion2.Capture.CaptureAdapters.AllAdapters;
        foreach (var adapter in Aion2.Capture.CaptureAdapters.List())
        {
            Console.WriteLine($"aion2-record: adapter {adapter.Label}{(adapter.Id == adapterId ? " <- selected" : "")}");
        }

        Aion2.Capture.SegmentRecording.Writer writerOrNull;
        try
        {
            writerOrNull = new Aion2.Capture.SegmentRecording.Writer(outPath);
        }
        catch (IOException ex)
        {
            // Usually a second recorder window (or one started in the same minute) already holds the file.
            Console.WriteLine($"aion2-record: cannot open {outPath}: {ex.Message}");
            Console.WriteLine("aion2-record: another recording is probably still running - end it first (type  stop  in its window) or wait a minute.");
            Environment.Exit(1);
            return;
        }

        using var writer = writerOrNull;
        // With debug points the frames are decoded while they are recorded: one of an opcode nobody has described gives a tone and a line in <recording>.points.jsonl
        Aion2.Capture.DebugPointLog? pointLog = points ? new Aion2.Capture.DebugPointLog(outPath) : null;
        Aion2.Aion2PacketCombatSource? watchSource = points ? new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load()) : null;
        int gamePort = ports.Count > 0 ? ports[0] : 13328;
        DateTime lastBeep = DateTime.MinValue;
        DateTime lastPoint = DateTime.MinValue;
        DateTime recordingStart = DateTime.UtcNow;
        // the login sends a burst of frames nobody described: they are logged but give no tone for the first minute
        TimeSpan loginBurst = TimeSpan.FromSeconds(60);
        if (points)
        {
            var watch = new Aion2.Capture.UnknownFrameWatch(Aion2.Capture.UnknownFrameWatch.LoadKnown(), Aion2.Capture.UnknownFrameWatch.LoadHints());
            Aion2.Protocol.Aion2FrameDecoder.FrameTap = (opcode, frame, at) =>
            {
                if (watch.Note(opcode, frame, at) is { } point)
                {
                    pointLog!.Point(point);
                    lastPoint = point.At;
                    bool loginPhase = DateTime.UtcNow - recordingStart < loginBurst;
                    Console.WriteLine($"aion2-record: DEBUG POINT {point.At:HH:mm:ss}  unknown frame 0x{point.Opcode:x4} ({point.Length} bytes, seen {point.Seen}x){(point.Hint is null ? "" : $" - another meter calls it {point.Hint} (name only, unverified)")}{(loginPhase ? " (first minute: no tone)" : " - tell me what you just did")}");
                    if (!loginPhase && DateTime.UtcNow - lastBeep > TimeSpan.FromSeconds(2))
                    {
                        lastBeep = DateTime.UtcNow;
                        ThreadPool.QueueUserWorkItem(_ => { try { Console.Beep(1100, 160); Console.Beep(1500, 220); } catch (Exception) { /* no sound device: the line above still says it */ } });
                    }
                }
            };
        }

        using var capture = new Aion2.Capture.NpcapCaptureService(
            ports,
            segment =>
            {
                writer.Write(segment);
                if (watchSource is not null)
                {
                    bool fromServer = segment.Source.EndsWith(":" + gamePort, StringComparison.Ordinal);
                    watchSource.Ingest(segment with { FromServer = fromServer });
                }
            },
            (state, message) => Console.WriteLine($"aion2-record: [{state}] {message}"),
            adapterId) { Network = network };

        capture.Start();
        Console.WriteLine($"aion2-record: writing to {outPath} (filter \"{capture.Filter}\").");
        if (points)
        {
            Console.WriteLine($"aion2-record: DEBUG POINTS on - a frame nobody has described gives two tones and a line in {pointLog!.Path}. Then tell me (in chat) what you did; the time is on the line.");
            Console.WriteLine("aion2-record: you may also type a short note here and press Enter, it is saved with its time next to the point (alt-tab away from the game for it).");
        }

        Console.WriteLine("aion2-record: to END the recording type  stop  and press Enter (closing this window also ends it).");
        Console.WriteLine("aion2-record: a plain Enter - for example one meant for the game's chat - does NOT stop it.");

        // A bare ReadLine() returned on any Enter and on end-of-input, which ended recordings by
        // accident (one stopped 13 minutes before the run it was meant for). Now only the word "stop"
        // ends it, and a closed input stream just keeps recording. A line every minute shows it lives.
        using var stopRequested = new ManualResetEventSlim();
        var reader = new Thread(() =>
        {
            while (Console.ReadLine() is { } line)
            {
                if (line.Trim().Equals("stop", StringComparison.OrdinalIgnoreCase))
                {
                    stopRequested.Set();
                    return;
                }

                if (pointLog is not null && line.Trim().Length > 0)
                {
                    pointLog.Note(DateTime.Now, line.Trim());
                    Console.WriteLine($"aion2-record: note saved ({(DateTime.Now - lastPoint).TotalSeconds:0} s after the last debug point).");
                    continue;
                }

                Console.WriteLine("aion2-record: still recording - type  stop  to end it.");
            }
        }) { IsBackground = true };
        reader.Start();
        while (!stopRequested.Wait(watchSource is null ? TimeSpan.FromSeconds(60) : TimeSpan.FromMilliseconds(250)))
        {
            // the frames are decoded as they come: the poll drives the decoder (the damage events are not used here)
            watchSource?.Poll(false);
            if (DateTime.UtcNow.Second < 1 && (DateTime.UtcNow - lastBeep).TotalSeconds > 5)
            {
                Console.WriteLine($"aion2-record: recording ... {writer.Count} segment(s), {pointLog?.Count ?? 0} debug point(s) so far ({DateTime.Now:HH:mm:ss}).");
                lastBeep = DateTime.UtcNow;
            }
        }

        Aion2.Protocol.Aion2FrameDecoder.FrameTap = null;
        pointLog?.Dispose();
        watchSource?.Dispose();

        Console.WriteLine($"aion2-record: {writer.Count} segment(s) from {capture.Packets} packet(s) written; server endpoint {capture.ServerEndpoint ?? "not seen"}.");
    }

    /// <summary>
    /// Runs the meter's real live path - the same Aion2PacketCombatSource with the same Settings
    /// (adapter, own character) - headless for a few seconds and prints what it sees: status text,
    /// frames, events and the top players. The fastest way to tell "capture sees nothing" from
    /// "decoder sees nothing" without a window.
    /// </summary>
    private static void RunAion2LiveMode(int seconds)
    {
        var settings = Ui.MeterSettings.Load();
        var protocol = Aion2.Protocol.Aion2Protocol.Load();
        using var source = new Aion2.Aion2PacketCombatSource(protocol, settings.CaptureAdapterId);
        source.StatusChanged += status => Console.WriteLine($"aion2-live: [{status.State}] {status.Message}");
        Console.WriteLine($"aion2-live: adapter setting \"{settings.CaptureAdapterId ?? "(automatic)"}\", calibrated={protocol.IsCalibrated}, ports {string.Join(",", protocol.ServerPorts)}");
        source.Start();
        var events = new List<Combat.DamageEvent>();
        DateTime end = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < end)
        {
            Thread.Sleep(1000);
            events.AddRange(source.Poll(false).Damage);
        }

        Console.WriteLine($"aion2-live: {events.Count} damage/heal event(s) in {seconds}s");
        foreach (var actor in events.Where(e => !e.IsHeal).GroupBy(e => e.SourceObjectId).OrderByDescending(g => g.Sum(e => e.Amount)).Take(6))
        {
            Console.WriteLine($"  {source.Entities.NameFor(actor.Key) ?? actor.Key.ToString(),-22} damage {actor.Sum(e => e.Amount),9:N0}  hits {actor.Count(),4}");
        }
    }

    /// <summary>Renders a player's details window with generated hits to a PNG, never showing a window.</summary>
    private static void RunRenderCharacterMode(string path, string tab)
    {
        var app = new System.Windows.Application();
        var settings = Ui.MeterSettings.Load();
        if (Environment.GetEnvironmentVariable("AIONDPS_LANG") is { Length: > 0 } picked)
        {
            Ui.LocalizationManager.Instance.Language = picked;
        }
        else if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language; // skill and item names in the chosen language
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        if (Aion2.Aion2CharacterStore.Load(Aion2.Aion2CharacterStore.DefaultPath) is not { } saved)
        {
            Console.WriteLine("render-character: no saved character");
            Environment.Exit(1);
            return;
        }

        var directory = new Aion2.Aion2EntityDirectory();
        directory.RestoreFrom(saved);
        if (Environment.GetEnvironmentVariable("AIONDPS_STATS") is { Length: > 0 } statText)
        {
            // "id=value,..." as the stat frame carries them (for pictures of the stats card)
            var frameValues = statText.Split(',').Select(p => p.Split('=')).ToDictionary(p => int.Parse(p[0]), p => int.Parse(p[1]));
            directory.SetLocalAttributes(frameValues.Where(p => p.Key is >= Aion2.Aion2Attributes.FirstId and <= Aion2.Aion2Attributes.LastId).ToDictionary(p => p.Key, p => p.Value));
            directory.SetLocalStats(frameValues);
        }

        var page = new Ui.CharacterPage(directory);
        page.ShowTab(tab);
        // AIONDPS_OTHER = "name|class code|level|item level|server id|legion" shows another character of the account instead; AIONDPS_OTHER_JSON is the file with
        // the server's answer for it (GET /api/players/:id), none = the character the server does not know.
        if (Environment.GetEnvironmentVariable("AIONDPS_OTHER") is { Length: > 0 } other)
        {
            string[] f = other.Split('|');
            var listed = new Aion2.AccountCharacter(f[0], int.Parse(f[1]), 1, int.Parse(f[2]), int.Parse(f[3]), f.Length > 5 && f[5].Length > 0 ? f[5] : null, 0, 0, int.Parse(f[4]), 0);
            Aion2.Aion2Tickets.NoteListedCharacters(null, new[] { listed });
            Aion2.Aion2Tickets.NoteListedCharacters(null, new[] { new Aion2.AccountCharacter(saved.Name, saved.ClassCode, 1, saved.Level, 0, null, 0, 0, saved.ServerId, 0) });
            Upload.RemoteCharacter? remote = null;
            if (Environment.GetEnvironmentVariable("AIONDPS_OTHER_JSON") is { Length: > 0 } json && File.Exists(json))
            {
                using System.Text.Json.JsonDocument answer = System.Text.Json.JsonDocument.Parse(File.ReadAllText(json));
                remote = Upload.RemoteCharacterClient.Parse(answer.RootElement);
            }

            page.ShowOtherForPicture(f[0], remote);
        }

        double width = Environment.GetEnvironmentVariable("AIONDPS_STATS") is { Length: > 0 } ? 1900 : 1180, height = Environment.GetEnvironmentVariable("AIONDPS_HEIGHT") is { Length: > 0 } tall ? int.Parse(tall) : 1000;
        var content = new System.Windows.Controls.Border { Child = page };
        content.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0E, 0x18, 0x20));
        content.Measure(new System.Windows.Size(width, height));
        content.Arrange(new System.Windows.Rect(0, 0, width, height));
        content.UpdateLayout();
        content.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)width, (int)height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        var backdrop = new System.Windows.Controls.Border { Width = width, Height = height, Background = (System.Windows.Media.Brush)app.FindResource("Brush.Window") };
        backdrop.Measure(new System.Windows.Size(width, height));
        backdrop.Arrange(new System.Windows.Rect(0, 0, width, height));
        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-character: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>A day of invented stays (two instances with a boss) for the pictures of the session manager.</summary>
    internal static History.SessionRecorder BuildSampleSessionRecorder()
    {
        var recorder = new History.SessionRecorder(zone => Aion2.Protocol.Aion2Zones.IsInstance(zone) ? History.SessionKind.Instance : History.SessionKind.Map);
        var names = new Dictionary<int, (string Name, string Class)> { [1] = ("Kaelith", "Sorcerer"), [2] = ("Veyra", "Gladiator"), [3] = ("Brannoc", "Cleric"), [4] = ("Mirune", "Assassin") };
        recorder.Identify = id => names.TryGetValue(id, out var n) ? (n.Name, n.Class) : (id == 100 ? "Ruthilis of Pain" : null, null);
        var random = new Random(3);
        DateTime day = DateTime.Today.AddHours(7);
        (int Zone, int Minutes, int Hits)[] stays = { (1010, 120, 300), (600001, 25, 900), (20, 150, 500), (1010, 8, 0), (600092, 31, 1100), (1010, 40, 120) };
        DateTime at = day;
        int stayNo = 0;
        foreach ((int zone, int minutes, int hits) in stays)
        {
            recorder.Enter(new Combat.Sources.ZoneChange(at, zone));
            var batch = new List<Combat.DamageEvent>();
            for (int i = 0; i < hits; i++)
            {
                batch.Add(new Combat.DamageEvent(at.AddSeconds(minutes * 60.0 * i / Math.Max(1, hits)), random.Next(1, 5), 100, random.Next(800, 9000) / (random.Next(1, 5)), false, "Hit"));
            }

            // The instances have a boss: it hits the group every two seconds and goes into a rage 55 % of the way in.
            if (zone is 600001 or 600092)
            {
                for (int i = 0; i < minutes * 30; i++)
                {
                    bool raging = i > minutes * 30 * 0.55;
                    batch.Add(new Combat.DamageEvent(at.AddSeconds(i * 2), 100, random.Next(1, 5), (raging ? 3600 : 1200) + random.Next(-150, 150), false, "Smash"));
                }
            }

            batch = batch.OrderBy(e => e.Timestamp).ToList();
            recorder.Feed(Combat.Sources.CombatBatch.DamageOnly(batch));
            if (zone is 600001 or 600092)
            {
                // What the server said the boss lost: the second instance's totals are twice what it really lost.
                long total = batch.Where(e => e.TargetObjectId == 100).Sum(e => e.Amount);
                bool honest = zone == 600001;
                long hp = total + 4000, max = hp;
                var samples = new List<Aion2.HpSample> { new(at.AddSeconds(-1), hp) };
                foreach (Combat.DamageEvent e in batch.Where(e => e.TargetObjectId == 100))
                {
                    hp = Math.Max(0, hp - (honest ? e.Amount : e.Amount / 2));
                    samples.Add(new Aion2.HpSample(e.Timestamp, hp));
                }

                recorder.Sessions[^1].Hp[100] = new History.TargetHp(max, samples, Array.Empty<DateTime>());
            }

            stayNo++;
            at = at.AddMinutes(minutes);
        }

        return recorder;
    }

    /// <summary>Draws the comparison window with two invented Sorcerers (one of them with a different skill mix) into a picture; no window is shown.</summary>
    private static void RunRenderCompareMode(string path, string? skill = null)
    {
        var app = new System.Windows.Application();
        var settings = Ui.MeterSettings.Load();
        if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));

        var recorder = new History.SessionRecorder(zone => Aion2.Protocol.Aion2Zones.IsInstance(zone) ? History.SessionKind.Instance : History.SessionKind.Map);
        recorder.Identify = id => id switch { 1 => ("Kaelith", "Sorcerer"), 2 => ("Veyra", "Sorcerer"), 100 => ("Ruthilis of Pain", null), _ => (null, null) };
        recorder.IdentifyPlayer = id => id == 1 ? new History.PlayerMeta(24_900_123, 1303, 169_620) : id == 2 ? new History.PlayerMeta(24_900_456, 1303, 151_300) : null;
        var random = new Random(5);
        DateTime start = DateTime.Today.AddHours(20);
        (int Id, string Name, int Weight)[] skills = { (15040047, "Firestorm", 40), (15040051, "Meteor", 25), (15040022, "Flame Bolt", 25), (15040030, "Frost Chain", 10) };
        var uses = new List<Combat.SkillUse>();
        for (int run = 0; run < 2; run++)
        {
            DateTime at = start.AddMinutes(run * 30);
            recorder.Enter(new Combat.Sources.ZoneChange(at, run == 0 ? 600001 : 600092));
            var batch = new List<Combat.DamageEvent>();
            for (int i = 0; i < 160; i++)
            {
                (int id, string name, int weight) = skills[random.Next(skills.Length)];
                int player = run + 1;
                // the second player casts Meteor less often and Flame Bolt more
                if (run == 1 && name == "Meteor" && random.Next(3) > 0)
                {
                    (id, name) = (15040022, "Flame Bolt");
                }

                DateTime t = at.AddSeconds(i * 0.9);
                batch.Add(new Combat.DamageEvent(t, player, 100, (long)(weight * (run == 0 ? 140 : 120) * (0.8 + random.NextDouble() * 0.4)), false, name, random.Next(3) == 0, SkillId: id,
                    Kinds: (Combat.HitKinds)((random.Next(4) == 0 ? 2 : 0) | (random.Next(5) == 0 ? 4 : 0) | (random.Next(2) == 0 ? 8 : 16)), ViaSummon: name == "Frost Chain"));
                if (i % 2 == 0)
                {
                    uses.Add(new Combat.SkillUse(t.AddSeconds(-0.1), player, id));
                }
            }

            recorder.Feed(Combat.Sources.CombatBatch.DamageOnly(batch));
        }

        recorder.Enter(new Combat.Sources.ZoneChange(start.AddHours(2), 1010));
        var buffs = new List<Combat.BuffEvent>();
        for (int run = 0; run < 2; run++)
        {
            DateTime at = start.AddMinutes(run * 30);
            int player = run + 1;
            // Courage Scroll on the whole fight for the first, for a third of it for the second; a short effect renewed every 20 s by the first only
            buffs.Add(new Combat.BuffEvent(at.AddSeconds(-30), Combat.BuffKind.On, player, 10 + run, 2210105, player, run == 0 ? 600_000 : 48_000));
            for (int k = 0; run == 0 && k < 7; k++)
            {
                buffs.Add(new Combat.BuffEvent(at.AddSeconds(k * 20), Combat.BuffKind.On, player, 20 + k, 2210106, player, 12_000));
            }
        }

        var cooldowns = new List<Combat.CooldownMark>();
        for (int run = 0; run < 2; run++)
        {
            DateTime at = start.AddMinutes(run * 30);
            // Firestorm: the first player uses it as soon as it is ready, the second waits a few seconds each time
            for (double t = 2; t < 135; t += run == 0 ? 19 : 25)
            {
                cooldowns.Add(new Combat.CooldownMark(at.AddSeconds(t), run + 1, 15040047, false));
                cooldowns.Add(new Combat.CooldownMark(at.AddSeconds(t + 17.5), run + 1, 15040047, true));
            }
        }

        var extras = new Combat.FightExtras(uses, buffs, Array.Empty<Combat.StaggerEvent>(), new Dictionary<int, string>(), Cooldowns: cooldowns);
        var window = new Ui.CompareWindow(recorder, _ => extras, _ => recorder.Sessions[0], recorder.Sessions.Where(s => s.Data.Events.Count > 0).Take(2));
        if (skill is not null)
        {
            window.PickSkill(skill);
        }

        const double width = 1500, height = 1400;
        var content = (System.Windows.UIElement)window.Content;
        content.Measure(new System.Windows.Size(width, height));
        content.Arrange(new System.Windows.Rect(0, 0, width, height));
        content.UpdateLayout();
        content.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)width, (int)height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        var back = new System.Windows.Shapes.Rectangle { Width = width, Height = height, Fill = (System.Windows.Media.Brush)app.Resources["Brush.Window"] };
        back.Measure(new System.Windows.Size(width, height));
        back.Arrange(new System.Windows.Rect(0, 0, width, height));
        bitmap.Render(back);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-compare: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>A player's details with made-up fights (five real Sorcerer skills with their icons), for the pictures of the details window and of the session manager.</summary>
    internal static Ui.PlayerDetailsView CreateSampleDetails(string tab, string name, string className)
    {
        var random = new Random(7);
        var events = new List<Combat.DamageEvent>();
        DateTime start = new(2026, 10, 4, 12, 0, 0, DateTimeKind.Local);
        if (tab == "taken")
        {
            // the damage taken from a boss (attacks of the Warden Santras, one that is just "Attack" in English and a bleeding effect), and the death it led to
            int[] attacks = { 1601520, 1601510, 1601550, 1000570, 1200011 };
            var hits = Enumerable.Range(0, 40).Select(i => attacks[random.Next(attacks.Length)]).Select((id, i) =>
                new Combat.DamageEvent(start.AddSeconds(i), 1, 5, random.Next(900, 9000), false, Aion2.Protocol.Aion2SkillNames.NameOf(id), SkillId: id)).ToList();
            return new Ui.PlayerDetailsView(name, className, "", hits, _ => Aion2.Protocol.Aion2Npcs.NameOf(2980180, Ui.LocalizationManager.Instance.Language), deaths: new[] { new Combat.Death(start.AddSeconds(39), 5, hits[0], start.AddSeconds(52)) }, taken: true);
        }

        // five real Sorcerer skills (with icons) so the rotation tab shows what a player really sees
        var table = Aion2.Protocol.Aion2SkillNames.Load();
        var sorcerer = table.Where(kv => Aion2.Protocol.Aion2SkillNames.ClassOf(kv.Key) == "Sorcerer" && !Aion2.Protocol.Aion2Artwork.IsPassive(kv.Key) && !Aion2.Protocol.Aion2SkillNames.IsNonDamageEffect(kv.Key)
                && Aion2.Protocol.Aion2SkillIcons.PathFor(kv.Key) is not null && kv.Value is not ("Dodge" or "Basic Attack"))
            .GroupBy(kv => kv.Value).Select(g => g.First()).Take(5).ToList();
        (string Skill, int Id, int Weight)[] skills = sorcerer.Count >= 5
            ? sorcerer.Select((kv, i) => (kv.Value, kv.Key, new[] { 5, 2, 9, 9, 20 }[i])).ToArray()
            : new[] { ("Blaze", 11000000, 5), ("Hellfire", 11100000, 2), ("Cold Wave", 12000000, 9), ("Ice Chain", 13000000, 9), ("Bittercold Wind", 15280000, 20) };
        for (int t = 0; t < 75; t++)
        {
            double burst = t is > 28 and < 36 ? 3.5 : 1.0;
            for (int k = 0; k < (int)(2 * burst); k++)
            {
                var skill = skills[random.Next(skills.Length)];
                int target = random.Next(5) == 0 ? 2 : 1;
                {
                    double roll = random.NextDouble();
                    var kinds = (roll < 0.18 ? Combat.HitKinds.Back : Combat.HitKinds.Front) | (random.NextDouble() < 0.12 ? Combat.HitKinds.Perfect : 0) | (random.NextDouble() < 0.04 ? Combat.HitKinds.Double : 0);
                    events.Add(new Combat.DamageEvent(start.AddSeconds(t + random.NextDouble()), 5, target, random.Next(300, 3000) * (skill.Weight > 8 ? 1 : 3), false, skill.Skill, random.Next(5) == 0, SkillId: skill.Id,
                        Kinds: kinds, HitCount: random.NextDouble() < 0.1 ? 2 : 1));
                }
            }
        }

        var all = events.Concat(events.Select(e => e with { SourceObjectId = 6, Amount = e.Amount / 2 })).ToList();
        // made-up extras for the rotation and effect tabs: a use before every hit, support skills now and then, three effects and two staggers
        var support = Aion2.Protocol.Aion2SkillNames.Load().Where(kv => kv.Value.Contains("Armor") || kv.Value.Contains("Shield") || kv.Value.Contains("Boost") || kv.Value.Contains("Stance")).Take(3).Select(kv => kv.Key).ToList();
        var uses = events.Select(e => new Combat.SkillUse(e.Timestamp.AddSeconds(-0.12), 5, e.SkillId)).ToList();
        for (int t = 0; t < 75; t += 18)
        {
            for (int i = 0; i < support.Count; i++)
            {
                uses.Add(new Combat.SkillUse(start.AddSeconds(t + i * 0.2), 5, support[i]));
            }
        }

        var effects = new List<Combat.BuffEvent>();
        for (int i = 0; i < support.Count; i++)
        {
            effects.Add(new Combat.BuffEvent(start.AddSeconds(i * 0.2), Combat.BuffKind.On, 5, 10 + i, support[i], i == 0 ? 6 : 5, i == 2 ? 12000 : -1));
        }

        var extras = new Combat.FightExtras(uses.OrderBy(u => u.At).ToList(), effects,
            new[] { new Combat.StaggerEvent(start.AddSeconds(21), 1, 0, 0, true), new Combat.StaggerEvent(start.AddSeconds(52), 1, 0, 0, true) },
            new Dictionary<int, string> { [5] = name, [6] = "Goku" });
        var window = new Ui.PlayerDetailsView(name, className, "", events, id => Aion2.Protocol.Aion2Npcs.NameOf(id == 1 ? 2300229 : 2090674, Ui.LocalizationManager.Instance.Language), fightEvents: all,
            extras: extras, playerId: 5, fightStart: start, fightEnd: start.AddSeconds(75));
        window.TabRotationButton.IsChecked = tab == "rotation";
        window.TabBuffsButton.IsChecked = tab == "buffs";
        return window;
    }

    private static void RunRenderDetailsMode(string path, string tab)
    {
        Environment.SetEnvironmentVariable("AIONDPS_DATA_DIR", Path.Combine(Path.GetTempPath(), "aiondps-render-details"));
        var app = new System.Windows.Application();
        var settings = Ui.MeterSettings.Load();
        if (Environment.GetEnvironmentVariable("AIONDPS_LANG") is { Length: > 0 } picked)
        {
            Ui.LocalizationManager.Instance.Language = picked;
        }
        else if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language; // skill and item names in the chosen language
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var window = CreateSampleDetails(tab, "Ichigo", "Sorcerer");
        const double width = 860, height = 680;
        var content = new System.Windows.Controls.Border { Child = window, Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0E, 0x18, 0x20)) };
        content.Measure(new System.Windows.Size(width, height));
        content.Arrange(new System.Windows.Rect(0, 0, width, height));
        content.UpdateLayout();
        content.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)width, (int)height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-details: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Renders the Settings window's content (a tab of it) to a PNG without showing a window:
    /// the way to look at a layout change without opening anything on the player's screen.</summary>
    /// <summary>Draws a few rows of the look "Own" (never shown) with a template: <c>render-ownrows &lt;png&gt;</c>, the template in the variable AIONDPS_TEMPLATE.</summary>
    private static void RunRenderOwnRowsMode(string path, string template)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        if (Environment.GetEnvironmentVariable("AIONDPS_LANG") is { Length: > 0 } language)
        {
            Ui.LocalizationManager.Instance.Language = language;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var parsed = Ui.OverlayTemplate.Parse(template.Replace("\\n", "\n"));
        var stack = new System.Windows.Controls.StackPanel { Margin = new System.Windows.Thickness(8) };
        System.Windows.Controls.Grid.SetIsSharedSizeScope(stack, true); // as the list over the game
        var samples = new (string Name, string Class, long Damage, double Dps, int Deaths, double Active)[]
        {
            ("Aahz", "Gladiator", 2_514_236, 35_700, 5, 66.4), ("Jiggsaw", "Gladiator", 2_168_400, 88_100, 3, 73.6),
            ("Houfik", "Cleric", 934_200, 12_900, 9, 67.7), ("KoJIxo3n1k", "Ranger", 11_745_325, 140_592, 1, 100),
        };
        int rank = 0;
        var chipRows = new List<Ui.PlayerRow>();
        long top = samples.Max(x => x.Damage);
        foreach (var x in samples)
        {
            var row = new Ui.PlayerRow(++rank)
            {
                Name = x.Name, ClassName = x.Class, Level = 55, Damage = x.Damage, Dps = x.Dps, SharePercent = 100.0 * x.Damage / samples.Sum(y => y.Damage), FillPercent = 100.0 * x.Damage / top, Rank = rank,
                Deaths = x.Deaths, ShowDamageTaken = true, DamageTaken = 4_770 + (rank % 2) * 31_868, ActivePercent = x.Active, ShowCombatPower = true, CombatPower = rank == 3 ? 98_400 : 240_000 + rank * 3000, Faction = rank % 2 == 1 ? "Elyos" : "Asmodian",
            };
            if (Environment.GetEnvironmentVariable("AIONDPS_CHIPS") == "1")
            {
                chipRows.Add(row);
                continue;
            }

            var view = new Ui.OwnRowView { DataContext = row, Template = parsed, ShareBars = true };
            view.Redraw();
            stack.Children.Add(view);
        }

        if (chipRows.Count > 0)
        {
            string variant = Environment.GetEnvironmentVariable("AIONDPS_VARIANT") ?? "";
            string[] captions =
            {
                "Variant A: skull behind the name, Active in the second line",
                "Variant B: red death badge behind the name, thin activity bar along the bottom edge",
                "Variant C: own column left of the share: skull and deaths over Active %",
            };
            int which = variant is "B" ? 1 : variant is "C" ? 2 : 0;
            var caption = new System.Windows.Controls.TextBlock { Text = captions[which], FontSize = 13, FontWeight = System.Windows.FontWeights.SemiBold, Margin = new System.Windows.Thickness(2, 0, 0, 6) };
            caption.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Brush.OverlayText");
            if (variant.Length > 0)
            {
                stack.Children.Add(caption);
            }

            var red = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE8, 0x6A, 0x6A));
            System.Windows.Controls.TextBlock Text(string text, double size, System.Windows.Media.Brush? brush = null, bool bold = false, double opacity = 1)
            {
                var t = new System.Windows.Controls.TextBlock { Text = text, FontSize = size, FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Segoe UI Symbol"), Opacity = opacity, FontWeight = bold ? System.Windows.FontWeights.SemiBold : System.Windows.FontWeights.Normal };
                if (brush is null)
                {
                    t.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Brush.OverlayText");
                }
                else
                {
                    t.Foreground = brush;
                }

                return t;
            }

            foreach (Ui.PlayerRow row in chipRows)
            {
                var cell = new System.Windows.Controls.Grid();
                cell.Children.Add(new System.Windows.Controls.ContentControl { Content = row, ContentTemplate = Ui.MeterRowTemplates.Chip });
                if (variant.Length == 0)
                {
                    stack.Children.Add(cell); // the real chip: nothing laid over it
                    continue;
                }

                string skull = row.Deaths > 0 ? "☠ " + row.Deaths : "";
                string active = row.ActivePercent is double ap ? Math.Round(ap).ToString("0") + " %" : "";
                if (which < 2)
                {
                    // the name's own width is kept by an invisible copy of it, the skull stands behind it
                    var nameLine = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new System.Windows.Thickness(60, 4, 0, 0), VerticalAlignment = System.Windows.VerticalAlignment.Top, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
                    var hiddenName = Text(row.Name, 12, null, true);
                    hiddenName.Visibility = System.Windows.Visibility.Hidden;
                    nameLine.Children.Add(hiddenName);
                    if (which == 1 && skull.Length > 0)
                    {
                        // a red badge with white text: seen at a glance, also on the coloured bars
                        var badge = new System.Windows.Controls.Border { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC6, 0x28, 0x28)), CornerRadius = new System.Windows.CornerRadius(8), Padding = new System.Windows.Thickness(6, 0, 6, 1), Margin = new System.Windows.Thickness(8, 0, 0, 0), Child = Text(skull, 12, System.Windows.Media.Brushes.White, true) };
                        nameLine.Children.Add(badge);
                    }
                    else
                    {
                        nameLine.Children.Add(Text("  " + skull, 12, red, true));
                    }
                    cell.Children.Add(nameLine);
                }

                if (which == 0)
                {
                    var power = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new System.Windows.Thickness(60, 22, 0, 0), VerticalAlignment = System.Windows.VerticalAlignment.Top, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
                    var hiddenPower = Text(row.CombatPowerLine, 10);
                    hiddenPower.Visibility = System.Windows.Visibility.Hidden;
                    power.Children.Add(hiddenPower);
                    power.Children.Add(Text("   Active " + active, 10, null, false, 0.85));
                    cell.Children.Add(power);
                }
                else if (which == 1)
                {
                    double share = row.ActivePercent ?? 0;
                    var track = new System.Windows.Controls.Grid { Height = 3, VerticalAlignment = System.Windows.VerticalAlignment.Bottom, Margin = new System.Windows.Thickness(0, 0, 0, 1) };
                    track.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(70, 255, 80, 80));
                    track.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(share, System.Windows.GridUnitType.Star) });
                    track.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(100 - share, System.Windows.GridUnitType.Star) });
                    track.Children.Add(new System.Windows.Controls.Border { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x5F, 0xD0, 0x7A)) });
                    cell.Children.Add(track);
                    var tag = Text("Active " + active, 9, null, false, 0.8);
                    tag.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
                    tag.VerticalAlignment = System.Windows.VerticalAlignment.Bottom;
                    tag.Margin = new System.Windows.Thickness(0, 0, 190, 5);
                    cell.Children.Add(tag);
                }
                else
                {
                    var column = new System.Windows.Controls.StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = System.Windows.VerticalAlignment.Center, Margin = new System.Windows.Thickness(0, 0, 190, 0) };
                    var upper = Text(skull.Length > 0 ? skull : "–", 12, skull.Length > 0 ? red : null, true, skull.Length > 0 ? 1 : 0.4);
                    upper.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
                    var bottom = Text(active, 10, null, false, 0.85);
                    bottom.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
                    column.Children.Add(upper);
                    column.Children.Add(bottom);
                    cell.Children.Add(column);
                }

                stack.Children.Add(cell);
            }
        }

        int w = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_WIDTH"), out int asked) ? asked : 520; // a narrow overlay shows what no longer fits
        var card = new System.Windows.Controls.Border { Width = w, Child = stack };
        card.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Brush.Window");
        card.Measure(new System.Windows.Size(w, 2000));
        int h = (int)Math.Ceiling(card.DesiredSize.Height);
        card.Arrange(new System.Windows.Rect(0, 0, w, h));
        card.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        card.Measure(new System.Windows.Size(w, 2000));
        h = (int)Math.Ceiling(card.DesiredSize.Height);
        card.Arrange(new System.Windows.Rect(0, 0, w, h));
        card.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(card);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-ownrows: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Draws the theme editor into a picture; no window is ever shown.</summary>
    private static void RunRenderThemeEditorMode(string path)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var mainForStyles = new Ui.AppCore(); // never shown: its resources hold the dark control styles the editor copies, as in the program
        var window = new Ui.ThemeEditorWindow(settings);
        var content = (System.Windows.FrameworkElement)window.Content;
        content.Resources.MergedDictionaries.Add(window.Resources); // the styles of the window go with its content, as on the editor's page
        int w = (int)window.Width, h = (int)window.Height;
        for (int pass = 0; pass < 2; pass++)
        {
            content.Measure(new System.Windows.Size(w, h));
            content.Arrange(new System.Windows.Rect(0, 0, w, h));
            content.UpdateLayout();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        var backdrop = new System.Windows.Controls.Border { Width = w, Height = h, Background = (System.Windows.Media.Brush)app.Resources["Brush.Window"] ?? System.Windows.Media.Brushes.Black };
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        backdrop.Measure(new System.Windows.Size(w, h));
        backdrop.Arrange(new System.Windows.Rect(0, 0, w, h));
        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        // the colour picker as it opens from a field (the popup itself is a window of its own that is never shown here)
        var picker = new Ui.ColorPickerPanel();
        picker.SetColor(System.Windows.Media.Color.FromRgb(0xFF, 0xBA, 0x42));
        var pickerCard = new System.Windows.Controls.Border { Padding = new System.Windows.Thickness(8), Child = picker, BorderThickness = new System.Windows.Thickness(1) };
        pickerCard.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Brush.Panel");
        pickerCard.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "Brush.Border");
        pickerCard.Measure(new System.Windows.Size(400, 400));
        pickerCard.Arrange(new System.Windows.Rect(0, 0, pickerCard.DesiredSize.Width, pickerCard.DesiredSize.Height));
        pickerCard.UpdateLayout();
        var pickerBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)pickerCard.DesiredSize.Width, (int)pickerCard.DesiredSize.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        pickerBitmap.Render(pickerCard);
        var pickerEncoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        pickerEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(pickerBitmap));
        using (var pickerFile = File.Create(Path.ChangeExtension(path, ".picker.png")))
        {
            pickerEncoder.Save(pickerFile);
        }

        Console.WriteLine("render-themeeditor: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Draws the checklist window (Tools menu) with two characters made of a real login list into a picture; no window is ever shown.</summary>
    /// <summary>Draws the update window (never shown) with the answer of /api/changelog from a file: <c>render-updatewindow &lt;png&gt; &lt;answer.json&gt; [language]</c>.</summary>
    private static void RunRenderUpdateWindowMode(string path, string answerFile, string language)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        string chosen = language.Length > 0 ? language : settings.Language;
        if (chosen.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = chosen;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var loc = Ui.LocalizationManager.Instance;
        var changes = Update.ChangelogClient.Parse(File.ReadAllText(answerFile));
        string from = Environment.GetEnvironmentVariable("AIONDPS_RENDER_FROM") ?? "1.18.1";
        var window = Ui.UpdateWindow.Build(null, loc["Main.UpdateAvailable.Title"], string.Format(loc["Main.UpdateAvailable.Message"], "1.18.2", from),
            string.Format(loc["Main.Update.WhatsNew"], from), changes, loc["Main.UpdateAvailable.No"], loc["Main.UpdateAvailable.Yes"], out _);
        var content = (System.Windows.FrameworkElement)window.Content;
        int w = (int)window.Width;
        int max = (int)window.MaxHeight;
        content.Measure(new System.Windows.Size(w, max));
        int h = Math.Min(max, (int)Math.Ceiling(content.DesiredSize.Height));
        content.Measure(new System.Windows.Size(w, h));
        content.Arrange(new System.Windows.Rect(0, 0, w, h));
        content.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        content.Measure(new System.Windows.Size(w, h));
        content.Arrange(new System.Windows.Rect(0, 0, w, h));
        content.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine($"render-updatewindow: {path} ({w} x {h}, {changes.Count} releases)");
    }

    private static void RunRenderChecklistMode(string path, string language)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        string chosen = language.Length > 0 ? language : settings.Language;
        if (chosen.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = chosen;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        bool realData = Environment.GetEnvironmentVariable("AIONDPS_REAL_TICKETS") == "1"; // the data folder (AIONDPS_DATA_DIR) holds a copy of the real files: tickets, checklist, stones, kinah, cube keys, settings
        if (!realData)
        {
            Aion2.ChecklistManual.PathOverride = Path.Combine(Path.GetTempPath(), $"render-checklist-{Guid.NewGuid():N}.json"); // never the real file
        }

        Aion2.ChecklistManual.Reset();
        if (realData)
        {
            Aion2.Aion2Tickets.Reset();
            Aion2.Aion2Tickets.EnablePersistence(); // the file in AIONDPS_DATA_DIR: the characters as the meter saved them
            if (Environment.GetEnvironmentVariable("AIONDPS_CHECKLIST_CHAR") is { Length: > 0 } online)
            {
                Aion2.Aion2Tickets.NoteCharacter(online, 1304, DateTime.Now); // the character shown is the one logged in
            }
        }
        else
        {
            Aion2.Aion2Tickets.Reset();
            Aion2.Aion2Tickets.TryParseList(Convert.FromHexString(Combat.SelfCheckTickets.SampleLogin), out var entries);
            var t0 = DateTime.Now;
            Aion2.Aion2Tickets.ReceiveList(entries, t0);
            Aion2.Aion2Tickets.NoteCharacter("Brannoc", 1304, t0.AddSeconds(4));
            // a second character that has used a lot: the Odyle energy is down and the bonus is in use, some counters are used up
            Aion2.Aion2Tickets.ReceiveList(entries, t0.AddSeconds(10));
            Aion2.Aion2Tickets.ReceiveUpdate(new Aion2.TicketReading(Aion2.Aion2Tickets.OdyleId, new Aion2.TicketValue(75, 520, 0)), t0.AddSeconds(11));
            Aion2.Aion2Tickets.ReceiveUpdate(new Aion2.TicketReading(60000003, new Aion2.TicketValue(0, 0, 0)), t0.AddSeconds(11));
            Aion2.Aion2Tickets.ReceiveUpdate(new Aion2.TicketReading(102, new Aion2.TicketValue(0, 0, 0)), t0.AddSeconds(11));
            Aion2.Aion2Tickets.ReceiveUpdate(new Aion2.TicketReading(Aion2.Aion2Tickets.MissionsId, new Aion2.TicketValue(5, 5, 0)), t0.AddSeconds(11));
            Aion2.Aion2Tickets.ReceiveUpdate(new Aion2.TicketReading(Aion2.Aion2Tickets.PremiumId, new Aion2.TicketValue(0, 0, DateTimeOffset.UtcNow.AddHours(16 * 24 + 20).ToUnixTimeMilliseconds())), t0.AddSeconds(11));
            Aion2.ChecklistManual.NoteCorridorEntry("Veyra", 503001, DateTime.Now);
            Aion2.ChecklistManual.NoteCorridorEntry("Veyra", 503002, DateTime.Now);
            Aion2.Aion2Tickets.NoteCharacter("Veyra", 1304, t0.AddSeconds(14), level: 28); // a level 28 character: the daily dungeon (30) and the level 45 contents are still locked
        }

        int scale = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_SCALE"), out int sc) && sc is >= 1 and <= 4 ? sc : 1; // 2 = a sharp picture for the website
        var window = new Ui.ChecklistWindow();
        if (Environment.GetEnvironmentVariable("AIONDPS_CHECKLIST_ALL") == "1")
        {
            window.ShowAll();
        }
        else if (Aion2.Aion2Tickets.CurrentName is { } shown)
        {
            window.ShowCharacter(shown);
        }

        if (Environment.GetEnvironmentVariable("AIONDPS_CHECKLIST_CHAR") is { Length: > 0 } picked)
        {
            window.ShowCharacter(picked);
        }

        var content = (System.Windows.FrameworkElement)window.Content;
        int w = (int)window.Width;
        content.Measure(new System.Windows.Size(w, double.PositiveInfinity));
        int h = (int)Math.Ceiling(content.DesiredSize.Height);
        content.Measure(new System.Windows.Size(w, h));
        content.Arrange(new System.Windows.Rect(0, 0, w, h));
        content.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        content.Measure(new System.Windows.Size(w, h));
        content.Arrange(new System.Windows.Rect(0, 0, w, h));
        content.UpdateLayout();
        var backdrop = new System.Windows.Controls.Border { Width = w, Height = h, Background = (System.Windows.Media.Brush)app.Resources["Brush.Window"] ?? System.Windows.Media.Brushes.Black };
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w * scale, h * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        backdrop.Measure(new System.Windows.Size(w, h));
        backdrop.Arrange(new System.Windows.Rect(0, 0, w, h));
        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-checklist: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Draws the assist window (Tools menu) with made-up cooldowns and effects into a picture; no window is ever shown.</summary>
    private static void RunRenderAssistMode(string path, string language)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        string chosen = language.Length > 0 ? language : settings.Language;
        if (chosen.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = chosen;
            Aion2.Protocol.Aion2SkillNames.Language = chosen;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var table = Aion2.Protocol.Aion2SkillNames.Load();
        var now = DateTime.Now;
        var dir = new Aion2.Aion2EntityDirectory { LocalPlayerId = 8956 };
        // real buffs of the game's data: a Gladiator's own (Armor of Balance, Zikel's Blessing, Survival Stance, Lunge Stance) and the group's (a Chanter's mantras, a Cleric's prayers)
        (int Skill, int Ms, int Caster)[] demo =
        {
            (11130050, 54_000, 8956), (11250000, 31_000, 8956), (11270000, -1, 8956), (11400050, 14_000, 8956),
            (18160050, 40_000, 9002), (18190050, 27_000, 9002), (17430010, 18_000, 9003), (17410050, 9_000, 9003),
        };
        // the player's own skills on cooldown (real skills of the Gladiator: Wrath Strike and two more)
        Aion2.Aion2Cooldowns.Receive(new List<Aion2.CooldownEntry> { new(11170000, 38_000), new(11050000, 17_000), new(11110000, 6_000) }, now);
        for (int i = 0; i < demo.Length; i++)
        {
            dir.Combat.NoteBuff(new Aion2.BuffNotice(now.AddSeconds(-5), 8956, 100 + i, demo[i].Skill * 10, demo[i].Skill, demo[i].Ms, demo[i].Caster));
        }

        int scale = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_SCALE"), out int sc) && sc is >= 1 and <= 4 ? sc : 1; // 2 = a sharp picture for the website
        var window = new Ui.AssistWindow(() => dir);
        var content = (System.Windows.FrameworkElement)window.Content;
        int w = (int)window.Width;
        content.Measure(new System.Windows.Size(w, double.PositiveInfinity));
        int h = (int)Math.Ceiling(content.DesiredSize.Height);
        content.Measure(new System.Windows.Size(w, h));
        content.Arrange(new System.Windows.Rect(0, 0, w, h));
        content.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        content.Measure(new System.Windows.Size(w, h));
        content.Arrange(new System.Windows.Rect(0, 0, w, h));
        content.UpdateLayout();
        var backdrop = new System.Windows.Controls.Border { Width = w, Height = h, Background = (System.Windows.Media.Brush)app.Resources["Brush.Window"] ?? System.Windows.Media.Brushes.Black };
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w * scale, h * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        backdrop.Measure(new System.Windows.Size(w, h));
        backdrop.Arrange(new System.Windows.Rect(0, 0, w, h));
        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        // the overlay: the circles on a made-up game background, in a row that wraps and in a column
        var fontColor = settings.OverlayFontColors.GetValueOrDefault(Ui.OverlayPlaces.Assist);
        var panelRows = new Ui.AssistPanel { Width = 300, FontColor = fontColor };
        panelRows.Refresh(dir);
        var panelCols = new Ui.AssistPanel { Vertical = true, Height = 420, FontColor = fontColor };
        panelCols.Refresh(dir);
        var stage = new System.Windows.Controls.Grid { Width = 620, Height = 520 };
        stage.Background = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x3A, 0x5A, 0x70), System.Windows.Media.Color.FromRgb(0x2C, 0x3A, 0x2A), 90);
        panelRows.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        panelRows.VerticalAlignment = System.Windows.VerticalAlignment.Top;
        panelRows.Margin = new System.Windows.Thickness(24, 50, 0, 0);
        panelCols.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        panelCols.VerticalAlignment = System.Windows.VerticalAlignment.Top;
        panelCols.Margin = new System.Windows.Thickness(370, 50, 0, 0);
        stage.Children.Add(panelRows);
        stage.Children.Add(panelCols);
        foreach ((string text, System.Windows.HorizontalAlignment side, double margin) in new[] { (Ui.LocalizationManager.Instance["Assist.Horizontal"], System.Windows.HorizontalAlignment.Left, 28.0), (Ui.LocalizationManager.Instance["Assist.Vertical"], System.Windows.HorizontalAlignment.Left, 374.0) })
        {
            stage.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = text, Foreground = System.Windows.Media.Brushes.White, FontSize = 14, FontWeight = System.Windows.FontWeights.SemiBold,
                HorizontalAlignment = side, VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new System.Windows.Thickness(margin, 16, 0, 0),
            });
        }

        stage.Measure(new System.Windows.Size(620, 520));
        stage.Arrange(new System.Windows.Rect(0, 0, 620, 520));
        stage.UpdateLayout();
        var stageBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(620 * scale, 520 * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        stageBitmap.Render(stage);
        var stageEncoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        stageEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(stageBitmap));
        using (var stageFile = File.Create(Path.ChangeExtension(path, null) + "-overlay.png"))
        {
            stageEncoder.Save(stageFile);
        }

        Console.WriteLine("render-assist: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Draws the world boss overlay with the bosses of the saved lists into a picture; no window is ever shown.</summary>
    private static void RunRenderBossOverlayMode(string path, int mapIndex)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language;
        }

        if (Environment.GetEnvironmentVariable("AIONDPS_SPEECH_ON") is { Length: > 0 })
        {
            settings.SpeechOn = true; // layout check only (nothing is saved here)
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        Aion2.Aion2FieldBosses.EnablePersistence();
        var now = DateTime.Now;
        string language = Ui.LocalizationManager.Instance.Language;
        var rows = new List<(string, string, bool)>();
        var shown = Aion2.Aion2FieldBosses.Maps[mapIndex];
        foreach (var boss in shown.Bosses.Take(8))
        {
            var status = Aion2.Aion2FieldBosses.StatusOf(boss, now);
            rows.Add((Aion2.Aion2FieldBosses.DisplayName(shown, boss, language), Ui.WorldBossText.Of(status, now), status.Phase == Aion2.BossPhase.Now));
        }

        var window = new Ui.WorldBossOverlayWindow();
        window.Render(rows.OrderBy(r => r.Item3 ? 0 : 1).ToList());
        var content = (System.Windows.UIElement)window.Content;
        content.Measure(new System.Windows.Size(600, 600));
        int w = (int)Math.Ceiling(content.DesiredSize.Width), h = (int)Math.Ceiling(content.DesiredSize.Height);
        content.Arrange(new System.Windows.Rect(0, 0, w, h));
        content.UpdateLayout();
        var backdrop = new System.Windows.Controls.Border { Width = w, Height = h, Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2a, 0x36, 0x2c)), Child = null };
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        backdrop.Measure(new System.Windows.Size(w, h));
        backdrop.Arrange(new System.Windows.Rect(0, 0, w, h));
        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-bossoverlay: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Draws the network overlay with sample measurements into a picture (scale 2 = twice the pixels); no window is ever shown.</summary>
    /// <summary>Draws the loot tool (its page and its overlay) with made-up pickups into one picture; no window is ever shown, the loot log is not written.</summary>
    private static void RunRenderLootMode(string path, string language)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        if (language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = language;
        }
        else if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        DateTime t = DateTime.Now.AddMinutes(-12);
        Aion2.Aion2Loot.Clear();
        void Pick(uint id, int item, uint count, int seconds)
        {
            Aion2.Aion2Loot.NoteGroundItem(Combat.SelfCheckLoot.Ground(id, item, count));
            Aion2.Aion2Loot.NoteInventory(Combat.SelfCheckLoot.Inventory(0, item), t.AddSeconds(seconds));
            Aion2.Aion2Loot.NoteGroundGone(Combat.SelfCheckLoot.Gone(id, 1), t.AddSeconds(seconds).AddMilliseconds(60));
        }

        Aion2.Aion2Loot.NoteZone(1010);
        Pick(1, 534660001, 1, 0);
        Pick(2, 534660001, 2, 30);
        Pick(3, 110120003, 1, 90);
        Pick(4, 513560001, 3, 200);
        Aion2.Aion2Loot.NoteZone(20);
        Pick(5, 513551001, 1, 400);
        Pick(6, 534660002, 4, 500);
        var overlay = Ui.LootText.OverlayLines(Aion2.Aion2Loot.Current, 1010, settings, sample: false);
        var window = new Ui.LootOverlayWindow();
        window.Render(overlay.Caption, overlay.Lines);
        var overlayContent = window.DetachBody()!;
        var page = new Ui.ModulePage(Ui.LocalizationManager.Instance["Main.MenuTools.Loot"], new Ui.LootPage(), s => true, (s, v) => { }, () => { }, s => { });
        var root = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Vertical, Width = 860 };
        var host = new System.Windows.Controls.Border { Width = 860, Height = 460, Child = page, Background = (System.Windows.Media.Brush)app.Resources["Brush.Window"] ?? System.Windows.Media.Brushes.Black };
        root.Children.Add(host);
        var strip = new System.Windows.Controls.Border { Padding = new System.Windows.Thickness(20), Background = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x3a, 0x4a, 0x52), System.Windows.Media.Color.FromRgb(0x1c, 0x26, 0x2e), 60) };
        var holder = new System.Windows.Controls.Border { Child = overlayContent, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        strip.Child = holder;
        root.Children.Add(strip);
        root.Measure(new System.Windows.Size(860, 2000));
        root.Arrange(new System.Windows.Rect(0, 0, 860, root.DesiredSize.Height));
        root.UpdateLayout();
        int w = 860, h = (int)Math.Ceiling(root.DesiredSize.Height);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Aion2.Aion2Loot.Clear();
        Console.WriteLine("render-loot: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Draws the attribute tool (ring or stat tab) with sample values into a picture; no window is ever shown.</summary>
    private static void RunRenderAttributesMode(string path, bool stats, string language)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        if (language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = language;
        }
        else if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var directory = new Aion2.Aion2EntityDirectory();
        directory.SetLocalAttributes(new Dictionary<int, int>
        {
            [1] = 34, [2] = 12, [4] = 38, [5] = 27, [6] = 9, [7] = 41, [8] = 54, [9] = 39, [10] = 46, [11] = 62, [13] = 24, [14] = 46, [15] = 25, [16] = 27, [17] = 28,
        });
        var page = new Ui.AttributesPage(() => directory);
        if (stats)
        {
            page.ShowStatsTab();
        }

        var host = new System.Windows.Controls.Border { Width = 1060, Height = 760, Child = page, Background = (System.Windows.Media.Brush)app.Resources["Brush.Window"] ?? System.Windows.Media.Brushes.Black };
        host.Measure(new System.Windows.Size(1060, 760));
        host.Arrange(new System.Windows.Rect(0, 0, 1060, 760));
        host.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(1060, 760, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(host);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        page.Stop();
        Console.WriteLine("render-attributes: wrote " + path);
        Environment.Exit(0);
    }

    private static void RunRenderStatCalcMode(string path, bool expert, string language)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        if (language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = language;
        }
        else if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language;
        }

        settings.StatCalcExpert = expert;
        settings.StatCalcSide = "back";
        settings.StatCalcSideRate = 62;
        settings.Save();
        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var directory = new Aion2.Aion2EntityDirectory();
        directory.SetLocalStats(new Dictionary<int, int>
        {
            [19] = 277, [317] = 1050, [31] = 542, [33] = 431, [425] = 337, [32] = 1000, [28] = 500, [379] = 1500, [44] = 600, [442] = 1750, [443] = 620, [589] = 560, [102] = 93, [56] = 259, [50] = 55,
        });
        var page = new Ui.StatCalcPage(() => directory, () => Array.Empty<Combat.DamageEvent>());
        page.ApplyAssumptions(34, Combat.AttackSide.Back, 62);
        page.ApplyChange(Combat.StatKey.GearAttack, 120);
        page.ApplyChange(Combat.StatKey.CritAmp, -2);
        page.ApplyChange(Combat.StatKey.AllAmp, 2.5);
        int height = expert ? 1000 : 760;
        var host = new System.Windows.Controls.Border { Width = 1180, Height = height, Child = page, Background = (System.Windows.Media.Brush)app.Resources["Brush.Window"] ?? System.Windows.Media.Brushes.Black };
        // the button style the tools window takes over from the main window (see ThemedChrome); the picture has no main window
        host.Resources[typeof(System.Windows.Controls.Button)] = System.Windows.Markup.XamlReader.Parse(
            "<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"Button\">" +
            "<Setter Property=\"Background\" Value=\"{DynamicResource Brush.Control}\"/><Setter Property=\"Foreground\" Value=\"{DynamicResource Brush.Text}\"/>" +
            "<Setter Property=\"BorderBrush\" Value=\"{DynamicResource Brush.Border}\"/><Setter Property=\"BorderThickness\" Value=\"1\"/>" +
            "<Setter Property=\"Template\"><Setter.Value><ControlTemplate TargetType=\"Button\"><Border x:Name=\"Bd\" Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\" BorderThickness=\"{TemplateBinding BorderThickness}\" Padding=\"{TemplateBinding Padding}\"><ContentPresenter HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"/></Border>" +
            "<ControlTemplate.Triggers><Trigger Property=\"IsEnabled\" Value=\"False\"><Setter TargetName=\"Bd\" Property=\"Opacity\" Value=\"0.4\"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
        host.Measure(new System.Windows.Size(1180, height));
        host.Arrange(new System.Windows.Rect(0, 0, 1180, height));
        host.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(1180, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(host);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        page.Stop();
        Console.WriteLine("render-statcalc: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>The gear calculator drawn into a picture (no window, nothing saved): two pieces of the picture of the draft (Aahz, Gladiator, Elyos) read, the other slots not.</summary>
    private static void RunRenderGearCalcMode(string path, string language, string slot, bool saved = false)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        Ui.LocalizationManager.Instance.Language = language.Length > 0 ? language : settings.Language.Length > 0 ? settings.Language : "en";
        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        Aion2.GearCalcData? data = Aion2.GearCalcData.Load();
        int Id(string token) => data!.Stats[token].Id!.Value;
        var gloves = new Ui.GearPiece(7, 210530053, 15, null,
            new[] { new Aion2.Aion2RolledStat(Id("Critical"), 29), new Aion2.Aion2RolledStat(Id("WeaponAccuracy"), 37), new Aion2.Aion2RolledStat(Id("Perfect"), 320), new Aion2.Aion2RolledStat(Id("CombatSpeed"), 686) },
            null);
        var earring = new Ui.GearPiece(11, 310230040, 15, new[] { new Aion2.Aion2Stone(255, 2), new Aion2.Aion2Stone(193, 2), new Aion2.Aion2Stone(199, 3), new Aion2.Aion2Stone(128, 3) },
            new[] { new Aion2.Aion2RolledStat(Id("STR"), 16), new Aion2.Aion2RolledStat(Id("WeaponAccuracy"), 47), new Aion2.Aion2RolledStat(Id("WeaponFixingDamage"), 23), new Aion2.Aion2RolledStat(Id("Critical"), 36) },
            new[] { new Aion2.Aion2SkillBonus(11780000, 1), new Aion2.Aion2SkillBonus(11790000, 1) });
        var fixture = new[] { new Ui.GearChar("Aahz", "gladiator", "Gladiator", 45, "light", new[] { gloves, earring }) };
        var page = saved ? new Ui.GearCalcPage(() => null) : new Ui.GearCalcPage(() => null, fixture);
        if (slot.Length > 0)
        {
            page.Choose(null, slot);
        }

        if (saved)
        {
            page.Set(Environment.GetEnvironmentVariable("AIONDPS_GEAR_PVP") == "1", Environment.GetEnvironmentVariable("AIONDPS_GEAR_STONES") == "1", save: false); // the picture has its own choice, nothing is saved
            page.SetGuide(Environment.GetEnvironmentVariable("AIONDPS_GEAR_GUIDE") ?? "", save: false);
        }

        int width = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_GEAR_WIDTH"), out int wide) ? wide : 1650, height = 990;
        System.Windows.UIElement shown = page;
        if (Environment.GetEnvironmentVariable("AIONDPS_GEAR_GUIDES") == "1") // the list of the guides open, under its button
        {
            page.Measure(new System.Windows.Size(width, height));
            page.Arrange(new System.Windows.Rect(0, 0, width, height));
            page.UpdateLayout();
            System.Windows.Point at = page.GuidePlace();
            System.Windows.Controls.Border sheet = page.GuideSheet(() => { });
            (sheet.HorizontalAlignment, sheet.VerticalAlignment, sheet.Margin) = (System.Windows.HorizontalAlignment.Left, System.Windows.VerticalAlignment.Top, new System.Windows.Thickness(Math.Min(at.X, width - 470), at.Y + 4, 0, 0));
            shown = new System.Windows.Controls.Grid { Children = { page, sheet } };
        }

        var host = new System.Windows.Controls.Border { Width = width, Height = height, Child = shown, Background = (System.Windows.Media.Brush)app.Resources["Brush.Window"] ?? System.Windows.Media.Brushes.Black };
        host.Resources[typeof(System.Windows.Controls.Button)] = System.Windows.Markup.XamlReader.Parse(
            "<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"Button\">" +
            "<Setter Property=\"Background\" Value=\"{DynamicResource Brush.Control}\"/><Setter Property=\"Foreground\" Value=\"{DynamicResource Brush.Text}\"/>" +
            "<Setter Property=\"BorderBrush\" Value=\"{DynamicResource Brush.Border}\"/><Setter Property=\"BorderThickness\" Value=\"1\"/>" +
            "<Setter Property=\"Template\"><Setter.Value><ControlTemplate TargetType=\"Button\"><Border x:Name=\"Bd\" CornerRadius=\"14\" Background=\"{TemplateBinding Background}\" BorderBrush=\"{TemplateBinding BorderBrush}\" BorderThickness=\"{TemplateBinding BorderThickness}\" Padding=\"{TemplateBinding Padding}\">" +
            "<ContentPresenter HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"/></Border></ControlTemplate></Setter.Value></Setter></Style>");
        host.Measure(new System.Windows.Size(width, height));
        host.Arrange(new System.Windows.Rect(0, 0, width, height));
        host.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(host);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        page.Stop();
        Console.WriteLine("render-gearcalc: wrote " + path);
        Environment.Exit(0);
    }

    private static void RunRenderNetworkMode(string path, int scale)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var sample = new Aion2.Capture.NetworkSnapshot(true, "87.232.75.220:13328", TimeSpan.FromSeconds(642), 1, 0, 7, 16, 6, 49, 4.2, 8.6, 0.2, 26, 31, 0, 0, TimeSpan.FromSeconds(0.4), 0, 0,
            0, 0, null, null, null, new Aion2.Capture.NetworkProbeSnapshot(true, "192.168.2.1", 1, 0, 60, 12, 0, 60));
        var window = new Ui.NetworkOverlayWindow();
        window.Render(Ui.NetworkOverlayRows.Of(sample, Array.Empty<string>()));
        var content = (System.Windows.UIElement)window.Content;
        content.Measure(new System.Windows.Size(600, 600));
        int w = (int)Math.Ceiling(content.DesiredSize.Width), h = (int)Math.Ceiling(content.DesiredSize.Height);
        content.Arrange(new System.Windows.Rect(0, 0, w, h));
        content.UpdateLayout();
        var backdrop = new System.Windows.Controls.Border
        {
            Width = w, Height = h,
            Background = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x3a, 0x4a, 0x52), System.Windows.Media.Color.FromRgb(0x1c, 0x26, 0x2e), 60),
        };
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w * scale, h * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        backdrop.Measure(new System.Windows.Size(w, h));
        backdrop.Arrange(new System.Windows.Rect(0, 0, w, h));
        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-network: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Draws the combat overlay into a picture with made-up fight data ("live") or as it looks while it is being arranged ("edit"); no window is ever shown,
    /// and the settings come from a throw-away folder so nothing of the player's own is read or written.</summary>
    private static void RunRenderCombatOverlayMode(string path, string mode, int scale)
    {
        Environment.SetEnvironmentVariable("AIONDPS_DATA_DIR", Path.Combine(Path.GetTempPath(), "aiondps-render-combat"));
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = new Ui.MeterSettings { CombatShowHealer = true, ShowBossHp = true, ShowOwnBars = true };
        string barsOff = Environment.GetEnvironmentVariable("AIONDPS_OWNBARS_OFF") ?? ""; // "hp", "mp", "stamina" or several: that bar switched off
        settings.OwnBarsHp = !barsOff.Contains("hp");
        settings.OwnBarsMp = !barsOff.Contains("mp");
        settings.OwnBarsStamina = !barsOff.Contains("stamina");
        if (Environment.GetEnvironmentVariable("AIONDPS_OWNBARS_ORDER") is { Length: > 0 } barOrder)
        {
            settings.OwnBarsOrder = barOrder.Split(',').ToList();
        }
        if (Environment.GetEnvironmentVariable("AIONDPS_LANG") is { Length: > 0 } language)
        {
            Ui.LocalizationManager.Instance.Language = language;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        bool designer = mode == "designer"; // each part on its own, as the overlay designer shows it: frame, handles, and the eye and the gear above
        bool edit = mode == "edit" || designer;
        var windows = new[] { new Ui.CombatOverlayWindow(Ui.CombatOverlayWindow.Part.Cast), new Ui.CombatOverlayWindow(Ui.CombatOverlayWindow.Part.Target), new Ui.CombatOverlayWindow(Ui.CombatOverlayWindow.Part.Hp), new Ui.CombatOverlayWindow(Ui.CombatOverlayWindow.Part.Own) };
        foreach (var window in windows)
        {
            window.ApplyLocked(!edit);
            window.SetEditing(edit);
            window.SampleWhenIdle = designer; // the designer shows sample entries in the cast bar and the target block
            window.Preview = designer;
        }

        string bossName = Aion2.Protocol.Aion2Npcs.NameOf(2300708, Ui.LocalizationManager.Instance.Language) ?? "Ruthilis of Pain";
        string? bossPicture = Aion2.Protocol.Aion2Artwork.BossThumbPath(2300708);
        var frame = mode == "edit"
            ? new Ui.CombatFrame(Array.Empty<Ui.CastRowData>(), null)
            : new Ui.CombatFrame(
                new[]
                {
                    new Ui.CastRowData(Aion2.Protocol.Aion2SkillNames.Display("Attack"), bossName, Ui.LocalizationManager.Instance["Combat.You"], true, false, false, 900, 1500, 650, null, Generic: true),
                    new Ui.CastRowData(Aion2.Protocol.Aion2SkillNames.DisplayOf(1801180), bossName, Ui.LocalizationManager.Instance["Combat.AllAround"], false, true, true, 400, 1900, null, null),
                },
                new Ui.TargetOfTargetData("Plague", bossName, Aion2.Protocol.Aion2Artwork.ClassEmblemPath("Cleric"), false, 12480, 20563,
                    new[]
                    {
                        new Ui.EffectData("Poison", null, "12", true),
                        new Ui.EffectData("Slow", null, "5", true),
                        new Ui.EffectData("Bleed", null, "9", true),
                    }),
                new Ui.BossHpData(1224000, 3400000, 1, "✓", Since: DateTime.Now - TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("AIONDPS_FIGHT_SECONDS") is { Length: > 0 } sec ? int.Parse(sec) : 151)), Own: new Aion2.Aion2OwnVitals(0, 30348, 41434, 3018, 3702, 96500, 153200));

        if (mode == "own")
        {
            // the own bars alone, locked and on nothing, to lay them over a picture of the game (values of 27 December 2026, 12:48:50)
            var bars = windows[^1];
            bars.Render(frame with { Own = new Aion2.Aion2OwnVitals(0, 30348, 41434, 3621, 3702, 23200, 153200) }, settings);
            var alone = (System.Windows.UIElement)bars.Content;
            alone.Measure(new System.Windows.Size(700, 500));
            alone.Arrange(new System.Windows.Rect(alone.DesiredSize));
            alone.UpdateLayout();
            var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(alone.DesiredSize.Width) * scale, (int)Math.Ceiling(alone.DesiredSize.Height) * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
            picture.Render(alone);
            var ownPng = new System.Windows.Media.Imaging.PngBitmapEncoder();
            ownPng.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));
            using (var ownFile = File.Create(path))
            {
                ownPng.Save(ownFile);
            }

            Console.WriteLine("render-combatoverlay: wrote " + path);
            Environment.Exit(0);
        }

        if (mode == "hpbar")
        {
            // the boss bar in several sizes below each other
            var list = new System.Windows.Controls.StackPanel { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2c, 0x38, 0x40)) };
            foreach ((int barWidth, int barHeight) in new[] { (280, 30), (370, 30), (310, 50), (480, 50), (760, 60), (200, 40) })
            {
                var bar = new Ui.HpBarView { Width = barWidth, Height = barHeight, Margin = new System.Windows.Thickness(12, 8, 12, 8), HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
                bar.Show(barWidth == 370 ? 123456789 : 6400, barWidth == 370 ? 234567890 : 10000, false, null, TimeSpan.FromSeconds(151));
                list.Children.Add(bar);
            }

            list.Measure(new System.Windows.Size(800, 1000));
            list.Arrange(new System.Windows.Rect(list.DesiredSize));
            list.UpdateLayout();
            var sizes = new System.Windows.Media.Imaging.RenderTargetBitmap((int)list.ActualWidth * scale, (int)list.ActualHeight * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
            sizes.Render(list);
            var sizesPng = new System.Windows.Media.Imaging.PngBitmapEncoder();
            sizesPng.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(sizes));
            using (var sizesFile = File.Create(path))
            {
                sizesPng.Save(sizesFile);
            }

            Console.WriteLine("render-combatoverlay: wrote " + path);
            Environment.Exit(0);
        }

        // the two windows one above the other, each as big as it wants to be
        var contents = new List<(System.Windows.UIElement Content, int Width, int Height)>();
        foreach (var window in windows)
        {
            window.Render(frame, settings);
            var part = designer ? window.PictureContent() : (System.Windows.UIElement)window.Content;
            part.Measure(new System.Windows.Size(700, 500));
            int pw = (int)Math.Ceiling(part.DesiredSize.Width), ph = (int)Math.Ceiling(part.DesiredSize.Height);
            part.Arrange(new System.Windows.Rect(0, 0, pw, ph));
            part.UpdateLayout();
            contents.Add((part, pw, ph));
        }

        if (designer)
        {
            string[] names = { "cast", "target", "hp", "own" };
            for (int i = 0; i < contents.Count; i++)
            {
                var (content, cw, ch) = contents[i];
                int pad = 28;
                var ground = new System.Windows.Controls.Border
                {
                    Width = cw + 2 * pad, Height = ch + 2 * pad,
                    Background = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x3a, 0x4a, 0x52), System.Windows.Media.Color.FromRgb(0x1c, 0x26, 0x2e), 60),
                };
                ground.Measure(new System.Windows.Size(ground.Width, ground.Height));
                ground.Arrange(new System.Windows.Rect(0, 0, ground.Width, ground.Height));
                var shot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ground.Width * scale, (int)ground.Height * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
                shot.Render(ground);
                var drawing = new System.Windows.Media.DrawingVisual();
                using (var dc = drawing.RenderOpen())
                {
                    dc.DrawRectangle(new System.Windows.Media.VisualBrush(content), null, new System.Windows.Rect(pad, pad, cw, ch));
                }

                shot.Render(drawing);
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
                string file = Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + "_" + names[i] + ".png");
                using (var stream = File.Create(file))
                {
                    png.Save(stream);
                }

                Console.WriteLine("render-combatoverlay: wrote " + file);
            }

            Environment.Exit(0);
        }

        int w = contents.Max(c => c.Width), h = contents.Sum(c => c.Height) + 8 * (contents.Count - 1);
        var backdrop = new System.Windows.Controls.Border
        {
            Width = w, Height = h,
            Background = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x3a, 0x4a, 0x52), System.Windows.Media.Color.FromRgb(0x1c, 0x26, 0x2e), 60),
        };
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w * scale, h * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        backdrop.Measure(new System.Windows.Size(w, h));
        backdrop.Arrange(new System.Windows.Rect(0, 0, w, h));
        if (Environment.GetEnvironmentVariable("AIONDPS_TRANSPARENT") != "1") // 1 = only the parts, on a see-through ground (for the website)
        {
            bitmap.Render(backdrop);
        }

        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            double y = 0;
            foreach (var (part, pw, ph) in contents)
            {
                dc.DrawRectangle(new System.Windows.Media.VisualBrush(part), null, new System.Windows.Rect(0, y, pw, ph));
                y += ph + 8;
            }
        }

        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-combatoverlay: wrote " + path + $" ({w}x{h}), boss picture: {(bossPicture is null ? "none" : "yes")}");
        Environment.Exit(0);
    }

    /// <summary>Draws the replay window at one moment of a made-up boss fight (eight players around a boss that winds up areas); no window is ever shown.</summary>
    private static void RunRenderReplayMode(string path, double seconds, int scale)
    {
        Environment.SetEnvironmentVariable("AIONDPS_DATA_DIR", Path.Combine(Path.GetTempPath(), "aiondps-render-replay"));
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        if (Environment.GetEnvironmentVariable("AIONDPS_LANG") is { Length: > 0 } language)
        {
            Ui.LocalizationManager.Instance.Language = language;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        DateTime start = new(2026, 10, 4, 12, 0, 0, DateTimeKind.Local);
        const int boss = 100;
        var random = new Random(11);
        string[] classes = { "Gladiator", "Templar", "Cleric", "Chanter", "Sorcerer", "Ranger", "Assassin", "Spiritmaster" };
        string[] names = { "Jinwoo", "Goku", "Ichigo", "Naruto", "Tsubasa", "Lyra", "Wendy", "Rin" };
        var tracks = new List<Combat.PositionTrack>();
        for (int i = 0; i < classes.Length; i++)
        {
            double phase = i * Math.PI / 4;
            var t = new List<int>();
            var x = new List<int>();
            var y = new List<int>();
            for (int ms = 0; ms <= 60000; ms += 700)
            {
                double radius = (i < 2 ? 450 : 900 + 150 * (i % 3)) + 120 * Math.Sin(ms / 5000.0 + i);
                double angle = phase + ms / 14000.0 * (i % 2 == 0 ? 1 : -1);
                t.Add(ms);
                x.Add((int)(radius * Math.Cos(angle) + random.Next(-40, 40)));
                y.Add((int)(radius * Math.Sin(angle) + random.Next(-40, 40)));
            }

            tracks.Add(new Combat.PositionTrack(i + 1, start, t.ToArray(), x.ToArray(), y.ToArray()));
        }

        tracks.Add(new Combat.PositionTrack(boss, start, new[] { 0, 60000 }, new[] { 0, 0 }, new[] { 0, 0 }));
        var windups = new List<Combat.WindupRecord>();
        var hits = new List<Combat.DamageEvent>();
        int[] skills = { 1236440, 1217430, 1223500 };
        for (int s = 3; s < 58; s += 4)
        {
            int skill = skills[(s / 4) % skills.Length];
            double angle = s * 0.9;
            windups.Add(new Combat.WindupRecord(start.AddSeconds(s), boss, skill, (s / 4) % 8 + 1, 1500, angle * 57.3 % 360, (int)(700 * Math.Cos(angle)), (int)(700 * Math.Sin(angle)), true));
            hits.Add(new Combat.DamageEvent(start.AddSeconds(s + 2.1), boss, (s / 4) % 8 + 1, 3000 + s * 10, false, "Attack", SkillId: skill));
        }

        var extras = new Combat.FightExtras(Array.Empty<Combat.SkillUse>(), Array.Empty<Combat.BuffEvent>(), new[] { new Combat.StaggerEvent(start.AddSeconds(30), boss, 0, 0, true) },
            new Dictionary<int, string>(), tracks, windups, new[] { new Combat.DeathRecord(start.AddSeconds(41), 5, start.AddSeconds(52)) },
            new[] { new Combat.HpSeries(boss, start, Enumerable.Range(0, 61).Select(s => s * 1000).ToArray(), Enumerable.Range(0, 61).Select(s => (short)(1000 - s * 15)).ToArray()) });
        var data = Combat.ReplayBuilder.Build(Aion2.Protocol.Aion2Npcs.NameOf(2300708, Ui.LocalizationManager.Instance.Language) ?? "Boss", extras, hits, start, start.AddSeconds(60),
            id => id == boss ? (Aion2.Protocol.Aion2Npcs.NameOf(2300708, Ui.LocalizationManager.Instance.Language) ?? "Boss", "", false) : (names[id - 1], classes[id - 1], true),
            skill => skill == 1236440 ? 520 : null, _ => Aion2.Protocol.Aion2SkillNames.Display("Attack"));
        var window = new Ui.FightReplayWindow(data);
        window.ShowAt(seconds);
        const double width = 960, height = 700;
        var content = (System.Windows.UIElement)window.Content;
        content.Measure(new System.Windows.Size(width, height));
        content.Arrange(new System.Windows.Rect(0, 0, width, height));
        content.UpdateLayout();
        content.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)width * scale, (int)height * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        var backdrop = new System.Windows.Controls.Border { Width = width, Height = height, Background = (System.Windows.Media.Brush)app.Resources["Brush.Window"] };
        backdrop.Measure(new System.Windows.Size(width, height));
        backdrop.Arrange(new System.Windows.Rect(0, 0, width, height));
        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-replay: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Draws the "window will turn transparent" message box into a picture; no window is ever shown.</summary>
    private static void RunRenderMessageBoxMode(string path)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var loc = Ui.LocalizationManager.Instance;
        var window = Ui.ThemedMessageBox.Build(null, string.Format(loc["Main.HideUiHint"], settings.HotkeyAllOverlays), loc["Main.HideUiHint.Title"], System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Information, loc["Main.HideUiHint.DontShow"], null, out _);
        // in the running meter the box takes its button/combo styles from the main window; here there is none, so they come from the settings window (same look)
        var styled = new Ui.SettingsWindow(settings);
        foreach (var type in new[] { typeof(System.Windows.Controls.Button) })
        {
            if (styled.Resources[type] is System.Windows.Style style)
            {
                window.Resources[type] = style;
            }
        }

        var content = (System.Windows.UIElement)window.Content;
        content.Measure(new System.Windows.Size(560, double.PositiveInfinity));
        int w = Math.Max(340, (int)Math.Ceiling(content.DesiredSize.Width)), h = (int)Math.Ceiling(content.DesiredSize.Height);
        content.Measure(new System.Windows.Size(w, h));
        content.Arrange(new System.Windows.Rect(0, 0, w, h));
        content.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-messagebox: wrote " + path);
        Environment.Exit(0);
    }

    private static void RunRenderFarmMap(string outDir, string[] keys)
    {
        _ = new System.Windows.Application();
        Ui.LocalizationManager.Instance.Language = Environment.GetEnvironmentVariable("AIONDPS_LANG") ?? "de";
        var states = (Aion2.Aion2CharacterStore.Load(Aion2.Aion2CharacterStore.DefaultPath)?.Pets ?? new())
            .ToDictionary(p => p.Id, p => new Aion2.Protocol.Aion2PetState(p.Id, p.Level, p.Progress));
        string? faction = Aion2.Protocol.Aion2Gather.OwnFaction();
        Directory.CreateDirectory(outDir);
        var maps = Aion2.Protocol.Aion2Maps.All.Concat(Aion2.Protocol.Aion2Maps.Instances).Where(m => keys.Length == 0 ? !m.Instance : keys.Contains(m.Key)).ToList();
        var stored = new List<Ui.FarmMade>();
        foreach (var map in maps)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var plan = Ui.FarmMapEngine.Plan(map, states, faction, Ui.LocalizationManager.Instance.Language, Ui.FarmMapRenderer.LandTest(map));
            if (plan.Spots.Count == 0)
            {
                Console.WriteLine($"{map.Key}: nothing to farm");
                continue;
            }

            string name = Ui.FarmMapRenderer.NameOf(map);
            string subtitle = $"{plan.MissingPets} pets · {DateTime.Now:dd.MM.yyyy HH:mm}";
            byte[] full = Ui.FarmMapRenderer.Render(plan, name, subtitle, true);
            File.WriteAllBytes(Path.Combine(outDir, map.Key + ".png"), full);
            stored.Add(new Ui.FarmMade(map.Key, name, Ui.FarmMapRenderer.Render(plan, name, subtitle, false), full, Ui.FarmMapStore.LegendOf(plan, subtitle)));
            Console.WriteLine($"{map.Key}: {plan.Spots.Count} spots, {plan.Points.Count} points, {plan.Guards.Count} guards, {plan.Elites.Count} elites, {timer.ElapsedMilliseconds} ms ({faction})");
        }

        if (stored.Count > 0)
        {
            Ui.FarmMapStore.Replace(stored); // the overlay / widget picture check reads these
        }

        Environment.Exit(0);
    }

    /// <summary>Layout check of the farm map widget / overlay: draws its body (the pictures of the last run in the data folder) into a picture; "designer" shows the header the overlay has while the designer is on.</summary>
    private static void RunRenderFarmView(string path, string kind, string? key)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add((System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        Ui.LocalizationManager.Instance.Language = Environment.GetEnvironmentVariable("AIONDPS_LANG") ?? "de";
        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        if (key is not null)
        {
            Ui.FarmMapView.ShowKey(key);
        }

        Ui.FarmMapView.ForOverlay = kind is "overlay" or "designer" or "legend";
        Ui.OverlayDesigner.ShowAsActiveForPicture(kind == "designer");
        double width = kind == "legend" ? 380 : 560, height = 460;
        var content = new System.Windows.Controls.Border { CornerRadius = new System.Windows.CornerRadius(8), Padding = new System.Windows.Thickness(12, 8, 12, 8), Child = kind == "legend" ? Ui.FarmMapView.LegendBody() : Ui.FarmMapView.Body() };
        content.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Brush.Panel");
        content.Measure(new System.Windows.Size(width, height));
        content.Arrange(new System.Windows.Rect(0, 0, width, height));
        content.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)width, (int)height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-farmview: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Picture of the designer's right-click panel of an overlay ("meter" = the live meter widget); nothing is shown or saved.</summary>
    private static void RunRenderDesignerPanel(string path, string widget)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add((System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        Ui.LocalizationManager.Instance.Language = Environment.GetEnvironmentVariable("AIONDPS_LANG") ?? "de";
        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        int mode = 0;
        Ui.WidgetKind.MeterMode = () => mode;
        Ui.WidgetKind.SetMeterMode = m => mode = m;
        System.Windows.FrameworkElement content;
        if (widget == "widget")
        {
            content = Ui.DashboardBoard.WidgetSettingsSheet(Ui.LocalizationManager.Instance["Hub.LiveMeter"]); // the gear of the dashboard widget
        }
        else if (widget is "loot-widget" or "craft-widget" or "assist-widget")
        {
            string toolWidget = widget[..widget.IndexOf('-')];
            content = Ui.DashboardBoard.WidgetSettingsSheet(toolWidget, toolWidget);
        }
        else if (widget == "network-widget")
        {
            content = Ui.DashboardBoard.WidgetSettingsSheet(Ui.LocalizationManager.Instance["Settings.Nav.Network"], "network");
        }
        else
        {
            var panel = new Ui.OpacityPanel(Ui.WidgetKind.OverlayPrefix + widget, () => { });
            content = (System.Windows.FrameworkElement)panel.Content;
            panel.Content = null;
        }

        var host = new System.Windows.Controls.Border { Background = System.Windows.Media.Brushes.Black, Child = content };
        host.Measure(new System.Windows.Size(600, 1200));
        host.Arrange(new System.Windows.Rect(0, 0, host.DesiredSize.Width, host.DesiredSize.Height));
        host.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(host.DesiredSize.Width), (int)Math.Ceiling(host.DesiredSize.Height), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(host);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-designer-panel: wrote " + path);
        Environment.Exit(0);
    }

    private static void RunRenderSettingsMode(string path, string tab)
    {
        var app = new System.Windows.Application();
        // The shared styles (ThemedSlider ...) are merged by the GUI start; the Settings window needs them here too.
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        if (Environment.GetEnvironmentVariable("AIONDPS_LANG") is { Length: > 0 } forcedLanguage)
        {
            Ui.LocalizationManager.Instance.Language = forcedLanguage; // pictures for the docs in a chosen language, whatever the user's settings say
        }
        else if (settings.Language.Length > 0)
        {
            Ui.LocalizationManager.Instance.Language = settings.Language; // so a layout can be checked in every language
        }

        if (int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_PET_RARE_MAX"), out int rareMax))
        {
            settings.PetRareMax = rareMax; // layout check only (nothing is saved here)
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        Aion2.Aion2FieldBosses.EnablePersistence(); // read-only here: the page shows the last lists the game sent
        var window = new Ui.SettingsWindow(settings);
        if (window.FindName("Nav" + (tab == "Interface" ? "Ui" : tab == "Capture" ? "Install" : tab)) is System.Windows.Controls.RadioButton nav)
        {
            nav.IsChecked = true;
        }

        if (Environment.GetEnvironmentVariable("AIONDPS_SPEECH_ON") is { Length: > 0 } && window.FindName("SpeechOnBox") is System.Windows.Controls.CheckBox speechOn)
        {
            speechOn.IsChecked = true; // layout check: the voice output block open
        }

        if (tab.ToLowerInvariant() is "network" or "loot" or "combat" or "timetable" or "boss" or "petmap" or "stream")
        {
            window.ShowModule(tab.ToLowerInvariant()); // the tool's own settings, without the sidebar
        }

        if (Environment.GetEnvironmentVariable("AIONDPS_LONGEST_PETS") is { Length: > 0 } longest && int.TryParse(longest, out int longestCount))
        {
            window.ShowLongestPetNames(longestCount); // layout check: the pets with the longest names in this language
        }

        if (Environment.GetEnvironmentVariable("AIONDPS_FARM_RESULT") is { Length: > 0 } farmResult)
        {
            window.ShowFarmResult(farmResult, Environment.GetEnvironmentVariable("AIONDPS_FARM_OVERLAY") == "1", Environment.GetEnvironmentVariable("AIONDPS_FARM_WIDGET") == "1", Environment.GetEnvironmentVariable("AIONDPS_FARM_PATH") ?? ""); // layout check: the result block of the farm map
        }

        if (Environment.GetEnvironmentVariable("AIONDPS_PET_REGION") is { Length: > 0 } regionGroup)
        {
            window.ShowPetRegionTab(regionGroup); // layout check: the Region tab of the pet page
        }

        string? rare = Environment.GetEnvironmentVariable("AIONDPS_PET_RARE");
        if (!string.IsNullOrEmpty(rare))
        {
            window.ShowPetRareTab(rare == "1" ? null : rare); // layout check: the Rare tab (the value is the key of the line to select, e.g. "verteron.2100079")
        }

        double width = 620, height = string.IsNullOrEmpty(rare) && tab != "Hotkeys" ? 740 : 1000;
        if (int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_HEIGHT"), out int customHeight))
        {
            height = Math.Clamp(customHeight, 200, 8000);
        }

        var content = (System.Windows.UIElement)window.Content;
        if (tab is "Pets" or "Gather" && window.TakePanel(tab == "Pets" ? "PanelPets" : "PanelGather") is { } taken)
        {
            // the page as the tools window shows it (layout check, nothing is saved)
            var body = new System.Windows.Controls.StackPanel { Margin = new System.Windows.Thickness(14) };
            body.Resources.MergedDictionaries.Add(window.Resources);
            body.Children.Add(taken);
            var host = new System.Windows.Controls.Border { Child = body };
            host.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Brush.Window");
            content = host;
            width = 860;
        }

        content.Measure(new System.Windows.Size(width, height));
        content.Arrange(new System.Windows.Rect(0, 0, width, height));
        content.UpdateLayout();
        int scale = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_SCALE"), out int sc) ? Math.Clamp(sc, 1, 4) : 1;
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)width * scale, (int)height * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine("render-settings: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>The real window logic with the real live capture, never shown: ticks once a second
    /// like the window's timer, presses Clear a third of the way through, and prints the row list
    /// every few seconds - to tell a capture/decoder problem from a window problem on a live game.</summary>
    private static void RunAion2UiLiveMode(int seconds)
    {
        // Write through at once and end the process by hand: the capture threads keep it alive
        // otherwise, and a killed process loses whatever stdout had buffered.
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        var app = new System.Windows.Application();
        var settings = Ui.MeterSettings.Load();
        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var window = new Ui.AppCore();
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var type = typeof(Ui.AppCore);
        Console.WriteLine("aion2-ui-live: window created, starting the live source...");
        type.GetMethod("StartCapture", flags)!.Invoke(window, new object?[] { settings });
        Console.WriteLine("aion2-ui-live: source started");
        var tick = type.GetMethod("OnPollTimerTick", flags)!;
        var clear = type.GetMethod("ClearDamageData", flags)!;
        var rows = (System.Collections.IList)type.GetField("_rows", flags)!.GetValue(window)!;
        var aggregator = type.GetField("_aggregator", flags)!.GetValue(window)!;
        var events = (System.Collections.ICollection)aggregator.GetType().GetProperty("Events")!.GetValue(aggregator)!;

        int clearAt = seconds / 3;
        for (int t = 1; t <= seconds; t++)
        {
            Thread.Sleep(1000);
            if (t <= 3)
            {
                Console.WriteLine($"[{t,3}s] ticking...");
            }

            tick.Invoke(window, new object?[] { null, EventArgs.Empty });
            if (t == clearAt)
            {
                clear.Invoke(window, null);
                Console.WriteLine($"[{t,3}s] >>> Clear pressed");
            }

            if (t % 5 == 0 || t == clearAt + 1)
            {
                string top = rows.Count > 0 ? string.Join(", ", rows.Cast<Ui.PlayerRow>().Take(3).Select(r => $"{r.Name} {r.Damage:N0}")) : "-";
                Console.WriteLine($"[{t,3}s] aggregator events {events.Count,5} | rows {rows.Count,3} | {top}");
            }
        }

        Environment.Exit(0);
    }

    /// <summary>Plays a recording through the packet source (no window) and prints the skill presets each time the game switches one.</summary>
    private static void RunAion2PresetCheck(string[] paths, string? store, int serverPort)
    {
        var source = new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load());
        var directory = (Aion2.Aion2EntityDirectory)source.Entities;
        var names = Aion2.Protocol.Aion2SkillNames.Load();
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        int last = -1;
        string lastSummary = "";
        DateTime clock = DateTime.UtcNow;
        directory.Clock = () => clock;
        if (store is not null)
        {
            directory.SavedOf = (name, server) => Aion2.Aion2CharacterStore.Load(store, name, server);
            if (Aion2.Aion2CharacterStore.Load(store) is { } saved)
            {
                directory.RestoreFrom(saved);
            }
        }

        foreach (var segment in paths.SelectMany(Aion2.Capture.SegmentRecording.Read)
                     .Where(s => s.Source.EndsWith(":" + serverPort, StringComparison.Ordinal) || s.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
                     .Select(s => s with { FromServer = s.Source.EndsWith(":" + serverPort, StringComparison.Ordinal) }))
        {
            clock = segment.Timestamp;
            source.Ingest(segment);
            string summary = Summarise();
            if (directory.ActivePreset != last || summary != lastSummary)
            {
                if (store is not null && directory.ToSaved() is { } snapshot)
                {
                    Aion2.Aion2CharacterStore.Save(store, snapshot);
                }

                Console.WriteLine($"{segment.Timestamp:HH:mm:ss.fff} active preset {directory.ActivePreset}: {summary}");
                last = directory.ActivePreset;
                lastSummary = summary;
            }
        }

        Console.WriteLine("final:");
        foreach (var preset in directory.LocalPresets)
        {
            Console.WriteLine($"  preset {preset.Index}{(preset.Active ? " (active)" : "")} seen {preset.SeenAt:HH:mm:ss}: {preset.Skills.Count} skills");
            Console.WriteLine("    stigmas: " + string.Join(", ", preset.Skills.Where(k => k.Stigma && k.SkillId % 10000 == 0).Select(k => $"{names.GetValueOrDefault(k.SkillId)} Lv{k.Level}")));
            foreach (var k in preset.Skills.Where(k => k.SkillId % 10000 == 0 && !k.Stigma && k.Stones is not null && k.Equipped))
            {
                Console.WriteLine($"    {names.GetValueOrDefault(k.SkillId),-20} Lv{k.Level,2}/{k.BaseLevel,-2} stones [{string.Join(",", k.Stones!)}]");
            }
        }

        string Summarise() => $"{directory.LocalCharacter?.Name}{(directory.LoginPending ? " (login)" : "")}, {directory.LocalDaevanion.Count} boards, {directory.LocalStats?.Count} stats: " + string.Join(", ", directory.LocalSkills.Where(k => k.Stigma && k.SkillId % 10000 == 0).Select(k => $"{names.GetValueOrDefault(k.SkillId)} {k.Level}")) + $" | {directory.LocalSkills.Count} skills, presets known {directory.LocalPresets.Count}";
    }

    /// <summary>
    /// Plays a recording through the meter's own window logic (no window is shown) and says, for every stay it recorded, how much each stream of the log holds: once at the moment
    /// the stay ended (what the automatic saving writes) and once at the end of the recording (what saving it by hand writes). Nothing is written to disk and no setting is changed.
    /// </summary>
    private static void RunAion2LogCheck(string path, int serverPort)
    {
        var app = new System.Windows.Application();
        Ui.ThemeManager.Apply(app, Ui.MeterSettings.Load());
        Ui.AppCore.Headless = true;
        var window = new Ui.AppCore();
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var type = typeof(Ui.AppCore);
        var source = new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load());
        type.GetField("_source", flags)!.SetValue(window, source);
        type.GetField("_liveSource", flags)!.SetValue(window, source);
        var recorder = (History.SessionRecorder)type.GetField("_sessions", flags)!.GetValue(window)!;
        var extrasFor = typeof(Ui.SessionDataService).GetMethod("ExtrasForSession", flags)!;
        var tick = type.GetMethod("OnPollTimerTick", flags)!;
        var atEnd = new Dictionary<int, string>();
        string Describe(Combat.FightExtras? x) => x is null ? "no extras" : $"uses {x.Uses.Count}, effects {x.Buffs.Count}, stagger {x.Staggers.Count}, tracks {x.Tracks?.Count ?? 0}, windups {x.Windups?.Count ?? 0}, deaths {x.Deaths?.Count ?? 0}, cooldown marks {x.Cooldowns?.Count ?? 0}";
        string saveDir = Path.Combine(Path.GetTempPath(), "aiondps-logcheck-" + Guid.NewGuid().ToString("N"));
        // the automatic saving as the meter does it when a stay ends, into a folder of this run (the player's settings are not read or changed)
        recorder.Ended += stay =>
        {
            var x = extrasFor.Invoke(window.SessionData, new object?[] { stay }) as Combat.FightExtras;
            string text = Describe(x);
            try
            {
                string file = History.SessionFile.AutoSave(stay, saveDir, x);
                History.SessionFile.LoadedSession back = History.SessionFile.Load(file);
                text += $" | file {new FileInfo(file).Length / 1024} KB reads back with {back.Events.Count} events, {back.Stay?.Extras?.Uses.Count ?? 0} uses, {back.Stay?.Extras?.Buffs.Count ?? 0} effects, {back.Avoids.Count} avoids";
            }
            catch (Exception ex)
            {
                text += " | SAVE FAILED: " + ex.Message;
            }

            atEnd[stay.Number] = text;
        };

        var segments = Aion2.Capture.SegmentRecording.Read(path)
            .Where(s => s.Source.EndsWith(":" + serverPort, StringComparison.Ordinal) || s.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
            .Select(s => s with { FromServer = s.Source.EndsWith(":" + serverPort, StringComparison.Ordinal) })
            .ToList();
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        int chunk = Math.Max(1, segments.Count / 400);
        for (int i = 0; i < segments.Count; i += chunk)
        {
            foreach (var segment in segments.Skip(i).Take(chunk))
            {
                source.Ingest(segment);
            }

            tick.Invoke(window, new object?[] { null, EventArgs.Empty });
        }

        Console.WriteLine($"aion2-log-check: {segments.Count} segments played, {recorder.Sessions.Count} stays");
        foreach (History.SessionInfo stay in recorder.Sessions)
        {
            string now = Describe(extrasFor.Invoke(window.SessionData, new object?[] { stay }) as Combat.FightExtras);
            Console.WriteLine($"  #{stay.Number} zone {stay.ZoneId} {stay.Kind} {stay.Start:HH:mm:ss}-{stay.End?.ToString("HH:mm:ss") ?? "open"} events {stay.Data.Events.Count} avoids {stay.Avoids.Count}");
            Console.WriteLine($"      when it ended: {(atEnd.TryGetValue(stay.Number, out string? at) ? at : "still open")}");
            Console.WriteLine($"      at the end of the recording: {now}");
            Console.WriteLine($"      capture: {(stay.CaptureStart is { } a && stay.CaptureEnd is { } b ? b.Since(a).ToString() : "-")}");
            if (stay.Kills.Count > 0 || stay.Avoids.Count > 0 || stay.Data.Events.Any(e => e.Kinds is { } k && (k & (Combat.HitKinds.ShieldBlock | Combat.HitKinds.IronWall | Combat.HitKinds.PerfectBlock)) != 0))
            {
                int withKiller = stay.Kills.Count(k => k.KillerObjectId is not null);
                int playerKills = stay.Kills.Count(k => k.VictimIsPlayer);
                string avoids = string.Join(", ", stay.Avoids.GroupBy(x => x.Kind).Select(g => $"{g.Key} {g.Count()}"));
                int shield = stay.Data.Events.Count(e => e.Kinds is { } k && (k & Combat.HitKinds.ShieldBlock) != 0);
                int iron = stay.Data.Events.Count(e => e.Kinds is { } k && (k & Combat.HitKinds.IronWall) != 0);
                int perfectBlock = stay.Data.Events.Count(e => e.Kinds is { } k && (k & Combat.HitKinds.PerfectBlock) != 0);
                Console.WriteLine($"      kills {stay.Kills.Count} (named killer {withKiller}, players {playerKills}); avoids: {(avoids.Length > 0 ? avoids : "none")}; hit flags shield block {shield}, iron wall {iron}, perfect block {perfectBlock}");
                foreach (var kill in stay.Kills.Where(k => k.KillerObjectId is not null).Take(2))
                {
                    Console.WriteLine($"        kill example: victim {stay.Names.GetValueOrDefault(kill.VictimObjectId) ?? "#" + kill.VictimObjectId} by {stay.Names.GetValueOrDefault(kill.KillerObjectId!.Value) ?? "#" + kill.KillerObjectId} with {Aion2.Protocol.Aion2SkillNames.NameOf(kill.SkillId)}");
                }
            }
            if (Environment.GetEnvironmentVariable("AIONDPS_LIST_DEATHS") == "1")
            {
                // Debug listing: every player death the stream announced and every death the hit-point log holds for a player.
                foreach (var kill in stay.Kills.Where(k => k.VictimIsPlayer))
                {
                    Console.WriteLine($"      TOD-MELDUNG {kill.Timestamp:HH:mm:ss} {stay.Names.GetValueOrDefault(kill.VictimObjectId) ?? "#" + kill.VictimObjectId} durch {(kill.KillerObjectId is int ko ? stay.Names.GetValueOrDefault(ko) ?? "#" + ko : "?")} mit {Aion2.Protocol.Aion2SkillNames.NameOf(kill.SkillId)}");
                }

                // Debug listing: the active share the overlay shows, per player of this stay.
                var activityMeter = new Combat.ActivityMeter();
                foreach (var ev in stay.Data.Events.OrderBy(e => e.Timestamp))
                {
                    activityMeter.Add(ev.SourceObjectId, ev.Timestamp);
                }

                foreach (int who in stay.Kills.Where(k => k.VictimIsPlayer).Select(k => k.VictimObjectId).Concat(stay.Data.Events.Select(e => e.SourceObjectId)).Distinct().Where(stay.Names.ContainsKey))
                {
                    if (activityMeter.ActivePercentOf(who) is double share)
                    {
                        Console.WriteLine($"      AKTIV {stay.Names[who],-14} {share,5:0.0} % (group active {activityMeter.GroupSeconds:0} s)");
                    }
                }

                if (extrasFor.Invoke(window.SessionData, new object?[] { stay }) is Combat.FightExtras { Deaths: { Count: > 0 } hpDeaths })
                {
                    var playerNames = stay.Kills.Where(k => k.VictimIsPlayer).Select(k => k.VictimObjectId).ToHashSet();
                    foreach (var d in hpDeaths.Where(d => stay.Names.ContainsKey(d.Entity) && playerNames.Contains(d.Entity)))
                    {
                        Console.WriteLine($"      HP-0-LOG    {d.At:HH:mm:ss} {stay.Names[d.Entity]} (revive {(d.RevivedAt is DateTime rv ? rv.ToString("HH:mm:ss") : "-")})");
                    }
                }
            }

            if (extrasFor.Invoke(window.SessionData, new object?[] { stay }) is Combat.FightExtras { Cooldowns: { Count: > 0 } marks })
            {
                var usedSkills = marks.Where(m => !m.Ready).GroupBy(m => Aion2.Protocol.Aion2SkillNames.NameOf(m.SkillId)).OrderByDescending(g => g.Count()).Take(6).Select(g => $"{g.Key} x{g.Count()}");
                Console.WriteLine($"      cooldown starts: {string.Join(", ", usedSkills)}");
                int me = marks[0].Actor;
                var rows = Combat.SkillBreakdown.For(stay.Data.Events.Where(e => e.SourceObjectId == me && !e.IsHeal).ToList()).Select(x => x.Skill).ToHashSet();
                var names = marks.Select(m => Aion2.Protocol.Aion2SkillNames.NameOf(m.SkillId)).Distinct().ToList();
                Console.WriteLine($"      of {names.Count} skills on the list, {names.Count(n => rows.Contains(n))} have the name of a damage skill of the player ({rows.Count} damage skills)");
            }
        }

        try { Directory.Delete(saveDir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }

        Environment.Exit(0);
    }

    private static void RunAion2UploadDryRun(string path, string serverName, int serverPort, string[] sendOnly)
    {
        var app = new System.Windows.Application();
        var settings = Ui.MeterSettings.Load();
        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var window = new Ui.AppCore();
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var type = typeof(Ui.AppCore);
        var source = new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load());
        type.GetField("_source", flags)!.SetValue(window, source);
        // A recording that starts after the login has no character record: the stored character of the last session (maybe another one) would be "self".
        // AION_OWN_NAME names the character the recording belongs to.
        if (Environment.GetEnvironmentVariable("AION_OWN_NAME") is { Length: > 0 } ownCharacter)
        {
            if (source.Entities is Aion2.Aion2EntityDirectory ownDirectory)
            {
                ownDirectory.SetConfiguredLocalName(ownCharacter);
                // the saved character of the last session (another one) must not be "self" either
                var characterField = typeof(Aion2.Aion2EntityDirectory).GetField("_character", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (characterField?.GetValue(ownDirectory) is Aion2.Aion2CharacterInfo { Restored: true })
                {
                    characterField.SetValue(ownDirectory, null);
                }
            }
        }

        var tick = type.GetMethod("OnPollTimerTick", flags)!;

        var segments = Aion2.Capture.SegmentRecording.Read(path)
            .Where(s => s.Source.EndsWith(":" + serverPort, StringComparison.Ordinal) || s.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
            .Select(s => s with { FromServer = s.Source.EndsWith(":" + serverPort, StringComparison.Ordinal) })
            .ToList();
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        var entries = window._mobBossEntries;
        Func<int, string, string, Upload.EncounterUploadRequest?> build = (id, fp, name) => window.Uploads.BuildEncounterUpload(id, fp, name);
        // The same slug the meter files real uploads under (UploadCoordinator.ServerSlug): "Europe - Kaisinel" is
        // aion2:europe-kaisinel. A plain space-to-dash replace gave "europe---kaisinel" and a second server row.
        string fingerprint = "aion2:" + System.Text.RegularExpressions.Regex.Replace(serverName.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

        // The meter clears its rows at a later map change, and an upload is built from the rows - so
        // like a real user, build while playing (after every step) and keep the fullest result per boss.
        var best = new Dictionary<int, Upload.EncounterUploadRequest>();
        int chunk = Math.Max(1, segments.Count / 400);
        for (int i = 0; i < segments.Count; i += chunk)
        {
            foreach (var segment in segments.Skip(i).Take(chunk))
            {
                source.Ingest(segment);
            }

            tick.Invoke(window, new object?[] { null, EventArgs.Empty });
            foreach (var entry in entries.ToList())
            {
                var (targetId, _, _) = entry;
                if (build(targetId, fingerprint, serverName) is Upload.EncounterUploadRequest request
                    && (!best.TryGetValue(targetId, out var old) || request.Participants.Sum(p => p.TotalDamage) >= old.Participants.Sum(p => p.TotalDamage)))
                {
                    best[targetId] = request;
                }
            }
        }

        Console.WriteLine($"aion2-upload-dryrun: {segments.Count} segments played; uploads that would be sent:");
        int uploads = 0;
        foreach (var (targetId, request) in best)
        {
            uploads++;
            if (Environment.GetEnvironmentVariable("AION_DRYRUN_BOSS_JSON") is { Length: > 0 } bossJsonDir)
            {
                // the request as the upload client would send it (same options), for checking it against the backend's schema
                File.WriteAllText(Path.Combine(bossJsonDir, $"boss-{uploads:00}.json"), System.Text.Json.JsonSerializer.Serialize(request, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull }));
            }

            Console.WriteLine($"  {request.BossNpcName} (entity {targetId}) NPC id {request.BossNpcId}, level {request.BossLevel}, max HP {request.BossMaxHp}, game {request.Game}, server {request.ServerName} [{request.ServerFingerprint}], {request.StartedAt:HH:mm:ss}-{request.EndedAt:HH:mm:ss} UTC, {request.Participants.Count} participant(s), {request.Participants.Count(p => p.IsSelf)} self");
            foreach (var d in request.BossDebuffs ?? Array.Empty<Upload.BuffUsageUpload>())
            {
                Console.WriteLine($"      boss effect {d.Skill,-26} id {d.SkillId,9} uptime {d.UptimePermille / 10.0,5:0.0}% x{d.Casts,-4} givers {(d.Givers is { Count: > 0 } dg ? string.Join("/", dg) : "-")}");
            }

            foreach (var p in request.Participants.OrderByDescending(x => x.TotalDamage))
            {
                Console.WriteLine($"      {p.Name,-12} {p.ClassName,-13} self={p.IsSelf,-5} damage {p.TotalDamage,9:N0} taken {p.DamageTaken,8:N0} heal {p.TotalHealing,7:N0} stagger {p.Stagger,5} power {(p.CombatPower is int power ? power.ToString("N0") : "-"),8} char {(p.CharacterId is int cid ? cid.ToString() : "-")} guild {p.Guild ?? "-"} profile {(p.Profile is null ? "-" : p.Profile.Source)} buffs {p.Buffs?.Count ?? 0} (group {p.Buffs?.Count(b => b.Givers is { Count: > 0 }) ?? 0})");
                if (p.Timeline?.Analysis is { } an)
                {
                    Console.WriteLine($"          analysis: boss damage in slices {an.Damage.Sum():N0} of {p.TotalDamage:N0} ({an.Damage.Count} x 5 s), add damage {an.AddDamage:N0}, dead {an.Dead.Where((_, i) => i % 2 == 1).Sum() / 10.0 - an.Dead.Where((_, i) => i % 2 == 0).Sum() / 10.0:0.0} s in {an.Dead.Count / 2} span(s), taken by {string.Join(", ", an.Taken.Take(4).Select(t => $"{t.From}/{t.Skill} {t.Total:N0}"))}");
                }

                if (Environment.GetEnvironmentVariable("AION_DRYRUN_BUFFS") == "1")
                {
                    foreach (var b in (p.Buffs ?? Array.Empty<Upload.BuffUsageUpload>()).Take(40))
                    {
                        Console.WriteLine($"          {b.Skill,-28} id {b.SkillId,9} uptime {b.UptimePermille / 10.0,5:0.0}% x{b.Casts,-4} givers {(b.Givers is { Count: > 0 } g ? string.Join("/", g) : "-")}");
                    }
                }
            }
        }

        if (window.Uploads.BuildProfilesUpload(fingerprint, serverName, false, null) is Upload.ProfilesUploadRequest profilesRequest)
        {
            if (Environment.GetEnvironmentVariable("AION_DRYRUN_JSON") is { Length: > 0 } jsonPath)
            {
                File.WriteAllText(jsonPath, System.Text.Json.JsonSerializer.Serialize(profilesRequest, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }));
            }

            Console.WriteLine($"aion2-upload-dryrun: the profile upload (no boss) would carry {profilesRequest.Participants.Count} player(s):");
            foreach (var pp in profilesRequest.Participants)
            {
                Console.WriteLine($"  {pp.Name,-14} {pp.ClassName,-13} {pp.Profile.Source,-5} level {pp.Profile.Level?.ToString() ?? "-"} gear {pp.Profile.Gear.Count} (enchant sum {pp.Profile.Gear.Sum(g => g.Enchant)}) legion {pp.Guild ?? "-"}");
            }

            if (profilesRequest.Participants.Select(pp => pp.Profile).FirstOrDefault(pr => pr.Pantheon is not null) is { Pantheon: { } pantheon })
            {
                Console.WriteLine($"aion2-upload-dryrun: the own Pantheon: {pantheon.Owned.Count} registered, setups " + string.Join(" | ",
                    pantheon.Presets.Select(x => $"preset {x.Preset}: " + string.Join(" ", x.Slots.Select(k => $"{k.Slot}:{k.Id}")))));
            }

            if (profilesRequest.Participants.Select(pp => pp.Profile).FirstOrDefault(pr => pr.Odyle is not null) is { Odyle: { } odyle })
            {
                Console.WriteLine($"aion2-upload-dryrun: the own Odyle energy: {odyle.Count?.ToString() ?? "-"} (+{odyle.Bonus?.ToString() ?? "-"}), items " + ((odyle.Complete ? "" : "[not complete] ") + string.Join(", ",
                    odyle.Stacks.Select(x => $"{Aion2.Protocol.Aion2ItemNames.NameOf(x.Item, "en")} x{x.Quantity} place {x.Place} until {(x.ExpiresMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(x.ExpiresMs).ToString("u") : "-")}"))));
            }
        }
        else
        {
            Console.WriteLine("aion2-upload-dryrun: the profile upload (no boss) would be EMPTY (no own character / class in this recording)");
        }

        if (source.Entities is Aion2.Aion2EntityDirectory directory)
        {
            var inspected = directory.InspectedPlayers();
            string roundTrip = Path.Combine(Path.GetTempPath(), "aion2-inspected-roundtrip.json");
            Aion2.Aion2CharacterStore.SaveInspected(roundTrip, inspected);
            var reloaded = Aion2.Aion2CharacterStore.LoadInspected(roundTrip);
            Console.WriteLine($"aion2-upload-dryrun: saved {inspected.Count} window(s), reloaded {reloaded.Count}, gear of the first {reloaded.FirstOrDefault()?.Gear.Count} item(s), enchant sum {reloaded.FirstOrDefault()?.Gear.Sum(g => g.Enchant)}");
            File.Delete(roundTrip);
            Console.WriteLine($"aion2-upload-dryrun: {inspected.Count} character window(s) of other players read; {directory.LocalSkills.Count(s => s.Stigma)} own stigma(s) marked");
            foreach (var player in inspected)
            {
                Console.WriteLine($"  {player.Name,-14} {Aion2.Protocol.Aion2SkillNames.ClassFromCode(player.ClassCode),-13} level {player.Level} gear score {player.GearScore} legion {player.Guild ?? "-"} titles [{string.Join(",", (player.Titles ?? Array.Empty<Aion2.Aion2TitleSlot>()).Select(t => t.TitleId))}] pets [{string.Join(" ", (player.Pets ?? Array.Empty<Aion2.Aion2Pet>()).Select(k => $"{k.SpeciesId}/{k.Level}:{string.Join("", k.Kinds)}"))}] boards [{string.Join(",", (player.BoardCounts ?? Array.Empty<Aion2.Aion2BoardCount>()).Select(b => $"{b.BoardId}={b.Count}"))}]: {string.Join(", ", player.Gear.Select(g => $"{g.SlotIndex}:{g.ItemId}+{g.Enchant}"))}");
            }
        }

        if (sendOnly.Length == 0)
        {
            Console.WriteLine($"aion2-upload-dryrun: {uploads} upload(s) would be sent. Nothing was sent.");
            Environment.Exit(0);
        }

        int sent = 0;
        foreach (string wanted in sendOnly)
        {
            string[] parts = wanted.Split('@');
            var match = best.Values.FirstOrDefault(r => r.BossNpcName == parts[0] && parts.Length == 2 && r.StartedAt.ToString("HH:mm") == parts[1]);
            if (match is null)
            {
                Console.WriteLine($"aion2-upload-dryrun: --send {wanted}: no such fight in this recording, skipped");
                continue;
            }

            // The recording has no login of its own character: the character of the last session shows as "self". AION_OWN_NAME names the real one.
            if (Environment.GetEnvironmentVariable("AION_OWN_NAME") is { Length: > 0 } realSelf)
            {
                if (!match.Participants.Any(p => p.Name == realSelf))
                {
                    Console.WriteLine($"aion2-upload-dryrun: --send {wanted}: {realSelf} is not in this fight, skipped");
                    continue;
                }

                match = match with { Participants = match.Participants.Where(p => p.Name == realSelf || !(p.IsSelf && p.TotalDamage == 0)).Select(p => p with { IsSelf = p.Name == realSelf }).ToList() };
            }

            var result = Upload.UploadClient.SendAsync(match).GetAwaiter().GetResult();
            Console.WriteLine($"aion2-upload-dryrun: --send {wanted}: {(result.Success ? "uploaded" : "FAILED " + result.Error)}");
            sent += result.Success ? 1 : 0;
        }

        Console.WriteLine($"aion2-upload-dryrun: {sent} of {sendOnly.Length} requested upload(s) sent.");
        Environment.Exit(0);
    }

    private static void RunAion2MeterDataMode(string path, string outPath, TimeSpan from, TimeSpan to)
    {
        var protocol = Aion2.Protocol.Aion2Protocol.Load();
        using var source = new Aion2.Aion2PacketCombatSource(protocol);
        var directory = (Aion2.Aion2EntityDirectory)source.Entities;
        DateTime clock = DateTime.MinValue;
        directory.Clock = () => clock;
        var events = new List<Combat.DamageEvent>();
        foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
        {
            bool fromServer = segment.Source.EndsWith(":13328", StringComparison.Ordinal);
            if (!fromServer && !segment.Destination.EndsWith(":13328", StringComparison.Ordinal))
            {
                continue;
            }

            clock = segment.Timestamp;
            source.Ingest(segment with { FromServer = fromServer });
            events.AddRange(source.Poll(false).Damage.Where(e => !e.IsHeal));
        }

        object Rows(IEnumerable<Combat.DamageEvent> hits, double seconds)
        {
            var list = hits.Where(e => directory.IsKnownPlayer(e.SourceObjectId) && directory.NameFor(e.SourceObjectId) is not null).GroupBy(e => e.SourceObjectId)
                .Select(g => new { id = g.Key, name = directory.NameFor(g.Key)!, cls = directory.ClassOf(g.Key) ?? "", faction = directory.FactionOf(g.Key) ?? "", damage = g.Sum(e => (long)e.Amount), active = g.Select(e => (long)(e.Timestamp - DateTime.MinValue).TotalSeconds).Distinct().Count() })
                .OrderByDescending(r => r.damage).ToList();
            long total = list.Sum(r => r.damage);
            return list.Select(r => new { r.name, cls = r.cls, r.faction, r.damage, dps = seconds > 0 ? r.damage / seconds : (r.active > 0 ? (double)r.damage / r.active : 0), share = total > 0 ? 100.0 * r.damage / total : 0 }).ToList();
        }

        var inWindow = events.Where(e => e.Timestamp.TimeOfDay >= from && e.Timestamp.TimeOfDay <= to).ToList();
        double allSeconds = inWindow.Count > 1 ? (inWindow.Max(e => e.Timestamp) - inWindow.Min(e => e.Timestamp)).TotalSeconds : 0;
        var all = Rows(inWindow, 0);
        var bosses = new List<object>();
        foreach ((int bossId, _) in directory.KnownBosses())
        {
            var onBoss = inWindow.Where(e => e.TargetObjectId == bossId).ToList();
            if (onBoss.Count < 50)
            {
                continue;
            }

            var resets = directory.HitPoints.ResetsOf(bossId);
            DateTime? runFrom = resets.Count > 0 ? resets[^1] : null;
            var run = BossFightRun(inWindow, bossId, runFrom, directory);
            if (run.Count == 0)
            {
                continue;
            }

            var bossHits = run.Where(e => e.TargetObjectId == bossId).ToList();
            DateTime first = bossHits.Min(e => e.Timestamp), last = bossHits.Max(e => e.Timestamp);
            double seconds = (last - first).TotalSeconds;
            long highest = directory.HitPoints.HighestSeen(bossId) ?? 0;
            long latest = directory.HitPoints.Latest(bossId)?.Hp ?? 0;
            bosses.Add(new
            {
                name = directory.MonsterNameFor(bossId) ?? "?", first = first.ToString("HH:mm:ss"), last = last.ToString("HH:mm:ss"), seconds,
                killed = latest <= 0, remainingPercent = highest > 0 ? 100.0 * latest / highest : 0, attempts = resets.Count(r => r >= inWindow.Min(e => e.Timestamp)) + 1,
                total = run.Sum(e => (long)e.Amount), rows = Rows(run, seconds),
            });
        }

        File.WriteAllText(outPath, System.Text.Json.JsonSerializer.Serialize(new { all, allSeconds, bosses = bosses.OrderBy(b => ((dynamic)b).first).Reverse().ToList() }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"aion2-meter-data: {inWindow.Count} hits, {bosses.Count} bosses -> {outPath}");
    }

    private static List<Combat.DamageEvent> BossFightRun(List<Combat.DamageEvent> events, int bossId, DateTime? from, Aion2.Aion2EntityDirectory directory)
        => Combat.BossFight.ShownHits(events, bossId, from, from is null ? null : DateTime.MaxValue, id => directory.BossNpcIdOf(id) is not null, id => directory.IsKnownMonster(id));

    private static void RunAion2SpeechMode(string path, string language)
    {
        System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal; // the player may be in the game meanwhile
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        void Print(string at, string text)
        {
            string spoken = Ui.SpokenForms.For(text, language);
            Console.WriteLine(at + text + (spoken == text ? "" : "\t" + spoken));
        }

        if (path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
        {
            foreach (string line in File.ReadLines(path))
            {
                Print("", line);
            }

            return;
        }

        var settings = new Ui.MeterSettings { SpeechOnYou = true, SpeechOnAll = true, SpeechLethalYou = true, SpeechLethalAll = true };
        var speech = new Ui.CastSpeech();
        var source = new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load());
        DateTime last = DateTime.MinValue;
        foreach (var segment in Aion2.Capture.SegmentRecording.Read(path))
        {
            bool fromServer = segment.Source.EndsWith(":13328", StringComparison.Ordinal);
            if (!fromServer && !segment.Destination.EndsWith(":13328", StringComparison.Ordinal))
            {
                continue;
            }

            source.Ingest(segment with { FromServer = fromServer });
            DateTime at = segment.Timestamp;
            if ((at - last).TotalMilliseconds < 80 || source.Entities is not Aion2.Aion2EntityDirectory dir)
            {
                continue;
            }

            last = at;
            dir.Clock = () => at;
            if (speech.Announcement(dir, settings, 0, at, language) is { } say)
            {
                Print($"{at:HH:mm:ss.f} ", say.Text);
            }
        }
    }

    private static void RunAion2UiTraceMode(string path, TimeSpan from, TimeSpan to)
    {
        System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal; // the player may be in the game meanwhile
        var app = new System.Windows.Application();
        var settings = Ui.MeterSettings.Load();
        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var window = new Ui.AppCore();
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var type = typeof(Ui.AppCore);
        var source = new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load());
        type.GetField("_source", flags)!.SetValue(window, source);
        type.GetField("_liveSource", flags)!.SetValue(window, source);
        if (Environment.GetEnvironmentVariable("AIONDPS_TRACE_AUTOBOSS") == "1")
        {
            Ui.TargetPickerService.FollowInHeadless = true;
            type.GetField("_autoBossView", flags)!.SetValue(window, true);
        }

        // AIONDPS_TRACE_DEADSERVER=1: every killed boss is uploaded as in the running program (the watch queues it, 4 s later its fight is built, then every 90 s what waits), to a server that
        // does not answer: each try fails after 21 s, as a refused connection does on Windows. The list has to go on with the next boss meanwhile. AIONDPS_TRACE_SERVERBACK=HH:mm:ss: from
        // then on it answers. AIONDPS_TRACE_WAIT: other seconds than 4 (the program looks once a second, so up to 5 pass after a death).
        TimeSpan serverBack = TimeSpan.TryParse(Environment.GetEnvironmentVariable("AIONDPS_TRACE_SERVERBACK"), out TimeSpan back) ? back : TimeSpan.MaxValue;
        DateTime nextRound = DateTime.MinValue;
        string waiting = System.IO.Path.Combine(Ui.MeterSettings.DataDirectory, "waiting-uploads");
        bool deadServer = Environment.GetEnvironmentVariable("AIONDPS_TRACE_DEADSERVER") == "1";
        var sending = new List<(DateTime Until, TaskCompletionSource<Upload.UploadResult> Answer)>();
        TimeSpan wait = TimeSpan.FromSeconds(double.TryParse(Environment.GetEnvironmentVariable("AIONDPS_TRACE_WAIT"), System.Globalization.CultureInfo.InvariantCulture, out double waitSeconds) ? waitSeconds : 4);
        var queued = new HashSet<int>();
        DateTime queuedAt = DateTime.MinValue;
        Ui.UploadCoordinator.WatchInHeadless = deadServer;
        DateTime clock = DateTime.MinValue;
        if (deadServer)
        {
            Ui.AutoUploadLog.Listener = line => Console.WriteLine($"{clock:HH:mm:ss} log: {line}");
            Ui.UploadCoordinator.SendEncounter = fight =>
            {
                if (clock.TimeOfDay >= serverBack)
                {
                    // what goes out is, byte for byte, what was written to the disk when the boss died
                    byte[] sent = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(fight, Upload.UploadClient.JsonOptions);
                    bool whole = Directory.GetFiles(waiting).Any(f => File.ReadAllBytes(f).AsSpan().SequenceEqual(sent));
                    Console.WriteLine($"{clock:HH:mm:ss} delivered: {fight.BossNpcName} of {fight.StartedAt.ToLocalTime():HH:mm:ss}, {fight.Participants.Count} players, {sent.Length:N0} bytes, unchanged {whole}");
                    return Task.FromResult(Upload.UploadResult.Ok);
                }

                var answer = new TaskCompletionSource<Upload.UploadResult>();
                sending.Add((clock.AddSeconds(21), answer));
                return answer.Task;
            };
        }

        void DeadServerStep(DateTime at)
        {
            clock = at;
            foreach (var due in sending.Where(s => s.Until <= at).ToList())
            {
                sending.Remove(due);
                due.Answer.SetResult(Upload.UploadResult.Failed("timeout"));
            }

            // the program's clock: it starts anew with every boss that joins, and its time is up after the wait
            if (window.Uploads._bossesToUpload.Except(queued).Any())
            {
                queuedAt = at;
            }

            queued = window.Uploads._bossesToUpload.ToHashSet();
            if (queued.Count > 0 && at - queuedAt >= wait)
            {
                Console.WriteLine($"{at:HH:mm:ss} upload of boss {string.Join(", ", queued)} starts, the server does not answer");
                _ = window.Uploads.UploadKilledBossesAsync();
            }

            if (at >= nextRound)
            {
                nextRound = at.AddSeconds(90);
                _ = window.Uploads.SendWaitingFightsAsync();
            }
        }

        var tick = type.GetMethod("OnPollTimerTick", flags)!;
        var rows = (System.Collections.IList)type.GetField("_rows", flags)!.GetValue(window)!;
        object? Field(string name) => type.GetField(name, flags)?.GetValue(window);
        Ui.LiveMeterHeader Header() => ((Ui.MeterRowsService)Field("MeterRows")!).MeterHeader;
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        DateTime lastTick = DateTime.MinValue, lastPrint = DateTime.MinValue;
        foreach (var segment in Aion2.Capture.SegmentRecording.Read(path))
        {
            bool fromServer = segment.Source.EndsWith(":13328", StringComparison.Ordinal);
            if (!fromServer && !segment.Destination.EndsWith(":13328", StringComparison.Ordinal))
            {
                continue;
            }

            source.Ingest(segment with { FromServer = fromServer });
            DateTime at = segment.Timestamp;
            if ((at - lastTick).TotalMilliseconds < 300)
            {
                continue;
            }

            lastTick = at;
            if (source.Entities is Aion2.Aion2EntityDirectory d)
            {
                d.Clock = () => at;
            }

            Ui.TargetPickerService.ClockNow = () => at;
            tick.Invoke(window, new object?[] { null, EventArgs.Empty });
            if (deadServer)
            {
                // whatever the player sees - rows, their values, the header, the chosen target - is watched while the uploads work: none of it may move
                var moved = new List<string>();
                var shown = (System.Collections.ObjectModel.ObservableCollection<Ui.PlayerRow>)rows;
                var watched = shown.ToList();
                System.Collections.Specialized.NotifyCollectionChangedEventHandler onList = (_, e) => moved.Add("list " + e.Action);
                System.ComponentModel.PropertyChangedEventHandler onRow = (_, e) => moved.Add("row " + e.PropertyName);
                string Head() => $"{Header().Target.Text}|{Header().Time.Text}|{Header().Mode.Text}|{Header().Rate.Text}|{Field("_selectedTargetId")}|{(Field("MobBossFilter") as System.Windows.Controls.ComboBox)?.SelectedIndex}";
                string head = Head();
                shown.CollectionChanged += onList;
                watched.ForEach(r => r.PropertyChanged += onRow);
                var took = System.Diagnostics.Stopwatch.StartNew();
                DeadServerStep(at);
                took.Stop();
                shown.CollectionChanged -= onList;
                watched.ForEach(r => r.PropertyChanged -= onRow);
                if (moved.Count > 0 || head != Head() || !ReferenceEquals(shown, Field("_rows")))
                {
                    Console.WriteLine($"{at:HH:mm:ss} THE VIEW MOVED during an upload: {moved.Count} changes ({string.Join(", ", moved.Distinct().Take(6))}), header {head} -> {Head()}");
                }

                if (took.ElapsedMilliseconds >= 20)
                {
                    Console.WriteLine($"{at:HH:mm:ss} upload work took {took.ElapsedMilliseconds} ms");
                }
            }

            if (at.TimeOfDay >= from && at.TimeOfDay <= to && (at - lastPrint).TotalSeconds >= 2)
            {
                lastPrint = at;
                string top = string.Join(", ", rows.Cast<Ui.PlayerRow>().Take(3).Select(r => $"{r.Name} {r.Damage:N0}"));
                var combo = Field("MobBossFilter") as System.Windows.Controls.ComboBox;
                string entries = combo is null ? "" : string.Join(" | ", combo.Items.OfType<System.Windows.Controls.ComboBoxItem>().Skip(1).Select(i => i.Content?.ToString()));
                Console.WriteLine($"{at:HH:mm:ss} target='{Header().Target.Text}' time={Header().Time.Text} rate={Header().Rate.Text} rows={rows.Count} [{top}] sel={Field("_selectedTargetId")} list: {entries}");
            }
        }

        // what the right list of the live meter page would show: before and after the meter is cleared
        var store = (Ui.LastInstanceStore)Field("_lastInstance")!;
        void PrintLast(string when)
        {
            Console.WriteLine($"last instance {when}: '{store.Title}' {store.Bosses.Count} bosses");
            foreach (Ui.BossSnapshot boss in store.Bosses)
            {
                Console.WriteLine($"  {boss.Name}: {(boss.Killed ? "killed" : boss.Wiped ? "wipe" : "open")} {boss.Seconds:0}s total {boss.Total:N0}, {boss.Rows.Count} players [{string.Join(", ", boss.Rows.Take(3).Select(r => r.Name + " " + r.Damage.ToString("N0")))}]");
            }
        }

        // AIONDPS_TRACE_RESTART=<recording after an update>: saves and starts anew as an update does, then goes on with that recording
        if (Environment.GetEnvironmentVariable("AIONDPS_TRACE_RESTART") is { Length: > 0 } goOn)
        {
            string Rows(Ui.AppCore core) => $"{core._rows.Count} rows [{string.Join(", ", core._rows.Take(4).Select(r => $"{r.Name} {r.Damage:N0}"))}], {core._aggregator.Events.Count:N0} events";
            string kept = System.IO.Path.Combine(Ui.MeterSettings.DataDirectory, "trace-restart.aiondps");
            Console.WriteLine("before the update: " + Rows(window));
            var took = System.Diagnostics.Stopwatch.StartNew();
            window.TrayUpdates.SaveRestartSnapshot(kept);
            Console.WriteLine($"saved in {took.ElapsedMilliseconds} ms, {new FileInfo(kept).Length:N0} bytes");
            var next = new Ui.AppCore();
            var nextSource = new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load());
            next._source = nextSource;
            next._liveSource = nextSource;
            took.Restart();
            next.TrayUpdates.TryRestoreRestartSnapshot(kept);
            Console.WriteLine($"after the update ({took.ElapsedMilliseconds} ms): " + Rows(next));
            foreach (var segment in Aion2.Capture.SegmentRecording.Read(goOn))
            {
                nextSource.Ingest(segment with { FromServer = segment.Source.EndsWith(":13328", StringComparison.Ordinal) });
                if ((segment.Timestamp - lastTick).TotalMilliseconds >= 300)
                {
                    lastTick = segment.Timestamp;
                    tick.Invoke(next, new object?[] { null, EventArgs.Empty });
                }
            }

            Console.WriteLine("and after the next recording: " + Rows(next));
        }

        PrintLast("at the end");
        type.GetMethod("ClearDamageData", flags)!.Invoke(window, null);
        PrintLast("after the clear");
        Environment.Exit(0);
    }

    private static void RunAion2UiTestMode(string path, int serverPort)
    {
        {
            var app = new System.Windows.Application();
            var settings = Ui.MeterSettings.Load();
            Ui.ThemeManager.Apply(app, settings);
            Ui.AppCore.Headless = true;
        var window = new Ui.AppCore();
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var type = typeof(Ui.AppCore);

            // Not Start()ed: no capture, the recording is fed in by hand, one chunk per timer tick.
            var source = new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load());
            type.GetField("_source", flags)!.SetValue(window, source);
            var tick = type.GetMethod("OnPollTimerTick", flags)!;
            var clear = type.GetMethod("ClearDamageData", flags)!;
            var rows = (System.Collections.IList)type.GetField("_rows", flags)!.GetValue(window)!;

            var segments = Aion2.Capture.SegmentRecording.Read(path)
                .Where(s => s.Source.EndsWith(":" + serverPort, StringComparison.Ordinal) || s.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
                .Select(s => s with { FromServer = s.Source.EndsWith(":" + serverPort, StringComparison.Ordinal) })
                .ToList();
            int chunk = Math.Max(1, segments.Count / 60);
            int next = 0;

            string Describe() => $"{rows.Count} row(s)" + (rows.Count > 0 ? ": " + string.Join(", ", rows.Cast<Ui.PlayerRow>().Take(4).Select(r => $"{r.Name} {r.Damage:N0}")) : "");

            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            Console.WriteLine($"aion2-ui-test: {segments.Count} segments fed from a second thread (like the capture), the window ticks once per 500 ms");

            // The feeder is the "capture thread": it hands segments to the source in small bursts.
            bool feederDone = false;
            var feeder = new Thread(() =>
            {
                try
                {
                    while (next < segments.Count)
                    {
                        foreach (var segment in segments.Skip(next).Take(chunk))
                        {
                            source.Ingest(segment);
                        }

                        next += chunk;
                        Thread.Sleep(250);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  !! feeder thread died: {ex.GetType().Name}: {ex.Message}");
                }

                feederDone = true;
            });
            feeder.Start();

            int ticks = 0;
            bool cleared = false;
            while (!feederDone && ticks < 400)
            {
                Thread.Sleep(500);
                tick.Invoke(window, new object?[] { null, EventArgs.Empty });
                ticks++;
                if (!cleared && next > segments.Count / 3)
                {
                    clear.Invoke(window, null);
                    cleared = true;
                    Console.WriteLine($"  [tick {ticks}] >>> Clear pressed: {Describe()}");
                }

                if (ticks % 10 == 0)
                {
                    Console.WriteLine($"  [tick {ticks}] fed {next}/{segments.Count} | {Describe()}");
                }
            }

            Console.WriteLine($"  end: {Describe()} (feeder finished: {feederDone})");
            Environment.Exit(0);
        }
    }

    private static void RunRenderPetMapMode(string path, string mapKey, double x, double y, bool guards = false)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var map = Aion2.Protocol.Aion2Maps.All.Concat(Aion2.Protocol.Aion2Maps.Instances).First(m => m.Key == mapKey);
        var chosen = settings.PetMapPets.Count > 0 ? settings.PetMapPets.ToHashSet() : new HashSet<int> { 1170, 1162, 1171, 1219 };
        var points = Aion2.Protocol.Aion2Maps.PointsOf(map, chosen).ToList();
        if (Environment.GetEnvironmentVariable("AIONDPS_AUTO_CENTER") is { Length: > 0 } && points.Count > 0)
        {
            // the picture is centred where the most spawn points lie close together
            var best = points.OrderByDescending(a => points.Count(b => Math.Abs(a.X - b.X) < 12000 && Math.Abs(a.Y - b.Y) < 12000)).First();
            x = best.X;
            y = best.Y;
        }

        var pets = points.Select(p => p.PetId).Distinct().OrderBy(i => i).ToList();
        var colors = pets.Select((id, i) => (id, i)).ToDictionary(t => t.id, t => Ui.PetMapPalette.Of(t.i));
        var window = new Ui.PetMapWindow();
        // AIONDPS_CUBES="dx,dy,dz;..." (metres from the player): sample Hidden Cubes with their heights, for the test picture
        var sampleCubes = (Environment.GetEnvironmentVariable("AIONDPS_CUBES") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Where(a => a.Length == 3).ToList();
        if ((guards || sampleCubes.Count > 0 || Environment.GetEnvironmentVariable("AIONDPS_AUTO_CENTER") is { Length: > 0 }) && window.Content is System.Windows.UIElement root)
        {
            // never shown: lay the frame out once so that the map knows how much of itself is visible
            root.Measure(new System.Windows.Size(Ui.PetMapWindow.ViewSize, Ui.PetMapWindow.ViewSize));
            root.Arrange(new System.Windows.Rect(0, 0, Ui.PetMapWindow.ViewSize, Ui.PetMapWindow.ViewSize));
            root.UpdateLayout();
        }

        // sample "live" monsters: every 7th spawn point within 120 m stands there right now
        var live = points.Where(p => Math.Abs(p.X - x) < 12000 && Math.Abs(p.Y - y) < 12000).Where((p, i) => i % 7 == 0).ToList();
        if (Environment.GetEnvironmentVariable("AIONDPS_LIVE_ONLY") is { Length: > 0 })
        {
            // around the player the game sends what stands there right now: there the map shows only those monsters, the unfilled spawn points are only outside that radius
            points = points.Where(p => Math.Abs(p.X - x) >= 12000 || Math.Abs(p.Y - y) >= 12000 || live.Contains(p)).ToList();
        }

        var gatherNamed = Aion2.Protocol.Aion2Gather.NamedPointsOf(map, Aion2.Protocol.Aion2Gather.Items().Where(i => i.Count > 0).Select(i => i.Key).ToHashSet());
        var gatherPoints = gatherNamed.Select(g => (g.Item.Kind + "|" + g.Item.Key, g.X, g.Y)).ToList();
        Console.WriteLine($"render-petmap: collectible places on {map.Title}: {gatherPoints.Count}, of them Large Hidden Cubes: {gatherNamed.Count(g => g.Item.Key == Aion2.Aion2EntityDirectory.LargeCubeKey)}");
        window.Render(map, x, y, settings.PetMapRadius, settings.PetMapOpacity, points.ToList(), live, colors,
            gatherPoints,
            guards: guards ? new List<(float X, float Y)> { ((float)x + 1500, (float)y + 700), ((float)x - 1200, (float)y - 400), ((float)x - 30000, (float)y + 5000), ((float)x + 9000, (float)y - 21000) } : null);
        // AIONDPS_LARGE_CUBES="dx,dy,dz;..." (metres from the player): sample Large Hidden Cubes (purple mark), drawn with the small ones
        var sampleLarge = (Environment.GetEnvironmentVariable("AIONDPS_LARGE_CUBES") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Where(a => a.Length == 3).ToList();
        if (sampleCubes.Count > 0 || sampleLarge.Count > 0)
        {
            sampleCubes = sampleCubes.Concat(sampleLarge).ToList();
            window.CubeHeights = sampleCubes.Select(a => ((float)(x + a[0] * 100), (float)(y + a[1] * 100), (float)(a[2] * 100))).ToList();
            colors[-1] = System.Windows.Media.Colors.Gold;
            colors[-2] = System.Windows.Media.Color.FromRgb(0xB5, 0x65, 0xFF);
            int small = sampleCubes.Count - sampleLarge.Count;
            window.Render(map, x, y, settings.PetMapRadius, settings.PetMapOpacity, points.ToList(), sampleCubes.Select((a, i) => (i < small ? -1 : -2, (float)(x + a[0] * 100), (float)(y + a[1] * 100))).ToList(), colors, null);
        }

        var list = new Ui.PetListWindow();
        list.Render(pets.Select(id => (colors[id], Aion2.Protocol.Aion2Pets.PetName(id, "en") ?? "?", "Level 2 · 22/75", "104 m", false)).ToList());
        var visual = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2a, 0x36, 0x2c)) };
        foreach (var overlay in new System.Windows.Window[] { window, list })
        {
            var content = (System.Windows.UIElement)overlay.Content;
            overlay.Content = null;
            visual.Children.Add(content);
        }

        visual.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        visual.Arrange(new System.Windows.Rect(visual.DesiredSize));
        visual.UpdateLayout();
        int w = (int)Math.Ceiling(visual.DesiredSize.Width), h = (int)Math.Ceiling(visual.DesiredSize.Height);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine($"render-petmap: wrote {path} ({points.Count} points of {pets.Count} pets on {map.Title}); tiles shown {window.TilesShown}: {window.TileDebug}");
        Environment.Exit(0);
    }

    /// <summary>Draws the pet farming overlay (pet level of the targeted monster) with a made-up pet into a picture; no window is ever shown.</summary>
    private static void RunRenderPetFarmMode(string path)
    {
        Environment.SetEnvironmentVariable("AIONDPS_DATA_DIR", Path.Combine(Path.GetTempPath(), "aiondps-render-petfarm"));
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = new Ui.MeterSettings();
        if (Environment.GetEnvironmentVariable("AIONDPS_LANG") is { Length: > 0 } language)
        {
            Ui.LocalizationManager.Instance.Language = language;
        }

        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var loc = Ui.LocalizationManager.Instance;
        string[] pets = { "Sylph", "Kibelisk" };
        string[] levels = { string.Format(loc["PetFarm.Level"], 7) + " (12/25)", loc["PetFarm.NotOwned"] };
        var lines = new System.Windows.Controls.StackPanel();
        for (int i = 0; i < pets.Length; i++)
        {
            lines.Children.Add(Ui.PetFarmWindow.BuildRow(pets[i], levels[i]));
        }

        var panel = new System.Windows.Controls.Border
        {
            CornerRadius = new System.Windows.CornerRadius(6), Padding = new System.Windows.Thickness(8, 5, 8, 5), Child = lines,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0xB0, 0, 0, 0)),
            LayoutTransform = new System.Windows.Media.ScaleTransform(2, 2),
        };
        var visual = new System.Windows.Controls.Border { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2a, 0x36, 0x2c)), Padding = new System.Windows.Thickness(12), Child = panel };
        visual.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        visual.Arrange(new System.Windows.Rect(visual.DesiredSize));
        visual.UpdateLayout();
        int w = (int)Math.Ceiling(visual.DesiredSize.Width), h = (int)Math.Ceiling(visual.DesiredSize.Height);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine($"render-petfarm: wrote {path}");
        Environment.Exit(0);
    }

    /// <summary>The labels on the pet cards of the Black Cloud shop, drawn over a picture of the shop (the whole game window) into a new picture; no window is shown.</summary>
    private static void RunRenderShopCardsMode(string path, string picture)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        Ui.AppCore.Headless = true;
        if (Environment.GetEnvironmentVariable("AIONDPS_LANG") is { Length: > 0 } language)
        {
            Ui.LocalizationManager.Instance.Language = language;
        }

        var shop = new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.GetFullPath(picture)));
        int w = shop.PixelWidth, h = shop.PixelHeight;
        // the special tab of 11 October as its frame listed it, the levels as the login frame reported them; bat and floater were not owned (2 souls and none)
        var pets = new (int Pet, int Slot)[] { (1041, 5), (1108, 6), (1118, 7), (1128, 8), (1161, 9) }.Select(p => new Aion2.Protocol.Aion2ShopPet(p.Pet, p.Slot)).ToList();
        var owned = new (int, int, int)[] { (1041, 0, 2), (1108, 1, 18), (1118, 2, 17), (1128, 1, 6) }.Select(s => new Aion2.Protocol.Aion2PetState(s.Item1, s.Item2, s.Item3)).ToDictionary(p => p.PetId);
        double scale = Ui.ShopLayout.Scale(w, h);
        var area = Ui.ShopLayout.Area;
        var labels = new System.Windows.Controls.Viewbox { Width = area.Width * scale, Height = area.Height * scale, Child = Ui.ShopCardsWindow.Build(pets, owned) };
        System.Windows.Controls.Canvas.SetLeft(labels, w / 2.0 + area.X * scale);
        System.Windows.Controls.Canvas.SetTop(labels, area.Y * scale);
        var visual = new System.Windows.Controls.Canvas { Width = w, Height = h };
        visual.Children.Add(new System.Windows.Controls.Image { Source = shop, Width = w, Height = h, Stretch = System.Windows.Media.Stretch.Fill });
        visual.Children.Add(labels);
        visual.Measure(new System.Windows.Size(w, h));
        visual.Arrange(new System.Windows.Rect(0, 0, w, h));
        visual.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        Console.WriteLine($"render-shop-cards: wrote {path}");
        Environment.Exit(0);
    }

    private static void RunPetFarmReadMode(string path, string language)
    {
        using var frame = new System.Drawing.Bitmap(path);
        var bars = Ui.PetFarmReader.FindBars(frame);
        Console.WriteLine($"petfarm-read: {frame.Width}x{frame.Height}, {bars.Count} red bar(s): " + string.Join(", ", bars.Take(5).Select(b => $"{b.X},{b.Y} {b.Width}x{b.Height}")));
        var reader = new Ui.PetFarmReader();
        string? name = reader.ReadTargetNameAsync(frame, language).GetAwaiter().GetResult();
        Console.WriteLine($"petfarm-read: recognised '{name}'");
        if (name is not null)
        {
            var match = Ui.PetFarmReader.Match(name);
            Console.WriteLine(match is null ? "petfarm-read: no pet monster" : $"petfarm-read: monster '{match.Value.Name}' -> pet(s) " +
                string.Join(", ", match.Value.Pets.Select(p => $"{Aion2.Protocol.Aion2Pets.PetName(p, language)} ({p})")));
        }
    }

    /// <summary>Average hit per skill out of recordings, for <see cref="Aion2.Protocol.Aion2HitAverages"/>. Only exact hits of players on
    /// monsters count (no ticks, no heals, no estimates); the biggest 1 % of each skill are left out as outliers (a placeholder or a stacked burst).</summary>
    private static void RunAion2SkillAverages(string[] args)
    {
        string output = args[1];
        int port = 13328;
        var files = new List<string>();
        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--port" && i + 1 < args.Length)
            {
                port = int.Parse(args[++i]);
            }
            else
            {
                files.Add(args[i]);
            }
        }

        var protocol = Aion2.Protocol.Aion2Protocol.Load();
        var bySkill = new Dictionary<int, List<long>>();
        foreach (string path in files)
        {
            using var source = new Aion2.Aion2PacketCombatSource(protocol);
            var directory = (Aion2.Aion2EntityDirectory)source.Entities;
            var hits = new List<(int Source, int Target, int Skill, long Amount)>();
            try
            {
                foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
                {
                    bool fromServer = segment.Source.EndsWith(":" + port, StringComparison.Ordinal);
                    if (!fromServer && !segment.Destination.EndsWith(":" + port, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    source.Ingest(segment with { FromServer = fromServer });
                    foreach (Combat.DamageEvent e in source.Poll(false).Damage)
                    {
                        if (!e.IsHeal && !e.IsTick && !e.Estimated && e.SkillId > 0)
                        {
                            hits.Add((e.SourceObjectId, e.TargetObjectId, e.SkillId, e.Amount));
                        }
                    }
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // a recording still being written ends in half a line: what was read before it counts
            }

            // Judged at the end of the recording, when the directory knows who is a monster and who a player.
            int kept = 0;
            foreach (var hit in hits)
            {
                if (directory.NpcIdOf(hit.Target) is null || directory.NpcIdOf(hit.Source) is not null || directory.IsKnownPlayer(hit.Target))
                {
                    continue;
                }

                if (!bySkill.TryGetValue(hit.Skill, out List<long>? list))
                {
                    bySkill[hit.Skill] = list = new List<long>();
                }

                list.Add(hit.Amount);
                kept++;
            }

            Console.WriteLine($"aion2-skill-averages: {Path.GetFileName(path)}: {hits.Count} hit(s), {kept} on monsters");
        }

        static (long Average, int Samples) Summarize(List<long> amounts)
        {
            amounts.Sort();
            int keep = amounts.Count >= 100 ? amounts.Count - amounts.Count / 100 : amounts.Count;
            return ((long)Math.Round(amounts.Take(keep).Average()), amounts.Count);
        }

        var skills = bySkill.OrderBy(kv => kv.Key).ToDictionary(kv => kv.Key, kv => Summarize(kv.Value));
        var families = bySkill.GroupBy(kv => kv.Key / 10).OrderBy(g => g.Key)
            .ToDictionary(g => g.Key, g => Summarize(g.SelectMany(kv => kv.Value).ToList()));
        using (var stream = File.Create(output))
        using (var writer = new System.Text.Json.Utf8JsonWriter(stream, new System.Text.Json.JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("generated", DateTime.UtcNow.ToString("yyyy-MM-dd"));
            writer.WriteString("note", "Average hit of a skill (players' exact hits on monsters, top 1 percent left out) from recordings; read by Aion2HitAverages for the world boss estimate. Made by: AionDPS aion2-skill-averages.");
            writer.WriteNumber("recordings", files.Count);
            foreach ((string name, Dictionary<int, (long Average, int Samples)> table) in new[] { ("skills", skills), ("families", families) })
            {
                writer.WriteStartObject(name);
                foreach (var (id, row) in table.Where(kv => kv.Value.Samples >= 3))
                {
                    writer.WriteStartObject(id.ToString());
                    writer.WriteNumber("avg", row.Average);
                    writer.WriteNumber("n", row.Samples);
                    writer.WriteEndObject();
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        Console.WriteLine($"aion2-skill-averages: {skills.Count} skill(s), {skills.Count(kv => kv.Value.Samples >= Aion2.Protocol.Aion2HitAverages.MinSamples)} with {Aion2.Protocol.Aion2HitAverages.MinSamples}+ hits, written to {output}");
    }

    /// <summary>Draws the crafting tool (the page with its overlay, and the configuration window) into one picture: a made-up plan, the stock of a recording; no window is ever shown.</summary>
    private static void RunRenderCraftMode(string path, string recording, string language)
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        Ui.LocalizationManager.Instance.Language = language.Length > 0 ? language : settings.Language.Length > 0 ? settings.Language : "de";
        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        // in the running meter the buttons, combo boxes, check boxes and scroll bars take their styles from the main window: it is made (never shown) to take them from there
        var hostWindow = new Ui.AppCore();
        foreach (var type in new[] { typeof(System.Windows.Controls.Button), typeof(System.Windows.Controls.ComboBox), typeof(System.Windows.Controls.ComboBoxItem), typeof(System.Windows.Controls.CheckBox), typeof(System.Windows.Controls.Primitives.ScrollBar), typeof(System.Windows.Controls.ToolTip), typeof(System.Windows.Controls.MenuItem) })
        {
            if (Ui.ControlStyles.Of(type) is System.Windows.Style style)
            {
                app.Resources[type] = style;
            }
        }

        Aion2.Aion2Stock.Reset();
        if (recording.Length > 0)
        {
            using var source = new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load());
            foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(recording))
            {
                bool fromServer = segment.Source.EndsWith(":13328", StringComparison.Ordinal);
                if (!fromServer && !segment.Destination.EndsWith(":13328", StringComparison.Ordinal))
                {
                    continue;
                }

                source.Ingest(segment with { FromServer = fromServer });
                source.Poll(false);
            }
        }

        Aion2.CraftPlan.ReplaceFor("", new[]
        {
            new Aion2.CraftEntry { Recipe = 314016004, Count = 20 }, new Aion2.CraftEntry { Recipe = 314036002, Count = 10 },
            new Aion2.CraftEntry { Recipe = 111025001, Count = 1, AccountWide = false }, new Aion2.CraftEntry { Recipe = 213034001, Count = 2 },
            new Aion2.CraftEntry { Recipe = 514085002, Count = 10, AccountWide = false },
        });

        var craftPage = new Ui.CraftPage(() => null);
        var module = new Ui.ModulePage("", craftPage, s => true, (s, v) => { }, () => { }, s => { }, null, craftPage.ModeBar);
        // the page inside the tools window, with its title bar and its list of tools
        var groups = Ui.ToolsWindow.Groups();
        var toolsWindow = new Ui.ToolsWindow(groups, id => id == "craft" ? new Ui.ToolPage { Content = module } : null, _ => { });
        toolsWindow.Select("craft");
        var page = (System.Windows.UIElement)toolsWindow.Content;
        toolsWindow.Content = null;
        var results = Ui.CraftText.Results(null, settings);
        var overlayLines = Ui.CraftOverlayController.OverlayLines(results, settings, sample: false);
        var overlay = new Ui.CraftOverlayWindow();
        overlay.Render(overlayLines.Caption, overlayLines.Lines, overlayLines.More);
        var overlayContent = overlay.DetachBody()!;
        var window = new Ui.CraftConfigWindow(() => null);
        // the whole frame of the window (title bar with icon, title, minimize and close), lifted out of the never shown window
        var config = (System.Windows.UIElement)window.Content;
        window.Content = null;

        System.Windows.Media.Brush back = (System.Windows.Media.Brush)app.Resources["Brush.Window"] ?? System.Windows.Media.Brushes.Black;
        // one part only (AIONDPS_PART = window | config | overlay), for the pictures of the website: AIONDPS_RENDER_SCALE=2 makes them sharp, the overlay is drawn on a see-through ground
        string part = Environment.GetEnvironmentVariable("AIONDPS_PART") ?? "all";
        if (part is "window" or "config" or "overlay")
        {
            int pictureScale = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_RENDER_SCALE"), out int ps) && ps is >= 1 and <= 4 ? ps : 1;
            System.Windows.FrameworkElement single = part switch
            {
                "window" => new System.Windows.Controls.Border { Width = 980, Height = 640, Background = back, Child = page },
                "config" => new System.Windows.Controls.Border { Width = 720, Height = 1030, Background = back, Child = config },
                _ => new System.Windows.Controls.Border { Child = overlayContent, HorizontalAlignment = System.Windows.HorizontalAlignment.Left },
            };
            single.Measure(new System.Windows.Size(1200, 2400));
            int sw = (int)Math.Ceiling(single.DesiredSize.Width), sh = (int)Math.Ceiling(single.DesiredSize.Height);
            single.Measure(new System.Windows.Size(sw, sh));
            single.Arrange(new System.Windows.Rect(0, 0, sw, sh));
            single.UpdateLayout();
            var shot = new System.Windows.Media.Imaging.RenderTargetBitmap(sw * pictureScale, sh * pictureScale, 96 * pictureScale, 96 * pictureScale, System.Windows.Media.PixelFormats.Pbgra32);
            shot.Render(single);
            var shotEncoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            shotEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
            using (var shotFile = File.Create(path))
            {
                shotEncoder.Save(shotFile);
            }

            Console.WriteLine($"render-craft: wrote {path} ({part}, {sw}x{sh} at x{pictureScale})");
            Environment.Exit(0);
        }

        var left = new System.Windows.Controls.StackPanel { Width = 980 };
        left.Children.Add(new System.Windows.Controls.Border { Width = 980, Height = 860, Background = back, Child = page });
        var strip = new System.Windows.Controls.Border { Padding = new System.Windows.Thickness(20), Background = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x3a, 0x4a, 0x52), System.Windows.Media.Color.FromRgb(0x1c, 0x26, 0x2e), 60) };
        strip.Child = new System.Windows.Controls.Border { Child = overlayContent, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        left.Children.Add(strip);
        var right = new System.Windows.Controls.Border { Width = 720, Height = 1030, Background = back, Child = config, VerticalAlignment = System.Windows.VerticalAlignment.Top };
        var root = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Background = System.Windows.Media.Brushes.Black };
        root.Children.Add(left);
        root.Children.Add(new System.Windows.Controls.Border { Width = 20 });
        root.Children.Add(right);
        root.Measure(new System.Windows.Size(1740, 2400));
        root.Arrange(new System.Windows.Rect(0, 0, 1740, root.DesiredSize.Height));
        root.UpdateLayout();
        int w = 1740, h = (int)Math.Ceiling(root.DesiredSize.Height);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
        {
            encoder.Save(file);
        }

        // the question every configuration window asks when it is closed with changes
        var ask = Ui.ThemedMessageBox.Build(null, Ui.LocalizationManager.Instance["Config.Unsaved"], Ui.LocalizationManager.Instance["Craft.ConfigTitle"], System.Windows.MessageBoxButton.YesNoCancel,
            System.Windows.MessageBoxImage.Question, null, null, out _, (Ui.LocalizationManager.Instance["Config.Save"], Ui.LocalizationManager.Instance["Config.Discard"], Ui.LocalizationManager.Instance["Config.Cancel"]));
        ask.MinWidth = 0;
        var dialog = (System.Windows.UIElement)ask.Content;
        dialog.Measure(new System.Windows.Size(560, double.PositiveInfinity));
        int dw = (int)Math.Ceiling(dialog.DesiredSize.Width), dh = (int)Math.Ceiling(dialog.DesiredSize.Height);
        dialog.Measure(new System.Windows.Size(dw, dh));
        dialog.Arrange(new System.Windows.Rect(0, 0, dw, dh));
        dialog.UpdateLayout();
        var dialogBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(dw, dh, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        dialogBitmap.Render(dialog);
        var dialogEncoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        dialogEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(dialogBitmap));
        using (var file = File.Create(Path.ChangeExtension(path, null) + "-dialog.png"))
        {
            dialogEncoder.Save(file);
        }

        Console.WriteLine("render-craft: wrote " + path);
        Environment.Exit(0);
    }

    /// <summary>Checks that the settings window knows when something was changed (it asks before it closes then): the state read from the controls is the same twice and differs after a change. No window is shown.</summary>
    private static void RunSettingsDirtyCheckMode()
    {
        var app = new System.Windows.Application();
        app.Resources.MergedDictionaries.Add(
            (System.Windows.ResourceDictionary)System.Windows.Application.LoadComponent(new Uri("/Ui/Styles/Shared.xaml", UriKind.Relative)));
        var settings = Ui.MeterSettings.Load();
        Ui.ThemeManager.Apply(app, settings);
        Ui.AppCore.Headless = true;
        var window = new Ui.SettingsWindow(settings);
        var snapshot = typeof(Ui.SettingsWindow).GetMethod("Snapshot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        string first = (string)snapshot.Invoke(window, null)!;
        string second = (string)snapshot.Invoke(window, null)!;
        var box = (System.Windows.Controls.CheckBox)window.FindName("AlwaysOnTopBox");
        box.IsChecked = !(box.IsChecked ?? false);
        string changed = (string)snapshot.Invoke(window, null)!;
        box.IsChecked = !(box.IsChecked ?? false);
        string back = (string)snapshot.Invoke(window, null)!;
        Console.WriteLine($"settings-dirty-check: stable {first == second}, changed after a switch {changed != first}, back to the start {back == first}");
        Environment.Exit(first == second && changed != first && back == first ? 0 : 1);
    }

    /// <summary>Replays a recording and prints the three stocks the crafting tool counts (see <see cref="Aion2.Aion2Stock"/>); no window, nothing saved.</summary>
    private static void RunAion2StockCheckMode(string path, int serverPort)
    {
        var protocol = Aion2.Protocol.Aion2Protocol.Load();
        using var source = new Aion2.Aion2PacketCombatSource(protocol);
        Aion2.Aion2Stock.Reset();
        Aion2.Aion2Recipes.Reset();
        foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
        {
            bool fromServer = segment.Source.EndsWith(":" + serverPort, StringComparison.Ordinal);
            if (!fromServer && !segment.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
            {
                continue;
            }

            source.Ingest(segment with { FromServer = fromServer });
            source.Poll(false);
        }

        Console.WriteLine($"aion2-stock-check: login frame {Aion2.Aion2Stock.SnapshotAt:HH:mm:ss}, learned recipes: {(Aion2.Aion2Recipes.HasData ? Aion2.Aion2CraftData.All.Count(r => Aion2.Aion2Recipes.IsKnown(r) && !r.Hidden) + " of " + Aion2.Aion2CraftData.All.Count(r => !r.Hidden) : "no list")}");
        if (source.Entities is Aion2.Aion2EntityDirectory ownedDirectory)
        {
            Console.WriteLine("aion2-stock-check: owned " + string.Join(", ", ownedDirectory.OwnedCounts().Select(o => $"{o.Key} {o.Value}")));
        }

        foreach (Aion2.Aion2Stock.OdyleStack stack in Aion2.Aion2Stock.OdyleStacks())
        {
            Console.WriteLine($"aion2-stock-check: Odyle {Aion2.Protocol.Aion2ItemNames.NameOf(stack.Item, "en")} #{stack.Item} x{stack.Quantity} in {stack.Place} until {(stack.ExpiresMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(stack.ExpiresMs).ToString("u") : "-")}");
        }

        foreach ((string label, Aion2.StockSources sources) in new[] { ("Inventory", Aion2.StockSources.Inventory), ("Character storage", Aion2.StockSources.CharacterStorage), ("Account storage", Aion2.StockSources.AccountStorage) })
        {
            Dictionary<int, long> totals = Aion2.Aion2Stock.Totals(sources);
            Console.WriteLine($"-- {label}: {totals.Count} kinds, {totals.Values.Sum():N0} pieces");
            foreach ((int item, long count) in totals.OrderBy(t => t.Key))
            {
                Console.WriteLine($"   {Aion2.Protocol.Aion2ItemNames.NameOf(item, "de") ?? "#" + item} x{count:N0}");
            }
        }
    }

    private static void RunAion2OpcodeCensus(string[] paths, int serverPort)
    {
        var hints = Aion2.Capture.UnknownFrameWatch.LoadHints();
        var watch = new Aion2.Capture.UnknownFrameWatch(Aion2.Capture.UnknownFrameWatch.LoadKnown(), hints);
        int points = 0, frames = 0;
        var examples = new Dictionary<int, string>();
        foreach (string path in paths)
        {
            using var source = new Aion2.Aion2PacketCombatSource(Aion2.Protocol.Aion2Protocol.Load());
            Aion2.Protocol.Aion2FrameDecoder.FrameTap = (opcode, frame, at) =>
            {
                frames++;
                if (watch.Note(opcode, frame, at) is { } point)
                {
                    points++;
                    examples.TryAdd(opcode, Convert.ToHexString(frame[..Math.Min(frame.Length, 24)]));
                }
            };
            foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
            {
                bool fromServer = segment.Source.EndsWith(":" + serverPort, StringComparison.Ordinal);
                if (!fromServer && !segment.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
                {
                    continue;
                }

                source.Ingest(segment with { FromServer = fromServer });
                source.Poll(false);
            }
        }

        Aion2.Protocol.Aion2FrameDecoder.FrameTap = null;
        Console.WriteLine($"aion2-opcode-census: {frames:N0} frames, {watch.UnknownOpcodes} unknown opcodes, {points} debug points (each would give a tone)");
        foreach (var u in watch.Unknown.OrderByDescending(u => u.Value.Count).Take(40))
        {
            Console.WriteLine($"  0x{u.Key:x4}  {u.Value.Count,7}x  {examples.GetValueOrDefault(u.Key)}{(hints.TryGetValue(u.Key, out string? hint) ? "  [" + hint + ", name from another meter]" : "")}");
        }
    }

    /// <summary>Replays recordings and measures the own-position estimate against the exact reports (every effect frame of the player carries his place): by the age of the previous report, and for several trust times.</summary>
    private static void RunAion2FrameDump(string path, int opcode, int max, int serverPort, string? from = null, string? to = null)
    {
        var protocol = Aion2.Protocol.Aion2Protocol.Load();
        using var source = new Aion2.Aion2PacketCombatSource(protocol);
        int shown = 0, total = 0;
        Aion2.Protocol.Aion2FrameDecoder.FrameTap = (op, frame, at) =>
        {
            if (opcode != 0xFFFF && op != opcode)
            {
                return;
            }

            string clock = at.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
            if ((from is not null && string.CompareOrdinal(clock, from) < 0) || (to is not null && string.CompareOrdinal(clock, to) > 0))
            {
                return;
            }

            total++;
            if (op == Aion2.Aion2LegionList.Opcode && shown < max && Aion2.Aion2LegionList.TryParse(frame, out List<Aion2.LegionMember> legion))
            {
                Console.WriteLine($"  legion list: {legion.Count} members ({legion.Count(m => m.ServerId == legion[0].ServerId)} on server {legion[0].ServerId}): " + string.Join(", ", legion.Select(m => $"{m.Name} L{m.Level} {Aion2.Protocol.Aion2SkillNames.ClassFromCode(m.ClassCode)} {m.ItemLevel}/{m.CombatPower}")));
            }

            if (op == Aion2.Aion2ArenaTeams.Opcode && shown < max && Aion2.Aion2ArenaTeams.TryParse(frame, out List<string> blueTeam, out List<string> redTeam))
            {
                Console.WriteLine($"  arena teams: Blue [{string.Join(", ", blueTeam)}] Red [{string.Join(", ", redTeam)}]");
            }

            if (shown++ < max)
            {
                Console.WriteLine($"{at:HH:mm:ss.fff} op {op:x4} len {frame.Length}: {Convert.ToHexString(frame)}");
            }
        };
        foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
        {
            bool fromServer = segment.Source.EndsWith(":" + serverPort, StringComparison.Ordinal);
            if (!fromServer && !segment.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
            {
                continue;
            }

            source.Ingest(segment with { FromServer = fromServer });
            source.Poll(false);
        }

        Aion2.Protocol.Aion2FrameDecoder.FrameTap = null;
        Console.WriteLine($"aion2-frame-dump: {total} frames of opcode 0x{opcode:x4}");
    }

    private static void RunAion2PvpCheckMode(string[] paths, int serverPort)
    {
        foreach (string path in paths)
        {
            var protocol = Aion2.Protocol.Aion2Protocol.Load();
            using var source = new Aion2.Aion2PacketCombatSource(protocol);
            var directory = (Aion2.Aion2EntityDirectory)source.Entities;
            DateTime clock = DateTime.MinValue, lastSecond = DateTime.MinValue;
            directory.Clock = () => clock;
            var watch = new Ui.PvpWatch();
            string lastState = "";
            var ownIds = new HashSet<int>();
            var hitsOnMe = new Dictionary<string, int>();
            var all = new List<Combat.DamageEvent>();
            string lastKiller = "";
            int near = 0, targeted = 0;
            Console.WriteLine(Path.GetFileName(path));
            foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
            {
                bool fromServer = segment.Source.EndsWith(":" + serverPort, StringComparison.Ordinal);
                if (!fromServer && !segment.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
                {
                    continue;
                }

                clock = segment.Timestamp;
                source.Ingest(segment with { FromServer = fromServer });
                foreach (var ev in source.Poll(false).Damage)
                {
                    all.Add(ev);
                    if (Ui.PvpWatch.IsAbyss(directory.ZoneId) && !ev.IsHeal && ownIds.Contains(ev.TargetObjectId) && directory.MonsterNameFor(ev.SourceObjectId) is null)
                    {
                        string key = $"{ev.SourceObjectId} {directory.NameFor(ev.SourceObjectId) ?? "-"} faction {directory.FactionByteOf(ev.SourceObjectId)}";
                        hitsOnMe[key] = hitsOnMe.GetValueOrDefault(key) + 1;
                    }
                }

                if ((clock - lastSecond).TotalSeconds < 1)
                {
                    continue;
                }

                lastSecond = clock;
                int zone = directory.ZoneId;
                ownIds.Add(directory.LocalPlayerId);
                var inView = directory.HostilePlayersInView();
                string state = $"zone {zone}, abyss {Ui.PvpWatch.IsAbyss(zone)}, own server {directory.LocalCharacter?.ServerId}, own faction {directory.OwnFactionByte}, local id {directory.LocalPlayerId}, hostile in view {inView.Count}";
                if (state != lastState)
                {
                    Console.WriteLine($"  {clock:HH:mm:ss} {state}");
                    lastState = state;
                }

                // what the "Killed by" overlay shows
                string killer = Ui.KilledByView.Build(directory, all, clock) is { } death ? $"{death.Killer}, {death.Skill}, {death.Damage}" : "";
                if (killer != lastKiller && killer.Length > 0)
                {
                    Console.WriteLine($"  {clock:HH:mm:ss} KILLED BY {killer}");
                    foreach (var hit in all.Where(e => !e.IsHeal && e.TargetObjectId == directory.LocalPlayerId && e.Timestamp > clock.AddSeconds(-6)).Where(e => !directory.IsKnownPlayer(e.SourceObjectId)).Concat(all.Where(e => !e.IsHeal && e.TargetObjectId == directory.LocalPlayerId).TakeLast(4)))
                    {
                        Console.WriteLine($"      {hit.Timestamp:HH:mm:ss.f} {directory.NameFor(hit.SourceObjectId) ?? directory.MonsterNameFor(hit.SourceObjectId) ?? "#" + hit.SourceObjectId} (npc {directory.NpcIdOf(hit.SourceObjectId)}, owner {directory.SummonOwnerOf(hit.SourceObjectId)}): {Aion2.Protocol.Aion2SkillNames.DisplayOf(hit)} [{hit.SkillId}] {hit.Amount}");
                    }

                }

                lastKiller = killer;
                foreach (var alert in watch.Poll(directory, zone, clock, true, true))
                {
                    Console.WriteLine($"  {clock:HH:mm:ss} ALERT {alert.Kind} {alert.Name}");
                    if (alert.Kind == Ui.PvpAlertKind.EnemyNear) { near++; } else { targeted++; }
                }
            }

            var aimed = directory.TargetsSince(0, out _).Where(t => ownIds.Contains(t.Target)).GroupBy(t => t.Actor).ToList();
            Console.WriteLine($"  actors that ever aimed at the local player (last log window): {aimed.Count}");
            foreach (var g in aimed.Take(30))
            {
                Console.WriteLine($"    actor {g.Key} name {directory.NameFor(g.Key) ?? "-"} monster {directory.MonsterNameFor(g.Key) ?? "-"} faction byte {directory.FactionByteOf(g.Key)} server {directory.ServerIdOf(g.Key)} x{g.Count()}");
            }

            Console.WriteLine($"  hits on the local player in the Abyss from non-monsters: {hitsOnMe.Count} sources");
            foreach (var kv in hitsOnMe.Take(30)) { Console.WriteLine($"    {kv.Key} x{kv.Value}"); }
            Console.WriteLine($"  alerts: enemy near {near}, targeted {targeted}");
        }
    }

    private static void RunAion2CubeCheckMode(string[] paths, int serverPort)
    {
        foreach (string path in paths)
        {
            var protocol = Aion2.Protocol.Aion2Protocol.Load();
            using var source = new Aion2.Aion2PacketCombatSource(protocol);
            var directory = (Aion2.Aion2EntityDirectory)source.Entities;
            DateTime clock = DateTime.MinValue, lastSecond = DateTime.MinValue, inSightSince = DateTime.MinValue;
            directory.Clock = () => clock;
            int seconds = 0, current = 0, exact = 0, around = 0, departures = 0;
            int lastCubes = 0;
            var distances = new List<double>();
            void Flush()
            {
                if (seconds > 0)
                {
                    Console.WriteLine($"  cube(s) in sight from {inSightSince:HH:mm:ss}: {seconds} s, own position current {current} s (exact fix {exact} s, entities around {around} s), silent {seconds - current} s; nearest cube at {(distances.Count > 0 ? distances.Min() : double.NaN):0} to {(distances.Count > 0 ? distances.Max() : double.NaN):0} m");
                }

                seconds = current = exact = around = 0;
                distances.Clear();
            }

            Console.WriteLine(Path.GetFileName(path));
            foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
            {
                bool fromServer = segment.Source.EndsWith(":" + serverPort, StringComparison.Ordinal);
                if (!fromServer && !segment.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
                {
                    continue;
                }

                clock = segment.Timestamp;
                source.Ingest(segment with { FromServer = fromServer });
                source.Poll(false);
                if ((clock - lastSecond).TotalSeconds < 1)
                {
                    continue;
                }

                lastSecond = clock;
                var cubes = directory.LiveCubes();
                if (directory.CubeDepartures > departures)
                {
                    Console.WriteLine($"  {clock:HH:mm:ss} a cube went out of sight (departure {directory.CubeDepartures})");
                    departures = directory.CubeDepartures;
                }

                if (cubes.Count == 0)
                {
                    if (lastCubes > 0)
                    {
                        Flush();
                    }

                    lastCubes = 0;
                    continue;
                }

                if (lastCubes == 0)
                {
                    inSightSince = clock;
                }

                lastCubes = cubes.Count;
                seconds++;
                if (directory.BestPosition is { } me && (clock - me.At).TotalSeconds < 5)
                {
                    current++;
                    if (directory.LocalPosition is { } fix && (clock - fix.At) <= Aion2.Aion2EntityDirectory.FixTrust)
                    {
                        exact++;
                    }
                    else
                    {
                        around++;
                    }

                    distances.Add(cubes.Min(c => Math.Sqrt(((double)c.X - me.X) * (c.X - me.X) + ((double)c.Y - me.Y) * (c.Y - me.Y))) / 100.0);
                }
            }

            if (lastCubes > 0)
            {
                Flush();
            }
        }
    }

    private static void RunAion2PositionCheckMode(string[] paths, int serverPort)
    {
        var variants = new List<(string Name, double MaxAge, Aion2.Aion2EntityDirectory.AroundMode How, int Min)>();
        foreach (double age in new[] { 5.0, 10.0, 20.0, 60.0, 120.0 })
        {
            foreach (var how in new[] { Aion2.Aion2EntityDirectory.AroundMode.Mean, Aion2.Aion2EntityDirectory.AroundMode.Median, Aion2.Aion2EntityDirectory.AroundMode.Trimmed })
            {
                variants.Add(($"{how} <= {age:0}s", age, how, 3));
            }
        }

        var probes = new List<(double Age, double Prev, double[] Env, int Entities)>();
        foreach (string path in paths)
        {
            var protocol = Aion2.Protocol.Aion2Protocol.Load();
            using var source = new Aion2.Aion2PacketCombatSource(protocol);
            var directory = (Aion2.Aion2EntityDirectory)source.Entities;
            DateTime clock = DateTime.MinValue;
            directory.Clock = () => clock;
            directory.PositionProbe += p =>
            {
                double[] env = variants.Select(v => directory.AroundAt(p.Now, v.MaxAge, v.How, v.Min) is { } e ? Math.Sqrt(((double)e.X - p.X) * (e.X - p.X) + ((double)e.Y - p.Y) * (e.Y - p.Y)) / 100.0 : double.NaN).ToArray();
                probes.Add((p.PreviousAgeSeconds, p.PreviousError, env, p.Entities));
            };
            foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
            {
                bool fromServer = segment.Source.EndsWith(":" + serverPort, StringComparison.Ordinal);
                if (!fromServer && !segment.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
                {
                    continue;
                }

                clock = segment.Timestamp;
                source.Ingest(segment with { FromServer = fromServer });
                source.Poll(false);
            }
        }

        static double Median(IEnumerable<double> v) { var l = v.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList(); return l.Count == 0 ? double.NaN : l[l.Count / 2]; }
        static double P90(IEnumerable<double> v) { var l = v.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList(); return l.Count == 0 ? double.NaN : l[(int)(l.Count * 0.9)]; }
        // the estimate's error by how many entities it rests on (the Median <= 20 s variant), over all probes
        int variantIndex = variants.FindIndex(v => v.Name == "Median <= 20s");
        Console.WriteLine("Median <= 20s: error in metres by number of entities (median / p90 [count])");
        foreach ((int lo, int hi) in new[] { (3, 3), (4, 5), (6, 8), (9, 15), (16, 1000) })
        {
            var sel = probes.Where(p => p.Entities >= lo && p.Entities <= hi).Select(p => p.Env[variantIndex]).ToList();
            Console.WriteLine($"  {lo}-{(hi > 999 ? "inf" : hi.ToString())} entities: {Median(sel):0.0} / {P90(sel):0.0} [{sel.Count(v => !double.IsNaN(v))}]");
        }

        Console.WriteLine($"aion2-position-check: {probes.Count} exact reports with a previous one");
        var buckets = new[] { (0.0, 1.0), (1.0, 2.5), (2.5, 5.0), (5.0, 15.0), (15.0, 1e9) };
        Console.WriteLine("error in metres, median / p90, by the age of the previous exact report (count in brackets); '-' = no environment of 3+ entities");
        Console.Write($"{"",-22}");
        foreach ((double lo, double hi) in buckets)
        {
            Console.Write($"{lo:0.#}-{(hi > 1e8 ? "inf" : hi.ToString("0.#"))} ({probes.Count(p => p.Age >= lo && p.Age < hi)})".PadRight(20));
        }

        Console.WriteLine();
        Console.Write($"{"previous report",-22}");
        foreach ((double lo, double hi) in buckets)
        {
            var sel = probes.Where(p => p.Age >= lo && p.Age < hi).ToList();
            Console.Write($"{Median(sel.Select(p => p.Prev)):0.0} / {P90(sel.Select(p => p.Prev)):0.0}".PadRight(20));
        }

        Console.WriteLine();
        for (int k = 0; k < variants.Count; k++)
        {
            Console.Write($"{variants[k].Name,-22}");
            foreach ((double lo, double hi) in buckets)
            {
                var sel = probes.Where(p => p.Age >= lo && p.Age < hi).Select(p => p.Env[k]).ToList();
                Console.Write($"{Median(sel):0.0} / {P90(sel):0.0} [{sel.Count(v => !double.IsNaN(v))}]".PadRight(20));
            }

            Console.WriteLine();
        }
    }

    /// <summary>Plays a recording and prints, for every monster of one NPC id, its hit points over time next to the exact and the estimated damage on it (to judge a world boss's numbers).</summary>
    private static void RunAion2BossCheck(string path, int npcId, int serverPort, string? ownName)
    {
        var protocol = Aion2.Protocol.Aion2Protocol.Load();
        using var source = new Aion2.Aion2PacketCombatSource(protocol);
        var directory = (Aion2.Aion2EntityDirectory)source.Entities;
        directory.SetConfiguredLocalName(ownName);
        var events = new List<Combat.DamageEvent>();
        foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
        {
            bool fromServer = segment.Source.EndsWith(":" + serverPort, StringComparison.Ordinal);
            if (!fromServer && !segment.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
            {
                continue;
            }

            source.Ingest(segment with { FromServer = fromServer });
            events.AddRange(source.Poll(false).Damage);
        }

        if (npcId == 0)
        {
            // every monster with hit points and the player's own exact hits on it: the hit points lost against the damage the game reported in full
            Console.WriteLine("npc      | target | exact hits | exact dmg | hp lost | lost / exact (only monsters that died or lost >50 %, fights with few hitters read best)");
            foreach (var g in events.Where(e => !e.IsHeal && !e.Estimated).GroupBy(e => e.TargetObjectId).Where(g => g.Count() >= 20))
            {
                var hpi = directory.HitPoints;
                long? high = hpi.HighestSeen(g.Key);
                var last = hpi.Latest(g.Key);
                if (high is not > 0 || last is null)
                {
                    continue;
                }

                long lost = high.Value - last.Value.Hp;
                var others = events.Where(e => !e.IsHeal && e.TargetObjectId == g.Key).Select(e => e.SourceObjectId).Distinct().Count();
                long exactAll = g.Sum(e => e.Amount);
                Console.WriteLine($"{directory.BossNpcIdOf(g.Key),8} | {g.Key,6} | {g.Count(),5} | {exactAll,10:N0} | {lost,10:N0} | {(exactAll > 0 ? (double)lost / exactAll : 0),5:0.00} hitters {others}");
            }

            Environment.Exit(0);
        }

        var targets = events.Where(e => !e.IsHeal && directory.BossNpcIdOf(e.TargetObjectId) == npcId).Select(e => e.TargetObjectId).Distinct().ToList();
        Console.WriteLine($"aion2-boss-check: {events.Count} events, targets of npc {npcId}: {string.Join(", ", targets)}");
        foreach (int target in targets)
        {
            var hits = events.Where(e => !e.IsHeal && e.TargetObjectId == target).OrderBy(e => e.Timestamp).ToList();
            DateTime t0 = hits[0].Timestamp;
            var hp = directory.HitPoints;
            Console.WriteLine($"target {target}: hits {hits.Count} {t0:HH:mm:ss}-{hits[^1].Timestamp:HH:mm:ss}; highest seen {hp.HighestSeen(target):N0}, spawn max {hp.SpawnMaxOf(target):N0}, spawn current {hp.SpawnCurrentOf(target):N0}, max {hp.MaxOf(target):N0}");
            var samples = hp.SamplesAround(target, t0.AddMinutes(-2), hits[^1].Timestamp.AddMinutes(1));
            Console.WriteLine($"  hp samples {samples.Count}: first {samples.FirstOrDefault().Hp:N0} at {samples.FirstOrDefault().At:HH:mm:ss}, last {samples.LastOrDefault().Hp:N0} at {samples.LastOrDefault().At:HH:mm:ss}");
            string Name(int id) => directory.NameFor(id) ?? "#" + id;
            Console.WriteLine("  sec | hp          | lost in bucket | exact dmg   | estimated dmg (scaled)");
            for (int b = 0; b * 10 <= (hits[^1].Timestamp - t0).TotalSeconds; b++)
            {
                DateTime from = t0.AddSeconds(b * 10), to = from.AddSeconds(10);
                var inB = hits.Where(e => e.Timestamp >= from && e.Timestamp < to).ToList();
                long? hpAt = samples.LastOrDefault(x => x.At <= to).Hp is long v && v > 0 ? v : null;
                long? hpBefore = samples.LastOrDefault(x => x.At <= from).Hp is long w && w > 0 ? w : null;
                Console.WriteLine($"  {b * 10,3} | {hpAt,11:N0} | {(hpBefore is long a && hpAt is long c ? a - c : 0),14:N0} | {inB.Where(e => !e.Estimated).Sum(e => e.Amount),11:N0} | {inB.Where(e => e.Estimated).Sum(e => e.Amount),11:N0}");
            }

            Console.WriteLine("  per source: name | first | last | exact hits/dmg | estimated hits/dmg");
            foreach (var g in hits.GroupBy(e => e.SourceObjectId).OrderByDescending(g => g.Sum(e => e.Amount)))
            {
                var ex = g.Where(e => !e.Estimated).ToList();
                var es = g.Where(e => e.Estimated).ToList();
                Console.WriteLine($"  {Name(g.Key),-16} | {(g.Min(e => e.Timestamp) - t0).TotalSeconds,4:0} | {(g.Max(e => e.Timestamp) - t0).TotalSeconds,4:0} | {ex.Count,5} {ex.Sum(e => e.Amount),12:N0} | {es.Count,5} {es.Sum(e => e.Amount),12:N0}");
            }
        }

        // The same damage laid out again with the hit points as the clock: in every 5 s slice the boss's loss (divided by AION2_HPUNIT, the number of hit point
        // units that make one point of damage; 1 by default) less the damage the game reported in full goes to the players who have estimated hits in it,
        // in proportion to the table's value of their skills. No factor runs on through the fight, so nobody gains from the time he joined.
        double unit = double.TryParse(Environment.GetEnvironmentVariable("AION2_HPUNIT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double u) && u > 0 ? u : 1;
        foreach (int target in targets)
        {
            var hits = events.Where(e => !e.IsHeal && e.TargetObjectId == target).OrderBy(e => e.Timestamp).ToList();
            var hp = directory.HitPoints;
            var samples = hp.SamplesAround(target, hits[0].Timestamp.AddMinutes(-2), hits[^1].Timestamp.AddMinutes(1));
            DateTime t0 = hits[0].Timestamp;
            double first = hp.HighestSeen(target) ?? 0;
            var total = new Dictionary<int, double>();
            double HpAt(DateTime at) => samples.LastOrDefault(x => x.At <= at) is { Hp: > 0 or 0 } s && samples.Any(x => x.At <= at) ? samples.Last(x => x.At <= at).Hp : first;
            int slices = (int)((hits[^1].Timestamp - t0).TotalSeconds / 5) + 1;
            double unassigned = 0;
            foreach (int b in Enumerable.Range(0, slices))
            {
                DateTime from = t0.AddSeconds(b * 5), to = from.AddSeconds(5);
                double lost = Math.Max(0, HpAt(from) - HpAt(to)) / unit;
                var inB = hits.Where(e => e.Timestamp >= from && e.Timestamp < to).ToList();
                double exact = inB.Where(e => !e.Estimated).Sum(e => (double)e.Amount);
                foreach (var g in inB.Where(e => !e.Estimated).GroupBy(e => e.SourceObjectId))
                {
                    total[g.Key] = total.GetValueOrDefault(g.Key) + g.Sum(e => (double)e.Amount);
                }

                var weights = inB.Where(e => e.Estimated).GroupBy(e => e.SourceObjectId)
                    .ToDictionary(g => g.Key, g => g.Sum(e => (double)(Aion2.Protocol.Aion2HitAverages.AverageOf(e.SkillId) ?? 0)));
                double sum = weights.Values.Sum();
                double rest = Math.Max(0, lost - exact);
                if (sum <= 0)
                {
                    unassigned += rest;
                    continue;
                }

                foreach (var w in weights)
                {
                    total[w.Key] = total.GetValueOrDefault(w.Key) + rest * w.Value / sum;
                }
            }

            double seconds = (hits[^1].Timestamp - t0).TotalSeconds;
            Console.WriteLine($"time-local share with hp unit {unit}: total {total.Values.Sum():N0} (not given to anyone: {unassigned:N0})");
            foreach (var kv in total.OrderByDescending(x => x.Value))
            {
                var mine = hits.Where(e => e.SourceObjectId == kv.Key).ToList();
                double span = Math.Max(1, (mine.Max(e => e.Timestamp) - mine.Min(e => e.Timestamp)).TotalSeconds);
                Console.WriteLine($"  {directory.NameFor(kv.Key) ?? "#" + kv.Key,-16} {kv.Value,13:N0}   per second over his own {span:0} s: {kv.Value / span,9:N0}   over the fight: {kv.Value / seconds,9:N0}");
            }
        }

        Environment.Exit(0);
    }

    private static void RunAion2ReplayMode(string path, int serverPort, string? ownName)
    {
        var protocol = Aion2.Protocol.Aion2Protocol.Load();
        using var source = new Aion2.Aion2PacketCombatSource(protocol);
        (source.Entities as Aion2.Aion2EntityDirectory)?.SetConfiguredLocalName(ownName);
        if (source.Entities is Aion2.Aion2EntityDirectory idWatch)
        {
            idWatch.LocalIdChanged += (a, b) => Console.WriteLine($"aion2-replay: own combat id changed {a} -> {b}");
            int moved = 0;
            idWatch.IdentityMoved += (a, b) => { if (++moved <= 6) { Console.WriteLine($"aion2-replay: player {idWatch.NameFor(b)} announced under a new id {a} -> {b}"); } };
        }

        var events = new List<Combat.DamageEvent>();
        var stays = new History.SessionRecorder(zone => Aion2.Protocol.Aion2Zones.IsInstance(zone) ? History.SessionKind.Instance : History.SessionKind.Map);
        if (source.Entities is Aion2.Aion2EntityDirectory replayDirectory)
        {
            stays.Identify = id => (replayDirectory.NameFor(id) ?? replayDirectory.MonsterNameFor(id), replayDirectory.ClassOf(id));
            stays.HpSource = (id, from, to) =>
            {
                var samples = replayDirectory.HitPoints.SamplesAround(id, from, to);
                return samples.Count < 2 ? null : new History.TargetHp(replayDirectory.HitPoints.HighestSeen(id) ?? 0, samples, replayDirectory.HitPoints.ResetsOf(id));
            };
        }
        int segments = 0;
        string lastWho = "";
        var whoWatch = Environment.GetEnvironmentVariable("AIONDPS_REPLAY_WHOAMI") == "1" ? source.Entities as Aion2.Aion2EntityDirectory : null;
        var castWatch = Environment.GetEnvironmentVariable("AIONDPS_REPLAY_CASTS") == "1" ? source.Entities as Aion2.Aion2EntityDirectory : null;
        var castsSeen = new HashSet<string>();
        string lastGuide = "", lastBar = "";
        string lastHpBar = "";
        var castSettings = Ui.MeterSettings.Load();
        string? petLog = null;
        {
            // A replay never writes to the real pet-farm.log: its lines go to a throw-away file.
            petLog = Path.Combine(Path.GetTempPath(), "aion2-replay-pet-farm.log");
            File.Delete(petLog);
            Aion2.PetFarmLog.PathOverride = petLog;
        }

        foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
        {
            // The recording holds every TCP stream of the machine; only the game server's counts,
            // and the direction is decided by the port (the recorder's own flag is a guess when it
            // ran without a port filter).
            bool fromServer = segment.Source.EndsWith(":" + serverPort, StringComparison.Ordinal);
            if (!fromServer && !segment.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
            {
                continue;
            }

            segments++;
            source.Ingest(segment with { FromServer = fromServer });
            Combat.Sources.CombatBatch polled = source.Poll(false);
            if (whoWatch is not null && segments % 20 == 0)
            {
                // AIONDPS_REPLAY_WHOAMI=1: who the meter takes the local player for, whenever that changes (id, name and class)
                int localNow = whoWatch.LocalPlayerId;
                string whoNow = $"{localNow} {whoWatch.NameFor(localNow)} {whoWatch.ClassOf(localNow)}";
                if (whoNow != lastWho)
                {
                    Console.WriteLine($"aion2-replay: {segment.Timestamp:HH:mm:ss} the local player is taken for: {whoNow}");
                    lastWho = whoNow;
                }
            }

            if (castWatch is not null && segments % 2 == 0)
            {
                // AIONDPS_REPLAY_CASTS=1: every cast of a boss with a guide, once (when the meter first sees it, with the time it began and how long it runs)
                foreach (var view in castWatch.Combat.Casts(segment.Timestamp, TimeSpan.FromSeconds(30)))
                {
                    var n = view.Notice;
                    if (!castWatch.IsKnownPlayer(n.Actor) && castWatch.NpcIdOf(n.Actor) is int other && Ui.BossGuides.For(other) is null && n.SkillId / 1000 == 1803 && castsSeen.Add($"U{other}"))
                    {
                        Console.WriteLine($"aion2-replay: unguided boss npc {other} casts skill {n.SkillId} at {segment.Timestamp:HH:mm:ss}");
                    }

                    if (castWatch.IsKnownPlayer(n.Actor) || castWatch.NpcIdOf(n.Actor) is not int npc || Ui.BossGuides.For(npc) is not { } guide || !castsSeen.Add($"{n.Actor}:{n.SkillId}:{n.Start.Ticks}"))
                    {
                        continue;
                    }

                    var mech = Ui.BossGuides.MechanicOf(guide, n.SkillId)?.Id ?? "-";
                    Console.WriteLine($"aion2-replay: cast seen {segment.Timestamp:HH:mm:ss.fff} start {n.Start:HH:mm:ss.fff} end {n.End:HH:mm:ss.fff} npc {npc} skill {n.SkillId} mechanic {mech} target {n.Target} generic {Aion2.Protocol.Aion2SkillNames.IsGeneric(n.SkillId)} actor {n.Actor} hp {(castWatch.HitPoints.Latest(n.Actor)?.Hp is long castHp && Aion2.Protocol.Aion2BossHp.RealMax(castWatch, n.Actor) is long castMax and > 0 ? FormattableString.Invariant($"{100.0 * castHp / castMax:0.0}") : "?")}");
                }
            }

            if (castWatch is not null && segments % 2 == 0)
            {
                var barRows = Ui.CombatOverlayData.Casts(castWatch, castSettings, segment.Timestamp, "de");
                string barNow = string.Join(" | ", barRows.Select(r => r.Name));
                if (barNow != lastBar)
                {
                    lastBar = barNow;
                    Console.WriteLine($"aion2-replay: castbar {segment.Timestamp:HH:mm:ss} {barNow}");
                }

                // the boss's health bar: when it comes, goes or changes its boss, with what the program knows about the target then
                Ui.BossHpData? hpNow = Ui.CombatOverlayData.BossHp(castWatch, segment.Timestamp);
                int targetNow = castWatch.LocalTarget?.EntityId ?? 0;
                string hpBar = $"{(hpNow is null ? "none" : $"boss {hpNow.Id}")}, target {targetNow} npc {castWatch.NpcIdOf(targetNow)} boss npc {castWatch.BossNpcIdOf(targetNow)}, reading {(castWatch.HitPoints.Latest(targetNow) is null ? "none" : "there")}";
                if (hpBar != lastHpBar)
                {
                    lastHpBar = hpBar;
                    Console.WriteLine($"aion2-replay: bosshp {segment.Timestamp:HH:mm:ss} {hpBar}{(hpNow is null ? "" : $" {hpNow.Hp}/{hpNow.Max}")}");
                }

                string guideNow = string.Join(" | ", Ui.BossForecast.BuildGuide(castWatch, segment.Timestamp).Select(g => $"{g.Kind}:{g.Row.Title}{(g.Row.WholeSeconds is int sl ? $" {sl}s" : g.Row.Badge.Length > 0 ? " " + g.Row.Badge : "")}{(g.Row.Likely ? "?" : "")}"));
                if (guideNow != lastGuide)
                {
                    lastGuide = guideNow;
                    Console.WriteLine($"aion2-replay: guide {segment.Timestamp:HH:mm:ss} {guideNow}");
                }
            }

            events.AddRange(polled.Damage);
            stays.Feed(polled);
            if (source.Entities is Aion2.Aion2EntityDirectory ownersIn)
            {
                // summons whose owner turned up later: their earlier hits go to the owner, as the meter does
                foreach ((int summon, int owner) in ownersIn.DrainResolvedOwners())
                {
                    stays.Reattribute(summon, owner);
                    for (int i = 0; i < events.Count; i++)
                    {
                        if (events[i].SourceObjectId == summon)
                        {
                            events[i] = events[i] with { SourceObjectId = owner };
                        }
                    }
                }
            }
            foreach (Combat.Sources.ZoneChange zone in polled.ZoneChanges)
            {
                Console.WriteLine($"aion2-replay: zone {zone.ZoneId} entered at {zone.Timestamp:yyyy-MM-dd HH:mm:ss}");
            }
        }

        if (events.Count > 0)
        {
            stays.CloseCurrent(events[^1].Timestamp);
        }

        foreach (History.SessionInfo stay in stays.Sessions)
        {
            Console.WriteLine($"aion2-replay: session {stay.Number} zone {stay.ZoneId} {stay.Kind} {stay.Start:HH:mm:ss} - {(stay.End is DateTime stayEnd ? stayEnd.ToString("HH:mm:ss") : "open")}: {stay.Data.Events.Count} event(s)");
            // The plausibility check and the rage guess for every boss fight of the stay (see History/SessionAnalysis.cs).
            History.SessionAnalysis analysis = History.SessionAnalyzer.Analyze(stay);
            foreach (History.BossAttempt attempt in analysis.Attempts)
            {
                string rage = attempt.Enrage is { } r ? $"rage after {r.At:mm\\:ss} x{r.Factor}" : "no rage seen";
                string check = attempt.Check is { } c ? $"{c.Ratio:P0} of {c.Lost:N0} HP lost, {(c.Killed ? "killed" : "alive")}" : "no HP data";
                Console.WriteLine($"aion2-replay:   boss {attempt.Name} {attempt.Start:HH:mm:ss} for {attempt.Duration:mm\\:ss}: {attempt.Counted:N0} damage, {check}, {rage}");
                if (Environment.GetEnvironmentVariable("AION2_ENRAGE") == "1")
                {
                    // Boss damage per 30 s, to look at by eye where it jumps.
                    var bins = stay.Data.Events.Where(e => !e.IsHeal && e.SourceObjectId == attempt.TargetId && e.Timestamp >= attempt.Start && e.Timestamp <= attempt.End)
                        .GroupBy(e => (int)((e.Timestamp - attempt.Start).TotalSeconds / 30)).OrderBy(g => g.Key).Select(g => $"{g.Key * 30 / 60}:{g.Key * 30 % 60:00}={g.Sum(e => e.Amount):N0}");
                    Console.WriteLine("aion2-replay:     boss damage per 30 s: " + string.Join("  ", bins));
                }
            }
        }

        if (source.Entities is Aion2.Aion2EntityDirectory rowsDir && events.Count > 0)
        {
            DateTime rowsFrom = events[^1].Timestamp.AddMinutes(-10);
            foreach (var g in events.Where(e => !e.IsHeal && e.Timestamp >= rowsFrom && rowsDir.ClassOf(e.SourceObjectId) is not null).GroupBy(e => e.SourceObjectId).OrderByDescending(g => g.Sum(e => (long)e.Amount)))
            {
                Console.WriteLine($"aion2-replay: rows id {g.Key} name {rowsDir.NameFor(g.Key)} class {rowsDir.ClassOf(g.Key)} hits {g.Count()} dmg {g.Sum(e => (long)e.Amount):N0} first {g.Min(e => e.Timestamp):HH:mm:ss} last {g.Max(e => e.Timestamp):HH:mm:ss} skills {string.Join(",", g.GroupBy(e => e.SkillId).OrderByDescending(x => x.Count()).Take(4).Select(x => x.Key))}");
            }
        }

        foreach (Aion2.LootSession loot in Aion2.Aion2Loot.Sessions.AsEnumerable().Reverse())
        {
            Console.WriteLine($"aion2-replay: loot session {loot.Start:HH:mm:ss} - {loot.End:HH:mm:ss}");
            foreach (Aion2.LootMap map in loot.Maps)
            {
                Console.WriteLine($"aion2-replay:   zone {map.Zone}: " + string.Join(", ", map.Items.Select(i => $"{Aion2.Protocol.Aion2ItemNames.NameOf(i.ItemId, "en") ?? "#" + i.ItemId} x{i.Count}")));
            }
        }

        if (source.Entities is Aion2.Aion2EntityDirectory idEnd)
        {
            Console.WriteLine($"aion2-replay: {idEnd.IdentityMovesSeen} player(s) came back under a new combat id");
            if (Environment.GetEnvironmentVariable("AION2_PLAYERS") is { Length: > 0 } playersPath)
            {
                // every name the stream gave, with the class and the server the game announced next to it (UTF-8 file; to judge how well a crowd is recognised)
                var snap = idEnd.Snapshot();
                var damageOf = events.Where(e => !e.IsHeal).GroupBy(e => e.SourceObjectId).ToDictionary(g => g.Key, g => g.Sum(e => (long)e.Amount));
                File.WriteAllLines(playersPath, snap.Names.Select(kv => string.Join('\t', kv.Key, kv.Value, snap.Classes.GetValueOrDefault(kv.Key) ?? "-", idEnd.ServerIdOf(kv.Key)?.ToString() ?? "-", snap.Guilds.GetValueOrDefault(kv.Key) ?? "-", damageOf.GetValueOrDefault(kv.Key))), System.Text.Encoding.UTF8);
            }
        }

        if (Environment.GetEnvironmentVariable("AION2_STATS") == "1" && source.Entities is Aion2.Aion2EntityDirectory statsDirectory && statsDirectory.LocalStats is { } stats)
        {
            Console.WriteLine($"aion2-replay: stat frame of the own character, {stats.Count} ids: " + string.Join("  ", stats.OrderBy(k => k.Key).Select(k => $"{k.Key}={k.Value}")));
        }

        if (Environment.GetEnvironmentVariable("AION2_STATREC") is { Length: > 0 } statRecPath && source.Entities is Aion2.Aion2EntityDirectory recDirectory && recDirectory.LocalStats is { } recStats && events.Count > 0)
        {
            // a stat recording over the whole replay, to check the document's size and its shape against the server on real data (nothing is sent)
            DateTime recStart = events.Min(e => e.Timestamp), recEnd = events.Max(e => e.Timestamp);
            int recLocal = recDirectory.LocalPlayerId;
            var recMine = events.Where(e => e.SourceObjectId == recLocal).ToList();
            Combat.FightExtras recExtras = recDirectory.Combat.Slice(recStart, recEnd, _ => null);
            Aion2.Aion2CharacterInfo? recCharacter = recDirectory.LocalCharacter;
            int? recServer = recCharacter is { ServerId: > 0 } ? recCharacter.ServerId : null;
            var recSetup = new Aion2.StatRecordingSetup("expert", "back", 60, 30, 0, 0, 0, 0, 0, 150, 100);
            string recJson = Aion2.StatRecording.Build(new string('a', 32), recStart, recEnd, recSetup,
                new Aion2.StatRecordingCharacter(recCharacter is { ClassCode: > 0 } ? (recCharacter.ClassCode - 1) / 4 : null, recCharacter?.Level, recServer, Aion2.StatRecording.FactionOf(recServer)),
                recStats, recStats, Array.Empty<Aion2.StatChange>(), recMine, recExtras, recLocal, id => recDirectory.NpcIdOf(id), id => recDirectory.MonsterNameFor(id));
            File.WriteAllText(statRecPath, recJson);
            Console.WriteLine($"aion2-replay: stat recording of {recMine.Count} own events written to {statRecPath} ({recJson.Length / 1024} KB)");
        }

        Console.WriteLine($"aion2-replay: tickets belong now to {Aion2.Aion2Tickets.CurrentName ?? "nobody"}");
        Console.WriteLine($"aion2-replay: characters the login list gave: {string.Join(", ", Aion2.Aion2Tickets.Snapshot().Select(c => $"{c.Name} (class {c.ClassCode}, level {c.Level})"))}");
        foreach (Aion2.TicketCharacter ticketed in Aion2.Aion2Tickets.Snapshot())
        {
            ticketed.Tickets.TryGetValue(Aion2.Aion2Tickets.OdyleId, out Aion2.TicketValue odyle);
            ticketed.Tickets.TryGetValue(Aion2.Aion2Tickets.MissionsId, out Aion2.TicketValue missions);
            ticketed.Tickets.TryGetValue(Aion2.Aion2Tickets.PremiumId, out Aion2.TicketValue premium);
            Console.WriteLine($"aion2-replay: tickets of {ticketed.Name} (server {ticketed.ServerId}): Odyle {odyle.Count} + {odyle.Bonus}, missions {missions.Count} handed in, premium until {(premium.TimeMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(premium.TimeMs).ToLocalTime().ToString("g") : "none")}, event missions read {ticketed.Tickets.Keys.Count(k => Aion2.Aion2Missions.EventIndex(k) >= 0)}, corridor times {string.Join("/", new[] { 10000001, 10000002, 10000003 }.Select(i => ticketed.Tickets.TryGetValue(i, out Aion2.TicketValue ct) ? ct.TimeMs.ToString() : "-"))}");
        }

        if (events.Count > 0)
        {
            // what the hit data says about how hits landed, and whether the flags do what they are called (a double hit should do more than the same skill without it)
            Console.WriteLine("aion2-replay: hit kinds (hits with the flag; skills compared; median damage ratio with / without):");
            foreach (var effect in Combat.HitKindStats.Effects(events))
            {
                Console.WriteLine($"  {effect.Name,-8} {effect.Hits,7} hits  {effect.SkillsCompared,3} skills  x{effect.MedianRatio:0.00}");
            }
        }

        if (source.Entities is Aion2.Aion2EntityDirectory combatDirectory)
        {
            if (events.Count > 1 && source.Entities.LocalPlayerId >= 0)
            {
                // the rotation view's numbers for the local player over the whole recording
                DateTime from = events.Min(e => e.Timestamp), to = events.Max(e => e.Timestamp);
                var extras = combatDirectory.Combat.Slice(from, to, id => source.Entities.NameFor(id));
                var replayExtras = combatDirectory.Combat.Slice(from, to, id => source.Entities.NameFor(id), _ => true);
                Console.WriteLine($"aion2-replay: replay data: {replayExtras.Tracks?.Count ?? 0} tracks ({replayExtras.Tracks?.Sum(t => t.T.Length) ?? 0} points), {replayExtras.Windups?.Count ?? 0} windups, {replayExtras.Deaths?.Count ?? 0} deaths");
                foreach (var track in (replayExtras.Tracks ?? Array.Empty<Combat.PositionTrack>()).OrderByDescending(t => t.T.Length).Take(4))
                {
                    Console.WriteLine($"  entity {track.Entity,6} {source.Entities.NameFor(track.Entity),-14} {track.T.Length,5} points over {track.T[^1] / 1000.0,7:0} s, x {track.X.Min()}..{track.X.Max()} y {track.Y.Min()}..{track.Y.Max()}");
                }

                var own = events.Where(e => e.SourceObjectId == source.Entities.LocalPlayerId).ToList();
                var report = Combat.RotationAnalysis.Build(extras, source.Entities.LocalPlayerId, from, to, own, id => source.Entities.NameFor(id));
                Console.WriteLine($"aion2-replay: rotation of the local player: {report.Uses.Count} skill uses ({report.Skills.Count} skills), {report.Buffs.Count} effects, {report.Staggers.Count} staggers, {extras.Staggers.Count} stagger readings, {extras.Buffs.Count} effect events");
                Console.WriteLine("  opener: " + string.Join(" > ", report.Opener.Select(u => $"{Aion2.Protocol.Aion2SkillNames.Display(u.Name)}@{u.At:0.0}")));
                foreach (var skill in report.Skills.Take(6))
                {
                    Console.WriteLine($"  {skill.Name,-26} {skill.Uses,4} uses {skill.PerMinute,5:0.0}/min gap {skill.AvgGapSeconds,5:0.0}s share {skill.SharePercent,5:0.0}%");
                }

                foreach (var buff in report.Buffs.Take(6))
                {
                    Console.WriteLine($"  buff {buff.Name,-24} {buff.UptimePercent,5:0.0}% (you {buff.FromYouPercent,5:0.0}%) x{buff.Applications} {buff.Givers}");
                }
            }

            var lessons = combatDirectory.Combat.Lessons();
            Console.WriteLine($"aion2-replay: {lessons.Count} skill(s) learnt from casts and hits, {lessons.Count(l => l.Lesson.IsArea)} of them areas");
            foreach (var (skillId, lesson) in lessons.Where(l => l.Lesson.Seen > 0).Take(14))
            {
                Console.WriteLine($"  {skillId,9} {Aion2.Protocol.Aion2SkillNames.NameOf(skillId),-28} cast {lesson.CastMs,5} ms  seen {lesson.Seen,3}  wide {lesson.Wide,3}  single {lesson.Single,3}  lands {(lesson.LandMs is int land ? land + " ms" : "?"),-7} max on you {lesson.MaxOnYou}");
            }
        }

        Console.WriteLine($"aion2-replay: {segments} segment(s) on port {serverPort}, {events.Count} damage/heal event(s), calibrated={protocol.IsCalibrated}");
        if (events.Any(e => e.Estimated))
        {
            Console.WriteLine($"aion2-replay: {events.Count(e => e.Estimated)} of them estimated from hit notices ({events.Where(e => e.Estimated).Sum(e => e.Amount):N0} damage, {events.Where(e => e.Estimated).Select(e => e.SourceObjectId).Distinct().Count()} player(s)): world boss, the server sent no amounts");
        }
        foreach (var bossMap in Aion2.Aion2FieldBosses.Maps.Where(m => m.Id != 0))
        {
            var now = DateTime.Now;
            var lines = bossMap.Bosses.Select(b => (Boss: b, Status: Aion2.Aion2FieldBosses.StatusOf(b, now))).Where(x => x.Status.Phase != Aion2.BossPhase.Unknown).ToList();
            Console.WriteLine($"aion2-replay: field bosses of {bossMap.NameIn("en")} (list {bossMap.Id}): {lines.Count} of {bossMap.Bosses.Count} with a state");
            foreach (var (boss, status) in lines)
            {
                Console.WriteLine($"  {boss.NameIn("en"),-34} {status.Phase,-8} {(status.At is { } at ? at.ToString("yyyy-MM-dd HH:mm:ss") : "")}");
            }
        }

        // AION2_DUMP=<file>: every event as CSV (time, source id and name, target id, amount, heal, tick,
        // crit, skill) for working out how a total could be reproduced from the recording.
        if (Environment.GetEnvironmentVariable("AION2_DUMP") is { Length: > 0 } dumpPath)
        {
            using var dump = new StreamWriter(dumpPath);
            dump.WriteLine("time;source;sourceName;target;amount;heal;tick;crit;skill;viaSummon");
            foreach (var e in events)
            {
                dump.WriteLine(string.Join(';', e.Timestamp.ToString("O"), e.SourceObjectId, source.Entities.NameFor(e.SourceObjectId), e.TargetObjectId,
                    e.Amount, e.IsHeal ? 1 : 0, e.IsTick ? 1 : 0, e.IsCritical ? 1 : 0, e.Skill, e.ViaSummon ? 1 : 0));
            }
        }

        if (petLog is not null && source.Entities is Aion2.Aion2EntityDirectory petDirectory)
        {
            var pets = petDirectory.LocalPetStates;
            Console.WriteLine($"aion2-replay: {pets.Count} pet(s) in the pet list, {pets.Count(p => p.Level >= 3)} at the top level");
            foreach (var pet in pets.Where(p => p.Level >= 2).OrderByDescending(p => p.Level).ThenByDescending(p => p.Progress).Take(12))
            {
                Console.WriteLine($"  {Aion2.Protocol.Aion2Pets.PetName(pet.PetId, "de") ?? "?",-30} level {pet.Level}  {pet.Progress}/{Aion2.Protocol.Aion2Pets.ProgressNeeded(pet.Level)}");
            }

            var factions = petDirectory.Snapshot().Names.Keys.GroupBy(id => petDirectory.FactionOf(id) ?? "unknown").ToDictionary(g => g.Key, g => g.Count());
            var unknownNames = petDirectory.Snapshot().Names.Where(kv => petDirectory.FactionOf(kv.Key) is null).ToList();
            Console.WriteLine("aion2-replay: unknown faction, sample: " + string.Join(" | ", unknownNames.Take(40).Select(kv => $"{kv.Value}{(petDirectory.IsKnownPlayer(kv.Key) ? "(P)" : "")}{(petDirectory.NpcIdOf(kv.Key) is not null ? "(npc)" : "")}")));
            var bitByServerFaction = petDirectory.Snapshot().Names.Keys
                .Where(id => petDirectory.ServerIdOf(id) is int sv && sv / 1000 is 1 or 2)
                .GroupBy(id => (Server: petDirectory.ServerIdOf(id)!.Value / 1000, Bit: petDirectory.SeenProfileOf(id)?.ClassBits ?? -1))
                .OrderBy(g => g.Key.Server).ThenBy(g => g.Key.Bit).Select(g => $"server {g.Key.Server}xxx class bits {g.Key.Bit}: {g.Count()}");
            Console.WriteLine("aion2-replay: class bits of players with a known server: " + string.Join(" | ", bitByServerFaction));
            var actors = events.Select(e => e.SourceObjectId).Distinct().Where(id => petDirectory.NpcIdOf(id) is null && petDirectory.NameFor(id) is not null).ToList();
            Console.WriteLine($"aion2-replay: players that dealt damage or healed: {actors.Count}, faction known for {actors.Count(id => petDirectory.FactionOf(id) is not null)} ({actors.Count(id => petDirectory.FactionOf(id) == "Asmodian")} Asmodian)");
            Console.WriteLine($"aion2-replay: of {unknownNames.Count} unknown, {unknownNames.Count(kv => petDirectory.IsKnownPlayer(kv.Key))} are known players, {unknownNames.Count(kv => petDirectory.NpcIdOf(kv.Key) is not null)} are npcs");
            Console.WriteLine("aion2-replay: factions of the named players: " + string.Join(", ", factions.Select(kv => $"{kv.Key} {kv.Value}")));
            var detected = Aion2.Protocol.Aion2Maps.Detect(petDirectory.RecentMobPositions());
            Console.WriteLine($"aion2-replay: map detected from the last {petDirectory.RecentMobPositions().Count} monsters: {detected?.Title ?? "none"}; own position {(petDirectory.LocalPosition is { } lp ? $"({lp.X:0}, {lp.Y:0})" : "unknown")}");
            foreach (var mob in petDirectory.RecentMobPositions().TakeLast(6))
            {
                Console.WriteLine($"aion2-replay:   recent monster {Aion2.Protocol.Aion2Npcs.NameOf(mob.NpcId, "en") ?? "?"} [{mob.NpcId}] at ({mob.X:0}, {mob.Y:0}), pets {string.Join("/", Aion2.Protocol.Aion2Pets.PetsOfNpc(mob.NpcId))}");
            }

            if (petDirectory.LocalTarget is { } target)
            {
                var petsOfTarget = target.NpcId is int tn ? Aion2.Protocol.Aion2Pets.PetsOfNpc(tn) : Array.Empty<int>();
                Console.WriteLine($"aion2-replay: last marked monster: entity {target.EntityId}, npc {target.NpcId} ({(target.NpcId is int n2 ? Aion2.Protocol.Aion2Npcs.NameOf(n2, "en") : "?")}) -> pet(s) " +
                    string.Join(", ", petsOfTarget.Select(p => Aion2.Protocol.Aion2Pets.PetName(p, "de"))));
            }

            if (File.Exists(petLog))
            {
                Console.WriteLine("aion2-replay: pet farm log:");
                foreach (string line in File.ReadLines(petLog).Take(40))
                {
                    Console.WriteLine("  " + line);
                }
            }
        }

        if (events.Count == 0)
        {
            return;
        }

        TimeSpan span = events.Max(e => e.Timestamp) - events.Min(e => e.Timestamp);
        Console.WriteLine($"aion2-replay: span {span:hh\\:mm\\:ss}");
        foreach (var actor in events.Where(e => !e.IsHeal).GroupBy(e => e.SourceObjectId).OrderByDescending(g => g.Sum(e => e.Amount)).Take(12))
        {
            long total = actor.Sum(e => e.Amount);
            int crits = actor.Count(e => e.IsCritical);
            Console.WriteLine($"  {source.Entities.NameFor(actor.Key) ?? actor.Key.ToString(),-22} damage {total,9:N0}  hits {actor.Count(),5}  crit {100.0 * crits / actor.Count(),4:F0}%");
            foreach (var skill in actor.GroupBy(e => e.Skill).OrderByDescending(g => g.Sum(e => e.Amount)).Take(3))
            {
                Console.WriteLine($"      {skill.Key,-26} {skill.Sum(e => e.Amount),9:N0} in {skill.Count(),4} hit(s), avg {skill.Average(e => e.Amount):F0}");
            }
        }

        if (source.Entities is Aion2.Aion2EntityDirectory partyDirectory && Environment.GetEnvironmentVariable("AION2_PARTY") is { Length: > 0 })
        {
            // Who the meter thinks is in the party, and for which players the server reports hit points.
            Console.WriteLine("party roster: " + string.Join(", ", partyDirectory.PartyNames));
            foreach ((int id, int readings) in partyDirectory.HitPoints.ReadingCounts().OrderByDescending(kv => kv.Value))
            {
                if (partyDirectory.IsKnownPlayer(id))
                {
                    string pname = partyDirectory.NameFor(id) ?? id.ToString();
                    Console.WriteLine($"  hp readings for player {pname,-18} id {id,6}: {readings,5}  inRoster={partyDirectory.PartyNames.Contains(pname)} local={partyDirectory.IsLocalPlayer(id)}");
                }
            }
        }

        if (source.Entities is Aion2.Aion2EntityDirectory directory)
        {
            Console.WriteLine("aion2-replay: " + directory.Describe());
        }

        if ((source.Entities as Aion2.Aion2EntityDirectory)?.LocalCharacter is { } character)
        {
            Console.WriteLine($"aion2-replay: character {character.Name}, class code {character.ClassCode}, level {character.Level}, {character.Equipment.Count} equipped item(s), server id {character.ServerId} = {Aion2.Protocol.Aion2Servers.NameOf(character.ServerId)}");
            var directory2 = (Aion2.Aion2EntityDirectory)source.Entities;
            foreach (var item in directory2.LocalEquipment)
            {
                var info = Aion2.Protocol.Aion2ItemCatalog.Find(item.ItemId);
                Console.WriteLine($"    slot {item.SlotIndex,2}: {info?.Name ?? item.ItemId.ToString()}{(item.Enchant > 0 ? " +" + item.Enchant : "")} (item level {info?.ItemLevel}{(item.ItemLevel > 0 ? $" shown {item.ItemLevel}" : "")}, grade {info?.Grade}, tier {info?.Tier}) lines {string.Join(" ", item.Stats?.Select(k => $"{k.StatId}={k.Value}") ?? Array.Empty<string>())} key {item.Uid:X}");
            }

            var skillNames = Aion2.Protocol.Aion2SkillNames.Load();
            foreach (var board in directory2.LocalDaevanion)
            {
                var sum = Aion2.Protocol.Aion2DaevanionCatalog.Summarize(board.BoardId, board.NodeIds);
                Console.WriteLine($"    daevanion {sum.Name}: {sum.ActiveNodes} nodes ({sum.KnownNodes} known) | skills {string.Join(", ", sum.SkillBonuses.Select(kv => skillNames.GetValueOrDefault(kv.Key, kv.Key.ToString()) + " +" + kv.Value))} | {string.Join(", ", sum.Stats.Select(kv => kv.Key + "+" + kv.Value))}");
            }

            Console.WriteLine($"    skills: {directory2.LocalSkills.Count}");
            foreach (var skill in directory2.LocalSkills.Where(k => k.SkillId % 10000 == 0))
            {
                Console.WriteLine($"      {skillNames.GetValueOrDefault(skill.SkillId, skill.SkillId.ToString()),-28} level {skill.Level}{(skill.Level > skill.BaseLevel ? $" ({skill.BaseLevel}+{skill.Level - skill.BaseLevel})" : "")}");
            }
        }

        int local = source.Entities.LocalPlayerId;
        if (source.Entities is Aion2.Aion2EntityDirectory bossDirectory)
        {
            if (Environment.GetEnvironmentVariable("AION2_DUMP") is { Length: > 0 } hpDumpPath)
            {
                using var hpDump = new StreamWriter(hpDumpPath + ".hp.csv");
                hpDump.WriteLine("entity;time;hp");
                foreach (var (bossEntity, _) in bossDirectory.KnownBosses())
                {
                    foreach (var sample in bossDirectory.HitPoints.SamplesAround(bossEntity, DateTime.MinValue, DateTime.MaxValue))
                    {
                        hpDump.WriteLine($"{bossEntity};{sample.At:O};{sample.Hp}");
                    }
                }
            }

            foreach (var (entityId, npcId) in bossDirectory.KnownBosses())
            {
                var info = Aion2.Protocol.Aion2BossCatalog.Find(npcId);
                int hitCount = events.Count(e => !e.IsHeal && e.TargetObjectId == entityId);
                long taken = events.Where(e => !e.IsHeal && e.TargetObjectId == entityId).Sum(e => e.Amount);
                Console.WriteLine($"aion2-replay: boss entity {entityId} = NPC {npcId} {info?.Name} ({info?.Instance}): {hitCount} hits, {taken:N0} damage taken");
                var resets = bossDirectory.HitPoints.ResetsOf(entityId);
                long? highest = bossDirectory.HitPoints.HighestSeen(entityId);
                if (highest is long full && full > 0)
                {
                    DateTime attemptStart = resets.Count > 0 ? resets[^1] : DateTime.MinValue;
                    var attemptHits = events.Where(e => !e.IsHeal && e.TargetObjectId == entityId && e.Timestamp >= attemptStart).ToList();
                    var readings = bossDirectory.HitPoints.SamplesAround(entityId, attemptStart, DateTime.MaxValue).Select(r => (r.At, r.Hp)).ToList();
                    var ownHeals = events.Where(e => e.IsHeal && e.SourceObjectId == entityId && e.TargetObjectId == entityId && e.Timestamp >= attemptStart);
                    var check = Combat.HpCheck.Evaluate(readings, attemptHits.Concat(ownHeals).ToList(), full);
                    Console.WriteLine($"aion2-replay:   hit points: max {full:N0}, {resets.Count} reset(s), last attempt {attemptHits.Sum(e => e.Amount):N0} damage counted"
                        + (check is null ? "" : $"; HP lost {check.Lost:N0}, counted {check.Counted:N0} ({check.Ratio:P1}), killed {check.Killed}, verdict {check.Verdict}"
                            + (check.Healed > 0 ? $", healed itself {check.Healed:N0}" : "")));
                }
            }
        }

        foreach (var (serverId, names) in source.ServerIdsSeen.OrderBy(k => k.Key))
        {
            Console.WriteLine($"aion2-replay: server id {serverId} = {Aion2.Protocol.Aion2Servers.NameOf(serverId)}: {names.Count} sample name(s) {string.Join(", ", names.Take(6))}");
        }

        Console.WriteLine($"aion2-replay: local player id {(local >= 0 ? local.ToString() : "unknown")} = {(local >= 0 ? source.Entities.NameFor(local) : "-")}");
        long heal = events.Where(e => e.IsHeal).Sum(e => e.Amount);
        Console.WriteLine($"aion2-replay: self-heals {heal:N0} ({events.Count(e => e.IsHeal)} event(s))");
    }
}
