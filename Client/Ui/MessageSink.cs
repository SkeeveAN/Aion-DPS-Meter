using System.Windows.Interop;

namespace AionDPS.Ui;

/// <summary>
/// A receiver for Windows messages with no window behind it (a message-only window: nothing on screen, nothing in the taskbar). The core needs one because Windows sends
/// global hotkeys and tray events to a window handle; the dashboard can be hidden, rebuilt or closed, the sink stays for as long as the program runs.
/// </summary>
public sealed class MessageSink : IDisposable
{
    private const int HwndMessage = -3;
    private readonly HwndSource _source;

    public MessageSink()
    {
        _source = new HwndSource(new HwndSourceParameters("AionDpsMessageSink") { ParentWindow = new IntPtr(HwndMessage), Width = 0, Height = 0, WindowStyle = 0 });
    }

    public IntPtr Handle => _source.Handle;

    public HwndSource Source => _source;

    public void Dispose() => _source.Dispose();
}
