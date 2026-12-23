using System.Diagnostics;
using System.Windows.Threading;

namespace AionDPS.Ui;

/// <summary>
/// A stand-in for <see cref="DispatcherTimer"/> for the recurring refresh ticks of windows, overlays and pages: the same few members (Interval, Tick, Start, Stop,
/// IsEnabled), but it does not own an operating-system timer. All started SharedTimers of the window thread hang on ONE <see cref="DispatcherTimer"/> (see
/// <see cref="UiTick"/>), so a second with ten overlays is one wake-up of the window thread that runs ten ticks, not ten wake-ups. Each tick still comes at its own
/// interval. Debounce and one-shot timers stay plain DispatcherTimers.
/// </summary>
public sealed class SharedTimer
{
    private TimeSpan _interval = TimeSpan.FromMilliseconds(1);

    // bound to the window thread that made the timer, like a DispatcherTimer: Start/Stop from another thread are passed over to it
    private readonly UiTick _owner = UiTick.Current;

    internal long DueTicks;
    internal bool InTick;

    public TimeSpan Interval
    {
        get => _interval;
        set
        {
            _interval = value < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : value;
            if (IsEnabled)
            {
                _owner.Restart(this);
            }
        }
    }

    public bool IsEnabled { get; private set; }

    /// <summary>Raised on the window thread, like <see cref="DispatcherTimer.Tick"/>.</summary>
    public event EventHandler? Tick;

    public void Start()
    {
        if (!_owner.Dispatcher.CheckAccess())
        {
            _owner.Dispatcher.BeginInvoke(Start);
            return;
        }

        if (IsEnabled)
        {
            return;
        }

        IsEnabled = true;
        _owner.Add(this);
    }

    public void Stop()
    {
        if (!_owner.Dispatcher.CheckAccess())
        {
            _owner.Dispatcher.BeginInvoke(Stop);
            return;
        }

        if (!IsEnabled)
        {
            return;
        }

        IsEnabled = false;
        _owner.Remove(this);
    }

    internal void Raise() => Tick?.Invoke(this, EventArgs.Empty);
}

/// <summary>The one timer behind all <see cref="SharedTimer"/>s of a window thread. Runs at the shortest interval asked for (nothing started: it sleeps) and
/// hands each subscriber its tick when that subscriber's own interval has passed.</summary>
internal sealed class UiTick
{
    [ThreadStatic]
    private static UiTick? _current;

    public static UiTick Current => _current ??= new UiTick();

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly List<SharedTimer> _active = new();

    private UiTick()
    {
        Dispatcher = Dispatcher.CurrentDispatcher;
        _timer.Tick += (_, _) => OnTick();
    }

    public Dispatcher Dispatcher { get; }

    /// <summary>How many timers are started right now (for the self check and diagnostics).</summary>
    public int ActiveCount => _active.Count;

    public void Add(SharedTimer timer)
    {
        timer.DueTicks = Stopwatch.GetTimestamp() + ToTicks(timer.Interval);
        _active.Add(timer);
        Reschedule();
    }

    public void Remove(SharedTimer timer)
    {
        _active.Remove(timer);
        Reschedule();
    }

    public void Restart(SharedTimer timer)
    {
        timer.DueTicks = Stopwatch.GetTimestamp() + ToTicks(timer.Interval);
        Reschedule();
    }

    private static long ToTicks(TimeSpan span) => (long)(span.TotalSeconds * Stopwatch.Frequency);

    private void Reschedule()
    {
        if (_active.Count == 0)
        {
            _timer.Stop();
            return;
        }

        TimeSpan shortest = _active.Min(t => t.Interval);
        if (_timer.Interval != shortest)
        {
            _timer.Interval = shortest; // setting it on a running DispatcherTimer restarts it
        }

        if (!_timer.IsEnabled)
        {
            _timer.Start();
        }
    }

    private void OnTick()
    {
        long now = Stopwatch.GetTimestamp();
        long slack = ToTicks(_timer.Interval) / 4; // a tick a little early still counts: otherwise a 1 s timer on a 250 ms beat would wait a whole beat more
        foreach (SharedTimer timer in _active.ToArray())
        {
            // stopped by an earlier tick of this round, or its own handler is still on the stack (a dialog inside the handler pumps messages)
            if (!timer.IsEnabled || timer.InTick || now + slack < timer.DueTicks)
            {
                continue;
            }

            long interval = ToTicks(timer.Interval);
            timer.DueTicks += interval;
            if (timer.DueTicks < now) // far behind (the window thread was busy): go on from now, no burst of catch-up ticks
            {
                timer.DueTicks = now + interval;
            }

            timer.InTick = true;
            try
            {
                timer.Raise();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // the same as an error in a DispatcherTimer tick (noted once a minute in crash.log, the meter goes on), but one failing tick must not cost the others theirs
                CrashLog.Skipped("a refresh tick (" + ex.GetType().Name + " in " + (ex.TargetSite?.DeclaringType?.Name ?? "?") + "." + ex.TargetSite?.Name + ")", ex);
            }
            finally
            {
                timer.InTick = false;
            }
        }
    }
}
