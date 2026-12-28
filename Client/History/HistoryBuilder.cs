using System.Diagnostics;
using System.IO;
using System.Text.Json;
using AionDPS.Aion2;

namespace AionDPS.History;

/// <summary>
/// Works through the recordings of earlier runs (%AppData%\\Aion DPS Meter\\Debug\\aion2-*.jsonl) once: each file is replayed by a child process of the program
/// (<c>aion2-history</c>, no window, low priority - a replay changes global state the live capture must not share) and its stays and boss fights go into
/// <see cref="FightHistory"/>. A file is read once; the one still being written is left alone.
/// </summary>
public static class HistoryBuilder
{
    private static bool _running;

    /// <summary>Added to the key of a recording that was read for the personal best fights too.</summary>
    private const string BestFightsMarker = "|best1";

    /// <summary>Added to the key of a recording that was read for the Kinah/AP history too. A new number reads every recording once more: the rows that are there take the names newer rules give them.</summary>
    private const string WalletMarker = "|wallet2";

    /// <summary>What the child hands back: the stays with their boss fights, the looks at the account's characters at the logins, the Kinah/AP rows of the recording (inside the file only, see
    /// <see cref="WalletLog.AddHistoric(IReadOnlyList{WalletEntry}, IReadOnlyList{WalletLog.HistoricName})"/>) and the names of the characters they belong to.</summary>
    public sealed record ChildResult(List<StayRecord> Stays, List<GameLog.CharacterRow> Characters, List<WalletEntry>? Wallet = null, List<WalletLog.HistoricName>? WalletNames = null);

    public static string FileKey(FileInfo file) => file.Name + "|" + file.Length;

    /// <summary>Starts the background work (once at a time); <paramref name="done"/> is called when a file was added.</summary>
    public static void Start(Action? done)
    {
        if (_running)
        {
            return;
        }

        _running = true;
        _ = Task.Run(() =>
        {
            try
            {
                string folder = Aion2.Capture.DebugRecording.FolderPath;
                if (!Directory.Exists(folder))
                {
                    return;
                }

                // the saved sessions (by hand or automatic) first: they are quick
                foreach (string dir in new[] { SessionFile.DefaultDirectory, SessionFile.DefaultAutoFolder }.Where(Directory.Exists).Distinct())
                {
                    foreach (FileInfo saved in new DirectoryInfo(dir).GetFiles("*" + SessionFile.Extension).OrderByDescending(f => f.LastWriteTime))
                    {
                        if (FightHistory.WasRead(FileKey(saved)))
                        {
                            continue;
                        }

                        try
                        {
                            var loaded = SessionFile.Load(saved.FullName);
                            var recorder = new SessionRecorder(_ => SessionKind.Map);
                            SessionInfo stay = Ui.SessionManagerWindow.Import(recorder, loaded);
                            if (FightHistory.Summarize(stay) is { } record)
                            {
                                FightHistory.Add(new[] { record });
                            }

                            FightHistory.MarkRead(FileKey(saved));
                            done?.Invoke();
                        }
                        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
                        {
                            // a file that cannot be read stays out
                        }
                    }
                }

                foreach (FileInfo file in new DirectoryInfo(folder).GetFiles("aion2-*.jsonl").OrderByDescending(f => f.LastWriteTime))
                {
                    // a recording read before the personal best fights existed is read once more for them (the marker "|best1" says it was); the stays are known then, only the fights are added
                    string key = FileKey(file);
                    if (DateTime.Now - file.LastWriteTime < TimeSpan.FromMinutes(3) || FightHistory.WasRead(key) && FightHistory.WasRead(key + BestFightsMarker) && FightHistory.WasRead(key + WalletMarker))
                    {
                        continue;
                    }

                    if (ReadOne(file.FullName))
                    {
                        FightHistory.MarkRead(key);
                        FightHistory.MarkRead(key + BestFightsMarker);
                        FightHistory.MarkRead(key + WalletMarker);
                        done?.Invoke();
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // nothing to work through
            }
            finally
            {
                GameLog.Maintain();
                _running = false;
            }
        });
    }

    /// <summary>The character a recording is named after; empty when the game had not named one.</summary>
    internal static string OwnerOf(string path)
    {
        string file = Path.GetFileNameWithoutExtension(path), name = file[(file.LastIndexOf('-') + 1)..];
        return name == Aion2.Capture.DebugRecording.NoName ? "" : name;
    }

    private static bool ReadOne(string path)
    {
        string output = Path.Combine(Path.GetTempPath(), "aion2-history-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            string own = OwnerOf(path);
            var start = new ProcessStartInfo(Environment.ProcessPath ?? "", $"aion2-history \"{path}\" \"{output}\" \"{own}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            };
            using Process? child = Process.Start(start);
            if (child is null)
            {
                return false;
            }

            try
            {
                child.PriorityClass = ProcessPriorityClass.BelowNormal;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // the priority stays
            }

            if (!child.WaitForExit(10 * 60 * 1000) || child.ExitCode != 0 || !File.Exists(output))
            {
                return false;
            }

            var result = JsonSerializer.Deserialize<ChildResult>(File.ReadAllText(output));
            if (result is not null)
            {
                FightHistory.Add(result.Stays);
                GameLog.AddHistoric(result.Characters);
                if (WalletLog.AddHistoric(result.Wallet ?? new(), result.WalletNames ?? new()) < 0)
                {
                    return false; // the ledger rows could not be written: the file stays unread
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
        finally
        {
            try
            {
                File.Delete(output);
            }
            catch (IOException)
            {
                // a temporary file stays
            }
        }
    }

    /// <summary>The child's work: replay a recording and write its stays with their boss fights as JSON.</summary>
    public static int RunChild(string path, string output, string? ownName)
    {
        const int serverPort = 13328;
        var protocol = Aion2.Protocol.Aion2Protocol.Load();
        using var source = new Aion2PacketCombatSource(protocol);
        (source.Entities as Aion2EntityDirectory)?.SetConfiguredLocalName(ownName);
        var stays = new SessionRecorder(zone => Aion2.Protocol.Aion2Zones.IsInstance(zone) ? SessionKind.Instance : SessionKind.Map);
        if (source.Entities is Aion2EntityDirectory directory)
        {
            stays.Identify = id => (directory.NameFor(id) ?? directory.MonsterNameFor(id), directory.ClassOf(id));
            stays.IdentifyBoss = id => Ui.AppCore.BossOf(directory, id);
            stays.HpSource = (id, from, to) =>
            {
                var samples = directory.HitPoints.SamplesAround(id, from, to);
                return samples.Count < 2 ? null : new TargetHp(directory.HitPoints.HighestSeen(id) ?? 0, samples, directory.HitPoints.ResetsOf(id));
            };
        }

        // a replay must not write to the real pet-farm log
        PetFarmLog.PathOverride = Path.Combine(Path.GetTempPath(), "aion2-history-pet-farm.log");
        DateTime last = DateTime.MinValue, now = DateTime.MinValue, lastLook = DateTime.MinValue;
        var looks = new List<GameLog.CharacterRow>();
        // the Kinah/AP history: an own engine (no seed, nothing shared with the live ledger) fed by the frame tap, with the zone of that moment
        var wallet = new WalletEngine();
        var walletRows = new List<WalletEntry>();
        var walletNames = new Dictionary<int, WalletLog.HistoricName>();
        var walletChars = new HashSet<int>();
        DateTime lastFlush = DateTime.MinValue, bound = default;
        var directoryOfReplay = source.Entities as Aion2EntityDirectory;
        Aion2.Protocol.Aion2FrameDecoder.FrameTap = (opcode, frame, at) =>
        {
            if (WalletEngine.IsRelevant(opcode))
            {
                wallet.Feed(opcode, WalletEngine.NeedsBytes(opcode) ? frame.ToArray() : null, at, directoryOfReplay?.ZoneId ?? 0);
            }
        };
        Aion2Tickets.Reset();
        // the characters of the account as the logins listed them: one look at most every ten minutes of the recording
        Aion2Tickets.Changed += () =>
        {
            if (now - lastLook < TimeSpan.FromMinutes(10))
            {
                return;
            }

            lastLook = now;
            foreach (TicketCharacter c in Aion2Tickets.Snapshot())
            {
                if (c.ItemLevel > 0)
                {
                    looks.Add(new GameLog.CharacterRow(now, c.Name, c.ServerId, c.ClassCode, c.Level, c.ItemLevel, c.Legion, c.LastOnlineMs));
                }
            }
        };
        foreach (Aion2.Capture.TcpSegment segment in Aion2.Capture.SegmentRecording.Read(path))
        {
            bool fromServer = segment.Source.EndsWith(":" + serverPort, StringComparison.Ordinal);
            if (!fromServer && !segment.Destination.EndsWith(":" + serverPort, StringComparison.Ordinal))
            {
                continue;
            }

            now = segment.Timestamp;
            source.Ingest(segment with { FromServer = fromServer });
            Combat.Sources.CombatBatch polled = source.Poll(false);
            foreach (var ev in polled.Damage)
            {
                if (ev.Timestamp > last)
                {
                    last = ev.Timestamp;
                }
            }

            if (now - lastFlush >= TimeSpan.FromSeconds(1))
            {
                lastFlush = now;
                walletRows.AddRange(wallet.Flush(now));
                // the name of the character, as the live ledger binds it: the own character record of the login names the id of 0x43E3
                (int charId, int server) = (wallet.CurrentCharacter, wallet.CurrentServer);
                if (charId != 0)
                {
                    walletChars.Add(charId);
                    if (directoryOfReplay?.LocalCharacter is { } me && me.ReceivedAt != bound) // the server number of 0x43E3 is not the one of the character record: not compared
                    {
                        bound = me.ReceivedAt;
                        walletNames[charId] = new WalletLog.HistoricName(charId, server, me.Name);
                    }
                }
            }

            stays.Feed(polled);
            if (source.Entities is Aion2EntityDirectory owners)
            {
                foreach ((int summon, int owner) in owners.DrainResolvedOwners())
                {
                    stays.Reattribute(summon, owner);
                }
            }
        }

        if (last > DateTime.MinValue)
        {
            stays.CloseCurrent(last);
        }

        var records = new List<StayRecord>();
        foreach (SessionInfo stay in stays.Sessions)
        {
            if (FightHistory.Summarize(stay, ownName ?? "") is { } record)
            {
                records.Add(record);
            }
        }

        Aion2.Protocol.Aion2FrameDecoder.FrameTap = null;
        walletRows.AddRange(wallet.Flush(now.AddMinutes(1)));
        // a recording of one character with no own record seen in time: the name of the file
        if (walletChars.Count == 1 && !string.IsNullOrEmpty(ownName) && !walletNames.ContainsKey(walletChars.First()))
        {
            int only = walletChars.First();
            walletNames[only] = new WalletLog.HistoricName(only, walletRows.FirstOrDefault(r => r.CharId == only)?.ServerId ?? 0, ownName);
        }

        File.WriteAllText(output, JsonSerializer.Serialize(new ChildResult(records, looks, walletRows, walletNames.Values.ToList())));
        return 0;
    }
}
