using System.Windows;
using AionDPS.Aion2;
using AionDPS.Combat;
using AionDPS.Upload;

namespace AionDPS.Ui;

// The last instance of the live meter page: the boss fights of the instance as they were counted, kept when the meter is cleared (see LastInstanceStore).
public partial class AppCore
{
    internal readonly LastInstanceStore _lastInstance = new();
    internal int _lastCapturedEvents = -1;
    internal readonly Dictionary<(int Target, DateTime Start), (long Total, DateTime Since)> _bossGrowth = new();

    /// <summary>Where the last instance is kept for the next start; null in a run without windows, which must not touch the player's own file.</summary>
    internal string? _lastInstanceFile = Headless ? null : System.IO.Path.Combine(MeterSettings.DataDirectory, "last-instance.json");

    /// <summary>Writes the last instance to the disk (at the end of the program and before an update at once, else now and then).</summary>
    internal void SaveLastInstance(bool now)
    {
        if (_lastInstanceFile is { } file)
        {
            _lastInstance.Save(file, now);
        }
    }

    /// <summary>Takes the boss fights the meter holds (every run of every boss since the last Clear) into the store; called every second and just before the meter is cleared.</summary>
    internal void CaptureLastInstance()
    {
        if (_historyMode || _mobBossEntries.Count == 0 || _source?.Entities is not Aion2EntityDirectory directory)
        {
            return;
        }

        int count = _aggregator.Events.Count;
        if (count == _lastCapturedEvents)
        {
            return;
        }

        _lastCapturedEvents = count;
        var bosses = new List<BossSnapshot>();
        foreach (var entry in _mobBossEntries.Where(e => !e.IsPlayer))
        {
            var runs = MobBossRowsFor(entry.TargetId, ShownNames.Of(entry.Name)).ToList();
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].Damage > 0 && SnapshotBoss(directory, entry.TargetId, runs[i].Name, runs[i].Tag, i == runs.Count - 1) is { } boss)
                {
                    bosses.Add(boss);
                }
            }
        }

        if (bosses.Count > 0)
        {
            string title = Aion2.Protocol.Aion2Zones.NameOf(_lastZoneSeen, LocalizationManager.Instance.Language) ?? "";
            _lastInstance.Replace(title, bosses.OrderByDescending(b => b.Start).ToList());
        }
    }

    /// <summary>One run of one boss: the players who hit it (and its adds) with their damage, as the boss filter would list them.</summary>
    internal BossSnapshot? SnapshotBoss(Aion2EntityDirectory directory, int targetId, string name, MobBossTag tag, bool lastRun)
    {
        List<DamageEvent> hits = MeterRows.ShownFightHits(_aggregator.Events.Where(ev => !ev.IsHeal), targetId, tag.WindowStart, tag.WindowEnd);
        var onBoss = hits.Where(e => e.TargetObjectId == targetId).ToList();
        if (onBoss.Count == 0)
        {
            return null;
        }

        DateTime start = onBoss.Min(e => e.Timestamp), end = onBoss.Max(e => e.Timestamp);
        double seconds = BossFight.SecondsOnTarget(hits, targetId);
        var bySource = hits.GroupBy(e => e.SourceObjectId).ToDictionary(g => g.Key, g => (Damage: g.Sum(e => (long)e.Amount), Hits: g.Count()));
        var rows = new List<PlayerRow>();
        foreach (var (id, value) in bySource.Where(kv => MeterRows.IsPlayerName(kv.Key)).OrderByDescending(kv => kv.Value.Damage))
        {
            // a stranger passing by with one single hit is no row (as in the meter's own list)
            if (id != directory.LocalPlayerId && value.Hits <= 1 && directory.NameFor(id) is { } known && known.StartsWith("Player #", StringComparison.Ordinal))
            {
                continue;
            }

            var row = new PlayerRow(id);
            MeterRows.ApplyIdentity(row, id);
            row.Damage = value.Damage;
            row.Dps = seconds > 0 ? value.Damage / seconds : null;
            row.Faction = directory.FactionOf(id) ?? "";
            rows.Add(row);
        }

        long total = LastInstanceStore.Ranked(rows).Sum(r => r.Damage);
        bool wiped = name.Contains("\U0001F480", StringComparison.Ordinal);
        bool killed = lastRun && !wiped && Uploads.BossFightFinished(targetId);
        // a fight is "running" while its damage keeps growing (a change within the last 15 seconds)
        var key = (targetId, start);
        long damageOnBoss = onBoss.Sum(e => (long)e.Amount);
        if (!_bossGrowth.TryGetValue(key, out var seen) || seen.Total != damageOnBoss)
        {
            _bossGrowth[key] = seen = (damageOnBoss, DateTime.UtcNow);
        }

        return new BossSnapshot
        {
            TargetId = targetId, Name = name, Start = start, End = end, Seconds = seconds, Killed = killed, Wiped = wiped,
            Running = lastRun && !killed && !wiped && (DateTime.UtcNow - seen.Since).TotalSeconds < 15, Total = total, Rows = rows,
            Own = rows.Where(r => directory.IsLocalPlayer(r.ObjectId)).Select(r => r.ObjectId).ToList(), Group = rows.Where(r => _groupNames.Contains(r.Name)).Select(r => r.ObjectId).ToList(),
        };
    }

    /// <summary>An upload answered with the number of the fight: the boss of the last instance that started then gets its link.</summary>
    internal void NoteEncounterLink(EncounterUploadRequest request, UploadResult result)
    {
        if (result is { Success: true, EncounterId: int id })
        {
            _lastInstance.SetEncounterId(request.StartedAt, id);
        }
    }

    /// <summary>The copy buttons under a boss of the last instance: 0 the link, 1 the chat text (one part per click), 2 the table for Discord (with the link).</summary>
    internal void CopyBossOfLastInstance(BossSnapshot boss, int what)
    {
        switch (what)
        {
            case 0 when boss.Link.Length > 0:
                Copying.CopyTextToClipboardIfAny(boss.Link, LocalizationManager.Instance["Copy.NoLink"]);
                break;
            case 1:
                Copying.CopyChatLineChunk(Copying.BuildDmgChatLine(boss.Rows, boss.Name), LocalizationManager.Instance["Copy.NoDamage"]);
                break;
            case 2:
            {
                string table = Copying.DamageTable(boss.Rows);
                if (table.Length > 0 && boss.Link.Length > 0)
                {
                    table += "\n" + boss.Link;
                }

                Copying.CopyTextToClipboardIfAny(table, LocalizationManager.Instance["Copy.NoDamage"]);
                break;
            }
        }
    }
}
