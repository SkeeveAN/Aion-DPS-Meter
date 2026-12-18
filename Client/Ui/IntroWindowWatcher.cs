using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AionDPS.Ui;

/// <summary>
/// Puts the intro window AION 2 shows while it starts behind all other windows, when the setting is on. The window (class NCGIF, a layered, always-on-top
/// 1200x610 window of the game process, seen 18 December 2026 for 34 s before the game window opens) otherwise covers everything for that time. Only the
/// always-on-top flag is taken away and the window is sent to the bottom without activating it: nothing is read from the game, no input is sent and
/// nothing is closed, so the intro runs on invisibly. Each window is touched once. Costs one cheap FindWindow every 250 ms while the setting is on.
/// </summary>
public sealed class IntroWindowWatcher : IDisposable
{
    private const string WindowClass = "NCGIF";
    private const string GameProcess = "AION2";
    private static readonly IntPtr HwndBottom = new(1);
    private static readonly IntPtr HwndNoTopmost = new(-2);
    private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoActivate = 0x0010;

    private readonly System.Windows.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private MeterSettings _settings = MeterSettings.Load();
    private DateTime _settingsAt = DateTime.UtcNow;
    private IntPtr _done;

    public IntroWindowWatcher()
    {
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    private void Tick()
    {
        if ((DateTime.UtcNow - _settingsAt).TotalSeconds >= 1)
        {
            _settings = MeterSettings.Load();
            _settingsAt = DateTime.UtcNow;
        }

        if (!_settings.IntroWindowBehind)
        {
            return;
        }

        try
        {
            IntPtr hwnd = FindWindow(WindowClass, null);
            if (hwnd == IntPtr.Zero)
            {
                _done = IntPtr.Zero;
                return;
            }

            if (hwnd == _done || !IsWindowVisible(hwnd) || !OwnedByGame(hwnd))
            {
                return;
            }

            SetWindowPos(hwnd, HwndNoTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
            SetWindowPos(hwnd, HwndBottom, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
            _done = hwnd;
        }
        catch
        {
            // a window that vanishes while it is touched is what this expects; try again on the next tick
        }
    }

    private static bool OwnedByGame(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        try
        {
            using Process p = Process.GetProcessById((int)pid);
            return string.Equals(p.ProcessName, GameProcess, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public void Dispose() => _timer.Stop();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
