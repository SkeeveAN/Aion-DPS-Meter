using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AionDPS.Aion2.Capture;

namespace AionDPS.Ui;

/// <summary>The lines the network overlay can show (the ids are what <see cref="MeterSettings.NetworkOverlayHidden"/> keeps) and how they read.</summary>
public static class NetworkOverlayRows
{
    public static readonly string[] Ids = { "server", "ping", "jitter", "traffic", "loss", "stalls", "gateway", "internet", "connection", "load" };

    private static readonly Color Good = Color.FromRgb(0x5B, 0xD0, 0x7A);
    private static readonly Color Warn = Color.FromRgb(0xFF, 0xD2, 0x7A);
    private static readonly Color Bad = Color.FromRgb(0xFF, 0x6B, 0x6B);
    private static readonly Color Neutral = Color.FromRgb(0xDD, 0xE6, 0xEC);

    /// <summary>Values as they look in a game session (the measurements of a real session: a ping around 40 ms on the EU server, no loss), for a view or a frame to place without a connection.</summary>
    public static NetworkSnapshot Sample() => new(true, "193.202.112.97:13328", TimeSpan.FromMinutes(47), 1, 0, 38, 41, 33, 62, 4.2, 12.4, 1.8, 41, 160, 0, 0, TimeSpan.FromMilliseconds(120),
        0, 0, 0, 0, null, null, null, new NetworkProbeSnapshot(true, "192.168.160.253", 1, 0, 60, 14, 0, 60));

    private static string Num(double value, string format = "0.#") => value.ToString(format, CultureInfo.CurrentCulture);

    private static Color PingColor(double ms) => ms < 60 ? Good : ms < 120 ? Warn : Bad;

    /// <summary>Every line with its id, shown or not (the page of the tool lists them all, with a switch each for the overlay and the widget).</summary>
    public static List<(string Id, string Label, string Value, Color Color)> All(NetworkSnapshot s)
    {
        var rows = Of(s, Array.Empty<string>());
        var list = new List<(string, string, string, Color)>();
        for (int i = 0; i < rows.Count && i < Ids.Length; i++)
        {
            list.Add((Ids[i], rows[i].Label, rows[i].Value, rows[i].Color));
        }

        return list;
    }

    /// <summary>The lines to show now: label, value and the colour of the value.</summary>
    public static List<(string Label, string Value, Color Color)> Of(NetworkSnapshot s, ICollection<string> hidden)
    {
        var loc = LocalizationManager.Instance;
        var rows = new List<(string, string, Color)>();
        bool Shown(string id) => !hidden.Contains(id);
        string Label(string id) => loc["Network.Row." + id];

        if (Shown("server"))
        {
            rows.Add((Label("server"), s.Server ?? loc["Network.Waiting"], Neutral));
        }

        if (!s.Connected)
        {
            if (!Shown("server"))
            {
                rows.Add((Label("connection"), loc["Network.Waiting"], Warn));
            }

            return rows;
        }

        if (Shown("ping"))
        {
            rows.Add(s.PingMs is { } ping
                ? (Label("ping"), $"{TimeText.Milliseconds(Num(ping, "0"))}  ({string.Format(loc["Network.Ping.Detail"], Num(s.PingAverageMs ?? ping, "0"), Num(s.PingMinMs ?? ping, "0"), Num(s.PingMaxMs ?? ping, "0"))})", PingColor(ping))
                : (Label("ping"), "…", Neutral));
        }

        if (Shown("jitter"))
        {
            rows.Add(s.JitterMs is { } jitter
                ? (Label("jitter"), TimeText.Milliseconds(Num(jitter)), jitter < 10 ? Good : jitter < 30 ? Warn : Bad)
                : (Label("jitter"), "…", Neutral));
        }

        if (Shown("traffic"))
        {
            rows.Add((Label("traffic"), $"{string.Format(loc["Network.Traffic.Value"], Num(s.DownKBps), Num(s.UpKBps))}  ({string.Format(loc["Network.Traffic.Peak"], Num(s.DownPeakKBps, "0"))})", Neutral));
        }

        if (Shown("loss"))
        {
            int bad = s.Retransmissions + s.Gaps;
            rows.Add((Label("loss"), string.Format(loc["Network.Loss.Value"], s.Retransmissions, s.Gaps), bad == 0 ? Good : bad <= 5 ? Warn : Bad));
        }

        if (Shown("stalls"))
        {
            if (s.StallCount == 0)
            {
                rows.Add((Label("stalls"), loc["Network.Stalls.None"], Good));
            }
            else
            {
                string cause = s.LastStallVerdict is { } v ? " · " + loc["Network.Stalls.Cause." + v] : "";
                bool recent = s.SinceLastStall is { } ago && ago.TotalSeconds < 120;
                rows.Add((Label("stalls"), string.Format(loc["Network.Stalls.Value"], s.StallCount, Num(s.LongestStallSeconds), TimeText.Duration(s.SinceLastStall ?? TimeSpan.Zero)) + cause, recent ? Bad : Warn));
            }
        }

        if (Shown("gateway"))
        {
            rows.Add(ProbeRow(Label("gateway"), s.Probe.Running && s.Probe.Gateway is not null, s.Probe.GatewayMs, s.Probe.GatewayLost, s.Probe.GatewayProbes, s.Probe.Gateway));
        }

        if (Shown("internet"))
        {
            rows.Add(ProbeRow(Label("internet"), s.Probe.Running, s.Probe.InternetMs, s.Probe.InternetLost, s.Probe.InternetProbes, null));
        }

        if (Shown("connection"))
        {
            bool stalled = s.SinceLastData is { } since && since.TotalSeconds >= 2;
            string text = stalled
                ? string.Format(loc["Network.Connection.Stalled"], (int)s.SinceLastData!.Value.TotalSeconds)
                : string.Format(loc["Network.Connection.Online"], TimeText.Duration(s.Uptime ?? TimeSpan.Zero));
            if (s.Switches > 0)
            {
                text += " · " + string.Format(loc["Network.Connection.Switches"], s.Switches);
            }

            if (s.Reconnects > 0)
            {
                text += " · " + string.Format(loc["Network.Connection.Reconnects"], s.Reconnects);
            }

            if (s.UnackedFor is { } unacked && unacked.TotalSeconds >= 2)
            {
                text += " · " + string.Format(loc["Network.Connection.Unacked"], (int)unacked.TotalSeconds);
            }

            rows.Add((Label("connection"), text, stalled ? Bad : s.Reconnects > 0 ? Warn : Good));
        }

        if (Shown("load"))
        {
            rows.Add((Label("load"), string.Format(loc["Network.Load.Value"], s.Queued, s.Dropped), s.Dropped > 0 ? Bad : s.Queued > 1000 ? Warn : Good));
        }

        return rows;

        (string, string, Color) ProbeRow(string label, bool measured, double? ms, int lost, int probes, string? host)
        {
            if (!measured || probes == 0)
            {
                return (label, "…", Neutral);
            }

            string text = string.Format(loc["Network.Probe.Value"], ms is { } m ? Num(m, "0") : "–", lost, probes) + (host is null ? "" : " · " + host);
            return (label, text, lost == 0 && (ms ?? 0) < 30 ? Good : lost <= 2 ? Warn : Bad);
        }
    }
}

/// <summary>
/// The network overlay: ping, jitter, traffic, packet loss and connection of the game connection, measured from the traffic the capture already sees.
/// Placed, scaled and locked like the world boss overlay (<see cref="MovableOverlay"/>); <see cref="NetworkOverlayController"/> shows it only while the game is in front.
/// </summary>
public sealed class NetworkOverlayWindow : MovableOverlay
{
    private readonly StackPanel _rows = new() { MinWidth = 260, MinHeight = 40 };

    public NetworkOverlayWindow() : base("Aion DPS Network", new Border { Child = null }, Load, Save, SystemParameters.WorkArea.Left + 40, 520, LoadSize, SaveSize, OverlayEdgeMode.Uniform)
    {
        Body = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x99, 0x0E, 0x18, 0x20)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x99, 0x29, 0x45, 0x57)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 10, 6), Child = _rows,
        };
    }

    private static (double?, double?) LoadSize()
    {
        var s = MeterSettings.Load();
        return (s.NetworkOverlayWidth, s.NetworkOverlayHeight);
    }

    private static void SaveSize(double? width, double? height)
    {
        var s = MeterSettings.Load();
        s.NetworkOverlayWidth = width;
        s.NetworkOverlayHeight = height;
        s.Save();
    }

    private static (double?, double?, double) Load()
    {
        var s = MeterSettings.Load();
        return (s.NetworkOverlayLeft, s.NetworkOverlayTop, s.NetworkOverlayScale);
    }

    private static void Save(double left, double top, double scale)
    {
        var s = MeterSettings.Load();
        s.NetworkOverlayLeft = left;
        s.NetworkOverlayTop = top;
        s.NetworkOverlayScale = scale;
        s.Save();
    }

    /// <summary>The page of the tool shows every line with its two switches; the widget shows the lines picked for it.</summary>
    public bool ShowSwitches { get; set; } = true;

    public void RenderView(NetworkSnapshot snapshot, string? note, MeterSettings settings)
    {
        if (ShowSwitches)
        {
            RenderAll(NetworkOverlayRows.All(snapshot), note, settings.NetworkOverlayHidden, settings.NetworkWidgetHidden);
        }
        else
        {
            Render(NetworkOverlayRows.Of(snapshot, settings.NetworkWidgetHidden), note);
        }
    }

    /// <summary>The page of the tool: every line with two small switches in front, one for the overlay and one for the widget (a line that is shown nowhere is dimmed).</summary>
    public void RenderAll(IReadOnlyList<(string Id, string Label, string Value, Color Color)> rows, string? note, ICollection<string> overlayHidden, ICollection<string> widgetHidden)
    {
        _rows.Children.Clear();
        var loc = LocalizationManager.Instance;
        var muted = new SolidColorBrush(Color.FromRgb(0x9D, 0xB3, 0xC2));
        var head = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var colOverlay = new TextBlock { Text = loc["Settings.Card.Overlay"], FontSize = 10.5, Foreground = muted, ToolTip = loc["Network.ShowIn"] };
        var colWidget = new TextBlock { Text = loc["Network.ColWidget"], FontSize = 10.5, Foreground = muted, ToolTip = loc["Network.ShowIn"] };
        Grid.SetColumn(colWidget, 1);
        var legend = new TextBlock { Text = loc["Network.ShowIn"], FontSize = 11, Foreground = muted, VerticalAlignment = VerticalAlignment.Bottom };
        Grid.SetColumn(legend, 2);
        head.Children.Add(colOverlay);
        head.Children.Add(colWidget);
        head.Children.Add(legend);
        _rows.Children.Add(head);
        foreach (var (id, label, value, color) in rows)
        {
            string line = id;
            bool onOverlay = !overlayHidden.Contains(id), onWidget = !widgetHidden.Contains(id);
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 2), Opacity = onOverlay || onWidget ? 1 : 0.45 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var overlaySwitch = Pick(onOverlay, loc["Settings.Card.Overlay"], v => Set(s => s.NetworkOverlayHidden, line, v));
            var widgetSwitch = Pick(onWidget, loc["Network.ColWidget"], v => Set(s => s.NetworkWidgetHidden, line, v));
            Grid.SetColumn(widgetSwitch, 1);
            var n = new TextBlock { Text = label, FontWeight = FontWeights.Bold, FontSize = 12.5, Foreground = Brushes.White, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(n, 2);
            var t = new TextBlock { Text = value, FontSize = 11.5, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(color) };
            Grid.SetColumn(t, 3);
            grid.Children.Add(overlaySwitch);
            grid.Children.Add(widgetSwitch);
            grid.Children.Add(n);
            grid.Children.Add(t);
            _rows.Children.Add(grid);
        }

        if (note is not null)
        {
            _rows.Children.Add(new TextBlock { Text = note, FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0), Foreground = muted });
        }
    }

    private static CheckBox Pick(bool on, string tip, Action<bool> changed)
    {
        var box = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = tip };
        if (Application.Current?.TryFindResource("CompactSwitch") is Style style)
        {
            box.Style = style;
        }

        box.Click += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    private static void Set(Func<MeterSettings, List<string>> hidden, string id, bool shown)
    {
        var s = MeterSettings.Load();
        var list = hidden(s);
        list.Remove(id);
        if (!shown)
        {
            list.Add(id);
        }

        s.Save();
    }

    public void Render(IReadOnlyList<(string Label, string Value, Color Color)> rows, string? note = null)
    {
        _rows.Children.Clear();
        foreach (var (label, value, color) in rows)
        {
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var n = new TextBlock { Text = label, FontWeight = FontWeights.Bold, FontSize = 12.5, Foreground = Brushes.White, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            var t = new TextBlock
            {
                Text = value, FontSize = 11.5, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(color),
            };
            Grid.SetColumn(t, 1);
            grid.Children.Add(n);
            grid.Children.Add(t);
            _rows.Children.Add(grid);
        }

        if (note is not null)
        {
            _rows.Children.Add(new TextBlock { Text = note, FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0x9D, 0xB3, 0xC2)) });
        }
    }
}

/// <summary>Runs the network overlay: once a second it reads the settings and the measurements, and shows the overlay only while the game is in front
/// (or while the overlays are unlocked so it can be placed).</summary>
public sealed class NetworkOverlayController : IDisposable
{
    private readonly SharedTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private NetworkOverlayWindow? _overlay;
    private readonly List<NetworkOverlayWindow> _views = new();

    /// <summary>A second, never shown copy of the overlay whose content a tool window shows live (see <see cref="MovableOverlay.DetachBody"/>).</summary>
    public NetworkOverlayWindow CreateView(bool forWidget = false)
    {
        var view = new NetworkOverlayWindow { ShowSwitches = !forWidget };
        _views.Add(view);
        var settings = MeterSettings.Load();
        var snapshot = NetworkStats.Snapshot();
        // the page of the tool shows sample values (and says so) while nothing is connected
        view.RenderView(!snapshot.Connected ? NetworkOverlayRows.Sample() : snapshot, !snapshot.Connected ? LocalizationManager.Instance["Hub.Sample.Generic"] : null, settings);
        return view;
    }

    public void RemoveView(NetworkOverlayWindow view)
    {
        _views.Remove(view);
        view.Close();
    }

    public NetworkOverlayController()
    {
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    public void RaiseToFront() => _overlay?.RaiseToFront();

    public void Dispose()
    {
        _timer.Stop();
        NetworkProbe.Stop();
        _overlay?.Close();
    }

    private MeterSettings? _tickSettings;
    private (DateTime WrittenUtc, long Length) _tickSettingsStamp;

    /// <summary>The settings for a tick: read again only when the file was written since the last tick (read-only use, never saved back).</summary>
    private MeterSettings TickSettings()
    {
        var stamp = MeterSettings.FileStamp();
        if (_tickSettings is null || stamp.Length < 0 || stamp != _tickSettingsStamp)
        {
            _tickSettings = MeterSettings.Load();
            _tickSettingsStamp = stamp;
        }

        return _tickSettings;
    }

    private void Tick()
    {
        var settings = TickSettings();
        var snapshot = NetworkStats.Snapshot();
        if (_views.Count > 0)
        {
            NetworkProbe.Start();
            var viewSnapshot = !snapshot.Connected ? NetworkOverlayRows.Sample() : snapshot;
            string? viewNote = !snapshot.Connected ? LocalizationManager.Instance["Hub.Sample.Generic"] : null;
            foreach (var view in _views)
            {
                view.RenderView(viewSnapshot, viewNote, settings);
            }
        }

        if (!settings.ShowNetworkOverlay)
        {
            _overlay?.ShowOverlay(false);
            if (_views.Count == 0)
            {
                NetworkProbe.Stop();
            }

            return;
        }

        NetworkProbe.Start();
        bool locked = settings.NetworkOverlayLocked;
        _overlay ??= new NetworkOverlayWindow();
        _overlay.ApplyLockedIfChanged(locked);
        if (locked && GameWindow.ForegroundClientArea() is null)
        {
            _overlay.ShowOverlay(false);
            return;
        }

        // while it is positioned and nothing is connected, sample values fill it in its real size
        _overlay.Render(NetworkOverlayRows.Of(!snapshot.Connected && !locked ? NetworkOverlayRows.Sample() : snapshot, settings.NetworkOverlayHidden));
        _overlay.ShowOverlay(true);
    }
}
