using System.Buffers.Binary;
using Microsoft.Data.Sqlite;
using AionDPS.Aion2;
using AionDPS.History;

namespace AionDPS.Combat;

/// <summary>The Kinah/AP ledger: delta per character, the start in the middle of a session, the source rules (made-up frames) and the page's sums.</summary>
public static class SelfCheckWallet
{
    private const int Bound = WalletEngine.KinahBoundId, Free = WalletEngine.KinahFreeId, Ap = WalletEngine.AbyssPointId;
    private static readonly DateTime T0 = new(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);

    private static byte[] Inventory(int opcode, int minimumLength, params (byte Kind, byte Slot, int Item, long Quantity)[] records)
    {
        var body = new List<byte> { (byte)records.Length };
        foreach (var r in records)
        {
            body.Add(r.Kind);
            body.AddRange(new byte[9]);
            var item = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(item, (uint)r.Item);
            body.AddRange(item);
            var quantity = new byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(quantity, (ulong)r.Quantity);
            body.AddRange(quantity);
            body.Add(1); // the inventory container
            body.Add(r.Slot);
            body.AddRange(new byte[12]);
        }

        while (body.Count + 2 < minimumLength)
        {
            body.Add(0);
        }

        var frame = new List<byte> { (byte)(opcode >> 8), (byte)opcode };
        frame.AddRange(body);
        return frame.ToArray();
    }

    private static byte[] Raw(int opcode, params byte[] body) => new byte[] { (byte)(opcode >> 8), (byte)opcode }.Concat(body).ToArray();

    private static byte[] OwnId(int id, int server)
    {
        var f = new byte[66];
        f[0] = 0x43;
        f[1] = 0xe3;
        f[2] = 3;
        BinaryPrimitives.WriteUInt32LittleEndian(f.AsSpan(3), (uint)id);
        BinaryPrimitives.WriteUInt16LittleEndian(f.AsSpan(8), (ushort)server);
        return f;
    }

    private static void Login(WalletEngine e, DateTime at, int id, params (byte Slot, int Item, long Quantity)[] stock)
    {
        e.Feed(WalletEngine.OpLoginStart, null, at, 1);
        e.Feed(WalletEngine.OpOwnId, OwnId(id, 1304), at, 1);
        e.Feed(WalletEngine.OpSnapshot, Inventory(0x1156, 6000, stock.Select(s => ((byte)0, s.Slot, s.Item, s.Quantity)).ToArray()), at, 1);
    }

    private static void Change(WalletEngine e, DateTime at, params (byte Kind, byte Slot, int Item, long Quantity)[] records) =>
        e.Feed(WalletEngine.OpChange, Inventory(0x1b56, 0, records), at, 1);

    public static bool Run()
    {
        Console.WriteLine("[selftest] Kinah/AP ledger (delta per character, start in a session, source rules, sums):");
        var tables = new WalletTables();
        tables.Shop[1001] = (1, 250, 0);
        tables.Shop[1002] = (10, 0, 500);
        tables.Redraw.Add(2500);
        int gear = WalletTables.Shipped.Decompose.Keys.FirstOrDefault(Aion2.Protocol.Aion2ItemNames.Knows);
        if (gear != 0)
        {
            tables.Decompose[gear] = 8000;
        }

        // 1. login: the first balances mark the start; a change is the difference to the last balance; bound Kinah is summed over its stacks (slot 5 and a new stack in slot 23)
        var e = new WalletEngine(tables);
        Login(e, T0, 100, (1, Bound, 1000), (2, Ap, 50), (7, 11111111, 1));
        Change(e, T0.AddSeconds(20), (0, 23, Bound, 500));
        e.Feed(0x048d, null, T0.AddSeconds(20), 1);
        List<WalletEntry> rows = e.Flush(T0.AddSeconds(21));
        WalletEntry? start = rows.FirstOrDefault(r => r.Currency == WalletCurrency.KinahBound && (r.Flags & WalletFlags.StartUnknown) != 0);
        WalletEntry? plus = rows.FirstOrDefault(r => r.Currency == WalletCurrency.KinahBound && r.Delta == 500);
        bool deltaOk = start is { Balance: 1000, Delta: 0, CharId: 100, ServerId: 1304 } && plus is { Balance: 1500, Source: WalletSource.Kill } && (plus.Flags & WalletFlags.FrameOnly) != 0
            && rows.Count(r => r.Currency == WalletCurrency.KinahBound) == 2;
        Console.WriteLine($"  -> start row, stacks added up by item id (1000 + new stack 500 = +500), kill from the frame of the same moment (marked frame-only): {deltaOk}");

        // 2. another character: its balance is its own (no delta against the first one), and the first one's balance is kept over the second login
        Login(e, T0.AddSeconds(100), 200, (1, Bound, 9000));
        List<WalletEntry> second = e.Flush(T0.AddSeconds(102));
        bool separate = second.Count(r => r.CharId == 200 && r.Currency == WalletCurrency.KinahBound && (r.Flags & WalletFlags.StartUnknown) != 0) == 1 && second.All(r => r.CharId == 200 && r.Delta == 0);
        Login(e, T0.AddSeconds(200), 100, (1, Bound, 1600), (2, Ap, 50));
        List<WalletEntry> back = e.Flush(T0.AddSeconds(202));
        bool gap = back.Count == 1 && back[0] is { CharId: 100, Delta: 100, Source: WalletSource.Unknown } g && (g.Flags & WalletFlags.Gap) != 0 && g.Balance == 1600;
        Console.WriteLine($"  -> second character starts its own line={separate}, back to the first: the difference of 100 is a gap between logins, source unknown={gap}");

        // 3. the program starts in the middle of a session: the first value is the start (change before it unknown), the next one a delta; the seed of an earlier run counts
        var started = new WalletEngine(tables);
        Change(started, T0, (1, 1, Bound, 700));
        Change(started, T0.AddSeconds(5), (1, 1, Bound, 800));
        List<WalletEntry> m = started.Flush(T0.AddSeconds(7));
        bool midOk = m.Count == 2 && (m[0].Flags & WalletFlags.StartUnknown) != 0 && m[0].Delta == 0 && m[1] is { Delta: 100, Balance: 800, CharId: 0, Source: WalletSource.Unknown };
        var seeded = new WalletEngine(tables) { Seed = id => id == 100 ? new long?[] { 800, null, null } : null };
        Login(seeded, T0, 100, (1, Bound, 800));
        bool seedOk = seeded.Flush(T0.AddSeconds(2)).All(r => r.Currency != WalletCurrency.KinahBound);
        Console.WriteLine($"  -> start in the middle of a session: start row, then a delta, nothing guessed={midOk}; a balance of the last run is the start, no row for an unchanged balance={seedOk}");

        // 4. source rules with the amount checked: shop (Kinah price and AP price per bundle), dungeon reward, instant ticket, warehouse, duty redraw
        bool Check(Func<WalletEngine, DateTime, long, WalletEntry?> run, long delta, WalletSource source, bool exact)
        {
            var x = new WalletEngine(tables);
            Login(x, T0, 1, (1, Bound, 1_000_000), (2, Ap, 5000));
            x.Flush(T0.AddSeconds(2));
            WalletEntry? r = run(x, T0.AddSeconds(30), delta);
            return r is not null && r.Source == source && ((r.Flags & WalletFlags.FrameOnly) == 0) == exact;
        }

        WalletEntry? Last(WalletEngine x, DateTime t) => x.Flush(t.AddSeconds(2)).LastOrDefault();
        bool shopKinah = Check((x, t, d) => { x.Feed(0x038c, Raw(0x038c, 0, 6, 1, 0, 0, 0, 1, 0xe9, 3, 0, 0, 4, 0, 0, 0), t, 1); Change(x, t, (1, 1, Bound, 1_000_000 + d)); return Last(x, t); }, -1000, WalletSource.Shop, true);
        bool shopAp = Check((x, t, d) => { x.Feed(0x098c, Raw(0x098c, 0, 6, 2, 0, 0, 0, 1, 0xea, 3, 0, 0, 20, 0, 0, 0), t, 1); Change(x, t, (1, 2, Ap, 5000 + d)); return Last(x, t); }, -1000, WalletSource.Shop, true);
        bool shopWrong = Check((x, t, d) => { x.Feed(0x038c, Raw(0x038c, 0, 6, 1, 0, 0, 0, 1, 0xe9, 3, 0, 0, 4, 0, 0, 0), t, 1); Change(x, t, (1, 1, Bound, 1_000_000 + d)); return Last(x, t); }, -300, WalletSource.Shop, false);
        byte[] Pair32(int item, long amount) { var b = new byte[8]; BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)item); BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), (uint)amount); return b; }
        bool dungeon = Check((x, t, d) => { x.Feed(0x1557, Raw(0x1557, new byte[6].Concat(Pair32(Bound, d)).ToArray()), t, 1); Change(x, t, (1, 1, Bound, 1_000_000 + d)); return Last(x, t); }, 72_000, WalletSource.Dungeon, true);
        bool dungeonOther = Check((x, t, d) => { x.Feed(0x1557, Raw(0x1557, new byte[6].Concat(Pair32(Bound, d + 1)).ToArray()), t, 1); Change(x, t, (1, 1, Bound, 1_000_000 + d)); return Last(x, t); }, 72_000, WalletSource.Unknown, true);
        bool ticket = Check((x, t, d) => { var b = new byte[4 + 12]; BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(2), (uint)Bound); BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(6), (ulong)d); x.Feed(0x3257, Raw(0x3257, b), t, 1); Change(x, t, (1, 1, Bound, 1_000_000 + d)); return Last(x, t); }, 1_600_000, WalletSource.InstantTicket, true);
        bool deposit = Check((x, t, d) => { x.Feed(0x4356, Raw(0x4356, 1, 2, 3, 0x40, 0x0d, 0x03, 0), t, 1); Change(x, t, (1, 1, Bound, 1_000_000 + d)); return Last(x, t); }, -200_000, WalletSource.WarehouseDeposit, true);
        bool redraw = Check((x, t, d) => { x.Feed(0x1e8d, null, t, 1); Change(x, t, (1, 1, Bound, 1_000_000 + d)); return Last(x, t); }, -2500, WalletSource.DutyRedraw, true);
        bool redrawOther = Check((x, t, d) => { x.Feed(0x1e8d, null, t, 1); Change(x, t, (1, 1, Bound, 1_000_000 + d)); return Last(x, t); }, -2600, WalletSource.Unknown, true);
        Console.WriteLine($"  -> shop Kinah price {shopKinah}, shop AP price per bundle of 10 {shopAp}, a price that does not fit stays marked frame-only {shopWrong}; dungeon reward {dungeon} (an amount that differs is unknown {dungeonOther}), instant ticket {ticket}, warehouse deposit {deposit}, duty redraw {redraw} (an amount not in the table is unknown {redrawOther})");

        // 5. unknown is never guessed: no frame, or a frame the rules do not know; a marketplace frame counts only 0.2 to 0.55 s after the deduction
        bool unknown = Check((x, t, d) => { Change(x, t, (1, 1, Bound, 1_000_000 + d)); return Last(x, t); }, 5000, WalletSource.Unknown, true)
            && Check((x, t, d) => { x.Feed(0x8a56, null, t, 1); Change(x, t, (1, 1, Bound, 1_000_000 + d)); return Last(x, t); }, 5000, WalletSource.Unknown, true);
        bool market = Check((x, t, d) => { Change(x, t, (1, 1, Bound, 1_000_000 + d)); x.Feed(0x6de2, null, t.AddMilliseconds(330), 1); return Last(x, t.AddSeconds(1)); }, -133_333, WalletSource.Market, false);
        bool marketLate = Check((x, t, d) => { Change(x, t, (1, 1, Bound, 1_000_000 + d)); x.Feed(0x6de2, null, t.AddMilliseconds(900), 1); return Last(x, t.AddSeconds(1)); }, -133_333, WalletSource.Unknown, true);
        Console.WriteLine($"  -> no frame or an unknown frame stays unknown={unknown}; marketplace frame 0.33 s later is a purchase (frame-only)={market}, 0.9 s later it is not={marketLate}");

        // 6. a Kinah chest stack opened (the chest's name carries its value), the cost of extracting gear (table of the vanished items), a kill's gain
        var chest = new WalletEngine(tables);
        Login(chest, T0, 1, (1, Free, 2_000_000), (54, 516130001, 8));
        chest.Flush(T0.AddSeconds(2));
        Change(chest, T0.AddSeconds(30), (2, 54, 516130001, 0), (1, 1, Free, 82_000_000));
        WalletEntry? opened = chest.Flush(T0.AddSeconds(32)).LastOrDefault();
        bool chestOk = WalletEngine.ChestValue(516130001) == 10_000_000 && opened is { Source: WalletSource.Chest, Delta: 80_000_000, Flags: WalletFlags.None };
        bool extract = true;
        if (gear != 0)
        {
            var d = new WalletEngine(tables);
            Login(d, T0, 1, (1, Bound, 100_000), (30, gear, 1));
            d.Flush(T0.AddSeconds(2));
            d.Feed(0x4156, null, T0.AddSeconds(30), 1);
            Change(d, T0.AddSeconds(30), (2, 30, gear, 0), (1, 1, Bound, 92_000));
            WalletEntry? cost = d.Flush(T0.AddSeconds(32)).LastOrDefault();
            extract = cost is { Source: WalletSource.Decompose, Delta: -8000, Flags: WalletFlags.None };
        }

        Console.WriteLine($"  -> eight chests of 10 million = +80 million, exact from the vanished stack (not a transfer)={chestOk}; extraction cost = table cost of the vanished gear={extract}");

        // 7. the page: kills of one minute bundled, bound <-> unbound transfer kept out of income and expense, unknown as a group of its own
        long ms(int s) => new DateTimeOffset(T0.AddSeconds(s)).ToUnixTimeMilliseconds();
        WalletEntry E(int s, WalletCurrency c, long bal, long delta, WalletSource src, WalletFlags f = WalletFlags.None) => new(ms(s), 1, 1304, c, bal, delta, src, "", 1, f);
        var list = new List<WalletEntry>
        {
            E(0, WalletCurrency.KinahBound, 1000, 0, WalletSource.Unknown, WalletFlags.StartUnknown),
            E(5, WalletCurrency.KinahBound, 1200, 200, WalletSource.Kill, WalletFlags.FrameOnly),
            E(6, WalletCurrency.KinahBound, 1500, 300, WalletSource.Kill, WalletFlags.FrameOnly),
            E(20, WalletCurrency.KinahBound, 500, -1000, WalletSource.Unknown),
            E(21, WalletCurrency.KinahFree, 1000, 1000, WalletSource.Unknown),
            E(90, WalletCurrency.KinahBound, 900, 400, WalletSource.Quest),
            E(100, WalletCurrency.KinahBound, 600, -300, WalletSource.Unknown),
        };
        List<WalletRow> view = WalletModel.Rows(list);
        List<WalletSum> sums = WalletModel.Sums(view, c => c != WalletCurrency.AbyssPoints);
        WalletSum? kill = sums.FirstOrDefault(s => s.SourceKey == "kill"), unk = sums.FirstOrDefault(s => s.SourceKey == WalletModel.UnknownKey);
        bool model = view.Count(r => r.SourceKey == "kill") == 1 && view.First(r => r.SourceKey == "kill") is { Delta: 500, Balance: 1500, Count: 2 }
            && view.Count(r => r.Transfer) == 2 && kill is { Income: 500, Star: true } && unk is { Income: 0, Expense: -300 } && sums.All(s => s.SourceKey != WalletModel.TransferKey && s.SourceKey != WalletModel.StartKey)
            && sums.First(s => s.SourceKey == "quest").Income == 400;
        Console.WriteLine($"  -> page model: two kills of one minute are one row of +500, the transfer of 1000 is in neither income nor expense, unknown (-300) is its own group and not spread, start row not counted: {model}");

        // 8. the thinning of old rows: kill rows older than 30 days bundled per day, everything older than 90 days one row per day
        bool thin;
        using (var db = new SqliteConnection("Data Source=:memory:"))
        {
            db.Open();
            using (SqliteCommand create = db.CreateCommand())
            {
                create.CommandText = "CREATE TABLE wallet_log (ts_ms INTEGER NOT NULL, char_id INTEGER NOT NULL, server_id INTEGER NOT NULL, currency INTEGER NOT NULL, balance INTEGER NOT NULL, delta INTEGER NOT NULL, source TEXT NOT NULL, detail TEXT NOT NULL DEFAULT '', zone INTEGER NOT NULL DEFAULT 0, flags INTEGER NOT NULL DEFAULT 0);"
                    + "CREATE TABLE wallet_storage (ts_ms INTEGER NOT NULL, char_id INTEGER NOT NULL, server_id INTEGER NOT NULL, place INTEGER NOT NULL, bound INTEGER NOT NULL, free INTEGER NOT NULL);";
                create.ExecuteNonQuery();
            }

            long day = 86_400_000L, now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), mid = now / day * day + day / 2; // rows sit at noon of their day: no day boundary inside a group
            void Add(long age, long balance, long delta, string source)
            {
                using SqliteCommand add = db.CreateCommand();
                add.CommandText = "INSERT INTO wallet_log (ts_ms,char_id,server_id,currency,balance,delta,source) VALUES ($t,1,1304,0,$b,$d,$s)";
                add.Parameters.AddWithValue("$t", mid - age);
                add.Parameters.AddWithValue("$b", balance);
                add.Parameters.AddWithValue("$d", delta);
                add.Parameters.AddWithValue("$s", source);
                add.ExecuteNonQuery();
            }

            Add(40 * day + 3000, 110, 10, "kill");
            Add(40 * day + 2000, 130, 20, "kill");
            Add(40 * day + 1000, 100, -30, "shop"); // the same day, not a kill: stays
            Add(5 * day, 500, 50, "kill");           // recent: stays
            Add(100 * day + 3000, 1000, 100, "kill");
            Add(100 * day + 2000, 900, -100, "shop");
            using (SqliteCommand run = db.CreateCommand())
            {
                run.CommandText = WalletLog.ThinSql;
                run.Parameters.AddWithValue("$thirty", now - 30 * day);
                run.Parameters.AddWithValue("$ninety", now - 90 * day);
                run.ExecuteNonQuery();
            }

            using SqliteCommand count = db.CreateCommand();
            count.CommandText = "SELECT (SELECT COUNT(*) FROM wallet_log), (SELECT COUNT(*) FROM wallet_log WHERE source='day'), (SELECT delta FROM wallet_log WHERE detail='n=2' AND source='kill'), (SELECT balance FROM wallet_log WHERE detail='n=2' AND source='kill'), (SELECT delta FROM wallet_log WHERE source='day')";
            using SqliteDataReader r = count.ExecuteReader();
            thin = r.Read() && r.GetInt64(0) == 4 && r.GetInt64(1) == 1 && r.GetInt64(2) == 30 && r.GetInt64(3) == 130 && r.GetInt64(4) == 0;
        }

        Console.WriteLine($"  -> upkeep: kills of an old day become one row (sum, last balance), rows older than 90 days one row per day: {thin}");

        bool historic = RunHistoric();
        Aion2Stock.Reset();
        return historic && deltaOk && separate && gap && midOk && seedOk && shopKinah && shopAp && shopWrong && dungeon && dungeonOther && ticket && deposit && redraw && redrawOther && unknown && market && marketLate && chestOk && extract && model && thin;
    }

    private static SqliteConnection NewLedger()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using SqliteCommand create = db.CreateCommand();
        create.CommandText = "CREATE TABLE wallet_log (ts_ms INTEGER NOT NULL, char_id INTEGER NOT NULL, server_id INTEGER NOT NULL, currency INTEGER NOT NULL, balance INTEGER NOT NULL, delta INTEGER NOT NULL, source TEXT NOT NULL, detail TEXT NOT NULL DEFAULT '', zone INTEGER NOT NULL DEFAULT 0, flags INTEGER NOT NULL DEFAULT 0);"
            + "CREATE TABLE wallet_char (char_id INTEGER PRIMARY KEY, server_id INTEGER NOT NULL, name TEXT NOT NULL);";
        create.ExecuteNonQuery();
        return db;
    }

    private static int Historic(SqliteConnection db, List<WalletEntry> rows, params WalletLog.HistoricName[] names)
    {
        using SqliteTransaction tx = db.BeginTransaction();
        int n = WalletLog.AddHistoric(db, tx, rows, names);
        tx.Commit();
        return n;
    }

    private static string Dump(SqliteConnection db)
    {
        using SqliteCommand q = db.CreateCommand();
        q.CommandText = "SELECT ts_ms, currency, balance, delta, source, flags FROM wallet_log ORDER BY ts_ms, currency, balance";
        using SqliteDataReader r = q.ExecuteReader();
        var sb = new System.Text.StringBuilder();
        while (r.Read())
        {
            sb.Append($"{r.GetInt64(0)}/{r.GetInt32(1)}/{r.GetInt64(2)}/{r.GetInt64(3)}/{r.GetString(4)}/{r.GetInt32(5)};");
        }

        return sb.ToString();
    }

    /// <summary>The Kinah history from old recordings: no doubles with the live rows, any order of the recordings gives the rows of the time order, thinned days are left alone.</summary>
    private static bool RunHistoric()
    {
        long Day = 86_400_000L, d1 = 20_000 * Day + 40_000_000, d2 = d1 + 3 * Day;
        WalletEntry W(long ts, long balance, long delta, WalletSource src, WalletFlags f = WalletFlags.None, int currency = 0) => new(ts, 7, 1304, (WalletCurrency)currency, balance, delta, src, "", 1, f);
        // recording 1 (earlier): start 1000, kill +500, shop -200; recording 2 (3 days later): start 2000, kill +100
        var file1 = new List<WalletEntry> { W(d1, 1000, 0, WalletSource.Unknown, WalletFlags.StartUnknown), W(d1 + 20_000, 1500, 500, WalletSource.Kill), W(d1 + 60_000, 1300, -200, WalletSource.Shop) };
        var file2 = new List<WalletEntry> { W(d2, 2000, 0, WalletSource.Unknown, WalletFlags.StartUnknown), W(d2 + 5_000, 2100, 100, WalletSource.Kill) };

        using SqliteConnection inOrder = NewLedger(), reverse = NewLedger();
        Historic(inOrder, file1);
        Historic(inOrder, file2);
        Historic(reverse, file2);
        Historic(reverse, file1);
        string a = Dump(inOrder), b = Dump(reverse);
        bool order = a == b && a.Contains($"{d2}/0/2000/700/unknown/4;") && a.Contains($"{d1}/0/1000/0/unknown/1;");

        // the live run wrote part of recording 2 already (its first row is a gap row against the last run, a few ms off): nothing is doubled, a second read adds nothing
        using SqliteConnection live = NewLedger();
        Historic(live, file1);
        Historic(live, new List<WalletEntry> { W(d2 + 300, 2000, 700, WalletSource.Unknown, WalletFlags.Gap), W(d2 + 5_200, 2100, 100, WalletSource.Kill) });
        int again = Historic(live, file2);
        int twice = Historic(live, file1);
        bool noDoubles = again == 0 && twice == 0 && Dump(live).Split(';').Count(x => x.Length > 0) == 5;

        // two equal kills in one second: both are kept; one of them known already: only the other is added
        using SqliteConnection pair = NewLedger();
        var kills = new List<WalletEntry> { W(d1, 100, 0, WalletSource.Unknown, WalletFlags.StartUnknown), W(d1 + 1000, 200, 100, WalletSource.Kill), W(d1 + 1200, 300, 100, WalletSource.Kill) };
        Historic(pair, kills.Take(2).ToList());
        int rest = Historic(pair, kills);
        bool twins = rest == 1 && Dump(pair).Split(';').Count(x => x.Length > 0) == 3;

        // a thinned day (a day row of the character and currency) is not filled again; the unknown character (0) is not added
        using SqliteConnection thinned = NewLedger();
        using (SqliteCommand day = thinned.CreateCommand())
        {
            day.CommandText = $"INSERT INTO wallet_log (ts_ms,char_id,server_id,currency,balance,delta,source,detail,flags) VALUES ({d1 + 50_000},7,1304,0,1300,300,'day','n=3',0)";
            day.ExecuteNonQuery();
        }

        int into = Historic(thinned, file1.Concat(new[] { file1[1] with { CharId = 0 } }).ToList());
        bool skipDay = into == 0 && Dump(thinned).Split(';').Count(x => x.Length > 0) == 1;

        // a gap that turns out to be none: a start row with the balance of the row before it disappears; the names: a known one stays
        using SqliteConnection same = NewLedger();
        Historic(same, file1, new WalletLog.HistoricName(7, 1304, "Aahz"));
        Historic(same, file2.Select(r => r with { Balance = r.Balance - 700 }).ToList(), new WalletLog.HistoricName(7, 1304, "Other"));
        using SqliteCommand nm = same.CreateCommand();
        nm.CommandText = "SELECT name FROM wallet_char WHERE char_id=7";
        bool names = nm.ExecuteScalar() as string == "Aahz" && !Dump(same).Contains("/unknown/4;");
        Console.WriteLine($"  -> history from recordings: any order of the recordings gives the rows of the time order (start row turns into a gap of +700 once the earlier one is there)={order}; the live rows are not doubled, a second read adds nothing={noDoubles}; equal kills in one second kept={twins}; a thinned day is left alone, character 0 not added={skipDay}; a known name stays={names}");
        return order && noDoubles && twins && skipDay && names;
    }
}
