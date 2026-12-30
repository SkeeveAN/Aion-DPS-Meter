using System.IO;
using System.Text.Json;

namespace AionDPS.Ui;

/// <summary>
/// Settings for the meter UI. Scoped deliberately to what the tool actually has a data source for.
/// </summary>
public sealed class MeterSettings
{

    // User interface
    public string Theme { get; set; } = "Dark";
    public string FontSize { get; set; } = "Medium";

    // "Dark", or "File:name" for a theme saved from the theme editor (see ThemeFile).

    /// <summary>Share-of-group bar under each row's Damage/DPS line (see PlayerRow.SharePercent).</summary>
    public bool ShowShareBars { get; set; } = true;

    /// <summary>"↓ N" damage-received figure on each row's second line (see PlayerRow.DamageTaken).
    /// Off by default, per the user: most players never want this second line at all, so the row
    /// stays at its narrower single-line height until someone opts in.</summary>
    public bool ShowDamageTaken { get; set; }

    /// <summary>The combat power behind each player's name in the list, where the game told it (the party's members); nothing is shown for the others.</summary>
    public bool ShowCombatPower { get; set; } = true;

    /// <summary>Count what players outside the own group do to the training dummies. Off: the damage list shows only you and your group there.</summary>
    public bool ShowDummyStrangers { get; set; }



    /// <summary>GUI display language, an ISO 639-1 code from LocalizationManager.SupportedLanguages
    /// (e.g. "de"), or "" on a fresh install to mean "use whatever LocalizationManager already
    /// auto-detected from the OS at startup, and don't overwrite it here." Independent of the game client's
    /// language (see Localization.cs) -- this is purely which language the meter's OWN menus/buttons/labels render in.</summary>
    public string Language { get; set; } = "";

    /// <summary>Posting time (epoch seconds) of the newest AION 2 announcement seen when the announcements icon was last clicked;
    /// the "New" badge shows while the server knows a newer one. 0 = never, which the first check fills in silently.</summary>
    public long AnnouncementsSeen { get; set; }

    /// <summary>The elements of the checklist that the checklist widget (dashboard and overlay) shows, chosen with the small switches in the checklist; null = not chosen yet (the Odyle energy and the four entry counters).</summary>
    public List<string>? ChecklistWidgetItems { get; set; }

    /// <summary>Start time (epoch seconds) of the newest Twitch Drops campaign seen when the Twitch icon was last clicked;
    /// the "New" badge shows while a newer campaign is running. 0 = never, which counts as new (campaigns are time limited).</summary>
    public long TwitchDropsSeen { get; set; }

    /// <summary>The meter mode last used (Damage, Heal, Taken, All, AllCompact), restored on the next
    /// launch. Saved on every change, like the always-on-top toggle.</summary>
    public string LastMode { get; set; } = "Damage";

    /// <summary>Whether the meter window starts pinned above every other window, including the game
    /// itself. Defaults to off -- per the user, existing behaviour (an ordinary window, until turned
    /// on from the View menu's "Always on top" toggle) should not change for anyone who never asked
    /// for this. That toggle and this setting are the same value now, not two independent switches:
    /// checking one updates the other and saves immediately, the same save-on-change treatment
    /// CheckForUpdates already gets, so "how I last left it" is what a fresh launch restores.</summary>
    public bool AlwaysOnTopOnStartup { get; set; }

    /// <summary>AppCore's size/position, saved on close and restored on next launch -- found
    /// necessary by the user, who resized the window and had it reset every restart. All four
    /// null (fresh install / older settings file) means "use the XAML default", not "0x0 at the
    /// origin".</summary>
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }

    /// <summary>Settings window's own size, saved on close - per the user, who resized it (the
    /// Characters tab needs real room) and had it reset every time. Position isn't remembered on
    /// purpose: it always opens CenterOwner'd on AppCore instead, which stays correct
    /// regardless of where AppCore itself currently is; only WindowWidth/Height above (the
    /// MAIN window) also remember position, since that one has nothing to center against.</summary>
    public double? SettingsWindowWidth { get; set; }
    public double? SettingsWindowHeight { get; set; }


    /// <summary>Whether the meter asks GitHub for a newer release -- at startup and every five
    /// minutes while it runs (see AppCore's update timer). Default on, but a real switch and
    /// not a decorative one: this is the program's only outbound network call, and the README
    /// promises that nothing leaves the machine, so anyone who wants that promise kept literally
    /// can turn it off. The "Check for updates" menu item still works when it is off -- that one
    /// is the user asking, not the program deciding.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Last name / e-mail typed into the feedback window, so a second report is not retyped.</summary>
    public string FeedbackName { get; set; } = "";

    public string FeedbackEmail { get; set; } = "";

    /// <summary>Whether the own character profile is uploaded by itself a few seconds after a login
    /// (see AppCore.ScheduleOwnProfileUpload), so the player can be found on the website. Off by
    /// default, like the boss upload: without an opt-in no game data leaves the PC. The manual upload
    /// button works either way.</summary>
    public bool AutoUploadProfile { get; set; }

    /// <summary>System-wide hotkeys (see GlobalHotkeys), written "Ctrl+Alt+P"; empty = off. The six that exist: designer, overlays on / off, pause, copy, clear, upload boss.</summary>
    public string HotkeyPause { get; set; } = "Ctrl+Alt+P";

    public string HotkeyCopyDamage { get; set; } = "Ctrl+Alt+C";

    public string HotkeyClear { get; set; } = "Ctrl+Alt+X";

    /// <summary>Uploads the current boss, like the Upload button (see AppCore.OnUploadCurrentBossClicked).</summary>
    public string HotkeyUploadBoss { get; set; } = "Ctrl+Alt+U";

    /// <summary>Whether a boss fight is uploaded by itself a few seconds after the boss died (see
    /// AppCore.ScheduleBossUpload). Off by default: unlike the own profile, it sends fight data
    /// without a click, so the player opts in.</summary>
    public bool AutoUploadBoss { get; set; }

    /// <summary>Whether the game-server traffic is also written to a file on this PC (see DebugRecording), so it can be sent
    /// to the developer by hand. Off by default; nothing is sent by the program.</summary>
    public bool DebugRecording { get; set; }

    /// <summary>Whether the profiles of OTHER players the meter has seen (name, class, level, gear, legion)
    /// go online with the own profile upload, the Upload button and a boss upload. Off by default: it is
    /// data about people who did not agree to anything. With it off only the own character is sent.</summary>
    public bool UploadOtherPlayersProfiles { get; set; }

    /// <summary>Only for members of the legion Akatsuki on Kaisinel (the switch is hidden for everybody else): the complete login traffic of the character is
    /// sent once per login to the community server, which keeps it for a short time to work out what ties the characters of one player together. Off by default.</summary>
    public bool ShareLoginWithLegion { get; set; }

    /// <summary>The last time the character was seen: in that legion on that server. Decides whether the settings show the switch above; written by the main window, never by the user.</summary>
    public bool LoginShareEligible { get; set; }

    /// <summary>Only for members of the legion Akatsuki on Kaisinel (same card as the login switch): the debug recording runs by itself, whatever the Debug switch says,
    /// and the finished file is sent to the community server on the hotkey and when the program ends or Windows shuts down. Off by default.</summary>
    public bool ShareNetworkLog { get; set; }

    /// <summary>Sends the network log (see <see cref="ShareNetworkLog"/>). For the members of that legion the key also works while the switch is off: it then says so.</summary>
    public string HotkeyNetworkLog { get; set; } = NetworkLogKey;

    internal const string NetworkLogKey = "Ctrl+Alt+N";

    /// <summary>Set once the key of the network log has been moved to Ctrl+Alt+N (<see cref="MigrateNetworkLogKey"/>).</summary>
    public bool NetworkLogKeyMigrated { get; set; }

    /// <summary>The first default, F11, never reached the program on some keyboards: every client goes to Ctrl+Alt+N once, also one without a key. Only a key the player chose with Ctrl+Alt stays.</summary>
    internal void MigrateNetworkLogKey()
    {
        if (!NetworkLogKeyMigrated && HotkeyBinding.Parse(HotkeyNetworkLog) is not { Ctrl: true, Alt: true })
        {
            HotkeyNetworkLog = NetworkLogKey;
        }

        NetworkLogKeyMigrated = true;
    }

    /// <summary>The traffic is written to a file: the Debug switch, or the legion's network log (which only counts while uploads are agreed to).</summary>
    public bool RecordsNetworkTraffic => DebugRecording || SharesNetworkLog;

    /// <summary>The legion's switches as they count: on, the privacy policy accepted, and the player is in the legion.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SharesNetworkLog => ShareNetworkLog && PrivacyConsent.IsAccepted(this) && LegionShare.IsMember(this);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool SharesLogin => ShareLoginWithLegion && PrivacyConsent.IsAccepted(this) && LegionShare.IsMember(this);

    /// <summary>False until the first-start wizard (WizardWindow) has been through: a fresh install, or a
    /// settings file that was lost or broken. A settings file from before the wizard existed does not have
    /// the field either, so every install sees the wizard once after updating to the version that brought it
    /// (0.11.0) - on purpose, so everybody makes the privacy choices (all off by default) once.</summary>
    public bool SetupCompleted { get; set; }

    /// <summary>The answer to the privacy policy: 0 not asked yet, 1 accepted, 2 declined (see <see cref="PrivacyConsent"/>). Nothing is uploaded unless it is 1 and <see cref="PrivacyVersion"/> is current.</summary>
    public int PrivacyDecision { get; set; }

    /// <summary>The version of the policy that was accepted (0 = none).</summary>
    public int PrivacyVersion { get; set; }

    /// <summary>The look of Hide UI: "Chips" (a click-through chip per player), "Own" (the rows the player builds with a template) or "Compact" (one
    /// transparent panel with a header, the fought boss and a dense line per player; it takes
    /// clicks, so it can be dragged, scaled and a player opened).</summary>
    public string OverlayStyle { get; set; } = "Chips";

    /// <summary>Look "Chips" over the game: the name of the instance above the chips.</summary>
    public bool ChipsShowInstance { get; set; } = true;

    /// <summary>Look "Chips" over the game: the name of the boss above the chips.</summary>
    public bool ChipsShowBoss { get; set; } = true;

    /// <summary>Look "Chips" over the game: the Odyle energy above the chips, under the names.</summary>
    public bool ChipsShowOdyle { get; set; } = true;

    /// <summary>Compact look only: the panel lets every click through to the game, like the chips do.
    /// Off by default - then it takes clicks (drag, scale, open a player).</summary>
    public bool CompactClickThrough { get; set; }

    /// <summary>The modes of the look "Own" (OverlayStyle "Own"): each a name, the template of a row and the sort key, as many as the player made.</summary>
    public List<OwnMode> OwnModes { get; set; } = new();

    /// <summary>The id of the mode of the look "Own" that is shown (empty: the first).</summary>
    public string OwnModeId { get; set; } = "";

    /// <summary>Look "Own": the share bar behind each row.</summary>
    public bool OwnShareBars { get; set; } = true;

    /// <summary>Look "Own": the overlay lets every click through to the game (like the chips).</summary>
    public bool OwnClickThrough { get; set; } = true;

    /// <summary>How opaque the overlay's dark backgrounds are, 0.2 to 1 (both looks).</summary>
    public double OverlayOpacity { get; set; } = 0.6;

    /// <summary>How opaque the timetable overlay's background is, 0.2 to 1. Null (a settings file from before
    /// this existed) follows <see cref="OverlayOpacity"/>, which is what the timetable used until then.</summary>
    public double? TimetableOpacity { get; set; }

    /// <summary>The own opacity (0 to 1) of overlays that have a setting for it, by the overlay's window title; none = the overlay's look as it was.</summary>
    public Dictionary<string, double> OverlayOpacities { get; set; } = new();

    /// <summary>How far the content of an overlay that is cut off from its sides (the map) is moved inside its frame, by the overlay's window title (x, y).</summary>
    public Dictionary<string, double[]> OverlayShifts { get; set; } = new();

    /// <summary>Overlays snap to a grid while they are dragged.</summary>
    public bool OverlayGridSnap { get; set; }

    /// <summary>The width of one grid cell in screen units (the grid is placed from the screen's top left corner).</summary>
    public int OverlayGridSize { get; set; } = 20;

    /// <summary>Overlays dock to the edges of other overlays and follow them when those are moved or change their size.</summary>
    public bool OverlayDocking { get; set; }

    /// <summary>Which overlay hangs on which, by the docked overlay's window title.</summary>
    public Dictionary<string, OverlayDock> OverlayDocks { get; set; } = new();

    /// <summary>The width the tools window has for each tool (by the tool's id): every tool keeps its own, so the checklist can be narrow and the design editor wide.</summary>
    public Dictionary<string, double> ToolWidths { get; set; } = new();

    /// <summary>The height the tools window has for each tool, like <see cref="ToolWidths"/>; a tool with tabs keeps one per tab (key "tool/tab").</summary>
    public Dictionary<string, double> ToolHeights { get; set; } = new();

    /// <summary>The list of tools on the left of the tools window is folded to a thin strip.</summary>
    public bool ToolsNavCollapsed { get; set; }

    /// <summary>Where the tools window was left and how high it is (the width is kept per tool, see <see cref="ToolWidths"/>).</summary>
    public double? ToolsWindowLeft { get; set; }

    public double? ToolsWindowTop { get; set; }

    public double? ToolsWindowHeight { get; set; }

    /// <summary>Where the main window (Daevas Power Suite) was left, how big it is, and whether it was maximized.</summary>
    public double? HubWindowLeft { get; set; }

    public double? HubWindowTop { get; set; }

    public double? HubWindowWidth { get; set; }

    public double? HubWindowHeight { get; set; }

    public bool HubWindowMaximized { get; set; }

    /// <summary>The tools the user switched off ("Tool inactive" in the settings), by the tool's id. A switched-off tool is not in the Tools menu, its overlays are off and its hotkey does nothing; its settings are kept.</summary>
    public List<string> DisabledTools { get; set; } = new();

    /// <summary>The tools shown in a window of their own ("pop out"), by the tool's id: where each was left and whether it was open when the meter closed (a pop-out
    /// closed with its X is not open any more; its place is kept for the next time).</summary>
    public Dictionary<string, PopOutPlace> PopOuts { get; set; } = new();

    /// <summary>How many minutes ahead the timetable overlay lists events that are about to start, 0 to 60 (0 = none).</summary>
    public int TimetableLookaheadMinutes { get; set; } = 60;

    /// <summary>The world boss overlay (see WorldBossOverlayWindow): the bosses switched on in the World boss settings with the time until they are there.
    /// Off until switched on.</summary>
    public bool ShowBossOverlay { get; set; }

    /// <summary>The network overlay (see NetworkOverlayWindow): ping, traffic and connection quality of the game connection. Off until switched on;
    /// the ids of the lines switched off in the Network analysis settings are kept in <see cref="NetworkOverlayHidden"/> (everything shows by default).</summary>
    public bool ShowNetworkOverlay { get; set; }

    /// <summary>The assist overlay (see AssistOverlayWindow): own cooldowns and effects, switched in the Tools > Assist window. Locked (default): click-through; unlocked: it can be moved and scaled.</summary>
    public bool ShowAssistOverlay { get; set; }

    public bool AssistOverlayLocked { get; set; } = true;
    public double? AssistOverlayLeft { get; set; }
    public double? AssistOverlayTop { get; set; }
    public double AssistOverlayScale { get; set; } = 1.0;
    public double? AssistOverlayWidth { get; set; }
    public double? AssistOverlayHeight { get; set; }

    /// <summary>The skills and effects (skill ids) the player unticked in the assist window: the overlay does not show them (everything shows by default).</summary>
    public List<int> AssistOverlayHidden { get; set; } = new();

    /// <summary>Assist window and overlay: list the effects with the least time left first (renewed auras, which never run out, come last). Off: in the order they first appeared.</summary>
    public bool AssistSortByTime { get; set; }

    /// <summary>Assist window and overlay: the circles run in columns (top to bottom, then the next column) instead of in rows (left to right, then the next row).</summary>
    public bool AssistVertical { get; set; }

    /// <summary>The order of the circles (see AssistKeys: skill id, plus a flag for a group effect). What is not in the list follows, mine before the group's.</summary>
    public List<int> AssistOrder { get; set; } = new();

    /// <summary>Every skill and effect the assist has seen (keys as in <see cref="AssistOrder"/>): what the lists in the assist window offer.</summary>
    public List<int> AssistKnown { get; set; } = new();

    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool NetworkOverlayLocked { get; set; } = true;

    public List<string> NetworkOverlayHidden { get; set; } = new();

    /// <summary>The same for the network widget (its own list: the widget may show more than the overlay).</summary>
    public List<string> NetworkWidgetHidden { get; set; } = new();

    /// <summary>The loot overlay (see LootOverlayWindow): what the player picked up in the running session, kept in the Loot tool. Off until switched on. Locked (default): click-through; unlocked: it can be moved and scaled.</summary>
    public bool ShowLootOverlay { get; set; }

    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool LootOverlayLocked { get; set; } = true;
    public double? LootOverlayLeft { get; set; }
    public double? LootOverlayTop { get; set; }
    public double LootOverlayScale { get; set; } = 1.0;
    public double? LootOverlayWidth { get; set; }
    public double? LootOverlayHeight { get; set; }

    /// <summary>How many lines of loot the overlay lists at most (the rest is summed up in a last line), 3 to 30.</summary>
    public int LootOverlayLines { get; set; } = 8;

    /// <summary>What the overlay lists: the loot of the map the player is on now (default) or of the whole session.</summary>
    public bool LootOverlayWholeSession { get; set; }

    /// <summary>The overlay leaves out the items of the plainest grade (Common): the loot worth a look stands out.</summary>
    public bool LootOverlayHideCommon { get; set; }

    /// <summary>The crafting overlay (see CraftOverlayWindow): the materials the marked recipes still lack. Off until switched on. Locked (default): click-through; unlocked: it can be moved and scaled.</summary>
    public bool ShowCraftOverlay { get; set; }

    public bool CraftOverlayLocked { get; set; } = true;
    public double? CraftOverlayLeft { get; set; }
    public double? CraftOverlayTop { get; set; }
    public double CraftOverlayScale { get; set; } = 1.0;
    public double? CraftOverlayWidth { get; set; }
    public double? CraftOverlayHeight { get; set; }

    /// <summary>How many materials the crafting overlay lists at most (the rest is summed up in a last line), 3 to 30.</summary>
    public int CraftOverlayLines { get; set; } = 10;

    /// <summary>An intermediate (an ingot for a weapon) is counted as the materials it is made of. On by default.</summary>
    public bool CraftResolve { get; set; } = true;

    /// <summary>The crafting page lists every material (true) or only what is missing (false, default).</summary>
    public bool CraftShowAll { get; set; }

    /// <summary>Which stocks the crafting tool counts: the inventory, the character storage, the account (server) storage.</summary>
    public bool CraftCountInventory { get; set; } = true;
    public bool CraftCountStorage { get; set; } = true;
    public bool CraftCountAccountStorage { get; set; } = true;

    public double? NetworkOverlayLeft { get; set; }
    public double? NetworkOverlayTop { get; set; }
    public double NetworkOverlayScale { get; set; } = 1.0;
    public double? NetworkOverlayWidth { get; set; }
    public double? NetworkOverlayHeight { get; set; }

    /// <summary>The dummy test overlay (see DummyTestOverlayWindow): the countdown of a training-dummy run. Shows only while a run is waiting, running or just finished.</summary>
    public bool ShowDummyOverlay { get; set; } = true;

    public bool DummyOverlayLocked { get; set; } = true;

    public double? DummyOverlayLeft { get; set; }
    public double? DummyOverlayTop { get; set; }
    public double DummyOverlayScale { get; set; } = 1.0;
    public double? DummyOverlayWidth { get; set; }
    public double? DummyOverlayHeight { get; set; }

    /// <summary>The length of the last dummy test run, in seconds (the field in the dummy test window starts with it).</summary>
    public int DummyTestSeconds { get; set; } = 120;

    /// <summary>The combat overlay (see CombatOverlayWindow): the boss cast bar, the target of the target and the healer's target in one frame.
    /// Off until switched on; every element has its own place and size inside the frame (<see cref="CombatElements"/>, in the frame's own units).</summary>
    /// <summary>The overlays step aside while a game menu is open (the game shows the mouse cursor then). Only works in the control mode that hides the cursor while playing; off until switched on.</summary>
    public bool HideDuringMenus { get; set; }

    /// <summary>While Alt is held the overlays take clicks and show their frame, lock, eye and gear (see <see cref="AltMode"/>). Off until switched on: they are arranged in the overlay designer.</summary>
    public bool OverlaysReactToAlt { get; set; }

    /// <summary>The intro window AION 2 shows while it starts (class NCGIF, always on top, about 30 s) is put behind all other windows (see IntroWindowWatcher). Off until switched on.</summary>
    public bool IntroWindowBehind { get; set; }

    /// <summary>The table follows the boss being fought: only its damage is shown while it is attacked, for 10 s after its death, then everything again (see AppCore.FollowBossAutomatically). The whole fight is recorded either way. Off until switched on.</summary>
    public bool AutoBossView { get; set; }

    /// <summary>Seconds the dead boss stays on screen before the table shows everything again (see <see cref="AutoBossView"/>).</summary>
    public int AutoBossSeconds { get; set; } = 10;

    /// <summary>The stream overlay for OBS and Streamlabs (see StreamOverlayServer): a web page that shows the meter live, for the same PC or (two-PC streaming) others in the own network. Off until switched on.</summary>
    public bool StreamOverlayOn { get; set; }

    public int StreamOverlayPort { get; set; } = 8920;

    /// <summary>The random key in the link; empty until the first start (then made once).</summary>
    public string StreamOverlayKey { get; set; } = "";

    /// <summary>Show player names in the stream. Off by default: everyone is shown by their class, like in the uploads.</summary>
    public bool StreamShowNames { get; set; }

    /// <summary>Saving a session to a file also writes the rotation, effect, stagger and replay data (a few times the size of the damage alone).</summary>
    public bool SessionSaveExtras { get; set; } = true;

    /// <summary>Every stay is written to a file in the Sessions folder (subfolder Auto) when it ends, with the data of <see cref="SessionSaveExtras"/>. Off until the player asks for it.</summary>
    public bool SessionAutoSave { get; set; }

    /// <summary>The folder the automatically saved sessions go to; empty = the subfolder Auto of the Sessions folder.</summary>
    public string SessionAutoSaveFolder { get; set; } = "";

    /// <summary>Where the session manager (with the combat analyzer) was left: place, size and the width of its left half.</summary>
    public double? SessionWindowLeft { get; set; }
    public double? SessionWindowTop { get; set; }
    public double? SessionWindowWidth { get; set; }
    public double? SessionWindowHeight { get; set; }
    public double? SessionSplitLeft { get; set; }

    /// <summary>Reachable from other PCs of the network (a streaming PC running OBS); off: this PC only. On by default, the link carries a key and only the own network is answered.</summary>
    public bool StreamOverlayNetwork { get; set; } = true;

    /// <summary>The control mode learnt so far: "Unknown", "Hidden" (the cursor is hidden while playing) or "Classic" (always shown; menus cannot be told apart).</summary>
    public string MenuControlMode { get; set; } = "Unknown";


    /// <summary>The old master switch of the combat overlay (boss health, boss cast bar, target of the target). There is none any more: each of the three is on or off by itself, which is the designer's adding and hiding. Only read once to carry an old file over (<see cref="CombatMasterMigrated"/>).</summary>
    public bool ShowCombatOverlay { get; set; }

    /// <summary>The old master switch of an older file has been carried over to the three parts.</summary>
    public bool CombatMasterMigrated { get; set; }

    /// <summary>At least one of the three combat overlays is on (it is on by its own switch only).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CombatOverlayAny => ShowBossHp || CombatShowBossCast || CombatShowTargetOfTarget;

    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CombatOverlayLocked { get; set; } = true;

    /// <summary>The cast bar and the health bar are positioned each on their own; null (a settings file from before) follows <see cref="CombatOverlayLocked"/>.</summary>
    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool? CombatCastOverlayLocked { get; set; }

    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool? CombatHpOverlayLocked { get; set; }

    /// <summary>How opaque the target of the target is, 0 to 1.</summary>
    public double CombatTargetOpacity { get; set; } = 0.6;

    public double? CombatOverlayLeft { get; set; }
    public double? CombatOverlayTop { get; set; }
    public double CombatOverlayScale { get; set; } = 1.0;
    public double? CombatOverlayWidth { get; set; }
    public double? CombatOverlayHeight { get; set; }

    /// <summary>The boss cast bar is a window of its own, placed and scaled apart from the target of the target (whose frame is the CombatOverlay* values).</summary>
    public double? CombatCastOverlayLeft { get; set; }
    public double? CombatCastOverlayTop { get; set; }
    public double CombatCastOverlayScale { get; set; } = 1.0;
    public double? CombatCastOverlayWidth { get; set; }
    public double? CombatCastOverlayHeight { get; set; }

    /// <summary>The target's health bar is a window of its own as well.</summary>
    public double? CombatHpOverlayLeft { get; set; }
    public double? CombatHpOverlayTop { get; set; }
    public double CombatHpOverlayScale { get; set; } = 1.0;
    public double? CombatHpOverlayWidth { get; set; }
    public double? CombatHpOverlayHeight { get; set; }

    /// <summary>The own bars (hit points, MP, stamina) as an overlay, off until switched on, and which of the three it shows.</summary>
    public bool ShowOwnBars { get; set; }
    public bool OwnBarsHp { get; set; } = true;
    public bool OwnBarsMp { get; set; } = true;
    public bool OwnBarsStamina { get; set; } = true;

    /// <summary>The bars from top to bottom (see <see cref="OwnBarsView.OrderOf"/>, which mends a damaged list).</summary>
    public List<string> OwnBarsOrder { get; set; } = new(OwnBarsView.Ids);

    /// <summary>Not stored: unlocked only while the designer runs (<see cref="OverlayDesigner.Override"/>).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool OwnBarsOverlayLocked { get; set; } = true;
    public double? OwnBarsOverlayLeft { get; set; }
    public double? OwnBarsOverlayTop { get; set; }
    public double OwnBarsOverlayScale { get; set; } = 1.0;
    public double? OwnBarsOverlayWidth { get; set; }
    public double? OwnBarsOverlayHeight { get; set; }

    /// <summary>Place, size and scale of each element by its id ("BossCast", "TargetOfTarget", "Healer").</summary>
    public Dictionary<string, CombatElementLayout> CombatElements { get; set; } = new();

    public bool CombatShowBossCast { get; set; }

    /// <summary>The boss cast bar names the attacks of a boss with a guide (Eternal Ludra), says what to do and shows what comes next.</summary>
    public bool CombatLudraGuide { get; set; } = true;
    public bool CombatShowTargetOfTarget { get; set; }

    /// <summary>The healer's target: its name, hit points and effects. Off until switched on.</summary>
    public bool CombatShowHealer { get; set; }
    public bool CombatHealerHpBar { get; set; }
    public bool CombatHealerEffects { get; set; }


    /// <summary>Which casts the bar shows: "all", "area" (at you and area attacks) or "you" (only at you).</summary>
    public string CombatCastFilter { get; set; } = "all";

    /// <summary>The most casts shown at once (1 to 3).</summary>
    public int CombatMaxCasts { get; set; } = 2;

    /// <summary>Casts of monsters that are not bosses too.</summary>
    public bool CombatCastsOfAllMonsters { get; set; }

    /// <summary>Voice output for boss casts: off until switched on. Independent of the overlay (works with it off); only while Aion is in the foreground.</summary>
    public bool SpeechOn { get; set; }

    /// <summary>The voice's language tag (such as "de-DE") and its id (<c>VoiceInformation.Id</c>); empty = the first voice of the program's language.</summary>
    public string SpeechLanguage { get; set; } = "";
    public string SpeechVoiceId { get; set; } = "";

    /// <summary>What is announced: with the skill's name (off = only "Attention"), which casts (at you, at everyone = area, lethal at you, lethal at everyone).</summary>
    public bool SpeechSkillName { get; set; } = true;
    /// <summary>The share of the width the instance list has next to the voice block (0.2 to 0.7), as the player dragged the divider.</summary>
    public double SpeechSplit { get; set; } = 0.4;
    /// <summary>The announcements of single instances that differ from the general ones below: the key is the instance (English name without the mode). An instance without an entry follows the general settings.</summary>
    public Dictionary<string, PlaceSpeech> SpeechPlaces { get; set; } = new();
    public bool SpeechOnYou { get; set; } = true;
    public bool SpeechOnAll { get; set; }
    public bool SpeechLethalYou { get; set; } = true;
    public bool SpeechLethalAll { get; set; }

    /// <summary>Volume (0 to 100 percent) per kind of announcement.</summary>
    public int SpeechVolumeOnYou { get; set; } = 100;
    public int SpeechVolumeOnAll { get; set; } = 100;
    public int SpeechVolumeLethalYou { get; set; } = 100;
    public int SpeechVolumeLethalAll { get; set; } = 100;

    /// <summary>The audio output of all the meter's sounds (<c>DeviceInformation.Id</c>); empty = the Windows default device.</summary>
    public string AudioDeviceId { get; set; } = "";

    /// <summary>Master switch of the world boss sounds: off = no boss plays its sound. Off until switched on.</summary>
    public bool BossNotify { get; set; }

    /// <summary>How many minutes before a watched boss is back its sound plays, 0 to 15 (0 = only when it is back; the same for every boss).</summary>
    public int BossLeadMinutes { get; set; }

    /// <summary>Per boss (NPC id as text): watched or not, and the sound with its volume that plays when it is back. A boss without an entry is not watched.</summary>
    public Dictionary<string, BossAlertSetting> BossAlerts { get; set; } = new();

    /// <summary>Place, scale and size of the world boss overlay.</summary>
    public double? BossOverlayLeft { get; set; }
    public double? BossOverlayTop { get; set; }
    public double BossOverlayScale { get; set; } = 1.0;
    public double? BossOverlayWidth { get; set; }
    public double? BossOverlayHeight { get; set; }

    /// <summary>Master switch of the timetable reminder sounds: off = no event plays its sound (the choices below are kept).</summary>
    public bool TimetableNotify { get; set; } = false;

    /// <summary>How many minutes before an event starts its sound plays, 0 to 60 (the same for every event).</summary>
    public int TimetableSoundMinutes { get; set; } = 5;

    /// <summary>Per event id: shown in the timetable overlay or not, and the reminder sound (empty = none) with its volume. An event without an entry is shown, without sound.</summary>
    public Dictionary<string, TimetableEventSetting> TimetableEvents { get; set; } = new();

    /// <summary>The widgets on the dashboard of the new interface and where they stand (a widget that is not in the list is not on the dashboard); empty = the first layout.</summary>
    public Dictionary<string, DashboardPlace> Dashboard { get; set; } = new();

    /// <summary>The dashboards of the new interface (the first is the standard one; a name that is empty shows as "Standard" in the language of the program) and the one shown.</summary>
    public List<DashboardSet> Dashboards { get; set; } = new();

    /// <summary>The target power widget was put once on the first dashboard (see DashboardBoard); a widget the user takes off afterwards does not come back.</summary>
    public bool TargetPowerWidgetOffered { get; set; }

    /// <summary>The Large Hidden Cube (new 2026-12-02) was put once into the chosen collectibles of everybody who has the small Hidden Cube chosen; one taken off afterwards stays off.</summary>
    public bool LargeCubeOffered { get; set; }
    public int DashboardActive { get; set; }

    /// <summary>The new interface stays above other windows.</summary>
    public bool HubAlwaysOnTop { get; set; }

    /// <summary>What the close button of the new interface does: 0 asks, 1 ends the program, 2 puts the window into the system tray.</summary>
    public int HubCloseAction { get; set; }

    /// <summary>The navigation of the hub shows only symbols (the three lines at the left of the header).</summary>
    public bool HubNavCollapsed { get; set; }

    /// <summary>The groups of the hub menu that are folded ("section/number of the group"); the program remembers them.</summary>
    public List<string> HubFoldedGroups { get; set; } = new();

    /// <summary>Scale of the compact overlay, 0.7 to 2, set by its corner grip.</summary>
    public double OverlayScale { get; set; } = 1.0;

    /// <summary>The boss's health bar in the compact overlay (current / full, %, HP check mark).</summary>
    public bool ShowBossHp { get; set; }

    /// <summary>How opaque the boss health bar window is (0.2 to 1).</summary>
    public double BossHpOpacity { get; set; } = 1.0;

    /// <summary>How opaque the boss cast bar window is (0.2 to 1).</summary>
    public double CombatCastOpacity { get; set; } = 1.0;

    /// <summary>Whose rows the live meter overlay shows: "All" (everybody whose damage arrives), "Group" (you and your party) or "Self" (only you). Picked in the overlay designer's panel of the meter.</summary>
    public string MeterScopeOverlay { get; set; } = "All";

    /// <summary>The same for the live meter widget (its own choice, so the widget may show more than the overlay).</summary>
    public string MeterScopeWidget { get; set; } = "All";

    /// <summary>The look of the live meter widget: "Compact", "Chips" or "Own"; empty = it follows <see cref="OverlayStyle"/> until it is chosen once.</summary>
    public string WidgetStyle { get; set; } = "";

    /// <summary>The settings of the tool widgets that differ from the overlay's; null = the widget follows the overlay until it is chosen at the widget's gear.</summary>
    public bool? AssistWidgetVertical { get; set; }
    public bool? AssistWidgetSortByTime { get; set; }

    /// <summary>The look the live meter widget shows now.</summary>
    public string WidgetStyleNow => WidgetStyle is "Compact" or "Chips" or "Own" ? WidgetStyle : OverlayStyle;

    /// <summary>The hotkey overlay (see HotkeyOverlayWindow): a movable, transparent list of the hotkeys. Off until switched on; the ids of the
    /// hotkeys the player switched off in the list are kept in <see cref="HotkeyOverlayHidden"/> (everything shows by default).</summary>
    public bool ShowHotkeyOverlay { get; set; }

    public List<string> HotkeyOverlayHidden { get; set; } = new();

    /// <summary>The order of the characters in the lists of the checklist, the week points, the overview and its widget (chosen by dragging; empty = last logged in first).</summary>
    public List<string> ChecklistOrder { get; set; } = new();

    /// <summary>The checklist of all characters shows only what is still open.</summary>
    public bool ChecklistOnlyOpen { get; set; }

    /// <summary>The lines of the checklist of all characters that the player has hidden with the eye.</summary>
    public List<string> ChecklistHidden { get; set; } = new();

    public double? HotkeyOverlayLeft { get; set; }
    public double? HotkeyOverlayTop { get; set; }
    public double HotkeyOverlayScale { get; set; } = 1.0;
    public double? HotkeyOverlayWidth { get; set; }
    public double? HotkeyOverlayHeight { get; set; }

    /// <summary>All overlays (hotkey list, timetable, interactive map, pet info) off, and the same ones back on.</summary>
    public string HotkeyAllOverlays { get; set; } = "Ctrl+Alt+F12";

    /// <summary>Set once the old default Ctrl+Alt+H of "all overlays" has been moved to Ctrl+Alt+F12 (<see cref="Load"/>).</summary>
    public bool AllOverlaysF12Migrated { get; set; }

    /// <summary>Switches the overlay designer on and off (all overlays can be moved at once, see OverlayDesigner).</summary>
    public string HotkeyDesigner { get; set; } = "Ctrl+Alt+D";

    /// <summary>The round button of the normal view that opens the overlay designer (see DesignerEntry): shown or not, and where the player put it (null: the upper left corner).</summary>
    public bool ShowDesignerButton { get; set; } = true;
    public double? DesignerButtonLeft { get; set; }
    public double? DesignerButtonTop { get; set; }

    /// <summary>How clear the content (text, symbols) of an overlay is, 0 to 1, by the overlay's title; the background has its own value in <see cref="OverlayOpacities"/>. Missing: 1.</summary>
    public Dictionary<string, double> OverlayForegrounds { get; set; } = new();

    /// <summary>The colour of an overlay's background as "#RRGGBB", by the overlay's title (the overlay designer's colour row); missing: the overlay's own dark colour. The opacity is <see cref="OverlayOpacities"/>.</summary>
    public Dictionary<string, string> OverlayBackColors { get; set; } = new();

    /// <summary>The colour of the text of an overlay as "#RRGGBB", by the overlay's title (the overlay designer's font colour row, for every overlay); missing: the overlay's own colours.</summary>
    public Dictionary<string, string> OverlayFontColors { get; set; } = new();

    /// <summary>The overlays (by title) whose eye in the overlay designer is closed: they keep their place and stay among the added overlays, but are not drawn over the game (the designer still shows them, dimmed, to place them).</summary>
    public List<string> OverlayEyeOff { get; set; } = new();

    /// <summary>The widgets that stand over the game as overlays (the dashboard's widgets and the pages of the app), by the widget's id; see <see cref="WidgetOverlayPlace"/>.</summary>
    public Dictionary<string, WidgetOverlayPlace> WidgetOverlays { get; set; } = new();

    /// <summary>The widget overlays are click-through and without handles (the overlay designer unlocks them like the others).</summary>
    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool WidgetOverlaysLocked { get; set; } = true;
    /// <summary>The arrows on the edge of the interactive map pointing at pets / gatherables that are out of view (one switch each); on by default.</summary>
    public bool ShowPetArrows { get; set; } = true;
    public bool ShowGatherArrows { get; set; } = true;
    /// <summary>The farm map (which maps are worked out, and whether the overlay / widget follows the map the player enters). Verteron, Altgard and the Abyss maps on, the instances off.</summary>
    public bool FarmMapVerteron { get; set; } = true;
    public bool FarmMapAltgard { get; set; } = true;
    public bool FarmMapInstances { get; set; }
    public bool FarmMapAbyssLower { get; set; } = true;
    public bool FarmMapAbyssMiddle { get; set; } = true;
    public bool FarmMapAbyssOuter { get; set; } = true;
    public bool FarmMapAutoSwitch { get; set; } = true;
    /// <summary>The folder the farm map pictures were saved to last (shown in the result block).</summary>
    public string FarmMapSaveDir { get; set; } = "";
    /// <summary>A sound when a Hidden Cube appears in range (the game announces it only when the player is near): switch, sound id (see <see cref="NotifySounds.All"/>), volume 0 to 100. Off until switched on.</summary>
    public bool CubeSoundEnabled { get; set; }
    /// <summary>The cube sounds (chime, radar beep, "out of sight") only play while the character carries at least one Hidden Cube key in the inventory; where the key count is not known (no login frame read) they play all the same. On by default; off for whoever wants to hear the cubes without keys.</summary>
    public bool CubeSoundOnlyWithKeys { get; set; } = true;
    /// <summary>A Hidden Cube coming into range brings the pet map back when it is hidden (the hotkey, the module's switch or the map's own switch), until 10 seconds after the last cube is gone, without saving the switch (Stacy's idea, 17 October 2026). Only where the map shows cubes. Off by default.</summary>
    public bool ShowMapOnCube { get; set; }
    /// <summary>The militia guards ("Wachmann") of the other side's maps as red badges with a skull and a danger zone on the map, and an arrow on its edge for one out of view (Stacy's idea, 17 October 2026). On by default; only the maps of the other side show any.</summary>
    public bool ShowGuards { get; set; } = true;
    public string CubeSound { get; set; } = "ping";
    public int CubeSoundVolume { get; set; } = 70;

    /// <summary>A sound when an enemy comes into view in the Abyss (Stacy's fork's idea, 2026-11-14; see Ui/PvpWatch.cs). On by default.</summary>
    public bool PvpAlertNear { get; set; } = true;

    /// <summary>A sound when an enemy marks the local player as target in the Abyss.</summary>
    public bool PvpAlertTargeted { get; set; } = true;

    /// <summary>The volume of both PvP sounds (0 to 100 percent).</summary>
    public int PvpAlertVolume { get; set; } = 70;
    /// <summary>The notice that appears when the eye (hide the window) is clicked was dismissed with "do not show again".</summary>
    public bool HideUiHintDismissed { get; set; }

    /// <summary>The timetable overlay: what is active now and what starts within the lookahead (<see cref="TimetableLookaheadMinutes"/>). Its place
    /// and scale are remembered (null left/top = a default corner).</summary>
    public bool ShowTimetable { get; set; } = true;

    public double? TimetableLeft { get; set; }

    public double? TimetableTop { get; set; }

    public double TimetableScale { get; set; } = 1.0;

    /// <summary>The width the timetable was pulled to (null = the default).</summary>
    public double? TimetableWidth { get; set; }

    /// <summary>The pet farming overlay (see PetFarmWindow): reads the targeted monster's name from the screen and shows its pet's level. Off until switched on.</summary>
    public bool ShowPetFarm { get; set; }

    /// <summary>Locked (default): the pet farming overlay is click-through. Unlocked: it can be clicked, moved and scaled.</summary>
    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool PetFarmLocked { get; set; } = true;

    /// <summary>Locked (default): the small pet counter of the targeted monster is click-through. Unlocked: it can be moved and scaled. Independent of the map's lock.</summary>
    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool PetInfoLocked { get; set; } = true;

    /// <summary>Locked (default): the world boss overlay is click-through. Unlocked: it can be clicked, moved and scaled. Independent of the pet overlays' lock.</summary>
    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool BossOverlayLocked { get; set; } = true;

    /// <summary>Locked (default): the timetable overlay is click-through (no header, no grip). Unlocked: it can be moved and scaled.</summary>
    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool TimetableLocked { get; set; } = true;

    public double PetFarmScale { get; set; } = 1.0;

    /// <summary>The pet map (see the Pet-Karte settings page): shown or not, how many metres around the player it covers, how opaque it is.</summary>
    public bool ShowPetMap { get; set; }

    /// <summary>The pet tool's old switch of an older file has been carried over to the map and its list.</summary>
    public bool PetMapMasterMigrated { get; set; }

    /// <summary>The interactive map is two overlays: the map and the list of pets and collectibles. Each is chosen on its own; shown only while the module's switch is on too.</summary>
    public bool PetMapShowMap { get; set; }

    public bool PetMapShowList { get; set; }

    /// <summary>The list is positioned on its own; null (a settings file from before) follows <see cref="PetFarmLocked"/>, as the map does.</summary>
    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool? PetListLocked { get; set; }

    /// <summary>The hotkey overlay is positioned on its own; null (a settings file from before) follows <see cref="PetFarmLocked"/>, as it did.</summary>
    /// <summary>Not stored (2.0): the designer is on or off, an overlay is unlocked only while it runs (<see cref="OverlayDesigner.Override"/>). What an old file holds is ignored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool? HotkeyOverlayLocked { get; set; }

    public int PetMapRadius { get; set; } = 150;

    public double PetMapOpacity { get; set; } = 0.7;

    /// <summary>The map with the roads the game lays over it (the yellow lines), or the bare ground.</summary>
    public bool PetMapRoads { get; set; } = true;

    /// <summary>What the player has of each pet the Black Cloud shop offers, written onto the cards of the open shop - whichever pets are chosen for the map, and even with the pet map module off. On by default.</summary>
    public bool ShowShopPets { get; set; } = true;

    /// <summary>The pets whose monsters the pet map shows (pet ids). Empty until the player picks some.</summary>
    public List<int> PetMapPets { get; set; } = new();

    /// <summary>Width of the region list on the Region tab of the pet settings (the player drags the splitter).</summary>
    public double PetRegionListWidth { get; set; } = 185;

    /// <summary>Rare tab of the pet settings: a pet with at most this many spawn points on a map (all its mobs there together) counts as rare on that map.</summary>
    public int PetRareMax { get; set; } = 20;

    /// <summary>Rare tab: from this many spawn points in instances a pet is plentiful there and is not listed on the maps, only under Instances.</summary>
    public int PetRareInstanceMin { get; set; } = 40;

    /// <summary>The collectibles the interactive map shows (by their English name, see the Sammeln page); none until the player picks some.</summary>
    public List<string> PetMapGatherItems { get; set; } = new();

    /// <summary>The map and the position the pet map knew last (kept so it can show them while the position is unknown, e.g. with the game closed).</summary>
    public string? PetMapLastMap { get; set; }
    public double? PetMapLastX { get; set; }
    public double? PetMapLastY { get; set; }

    /// <summary>Also read the name on the target plate from the screen when the game's own mark message has not been seen (off: only the packet is used, nothing is captured).</summary>
    public bool PetFarmScreenFallback { get; set; }

    /// <summary>Place and size of the pet map window and of the pet list window (each on its own).</summary>
    public double? PetMapLeft { get; set; }

    public double? PetMapTop { get; set; }

    public double PetMapScale { get; set; } = 1.0;

    public double? PetListLeft { get; set; }

    public double? PetListTop { get; set; }

    public double PetListScale { get; set; } = 1.0;

    /// <summary>Own width/height of the three overlays when the player pulled an edge (null: as large as the content), before the scale.</summary>
    public double? PetMapWidth { get; set; }
    public double? PetMapHeight { get; set; }
    public double? PetListWidth { get; set; }
    public double? PetListHeight { get; set; }
    public double? PetFarmWidth { get; set; }
    public double? PetFarmHeight { get; set; }

    public double? PetFarmLeft { get; set; }

    public double? PetFarmTop { get; set; }


    /// <summary>Network adapter the Aion 2 packet capture listens on (Aion2/Capture/CaptureAdapters):
    /// null/empty = automatic (the adapter Windows routes internet traffic through), "all" = every
    /// adapter, else a NetworkInterface.Id. Matters when a gaming VPN carries the game's traffic.</summary>
    public string? CaptureAdapterId { get; set; }

    /// <summary>A random identifier of this installation, made the first time something is sent that must not carry a name (the stat recordings and network reports); it
    /// ties those sendings of one installation together and to nothing else - no name, no account. Empty until then (see <see cref="EnsureAnonymousId"/>).</summary>
    public string AnonymousId { get; set; } = "";

    /// <summary>The stat calculator: the expert mode, the side the player mostly hits from ("unknown", "front", "back") and how much of the hits land there, in percent.</summary>
    public bool StatCalcExpert { get; set; }

    public string StatCalcSide { get; set; } = "unknown";

    /// <summary>Whether the player chose the side himself (a click on a side or on "take from my last fight"); until then the calculator takes it from the last fight or the character's stats.</summary>
    public bool StatCalcSideChosen { get; set; }

    public int StatCalcSideRate { get; set; } = 70;

    /// <summary>The gear calculator: whether the equipment is meant for fights against players, and whether the changes are ordered by what a stone brings instead of the largest step.</summary>
    public bool GearCalcPvp { get; set; }

    public bool GearCalcByStone { get; set; }

    /// <summary>The guides chosen for PvE and for PvP (GearGuide.Key); empty: the first one.</summary>
    public string GearCalcGuide { get; set; } = "";

    public string GearCalcGuidePvp { get; set; } = "";

    /// <summary>The identifier of this installation, made and saved when there is none yet.</summary>
    public static string EnsureAnonymousId()
    {
        MeterSettings settings = Load();
        if (settings.AnonymousId.Length == 0)
        {
            settings.AnonymousId = Guid.NewGuid().ToString("N");
            settings.Save();
        }

        return settings.AnonymousId;
    }

    /// <summary>The user's own Aion 2 character name. Aion 2 frames name every player but give no
    /// hint which one is you, so the meter matches this name; it fills it in by itself as soon as
    /// the stream reveals it (a party roster), and Settings lets it be typed for solo play.</summary>
    public string? Aion2CharacterName { get; set; }








    /// <summary>
    /// Per-user settings location, NOT next to the exe. Beside the exe is where a self-updating
    /// install is least safe to keep anything: Velopack swaps the whole application directory when
    /// an update applies, so settings written there would be replaced along with it. (The same
    /// path was already wrong for the older per-machine MSI, which put the exe under Program Files
    /// where an unprivileged process cannot write at all.)
    /// </summary>
    /// <summary>The folder the settings and what the meter learns (cast-skills.json ...) live in.</summary>
    public static string DataDirectory => Path.GetDirectoryName(SettingsPath)!;

    private static string SettingsPath => Path.Combine(
        Environment.GetEnvironmentVariable("AIONDPS_DATA_DIR") is { Length: > 0 } testDir // tests only: a throw-away data folder
            ? testDir : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aion DPS Meter"),
        "meter-settings.json");

    /// <summary>Where older, elevated builds kept the file. Read once, on first launch after the
    /// upgrade, so an existing Aion folder and character list survive the move instead of the
    /// user finding an empty settings dialog.</summary>
    private static string LegacySettingsPath => Path.Combine(AppContext.BaseDirectory, "meter-settings.json");

    private static string Sibling(string suffix) => Path.Combine(Path.GetDirectoryName(SettingsPath)!, "meter-settings." + suffix + ".json");

    /// <summary>The copy made at each start from a settings file that read fine (see <see cref="BackupOnStart"/>).</summary>
    private static string BackupPath => Sibling("backup");

    /// <summary>What "reset to defaults" took away, kept so it can be taken back (see <see cref="UndoReset"/>).</summary>
    private static string UndoPath => Sibling("undo");

    /// <summary>True once in a session when the settings file was damaged and the settings came back from the copy of the last start.</summary>
    public static bool RecoveredFromBackup { get; private set; }

    /// <summary>Changes whenever the settings file is written. A timer can compare it to reuse its last <see cref="Load"/> instead of
    /// reading and parsing the file again on every tick; a negative length means "no settings file", where nothing is worth caching.</summary>
    public static (DateTime WrittenUtc, long Length) FileStamp()
    {
        try
        {
            var info = new FileInfo(SettingsPath);
            return info.Exists ? (info.LastWriteTimeUtc, info.Length) : (DateTime.MinValue, -1);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (DateTime.MinValue, -2);
        }
    }

    /// <summary>The settings as the file has them; while the overlay designer is on, the locks of the overlays read as open.</summary>
    private static bool _removedKeysChecked;

    /// <summary>Settings the program no longer has (the automatic reset after a fight, removed in 2.10.0) are taken out of the player's file once per start, so a value that was on there has no trace left.</summary>
    private static void DropRemovedKeys()
    {
        try
        {
            if (File.Exists(SettingsPath) && File.ReadAllText(SettingsPath) is { } text && (text.Contains("\"AutoResetEnabled\"", StringComparison.Ordinal) || text.Contains("\"AutoResetSeconds\"", StringComparison.Ordinal)))
            {
                LoadRaw().SaveCore(); // the model has no such property any more: what is written is without them
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // harmless: the keys are ignored when read and go away with the next save
        }
    }

    public static MeterSettings Load()
    {
        if (!_removedKeysChecked)
        {
            _removedKeysChecked = true;
            DropRemovedKeys();
        }

        MeterSettings s = LoadRaw();
        // the six hotkeys of the new interface have new defaults (designer D, overlays H, copy C): a file that still holds all three of the old defaults has never been changed by the player
        if (s is { HotkeyDesigner: "Ctrl+Alt+F", HotkeyAllOverlays: "Ctrl+Alt+A", HotkeyCopyDamage: "Ctrl+Alt+D" })
        {
            s.HotkeyDesigner = "Ctrl+Alt+D";
            s.HotkeyAllOverlays = "Ctrl+Alt+F12";
            s.HotkeyCopyDamage = "Ctrl+Alt+C";
        }

        if (!s.AllOverlaysF12Migrated)
        {
            // "overlays on / off" moved from Ctrl+Alt+H to Ctrl+Alt+F12: a file that still has the old default carries over
            if (s.HotkeyAllOverlays == "Ctrl+Alt+H")
            {
                s.HotkeyAllOverlays = "Ctrl+Alt+F12";
            }

            s.AllOverlaysF12Migrated = true;
        }

        s.MigrateNetworkLogKey();

        OverlayDesigner.Override(s);
        s.ReplaceChecklistPage();
        if (!s.CombatMasterMigrated)
        {
            // an older file: the master switch decided whether the three combat overlays stood at all - when it was off, none of them was on
            if (!s.ShowCombatOverlay)
            {
                s.ShowBossHp = false;
                s.CombatShowBossCast = false;
                s.CombatShowTargetOfTarget = false;
            }

            s.CombatMasterMigrated = true;
        }

        if (!s.PetMapMasterMigrated)
        {
            // an older file: the pet tool's switch decided whether the map and its list stood at all
            if (!s.ShowPetMap)
            {
                s.PetMapShowMap = false;
                s.PetMapShowList = false;
            }

            s.PetMapMasterMigrated = true;
        }

        s.ShowPetMap = s.PetMapShowMap || s.PetMapShowList; // no master switch: the pet map is on when its map or its list was added

        if (OverlaysHidden && !OverlayDesigner.Active)
        {
            s.HideOverlays();
        }

        return s;
    }

    /// <summary>The settings exactly as the file has them.</summary>
    /// <summary>
    /// The checklist page ("page:checklist") is no widget any more: it brought the whole window of the checklist and bypassed its on/off switches. Where a dashboard or an
    /// overlay still has it, the small checklist widget ("todo") takes its place (position kept, size of the small widget); one that already has "todo" just loses the page.
    /// </summary>
    private void ReplaceChecklistPage()
    {
        const string old = "page:checklist";
        foreach (DashboardSet set in Dashboards)
        {
            if (set.Widgets.Remove(old, out DashboardPlace? place) && !set.Widgets.ContainsKey("todo"))
            {
                var (w, h) = WidgetKind.SizeOf("todo");
                place.W = w;
                place.H = h;
                set.Widgets["todo"] = place;
            }
        }

        if (WidgetOverlays.Remove(old, out WidgetOverlayPlace? overlay) && !WidgetOverlays.ContainsKey("todo"))
        {
            overlay.Width = null;
            overlay.Height = null;
            WidgetOverlays["todo"] = overlay;
        }
    }

    public static MeterSettings LoadRaw()
    {
        string path = File.Exists(SettingsPath) ? SettingsPath
            : File.Exists(LegacySettingsPath) ? LegacySettingsPath
            : SettingsPath;
        if (File.Exists(path))
        {
            if (TryRead(path) is { } loaded)
            {
                return loaded;
            }

            // A crash or a power cut while it was being written: keep the damaged file beside the others and go back to the copy of the last start.
            if (path == SettingsPath)
            {
                KeepDamaged(path);
                if (File.Exists(BackupPath) && TryRead(BackupPath) is { } restored)
                {
                    RecoveredFromBackup = true;
                    try
                    {
                        File.Copy(BackupPath, SettingsPath, overwrite: true);
                    }
                    catch (IOException)
                    {
                        // the next Save writes it anyway
                    }

                    return restored;
                }
            }
        }

        return new MeterSettings();
    }

    private static MeterSettings? TryRead(string path)
    {
        try
        {
            string text = File.ReadAllText(path);
            return text.Trim().Length == 0 ? null : JsonSerializer.Deserialize<MeterSettings>(text);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void KeepDamaged(string path)
    {
        try
        {
            File.Move(path, Sibling("damaged-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")), overwrite: true);
            foreach (string old in Directory.GetFiles(Path.GetDirectoryName(path)!, "meter-settings.damaged-*.json").OrderByDescending(f => f).Skip(3))
            {
                File.Delete(old); // the three newest are enough
            }
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Written to a file of its own first and put in place at once, so a crash or a power cut never leaves half a file.</summary>
    public void Save()
    {
        OverlayDesigner.RestoreLocks(this); // the designer's "everything unlocked" is a reading, never a value for the file
        bool wasHidden = RestoreHiddenOverlays();
        try
        {
            SaveCore();
        }
        finally
        {
            OverlayDesigner.Override(this);
            if (wasHidden)
            {
                HideOverlays();
            }
        }
    }

    /// <summary>The window mode (the "all overlays" hotkey): while it is on every file read shows the overlays as off, and no write puts that into the file. Which overlays the player keeps is never touched by it.</summary>
    public static bool OverlaysHidden { get; set; }

    private (bool Hotkey, bool Timetable, bool PetMap, bool PetFarm, bool Boss, bool Network, bool BossHp, bool BossCast, bool TargetOfTarget, bool Dummy, bool Assist, bool Loot, bool Craft, bool OwnBars)? _overlaysBeforeHiding;

    /// <summary>Reads the overlays as switched off (the window mode), remembering what the file says.</summary>
    private void HideOverlays()
    {
        _overlaysBeforeHiding = (ShowHotkeyOverlay, ShowTimetable, ShowPetMap, ShowPetFarm, ShowBossOverlay, ShowNetworkOverlay, ShowBossHp, CombatShowBossCast, CombatShowTargetOfTarget, ShowDummyOverlay, ShowAssistOverlay, ShowLootOverlay, ShowCraftOverlay, ShowOwnBars);
        ShowHotkeyOverlay = ShowTimetable = ShowPetMap = ShowPetFarm = ShowBossOverlay = ShowNetworkOverlay = ShowBossHp = CombatShowBossCast = CombatShowTargetOfTarget = ShowDummyOverlay = ShowAssistOverlay = ShowLootOverlay = ShowCraftOverlay = ShowOwnBars = false;
    }

    /// <summary>Puts back what the file said before <see cref="HideOverlays"/> (a switch the player turned on meanwhile stays on); true when it was hidden.</summary>
    private bool RestoreHiddenOverlays()
    {
        if (_overlaysBeforeHiding is not { } real)
        {
            return false;
        }

        ShowHotkeyOverlay |= real.Hotkey;
        ShowTimetable |= real.Timetable;
        ShowPetMap |= real.PetMap;
        ShowPetFarm |= real.PetFarm;
        ShowBossOverlay |= real.Boss;
        ShowNetworkOverlay |= real.Network;
        ShowBossHp |= real.BossHp;
        CombatShowBossCast |= real.BossCast;
        CombatShowTargetOfTarget |= real.TargetOfTarget;
        ShowDummyOverlay |= real.Dummy;
        ShowAssistOverlay |= real.Assist;
        ShowLootOverlay |= real.Loot;
        ShowCraftOverlay |= real.Craft;
        ShowOwnBars |= real.OwnBars;
        _overlaysBeforeHiding = null;
        return true;
    }

    private void SaveCore()
    {
        AudioOutput.DeviceId = AudioDeviceId;
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        string temp = SettingsPath + ".tmp";
        string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        lock (SaveLock)
        {
            // Windows refuses to replace a file another process has open for a moment (virus scanner, cloud sync, a reader), so it is tried again a few times.
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.WriteAllText(temp, json);
                    File.Move(temp, SettingsPath, overwrite: true);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt >= 6)
                    {
                        CrashLog.Write("settings could not be saved", ex);
                        return; // the next Save writes it again; a lost write must never end the meter
                    }

                    Thread.Sleep(50 * attempt);
                }
            }
        }
    }

    private static readonly object SaveLock = new();

    /// <summary>Copies a settings file that reads fine to the backup, once at each start; a damaged file is never copied over a good backup.</summary>
    public static void BackupOnStart()
    {
        try
        {
            if (File.Exists(SettingsPath) && TryRead(SettingsPath) is not null)
            {
                File.Copy(SettingsPath, BackupPath, overwrite: true);
            }
        }
        catch (IOException)
        {
        }
    }

    /// <summary>What a reset leaves alone: the privacy and upload decisions (a reset must never switch an upload on or off), the first-start wizard, the update check and the own character.</summary>
    private static void KeepAcrossReset(MeterSettings from, MeterSettings to)
    {
        to.SetupCompleted = from.SetupCompleted;
        to.PrivacyDecision = from.PrivacyDecision;
        to.PrivacyVersion = from.PrivacyVersion;
        to.AnonymousId = from.AnonymousId;
        to.AutoUploadProfile = from.AutoUploadProfile;
        to.AutoUploadBoss = from.AutoUploadBoss;
        to.UploadOtherPlayersProfiles = from.UploadOtherPlayersProfiles;
        to.ShareLoginWithLegion = from.ShareLoginWithLegion;
        to.LoginShareEligible = from.LoginShareEligible;
        to.ShareNetworkLog = from.ShareNetworkLog;
        to.CheckForUpdates = from.CheckForUpdates;
        to.Aion2CharacterName = from.Aion2CharacterName;
    }

    /// <summary>Puts every setting back to its default except <see cref="KeepAcrossReset"/>; what it replaced is kept for <see cref="UndoReset"/>.</summary>
    public static void ResetToDefaults()
    {
        MeterSettings current = Load();
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(UndoPath, JsonSerializer.Serialize(current, new JsonSerializerOptions { WriteIndented = true }));
        var fresh = new MeterSettings();
        KeepAcrossReset(current, fresh);
        fresh.Save();
    }

    /// <summary>Takes a reset back; false when there is nothing to take back.</summary>
    public static bool UndoReset()
    {
        if (!File.Exists(UndoPath) || TryRead(UndoPath) is not { } before)
        {
            return false;
        }

        before.Save();
        File.Delete(UndoPath);
        return true;
    }
}

/// <summary>What the player chose for one timetable event (see <see cref="MeterSettings.TimetableEvents"/>).</summary>
public sealed class TimetableEventSetting
{
    public bool Show { get; set; } = true;

    /// <summary>The id of the reminder sound (see <see cref="NotifySounds.All"/>); empty = no sound.</summary>
    public string Sound { get; set; } = "";

    /// <summary>0 to 100.</summary>
    public int Volume { get; set; } = 70;

    /// <summary>The voice says the event's name and when it starts (the voice of the boss casts, at the volume above).</summary>
    public bool Speak { get; set; }
}

/// <summary>What the player chose for one world boss (see <see cref="MeterSettings.BossAlerts"/>).</summary>
public sealed class BossAlertSetting
{
    /// <summary>The switch before the boss's name: the boss is on the overlay and plays its sound.</summary>
    public bool Enabled { get; set; }

    /// <summary>The id of the sound (see <see cref="NotifySounds.All"/>); empty = no sound.</summary>
    public string Sound { get; set; } = "chime";

    /// <summary>0 to 100.</summary>
    public int Volume { get; set; } = 60;
}

/// <summary>Place, size and scale of one element of the combat overlay, in the overlay frame's own units (its scaling excluded).</summary>
public sealed class CombatElementLayout
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public double Scale { get; set; } = 1.0;
}

/// <summary>Place and size of one popped-out tool window, in device-independent pixels of the whole desktop (a second monitor has coordinates beyond the first).</summary>
public sealed class PopOutPlace
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }

    /// <summary>The window is to come back at the next start.</summary>
    public bool Open { get; set; }
}

/// <summary>Place and size of one dashboard widget, in pixels of the dashboard.</summary>
public sealed class DashboardPlace
{
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 420;
    public double H { get; set; } = 180;
}

/// <summary>One dashboard: its name and the widgets on it (a widget id: a built-in one, or "page:" and the id of a page of the app) with their places.</summary>
public sealed class DashboardSet
{
    public string Name { get; set; } = "";
    public Dictionary<string, DashboardPlace> Widgets { get; set; } = new();

    /// <summary>The size of the board (the room in the window) the places were made for: a layout of ours grows and shrinks with the window, one somebody arranged keeps its size.
    /// 0 = a layout of a version before 2.15, taken over when it is first shown.</summary>
    public double BoardWidth { get; set; }
    public double BoardHeight { get; set; }
}

/// <summary>Which casts the voice announces, and how loud, in one place (an instance): the same four kinds as the general settings.</summary>
public sealed class PlaceSpeech
{
    public bool OnYou { get; set; } = true;
    public bool OnAll { get; set; }
    public bool LethalYou { get; set; } = true;
    public bool LethalAll { get; set; }
    public int VolumeOnYou { get; set; } = 100;
    public int VolumeOnAll { get; set; } = 100;
    public int VolumeLethalYou { get; set; } = 100;
    public int VolumeLethalAll { get; set; } = 100;

    /// <summary>Writes this choice into the general settings.</summary>
    public void ApplyTo(MeterSettings s)
    {
        s.SpeechOnYou = OnYou; s.SpeechOnAll = OnAll; s.SpeechLethalYou = LethalYou; s.SpeechLethalAll = LethalAll;
        s.SpeechVolumeOnYou = VolumeOnYou; s.SpeechVolumeOnAll = VolumeOnAll; s.SpeechVolumeLethalYou = VolumeLethalYou; s.SpeechVolumeLethalAll = VolumeLethalAll;
    }

    /// <summary>A copy of the general settings (what a place starts from when it gets its own).</summary>
    public static PlaceSpeech Of(MeterSettings s) => new()
    {
        OnYou = s.SpeechOnYou, OnAll = s.SpeechOnAll, LethalYou = s.SpeechLethalYou, LethalAll = s.SpeechLethalAll,
        VolumeOnYou = s.SpeechVolumeOnYou, VolumeOnAll = s.SpeechVolumeOnAll, VolumeLethalYou = s.SpeechVolumeLethalYou, VolumeLethalAll = s.SpeechVolumeLethalAll,
    };
}
