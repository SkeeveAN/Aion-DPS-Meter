using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace AionDPS.Upload;

/// <summary>
/// Sends the debug recording files this run has written (see <see cref="Aion2.Capture.DebugRecording"/>) to the community server, for members of the legion Akatsuki on
/// Kaisinel who switched "send the complete network log" on. A file is gzipped into a temporary file, cut into parts of <see cref="PartBytes"/> and sent part by part
/// (a part is retried twice); a file whose length has not changed since it was sent whole is not sent again.
/// </summary>
public static class NetworkLogUpload
{
    private const int PartBytes = 6 * 1024 * 1024;
    private static readonly Dictionary<string, long> SentLength = new(StringComparer.OrdinalIgnoreCase);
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

    /// <summary>Sends what is new. Returns the number of files sent and null, or the reason it stopped. Never throws.</summary>
    public static async Task<(int Sent, string? Error)> SendAsync(string guild, int serverId, string? gameServer, CancellationToken cancel)
    {
        if (!await Busy.WaitAsync(0, cancel))
        {
            return (0, "an upload is already running");
        }

        int sent = 0;
        try
        {
            foreach (string file in Aion2.Capture.DebugRecording.FlushForUpload())
            {
                long length = new FileInfo(file).Length;
                if (length == 0 || (SentLength.TryGetValue(file, out long done) && done == length))
                {
                    continue;
                }

                string? error = await SendFileAsync(file, length, guild, serverId, gameServer, cancel);
                if (error is not null)
                {
                    return (sent, error);
                }

                SentLength[file] = length;
                sent++;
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

    private static async Task<string?> SendFileAsync(string file, long length, string guild, int serverId, string? gameServer, CancellationToken cancel)
    {
        string temp = Path.Combine(Path.GetTempPath(), $"aiondps-netlog-{Guid.NewGuid():N}.gz");
        try
        {
            await using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true))
            await using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            await using (var zip = new GZipStream(output, CompressionLevel.Fastest))
            {
                await input.CopyToAsync(zip, cancel); // the file may grow while it is read: what is read is sent
            }

            string name = Path.GetFileName(file);
            string character = NameInFile.Match(name) is { Success: true } m ? m.Groups["n"].Value : "unknown";
            string uploadId = Guid.NewGuid().ToString("N");
            string[] marks;
            lock (Marks)
            {
                marks = Marks.TakeLast(50).ToArray();
            }

            long total = new FileInfo(temp).Length;
            int parts = (int)Math.Max(1, (total + PartBytes - 1) / PartBytes);
            await using var gz = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            var buffer = new byte[PartBytes];
            for (int part = 0; part < parts; part++)
            {
                int read = 0;
                while (read < buffer.Length && await gz.ReadAsync(buffer.AsMemory(read), cancel) is int n and > 0)
                {
                    read += n;
                }

                string data = Convert.ToBase64String(buffer, 0, read);
                var request = new NetworkLogPartRequest(Update.AppVersion.Text, character, guild, serverId, gameServer, name, uploadId, part, parts, length, data, marks);
                string? error = null;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    UploadResult result = await UploadClient.SendNetworkLogPartAsync(request);
                    error = result.Success ? null : result.Error;
                    if (error is null)
                    {
                        break;
                    }

                    await Task.Delay(1500, cancel);
                }

                if (error is not null)
                {
                    return $"{name}: part {part + 1}/{parts} not sent - {error}";
                }
            }

            return null;
        }
        finally
        {
            try
            {
                File.Delete(temp);
            }
            catch (IOException)
            {
            }
        }
    }
}
