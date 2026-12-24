using System.IO;
using Microsoft.Data.Sqlite;
using AionDPS.Aion2;

namespace AionDPS.History;

/// <summary>A character of the ledger: the permanent id of the game (0x43E3), its server and the name once the own character record named it.</summary>
public sealed record WalletCharacter(int CharId, int ServerId, string Name, long LastMs);

/// <summary>
/// The Kinah/AP ledger in the history database (table <c>wallet_log</c>, written by <see cref="Aion2Ledger"/>). Strictly local: nothing of it is part of an upload.
/// Kept like the other logs: 90 days in full, then one row per day, character and currency (the last balance, the day's sum); kill rows are bundled per day after 30 days.
/// </summary>
public static class WalletLog
{
    public static void Write(IReadOnlyList<WalletEntry> entries, IReadOnlyList<WalletStorageReading> storage)
    {
        if (entries.Count == 0 && storage.Count == 0)
        {
            return;
        }

        try
        {
            lock (FightHistory.Gate)
            {
                using SqliteConnection db = FightHistory.Open();
                using SqliteTransaction tx = db.BeginTransaction();
                foreach (WalletEntry e in entries)
                {
                    using SqliteCommand add = db.CreateCommand();
                    add.Transaction = tx;
                    add.CommandText = "INSERT INTO wallet_log (ts_ms, char_id, server_id, currency, balance, delta, source, detail, zone, flags) VALUES ($t,$c,$s,$u,$b,$d,$o,$e,$z,$f)";
                    add.Parameters.AddWithValue("$t", e.TsMs);
                    add.Parameters.AddWithValue("$c", e.CharId);
                    add.Parameters.AddWithValue("$s", e.ServerId);
                    add.Parameters.AddWithValue("$u", (int)e.Currency);
                    add.Parameters.AddWithValue("$b", e.Balance);
                    add.Parameters.AddWithValue("$d", e.Delta);
                    add.Parameters.AddWithValue("$o", e.Source.ToString().ToLowerInvariant());
                    add.Parameters.AddWithValue("$e", e.Detail);
                    add.Parameters.AddWithValue("$z", e.Zone);
                    add.Parameters.AddWithValue("$f", (int)e.Flags);
                    add.ExecuteNonQuery();
                }

                foreach (WalletStorageReading s in storage)
                {
                    using SqliteCommand last = db.CreateCommand();
                    last.Transaction = tx;
                    last.CommandText = "SELECT bound, free FROM wallet_storage WHERE char_id=$c AND place=$p ORDER BY ts_ms DESC LIMIT 1";
                    last.Parameters.AddWithValue("$c", s.CharId);
                    last.Parameters.AddWithValue("$p", s.Place);
                    using (SqliteDataReader r = last.ExecuteReader())
                    {
                        if (r.Read() && r.GetInt64(0) == s.Bound && r.GetInt64(1) == s.Free)
                        {
                            continue; // only a change is a row
                        }
                    }

                    using SqliteCommand add = db.CreateCommand();
                    add.Transaction = tx;
                    add.CommandText = "INSERT INTO wallet_storage (ts_ms, char_id, server_id, place, bound, free) VALUES ($t,$c,$s,$p,$b,$f)";
                    add.Parameters.AddWithValue("$t", s.TsMs);
                    add.Parameters.AddWithValue("$c", s.CharId);
                    add.Parameters.AddWithValue("$s", s.ServerId);
                    add.Parameters.AddWithValue("$p", s.Place);
                    add.Parameters.AddWithValue("$b", s.Bound);
                    add.Parameters.AddWithValue("$f", s.Free);
                    add.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            // not written now (the rows are lost, the next balance heals the line)
        }
    }

    /// <summary>A character the replay of a recording named: the id of the game (0x43E3), its server and the name of the own character record.</summary>
    public sealed record HistoricName(int CharId, int ServerId, string Name);

    private const long SameMoment = 1000;
    private const long Day = 86_400_000;

    /// <summary>
    /// Puts the rows a replay of an old recording calculated into the ledger, in any order of the recordings and without doubling what the live capture wrote already. Returns the number of rows added.
    /// <para>A row is not added when (1) the live run or an earlier read has it: same character and currency, within one second, same balance and same change (a start or gap row: same balance only - its
    /// change depends on what lay before it, see below), each existing row matching once; or (2) the day was thinned already (a "day" row of that character and currency): its single rows are gone, adding them would count the day twice
    /// (the same for a kill of a day whose kills are bundled).
    /// A row that is there already takes the source of this reading when the rules know more by now (<see cref="Rename"/>): that is how a recording read again names old rows.
    /// Rows of the unknown character (a recording that began in the middle of a session) are not added.</para>
    /// <para>The balance before the first login of a recording is unknown to the replay (it begins with the start row, change 0). The change of such a row, and of the first row after a
    /// stretch with no recording, is the difference to the balance before it in the database, so it is settled here and again after every insert (<see cref="Relink"/>): whichever recording
    /// comes first, the start and gap rows end up with the same change as if the recordings had been read in time order.</para>
    /// </summary>
    public static int AddHistoric(IReadOnlyList<WalletEntry> entries, IReadOnlyList<HistoricName> names)
    {
        int added = 0;
        try
        {
            lock (FightHistory.Gate)
            {
                using SqliteConnection db = FightHistory.Open();
                using SqliteTransaction tx = db.BeginTransaction();
                added = AddHistoric(db, tx, entries, names);
                tx.Commit();
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            // not added now; the recording stays unread and is tried again
            return -1;
        }

        return added;
    }

    internal static int AddHistoric(SqliteConnection db, SqliteTransaction tx, IReadOnlyList<WalletEntry> entries, IReadOnlyList<HistoricName> names)
    {
        int added = 0;
        var touched = new HashSet<int>();
        var used = new HashSet<long>();
        foreach (WalletEntry e in entries.Where(e => e.CharId != 0).Select((e, i) => (e, i)).OrderBy(x => x.e.TsMs).ThenBy(x => x.i).Select(x => x.e))
        {
            bool boundary = (e.Flags & (WalletFlags.StartUnknown | WalletFlags.Gap)) != 0;
            using (SqliteCommand day = db.CreateCommand())
            {
                day.Transaction = tx;
                day.CommandText = "SELECT 1 FROM wallet_log WHERE char_id=$c AND currency=$u AND (source='day' OR $k AND source='kill' AND detail LIKE 'n=%') AND ts_ms/86400000=$d LIMIT 1";
                day.Parameters.AddWithValue("$k", e.Source == WalletSource.Kill);
                day.Parameters.AddWithValue("$c", e.CharId);
                day.Parameters.AddWithValue("$u", (int)e.Currency);
                day.Parameters.AddWithValue("$d", e.TsMs / Day);
                if (day.ExecuteScalar() is not null)
                {
                    continue;
                }
            }

            long known = 0;
            using (SqliteCommand find = db.CreateCommand())
            {
                find.Transaction = tx;
                find.CommandText = "SELECT rowid, delta, flags FROM wallet_log WHERE char_id=$c AND currency=$u AND balance=$b AND ts_ms BETWEEN $f AND $t";
                find.Parameters.AddWithValue("$c", e.CharId);
                find.Parameters.AddWithValue("$u", (int)e.Currency);
                find.Parameters.AddWithValue("$b", e.Balance);
                find.Parameters.AddWithValue("$f", e.TsMs - SameMoment);
                find.Parameters.AddWithValue("$t", e.TsMs + SameMoment);
                using SqliteDataReader r = find.ExecuteReader();
                while (r.Read())
                {
                    bool theirBoundary = (r.GetInt32(2) & (int)(WalletFlags.StartUnknown | WalletFlags.Gap)) != 0;
                    if ((boundary && theirBoundary || !boundary && !theirBoundary && r.GetInt64(1) == e.Delta) && used.Add(r.GetInt64(0)))
                    {
                        known = r.GetInt64(0);
                        break;
                    }
                }
            }

            if (known != 0)
            {
                if (e.Source != WalletSource.Unknown)
                {
                    Rename(db, tx, known, e);
                }

                continue;
            }

            using SqliteCommand add = db.CreateCommand();
            add.Transaction = tx;
            add.CommandText = "INSERT INTO wallet_log (ts_ms, char_id, server_id, currency, balance, delta, source, detail, zone, flags) VALUES ($t,$c,$s,$u,$b,$d,$o,$e,$z,$f); SELECT last_insert_rowid();";
            add.Parameters.AddWithValue("$t", e.TsMs);
            add.Parameters.AddWithValue("$c", e.CharId);
            add.Parameters.AddWithValue("$s", e.ServerId);
            add.Parameters.AddWithValue("$u", (int)e.Currency);
            add.Parameters.AddWithValue("$b", e.Balance);
            add.Parameters.AddWithValue("$d", e.Delta);
            add.Parameters.AddWithValue("$o", e.Source.ToString().ToLowerInvariant());
            add.Parameters.AddWithValue("$e", e.Detail);
            add.Parameters.AddWithValue("$z", e.Zone);
            add.Parameters.AddWithValue("$f", (int)e.Flags);
            used.Add(Convert.ToInt64(add.ExecuteScalar())); // an added row is not matched again by a later row of the same moment
            touched.Add(e.CharId);
            added++;
        }

        foreach (int charId in touched)
        {
            Relink(db, tx, charId);
        }

        foreach (HistoricName n in names.Where(n => n.CharId != 0 && n.Name.Length > 0))
        {
            using SqliteCommand q = db.CreateCommand();
            q.Transaction = tx;
            q.CommandText = "INSERT OR IGNORE INTO wallet_char (char_id, server_id, name) VALUES ($c,$s,$n)"; // a name the live capture knew stays
            q.Parameters.AddWithValue("$c", n.CharId);
            q.Parameters.AddWithValue("$s", n.ServerId);
            q.Parameters.AddWithValue("$n", n.Name);
            q.ExecuteNonQuery();
        }

        return added;
    }

    /// <summary>Gives a row the source, detail and proof of a newer reading, unless the row has a proven source and the reading only one told from the moment.</summary>
    private static void Rename(SqliteConnection db, SqliteTransaction tx, long rowId, WalletEntry e)
    {
        using SqliteCommand q = db.CreateCommand();
        q.Transaction = tx;
        q.CommandText = "UPDATE wallet_log SET source=$o, detail=$e, flags=$f WHERE rowid=$r AND ($f & 2 = 0 OR source='unknown' OR flags & 2 <> 0)";
        q.Parameters.AddWithValue("$o", e.Source.ToString().ToLowerInvariant());
        q.Parameters.AddWithValue("$e", e.Detail);
        q.Parameters.AddWithValue("$f", (int)e.Flags);
        q.Parameters.AddWithValue("$r", rowId);
        q.ExecuteNonQuery();
    }

    /// <summary>
    /// Settles the start and gap rows of a character: the change of such a row is its balance minus the balance of the row before it (any source, a thinned day row included); none before it: a start row with
    /// change 0; the same balance as before: no row at all (nothing changed between). Only rows of source "unknown" with a start or gap flag are touched.
    /// </summary>
    internal static void Relink(SqliteConnection db, SqliteTransaction tx, int charId)
    {
        var rows = new List<(long RowId, long Ts, int Currency, long Balance, long Delta, int Flags)>();
        using (SqliteCommand q = db.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = "SELECT rowid, ts_ms, currency, balance, delta, flags FROM wallet_log WHERE char_id=$c AND source='unknown' AND (flags & 5)<>0";
            q.Parameters.AddWithValue("$c", charId);
            using SqliteDataReader r = q.ExecuteReader();
            while (r.Read())
            {
                rows.Add((r.GetInt64(0), r.GetInt64(1), r.GetInt32(2), r.GetInt64(3), r.GetInt64(4), r.GetInt32(5)));
            }
        }

        foreach (var row in rows)
        {
            long? before = null;
            using (SqliteCommand p = db.CreateCommand())
            {
                p.Transaction = tx;
                p.CommandText = "SELECT balance FROM wallet_log WHERE char_id=$c AND currency=$u AND (ts_ms<$t OR (ts_ms=$t AND rowid<$r)) ORDER BY ts_ms DESC, rowid DESC LIMIT 1";
                p.Parameters.AddWithValue("$c", charId);
                p.Parameters.AddWithValue("$u", row.Currency);
                p.Parameters.AddWithValue("$t", row.Ts);
                p.Parameters.AddWithValue("$r", row.RowId);
                if (p.ExecuteScalar() is long v)
                {
                    before = v;
                }
            }

            using SqliteCommand fix = db.CreateCommand();
            fix.Transaction = tx;
            fix.Parameters.AddWithValue("$r", row.RowId);
            if (before is null)
            {
                fix.CommandText = "UPDATE wallet_log SET delta=0, flags=(flags & ~4) | 1 WHERE rowid=$r";
            }
            else if (before == row.Balance)
            {
                fix.CommandText = "DELETE FROM wallet_log WHERE rowid=$r";
            }
            else
            {
                fix.CommandText = "UPDATE wallet_log SET delta=$d, flags=(flags & ~1) | 4 WHERE rowid=$r";
                fix.Parameters.AddWithValue("$d", row.Balance - before.Value);
            }

            fix.ExecuteNonQuery();
        }
    }

    /// <summary>The last balances of a character (bound, free, AP; null for one with no row), the start of a new run.</summary>
    public static long?[]? LastBalances(int charId)
    {
        try
        {
            lock (FightHistory.Gate)
            {
                using SqliteConnection db = FightHistory.Open();
                var result = new long?[3];
                bool any = false;
                for (int i = 0; i < 3; i++)
                {
                    using SqliteCommand q = db.CreateCommand();
                    q.CommandText = "SELECT balance FROM wallet_log WHERE char_id=$c AND currency=$u ORDER BY ts_ms DESC, rowid DESC LIMIT 1";
                    q.Parameters.AddWithValue("$c", charId);
                    q.Parameters.AddWithValue("$u", i);
                    if (q.ExecuteScalar() is long v)
                    {
                        result[i] = v;
                        any = true;
                    }
                }

                return any ? result : null;
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void NoteName(int charId, int serverId, string name)
    {
        try
        {
            lock (FightHistory.Gate)
            {
                using SqliteConnection db = FightHistory.Open();
                using SqliteCommand q = db.CreateCommand();
                q.CommandText = "INSERT INTO wallet_char (char_id, server_id, name) VALUES ($c,$s,$n) ON CONFLICT(char_id) DO UPDATE SET server_id=$s, name=$n";
                q.Parameters.AddWithValue("$c", charId);
                q.Parameters.AddWithValue("$s", serverId);
                q.Parameters.AddWithValue("$n", name);
                q.ExecuteNonQuery();
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            // the id stays without a name
        }
    }

    /// <summary>The characters with rows, newest first, with their names where known.</summary>
    public static List<WalletCharacter> Characters()
    {
        var list = new List<WalletCharacter>();
        try
        {
            lock (FightHistory.Gate)
            {
                using SqliteConnection db = FightHistory.Open();
                using SqliteCommand q = db.CreateCommand();
                q.CommandText = "SELECT l.char_id, MAX(l.server_id), IFNULL(c.name,''), MAX(l.ts_ms) FROM wallet_log l LEFT JOIN wallet_char c ON c.char_id=l.char_id GROUP BY l.char_id ORDER BY MAX(l.ts_ms) DESC";
                using SqliteDataReader r = q.ExecuteReader();
                while (r.Read())
                {
                    list.Add(new WalletCharacter(r.GetInt32(0), r.GetInt32(1), r.GetString(2), r.GetInt64(3)));
                }
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            // none
        }

        return list;
    }

    public static List<WalletEntry> Query(int charId, long fromMs = 0)
    {
        var list = new List<WalletEntry>();
        try
        {
            lock (FightHistory.Gate)
            {
                using SqliteConnection db = FightHistory.Open();
                using SqliteCommand q = db.CreateCommand();
                q.CommandText = "SELECT ts_ms, char_id, server_id, currency, balance, delta, source, detail, zone, flags FROM wallet_log WHERE char_id=$c AND ts_ms>=$f ORDER BY ts_ms, rowid LIMIT 400000";
                q.Parameters.AddWithValue("$c", charId);
                q.Parameters.AddWithValue("$f", fromMs);
                using SqliteDataReader r = q.ExecuteReader();
                while (r.Read())
                {
                    list.Add(new WalletEntry(r.GetInt64(0), r.GetInt32(1), r.GetInt32(2), (WalletCurrency)r.GetInt32(3), r.GetInt64(4), r.GetInt64(5), SourceOf(r.GetString(6)), r.GetString(7), r.GetInt32(8), (WalletFlags)r.GetInt32(9)));
                }
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            // none
        }

        return list;
    }

    public static WalletSource SourceOf(string stored) => Enum.TryParse(stored, true, out WalletSource s) ? s : WalletSource.Unknown;

    /// <summary>The newest reading of a storage place of the character (Place: 15 character storage, 2 account storage).</summary>
    public static WalletStorageReading? Storage(int charId, int place)
    {
        try
        {
            lock (FightHistory.Gate)
            {
                using SqliteConnection db = FightHistory.Open();
                using SqliteCommand q = db.CreateCommand();
                q.CommandText = place == Aion2Stock.AccountStorageContainer
                    ? "SELECT ts_ms, char_id, server_id, place, bound, free FROM wallet_storage WHERE place=$p ORDER BY ts_ms DESC LIMIT 1"
                    : "SELECT ts_ms, char_id, server_id, place, bound, free FROM wallet_storage WHERE place=$p AND char_id=$c ORDER BY ts_ms DESC LIMIT 1";
                q.Parameters.AddWithValue("$p", place);
                q.Parameters.AddWithValue("$c", charId);
                using SqliteDataReader r = q.ExecuteReader();
                return r.Read() ? new WalletStorageReading(r.GetInt64(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt64(4), r.GetInt64(5)) : null;
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Deletes everything of the ledger (the settings' "delete" button).</summary>
    public static void DeleteAll()
    {
        try
        {
            lock (FightHistory.Gate)
            {
                using SqliteConnection db = FightHistory.Open();
                using SqliteCommand q = db.CreateCommand();
                q.CommandText = "DELETE FROM wallet_log; DELETE FROM wallet_storage; DELETE FROM wallet_char;";
                q.ExecuteNonQuery();
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            // stays
        }
    }

    /// <summary>The thinning, called inside <see cref="GameLog.Maintain"/>: kill rows older than 30 days become one row per day, everything older than 90 days one row per day.</summary>
    internal static string ThinSql => @"
INSERT INTO wallet_log (ts_ms, char_id, server_id, currency, balance, delta, source, detail, zone, flags)
  SELECT MAX(ts_ms), char_id, MAX(server_id), currency,
    (SELECT b.balance FROM wallet_log b WHERE b.char_id=a.char_id AND b.currency=a.currency AND b.source='kill' AND b.detail NOT LIKE 'n=%' AND b.ts_ms/86400000=a.ts_ms/86400000 AND b.ts_ms<$thirty ORDER BY b.ts_ms DESC, b.rowid DESC LIMIT 1),
    SUM(delta), 'kill', 'n='||COUNT(*), MAX(zone), MAX(flags)
  FROM wallet_log a WHERE ts_ms<$thirty AND source='kill' AND detail NOT LIKE 'n=%' GROUP BY char_id, currency, ts_ms/86400000;
DELETE FROM wallet_log WHERE ts_ms<$thirty AND source='kill' AND detail NOT LIKE 'n=%';
INSERT INTO wallet_log (ts_ms, char_id, server_id, currency, balance, delta, source, detail, zone, flags)
  SELECT MAX(ts_ms), char_id, MAX(server_id), currency,
    (SELECT b.balance FROM wallet_log b WHERE b.char_id=a.char_id AND b.currency=a.currency AND b.source<>'day' AND b.ts_ms/86400000=a.ts_ms/86400000 AND b.ts_ms<$ninety ORDER BY b.ts_ms DESC, b.rowid DESC LIMIT 1),
    SUM(delta), 'day', 'n='||COUNT(*), MAX(zone), MAX(flags)
  FROM wallet_log a WHERE ts_ms<$ninety AND source<>'day' GROUP BY char_id, currency, ts_ms/86400000;
DELETE FROM wallet_log WHERE ts_ms<$ninety AND source<>'day';
DELETE FROM wallet_storage WHERE ts_ms<$ninety AND rowid NOT IN (SELECT MAX(rowid) FROM wallet_storage WHERE ts_ms<$ninety GROUP BY char_id, place, ts_ms/86400000);";
}
