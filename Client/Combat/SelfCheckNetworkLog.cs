using System.IO;
using System.IO.Compression;
using System.Text;
using AionDPS.Upload;

namespace AionDPS.Combat;

/// <summary>The legion's network log: what an update or a crash left unsent goes on behind the last slice, in the same upload, and nothing is sent twice.</summary>
public static class SelfCheckNetworkLog
{
    /// <summary>Boss fights wait on the disk while the server does not answer, outlive the program, go in order once it does, and a refused one does not block the others.</summary>
    private static bool OutboxHolds()
    {
        string folder = Path.Combine(Path.GetTempPath(), "aiondps-selftest-outbox-" + Guid.NewGuid().ToString("N"));
        try
        {
            EncounterUploadRequest Fight(int hour) => new("1.0.0", "Boss " + hour, new DateTime(2026, 12, 27, hour, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 27, hour, 5, 0, DateTimeKind.Utc),
                new[] { new ParticipantUpload("Aahz", "Cleric", "Elyos", true, 1234567, 4115.2, 4001.5, 0, 0, Array.Empty<SkillUsageUpload>(), new[] { new SkillUsageUpload("17080240", 5, 2, 1234567, 100, 900000) }, 42, Array.Empty<BuffUsageUpload>()) }, "aion2:kaisinel", "Kaisinel", BossNpcId: 2301014, BossMaxHp: 194501809, BossHp: new[] { 0, 1000, 50, 0 });
            string Text(EncounterUploadRequest f) => System.Text.Json.JsonSerializer.Serialize(f with { ClientVersion = "" });
            var seen = new List<EncounterUploadRequest>();
            string? answer = "No connection could be made";
            Task<UploadResult> Send(EncounterUploadRequest f)
            {
                seen.Add(f);
                return Task.FromResult(answer is null ? UploadResult.Ok : UploadResult.Failed(answer));
            }

            void Round() => new FightOutbox(folder).SendAsync(Send, AionDPS.Ui.UploadCoordinator.IsTransientUploadError, (_, _) => { }).GetAwaiter().GetResult(); // a new one each time: the program was restarted
            var box = new FightOutbox(folder);
            bool kept = box.Keep(Fight(15)) && box.Keep(Fight(13)) && box.Keep(Fight(14)) && box.Keep(Fight(14));
            Round();
            answer = "503 Service Unavailable: ";
            Round();
            bool waits = seen.Count == 2 && !box.IsEmpty; // one try a round, the others wait behind it
            seen.Clear();
            answer = null;
            Round();
            bool sent = box.IsEmpty && seen.Select(Text).SequenceEqual(new[] { Fight(13), Fight(14), Fight(15) }.Select(Text)) && seen.All(f => f.ClientVersion == AionDPS.Update.AppVersion.Text);
            box.Keep(Fight(16));
            box.Keep(Fight(17));
            seen.Clear();
            answer = "400 Bad Request: boss_not_killed";
            Round();
            bool refused = seen.Count == 2 && box.IsEmpty;
            Console.WriteLine($"  -> boss fights wait on the disk: kept {kept}, still there after two failed rounds {waits}, sent whole and in order later {sent}, a refused one is not kept {refused}");
            return kept && waits && sent && refused;
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    public static bool Run()
    {
        Console.WriteLine("[selftest] Network log upload:");
        AionDPS.Ui.MeterSettings Moved(string key, bool done)
        {
            var s = new AionDPS.Ui.MeterSettings { HotkeyNetworkLog = key, NetworkLogKeyMigrated = done };
            s.MigrateNetworkLogKey();
            return s;
        }

        bool keys = Moved("F11", false) is { HotkeyNetworkLog: "Ctrl+Alt+N", NetworkLogKeyMigrated: true } && Moved("F8", false).HotkeyNetworkLog == "Ctrl+Alt+N" && Moved("Ctrl+Alt+F10", false).HotkeyNetworkLog == "Ctrl+Alt+F10" && Moved("", false).HotkeyNetworkLog == "Ctrl+Alt+N" && Moved("", true).HotkeyNetworkLog == "" && Moved("F8", true).HotkeyNetworkLog == "F8";
        string Said(int sent, string? error) => AionDPS.Ui.UploadCoordinator.NetworkLogNotice(sent, error);
        bool notice = new[] { Said(1, null), Said(0, null), Said(0, NetworkLogUpload.StillRunning), Said(2, "offline"), Said(2, "400 Bad Request: offline") }.Distinct().Count() == 5 && Said(2, "400 Bad Request: offline").Contains("offline", StringComparison.Ordinal);
        Console.WriteLine($"  -> its key moves to Ctrl+Alt+N once, one with Ctrl+Alt or chosen later stays: {keys}; the line after the press tells sent, nothing new, running and failed apart: {notice}");
        if (!keys || !notice)
        {
            return false;
        }

        if (!OutboxHolds())
        {
            return false;
        }

        // the server not reached: said once after ten minutes and three failures, taken back by the first answer
        var watch = new ServerReach.Watch();
        DateTime t0 = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        bool early = watch.Note(false, t0) || watch.Note(false, t0.AddMinutes(1)) || watch.Note(false, t0.AddMinutes(5));
        bool lost = watch.Note(false, t0.AddMinutes(10)) && watch.LostSince == t0 && !watch.Note(false, t0.AddMinutes(15));
        bool back = watch.Note(true, t0.AddMinutes(20)) && watch.LostSince is null && !watch.Note(true, t0.AddMinutes(21));
        bool woken = !watch.Note(false, t0.AddHours(1)) && !watch.Note(false, t0.AddHours(9)) && !watch.Note(true, t0.AddHours(9.1));
        Console.WriteLine($"  -> server not reached: quiet at first {!early}, said once after ten minutes {lost}, taken back {back}, no alarm after a sleep {woken}");
        if (early || !lost || !back || !woken)
        {
            return false;
        }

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
            // the program's error messages: only the last days, without the Windows user's name, once until something new is in them
            string crash = Path.Combine(folder, "crash.log");
            File.WriteAllText(crash, $"=== {DateTime.Now.AddDays(-30):yyyy-MM-dd HH:mm:ss}  Aion DPS 1.0  old\r\nlong ago\r\n\r\n=== {DateTime.Now:yyyy-MM-dd HH:mm:ss}  Aion DPS 2.0  new\r\n   at X in C:\\Users\\Erika Muster\\AppData\\x.cs\r\n\r\n");
            (int Sent, string? Error) Errors() => Task.Run(() => NetworkLogUpload.SendErrorsAsync(crash, folder, "Aahz", Send, "Akatsuki", 1304, null)).GetAwaiter().GetResult();
            online = false;
            bool errorsKept = Errors() is { Sent: 0, Error: not null } && NetworkLogUpload.HasNewErrors(crash, folder);
            online = true;
            bool errorsOnce = Errors() is { Sent: 1 } && Errors() is { Sent: 0, Error: null };
            string errors = new StreamReader(new GZipStream(new MemoryStream(Convert.FromBase64String(got[^1].Data)), CompressionMode.Decompress), Encoding.UTF8).ReadToEnd();
            File.AppendAllText(crash, $"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss}  Aion DPS 2.0  another\r\n\r\n");
            bool errorsOk = errorsKept && errorsOnce && got[^1].FileName == "crash.log" && errors.Contains("new", StringComparison.Ordinal) && errors.Contains(@"Users\user\AppData", StringComparison.Ordinal)
                && !errors.Contains("Erika", StringComparison.Ordinal) && !errors.Contains("long ago", StringComparison.Ordinal) && Errors() is { Sent: 1 };
            Console.WriteLine($"  -> the error messages go along once, only the last days and without the user's name: {errorsOk}");
            bool ok = left && first && failed && rest && same && own && errorsOk;
            Console.WriteLine($"  -> the rest of an ended run is found={left}, sent={first}, kept while offline={failed}, finished={rest}, one upload without gap or repeat={same}, other recordings stay={own}: {(ok ? "OK" : "FAILED")}");
            return ok;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
