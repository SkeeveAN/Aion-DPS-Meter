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

/// <summary>Moved out of the main window: Overlays.</summary>
internal sealed class OverlayService
{
    private readonly AppCore _h;

    public OverlayService(AppCore host) => _h = host;

    internal bool _gameGateOpen = true;

    internal int _cubeMapArrivals = -1;

    internal DateTime _gateSettingsAt = DateTime.MinValue;

    internal MeterSettings _gateSettings = new();

    /// <summary>The features the restricted mode takes away are only started while it is not on; the others are always there.</summary>
    internal void EnsureRestrictableControllers()
    {
        if (PrivacyConsent.Restricted)
        {
            return;
        }

        _h._worldBoss ??= new WorldBossController();
        _h._assist ??= new AssistController(() => _h._liveSource?.Entities as Aion2.Aion2EntityDirectory);
        _h._dummy ??= new DummyTestController(() => _h._liveSource?.Entities as Aion2.Aion2EntityDirectory);
        _h._combat ??= new CombatOverlayController(() => _h._source?.Entities as Aion2.Aion2EntityDirectory, _h.MeterRows.BossHpCheck, () => _h._lastZoneSeen);
    }

    /// <summary>Shows or hides what the restricted mode removes, and starts or stops the features that go with it. Called at the start, after the first-start wizard and whenever the answer changes.</summary>
    internal void ApplyPrivacyRestrictions()
    {
        bool restricted = PrivacyConsent.Restricted;
        if (restricted)
        {
            if (_h._mode != AppCore.MeterMode.Damage)
            {
                _h.SetMode(AppCore.MeterMode.Damage, save: false);
            }
        }
        else
        {
            _ = _h.TrayUpdates.RefreshTwitchDropsBadge();
        }

        if (restricted)
        {
            _h.Hub._toolsWindow?.Close();
            _h._hubForceClose = true;
            _h.Hub._hubWindow?.Close();
            _h._hubForceClose = false;
            _h._worldBoss?.Dispose();
            _h._worldBoss = null;
            _h._assist?.Dispose();
            _h._assist = null;
            _h._dummy?.Dispose();
            _h._dummy = null;
            _h._combat?.Dispose();
            _h._combat = null;
            _h._petMapController?.Dispose();
            _h._petMapController = null;
            _h._petFarmController?.Dispose();
            _h._petFarmController = null;
            _h._petFarm?.Hide();
        }
        else if (!AppCore.Headless)
        {
            EnsureRestrictableControllers();
            ApplyPetFarm(MeterSettings.Load());
        }

        _h.Uploads.RefreshUploadAvailability();
    }

    /// <summary>
    /// What a global hotkey (see GlobalHotkeys) does. They replace the in-game chat commands, which
    /// cannot work: Aion 2's chat is not readable from the network stream.
    /// </summary>
    internal void OnHotkeyPressed(HotkeyAction action)
    {
        if (ToolSwitch.OfHotkey(action) is { } hotkeyTool && !ToolSwitch.IsOn(MeterSettings.Load(), hotkeyTool))
        {
            return; // the tool is switched off
        }

        switch (action)
        {
            case HotkeyAction.ToggleHideUi:
                _h.Hub.ToggleHubVisible();
                break;
            case HotkeyAction.TogglePause:
                _h.SetPaused(!_h._paused);
                break;
            case HotkeyAction.CopyDamageRanking:
                _h.Copying.CopyChatLineChunk(_h.Copying.BuildModeCopyText(), "No damage has been recorded yet.");
                break;
            case HotkeyAction.ClearDamage:
                _h.ClearDamageData();
                break;
            case HotkeyAction.ToggleTimetable:
                ToggleTimetable();
                break;
            case HotkeyAction.TogglePetMap:
                TogglePetMap();
                break;
            case HotkeyAction.ToggleHotkeyOverlay:
                ToggleHotkeyOverlay();
                break;
            case HotkeyAction.ToggleAllOverlays:
                ToggleAllOverlays();
                break;
            case HotkeyAction.ToggleOverlayDesigner:
                _h.Hub.ToggleOverlayDesigner();
                break;
            case HotkeyAction.ToggleNetworkOverlay:
                ToggleNetworkOverlay();
                break;
            case HotkeyAction.ToggleCombatOverlay:
                ToggleCombatOverlay();
                break;
            case HotkeyAction.ToggleAssistOverlay:
                ToggleAssistOverlay();
                break;
            case HotkeyAction.ToggleLootOverlay:
                ToggleLootOverlay();
                break;
            case HotkeyAction.ToggleCraftOverlay:
                ToggleCraftOverlay();
                break;
            case HotkeyAction.ToggleWorldBossOverlay:
                ToggleWorldBossOverlay();
                break;
            case HotkeyAction.TogglePetArrows:
                TogglePetArrows();
                break;
            case HotkeyAction.ToggleGatherArrows:
                ToggleGatherArrows();
                break;
            case HotkeyAction.NextMode:
                _h.NextMode();
                break;
            case HotkeyAction.UploadBoss:
                _h.Uploads.OnUploadCurrentBossClicked(_h, new RoutedEventArgs());
                break;
        }
    }

    /// <summary>(Re-)registers the hotkeys from the settings; a combination another program already
    /// owns is reported on the status line.</summary>
    internal void ApplyHotkeys(MeterSettings settings)
    {
        if (_h._hotkeys is null)
        {
            return;
        }

        // only these are left: overlay designer, overlays shown / hidden (the app goes away and the overlays stand, or the app is back and they are gone), pause, clear, upload, copy
        var failed = _h._hotkeys.Apply(new Dictionary<HotkeyAction, HotkeyBinding>
        {
            [HotkeyAction.ToggleOverlayDesigner] = HotkeyBinding.Parse(settings.HotkeyDesigner),
            [HotkeyAction.ToggleAllOverlays] = HotkeyBinding.Parse(settings.HotkeyAllOverlays),
            [HotkeyAction.TogglePause] = HotkeyBinding.Parse(settings.HotkeyPause),
            [HotkeyAction.ClearDamage] = HotkeyBinding.Parse(settings.HotkeyClear),
            [HotkeyAction.UploadBoss] = HotkeyBinding.Parse(settings.HotkeyUploadBoss),
            [HotkeyAction.CopyDamageRanking] = HotkeyBinding.Parse(settings.HotkeyCopyDamage),
        });
        if (failed.Count > 0)
        {
            _h.Uploads.ShowUploadStatus("Hotkey already in use by another program: " + string.Join(", ", failed));
        }
    }

    /// <summary>
    /// A Hidden Cube comes into range while the pet map module is switched off: the map (and the arrival chime) come all the same, as the cube's switch says ("show the map when a cube appears";
    /// Stacy's idea, her fork 17 October 2026). With the module on its own controller notices the cube.
    /// </summary>
    internal void PollCubeMap()
    {
        if (AppCore.Headless || _h._source?.Entities is not Aion2EntityDirectory directory)
        {
            return;
        }

        int before = _cubeMapArrivals;
        _cubeMapArrivals = directory.CubeArrivals;
        if (before < 0 || _cubeMapArrivals <= before || _h._petMapController is not null || PrivacyConsent.Restricted)
        {
            return;
        }

        MeterSettings settings = MeterSettings.Load();
        if (settings.ShowPetMap || !settings.ShowMapOnCube || !(settings.PetMapGatherItems.Contains("Hidden Cube") || settings.PetMapGatherItems.Contains(Aion2EntityDirectory.LargeCubeKey)))
        {
            return;
        }

        _h._petMapController = new PetMapController(() => _h._source?.Entities as Aion2EntityDirectory);
        _h._petMapController.ApplyLocked(settings.PetFarmLocked);
        _h._petMapController.OnCubeArrived(settings);
    }

    /// <summary>Builds the hotkey overlay from the settings (startup, after Settings); whether it is on screen right now is up to <see cref="OnGateTick"/>.</summary>
    internal void ApplyHotkeyOverlay(MeterSettings settings)
    {
        if (AppCore.Headless)
        {
            return;
        }

        if (!settings.ShowHotkeyOverlay)
        {
            _h._hotkeyOverlay?.ShowOverlay(false);
            return;
        }

        _h._hotkeyOverlay ??= new HotkeyOverlayWindow();
        _h._hotkeyOverlay.ApplyLocked(settings.HotkeyOverlayLocked ?? settings.PetFarmLocked);
        _h._hotkeyOverlay.Render(HotkeyOverlayWindow.RowsOf(settings));
        OnGateTick();
    }

    /// <summary>A few times a second: the hotkey overlay and the DPS overlay (Hide UI) are on screen only while the game is in front
    /// (the hotkey overlay also while the overlays are unlocked, so it can be placed).</summary>
    internal void OnGateTick()
    {
        bool inGame = GameWindow.ForegroundIsGameOrSelf();
        if (inGame != _gameGateOpen)
        {
            _gameGateOpen = inGame;
        }

        if ((DateTime.UtcNow - _gateSettingsAt).TotalSeconds >= 1)
        {
            _gateSettingsAt = DateTime.UtcNow;
            _gateSettings = MeterSettings.Load();
        }

        var s = _gateSettings;
        // locked, the timetable steps aside like the other overlays: not while the game is behind another program or a game menu is open
        _h._timetable?.ApplyGate(!s.TimetableLocked || GameWindow.ForegroundClientArea() is not null);
        if (_h._hotkeyOverlay is null)
        {
            return;
        }

        _h._hotkeyOverlay.ApplyLockedIfChanged(s.HotkeyOverlayLocked ?? s.PetFarmLocked);
        _h._hotkeyOverlay.ShowOverlay(s.ShowHotkeyOverlay && (!(s.HotkeyOverlayLocked ?? s.PetFarmLocked) || GameWindow.ForegroundClientArea() is not null));
    }

    /// <summary>Shows or hides the timetable overlay as Settings say (startup, after Settings, hotkey).</summary>
    internal void ApplyTimetable(MeterSettings settings)
    {
        if (AppCore.Headless)
        {
            return;
        }

        if (!settings.ShowTimetable)
        {
            _h._timetable?.Hide();
            return;
        }

        _h._timetable ??= new TimetableWindow();
        _h._timetable.ApplyLookahead(settings.TimetableLookaheadMinutes);
        _h._timetable.ApplyLockedIfChanged(settings.TimetableLocked);
        _h._timetable.ShowOverlay(true); // shows it when it is hidden; the opacity, colour and text opacity are read again every couple of seconds
        _h._timetable.Refresh();
    }

    /// <summary>Starts or stops the pet farming overlay as Settings say (see PetFarmWindow).</summary>
    internal void ApplyPetFarm(MeterSettings settings)
    {
        if (AppCore.Headless)
        {
            return;
        }

        if (PrivacyConsent.Restricted)
        {
            return; // no pet map and no pet farm in the restricted mode (ApplyPrivacyRestrictions has stopped them)
        }

        _h._petMapController?.ClearCubeOverride(); // the settings were applied: a map shown for a cube goes back to what they say
        // the pet map (with its list) has its own switch
        if (settings.ShowPetMap || settings.ShowShopPets)
        {
            _h._petMapController ??= new PetMapController(() => _h._source?.Entities as Aion2EntityDirectory);
            _h._petMapController.ApplyLocked(settings.PetFarmLocked);
        }
        else if (_h._petMapController is not null && !_h._petMapController.HasViews)
        {
            _h._petMapController.Dispose();
            _h._petMapController = null;
        }

        if (!settings.ShowPetFarm)
        {
            _h._petFarmController?.Dispose();
            _h._petFarmController = null;
            _h._petFarm?.Hide();
            return;
        }

        _h._petFarm ??= new PetFarmWindow();
        _h._petFarm.Relock(settings.PetInfoLocked);
        _h._petFarmController ??= new PetFarmController(_h._petFarm, () => _h._source?.Entities as Aion2EntityDirectory);
    }

    internal void TogglePetMap()
    {
        var settings = MeterSettings.Load();
        settings.PetMapShowMap = settings.PetMapShowList = !settings.ShowPetMap;
        settings.Save();
        ApplyPetFarm(settings);
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    internal void ToggleTimetable()
    {
        var settings = MeterSettings.Load();
        settings.ShowTimetable = !(_h._timetable?.IsVisible ?? false);
        settings.Save();
        ApplyTimetable(settings);
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    internal void ToggleHotkeyOverlay()
    {
        var settings = MeterSettings.Load();
        settings.ShowHotkeyOverlay = !settings.ShowHotkeyOverlay;
        settings.Save();
        ApplyHotkeyOverlay(settings);
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    /// <summary>The map controller reads the settings every second, so the switch is all it takes.</summary>
    internal void TogglePetArrows()
    {
        var settings = MeterSettings.Load();
        settings.ShowPetArrows = !settings.ShowPetArrows;
        settings.Save();
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    internal void ToggleGatherArrows()
    {
        var settings = MeterSettings.Load();
        settings.ShowGatherArrows = !settings.ShowGatherArrows;
        settings.Save();
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    /// <summary>The world boss controller reads the settings every second, so the switch is all it takes.</summary>
    internal void ToggleWorldBossOverlay()
    {
        var settings = MeterSettings.Load();
        settings.ShowBossOverlay = !settings.ShowBossOverlay;
        settings.Save();
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    /// <summary>The network controller reads the settings every second, so the switch is all it takes.</summary>
    internal void ToggleNetworkOverlay()
    {
        var settings = MeterSettings.Load();
        settings.ShowNetworkOverlay = !settings.ShowNetworkOverlay;
        settings.Save();
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    /// <summary>The assist controller reads the settings every second, so the switch is all it takes.</summary>
    internal void ToggleAssistOverlay()
    {
        var settings = MeterSettings.Load();
        settings.ShowAssistOverlay = !settings.ShowAssistOverlay;
        settings.Save();
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    /// <summary>The loot controller reads the settings every second, so the switch is all it takes.</summary>
    internal void ToggleLootOverlay()
    {
        var settings = MeterSettings.Load();
        settings.ShowLootOverlay = !settings.ShowLootOverlay;
        settings.Save();
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    /// <summary>The crafting controller reads the settings every second, so the switch is all it takes.</summary>
    internal void ToggleCraftOverlay()
    {
        var settings = MeterSettings.Load();
        settings.ShowCraftOverlay = !settings.ShowCraftOverlay;
        settings.Save();
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    /// <summary>The combat controller reads the settings every second, so the switch is all it takes.</summary>
    internal void ToggleCombatOverlay()
    {
        var settings = MeterSettings.Load();
        settings.ShowBossHp = settings.CombatShowBossCast = settings.CombatShowTargetOfTarget = !settings.CombatOverlayAny;
        settings.Save();
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }

    /// <summary>
    /// The one hotkey for the overlays: shown - the app goes away and the overlays stand; hidden - the app is back and every overlay is gone. Which overlays are on is never
    /// changed by it (the switches stay as the player set them, the designer's "hide" included): while the window mode is on, every read of the settings shows them as off
    /// (<see cref="MeterSettings.OverlaysHidden"/>) and no write puts that into the file.
    /// </summary>
    internal void ToggleAllOverlays()
    {
        _h.Hub._overlayMode = !_h.Hub._overlayMode;
        bool windowMode = !_h.Hub._overlayMode;
        MeterSettings.OverlaysHidden = windowMode;
        WidgetKind.OverlaysHidden = windowMode; // the widget overlays belong to it as well
        if (windowMode)
        {
            if (_h.Hub._hubWindow is { } shown)
            {
                shown.Show();
                shown.WindowState = WindowState.Normal;
                shown.Activate();
            }
        }
        else if (_h.Hub._hubWindow is { } away)
        {
            // minimized, not hidden: the button stays in the taskbar, and a click on it brings the window back
            away.WindowState = WindowState.Minimized;
        }

        var settings = MeterSettings.Load();
        ApplyHotkeyOverlay(settings);
        ApplyTimetable(settings);
        ApplyPetFarm(settings);
        _h._widgetOverlays?.Tick();
        _h.Hub._settingsWindow?.SyncOverlaySwitches(settings);
    }
}
