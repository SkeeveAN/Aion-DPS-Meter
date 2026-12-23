using System.IO;
using System.Text;

namespace AionDPS;

/// <summary>
/// What an unhandled error leaves behind: <c>crash.log</c> in the data folder, newest entry last, with the time, the version and the full
/// exception. Without it a crash left nothing to look at (the window just vanished), and the cause had to be guessed. Kept small: past
/// 256 KB the older half is dropped. Writing never throws - the log must not make a crash worse.
/// </summary>
internal static class CrashLog
{
    private const int MaxBytes = 256 * 1024;
    private static readonly object Gate = new();

    public static string Path => System.IO.Path.Combine(Ui.MeterSettings.DataDirectory, "crash.log");

    public static void Hook(System.Windows.Application? app)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write("unhandled exception" + (e.IsTerminating ? " (the meter ends)" : ""), e.ExceptionObject as Exception);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) => Write("task error nobody waited for", e.Exception);
        if (app is not null)
        {
            // Only noted here: whether the error is handled is decided by whoever else listens (see Program.Main).
            // A timer tick that fails every 100 ms must not rewrite the log ten times a second: one note per kind of error and place a minute.
            app.DispatcherUnhandledException += (_, e) =>
            {
                if (e.Exception is OutOfMemoryException)
                {
                    Write("error in the window thread", e.Exception);
                    return;
                }

                Skipped("the window thread (" + e.Exception.GetType().Name + " in " + (e.Exception.TargetSite?.DeclaringType?.Name ?? "?") + "." + e.Exception.TargetSite?.Name + ")", e.Exception);
            };
        }
    }

    private static readonly Dictionary<string, long> LastGuarded = new();

    /// <summary>
    /// Runs work on a thread or timer that nothing else guards: an error there is noted in crash.log (each place at most once a minute) and the
    /// work simply goes on with the next call, instead of the unhandled exception ending the whole process.
    /// </summary>
    public static void Guard(string place, Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Skipped(place, ex);
        }
    }

    /// <summary>
    /// The body of an <c>async void</c> event handler: an error in it would reach the window thread as an unhandled exception (nothing can await a void
    /// method), so it is noted here (see <see cref="Skipped"/>) and the handler simply ends; the meter keeps running.
    /// </summary>
    public static async Task GuardAsync(string place, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Skipped(place, ex);
        }
    }

    /// <summary>The note of an error that was skipped on purpose (see <see cref="Guard"/>), for the places that cannot use a lambda.</summary>
    public static void Skipped(string place, Exception ex)
    {
        bool note;
        lock (LastGuarded)
        {
            long now = Environment.TickCount64;
            note = !LastGuarded.TryGetValue(place, out long last) || now - last > 60_000;
            if (note)
            {
                LastGuarded[place] = now;
            }
        }

        if (note)
        {
            Write("error in " + place + ", skipped - the meter keeps running", ex);
        }
    }

    /// <summary>
    /// WPF's render thread lost its connection to the graphics driver (UCEERR_RENDERTHREADFAILURE, 0x88980406): a driver reset or a display
    /// change, typically when the game switches mode on a loading screen. Thrown from inside a window message, so the meter used to end
    /// with it (28 times in one player's crash.log). It is skipped instead; WPF sets the render channel up again on the next frame.
    /// </summary>
    public static bool IsRenderThreadFailure(Exception? ex) =>
        ex is System.Runtime.InteropServices.COMException { HResult: unchecked((int)0x88980406) };

    public static void Write(string what, Exception? ex)
    {
        try
        {
            if (IsRenderThreadFailure(ex))
            {
                // One line, not a stack trace: it is expected now, and the log only needs to show how often it happens.
                what = "graphics driver reset (render thread failure), skipped - the meter keeps running";
                ex = null;
            }

            // The accessibility error that is skipped on purpose (see Program.Main) is no crash.
            if (ex is NullReferenceException && ex.StackTrace?.Contains("AutomationPeer", StringComparison.Ordinal) == true)
            {
                return;
            }

            lock (Gate)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                var entry = new StringBuilder()
                    .Append("=== ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("  Aion DPS ").Append(Update.AppVersion.Text)
                    .Append("  ").AppendLine(what)
                    .AppendLine(ex?.ToString() ?? "")
                    .AppendLine();
                string existing = File.Exists(Path) ? File.ReadAllText(Path) : "";
                if (existing.Length > MaxBytes)
                {
                    int cut = existing.IndexOf("=== ", existing.Length / 2, StringComparison.Ordinal);
                    existing = cut > 0 ? existing[cut..] : "";
                }

                File.WriteAllText(Path, existing + entry);
            }
        }
        catch
        {
            // Nothing more can be done.
        }
    }
}
