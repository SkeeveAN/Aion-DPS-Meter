using System.IO;
using System.IO.Compression;
using System.Text;
using AionDPS.Upload;

namespace AionDPS.Combat;

/// <summary>The legion's network log: what an update or a crash left unsent goes on behind the last slice, in the same upload, and nothing is sent twice.</summary>
public static class SelfCheckNetworkLog
{
    public static bool Run()
    {
        Console.WriteLine("[selftest] Network log upload:");
        string folder = Path.Combine(Path.GetTempPath(), "aiondps-selftest-netlog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string file = Path.Combine(folder, "aion2-2026-12-27_12-00-00-unknown.jsonl"), named = Path.Combine(folder, "aion2-2026-12-27_12-00-00-Aahz.jsonl");
            var got = new List<NetworkLogPartRequest>();
            bool online = true;
            Task<UploadResult> Send(NetworkLogPartRequest part)
            {
                if (online)
                {
                    got.Add(part);
                }

                return Task.FromResult(online ? UploadResult.Ok : UploadResult.Failed("offline"));
            }

            (int Sent, string? Error) Go(params string[] own) => Task.Run(() => NetworkLogUpload.SendFilesAsync(folder, own, Send, "Akatsuki", 1304, null, TimeSpan.Zero, CancellationToken.None)).GetAwaiter().GetResult();

            // ended by an update within the first hour: the file is only on the list; it has got the character's name meanwhile
            File.WriteAllText(file, "one\n");
            NetworkLogUpload.Remember(folder, new[] { file });
            File.Move(file, named);
            bool left = NetworkLogUpload.HasLeftovers(folder, Array.Empty<string>()) && !NetworkLogUpload.HasLeftovers(folder, new[] { named });
            bool first = Go() is { Sent: 1, Error: null };
            File.AppendAllText(named, "two\nhalf a li");
            online = false;
            bool failed = Go() is { Sent: 0, Error: not null };
            online = true;
            File.AppendAllText(named, "ne\n");
            bool rest = Go() is { Sent: 1, Error: null } && Go() is { Sent: 0, Error: null } && !NetworkLogUpload.HasLeftovers(folder, Array.Empty<string>());
            string whole = string.Concat(got.Select(p => new StreamReader(new GZipStream(new MemoryStream(Convert.FromBase64String(p.Data)), CompressionMode.Decompress), Encoding.UTF8).ReadToEnd()));
            bool same = whole == "one\ntwo\nhalf a line\n" && got.Select(p => p.UploadId).Distinct().Count() == 1 && got.Select(p => p.Part).SequenceEqual(new[] { 0, 1 });
            // a recording that is not on the list (the Debug switch alone) is never sent
            File.WriteAllText(Path.Combine(folder, "aion2-2026-12-26_12-00-00-Aahz.jsonl"), "private\n");
            bool own = Go() is { Sent: 0, Error: null };
            bool ok = left && first && failed && rest && same && own;
            Console.WriteLine($"  -> the rest of an ended run is found={left}, sent={first}, kept while offline={failed}, finished={rest}, one upload without gap or repeat={same}, other recordings stay={own}: {(ok ? "OK" : "FAILED")}");
            return ok;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
