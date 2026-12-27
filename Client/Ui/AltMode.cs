using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace AionDPS.Ui;

/// <summary>
/// The Alt key as a mode of the overlays, once it is switched on in the settings (<see cref="MeterSettings.OverlaysReactToAlt"/>): while it is held, every overlay takes clicks (and shows its lock, eye and gear), and the ones that are not locked can be moved.
/// Without Alt the overlays are click-through. A drag that has begun is not cut short when Alt is let go before the mouse button.
/// </summary>
public static class AltMode
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private const int VkMenu = 0x12, VkLButton = 0x01;
    private static DispatcherTimer? _timer;

    /// <summary>Whether Alt is held (the round button of the designer takes clicks then, whatever the setting says).</summary>
    public static bool Held { get; private set; }

    /// <summary>Whether the overlays are in their Alt mode right now: Alt is held and the setting is on.</summary>
    public static bool Overlays { get; private set; }

    /// <summary>The mode came on or went off.</summary>
    public static event Action? Changed;

    /// <summary>Starts watching the key (once, on the UI thread).</summary>
    public static void Start()
    {
        if (_timer is not null)
        {
            return;
        }

        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) =>
        {
            bool alt = (GetAsyncKeyState(VkMenu) & 0x8000) != 0;
            bool dragging = Held && (GetAsyncKeyState(VkLButton) & 0x8000) != 0;
            bool now = alt || dragging;
            if (now != Held)
            {
                Held = now;
                Overlays = now && MeterSettings.Load().OverlaysReactToAlt;
                Changed?.Invoke();
            }
        };
        _timer.Start();
    }
}
