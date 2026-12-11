using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace AionDPS.Ui;

/// <summary>
/// Lets Windows wait while the legion's network log is sent at shutdown. Windows only holds up a program that has a top-level window (the message window of the
/// hotkeys is not one) and shows that window's title and the reason text on its "programs are preventing shutdown" screen, so this makes a hidden top-level window
/// titled "Aion DPS". When Windows asks whether the session may end (WM_QUERYENDSESSION) it registers the reason, starts the upload on another thread and answers
/// yes at once; the reason is taken back when the upload is through. The player can still choose "shut down anyway"; Windows promises no more than that
/// (docs: "Applications cannot rely on being able to block shutdown"). The program is also told early (SetProcessShutdownParameters).
/// </summary>
public sealed class ShutdownGuard : IDisposable
{
    private const int WM_QUERYENDSESSION = 0x0011;
    private const int WS_POPUP = unchecked((int)0x80000000);

    private readonly HwndSource _source;
    private readonly Func<Task?> _begin;
    private readonly System.Windows.Threading.Dispatcher _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;

    /// <param name="begin">Starts what has to be sent; null when there is nothing to wait for (the usual case: the switch is off).</param>
    public ShutdownGuard(Func<Task?> begin)
    {
        _begin = begin;
        _source = new HwndSource(new HwndSourceParameters("Aion DPS") { WindowStyle = WS_POPUP, Width = 0, Height = 0, PositionX = -32000, PositionY = -32000 });
        _source.AddHook(WndProc);
        SetProcessShutdownParameters(0x3FF, 0); // 0x100-0x3FF: the higher, the earlier a program is told
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_QUERYENDSESSION)
        {
            try
            {
                Begin();
            }
            catch (Exception ex)
            {
                AutoUploadLog.Write($"shutdown guard: {ex.Message}");
            }

            handled = true;
            return new IntPtr(1); // the session may end (once the reason is gone)
        }

        return IntPtr.Zero;
    }

    private void Begin()
    {
        Task? work = _begin();
        if (work is null)
        {
            return;
        }

        IntPtr handle = _source.Handle;
        bool reasoned = ShutdownBlockReasonCreate(handle, LocalizationManager.Instance["Settings.NetworkLog.ShutdownReason"]);
        AutoUploadLog.Write(reasoned ? "shutdown: network log is sent, Windows is asked to wait" : $"shutdown: Windows would not wait (error {Marshal.GetLastWin32Error()}), the log is sent as far as it gets");
        work.ContinueWith(_ =>
        {
            if (reasoned)
            {
                _dispatcher.BeginInvoke(new Action(() => ShutdownBlockReasonDestroy(handle))); // only the thread that made the window may take it back
            }
        }, TaskScheduler.Default);
    }

    public void Dispose()
    {
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ShutdownBlockReasonCreate(IntPtr hWnd, string reason);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ShutdownBlockReasonDestroy(IntPtr hWnd);

    [DllImport("kernel32.dll")]
    private static extern bool SetProcessShutdownParameters(uint level, uint flags);
}
