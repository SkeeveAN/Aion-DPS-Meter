using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using AionDPS.Combat.Sources;
using AionDPS.Data;
using AionDPS.History;
using AionDPS.Update;
using AionDPS.Upload;
using VelopackUpdateInfo = Velopack.UpdateInfo;

namespace AionDPS.Ui;

/// <summary>Moved out of the main window: TrayAndUpdates.</summary>
internal sealed class TrayAndUpdateService
{
    private readonly AppCore _h;

    public TrayAndUpdateService(AppCore host) => _h = host;

    /// <summary>The posting time of the newest announcement the server named last; the click on the icon stores it as "seen".</summary>
    internal long? _latestAnnouncement;

    /// <summary>The update already downloaded and staged, so a repeating check does not fetch the
    /// same one twelve times an hour -- and so clicking the notice knows what to restart into.
    /// Aliased because Velopack's UpdateInfo would otherwise collide with nothing in particular,
    /// but reads ambiguously next to _h project's own update code.</summary>
    internal VelopackUpdateInfo? _downloadedUpdate;

    internal static string RestartSnapshotPath => Path.Combine(Path.GetTempPath(), "AionDPS", "restart-session.aiondps");

    /// <summary>A snapshot older than _h is a leftover of some earlier run, not a restart.</summary>
    internal static readonly TimeSpan RestartSnapshotMaxAge = TimeSpan.FromMinutes(15);

    internal bool _updateCheckRunning;

    internal DateTime _dataRefreshedAt = DateTime.MinValue;

    /// <summary>The newest campaign start the server named last; the click on the Twitch icon stores it as "seen".</summary>
    internal long _latestTwitchDrops;

    // --- The update hint in the transparent (Hide UI) modes: the status row with its notice is hidden there. ---
    internal string? _updateBadgeFull;

    internal string? _updateBadgeShort;

    internal bool _clientOutdated;














    /// <summary>A restart or an update has saved its state in this run: the end of the program that follows leaves it alone (the new process may even have read it by then).</summary>
    private bool _restartSaved;

    internal void SaveRestartSnapshot(string? path = null)
    {
        path ??= RestartSnapshotPath;
        _restartSaved = true;
        _h.Uploads.UploadKilledBossesNow();
        try
        {
            // Who is who is kept even without a fight in the list (the first minutes of an instance, an old session on show): the game names a player only when he comes into sight.
            Aion2DirectorySnapshot? directory = (_h._liveSource?.Entities as Aion2EntityDirectory)?.Snapshot();
            if (_h._historyMode)
            {
                SavePlayers(path, directory);
                return;
            }

            Dictionary<int, string> names = _h.SessionData.CollectSessionNames();
            SessionFile.Save(path, _h._aggregator.Events, _h._avoids, _h._kills, names, directory, _h.SessionData.CollectSessionPlayers(names.Keys), _h.SessionData.SessionMetaNow());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A restart must never be blocked by a session that could not be kept.
        }
    }

    /// <summary>The player ends the program: it may be back in a minute, in the same place, and the game names the players around only once. Only them, the next start has an empty list.</summary>
    internal void SavePlayersOnExit(string path)
    {
        if (_restartSaved || _h._liveSource?.Entities is not Aion2EntityDirectory directory)
        {
            return;
        }

        try
        {
            SavePlayers(path, directory.Snapshot(ownToo: false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The program ends all the same.
        }
    }

    private static void SavePlayers(string path, Aion2DirectorySnapshot? directory)
        => SessionFile.Save(path, Array.Empty<DamageEvent>(), Array.Empty<AvoidEvent>(), Array.Empty<KillEvent>(), new Dictionary<int, string>(), directory);

    internal void TryRestoreRestartSnapshot(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            SessionFile.LoadedSession session = SessionFile.Load(path);
            File.Delete(path);
            if (DateTime.Now - session.SavedAt > RestartSnapshotMaxAge)
            {
                return;
            }

            if (session.Directory is { } directory && _h._source?.Entities is Aion2EntityDirectory live)
            {
                live.RestoreFrom(directory);
            }

            if (session.Events.Count == 0)
            {
                return;
            }

            _h._avoids.AddRange(session.Avoids);
            _h._kills.AddRange(session.Kills);
            _h._aggregator.IngestEvents(session.Events);
            _h._sessions.Feed(new CombatBatch(session.Events, Array.Empty<AvoidEvent>(), Array.Empty<KillEvent>()));
            _h.RefreshRows();
            _h.Uploads.ShowUploadStatus($"Resumed {session.Events.Count:N0} event(s) from before the restart.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            // Unreadable leftover: ignore it, the meter starts fresh.
            try { File.Delete(path); } catch (IOException) { }
        }
    }

    /// <summary>App &gt; Restart client: keeps the session, starts a fresh process, ends _h one.</summary>
    internal void OnRestartClientClicked(object sender, RoutedEventArgs e)
    {
        SaveRestartSnapshot();
        string? exe = Environment.ProcessPath;
        if (exe is null)
        {
            return;
        }

        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        Application.Current.Shutdown();
    }

    /// <summary>The tray icon with its right-click menu; there for as long as the meter runs (not in
    /// the headless test modes, which must not put anything on the user's screen).</summary>
    internal void CreateTrayIcon()
    {
        SingleInstance.ShowRequested = ShowFromTray; // a second start of the program asks for the same as the tray icon: the dashboard
        if (AppCore.Headless)
        {
            return;
        }

        var loc = LocalizationManager.Instance;
        try
        {
            _h._trayIcon = new TrayIcon(() => _h.Hub._hubWindow?.Hide(), ShowFromTray,
                Path.Combine(AppContext.BaseDirectory, "assets", "app", "aiondps.ico"),
                "Aion DPS Meter " + AppVersion.Text,
                new (string?, Action?)[]
                {
                    (loc["Main.Tray.Show"], ShowFromTray),
                    (loc["Main.Tray.ToggleUi"], _h.Hub.ToggleHubVisible),
                    (loc["Main.Tray.StreamLink"], _h.Stream.CopyStreamLink),
                    (loc["Main.MenuApp.CheckForUpdates"], () => _ = RunUpdateCheck(announceResult: true)),
                    (null, null),
                    (loc["Main.Tray.Exit"], _h.Exit),
                },
                ShowFromTray);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            // No icon file: the meter works without a tray icon.
        }
    }

    /// <summary>A double click on the tray icon (and "Show" of its menu) brings the dashboard back, and opens it when it is not open; the small meter window stays where it is.</summary>
    internal void ShowFromTray()
    {

        if (_h.Hub._hubWindow is { IsLoaded: true } hub)
        {
            hub.Show();
            hub.WindowState = WindowState.Normal;
            hub.Activate();
        }
        else
        {
            _h.Hub.OnOpenHubClicked(_h, new RoutedEventArgs());
        }
    }

    internal void OnMinimizeToTrayClicked(object sender, RoutedEventArgs e)
    {
        _h._trayIcon?.HideWindow();
    }

    /// <summary>
    /// Asks GitHub whether a newer release exists and, if so, downloads it in the background and
    /// says so in the status row. Nothing is swapped while the meter runs: Velopack stages the new
    /// version and it becomes active on the next start, so an update never interrupts a fight.
    ///
    /// <paramref name="announceResult"/> separates the two callers. The automatic checks (startup
    /// and the five-minute timer) pass false: they swallow every failure, because a machine that is
    /// offline, or a GitHub that is rate-limiting, would otherwise produce a message box on top of
    /// a boss fight every five minutes. The menu item passes true, because a check the user just
    /// asked for that silently does nothing is indistinguishable from "you are up to date", which
    /// is the one answer it must not fake.
    /// </summary>
    /// <summary>The server will not take uploads from _h version: say so once, in the status row and the badge (no pop-up: it came at the worst moments). With "check for
    /// updates" on, the update is fetched now; with it off the meter does not talk to GitHub.</summary>
    internal void OnClientOutdated(string requiredVersion)
    {
        var loc = LocalizationManager.Instance;
        _h.Uploads.ShowUploadStatus(loc["Upload.ClientOutdatedStatus"]);
        _clientOutdated = true;
        bool automatic = MeterSettings.Load().CheckForUpdates;
        if (automatic)
        {
            _ = RunUpdateCheck(announceResult: false);
        }
    }

    /// <summary>The server allows _h version after all: take the warning back.</summary>
    internal void OnClientAllowed()
    {
        _clientOutdated = false;
    }

    /// <summary>One check at a time: the start-up check, the timer, the menu and a refused upload all come here, and two downloads of the same
    /// update at once would only fight over Velopack's staging folder. A call that arrives while one is running is dropped; the running one does the work.</summary>
    internal async Task RunUpdateCheck(bool announceResult, bool askBeforeInstall = false)
    {
        if (_updateCheckRunning)
        {
            return;
        }

        _updateCheckRunning = true;
        try
        {
            await RunUpdateCheckCore(announceResult, askBeforeInstall);
        }
        finally
        {
            _updateCheckRunning = false;
        }
    }

    /// <summary>The data the server has newer than the shipped set (tables, names, texts, maps; see DataUpdateClient) is taken into the data folder: at the start and then every two hours, off the
    /// window's thread. It belongs to the update function, so it runs whenever "check for updates" is on, also without the upload consent. The boss tables (which monster is a boss, how long it takes to rage)
    /// are read again at once, so a new instance's bosses are recognised without a restart; the maps, the pets and the collectibles too (the pet map takes them at its next picture); the other tables are used from the next start.</summary>
    internal async Task RefreshDataAsync()
    {
        if (AppCore.Headless || DateTime.UtcNow - _dataRefreshedAt < TimeSpan.FromHours(2) || !MeterSettings.Load().CheckForUpdates)
        {
            return;
        }

        _dataRefreshedAt = DateTime.UtcNow;
        DataUpdateResult result = await Task.Run(() => DataUpdateClient.RefreshAsync());
        if (result.Taken > 0 || result.Removed > 0)
        {
            Aion2BossCatalog.Reload();
            Aion2BossRage.Reload();
            // the maps (their fit), the pets and the collectibles too, so a corrected table shows without a restart (the pet map takes them at its next picture)
            Aion2Maps.Reload();
            Aion2Pets.Reload();
            Aion2Gather.Reload();
            SpokenForms.Reload();
        }
    }

    /// <summary>The event timetable from the server (see ScheduleClient); in restricted mode the meter stays with the table it has. The region of the own server
    /// gives the clock of that region; before the own character is known the table kept from the last run stays (or the European one when there is none).</summary>
    internal async Task RefreshSchedule()
    {
        if (PrivacyConsent.Restricted)
        {
            return;
        }

        string? region = _h.Uploads.Aion2OwnServerId() is int serverId ? Aion2Servers.RegionCodeOf(serverId) : null;
        if (region is null && File.Exists(Schedule.ScheduleClient.CachePath))
        {
            return;
        }

        _h._scheduleRegion = region ?? _h._scheduleRegion;
        await Schedule.ScheduleClient.RefreshAsync(region);
    }

    internal async Task RefreshAnnouncementsBadge()
    {
        if (PrivacyConsent.Restricted)
        {
            return;
        }

        long? latest = await Announcements.AnnouncementsClient.GetLatestAsync();
        if (latest is null)
        {
            return;
        }

        // The first call comes from the constructor, before app.Run: there is no UI synchronization context yet, so the code after the await
        // runs on a pool thread and must not touch the window itself. The dispatcher takes the update and does it once the window runs.
        await _h.Dispatcher.InvokeAsync(() =>
        {
            _latestAnnouncement = latest;
            var settings = MeterSettings.Load();
            if (settings.AnnouncementsSeen == 0)
            {
                // A fresh install (or the first run with _h feature) starts from "everything seen": the badge means "something new since you last looked".
                settings.AnnouncementsSeen = latest.Value;
                settings.Save();
            }

        });
    }

    /// <summary>Shows the Twitch icon while a Twitch Drops campaign runs, with "New" while its start is newer than the one seen at the last click.</summary>
    internal async Task RefreshTwitchDropsBadge()
    {
        if (PrivacyConsent.Restricted)
        {
            return;
        }

        var status = await Announcements.TwitchDropsClient.GetStatusAsync();
        if (status is null)
        {
            return;
        }

        // Same as in RefreshAnnouncementsBadge: the first call is made before app.Run, so the window is only touched on its dispatcher.
        var (running, latest) = status.Value;
        await _h.Dispatcher.InvokeAsync(() =>
        {
            _latestTwitchDrops = latest;
        });
    }

    internal async Task RunUpdateCheckCore(bool announceResult, bool askBeforeInstall = false)
    {
        // The automatic checks respect the setting; the menu item ignores it, since clicking it IS
        // the consent that setting stands in for.
        if (!announceResult && !MeterSettings.Load().CheckForUpdates)
        {
            return;
        }

        if (!UpdateService.CanUpdate)
        {
            if (announceResult)
            {
                ThemedMessageBox.Show(_h.OwnerWindow,
                    "This copy was not installed by the updater, so it cannot update itself.\n\n" +
                    "That is normal for a build run straight from source or unzipped by hand. " +
                    "Installed copies update themselves silently.\n\n" +
                    UpdateDiagnostics(),
                    "Check for updates", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            return;
        }

        VelopackUpdateInfo? update;
        try
        {
            update = await UpdateService.CheckAsync();
        }
        catch (Exception ex)
        {
            if (announceResult)
            {
                ThemedMessageBox.Show(_h.OwnerWindow, $"Could not reach GitHub to check for updates.\n\n{ex.Message}",
                    "Check for updates", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            return;
        }

        if (update is null)
        {
            SetUpdateStatus(null, null);
            if (announceResult)
            {
                ThemedMessageBox.Show(_h.OwnerWindow, $"You are running the latest version ({AppVersion.Text}).",
                    "Check for updates", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            return;
        }

        string version = update.TargetFullRelease.Version.ToString();

        // Downloading the same update again on every timer tick would re-fetch it twelve times an
        // hour for as long as the meter stays open. A newer one than the version waiting replaces
        // it: kept, the older one was what got installed, and the newest then took a second round
        // (0.9.34 -> 0.9.35 -> 0.9.36 on the StacysView fork, with 0.9.36 already out).
        if (_downloadedUpdate is { } staged && staged.TargetFullRelease.Version.CompareTo(update.TargetFullRelease.Version) >= 0)
        {
            if (announceResult)
            {
                await OfferRestartAsync(staged, staged.TargetFullRelease.Version.ToString());
            }

            return;
        }

        // The start-up check asks first and downloads only on "Yes" (OfferInstallAsync); a "No" leaves the update to the five-minute check.
        if (askBeforeInstall)
        {
            await OfferInstallAsync(update, version);
            return;
        }

        SetUpdateStatus(string.Format(LocalizationManager.Instance["Overlay.UpdateDownloading"], version), "↓ " + version);

        try
        {
            await UpdateService.DownloadAsync(update);
        }
        catch (Exception ex)
        {
            SetUpdateStatus(null, null);
            if (announceResult)
            {
                ThemedMessageBox.Show(_h.OwnerWindow, $"The update could not be downloaded.\n\n{ex.Message}",
                    "Check for updates", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            return;
        }

        _downloadedUpdate = update;
        SetUpdateStatus(string.Format(LocalizationManager.Instance["Overlay.UpdateReady"], version), "↑ " + version);

        if (announceResult)
        {
            await OfferRestartAsync(update, version);
        }
    }

    /// <summary>Where _h copy runs and whether the updater sits next to it, so a "not installed by
    /// the updater" message says why (an installed copy keeps Update.exe one folder above its
    /// "current" folder).</summary>
    internal static string UpdateDiagnostics()
    {
        string folder = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        string? parent = Path.GetDirectoryName(folder);
        string updater = parent is null ? "" : Path.Combine(parent, "Update.exe");
        return $"Running from: {folder}\nUpdate.exe expected at: {updater}\n"
            + (File.Exists(updater) ? "Update.exe: found." : "Update.exe: MISSING.");
    }

    internal void OnCheckForUpdatesClicked(object sender, RoutedEventArgs e)
    {
        _ = RunUpdateCheck(announceResult: true);
    }

    /// <summary>
    /// The update is already on disk by _h point; all that is left is a restart, which is quick
    /// and needs no installer and no elevation. Still asked rather than done: the meter is being
    /// watched during a fight, and deciding on its own to disappear and come back mid-boss is not
    /// its call to make. Declining costs nothing -- the staged version applies on the next normal
    /// start anyway.
    ///
    /// <para>
    /// Shown as the meter's own themed window (UpdateWindow) rather than MessageBox: _h window draws its own chrome
    /// everywhere else (WindowStyle="None"), and a native OS dialog looked out of place (per the user). The window lists what changed
    /// since the installed version.
    /// </para>
    /// </summary>
    internal async Task OfferRestartAsync(VelopackUpdateInfo update, string version)
    {
        var loc = LocalizationManager.Instance;
        if (await AskAboutUpdateAsync(version, loc["Main.UpdateReady.Title"], loc["Main.UpdateReady.Message"], loc["Main.UpdateReady.Later"], loc["Main.UpdateReady.RestartNow"]))
        {
            // Window geometry and settings are saved in OnClosing, which ApplyAndRestart never reaches
            // because it ends the process itself -- so save first, then hand over.
            SaveRestartSnapshot();
            UpdateService.ApplyAndRestart(update);
        }
    }

    /// <summary>The same window as <see cref="OfferRestartAsync"/>, asking before the download: "a new version, install it? No / Yes". Shown by the start-up check.</summary>
    internal async Task OfferInstallAsync(VelopackUpdateInfo update, string version)
    {
        var loc = LocalizationManager.Instance;
        if (await AskAboutUpdateAsync(version, loc["Main.UpdateAvailable.Title"], loc["Main.UpdateAvailable.Message"], loc["Main.UpdateAvailable.No"], loc["Main.UpdateAvailable.Yes"]))
        {
            await InstallUpdateNowAsync(update);
        }
    }

    /// <summary>Fetches what changed since the installed version (aiondps.com, also in restricted mode: it is part of the permission to update; without an answer the window
    /// comes without the list) and asks. Not asked twice at once: the window is modal, and a second check that finds the same update waits for the first.</summary>
    internal async Task<bool> AskAboutUpdateAsync(string version, string heading, string messageFormat, string noLabel, string yesLabel)
    {
        var loc = LocalizationManager.Instance;
        IReadOnlyList<ChangelogVersion> changes = await ChangelogClient.GetAsync(AppVersion.Text, version, loc.Language);
        return UpdateWindow.Ask(_h.OwnerWindow, heading, string.Format(messageFormat, version, AppVersion.Text), string.Format(loc["Main.Update.WhatsNew"], AppVersion.Text), changes, noLabel, yesLabel);
    }

    /// <summary>"Yes" on the start-up question: fetch the update (the notice shows the progress) and restart into it.</summary>
    internal async Task InstallUpdateNowAsync(VelopackUpdateInfo update)
    {
        string version = update.TargetFullRelease.Version.ToString();
        _updateCheckRunning = true;
        try
        {
            SetUpdateStatus(string.Format(LocalizationManager.Instance["Overlay.UpdateDownloading"], version), "↓ " + version);
            await UpdateService.DownloadAsync(update);
            _downloadedUpdate = update;
            // Window geometry and settings are saved in OnClosing, which ApplyAndRestart never reaches: save first, then hand over (as OfferRestartAsync).
            SaveRestartSnapshot();
            UpdateService.ApplyAndRestart(update);
        }
        catch (Exception ex)
        {
            SetUpdateStatus(null, null);
            ThemedMessageBox.Show(_h.OwnerWindow, $"The update could not be downloaded.\n\n{ex.Message}",
                "Check for updates", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _updateCheckRunning = false;
        }
    }

    /// <summary>Remembers what the update check says (null = nothing to show) and puts it on the overlays.</summary>
    internal void SetUpdateStatus(string? fullText, string? shortText)
    {
        _updateBadgeFull = fullText;
        _updateBadgeShort = shortText;
    }
}
