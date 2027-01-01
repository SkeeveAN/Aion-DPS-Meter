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

/// <summary>
/// The main meter window. Holds its own LiveAggregator, fed from the Aion 2 packet capture.
/// </summary>
public sealed partial class AppCore
{
    internal readonly MeterRowsService MeterRows;
    internal readonly TargetPickerService TargetPicker;
    internal readonly CopyService Copying;
    internal readonly HubController Hub;
    internal readonly TrayAndUpdateService TrayUpdates;
    internal readonly OverlayService Overlays;
    internal readonly SessionDataService SessionData;
    internal readonly UploadCoordinator Uploads;
    internal readonly StreamService Stream;
    internal ObservableCollection<PlayerRow> _rows = new();
    internal ListCollectionView? _playersView;

    /// <summary>Running totals over the events (see DamageIndex); the refresh takes in what is new instead of rescanning.</summary>
    internal readonly DamageIndex _index = new();

    /// <summary>The stress test sets this to compare the totals of the index with those of a full rescan.</summary>
    internal bool ForceFullRefresh { get; set; }

    internal Dictionary<int, PlayerRow> _rowsByObjectId = new();
    internal readonly Dictionary<int, string> _targetNames = new();

    /// <summary>
    /// Identity (name/class/level) per source object id, independent of PlayerRow. RefreshRows
    /// removes and later re-creates a row for any source that drops out of the current Mob/Boss
    /// filter, but a fresh PlayerRow only ever gets "0x########" -- the real identity, set once
    /// directly on the row object, would otherwise be lost for good the moment that row got
    /// filtered out once. Mirrors _targetNames, which already solved the identical problem for
    /// target display names. Reserved for the network (Aion 2 packet-capture) path, which does not
    /// populate it yet -- see ResolveDisplayName's own remarks.
    /// </summary>
    internal readonly Dictionary<int, (string Name, string ClassName, int Level)> _playerIdentities = new();

    internal LiveAggregator _aggregator = new();
    internal GlobalHotkeys? _hotkeys;

    /// <summary>The dispatcher of the thread that made the core (the interface thread).</summary>
    internal System.Windows.Threading.Dispatcher Dispatcher { get; } = System.Windows.Threading.Dispatcher.CurrentDispatcher;

    /// <summary>The dashboard as the owner of dialogs; null while it is hidden or not there.</summary>
    internal Window? OwnerWindow => Hub._hubWindow is { IsVisible: true } window ? window : null;

    /// <summary>Raised once, when the program has started and the dashboard is open: the first-start questions and what follows.</summary>
    internal event Action? Started;

    /// <summary>Ends the program (the work is stopped and saved when the application ends, see <see cref="Stop"/>).</summary>
    internal void Exit()
    {
        _hubForceClose = true; // the dashboard closes without asking (exit or tray)
        Application.Current?.Shutdown();
    }
    internal MessageSink? _sink;
    internal ShutdownGuard? _shutdownGuard;
    internal bool _paused;

    /// <summary>Null = "All" (the Mob/Boss filter's first, always-present entry).</summary>
    internal int? _selectedTargetId;

    /// <summary>
    /// Both null = the whole history of whichever target _selectedTargetId names (every kill of it
    /// combined), matching this app's original behavior. Both set = one specific numbered run
    /// picked from the dropdown (see ApplyMobBossSearchFilter's own remarks on why a boss farmed
    /// repeatedly - per the user, "e.g. Raksang Boilheart 5x in a row" - gets split into "#1".."#N"
    /// entries there instead of one entry silently averaging all of them together). Consulted by
    /// RefreshRows (to scope the live table) and the 3-arg BuildEncounterUpload overload (to scope
    /// an upload) - every OTHER place that sets _selectedTargetId directly (not via the dropdown)
    /// must also set these back to null, since they all want that target's full history, not
    /// whatever run happened to be selected in the UI before that code ran.
    /// </summary>
    internal DateTime? _selectedRunWindowStart;
    internal DateTime? _selectedRunWindowEnd;


    /// <summary>Master list backing the Mob/Boss dropdown -- kept separate from MobBossFilter's own
    /// Items, which now show a SEARCH-FILTERED subset (see ApplyMobBossSearchFilter/the
    /// SearchableComboBox template in the XAML). RefreshMobBossFilterItems's dedup and "upload
    /// every boss since Clear" (OnUploadLastRunClicked) both need the full, unfiltered set
    /// regardless of whatever the user currently has typed into the search box.</summary>
    internal readonly List<(int TargetId, string Name, bool IsPlayer)> _mobBossEntries = new();

    internal ComboBoxItem _mobBossAllItem;
    internal readonly object? _mobBossAllContent;
    internal readonly BindingBase? _mobBossAllContentBinding;
    internal readonly object? _mobBossAllTag;

    /// <summary>Found once, in OnWindowLoaded, via the SearchableComboBox template's
    /// PART_SearchBox -- null until then, and also whenever the template hasn't produced one for
    /// some reason (defensive; every code path already tolerates a no-op filter in that case).</summary>
    internal TextBox? _mobBossSearchBox;

    /// <summary>Mirror MeterSettings.ShowShareBars/ShowDamageTaken - cached here because
    /// RefreshRows runs every second and must not re-read the settings file each time.</summary>
    internal bool _showShareBars = true;
    internal bool _showBossHp;
    internal TimetableWindow? _timetable;
    internal HotkeyOverlayWindow? _hotkeyOverlay;
    internal DesignerEntry? _designerEntry;
    internal WorldBossController? _worldBoss;
    internal AssistController? _assist;
    internal LootOverlayController? _loot;
    internal CraftOverlayController? _craft;
    internal CombatOverlayController? _combat;
    internal MenuWatcher? _menuWatcher;

    internal IntroWindowWatcher? _introWatcher;
    internal Streaming.StreamOverlayServer? _streamServer;
    internal readonly SharedTimer _streamTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    internal NetworkOverlayController? _network;
    internal DummyTestController? _dummy;
    internal readonly SharedTimer _gateTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    internal TimetableReminder? _timetableReminder;
    internal PetFarmWindow? _petFarm;
    internal PetFarmController? _petFarmController;
    internal PetMapController? _petMapController;
    /// <summary>Whose rows are shown: everybody, the own group, or the corps (two groups together).</summary>

    /// <summary>The All / Group / Corps filter belongs to the compact transparent overlay only (its header carries the
    /// switch); the normal window and the chip overlay always list everybody whose damage arrives.</summary>


    // The players who fought the same monsters as the group, for the corps scope (see ComputeCorps).

    // Everyone the party roster named since the data was last cleared. Leaving the group (after the
    // boss is dead, out of the instance) empties the roster, but the fight on screen is still that
    // group's: the group scope has to keep showing them.
    internal readonly HashSet<string> _groupNames = new(StringComparer.Ordinal);

    /// <summary>What the rows show: damage dealt, healing done, damage taken (with deaths) or the two all-in-one views -
    /// the Mode menu and the compact overlay's badge go round them.</summary>
    internal enum MeterMode { Damage, Heal, Taken, All, AllCompact }

    internal MeterMode _mode;

    // The look "Own" shows every figure on one row and sorts by what its mode says: the three modes of the other looks do not apply to it.
    internal bool _ownLook;
    internal bool _ownClickThrough = true;

    internal bool _healMode => _mode == MeterMode.Heal && !_ownLook;

    internal bool _takenMode => _mode == MeterMode.Taken && !_ownLook;

    /// <summary>All in One: damage, healing and damage taken side by side on the damage rows.</summary>
    internal bool _allMode => _mode == MeterMode.All;

    /// <summary>All in One Compact: the damage rows with healing and damage taken as a second line.</summary>
    internal bool _allCompactMode => _mode == MeterMode.AllCompact;

    /// <summary>Either All in One mode: the rows then carry healing and the damage taken from monsters.</summary>
    internal bool _allData => _allMode || _allCompactMode || _ownLook;


    internal bool _showDamageTaken;
    internal bool _showCombatPower;
    /// <summary>Avoided attacks and kill announcements from the source, kept beside the
    /// aggregator's damage events (they are not DamageEvents - see Combat/Sources). Cleared with
    /// the damage data; scoped to the shown window at refresh time like everything else.</summary>
    internal readonly List<AvoidEvent> _avoids = new();
    internal readonly List<KillEvent> _kills = new();


    // True while a past session is loaded into the grid instead of the live capture; the banner offers the way back.
    internal bool _historyMode;

    /// <summary>Viewed session: id in the live capture -> replay id (the other way round).</summary>
    internal Dictionary<int, int> _historyReplayIds = new();

    /// <summary>"Minimize to system tray" (OnMinimizeToTrayClicked) - null until the first time
    /// it's actually used, so a user who never touches this never costs a single Shell_NotifyIcon
    /// call.</summary>
    internal TrayIcon? _trayIcon;
    internal int _historyTickCounter;
    /// <summary>Set by the console test modes before they construct the window: nothing may open a dialog.</summary>
    internal static bool Headless { get; set; }

    // Where combat data comes from (see Combat/Sources/ICombatSource) - the Aion 2 packet source; its Entities directory is what RefreshRows/RefreshMobBossFilterItems resolve names
    // through for ids this window didn't assign itself. Null until Settings name an install folder.
    internal ICombatSource? _source;

    /// <summary>The real capture. It lives as long as the window: while a stored fight or session is on show, <see cref="_source"/> is a replay
    /// and this keeps polling, so the session recording never has a gap.</summary>
    internal ICombatSource? _liveSource;

    internal bool ViewingLive => ReferenceEquals(_source, _liveSource);

    /// <summary>Every stay in a map or instance since the meter started, recorded whatever the grid shows (see SessionRecorder).</summary>
    internal readonly SessionRecorder _sessions = new(zone => Aion2Zones.IsInstance(zone) ? SessionKind.Instance : SessionKind.Map);

    /// <summary>What the live grid follows: the stay the player is in (cleared at every map change), or everything together.</summary>
    internal enum SessionView { Current, All }

    internal SessionView _sessionView = SessionView.Current;

    /// <summary>The session on show in a replay (null for the live views and for a stored fight).</summary>
    internal int? _viewedSessionNumber;

    internal readonly SharedTimer _pollTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>Five minutes, per the user. GitHub's anonymous API allows 60 requests an hour per
    /// IP, so 12 is comfortably inside it even with a second client running alongside.</summary>
    internal readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromMinutes(5) };

    /// <summary>Asks aiondps.com every half hour for the newest announcement (a single number) to decide whether the "New" badge shows.</summary>
    internal readonly DispatcherTimer _announcementsTimer = new() { Interval = TimeSpan.FromMinutes(30) };



    public AppCore()
    {
        Stream = new StreamService(this);
        Uploads = new UploadCoordinator(this);
        SessionData = new SessionDataService(this);
        Overlays = new OverlayService(this);
        TrayUpdates = new TrayAndUpdateService(this);
        Hub = new HubController(this);
        Copying = new CopyService(this);
        TargetPicker = new TargetPickerService(this);
        MeterRows = new MeterRowsService(this);
        BuildTargetFilter();
        _sessions.Identify = IdentifyForSession;
        _sessions.IdentifyPlayer = SessionData.IdentifyPlayerForSession;
        _sessions.IdentifyBoss = id => BossOf(_liveSource?.Entities as Aion2EntityDirectory, id);
        _sessions.CountersSource = () => (_liveSource as Aion2PacketCombatSource)?.Counters();
        _sessions.BuildSource = SessionData.BuildSnapshotForSession;
        _sessions.SeenProfileSource = SessionData.SeenProfileForSession;
        _sessions.OwnIdSource = () => (_liveSource?.Entities as Aion2EntityDirectory)?.LocalPlayerId is >= 0 and int own ? own : null;
        _sessions.HpSource = MeterRows.HitPointsOfTarget;
        _sessions.Ended += SessionData.AutoSaveStay;

        // Captured now, before anything ever rebuilds MobBossFilter.Items, so
        // ApplyMobBossSearchFilter can keep re-inserting this exact instance rather than a plain
        // "All" it would have to build itself -- this one keeps the XAML {local:Loc Main.FilterAllTargets}
        // binding, which is only set up once, at parse time, on this specific object.
        _mobBossAllItem = (ComboBoxItem)MobBossFilter.Items[0]!;
        _mobBossAllContent = _mobBossAllItem.Content;
        // The XAML item's text is a localisation binding; a fresh item gets the same binding.
        _mobBossAllContentBinding = BindingOperations.GetBindingBase(_mobBossAllItem, ContentControl.ContentProperty);
        _mobBossAllTag = _mobBossAllItem.Tag;

        OwnRowView.ModesSaved += () => Dispatcher.BeginInvoke(new Action(() =>
        {
            RefreshCharacterSettings(MeterSettings.Load()); // the look and the modes as saved
            RefreshRows();
        }));

        // Per the user: the list must sort itself by damage, highest first, not just show rows in
        // whatever order they were first discovered in. IsLiveSorting (not just SortDescriptions
        // alone) is what keeps it re-sorted as damage keeps changing live -- plain
        // SortDescriptions only sorts once, at binding time; without live sorting the row order
        // would freeze after the initial snapshot and never reflect who's actually ahead now.
        var playersView = (ListCollectionView)CollectionViewSource.GetDefaultView(_rows);
        _playersView = playersView;
        playersView.SortDescriptions.Add(new SortDescription(nameof(PlayerRow.Damage), ListSortDirection.Descending));
        playersView.IsLiveSorting = true;
        playersView.LiveSortingProperties.Add(nameof(PlayerRow.Damage));

        _pollTimer.Tick += OnPollTimerTick;
        _pollTimer.Tick += (_, _) =>
        {
            CaptureLastInstance();
            SaveLastInstance(now: false);
        };

        // Startup check is announced (per the user: should behave exactly like clicking "Check for
        // updates" in the App menu, not stay silent) -- a launch is never mid-fight, so a message
        // box here costs nothing. The recurring five-minute timer stays silent (see RunUpdateCheck):
        // that one CAN land mid-boss, and a background timer popping a dialog over a fight is
        // exactly what announceResult=false was added to prevent. Fire-and-forget on purpose
        // either way -- an update check must never delay the window appearing.
        // Not in the headless test modes (aion2-ui-test, aion2-ui-live, aion2-upload-dryrun): they build
        // this window without showing it, and the announced check would put a message box on the
        // user's screen - from a build folder, where there is never an Update.exe.
        if (!Headless)
        {
            _updateTimer.Tick += (_, _) =>
            {
                _ = TrayUpdates.RunUpdateCheck(announceResult: false);
                _ = TrayUpdates.RefreshDataAsync();
            };
            _updateTimer.Start();
            // the PvP sounds of the Abyss (Stacy's fork's idea): a small ticker of its own, off in the headless test modes
            new PvpAlertTicker(() => _liveSource?.Entities as Aion2.Aion2EntityDirectory).Start();
            _announcementsTimer.Tick += (_, _) => { _ = TrayUpdates.RefreshAnnouncementsBadge(); _ = TrayUpdates.RefreshTwitchDropsBadge(); _ = TrayUpdates.RefreshSchedule(); };
            _announcementsTimer.Start();
            _ = TrayUpdates.RefreshAnnouncementsBadge();
            _ = TrayUpdates.RefreshTwitchDropsBadge();
            _ = TrayUpdates.RefreshSchedule();
            // The meter talks to GitHub only while "check for updates" is on in the settings.
            var startupSettings = MeterSettings.Load();
            if (startupSettings.CheckForUpdates)
            {
                // Queued on the dispatcher, not started right here: this runs in the constructor, before app.Run, where no UI synchronization context
                // exists yet, so the part of the check after the network call ran on a pool thread and failed on its first touch of the window
                // (a crash.log entry at every start and no check until the five-minute timer).
                // Silent when up to date or when GitHub cannot be reached; a new version is asked about (OfferInstallAsync) before anything is downloaded.
                Dispatcher.BeginInvoke(new Action(() => _ = TrayUpdates.RunUpdateCheck(announceResult: false, askBeforeInstall: true)), System.Windows.Threading.DispatcherPriority.Background);
                Dispatcher.BeginInvoke(new Action(() => _ = TrayUpdates.RefreshDataAsync()), System.Windows.Threading.DispatcherPriority.Background);
            }

            // Only the current version may upload (the server refuses an old one). A meter that uploads by itself asks the community server at
            // once, so an old client learns it now and not with its first fight; one that only uploads on a click learns it from that upload.
            UploadClient.ClientOutdated += required => Dispatcher.BeginInvoke(new Action(() => TrayUpdates.OnClientOutdated(required)));
            UploadClient.ClientAllowed += () => Dispatcher.BeginInvoke(new Action(TrayUpdates.OnClientAllowed));
            Uploads.StartOutboxTimer();
            ServerReach.Changed += since => Dispatcher.BeginInvoke(new Action(() => Uploads.OnServerReach(since)));
            if (startupSettings.AutoUploadProfile || startupSettings.AutoUploadBoss)
            {
                _ = UploadClient.CheckPolicyAsync(AppVersion.Text);
            }
        }

        if (!Headless)
        {
            // the answer to the privacy policy changes what is shown (restricted mode) - also from the settings window
            PrivacyConsent.Changed += () => Dispatcher.BeginInvoke(Overlays.ApplyPrivacyRestrictions);
        }

        var settings = MeterSettings.Load();

        // Until the wizard has been through (see below) nothing is uploaded: an install that updated from a
        // version with the uploads switched on starts from "all off" too, so no upload runs before its
        // owner has made the choice.
        if (!Headless && !settings.SetupCompleted)
        {
            settings.AutoUploadProfile = false;
            settings.AutoUploadBoss = false;
            settings.UploadOtherPlayersProfiles = false;
            settings.Save();
        }

        // Empty means "a fresh install, or a settings file older than this feature" -- leave
        // LocalizationManager on whatever it already auto-detected from the OS at construction
        // time (see its DetectSystemLanguage remarks) rather than forcing English.
        if (settings.Language.Length > 0)
        {
            LocalizationManager.Instance.Language = settings.Language;
        }

        // The mode last used (damage, heal, taken, all, all compact), see SetMode.
        if (Enum.TryParse(settings.LastMode, out MeterMode savedMode) && savedMode != MeterMode.Damage)
        {
            SetMode(savedMode, save: false);
        }
        else
        {
        }

        StartCapture(settings);
        SessionDataService.DeleteLegacyFightHistory();
        RefreshCharacterSettings(settings);
        if (!Headless)
        {
            _lastInstance.Load(_lastInstanceFile!, _showCombatPower);
            TrayUpdates.TryRestoreRestartSnapshot(TrayAndUpdateService.RestartSnapshotPath);
            Update.UpdateService.BeforeRestart = () => TrayUpdates.SaveRestartSnapshot();
        }

        // A fresh install, or a lost or broken settings file: the wizard asks for the language and the
        // upload options that are off by default (see WizardWindow). Never in the headless test modes.
        if (!Headless)
        {
            bool wizard = !settings.SetupCompleted;
            Started += () =>
            {
                // the questions are no children of a window: they stand in the middle of the screen
                Window? parent = null;
                string languageBefore = LocalizationManager.Instance.Language;
                if (wizard)
                {
                    var wizardWindow = new WizardWindow(settings, RecognisedCharacterName, () => _liveSource?.Entities as Aion2.Aion2EntityDirectory) { Owner = parent, WindowStartupLocation = parent is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner };
                    if (parent is null)
                    {
                        wizardWindow.ShowInTaskbar = true;
                    }

                    _firstStartWizardOpen = true;
                    wizardWindow.ShowDialog();
                    _firstStartWizardOpen = false;
                }
                else if (PrivacyConsent.NeedsAsking(MeterSettings.Load()))
                {
                    // an install from before the question existed, or a policy that changed since the player accepted it
                    PrivacyConsent.Ask(parent);
                }

                // the wizard may have chosen another language: the new interface is built with its texts, so it is built again
                if (LocalizationManager.Instance.Language != languageBefore)
                {
                    Hub.ReopenHub();
                }

                Overlays.ApplyPrivacyRestrictions();
                Hub.RestorePopOuts();
                WindowPlacement.AskIfNeeded(parent);
                AskForNpcapIfMissing();
            };
        }
    }

    // ---- the privacy answer: declined = restricted mode ------------------------------------------------
    // Per the user: when the privacy policy is declined nothing is uploaded and the meter keeps only the DPS list (damage mode only, no other mode buttons), the checklist, stat calculator,
    // attributes, loot, crafting calculator, schedule, design and network tools; Twitch drops, the announcements, the combat/assist/dummy/pet/world boss features are gone.








    /// <summary>
    /// (Re)starts the Aion 2 packet capture with the given settings (adapter, own character name) -
    /// called once at startup and again after Settings is saved.
    /// </summary>
    internal string? _captureAdapterInUse;

    internal void StartCapture(MeterSettings settings)
    {
        _captureAdapterInUse = settings.CaptureAdapterId;
        Aion2.Capture.DebugRecording.Enabled = !Headless && settings.RecordsNetworkTraffic; // a test run beside the program would record the same traffic a second time
        Aion2.Capture.LoginCapture.Enabled = !Headless && settings.SharesLogin;
        _pollTimer.Stop();
        Uploads.UploadKilledBossesNow(); // who is who is known only as long as the capture lives
        if (_historyMode)
        {
            // A new capture ends whatever replay is on show.
            _historyMode = false;
            _viewedSessionNumber = null;
            ClearDamageData();
        }

        if (!ReferenceEquals(_source, _liveSource))
        {
            _source?.Dispose();
        }

        _liveSource?.Dispose();
        _source = null;
        _liveSource = null;

        var source = new Aion2PacketCombatSource(Aion2Protocol.Load(), settings.CaptureAdapterId, null, Aion2CharacterStore.DefaultPath);
        ReplaceSource(source);
        _liveSource = source;
        // The upload entries appear once the own character is known (see RefreshUploadAvailability).
        if (source.Entities is Aion2EntityDirectory entities)
        {
            // The characters of the login's list stay known on this PC, also those of other servers (only the wizard reads them).
            entities.AccountCharactersNoted += characters => Aion2RememberedCharacters.Note(characters);
            // A map change announces the own character again under another combat id: one player, one row.
            entities.LocalIdChanged += (oldId, newId) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _sessions.MergeIds(oldId, newId);
                entities.Combat.MergeIds(oldId, newId);
                int merged = ViewingLive ? _aggregator.MergeIds(oldId, newId) : 0;
                if (ViewingLive && _selectedTargetId == oldId)
                {
                    _selectedTargetId = newId;
                }

                AutoUploadLog.Write($"own combat id changed {oldId} -> {newId}: {merged} event(s) merged into one row");
            }));
            // Any other player: the same name on the same server under a new combat id is the same player.
            entities.IdentityMoved += (oldId, newId) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _sessions.MergeIds(oldId, newId);
                entities.Combat.MergeIds(oldId, newId);
                if (ViewingLive)
                {
                    _aggregator.MergeIds(oldId, newId);
                    if (_selectedTargetId == oldId)
                    {
                        _selectedTargetId = newId;
                    }
                }
            }));
            entities.CharacterChanged += _ => Dispatcher.BeginInvoke(new Action(() =>
            {
                Uploads.RefreshUploadAvailability();
                Uploads.ScheduleOwnProfileUpload();
                Uploads.NoteOdyleChanged(); // the stock of a login belongs to the character the record names, which comes after the stock
            }));
            // A change of the own Pantheon goes online at once (a few seconds later, so several changes travel together).
            entities.PantheonChanged += () => Dispatcher.BeginInvoke(new Action(() => Uploads.ScheduleOwnProfileUpload(2)));
            // The action bars come with the login; they go online with the profile.
            entities.ActionBarsChanged += () => Dispatcher.BeginInvoke(new Action(() => Uploads.ScheduleOwnProfileUpload(2)));
            // A character window of another player was opened: it goes online by itself a few seconds later (see ScheduleInspectedUpload).
            entities.InspectedChanged += () => Dispatcher.BeginInvoke(new Action(Uploads.ScheduleInspectedUpload));
        }

        _pollTimer.Start();
    }











    internal void OnPollTimerTick(object? sender, EventArgs e)
    {
        // Everything beside the list runs guarded: an error there is noted in crash.log, and the hits of this second still reach the list. Unguarded, one failing step
        // ended the tick before the list got its hits, second after second - the list stood still while the boss bar and the cast bar went on.
        CrashLog.Guard("the protocol watch", MeterRows.UpdateProtocolBreak);
        CrashLog.Guard("the cube map", Overlays.PollCubeMap);
        // The own server shows up when the character is seen: the timetable is asked again for its region (once per region and session; the timer retries).
        if (Uploads.Aion2OwnServerId() is int ownServer && Aion2Servers.RegionCodeOf(ownServer) is { } ownRegion && ownRegion != _scheduleRegion)
        {
            _scheduleRegion = ownRegion;
            _ = TrayUpdates.RefreshSchedule();
        }

        // The live capture is polled whatever the grid shows, so the session recording goes on while a stored session is on view.
        CombatBatch liveBatch = _liveSource?.Poll(_paused) ?? CombatBatch.Empty;
        CrashLog.Guard("the session recording", () => SessionData.FeedSessions(liveBatch));
        CrashLog.Guard("the arena watch", () => Uploads.NoteArenaLeft(liveBatch));
        // A new stay began (map or instance change) while an older session or the all-sessions view is on show: the view follows
        // into the new stay, which the recorder has just opened. The grid is filled from the recorder, so this batch's hits are in it already.
        bool followed = liveBatch.ZoneChanges.Count > 0 && (_historyMode || _sessionView == SessionView.All);
        if (followed)
        {
            _sessionView = SessionView.Current;
            if (_historyMode)
            {
                SessionData.ExitHistoryMode();
            }
            else
            {
                SessionData.ShowLiveView(SessionView.Current);
            }
        }

        bool viewingLive = ViewingLive;
        CombatBatch batch = followed
            ? new CombatBatch(Array.Empty<DamageEvent>(), liveBatch.Avoids, liveBatch.Kills)
            : viewingLive ? liveBatch : _source?.Poll(_paused) ?? CombatBatch.Empty;
        if (_menuWatcher is not null && _liveSource is { } liveSource && liveBatch.Damage.Any(ev => !ev.IsHeal && liveSource.Entities.IsLocalPlayer(ev.SourceObjectId)))
        {
            _menuWatcher.NoteOwnHit(); // the control mode is learnt while the player fights
        }

        // Hits a summon dealt before its owner was known (the meter started mid-fight) go to the
        // owner once found, instead of staying on a "Player #id" row.
        if (_liveSource?.Entities is Aion2.Aion2EntityDirectory resolvedIn)
        {
            var resolved = resolvedIn.DrainResolvedOwners();
            foreach ((int summon, int owner) in resolved)
            {
                CrashLog.Guard("a summon's hits in the session", () => _sessions.Reattribute(summon, owner));
                if (viewingLive)
                {
                    _aggregator.Reattribute(summon, owner);
                }
            }

            // The batch just polled is only applied to the grid below, so it still holds hits of such a summon under its own id: the owner
            // was found within this very batch (the recorder, fed before, has been handed over above). One burn tick of a Fire Wall
            // once stayed behind as a "Player #id" row of 389.
            if (viewingLive && resolved.Count > 0 && batch.Damage.Count > 0)
            {
                var ownerOf = new Dictionary<int, int>();
                foreach ((int summon, int owner) in resolved)
                {
                    ownerOf[summon] = owner; // the same summon twice: the later owner wins, as in the recorder
                }

                batch = batch with
                {
                    Damage = batch.Damage.Select(ev => ownerOf.TryGetValue(ev.SourceObjectId, out int owner) ? ev with { SourceObjectId = owner } : ev).ToList(),
                };
            }
        }

        CrashLog.Guard("the boss watch", () => Uploads.WatchBosses(liveBatch));

        if (viewingLive && _sessionView == SessionView.Current && batch.ZoneChanges.Count > 0)
        {
            // A map change cuts the stay in two: what happened before it still belongs to the old view, which is then
            // cleared (the old stay lives on in the session list) before the rest comes in.
            IReadOnlyList<DamageEvent> damage = batch.Damage;
            int from = 0;
            foreach (ZoneChange zone in batch.ZoneChanges)
            {
                int to = from;
                while (to < damage.Count && damage[to].Timestamp < zone.Timestamp)
                {
                    to++;
                }

                MeterRows.ApplyBatch(new CombatBatch(damage.Skip(from).Take(to - from).ToList(), Array.Empty<AvoidEvent>(), Array.Empty<KillEvent>()));
                ClearDamageData();
                from = to;
            }

            if (_sessions.Current is { Away.Ticks: > 0 })
            {
                // Back on a map after an instance run: the recorder picked the earlier stay up again, so its totals come back on show
                // (it already holds this batch's hits after the change).
                SessionData.ShowLiveView(SessionView.Current);
                MeterRows.ApplyBatch(new CombatBatch(Array.Empty<DamageEvent>(), batch.Avoids, batch.Kills));
            }
            else
            {
                MeterRows.ApplyBatch(new CombatBatch(damage.Skip(from).ToList(), batch.Avoids, batch.Kills));
            }
        }
        else
        {
            MeterRows.ApplyBatch(batch);
        }


        // The timetable overlay always sits above the meter: raised right after it, in the same tick.
        _timetable?.RaiseToFront();
        _hotkeyOverlay?.RaiseToFront();
        _designerEntry?.RaiseToFront();
        _worldBoss?.RaiseToFront();
        _assist?.RaiseToFront();
        _loot?.RaiseToFront();
        _craft?.RaiseToFront();
        _combat?.RaiseToFront();
        _network?.RaiseToFront();
        _dummy?.RaiseToFront();
        _petFarm?.RaiseToFront();
        _petMapController?.RaiseToFront();
        OverlayDesigner.RaiseChrome(); // the designer's own windows stay above the overlays

        TargetPicker.FollowBossAutomatically();

        // Every five seconds is plenty: a fight only counts as finished 120 s after its last hit.
        if (++_historyTickCounter >= 5)
        {
            _historyTickCounter = 0;
            _sessions.RefreshNames();
        }
    }








    /// <summary>The catalog boss behind a monster id (NPC id and the level of its spawn frame, 0 when none came); what the personal best fights are made of.</summary>
    internal static (int Npc, int Level)? BossOf(Aion2EntityDirectory? directory, int id) =>
        directory?.BossNpcIdOf(id) is int npc ? (npc, directory.NpcLevelOf(id) ?? 0) : null;

    /// <summary>The name and class the live capture knows for an object id right now.</summary>
    internal (string? Name, string? Class) IdentifyForSession(int id)
    {
        if (_liveSource?.Entities is not Aion2EntityDirectory directory)
        {
            return (null, null);
        }

        return (directory.NameFor(id) ?? directory.MonsterNameFor(id), directory.ClassOf(id));
    }











    /// <summary>The compact overlay's Group/Corps scope is on. Not in the 10 against 10 arena: all twenty players are shown there, both teams.</summary>



































    /// <summary>
    /// Rebuilds MobBossFilter's VISIBLE Items from <see cref="_mobBossEntries"/>, keeping only
    /// names that CONTAIN the search box's current text - substring, case-insensitive ("like
    /// '%word%'", per the user, not WPF's own built-in type-ahead, which only matches from the
    /// start). "All" is always shown regardless of the search text - it isn't a target name to
    /// search for at all. Re-selects whichever target was selected before the rebuild, if it
    /// survived the filter: every rebuild creates new ComboBoxItem instances, so without this the
    /// selection (and _selectedTargetId with it) would reset on every keystroke.
    /// </summary>
    /// <summary>One dropdown entry's Tag - null WindowStart/End means "this target's whole
    /// history", a real pair means one specific numbered run (see MobBossTagsFor).</summary>
    internal readonly record struct MobBossTag(int TargetId, DateTime? WindowStart, DateTime? WindowEnd);

    /// <summary>Gap between hits, in seconds, past which two hits on the same target count as
    /// separate runs rather than one continuous fight - same default the CLI's headless clustered
    /// upload already uses (see Program.cs), reused here so the dropdown's own split agrees with
    /// what "AionDPS upload" would produce for the same session.</summary>
    internal const double RunClusterGapSeconds = 120;

    /// <summary>
    /// One or more (Tag, DisplayName, Damage) rows for a single Mob/Boss entry - per the user, a
    /// boss farmed repeatedly in one session (their example: Raksang Boilheart, five kills in a
    /// row) must appear as "Name #1".."Name #N" so each run stays individually selectable
    /// afterward, not just as one entry that silently combines every kill's numbers together. A
    /// target hit only once (the common case) still gets exactly one row, unnumbered and with a
    /// null window - identical to this method's pre-existing behavior for that case.
    /// </summary>
    internal IEnumerable<(MobBossTag Tag, string Name, long Damage)> MobBossRowsFor(int targetId, string name)
    {
        var hits = _aggregator.Events
            .Where(ev => !ev.IsHeal && ev.TargetObjectId == targetId)
            .OrderBy(ev => ev.Timestamp)
            .ToList();
        if (hits.Count == 0)
        {
            yield return (new MobBossTag(targetId, null, null), name, 0);
            yield break;
        }

        // A wipe and retry keeps the boss's entity id and can come within the gap below, so the
        // moments the server put the boss back to full health cut the hits as well. A run that
        // ended in such a reset is a wipe and carries a skull.
        IReadOnlyList<DateTime> resets = (_source?.Entities as Aion2.Aion2EntityDirectory)?.HitPoints.ResetsOf(targetId)
            ?? Array.Empty<DateTime>();
        var clusters = new List<List<DamageEvent>>();
        var wiped = new List<bool>();
        foreach (DamageEvent hit in hits)
        {
            if (clusters.Count > 0)
            {
                DateTime previous = clusters[^1][^1].Timestamp;
                bool reset = resets.Any(at => at > previous && at <= hit.Timestamp);
                if (reset || (hit.Timestamp - previous).TotalSeconds > RunClusterGapSeconds)
                {
                    wiped[^1] = reset;
                    clusters.Add(new List<DamageEvent> { hit });
                    wiped.Add(false);
                    continue;
                }

                clusters[^1].Add(hit);
            }
            else
            {
                clusters.Add(new List<DamageEvent> { hit });
                wiped.Add(false);
            }
        }

        // The last run is a wipe too when the boss went back to full health after its final hit,
        // even if nobody pulled it again.
        DateTime lastHit = clusters[^1][^1].Timestamp;
        wiped[^1] = resets.Any(at => at > lastHit);

        if (clusters.Count == 1 && !wiped[0])
        {
            yield return (new MobBossTag(targetId, null, null), name, clusters[0].Sum(e => e.Amount));
            yield break;
        }

        for (int i = 0; i < clusters.Count; i++)
        {
            List<DamageEvent> cluster = clusters[i];
            // the run that is still going (the last one, no reset after it) has an open end: its window grows with the fight and its entry stays
            // the same one while the list is rebuilt
            DateTime windowEnd = i == clusters.Count - 1 && !wiped[i] ? DateTime.MaxValue : cluster[^1].Timestamp;
            var tag = new MobBossTag(targetId, cluster[0].Timestamp, windowEnd);
            yield return (tag, $"{name} #{i + 1}{(wiped[i] ? " \U0001F480" : "")}", cluster.Sum(e => e.Amount));
        }
    }








    // ---- the stream overlay (OBS browser source) ------------------------------------------------------------





    // ---- the replay map ----------------------------------------------------------------------------------------





























    /// <summary>
    /// The Aion 2 server the uploader plays on, from the game itself: the own character's record
    /// carries a server id (see <see cref="Aion2Servers"/>), which is a stable identity - unlike the
    /// game server's IP, which changed between two sessions of the same character. Null until the
    /// game has sent the record (log in or change map with the meter running).
    /// </summary>
    internal (string Fingerprint, string? DisplayName)? ResolveServerIdentity() =>
        Uploads.Aion2ServerName() is string name ? ("aion2:" + UploadCoordinator.ServerSlug(name), name) : null;









    /// <summary>For each boss target, the time of the last hit it took that already went online by
    /// the hotkey - so the next press sends only what is new (see <see cref="PendingBossTargets"/>).</summary>
    internal readonly Dictionary<int, DateTime> _bossUploadedUntil = new();




    // ---- the own Aion 2 profile goes online by itself -------------------------------------------
    // Per the user: the player must be findable on the site as a profile, without any boss fight and
    // without a click. The game sends the character record (equipment, skills, Daevanion) at login and
    // at map changes, in a burst; once it has been quiet for a few seconds the own profile is uploaded -
    // only the own one (other players' profiles still go with a boss upload or the manual upload), and
    // only when it differs from what was last sent this session.



    // ---- the login of a legion member (opt-in, hidden for everybody else) ------------------------
    // Members of Akatsuki on Kaisinel get a switch in Settings > General. With it on, the whole login traffic of the character (what the game server
    // sent while it logged in) goes once per login to the community server, which keeps it for a short time to find what ties the characters of one
    // player together. The switch is hidden, the capture is not even started and nothing is sent for anybody else - the server checks the legion again.




    // ---- a boss fight goes online by itself (opt-in) --------------------------------------------
    // A boss that died is uploaded a few seconds later, so the last hits and the kill frame have all
    // arrived. Same payload as the Upload button; the server merges what the group's members send.


















    // ---- the character windows of other players go online by themselves ---------------------------
    // Per the user: a player whose character window was opened (an arena opponent, someone met on the road) is meant to be found on the site, and
    // having to remember a manual upload before the next restart lost him (one such player was lost with the crash that followed). Only with the
    // settings "profiles of other players" and "upload my profile" both on; every window goes once. One the community server would turn away
    // (no faction or server known yet) waits and is tried again with the next window or the next character record.

    // ---- the players met in an arena go online by themselves once the fight is over -------------------
    // Per the user: the opponents of an arena fight are meant to be on the site (and NC's page fills their profile there), without a manual upload.
    // The 10 against 10 arena sends only name, class, faction, server and legion (see NameOnlyProfile). Same settings as the looked-at windows.

    internal int _lastZoneSeen;


















    // ---- the session survives a restart of the client ---------------------------------------------
    // Per the user: on a restart (the update's "restart now", or App > Restart client) the running session
    // is written to a temp file and read back on the next start. Unlike a saved session file this goes into
    // the LIVE meter (the capture keeps running), and it carries what the directory had learned, since the
    // game does not announce players again who are already in view.







    internal const int RecentSessionsShown = 5;











    internal void OnCopyAllClicked(object sender, RoutedEventArgs e) => CopyRowsToClipboard();

    /// <summary>
    /// The Damage view's "Table" payload: a fixed-width table in a code fence, ready to paste into
    /// Discord. Was tab-separated, which Discord collapses into an unreadable run of text -- per
    /// the user, this needs to arrive as an aligned ASCII table.
    /// </summary>
    internal void CopyRowsToClipboard() => Copying.CopyTextToClipboardIfAny(Copying.DamageTable(_rows), LocalizationManager.Instance["Copy.NoDamage"]);












    // aiontools.com's U+E000-U+E06F in-game chat icons (see memopad_icons.png, sent to the user
    // for reference) -- these three positions were picked by the user directly from that image
    // ("Orange: Reihe 2 - letztes Bild", "Gold: Reihe 3 Bild 2", "Lila: Reihe 3 Bild 7"). The
    // reference image wraps a single flat sequence starting right after the visible title text
    // (5 icons trail the title on its own line before the first full 20-icon row begins) purely
    // because of the container's width, not real row breaks -- pixel-row-isolated and counted
    // directly against the decoded PNG (not eyeballed at native resolution) to convert "row/
    // position" into an absolute index, then into a codepoint: title-line icons are index 0-4,
    // "Reihe 1" 5-24, "Reihe 2" 25-44, "Reihe 3" 45-64 (all rows measured 20 icons wide). Cross-
    // checked against color: the computed position for "Orange" rendered as a rust-orange sphere,
    // "Gold" as a gold sphere, "Lila" as a purple ring -- matching the user's own color naming,
    // not just the position count alone.

    // Aion's own chat glyphs for the four item-quality tiers, taken from characters the user
    // pasted straight out of the client. Written as escapes rather than literal characters on
    // purpose: they live in the Unicode Private Use Area, so they are invisible in every editor
    // and diff outside the game, and a literal would be silently lost or mangled by anything that
    // strips PUA -- which is exactly what happened trying to send them through chat.
    //
    // Two of these were WRONG until now, and invisibly so: gold was U+E02E and epic U+E02C, which
    // are some other glyph entirely, so every loot summary posted to the group showed the wrong
    // symbols. Only mythic was right. Verified against the client's own output, tier by tier.
    internal const string LegendIcon = "\ue036";   // blue
    internal const string UniqueIcon = "\ue038";   // gold
    internal const string EpicIcon = "\ue03e";     // orange
    internal const string MythicIcon = "\ue033";   // purple

    internal const int MaxIconsPerColor = 30;



    /// <summary>Ends the program's work: the interface closes without asking, the pop-out windows come back at the next start, everything running is stopped and saved.
    /// The players around are kept in <paramref name="playersFile"/> for the next start (null in the runs without windows: nothing is kept).</summary>
    internal void Stop(string? playersFile = null)
    {
        if (playersFile is not null)
        {
            TrayUpdates.SavePlayersOnExit(playersFile);
        }

        CaptureLastInstance();
        SaveLastInstance(now: true);
        Uploads.UploadKilledBossesNow();
        var networkLogUpload = Uploads.StartNetworkLogOnExit(); // in the background from now on; the windows go away at once, the last lines wait at the end
        _hubForceClose = true; // the program ends: the interface closes without asking
        PopOutWindow.Exiting = true; // the pop-out windows close with the meter: they are to come back at the next start
        _pollTimer.Stop();
        _updateTimer.Stop();
        if (!ReferenceEquals(_source, _liveSource))
        {
            _source?.Dispose();
        }

        _liveSource?.Dispose();
        _hotkeys?.Dispose();
        _gateTimer.Stop();
        _timetable?.Close();
        _widgetOverlays?.Dispose();
        _hotkeyOverlay?.Close();
        _designerEntry?.Close();
        _worldBoss?.Dispose();
        _assist?.Dispose();
        _loot?.Dispose();
        _craft?.Dispose();
        Aion2Loot.Flush();
        _combat?.Dispose();
        _menuWatcher?.Dispose();
        _introWatcher?.Dispose();
        _streamTimer.Stop();
        _streamServer?.Dispose();
        _network?.Dispose();
        _dummy?.Dispose();
        Aion2FieldBosses.Flush();
        Aion2Tickets.Flush(force: true);
        _timetableReminder?.Dispose();
        _petFarmController?.Dispose();
        _petFarm?.Close();
        _petMapController?.Dispose();
        _trayIcon?.Dispose();
        _sink?.Dispose();
        if (networkLogUpload is not null)
        {
            SingleInstance.Release(); // a new start while this one finishes the upload is a normal start
        }

        Uploads.FinishNetworkLogOnExit(networkLogUpload, TimeSpan.FromMinutes(5)); // everything is closed: the process only stays until the upload is through
        _shutdownGuard?.Dispose();
    }

    /// <summary>
    /// Rebuilds the grid from scratch against the current Mob/Boss filter rather than patching
    /// existing rows in place: with a target filter active, a source's presence in the grid
    /// itself depends on the filter (no damage to the selected target -> no row at all), so an
    /// incremental update would need to track and prune rows on every filter change anyway. Small
    /// event counts (a live meter's player list, not a bulk dataset) make the O(n) rescan cheap
    /// enough not to bother.
    /// </summary>
    internal void RefreshRows()
    {
        try
        {
            FillRows();
            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CrashLog.Skipped("the damage list, built anew", ex);
        }

        // What broke it is still there with the next hit, so the list would stand still for good: the rows and the running totals start over from the recorded hits, first with the
        // chosen target, then without one.
        try
        {
            ForgetRows();
            FillRows();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CrashLog.Skipped("the damage list, shown without the chosen target", ex);
            ForgetRows();
            _selectedTargetId = null;
            _selectedRunWindowStart = null;
            _selectedRunWindowEnd = null;
            CrashLog.Guard("the damage list", FillRows);
        }
    }

    /// <summary>The rows being filled are not the ones on show (see <see cref="WithRowsOf"/>): nothing the player sees may be touched.</summary>
    internal bool OffScreen { get; private set; }

    /// <summary>Fills a list of its own with the damage on one target and hands it to <paramref name="work"/>, for the uploads. It reads the recording of the stay in which the target was hit
    /// last, so it does not matter what the player has on show: an emptied list, the next map, an earlier stay (a Mutated Ulgorn was lost that way, 2026-12-28). The list on show, its header,
    /// the chosen target and the mode are not touched, not even for a moment: the player may be in the middle of the next fight.</summary>
    internal T WithRowsOf<T>(int targetId, Func<T> work)
    {
        var shown = (_rows, _rowsByObjectId, _playersView, _mode, _selectedTargetId, _selectedRunWindowStart, _selectedRunWindowEnd, OffScreen);
        var view = (_aggregator, _source, _historyMode, ForceFullRefresh);
        try
        {
            // read through once: the running totals (DamageIndex) belong to the list on show
            (_aggregator, _source, _historyMode, ForceFullRefresh) = (_sessions.LastFightWith(targetId)?.Data ?? new LiveAggregator(), _liveSource ?? _source, false, true);
            (_rows, _rowsByObjectId, _playersView, _mode) = (new(), new(), null, MeterMode.Damage);
            (_selectedTargetId, _selectedRunWindowStart, _selectedRunWindowEnd, OffScreen) = (targetId, null, null, true);
            RefreshRows();
            return work();
        }
        finally
        {
            (_rows, _rowsByObjectId, _playersView, _mode, _selectedTargetId, _selectedRunWindowStart, _selectedRunWindowEnd, OffScreen) = shown;
            (_aggregator, _source, _historyMode, ForceFullRefresh) = view;
        }
    }

    private void ForgetRows()
    {
        _rows.Clear();
        _rowsByObjectId.Clear();
        _index.StartOver();
    }

    /// <summary>The hits of strangers on a training dummy are counted (see <see cref="MeterSettings.ShowDummyStrangers"/>).</summary>
    internal bool _showDummyStrangers;

    private (bool Hides, int Self) _dummyRule;

    /// <summary>Which hits the live list leaves out: those of players outside the own group on a training dummy. Null: none (switched on, a stored fight on view, or the own character is
    /// not known yet, so nobody can be told from it). They stay recorded; the switch brings them back at once.</summary>
    private Func<DamageEvent, bool>? StrangersAtDummy()
    {
        var directory = _source?.Entities as Aion2.Aion2EntityDirectory;
        int self = directory?.LocalPlayerId ?? -1;
        bool hides = !_showDummyStrangers && !_historyMode && self >= 0;
        bool Known(int id) => id == self || (directory!.NameFor(id) is { } name && (_groupNames.Contains(name) || name == directory.LocalCharacter?.Name));
        if (_dummyRule != (hides, self) || (hides && _index.LeftOut.Any(Known)))
        {
            _dummyRule = (hides, self);
            _index.StartOver(); // the switch was moved, or somebody left out turned out to be in the group
        }

        return hides ? hit => directory!.IsTrainingDummy(hit.TargetObjectId) && !Known(hit.SourceObjectId) : null;
    }

    private void FillRows()
    {
        if (_source?.Entities is Aion2.Aion2EntityDirectory rosterDirectory)
        {
            foreach (string member in rosterDirectory.PartyNames)
            {
                _groupNames.Add(member);
            }
        }

        Func<DamageEvent, bool>? leaveOut = StrangersAtDummy();

        // The index takes in what is new in every view (a few events a second): the target list and the heals are read from it
        // everywhere, and the views that ask nothing of a picked target or the scope take their damage side from it too.
        if (!ForceFullRefresh)
        {
            _index.Update(_aggregator, leaveOut);
        }

        // The index answers the damage side of every view that asks nothing of a picked target or of the compact overlay's Group/Corps
        // scope: Damage, PvP, Heal, Taken and All in One. The views of one target's fight and the scoped ones still rescan (a boss
        // fight's list follows rules that look at the whole stretch of events, and the scope at who fought what).
        bool damageIndexed = !ForceFullRefresh && _selectedTargetId is null;

        if (!OffScreen)
        {
            TargetPicker.RefreshMobBossFilterItems(!ForceFullRefresh);
        }


        // !IsHeal here is the fix for a real bug found by terminal_windows against a real
        // heal-bearing session: without it, a pure healer ("Potion" -- a heal-effect name, not a
        // player) showed up as a damage source with a nonsensical "dmg (n/a DPS)" row, because
        // TargetIDps/AllDpsWallClock already filter heals out for the rate but nothing filtered
        // this event set for the totals or the row list itself. Same underlying issue as
        // LiveAggregator.Summarize -- see its remarks.
        var damageOnly = _aggregator.Events.Where(ev => !ev.IsHeal && leaveOut?.Invoke(ev) != true);

        // A specific numbered run (both _selectedRunWindow* set - see MobBossTag's own remarks) narrows a picked target's hits
        // to that one run's own time span, not the target's whole history.
        List<DamageEvent> filtered = damageIndexed ? new List<DamageEvent>()
            : _selectedTargetId is int targetId
                ? MeterRows.ShownFightHits(damageOnly, targetId)
                // The own-fight restriction belongs with the compact overlay's Group / Corps view; everywhere else the
                // players around one count too, whatever they are fighting.
                : damageOnly.ToList();

        // A pure healer never hit the selected target, so `filtered` holds none of their events, yet
        // they belong in the list (and in an upload's roster). Heals inside the shown window by
        // players the meter has identified add them; bounded to that window so someone who healed
        // an hour ago elsewhere does not come back at a permanent 0.
        long shownCount = damageIndexed ? _index.DamageCount : filtered.Count;
        (DateTime, DateTime)? filteredSpan = shownCount == 0 ? null
            : damageIndexed ? (_index.DamageFirst, _index.DamageLast)
            : (filtered.Min(ev => ev.Timestamp), filtered.Max(ev => ev.Timestamp));
        (int, DateTime, DateTime)? shownSummary = damageIndexed && filteredSpan is (DateTime summaryFrom, DateTime summaryTo)
            ? ((int)Math.Min(shownCount, int.MaxValue), summaryFrom, summaryTo)
            : null;

        if (_healMode)
        {
            MeterRows.RefreshHealRows(filteredSpan);
            MeterRows.RankRows();
            MeterRows.UpdateHpCheck(MeterRows.OnSelectedTarget(filtered));
            MeterRows.UpdateCompactOverlay(filtered, shownSummary);
            return;
        }

        if (_takenMode)
        {
            MeterRows.RefreshTakenRows(filteredSpan);
            MeterRows.RankRows();
            MeterRows.UpdateHpCheck(MeterRows.OnSelectedTarget(filtered));
            MeterRows.UpdateCompactOverlay(filtered, shownSummary);
            return;
        }

        var healSourceIds = filteredSpan is (DateTime spanStart, DateTime spanEnd)
            ? (damageIndexed ? _index.Heals : _aggregator.Events)
                .Where(ev => ev.IsHeal && ev.Timestamp >= spanStart && ev.Timestamp <= spanEnd && MeterRows.IsPlayerName(ev.SourceObjectId))
                .Select(ev => ev.SourceObjectId)
            : Enumerable.Empty<int>();

        // All in One: healing done and damage taken from monsters per player, over the same span as the
        // Heal and Taken modes use, so the three columns agree with those modes' totals.
        Dictionary<int, long> healingById = _allData
            ? MeterRows.HealsInSpan(filteredSpan).GroupBy(ev => ev.SourceObjectId).ToDictionary(g => g.Key, g => g.Sum(ev => ev.Amount))
            : new Dictionary<int, long>();
        Dictionary<int, long> hostileTakenById = _allData
            ? MeterRows.HostileHitsTaken(filteredSpan).GroupBy(ev => ev.TargetObjectId).ToDictionary(g => g.Key, g => g.Sum(ev => ev.Amount))
            : new Dictionary<int, long>();

        // All in One: what the group shields absorbed from monsters, beside the damage taken (blue part of it).
        Dictionary<int, long> absorbedById = _allData
            ? _aggregator.Shields
                .Where(ev => ShieldSkills.IsAbsorb(ev) && MeterRows.IsPlayerName(ev.TargetObjectId) && !MeterRows.IsPlayerName(ev.SourceObjectId)
                    && (filteredSpan is not (DateTime from, DateTime to) || (ev.Timestamp >= from && ev.Timestamp <= to)))
                .GroupBy(ev => ev.TargetObjectId).ToDictionary(g => g.Key, g => g.Sum(ev => ev.Amount))
            : new Dictionary<int, long>();

        var sourceIds = (damageIndexed ? _index.BySource.Keys : filtered.Select(ev => ev.SourceObjectId).Distinct())
            .Union(healSourceIds)
            .Union(hostileTakenById.Keys)
            .Union(MeterRows.ArenaRosterIds())
            .Where(MeterRows.IsPlayerName)
            .ToList();

        // Whoever only hit the dummy is no row at all, also when he healed himself there.
        if (leaveOut is not null)
        {
            HashSet<int> leftOut = damageIndexed ? _index.LeftOut : _aggregator.Events.Where(ev => !ev.IsHeal && leaveOut(ev)).Select(ev => ev.SourceObjectId).ToHashSet();
            if (leftOut.Count > 0)
            {
                HashSet<int> counted = damageIndexed ? _index.BySource.Keys.ToHashSet() : filtered.Select(ev => ev.SourceObjectId).ToHashSet();
                sourceIds.RemoveAll(id => leftOut.Contains(id) && !counted.Contains(id));
            }
        }

        // Damage RECEIVED per row (PlayerRow.DamageTaken): everything that hit them inside the
        // shown window - from the selected target only when one is picked, so the figure answers
        // "how much did this boss put on whom", the same scope BuildEncounterUpload's damageTaken
        // uses for the website's distribution chart.
        IEnumerable<DamageEvent> takenWindow = damageIndexed ? Enumerable.Empty<DamageEvent>()
            : filteredSpan is (DateTime takenStart, DateTime takenEnd)
                ? damageOnly.Where(ev => ev.Timestamp >= takenStart && ev.Timestamp <= takenEnd)
                : Enumerable.Empty<DamageEvent>();
        Dictionary<int, long> damageTakenById = takenWindow
            .Where(ev => _selectedTargetId is not int selectedAttacker || ev.SourceObjectId == selectedAttacker)
            .GroupBy(ev => ev.TargetObjectId)
            .ToDictionary(g => g.Key, g => g.Sum(ev => ev.Amount));
        long TakenOf(int id) => !damageIndexed ? damageTakenById.GetValueOrDefault(id)
            : filteredSpan is not (DateTime from, DateTime to) ? 0
            : _index.TakenByTarget.GetValueOrDefault(id);

        // A passer-by the meter knows by no name, with one single hit seen, is no row: in the open world every stranger
        // fighting within sight would add a "Player #id" line. The own character and the group stay whatever they did.
        if (_source?.Entities is Aion2.Aion2EntityDirectory strangerDir && !_historyMode)
        {
            Dictionary<int, int> hitsBySource = damageIndexed
                ? _index.BySource.ToDictionary(kv => kv.Key, kv => kv.Value.Hits)
                : filtered.GroupBy(ev => ev.SourceObjectId).ToDictionary(g => g.Key, g => g.Count());
            sourceIds = sourceIds.Where(id => id == strangerDir.LocalPlayerId
                || hitsBySource.GetValueOrDefault(id) > 1
                || strangerDir.NameFor(id) is not string stranger
                || strangerDir.IsChallenger(id)
                || !stranger.StartsWith("Player #", StringComparison.Ordinal)).ToList();
        }

        foreach (int staleId in _rowsByObjectId.Keys.Except(sourceIds).ToList())
        {
            _rows.Remove(_rowsByObjectId[staleId]);
            _rowsByObjectId.Remove(staleId);
        }

        // One pass over the events instead of one per player: in a raid (24 players, hundreds of thousands of
        // hits) the per-player rescans, one of them sorting, froze the meter once a second.
        Dictionary<int, long> damageById = new();
        Dictionary<int, long> estimatedById = new();
        foreach (DamageEvent hit in filtered)
        {
            damageById[hit.SourceObjectId] = damageById.GetValueOrDefault(hit.SourceObjectId) + hit.Amount;
            if (hit.Estimated)
            {
                estimatedById[hit.SourceObjectId] = estimatedById.GetValueOrDefault(hit.SourceObjectId) + hit.Amount;
            }
        }

        Dictionary<int, List<DamageEvent>>? allBySource = null;
        if (!damageIndexed && _selectedTargetId is null)
        {
            allBySource = new();
            foreach (DamageEvent hit in _aggregator.Events.Where(ev => ev.IsHeal || leaveOut?.Invoke(ev) != true))
            {
                if (!allBySource.TryGetValue(hit.SourceObjectId, out var list))
                {
                    allBySource[hit.SourceObjectId] = list = new List<DamageEvent>();
                }

                list.Add(hit);
            }
        }

                // A picked target's DPS is each source's damage over the time of the hits on that target - one span for all rows, so it is
        // worked out once here and not by a pass over all the hits for every row.
        double targetSeconds = _selectedTargetId is int spanTarget && !damageIndexed ? BossFight.SecondsOnTarget(filtered, spanTarget) : 0;

        var deathCounts = MeterRows.DeathCounts(filteredSpan);
        ActivityMeter activity = damageIndexed ? _index.Activity : MeterRows.ActivityOf(filteredSpan, filtered);

        // Rows are added before the values are set: the sorted view cannot be held back while the list itself changes.
        foreach (int sourceId in sourceIds)
        {
            if (!_rowsByObjectId.ContainsKey(sourceId))
            {
                var added = new PlayerRow(sourceId);
                _rowsByObjectId[sourceId] = added;
                _rows.Add(added);
            }
        }

        // Every row's damage changes in one go; with live sorting on, each change moved the row on its own (2000 rows
        // meant 2000 moves in a list of 2000, every second). Held back, the list is sorted once, when this block ends.
        using (_playersView?.DeferRefresh())
        foreach (int sourceId in sourceIds)
        {
            PlayerRow row = _rowsByObjectId[sourceId];

            // Applied every refresh, not just at creation: an active-character switch detected by
            // UpdateActiveCharacterFromSkill (or a newly detected class from UpdateOtherPlayerClass)
            // must update an already-existing row immediately, not just rows created after the fact.
            MeterRows.ApplyIdentity(row, sourceId);

            row.Damage = damageIndexed ? _index.BySource.GetValueOrDefault(sourceId)?.Sum ?? 0 : damageById.GetValueOrDefault(sourceId);
            row.IsEstimated = damageIndexed
                ? _index.BySource.GetValueOrDefault(sourceId) is { } indexed && indexed.EstimatedSum * 2 > indexed.Sum
                : estimatedById.GetValueOrDefault(sourceId) * 2 > row.Damage;
            // PVP mode's rate must come from the SAME PVP-only event set row.Damage above was
            // just summed from, not the unfiltered full history - same reasoning as the
            // Mob/Boss-filtered iDPS case below (see BuildEncounterUpload's own remarks on the
            // totalDamage/idps-must-share-one-source-of-truth bug this pattern once caused).
            // `filtered`, not `_aggregator.Events`, in the targeted branch too: a specific
            // numbered run's iDPS must come from that same run's own window, the same
            // one-source-of-truth reasoning the PVP branch above already follows (see
            // BuildEncounterUpload's own remarks on the totalDamage/idps bug this once caused).
            row.Dps = damageIndexed ? _index.BySource.GetValueOrDefault(sourceId)?.Rate
                : _selectedTargetId is not null
                    ? (targetSeconds > 0 ? damageById.GetValueOrDefault(sourceId) / targetSeconds : null)
                    : DpsCalculator.AllDpsWallClock(allBySource!.GetValueOrDefault(sourceId) ?? new List<DamageEvent>(), sourceId);
            row.AllMode = _allMode;
            row.AllCompact = _allCompactMode;
            row.Healing = healingById.GetValueOrDefault(sourceId);
            row.Absorbed = absorbedById.GetValueOrDefault(sourceId);
            row.DamageTaken = _allData ? hostileTakenById.GetValueOrDefault(sourceId) : TakenOf(sourceId);
            row.Deaths = deathCounts.GetValueOrDefault(sourceId);
            row.ActivePercent = activity.ActivePercentOf(sourceId);
            row.ShowShareBar = _showShareBars;
            row.ShowDamageTaken = _showDamageTaken;

            row.Faction = (_source?.Entities as Aion2.Aion2EntityDirectory)?.FactionOf(sourceId) ?? "";
        }

                // Rank and share are relative to what is on screen, so they are settled once every row's
        // damage for this refresh is known - and by damage, not by the grid's current sort order.
        MeterRows.RankRows();
        MeterRows.UpdateHpCheck(MeterRows.OnSelectedTarget(filtered));
        MeterRows.UpdateCompactOverlay(filtered, shownSummary);
    }

    /// <summary>The region the timetable was last asked for (only once the own server is known).</summary>
    internal string? _scheduleRegion;

    internal void ClearDamageData()
    {
        CaptureLastInstance(); // what was fought stays in the right list of the live meter page
        _lastCapturedEvents = -1;
        _aggregator.Clear();
        _groupNames.Clear();
        _avoids.Clear();
        _kills.Clear();
        _rows.Clear();
        _rowsByObjectId.Clear();
        _targetNames.Clear();
        _playerIdentities.Clear();
        _selectedTargetId = null;
        _selectedRunWindowStart = null;
        _selectedRunWindowEnd = null;

        _mobBossEntries.Clear();
        _bossUploadedUntil.Clear();
        TargetPicker.ApplyMobBossSearchFilter();
        Uploads.RefreshUploadAvailability();
    }

    internal bool _gameLogOn;

    internal SourceState _sourceState = SourceState.Idle;

    internal long _hubFrames;

    internal DateTime _hubFramesAt = DateTime.MinValue;

    internal bool _hubIsMain;

    internal bool _hubForceClose;

    internal bool _firstStartWizardOpen;

    internal WidgetOverlayController? _widgetOverlays;

    internal bool _autoBossView;

    /// <summary>How long the dead boss stays on screen before the table shows everything again (setting, default 10 s).</summary>
    internal TimeSpan _autoBossAfterDeath = TimeSpan.FromSeconds(10);

    /// <summary>Starts the parts that need Windows' messages (tray symbol, global hotkeys) and the background parts; called once when the program has started.</summary>
    internal void Start()
    {
        _sink = new MessageSink();
        _shutdownGuard = new ShutdownGuard(Uploads.BeginNetworkLogOnShutdown);
        TrayUpdates.CreateTrayIcon();
        _hotkeys = new GlobalHotkeys(_sink);
        _hotkeys.Pressed += action => Dispatcher.Invoke(() => Overlays.OnHotkeyPressed(action), System.Windows.Threading.DispatcherPriority.Input);
        ToolSwitch.Enforce(MeterSettings.Load());
        Overlays.ApplyHotkeys(MeterSettings.Load());
        Overlays.ApplyTimetable(MeterSettings.Load());
        _timetableReminder ??= new TimetableReminder();
        Overlays.ApplyPetFarm(MeterSettings.Load());
        Overlays.ApplyHotkeyOverlay(MeterSettings.Load());
        if (!Headless)
        {
            // the world boss overlay and sounds: the lists the game sends are kept in a file, and the controller reads the settings every second
            Aion2FieldBosses.EnablePersistence();
            Aion2Tickets.EnablePersistence();
            Aion2Tickets.Changed += () => Aion2Tickets.Flush();
            Aion2Tickets.Changed += Uploads.NoteOdyleChanged;
            Aion2.Aion2Stock.Changed += Uploads.NoteOdyleChanged;
            Overlays.EnsureRestrictableControllers();
            _network ??= new NetworkOverlayController();
            Aion2Loot.EnablePersistence();
            _loot ??= new LootOverlayController();
            _craft ??= new CraftOverlayController(() => _liveSource?.Entities as Aion2.Aion2EntityDirectory);
            _menuWatcher ??= new MenuWatcher();
            Uploads.StartNetworkLogTimer();
            _introWatcher ??= new IntroWindowWatcher();
            _streamTimer.Tick += (_, _) => Stream.StreamTick();
            _streamTimer.Start();
            MeterSettings.BackupOnStart(); // after the first Load of this start, which restores a damaged file from the last copy
            OfferLargeCube();
            if (MeterSettings.RecoveredFromBackup)
            {
                Uploads.ShowUploadStatus(LocalizationManager.Instance["Main.SettingsRecovered"]);
            }
            _gateTimer.Tick += (_, _) => Overlays.OnGateTick();
            _gateTimer.Start();
        }

        OnWindowLoaded(this, new RoutedEventArgs());
        Started?.Invoke();
    }

    /// <summary>The Large Hidden Cube is gone from the game: it is taken out of everybody's chosen collectibles, once (the list no longer offers it).</summary>
    private static void OfferLargeCube()
    {
        MeterSettings settings = MeterSettings.Load();
        if (settings.PetMapGatherItems.Remove(Aion2EntityDirectory.LargeCubeKey))
        {
            settings.Save();
        }
    }
}
