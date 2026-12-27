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

public partial class AppCore
{
    /// <summary>The name of the local character once the capture has recognised it (the first-start wizard shows it live), else null.</summary>
    internal string? RecognisedCharacterName() =>
        _liveSource?.Entities is Aion2.Aion2EntityDirectory directory && directory.LocalPlayerId >= 0 ? directory.NameFor(directory.LocalPlayerId) : null;

    /// <summary>Without the Npcap driver the meter sees no game traffic at all (no damage, no pet info): says so at the start and offers the download page.</summary>
    internal void AskForNpcapIfMissing()
    {
        if (Aion2.Capture.NpcapAvailability.Detect().IsInstalled)
        {
            return;
        }

        var loc = LocalizationManager.Instance;
        if (ThemedMessageBox.Show(OwnerWindow, loc["Npcap.Missing.Text"], loc["Npcap.Missing.Title"], MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            try
            {
                Process.Start(new ProcessStartInfo(Aion2.Capture.NpcapAvailability.DownloadUrl) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
            }
        }
    }

    /// <summary>Re-reads the display settings - called once at startup and again after Settings is saved.</summary>
    internal void RefreshCharacterSettings(MeterSettings settings)
    {
        _showShareBars = settings.ShowShareBars;
        _showDamageTaken = settings.ShowDamageTaken;
        _showCombatPower = settings.ShowCombatPower;
        _showDummyStrangers = settings.ShowDummyStrangers;
        _showBossHp = settings.ShowBossHp;
        _autoBossView = settings.AutoBossView;
        _autoBossAfterDeath = TimeSpan.FromSeconds(Math.Clamp(settings.AutoBossSeconds, 0, 600));
        // the look "Own" reshapes the rows of the whole meter, so it is on as soon as the overlay or the widget uses it
        _ownLook = string.Equals(settings.OverlayStyle, "Own", StringComparison.OrdinalIgnoreCase) || string.Equals(settings.WidgetStyleNow, "Own", StringComparison.OrdinalIgnoreCase);
        _ownClickThrough = settings.OwnClickThrough;
        MeterRows.ApplyOwnLook(settings);
        // Both overlay looks paint their dark backgrounds with this brush (DynamicResource); the
        // theme's own is the same colour at 60 %.
        double opacity = Math.Clamp(double.IsFinite(settings.OverlayOpacity) ? settings.OverlayOpacity : 0.6, 0.2, 1.0);
        var overlayBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(opacity * 255), 0, 0, 0));
        overlayBrush.Freeze();
    }

    /// <summary>Swaps the combat source. Handlers are subscribed once per source - the source
    /// itself forwards from whatever capture it currently holds, so swapping
    /// the capture underneath never needs this window to re-subscribe.</summary>
    internal void ReplaceSource(ICombatSource? source)
    {
        _source?.Dispose();
        _source = source;
        if (source is null)
        {
            return;
        }

        source.StatusChanged += OnSourceStatusChanged;
        source.Start();
    }

    /// <summary>Only states the user can act on reach the status line; "connected" is the normal
    /// case and needs no announcement. Marshalled because a capture-based source reports from its
    /// own thread.</summary>
    internal void OnSourceStatusChanged(SourceStatus status)
    {
        // "Connected" is normally silent; the Aion 2 source's live counters (frames/events) are the
        // one exception, since they are how a stalled capture is told apart from a stalled decoder.
        _sourceState = status.State;
        bool aion2Counters = status.State == SourceState.Connected && _source is Aion2PacketCombatSource;
        if (status.State is not (SourceState.Waiting or SourceState.Error) && !aion2Counters)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(() => Uploads.ShowUploadStatus(status.Message)));
    }

    /// <summary>
    /// Wires up the SearchableComboBox template's PART_SearchBox - has to wait for the real
    /// visual tree (Loaded), since a ComboBox's template isn't materialized yet at construction
    /// time and Template.FindName needs it to be. Clearing the search text on every DropDownOpened
    /// (not just once here) is what keeps a stale search from an earlier session hiding the target
    /// the user wants next time they open the list.
    /// </summary>
    internal void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        LocalizationManager.Instance.PropertyChanged += (_, _) => Hub.OnLanguageChangedForHub();

        // the program starts with the interface (hub); this window (it carries the capture and the overlays) is never seen
        if (!Headless)
        {
            _hubIsMain = true;
            Hub.OnOpenHubClicked(this, new RoutedEventArgs());
        }


        MobBossFilter.ApplyTemplate();
        _mobBossSearchBox = MobBossFilter.Template.FindName("PART_SearchBox", MobBossFilter) as TextBox;
        if (_mobBossSearchBox is null)
        {
            return;
        }

        _mobBossSearchBox.TextChanged += (_, _) => TargetPicker.ApplyMobBossSearchFilter();
        MobBossFilter.DropDownOpened += (_, _) =>
        {
            _mobBossSearchBox.Text = "";
            // BeginInvoke, not a direct call: the popup's own content isn't reliably focusable
            // yet at the instant DropDownOpened fires (same class of timing issue as focusing
            // anything else inside a just-opened Popup) -- Input priority runs it right after the
            // popup finishes opening, not on some arbitrary later frame.
            Dispatcher.BeginInvoke(() => _mobBossSearchBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        };
    }

    /// <summary>Shared by the toolbar Pause/Resume button and the pause hotkey.</summary>
    internal void SetPaused(bool paused)
    {
        if (_paused == paused)
        {
            return;
        }

        _paused = paused;
        PausedChanged?.Invoke();
    }

    /// <summary>The counting was paused or goes on: the damage list shows it in large letters.</summary>
    internal event Action? PausedChanged;

    /// <summary>The login data and the counters are written to the history database as a log of changes (see <see cref="GameLog"/>), a moment after each change.</summary>
    internal void StartGameLog()
    {
        if (_gameLogOn || Headless)
        {
            return;
        }

        _gameLogOn = true;
        var wait = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        bool characters = true, bosses = true;
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            bool c = characters, b = bosses;
            characters = bosses = false;
            _ = Task.Run(() =>
            {
                if (c)
                {
                    GameLog.WriteCharacters();
                }

                if (b)
                {
                    GameLog.WriteBosses();
                }
            });
        };
        Aion2Tickets.Changed += () => Dispatcher.BeginInvoke(new Action(() => { characters = true; wait.Stop(); wait.Start(); }));
        Aion2FieldBosses.Changed += () => Dispatcher.BeginInvoke(new Action(() => { bosses = true; wait.Stop(); wait.Start(); }));
        wait.Start(); // once at the start

        // the Kinah/AP ledger: its frames are queued by the decoder, a tick of the shared timer works them off on a worker thread
        Aion2Ledger.Enabled = true;
        var wallet = new SharedTimer { Interval = TimeSpan.FromSeconds(1) };
        wallet.Tick += (_, _) => Aion2Ledger.Pump(() => _liveSource?.Entities is Aion2EntityDirectory d && d.LocalCharacter is { } me ? (me.Name, me.ServerId, me.ReceivedAt) : null);
        wallet.Start();

        // a look at the own character (gear score, combat power, worn pieces, Daevanion boards) every minute; the log keeps it when something differs
        var look = new SharedTimer { Interval = TimeSpan.FromSeconds(60) };
        look.Tick += (_, _) => WriteCharacterSnapshot();
        look.Start();
        Dispatcher.BeginInvoke(new Action(WriteCharacterSnapshot), DispatcherPriority.ApplicationIdle);
    }

    internal void WriteCharacterSnapshot()
    {
        if (_liveSource?.Entities is not Aion2EntityDirectory directory || directory.LocalCharacter is not { } me)
        {
            return;
        }

        string equip = string.Concat(directory.LocalEquipment.OrderBy(i => i.SlotIndex).Select(i => $"{i.SlotIndex}:{i.ItemId}:{i.Enchant};"));
        string boards = string.Concat(directory.LocalDaevanion.OrderBy(b => b.BoardId).Select(b => $"{b.BoardId}:{b.NodeIds.Count};"));
        int itemLevel = Aion2Tickets.Snapshot().FirstOrDefault(c => string.Equals(c.Name, me.Name, StringComparison.OrdinalIgnoreCase))?.ItemLevel ?? 0;
        int power = directory.CombatPowerOfName(me.Name) ?? 0;
        Aion2Tickets.NoteCombatPower(me.Name, power);
        _ = Task.Run(() => GameLog.WriteSnapshot(me.Name, me.ServerId, itemLevel, power, equip, boards));
    }

    /// <summary>The game is on when the capture is connected and its frames still come (a closed game leaves the capture connected, but silent).</summary>
    internal bool GameIsRunning()
    {
        if (_sourceState != SourceState.Connected || (_liveSource ?? _source) is not Aion2PacketCombatSource packet)
        {
            return false;
        }

        long frames = packet.Counters()?.Frames ?? 0;
        DateTime now = DateTime.UtcNow;
        if (frames != _hubFrames)
        {
            _hubFrames = frames;
            _hubFramesAt = now;
        }

        return now - _hubFramesAt < TimeSpan.FromSeconds(15);
    }

    internal static SolidColorBrush ModeBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    internal void SetMode(MeterMode mode, bool save = true)
    {
        if (PrivacyConsent.Restricted && mode != MeterMode.Damage)
        {
            return; // the restricted mode shows the damage list only
        }

        _mode = mode;
        RefreshRows();
        WidgetKind.RaiseMeterModeChanged();
        if (save && !Headless)
        {
            var settings = MeterSettings.Load();
            settings.LastMode = mode.ToString();
            settings.Save();
        }
    }


}
