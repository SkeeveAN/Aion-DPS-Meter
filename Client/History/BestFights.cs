using System.IO;
using Microsoft.Data.Sqlite;

namespace AionDPS.History;

/// <summary>One whole boss fight of the own character, as the history keeps it: the damage of the character on the boss, who took part, and the fight's window (first to last hit on the boss).</summary>
public sealed record PersonalFight(int Npc, int Level, string Boss, DateTime Start, DateTime End, long Own, int Group)
{
    public double Seconds => (End - Start).TotalSeconds;

    /// <summary>Damage over the time from the first to the last hit on the boss, pauses included (the iDPS rule: the window is the boss's, shared by everybody).</summary>
    public double Idps => Seconds > 0 ? Own / Seconds : 0;
}

/// <summary>A fight as the best fights page reads it from the history: the fight itself, the stay it belongs to and the file that holds the stay (null when none was written).</summary>
public sealed record StoredFight(PersonalFight Fight, int ZoneId, DateTime StayStart, string? File);

/// <summary>
/// The personal best fights: for every whole boss fight of a character the history keeps its damage, group size and window (table best_fights of the fight history, only on this PC).
/// A fight is kept when the character hit the boss, none of his hits is an estimate (a crowded world boss: only exact lines count) and the boss was killed or nothing is known about its
/// hit points. Only bosses of the boss catalog count, so a training dummy or an ordinary monster never gets in.
/// </summary>
public static class BestFights
{
    /// <summary>The whole fights of the character in a stay (null when there are none); <paramref name="character"/> is the name the capture gave the own character.</summary>
    internal static List<PersonalFight>? Of(SessionInfo session, SessionAnalysis analysis, string character)
    {
        if (character.Length == 0 || session.Bosses.Count == 0)
        {
            return null;
        }

        HashSet<int> own = session.Names.Where(kv => string.Equals(kv.Value, character, StringComparison.Ordinal)).Select(kv => kv.Key).ToHashSet();
        if (own.Count == 0)
        {
            return null;
        }

        var result = new List<PersonalFight>();
        foreach (BossAttempt attempt in analysis.Attempts)
        {
            // a boss of the catalog; killed, or at least not shown to be a partial fight
            if (!session.Bosses.TryGetValue(attempt.TargetId, out (int Npc, int Level) boss) || (!attempt.Killed && attempt.Check is not null) || attempt.Duration.TotalSeconds < 1)
            {
                continue;
            }

            var hits = session.Data.Events
                .Where(e => !e.IsHeal && e.TargetObjectId == attempt.TargetId && e.Timestamp >= attempt.Start && e.Timestamp <= attempt.End)
                .ToList();
            var mine = hits.Where(e => own.Contains(e.SourceObjectId)).ToList();
            if (mine.Count == 0 || mine.Any(e => e.Estimated))
            {
                continue;
            }

            int group = hits.Select(e => e.SourceObjectId).Distinct()
                .Where(id => own.Contains(id) || session.Classes.ContainsKey(id))
                .Select(id => own.Contains(id) ? character : session.Names.GetValueOrDefault(id) ?? "#" + id)
                .Distinct().Count();
            result.Add(new PersonalFight(boss.Npc, boss.Level, attempt.Name, attempt.Start, attempt.End, mine.Sum(e => e.Amount), Math.Max(1, group)));
        }

        return result.Count > 0 ? result : null;
    }

    /// <summary>Writes the fights of a stay into the table (inside the transaction of <see cref="FightHistory.Add"/>); one that is there already stays as it was.</summary>
    internal static void Insert(SqliteConnection db, SqliteTransaction tx, StayRecord stay, long stayMs)
    {
        if (stay.Fights is not { Count: > 0 } fights || stay.Character.Length == 0)
        {
            return;
        }

        foreach (PersonalFight f in fights)
        {
            using SqliteCommand insert = db.CreateCommand();
            insert.Transaction = tx;
            insert.CommandText = "INSERT OR IGNORE INTO best_fights (character, zone, stay_ms, npc, level, boss, start_ms, end_ms, own, grp, file) VALUES ($c,$z,$t,$n,$l,$b,$s,$e,$o,$g,NULL)";
            insert.Parameters.AddWithValue("$c", stay.Character);
            insert.Parameters.AddWithValue("$z", stay.ZoneId);
            insert.Parameters.AddWithValue("$t", stayMs);
            insert.Parameters.AddWithValue("$n", f.Npc);
            insert.Parameters.AddWithValue("$l", f.Level);
            insert.Parameters.AddWithValue("$b", f.Boss);
            insert.Parameters.AddWithValue("$s", FightHistory.Ms(f.Start));
            insert.Parameters.AddWithValue("$e", FightHistory.Ms(f.End));
            insert.Parameters.AddWithValue("$o", f.Own);
            insert.Parameters.AddWithValue("$g", f.Group);
            insert.ExecuteNonQuery();
        }
    }

    /// <summary>The characters that have fights, the one with the newest fight first.</summary>
    public static List<string> Characters()
    {
        var names = new List<string>();
        try
        {
            lock (FightHistory.Gate)
            {
                using SqliteConnection db = FightHistory.Open();
                using SqliteCommand command = db.CreateCommand();
                command.CommandText = "SELECT character FROM best_fights GROUP BY character ORDER BY MAX(start_ms) DESC";
                using SqliteDataReader r = command.ExecuteReader();
                while (r.Read())
                {
                    names.Add(r.GetString(0));
                }
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            // nothing to read
        }

        return names;
    }

    /// <summary>All stored fights of a character, oldest first.</summary>
    public static List<StoredFight> Load(string character)
    {
        var fights = new List<StoredFight>();
        try
        {
            lock (FightHistory.Gate)
            {
                using SqliteConnection db = FightHistory.Open();
                using SqliteCommand command = db.CreateCommand();
                command.CommandText = "SELECT npc, level, boss, start_ms, end_ms, own, grp, zone, stay_ms, file FROM best_fights WHERE character=$c ORDER BY start_ms";
                command.Parameters.AddWithValue("$c", character);
                using SqliteDataReader r = command.ExecuteReader();
                while (r.Read())
                {
                    string? file = r.IsDBNull(9) ? null : r.GetString(9);
                    fights.Add(new StoredFight(
                        new PersonalFight(r.GetInt32(0), r.GetInt32(1), r.GetString(2), FightHistory.Time(r.GetInt64(3)), FightHistory.Time(r.GetInt64(4)), r.GetInt64(5), r.GetInt32(6)),
                        r.GetInt32(7), FightHistory.Time(r.GetInt64(8)), file));
                }
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            // nothing to read
        }

        return fights;
    }
}
