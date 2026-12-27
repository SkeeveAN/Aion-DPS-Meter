using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AionDPS.Upload;

/// <summary>
/// Sends the debug recording files this run has written (see <see cref="Aion2.Capture.DebugRecording"/>) to the community server, for members of the legion Akatsuki on
/// Kaisinel who switched "send the complete network log" on. Only what is new is sent: per file the program remembers how far it got, cuts the new bytes at a line end,
/// gzips that slice on its own (gzip members simply follow each other, so the server can put the slices together by appending) and sends it as one part of the upload of
/// that file; a slice is retried twice. The first call after the recording started sends the file from its beginning, an hourly call and the hotkey send a few MB,
/// and what is left when the program ends or Windows shuts down is only the last minutes. How far each file got is kept on the disk: what an update, a crash or a cut
/// connection left unsent goes with the first upload after the next start, as further slices of the same upload.
/// </summary>
public static class NetworkLogUpload
{
    private const int FirstSliceBytes = 16 * 1024 * 1024;
    private const int MaxGzipBytes = 7 * 1024 * 1024; // the server takes 8 MB of gzip per part

    private sealed class State
    {
        public string UploadId { get; set; } = Guid.NewGuid().ToString("N");
        public long Offset { get; set; }
        public int NextPart { get; set; }
    }

    /// <summary>How far every file got, by its start time (<see cref="KeyOf"/>); beside the recordings.</summary>
    private const string StateFile = "network-log-upload.json", LockFile = "network-log-upload.lock";

    /// <summary>A file of an earlier run may still get its last lines while that run ends: it is only finished with once it has been quiet this long.</summary>
    private static readonly TimeSpan QuietFor = TimeSpan.FromMinutes(10);

    private static readonly object StateGate = new();
    private static readonly SemaphoreSlim Busy = new(1, 1);
    private static readonly Regex NameInFile = new(@"^aion2-\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d-(?<n>.+)\.jsonl$", RegexOptions.Compiled);
    private static readonly List<string> Marks = new();

    /// <summary>The player pressed the hotkey: the time (local, with its offset) is kept and goes with every part of the uploads of this run.</summary>
    public static void Mark()
    {
        lock (Marks)
        {
            Marks.Add(DateTimeOffset.Now.ToString("o"));
        }
    }

    /// <summary>The file keeps its start time when the character's name is put into its name: that is what tells it apart.</summary>
    private static string KeyOf(string file)
    {
        string name = Path.GetFileName(file);
        return name.Length > 25 ? name[..25] : name;
    }

    private static Dictionary<string, State> LoadStates(string folder)
    {
        try
        {
            string path = Path.Combine(folder, StateFile);
            if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, State>>(File.ReadAllText(path)) is { } saved)
            {
                return new Dictionary<string, State>(saved, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // unreadable: the files of this run are sent from their beginning, as new uploads
        }

        return new Dictionary<string, State>(StringComparer.OrdinalIgnoreCase);
    }

    private static void SaveStates(string folder, Dictionary<string, State> states)
    {
        string path = Path.Combine(folder, StateFile);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(states));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    /// <summary>Only one process sends at a time: the one that ends may still be busy with its last lines while the next one has started already.</summary>
    private static FileStream? TryLock(string folder)
    {
        try
        {
            return new FileStream(Path.Combine(folder, LockFile), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Puts the files this run records on the list of what is to be sent, so that they are not forgotten when the program is ended before their first upload. Never throws.</summary>
    public static void Remember(string folder, IReadOnlyList<string> files)
    {
        try
        {
            if (files.Count == 0)
            {
                return;
            }

            using FileStream? held = TryLock(folder);
            if (held is null)
            {
                return; // an upload is running: it puts them on the list itself
            }

            lock (StateGate)
            {
                Dictionary<string, State> states = LoadStates(folder);
                int before = states.Count;
                foreach (string file in files)
                {
                    states.TryAdd(KeyOf(file), new State());
                }

                if (states.Count != before)
                {
                    SaveStates(folder, states);
                }
            }
        }
        catch (Exception)
        {
            // tried again in a minute
        }
    }

    /// <summary>Whether an earlier run left something unsent.</summary>
    public static bool HasLeftovers(string folder, IReadOnlyList<string> ownFiles) => LoadStates(folder).Any(s =>
        !ownFiles.Any(f => KeyOf(f).Equals(s.Key, StringComparison.OrdinalIgnoreCase)) && FileOf(folder, s.Key) is { } file && new FileInfo(file).Length > s.Value.Offset);

    /// <summary>The recording of that start time, under whatever character's name it has by now.</summary>
    private static string? FileOf(string folder, string key) => Directory.Exists(folder) ? Directory.EnumerateFiles(folder, key + "-*.jsonl").FirstOrDefault() : null;

    /// <summary>Sends what is new; waits up to <paramref name="wait"/> for an upload that is already running. Returns the number of slices sent and null, or the reason it stopped. Never throws.</summary>
    public static async Task<(int Sent, string? Error)> SendAsync(string guild, int serverId, string? gameServer, TimeSpan wait, CancellationToken cancel)
    {
        if (!await Busy.WaitAsync(wait, cancel))
        {
            return (0, StillRunning);
        }

        try
        {
            (int errors, _) = await SendErrorsAsync(CrashLog.Path, Aion2.Capture.DebugRecording.FolderPath, Aion2.Capture.DebugRecording.FilesOfThisRun().Select(CharacterOf).LastOrDefault() ?? "unknown", UploadClient.SendNetworkLogPartAsync, guild, serverId, gameServer);
            if (errors > 0)
            {
                AionDPS.Ui.AutoUploadLog.Write("network log: the program's error messages of the last days sent");
            }

            return await SendFilesAsync(Aion2.Capture.DebugRecording.FolderPath, Aion2.Capture.DebugRecording.FlushForUpload(), UploadClient.SendNetworkLogPartAsync, guild, serverId, gameServer, wait, cancel);
        }
        finally
        {
            Busy.Release();
        }
    }

    internal const string StillRunning = "another upload is still running";

    private const string ErrorsSentFile = "network-log-errors.txt";
    private const int ErrorDays = 7;
    private static readonly Regex UserFolder = new(@"(?<=[\\/]Users[\\/])[^\\/\r\n]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>The error messages of the last days out of crash.log, without the name of the Windows user in the paths; empty when there are none.</summary>
    internal static string ErrorsOf(string crashFile, DateTime now)
    {
        try
        {
            if (!File.Exists(crashFile))
            {
                return "";
            }

            var kept = Regex.Split(File.ReadAllText(crashFile), @"(?m)^(?==== \d{4}-)")
                .Where(e => e.Length > 23 && DateTime.TryParseExact(e.Substring(4, 19), "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime at)
                    && now - at < TimeSpan.FromDays(ErrorDays));
            return UserFolder.Replace(string.Concat(kept), "user");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    private static string HashOf(string text) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

    /// <summary>Whether crash.log holds messages that were not sent yet.</summary>
    internal static bool HasNewErrors(string crashFile, string folder)
    {
        try
        {
            string text = ErrorsOf(crashFile, DateTime.Now), sent = Path.Combine(folder, ErrorsSentFile);
            return text.Length > 0 && !(File.Exists(sent) && File.ReadAllText(sent) == HashOf(text));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Sends the program's own error messages beside the recording, as a small upload named crash.log, when something new is in them. Never throws.</summary>
    internal static async Task<(int Sent, string? Error)> SendErrorsAsync(string crashFile, string folder, string character, Func<NetworkLogPartRequest, Task<UploadResult>> send, string guild, int serverId, string? gameServer)
    {
        try
        {
            if (!HasNewErrors(crashFile, folder))
            {
                return (0, null);
            }

            string text = ErrorsOf(crashFile, DateTime.Now);
            byte[] raw = System.Text.Encoding.UTF8.GetBytes(text);
            using var memory = new MemoryStream();
            using (var zip = new GZipStream(memory, CompressionLevel.Fastest, leaveOpen: true))
            {
                zip.Write(raw);
            }

            UploadResult result = await send(new NetworkLogPartRequest(Update.AppVersion.Text, character, guild, serverId, gameServer, "crash.log", Guid.NewGuid().ToString("N"), 0, raw.Length, Convert.ToBase64String(memory.ToArray()), Array.Empty<string>()));
            if (!result.Success)
            {
                return (0, result.Error);
            }

            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, ErrorsSentFile), HashOf(text));
            return (1, null);
        }
        catch (Exception ex)
        {
            return (0, ex.Message);
        }
    }

    /// <summary>The character a recording is named after, "unknown" before the game named one.</summary>
    private static string CharacterOf(string file) => NameInFile.Match(Path.GetFileName(file)) is { Success: true } m ? m.Groups["n"].Value : "unknown";

    /// <param name="own">The files of this run; the others on the list are what earlier runs left.</param>
    internal static async Task<(int Sent, string? Error)> SendFilesAsync(string folder, IReadOnlyList<string> own, Func<NetworkLogPartRequest, Task<UploadResult>> send,
        string guild, int serverId, string? gameServer, TimeSpan wait, CancellationToken cancel)
    {
        int sent = 0;
        try
        {
            if (!Directory.Exists(folder))
            {
                return (0, null);
            }

            DateTime until = DateTime.UtcNow + wait;
            FileStream? held;
            while ((held = TryLock(folder)) is null)
            {
                if (DateTime.UtcNow >= until)
                {
                    return (0, StillRunning);
                }

                await Task.Delay(500, cancel);
            }

            using FileStream lockHeld = held;
            Dictionary<string, State> states = LoadStates(folder);
            foreach (string file in own)
            {
                states.TryAdd(KeyOf(file), new State());
            }

            foreach (string key in states.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList())
            {
                State state = states[key];
                if (FileOf(folder, key) is not { } file)
                {
                    states.Remove(key); // deleted meanwhile (recordings are kept for two days)
                    continue;
                }

                int slice = FirstSliceBytes;
                while (true)
                {
                    (int result, string? error) = await SendSliceAsync(file, state, slice, send, guild, serverId, gameServer, cancel);
                    if (error is not null)
                    {
                        SaveStates(folder, states);
                        return (sent, error);
                    }

                    if (result == 0)
                    {
                        break; // nothing new
                    }

                    if (result < 0)
                    {
                        slice = Math.Max(256 * 1024, slice / 2); // gzip came out too big: a smaller slice
                        continue;
                    }

                    sent++;
                    SaveStates(folder, states); // after every slice: ended in the middle, the next start goes on behind it
                }

                if (!own.Any(f => KeyOf(f).Equals(key, StringComparison.OrdinalIgnoreCase)) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > QuietFor)
                {
                    states.Remove(key); // a file of an earlier run, sent to its end
                }
            }

            SaveStates(folder, states);
            return (sent, null);
        }
        catch (Exception ex)
        {
            return (sent, ex.Message);
        }
    }

    /// <summary>1 = a slice was sent, 0 = nothing new, -1 = too big after gzip (try a smaller one).</summary>
    private static async Task<(int Result, string? Error)> SendSliceAsync(string file, State state, int slice, Func<NetworkLogPartRequest, Task<UploadResult>> send, string guild, int serverId, string? gameServer, CancellationToken cancel)
    {
        byte[] buffer = new byte[slice];
        int read = 0;
        await using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true))
        {
            if (input.Length <= state.Offset)
            {
                return (0, null);
            }

            input.Seek(state.Offset, SeekOrigin.Begin);
            while (read < buffer.Length && await input.ReadAsync(buffer.AsMemory(read), cancel) is int n and > 0)
            {
                read += n;
            }
        }

        // the writer's buffer may end inside a line: only whole lines are sent, the rest goes with the next slice
        int usable = Array.LastIndexOf(buffer, (byte)'\n', read - 1) + 1;
        if (read == 0 || usable == 0)
        {
            return (0, null);
        }

        byte[] gzip;
        using (var memory = new MemoryStream())
        {
            using (var zip = new GZipStream(memory, CompressionLevel.Fastest, leaveOpen: true))
            {
                zip.Write(buffer, 0, usable);
            }

            gzip = memory.ToArray();
        }

        if (gzip.Length > MaxGzipBytes && usable > 256 * 1024)
        {
            return (-1, null);
        }

        string name = Path.GetFileName(file);
        string character = CharacterOf(name);
        string[] marks;
        lock (Marks)
        {
            marks = Marks.TakeLast(50).ToArray();
        }

        var request = new NetworkLogPartRequest(Update.AppVersion.Text, character, guild, serverId, gameServer, name, state.UploadId, state.NextPart, usable, Convert.ToBase64String(gzip), marks);
        string? failure = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            UploadResult result = await send(request);
            failure = result.Success ? null : result.Error;
            if (failure is null)
            {
                break;
            }

            await Task.Delay(1500, cancel);
        }

        if (failure is not null)
        {
            return (0, $"{name}: part {state.NextPart} not sent - {failure}");
        }

        state.Offset += usable;
        state.NextPart++;
        return (1, null);
    }
}
