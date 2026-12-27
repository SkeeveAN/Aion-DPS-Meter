using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Ui;

/// <summary>
/// The pet farming overlay: a small panel that shows the level of the pet the targeted monster drops. Locked (the default) it is click-through
/// and completely invisible (hidden) when nothing is targeted or the monster has no pet. Unlocked (Settings: "Overlay locked" off) it stays
/// visible with an outline, takes clicks and can be dragged and scaled with the grip in its corner; place and size are remembered.
/// The target comes from the screen (<see cref="PetFarmReader"/>), the level from the pet list of the login frame.
/// </summary>
public sealed class PetFarmWindow : MovableOverlay
{
    // the lines stand in the middle of the frame, also when the frame is pulled wider or higher than the text
    private readonly StackPanel _lines = new() { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
    private IReadOnlyList<(string Pet, string Level)> _current = Array.Empty<(string, string)>();

    public PetFarmWindow() : base(OverlayPlaces.PetInfo, new Border(), Load, Save, SystemParameters.WorkArea.Width / 2 - 60, 140, LoadSize, SaveSize, OverlayEdgeMode.Uniform)
    {
        // the dark background at the overlay's opacity (the designer sets the opacity, the colour and how clear the text is, like for every overlay)
        // as wide as the hint when it is placed (unlocked): a locked frame without a width of its own would shrink to its text and stand to the left of the place it was put at; the text is centred in it
        Body = new Border { MinWidth = 310, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 5, 8, 5), Child = _lines, Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)) };
    }

    private static (double?, double?, double) Load()
    {
        var s = MeterSettings.Load();
        return (s.PetFarmLeft, s.PetFarmTop, s.PetFarmScale);
    }

    private static void Save(double left, double top, double scale)
    {
        var s = MeterSettings.Load();
        s.PetFarmLeft = left;
        s.PetFarmTop = top;
        s.PetFarmScale = scale;
        s.Save();
    }

    private static (double?, double?) LoadSize()
    {
        var s = MeterSettings.Load();
        return (s.PetFarmWidth, s.PetFarmHeight);
    }

    private static void SaveSize(double? width, double? height)
    {
        var s = MeterSettings.Load();
        s.PetFarmWidth = width;
        s.PetFarmHeight = height;
        s.Save();
    }

    /// <summary>Locked: click-through, no outline, no grip, hidden without a pet. Unlocked: clickable, outlined, always visible so it can be placed.</summary>
    public void Relock(bool locked)
    {
        ApplyLockedIfChanged(locked);
        Render();
    }

    /// <summary>Shows the given lines (pet name, level text); with none the window is hidden - unless it is unlocked, then it shows a hint so it can be moved.</summary>
    public void Show(IReadOnlyList<(string Pet, string Level)> lines)
    {
        string key = string.Join("\n", lines.Select(l => l.Pet + "|" + l.Level));
        if (key == string.Join("\n", _current.Select(l => l.Pet + "|" + l.Level)) && IsVisible == (lines.Count > 0 || !IsLocked))
        {
            return;
        }

        _current = lines;
        Render();
    }

    /// <summary>One line of the overlay: the pet's name and, in the accent colour, what is known about its level.</summary>
    internal static StackPanel BuildRow(string pet, string level)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 1), HorizontalAlignment = HorizontalAlignment.Center };
        var name = new TextBlock { Text = pet, FontWeight = FontWeights.Bold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.OverlayText");
        row.Children.Add(name);
        if (level.Length > 0)
        {
            var detail = new TextBlock { Text = "· " + level, FontWeight = FontWeights.Bold, FontSize = 13, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            detail.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
            row.Children.Add(detail);
        }

        return row;
    }

    private void Render()
    {
        bool placeholder = _current.Count == 0 && !IsLocked;
        if (_current.Count == 0 && !placeholder)
        {
            ShowOverlay(false);
            return;
        }

        _lines.Children.Clear();
        if (placeholder)
        {
            // the hint wraps and is centred in the frame
            var hint = new TextBlock { Text = LocalizationManager.Instance["PetFarm.Placeholder"], FontWeight = FontWeights.Bold, FontSize = 13, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.OverlayText");
            _lines.Children.Add(hint);
        }
        else
        {
            foreach ((string pet, string level) in _current)
            {
                _lines.Children.Add(BuildRow(pet, level));
            }
        }

        ShowOverlay(true);
    }
}

/// <summary>
/// Drives the pet farming overlay: about once a second, while the game window is the one in front, it takes a picture of that window
/// (in memory only), has <see cref="PetFarmReader"/> read the target plate, looks the monster up in the pet table and tells the window
/// what to show. Monster names that lead to no pet go to <see cref="PetFarmLog"/>.
/// </summary>
public sealed class PetFarmController : IDisposable
{
    private readonly PetFarmWindow _window;
    private readonly Func<Aion2EntityDirectory?> _directory;
    private readonly PetFarmReader _reader = new();
    private readonly CancellationTokenSource _stop = new();
    private int _unknownLogged;

    public PetFarmController(PetFarmWindow window, Func<Aion2EntityDirectory?> directory)
    {
        _window = window;
        _directory = directory;
        _ = Task.Run(LoopAsync);
    }

    public void Dispose() => _stop.Cancel();

    private async Task LoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(900, _stop.Token);
                var lines = await ReadOnceAsync();
                await _window.Dispatcher.InvokeAsync(() => _window.Show(lines));
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException or System.IO.IOException)
            {
                PetFarmLog.Write($"ERROR {ex.GetType().Name}: {ex.Message}");
                await Task.Delay(5000, _stop.Token).ContinueWith(_ => { });
            }
        }
    }

    private async Task<IReadOnlyList<(string Pet, string Level)>> ReadOnceAsync()
    {
        var none = Array.Empty<(string, string)>();
        if (GameWindow.ForegroundClientArea(ignoreMenu: true) is not { } area)
        {
            return none; // the game is not the window in front
        }

        var directory = _directory();
        IReadOnlyCollection<int>? pets = null;

        // 1. The game's own message when the player marks a monster (tab or click): the entity id leads to the NPC and the pet.
        // Without a mark (aiming with the camera) the monster the player hit last stands in, for 15 seconds after the hit.
        var marked = directory?.LocalTarget is { } m && DateTime.UtcNow - m.At < TimeSpan.FromMinutes(2) ? m : (ValueTuple<int, int?, DateTime>?)null;
        var hit = directory?.LocalHitTarget is { } h && DateTime.UtcNow - h.At < TimeSpan.FromSeconds(15) ? h : (ValueTuple<int, int?, DateTime>?)null;
        var current = marked is { } a && hit is { } b ? (b.Item3 > a.Item3 ? b : a) : marked ?? hit; // the later of the two
        if (current is { Item2: int npcId })
        {
            var ofNpc = Aion2Pets.PetsOfNpc(npcId);
            if (ofNpc.Count == 0)
            {
                PetFarmLog.NoteUnknownMonster(npcId);
                return none;
            }

            pets = ofNpc.ToArray();
        }
        else if (MeterSettings.Load().PetFarmScreenFallback)
        {
            // 2. Optional: read the name on the target plate from the screen (a picture of the game window, in memory only).
            string language = LocalizationManager.Instance.Language;
            using var frame = new System.Drawing.Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(frame))
            {
                g.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);
            }

            string? read = await _reader.ReadTargetNameAsync(frame, language);
            if (read is null)
            {
                return none;
            }

            if (PetFarmReader.Match(read) is not { } match)
            {
                if (_unknownLogged++ < 300)
                {
                    PetFarmLog.NoteUnknownName(read);
                }

                return none;
            }

            pets = match.Pets;
        }

        if (pets is null)
        {
            return none;
        }

        var states = directory?.LocalPetStates ?? Array.Empty<Aion2PetState>();
        var loc = LocalizationManager.Instance;
        string lang = loc.Language;
        var result = new List<(string, string)>();
        foreach (int petId in pets.OrderBy(p => p))
        {
            string name = Aion2Pets.PetName(petId, lang) ?? $"#{petId}";
            string level;
            if (states.Count == 0)
            {
                level = loc["PetFarm.Unknown"];
            }
            else if (states.FirstOrDefault(s => s.PetId == petId) is { } state)
            {
                level = state.Level >= Aion2Pets.TopLevel
                    ? string.Format(loc["PetFarm.Max"], state.Level)
                    : string.Format(loc["PetFarm.Level"], state.Level) + $" ({state.Progress}/{Aion2Pets.ProgressNeeded(state.Level)})";
            }
            else if (directory is { LocalPetStatesLive: false })
            {
                level = loc["PetFarm.Unknown"]; // the list is the saved one of an earlier session, the pet may be newer than it
            }
            else
            {
                level = loc["PetFarm.NotOwned"];
            }

            result.Add((name, level));
        }

        return result;
    }
}

/// <summary>Finds the game's window (process AION2) and says where its client area is on screen, but only while it is the window in front.</summary>
internal static class GameWindow
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref Point point);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorInfo { public int Size, Flags; public IntPtr Cursor; public Point Position; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorInfo(ref CursorInfo info);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private const int CursorShowing = 1;

    /// <summary>Whether Windows is showing a mouse cursor. The game hides it while playing (in the control mode that does) and shows it when a menu opens.
    /// A failing call counts as "not shown": the meter then simply stays up.</summary>
    public static bool IsCursorVisible()
    {
        var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        return GetCursorInfo(ref info) && (info.Flags & CursorShowing) != 0 && info.Cursor != IntPtr.Zero;
    }

    /// <summary>Whether a mouse button (left, right, middle) is held.</summary>
    public static bool MouseButtonDown() => (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0 || (GetAsyncKeyState(0x04) & 0x8000) != 0;

    public static bool LeftButtonDown() => (GetAsyncKeyState(0x01) & 0x8000) != 0;

    public static bool AltDown() => (GetAsyncKeyState(0x12) & 0x8000) != 0;

    public static bool EscapeDown() => (GetAsyncKeyState(0x1B) & 0x8000) != 0;

    /// <summary>Where the mouse is, in screen pixels; null when Windows does not say.</summary>
    public static System.Drawing.Point? CursorPosition()
    {
        var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        return GetCursorInfo(ref info) ? new System.Drawing.Point(info.Position.X, info.Position.Y) : null;
    }

    /// <summary>Whether any keyboard key is held (not the lock keys, not the mouse buttons). Asked only while the cursor shows, to tell a menu from the show-cursor key being held.</summary>
    public static bool AnyKeyDown()
    {
        for (int key = 1; key < 255; key++)
        {
            if (key is 0x01 or 0x02 or 0x04 or 0x05 or 0x06)
            {
                continue; // mouse buttons: clicking around in a menu must not look like the show-cursor key and bring the overlays back
            }

            if (key is 0x14 or 0x90 or 0x91)
            {
                continue; // Caps, Num and Scroll lock stay "on" without being held
            }

            if ((GetAsyncKeyState(key) & 0x8000) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the window in front is the game itself (not the meter's own windows).</summary>
    public static bool ForegroundIsGame()
    {
        IntPtr hwnd = GetForegroundWindow();
        return hwnd != IntPtr.Zero && IsGame(hwnd);
    }

    private static IntPtr _known;
    private static IntPtr _lastChecked;
    private static bool _lastWasGameOrSelf;

    /// <summary>Whether the window in front is the game or one of the meter's own windows (its settings, its dialogs): the DPS overlay
    /// shows only then, so it does not sit over a browser or the desktop.</summary>
    public static bool ForegroundIsGameOrSelf()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        if (hwnd == _lastChecked)
        {
            return _lastWasGameOrSelf && !(MenuWatcher.Hidden && IsGame(hwnd));
        }

        bool result = IsGame(hwnd);
        if (!result)
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            result = pid == (uint)Environment.ProcessId;
        }

        _lastChecked = hwnd;
        _lastWasGameOrSelf = result;
        return result && !(MenuWatcher.Hidden && IsGame(hwnd)); // a game menu is open: out of the way
    }

    /// <param name="ignoreMenu">True for the pet and collection views: they stay (and the shop reading works) while a game menu is open.</param>
    public static System.Drawing.Rectangle? ForegroundClientArea(bool ignoreMenu = false)
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero || !IsGame(hwnd) || (MenuWatcher.Hidden && !ignoreMenu) || !GetClientRect(hwnd, out Rect client))
        {
            return null;
        }

        var origin = new Point();
        if (!ClientToScreen(hwnd, ref origin) || client.Right <= 200 || client.Bottom <= 200)
        {
            return null;
        }

        return new System.Drawing.Rectangle(origin.X, origin.Y, client.Right, client.Bottom);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    /// <summary>Brings the game's window to the front (restores it when it is minimized); false when the game is not running or has no window. Only meant for a click of the player.</summary>
    public static bool BringToFront()
    {
        foreach (System.Diagnostics.Process process in System.Diagnostics.Process.GetProcessesByName("AION2"))
        {
            using (process)
            {
                IntPtr window = process.MainWindowHandle;
                if (window == IntPtr.Zero)
                {
                    continue;
                }

                if (IsIconic(window))
                {
                    ShowWindow(window, 9); // SW_RESTORE
                }

                return SetForegroundWindow(window);
            }
        }

        return false;
    }

    private static IntPtr _notGame;
    private static long _notGameAt;

    private static bool IsGame(IntPtr hwnd)
    {
        if (hwnd == _known)
        {
            return true;
        }

        // The overlays ask every 50 ms. While another window (the meter itself, a browser) is in front, looking up the process each time
        // is expensive and starves the UI thread, so a "not the game" answer is remembered for a few seconds.
        long now = Environment.TickCount64;
        if (hwnd == _notGame && now - _notGameAt < 5000)
        {
            return false;
        }

        try
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == (uint)Environment.ProcessId)
            {
                _notGame = hwnd;
                _notGameAt = now;
                return false;
            }

            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            if (process.ProcessName.Equals("AION2", StringComparison.OrdinalIgnoreCase))
            {
                _known = hwnd;
                return true;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }

        _notGame = hwnd;
        _notGameAt = now;
        return false;
    }
}
