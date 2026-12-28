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

/// <summary>Moved out of the main window: Stream.</summary>
internal sealed class StreamService
{
    private readonly AppCore _h;

    public StreamService(AppCore host) => _h = host;

    internal string _streamLast = "";

    internal MeterSettings _streamSettings = new();

    /// <summary>Four times a second: starts, stops or restarts the server as the settings say, and sends the state when it changed - only while a browser source is connected.</summary>
    internal void StreamTick()
    {
        if (AppCore.Headless)
        {
            return;
        }

        if ((DateTime.UtcNow - _h.Hub._streamSettingsAt).TotalSeconds >= 1)
        {
            _h.Hub._streamSettingsAt = DateTime.UtcNow;
            _streamSettings = MeterSettings.Load();
            if (_streamSettings.StreamOverlayOn && _streamSettings.StreamOverlayKey.Length == 0)
            {
                _streamSettings.StreamOverlayKey = Streaming.StreamOverlayServer.NewKey();
                var onDisk = MeterSettings.Load();
                onDisk.StreamOverlayKey = _streamSettings.StreamOverlayKey;
                onDisk.Save();
            }

            bool wanted = _streamSettings.StreamOverlayOn;
            if (!wanted)
            {
                _h._streamServer?.Dispose();
                _h._streamServer = null;
            }
            else if (_h._streamServer is null || !_h._streamServer.Running || _h._streamServer.Url?.Contains("/" + _streamSettings.StreamOverlayKey + "/") != true
                || _h._streamServer.Network != _streamSettings.StreamOverlayNetwork
                || _h._streamServer.Port != Math.Clamp(_streamSettings.StreamOverlayPort, 1024, 65000) && !_h._streamServer.Running)
            {
                _h._streamServer?.Dispose();
                _h._streamServer = new Streaming.StreamOverlayServer();
                int port = Math.Clamp(_streamSettings.StreamOverlayPort, 1024, 65000);
                if (!_h._streamServer.Start(port, _streamSettings.StreamOverlayKey, _streamSettings.StreamOverlayNetwork))
                {
                    _h.Uploads.ShowUploadStatus(LocalizationManager.Instance["Stream.NoPort"]);
                    _h._streamServer.Dispose();
                    _h._streamServer = null;
                }
            }
        }

        if (_h._streamServer is not { Running: true, ClientCount: > 0 })
        {
            return;
        }

        string json = BuildStreamState(_streamSettings.StreamShowNames);
        if (json != _streamLast)
        {
            _streamLast = json;
            _h._streamServer.Publish(json);
        }
    }

    /// <summary>What the browser source draws now: the rows as the current view shows them, and the boss's health.</summary>
    internal string BuildStreamState(bool showNames)
    {
        var ordered = _h._rows.OrderBy(r => r.Rank > 0 ? r.Rank : int.MaxValue).ThenByDescending(r => r.Damage).ToList();
        string label;
        string[] headers;
        Func<PlayerRow, (string[] Cells, string? Sub)> cells;
        switch (_h._mode)
        {
            case AppCore.MeterMode.Heal:
                (label, headers) = ("HEAL", new[] { "HPS", "HEAL", "%" });
                cells = r => (new[] { r.DpsCompact, r.DamageCompact, r.ShareDisplay }, null);
                break;
            case AppCore.MeterMode.Taken:
                (label, headers) = ("TAKEN", new[] { "DTPS", "TAKEN", "%" });
                cells = r => (new[] { r.DpsCompact, r.DamageCompact, r.ShareDisplay }, null);
                break;
            case AppCore.MeterMode.All:
                (label, headers) = ("ALL", new[] { "↓", "+", "DMG" });
                cells = r => (new[] { r.TakenCompact, r.HealCompact, r.DamageCompact }, null);
                break;
            case AppCore.MeterMode.AllCompact:
                (label, headers) = ("ALL+", new[] { "DPS", "DMG" });
                cells = r => (new[] { r.DpsCompact, r.DamageCompact }, $"↓ {r.TakenCompact}  + {r.HealCompact}");
                break;
            default:
                (label, headers) = ("DMG", new[] { "DPS", "DMG", "%" });
                cells = r => (new[] { r.DpsCompact, r.DamageCompact, r.ShareDisplay }, null);
                break;
        }

        var rows = ordered.Select(r =>
        {
            var (values, sub) = cells(r);
            return new Streaming.StreamRowData(r.Rank, r.ShownName, r.ClassName, r.FillPercent / 100.0, _h._source?.Entities.IsLocalPlayer(r.ObjectId) == true, values, sub);
        }).ToList();
        return Streaming.StreamSnapshot.ToJson(label, headers, showNames ? rows : Streaming.StreamSnapshot.HideNames(rows, cls => Data.ClassCatalog.DisplayName(cls, LocalizationManager.Instance.Language)), BuildStreamBoss(), 8);
    }

    internal Streaming.StreamBoss? BuildStreamBoss()
    {
        if (_h._selectedTargetId is not int targetId
            || _h._source?.Entities is not Aion2.Aion2EntityDirectory directory || directory.IsKnownPlayer(targetId))
        {
            return null;
        }

        var onTarget = _h.MeterRows._lastShownHits.Where(ev => ev.TargetObjectId == targetId).ToList();
        long highest = directory.HitPoints.HighestSeen(targetId) ?? 0;
        if (onTarget.Count == 0 || highest <= 0)
        {
            return null;
        }

        var samples = directory.HitPoints.SamplesAround(targetId, onTarget.Min(h => h.Timestamp), onTarget.Max(h => h.Timestamp));
        if (samples.Count == 0)
        {
            return null;
        }

        long hp = samples[^1].Hp;
        double percent = 100.0 * hp / highest;
        string name = _h._targetNames.TryGetValue(targetId, out string? known) ? known : _h.MeterRows.ResolveDisplayName(targetId);
        return new Streaming.StreamBoss(ShownNames.Of(name), percent, $"{PlayerRow.Compact(hp)} / {PlayerRow.Compact(highest)} · {percent.ToString("0", CultureInfo.InvariantCulture)}%");
    }

    /// <summary>The link for the browser source, on the clipboard.</summary>
    internal void CopyStreamLink()
    {
        var loc = LocalizationManager.Instance;
        if (_h._streamServer?.Url is not string url)
        {
            _h.Uploads.ShowUploadStatus(loc["Stream.NotRunning"]);
            return;
        }

        try
        {
            Clipboard.SetText(url);
            _h.Uploads.ShowUploadStatus(loc["Stream.LinkCopied"]);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            _h.Uploads.ShowUploadStatus(url); // the clipboard was busy: the link itself is shown instead
        }
    }
}
