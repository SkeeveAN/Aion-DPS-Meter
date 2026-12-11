using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace AionDPS.Upload;

/// <summary>
/// Sends the debug recording files this run has written (see <see cref="Aion2.Capture.DebugRecording"/>) to the community server, for members of the legion Akatsuki on
/// Kaisinel who switched "send the complete network log" on. Only what is new is sent: per file the program remembers how far it got, cuts the new bytes at a line end,
/// gzips that slice on its own (gzip members simply follow each other, so the server can put the slices together by appending) and sends it as one part of the upload of
/// that file; a slice is retried twice. The first call after the recording started sends the file from its beginning, an hourly call and the hotkey send a few MB,
/// and what is left when the program ends or Windows shuts down is only the last minutes.
/// </summary>
public static class NetworkLogUpload
{
    private const int FirstSliceBytes = 16 * 1024 * 1024;
    private const int MaxGzipBytes = 7 * 1024 * 1024; // the server takes 8 MB of gzip per part

    private sealed class State
    {
        public string UploadId = Guid.NewGuid().ToString("N");
        public long Offset;
        public int NextPart;
    }

    private static readonly Dictionary<string, State> States = new(StringComparer.OrdinalIgnoreCase);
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

    /// <summary>Sends what is new; waits up to <paramref name="wait"/> for an upload that is already running. Returns the number of slices sent and null, or the reason it stopped. Never throws.</summary>
    public static async Task<(int Sent, string? Error)> SendAsync(string guild, int serverId, string? gameServer, TimeSpan wait, CancellationToken cancel)
    {
        if (!await Busy.WaitAsync(wait, cancel))
        {
            return (0, "another upload is still running");
        }

        int sent = 0;
        try
        {
            foreach (string file in Aion2.Capture.DebugRecording.FlushForUpload())
            {
                if (!States.TryGetValue(KeyOf(file), out State? state))
                {
                    States[KeyOf(file)] = state = new State();
                }

                int slice = FirstSliceBytes;
                while (true)
                {
                    (int result, string? error) = await SendSliceAsync(file, state, slice, guild, serverId, gameServer, cancel);
                    if (error is not null)
                    {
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
                }
            }

            return (sent, null);
        }
        catch (Exception ex)
        {
            return (sent, ex.Message);
        }
        finally
        {
            Busy.Release();
        }
    }

    /// <summary>1 = a slice was sent, 0 = nothing new, -1 = too big after gzip (try a smaller one).</summary>
    private static async Task<(int Result, string? Error)> SendSliceAsync(string file, State state, int slice, string guild, int serverId, string? gameServer, CancellationToken cancel)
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
        string character = NameInFile.Match(name) is { Success: true } m ? m.Groups["n"].Value : "unknown";
        string[] marks;
        lock (Marks)
        {
            marks = Marks.TakeLast(50).ToArray();
        }

        var request = new NetworkLogPartRequest(Update.AppVersion.Text, character, guild, serverId, gameServer, name, state.UploadId, state.NextPart, usable, Convert.ToBase64String(gzip), marks);
        string? failure = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            UploadResult result = await UploadClient.SendNetworkLogPartAsync(request);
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
