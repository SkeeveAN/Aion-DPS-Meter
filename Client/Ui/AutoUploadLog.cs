using System.IO;

namespace AionDPS.Ui;

/// <summary>A short text log of what the automatic boss upload decided (queued, started, sent, why not),
/// next to the settings, so "it did not upload by itself" can be traced afterwards. Trimmed when it grows.</summary>
public static class AutoUploadLog
{
    private static readonly object Gate = new();

    /// <summary>Only a check or a trace sets this: it reads the lines a run without windows does not write.</summary>
    internal static Action<string>? Listener;

    private static string Path_ => Path.Combine(MeterSettings.DataDirectory, "auto-upload.log");

    public static void Write(string message)
    {
        Listener?.Invoke(message);
        if (AppCore.Headless)
        {
            return; // a test run: the log tells what the player's own program did, nothing else
        }

        try
        {
            lock (Gate)
            {
                string path = Path_;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > 200_000)
                {
                    File.WriteAllLines(path, File.ReadLines(path).TakeLast(500).ToList()); // read to the end first: the file is written over itself
                }

                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
