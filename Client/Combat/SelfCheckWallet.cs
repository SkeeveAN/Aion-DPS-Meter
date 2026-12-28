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

    private static byte[] Inventory(int opcode, params (byte Kind, byte Slot, int Item, long Quantity)[] records)
    {
        InventoryFrames.Row[] rows = records.Select(r => new InventoryFrames.Row(r.Kind, InventoryFrames.Inventory, r.Slot, r.Item, r.Quantity)).ToArray();
        return opcode == WalletEngine.OpSnapshot ? InventoryFrames.Login(rows) : InventoryFrames.Change(rows);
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
        e.Feed(WalletEngine.OpSnapshot, Inventory(0x1156, stock.Select(s => ((byte)0, s.Slot, s.Item, s.Quantity)).ToArray()), at, 1);
    }

    private static void Change(WalletEngine e, DateTime at, params (byte Kind, byte Slot, int Item, long Quantity)[] records) =>
        e.Feed(WalletEngine.OpChange, Inventory(0x1b56, records), at, 1);

    public static bool Run()
    {
        Console.WriteLine("[selftest] Kinah/AP ledger (delta per character, start in a session, source rules, sums):");
        var tables = new WalletTables();
        tables.Shop[1001] = (1, 250, 0, 0);
        tables.Shop[1002] = (10, 0, 500, 0);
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
        static bool kinah(WalletCurrency c) => c != WalletCurrency.AbyssPoints;
        List<WalletBar> came = WalletModel.Bars(view, kinah, true, tables), went = WalletModel.Bars(view, kinah, false, tables);
        bool model = view.Count(r => r.SourceKey == "kill") == 1 && view.First(r => r.SourceKey == "kill") is { Delta: 500, Balance: 1500, Count: 2 } && view.Count(r => r.Transfer) == 2
            && came.SequenceEqual(new[] { new WalletBar("kill", 0, 500, 2, false), new WalletBar("quest", 0, 400, 1, true) }) && went.SequenceEqual(new[] { new WalletBar(WalletModel.UnknownKey, 0, 300, 1, true) });
        Console.WriteLine($"  -> page model: two kills of one minute are one row of +500, the transfer of 1000 is in neither list, unknown (-300) is its own group and not spread, start row not counted: {model}");

        // the bars: biggest first with the bookings of their own direction, what nobody knows at the end; Abyss Points by the item bought; the rest in one bar when the room ends
        tables.Shop[2001] = (1, 0, 100, 7001);
        tables.Shop[2002] = (1, 0, 40, 7002);
        WalletEntry A(int s, long delta, WalletSource src, string detail = "") => new(ms(s), 1, 1304, WalletCurrency.AbyssPoints, 0, delta, src, detail, 1, WalletFlags.None);
        List<WalletRow> points = WalletModel.Rows(new[]
        {
            A(1, 900, WalletSource.Unknown), A(2, 50, WalletSource.Growth), A(3, 70, WalletSource.DecomposeReward), A(4, -30, WalletSource.Decompose), A(5, 60, WalletSource.Quest), A(6, 40, WalletSource.Season), A(7, 45, WalletSource.Corridor),
            A(8, -300, WalletSource.Shop, "shop 9: 2001x3"), A(9, -280, WalletSource.Shop, "shop 9: 2001x2, 2002x2"), A(10, -90, WalletSource.Shop, "shop 9: 2001x1"), A(11, -5, WalletSource.Conversion),
        });
        static bool ap(WalletCurrency c) => c == WalletCurrency.AbyssPoints;
        List<WalletBar> gained = WalletModel.Bars(points, ap, true, tables), spent = WalletModel.Bars(points, ap, false, tables), folded = WalletModel.Fold(gained, 4);
        bool bars = gained.Select(x => x.SourceKey).SequenceEqual(new[] { "decompose", "quest", "growth", "corridor", "season", "unknown" }) && gained[0] is { Amount: 70, Count: 1 }
            && spent.SequenceEqual(new[] { new WalletBar("shop", 7001, 500, 5, true), new WalletBar("shop", 0, 90, 1, true), new WalletBar("shop", 7002, 80, 2, true), new WalletBar("decompose", 0, 30, 1, true), new WalletBar("conversion", 0, 5, 1, true) })
            && folded.SequenceEqual(new[] { gained[0], gained[1], new WalletBar(WalletModel.MoreKey, 0, 135, 3, true), gained[5] }) && WalletModel.Fold(gained, 6).Count == 6 && WalletModel.Fold(spent, 3).Select(x => x.Amount).SequenceEqual(new long[] { 500, 90, 115 });
        Console.WriteLine($"  -> bars: biggest first, unknown last, each direction with its own bookings, Abyss Points by the item bought (a price that does not fit stays with the shop), the rest folded into one: {bars}");

        // a click on a bar: exactly the bookings that are in it; what came or went while the tool was off is a reason of its own and not "unknown"
        List<WalletRow> away = WalletModel.Rows(new[] { A(1, 500, WalletSource.Unknown) with { Flags = WalletFlags.Gap }, A(2, 7, WalletSource.Unknown) });
        bool belongs = gained.Concat(spent).All(bar => points.Where(r => WalletModel.Belongs(r, bar, gained.Contains(bar), tables)).Sum(r => Math.Abs(r.Delta)) is var sum && (bar.Item == 7001 ? sum == 580 : bar.Item == 7002 ? sum == 280 : sum == bar.Amount))
            && WalletModel.Bars(away, ap, true, tables).Select(x => (x.SourceKey, x.Amount)).SequenceEqual(new[] { ("gap", 500L), ("unknown", 7L) });
        // the rows of the lists: all of them when they fit, else two fifths for the Kinah and the rest for the Abyss Points; what one pair does not need goes to the other
        bool shared = WalletModel.Share(15, 7, 5) == (7, 5) && WalletModel.Share(15, 12, 13) == (6, 9) && WalletModel.Share(15, 12, 4) == (11, 4) && WalletModel.Share(15, 3, 13) == (3, 12);
        Console.WriteLine($"  -> a bar stands for exactly its bookings, a change while the tool was off is no unknown one: {belongs}; the room is shared between the lists: {shared}");

        // the curve: the highest total of every pixel column with the bound part of that moment, the balance before the period as its start; short amounts
        var line = new List<WalletEntry> { E(0, WalletCurrency.KinahBound, 100, 100, WalletSource.Kill), E(1, WalletCurrency.KinahFree, 50, 20, WalletSource.Kill), E(50, WalletCurrency.KinahFree, 900, 850, WalletSource.Kill), E(51, WalletCurrency.KinahFree, 10, -890, WalletSource.Market), E(80, WalletCurrency.KinahBound, 130, 30, WalletSource.Kill) };
        bool curve = WalletModel.Curve(line, kinah, ms(10), ms(90), 5).SequenceEqual(new (long, long)[] { (150, 100), (150, 100), (1000, 100), (140, 130), (140, 130) })
            && WalletModel.Curve(line.Take(2).ToList(), kinah, ms(0), ms(90), 3).SequenceEqual(new (long, long)[] { (150, 100), (150, 100), (150, 100) }) && WalletModel.Curve(new List<WalletEntry>(), kinah, 0, 9, 2).All(x => x == (0, 0));
        var german = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        bool amounts = new (long V, string T)[] { (342_000_172, "342 Mio"), (71_260_000, "71,3 Mio"), (5_142_400, "5,14 Mio"), (2_000_000, "2 Mio"), (999_999, "999.999"), (1_979_600_000, "1.980 Mio"), (0, "0") }.All(x => WalletModel.Big(x.V, "Mio", german) == x.T);
        Console.WriteLine($"  -> chart: a short peak stays visible in its pixel column, the period starts with the balance before it: {curve}; amounts with three digits (342 Mio, 71,3 Mio, 5,14 Mio, 999.999): {amounts}");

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

        // a sort moves the Kinah from place 17 to place 1 and names only the places with a new content: nothing was earned (28.12.2026)
        e = new WalletEngine(tables);
        e.Feed(WalletEngine.OpLoginStart, null, T0, 1);
        e.Feed(WalletEngine.OpOwnId, OwnId(100, 1304), T0, 1);
        e.Feed(WalletEngine.OpSnapshot, InventoryFrames.Login(new InventoryFrames.Row(0, 1, 1, Ap, 700, Id: 1), new InventoryFrames.Row(0, 1, 2, 530116001, 9, Id: 2), new InventoryFrames.Row(0, 1, 17, Bound, 12_000, Id: 17)), T0, 1);
        e.Feed(WalletEngine.OpChange, InventoryFrames.Change(new InventoryFrames.Row(1, 1, 1, Bound, 12_000, Id: 17), new InventoryFrames.Row(1, 1, 2, Ap, 700, Id: 1), new InventoryFrames.Row(1, 1, 3, 530116001, 9, Id: 2)), T0.AddSeconds(20), 1);
        rows = e.Flush(T0.AddSeconds(25));
        bool sorted = rows.All(r => r.Delta == 0) && rows.Count(r => r.Currency == WalletCurrency.KinahBound) == 1;
        Console.WriteLine($"  -> sorting the inventory is no income: {sorted}{(sorted ? "" : " (" + string.Join(", ", rows.Select(r => $"{r.Currency} {r.Delta:+0;-0;0}")) + ")")}");

        Console.WriteLine($"  -> upkeep: kills of an old day become one row (sum, last balance), rows older than 90 days one row per day: {thin}");

        bool historic = RunHistoric(), sources = RunSources();
        Aion2Stock.Reset();
        return sorted && historic && sources && bars && belongs && shared && curve && amounts && deltaOk && separate && gap && midOk && seedOk && shopKinah && shopAp && shopWrong && dungeon && dungeonOther && ticket && deposit && redraw && redrawOther && unknown && market && marketLate && chestOk && extract && model && thin;
    }

    private static byte[] Int(long v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)v);
        return b;
    }

    private static byte[] Join(params byte[][] parts) => parts.SelectMany(x => x).ToArray();

    /// <summary>One quest as 0x118D and the quest list of the login (0x098D) write it: quest, state, step, six counters, instance, the extra rewards it may bring.</summary>
    private static byte[] Quest(int quest, int instance, params (int Item, byte Amount)[] extras) =>
        Join(new[] { Int(quest), new byte[] { 2, 1, 0x94, 1, 0, 0, 0, 0, 0 }, Int(instance), new byte[5], new[] { (byte)extras.Length } }.Concat(extras.Select(x => Join(Int(x.Item), new byte[] { x.Amount, 0 }, new byte[8]))).ToArray());

    /// <summary>The sources the game names by a number (rewards collected, quests handed in, supply requests, the chests of the Abyss Corridor) and what is only told from the frame of the moment.</summary>
    private static bool RunSources()
    {
        var tables = new WalletTables();
        tables.Rewards[(7321, 2)] = (300_000, 0, 100_000);
        tables.Rewards[(2344, 1)] = (0, 0, 20_000);
        tables.Rewards[(3001, 6)] = (8_000, 0, 0);
        tables.Quests[1302110] = (WalletSource.DutyMission, 50_000, 0, 2_500);
        tables.Quests[1309012] = (WalletSource.DutyScroll, 0, 0, 1_000);
        tables.Quests[1100010] = (WalletSource.QuestReward, 1_400, 0, 0);
        tables.Shop[100348] = (1, 30_000, 0, 0);

        // the frames of one moment (before: what came earlier), one change; the row it becomes
        WalletEntry? Row(WalletCurrency currency, long delta, int zone, byte[][] now, params byte[][] before)
        {
            var e = new WalletEngine(tables);
            Login(e, T0, 1, (1, Bound, 5_000_000), (2, Ap, 500_000), (3, Free, 5_000_000));
            foreach (byte[] f in before)
            {
                e.Feed(f[0] << 8 | f[1], f, T0.AddSeconds(5), zone);
            }

            e.Flush(T0.AddSeconds(10));
            DateTime at = T0.AddSeconds(30);
            foreach (byte[] f in now)
            {
                e.Feed(f[0] << 8 | f[1], f, at, zone);
            }

            (byte slot, int item, long stock) = currency switch { WalletCurrency.KinahBound => ((byte)1, Bound, 5_000_000L), WalletCurrency.AbyssPoints => ((byte)2, Ap, 500_000L), _ => ((byte)3, Free, 5_000_000L) };
            e.Feed(WalletEngine.OpChange, Inventory(0x1b56, (1, slot, item, stock + delta)), at, zone);
            return e.Flush(at.AddSeconds(2)).LastOrDefault();
        }

        bool Is(WalletEntry? r, WalletSource source, bool sure) => r is not null && r.Source == source && (r.Flags & WalletFlags.FrameOnly) == 0 == sure;
        const WalletCurrency K = WalletCurrency.KinahBound, F = WalletCurrency.KinahFree, A = WalletCurrency.AbyssPoints;

        // rewards collected: 0x23E3 is the growth support, 0x8A56 names the window (4 and 10 season missions, 7 attendance, 1 achievements); the amount is the one of the game's table
        byte[] growth = Raw(0x23e3, Join(new byte[11], new byte[] { 1 }, Int(7321), new byte[] { 2 }));
        byte[] Window(byte kind, params (int Id, byte Step)[] list) => Raw(0x8a56, Join(new byte[] { 0, 0, kind }, Int(9), new byte[] { 0, 1 }, Int(9), new byte[] { 0, (byte)list.Length }, list.SelectMany(x => Join(Int(x.Id), new[] { x.Step })).ToArray()));
        byte[] staged = Raw(0x8a56, Join(new byte[] { 0, 0, 1 }, Int(0), new byte[] { 0, 2 }, Int(9), new byte[] { 1, 4, 1 }, Int(3001), new byte[] { 6 }, Int(8), new byte[] { 0, 1 }, Int(3001), new byte[] { 6 }));
        bool claims = Is(Row(A, 100_000, 1, new[] { growth }), WalletSource.Growth, true) && Is(Row(K, 300_000, 1, new[] { growth }), WalletSource.Growth, true)
            && Is(Row(K, 600_000, 1, new[] { growth, growth }), WalletSource.Growth, true) && Is(Row(A, 100_700, 1, new[] { growth }), WalletSource.Growth, false)
            && Is(Row(A, 20_000, 1, new[] { Window(4, (2344, 1)) }), WalletSource.Season, true) && Is(Row(A, 20_000, 1, new[] { Window(10, (2344, 1)) }), WalletSource.Season, true)
            && Is(Row(A, 40_000, 1, new[] { Window(4, (2344, 1), (2344, 1)) }), WalletSource.Season, true) && Is(Row(A, 20_000, 1, new[] { Window(7, (2344, 1)) }), WalletSource.Attendance, true)
            && Is(Row(K, 16_000, 1, new[] { staged }), WalletSource.Achievement, true) && Is(Row(A, 500, 1, new[] { Window(4, (3001, 6)) }), WalletSource.Unknown, true);
        Console.WriteLine($"  -> rewards collected (growth support, season missions, attendance, achievements) by the game's table, more than the table says is only told, a reward without that currency is no source: {claims}");

        // quests handed in (0x0F8D names the instance): accepted before (0x118D) or listed by the login (0x098D); the fixed reward plus the extra rewards it drew
        byte[] Done(int instance, params int[] drawn) => Raw(0x0f8d, Join(new byte[2], Int(instance), new[] { (byte)drawn.Length }, drawn.SelectMany(x => Int(x)).ToArray()));
        byte[] mission = Raw(0x118d, Quest(1302110, 77, (Bound, 100), (Ap, 90), (531900005, 1))), scroll = Raw(0x118d, Quest(1309012, 78, (Ap, 90), (Ap, 100), (Ap, 120)));
        byte[] again = Raw(0x148d, Join(new byte[2], Quest(1309012, 78, (Ap, 40)))); // drawn again after it was taken: the new quest counts
        byte[] list = Raw(0x098d, Join(new byte[] { 2 }, Quest(1100010, 5), Quest(1309012, 79, (Ap, 7))));
        bool quests = Is(Row(A, 2_500, 1, new[] { Done(77, 0) }, mission), WalletSource.DutyMission, true) && Is(Row(K, 50_100, 1, new[] { Done(77, 0) }, mission), WalletSource.DutyMission, true)
            && Is(Row(A, 1_220, 1, new[] { Done(78, 1, 2) }, scroll), WalletSource.DutyScroll, true) && Is(Row(A, 1_300, 1, new[] { Done(78, 0) }, scroll), WalletSource.DutyScroll, false)
            && Is(Row(A, 3_500, 1, new[] { Done(77), Done(78) }, mission, scroll), WalletSource.DutyMission, true)
            && Is(Row(K, 1_400, 1, new[] { Done(5) }, list), WalletSource.QuestReward, true) && Is(Row(A, 1_007, 1, new[] { Done(79, 0) }, list), WalletSource.DutyScroll, true)
            && Is(Row(A, 1_040, 1, new[] { Done(78, 0) }, scroll, again), WalletSource.DutyScroll, true) && Is(Row(A, 1_000, 1, new[] { Done(80) }, scroll), WalletSource.QuestReward, false);
        Console.WriteLine($"  -> quests handed in: duty missions and duty scrolls with their extra rewards, one drawn again, quests of the login's list, a quest nobody named is only told: {quests}");

        // supply requests: the tab is the tens digit of the group (1 daily, 2 weekly); the chests of the Abyss Corridor name their amounts, the same message elsewhere is a chest of that instance
        byte[] Supply(int group, long ap) => Raw(0x3fe2, Join(Int(group), Int(1), new byte[4], new byte[] { 1 }, Int(Ap), Int(ap)));
        byte[] chest = Raw(0x3ae3, Join(new byte[16], new byte[] { 2 }, Int(Ap), Int(23_021), Int(Bound), Int(75_983)));
        bool named = Is(Row(A, 980, 1, new[] { Supply(5401513, 980) }), WalletSource.SupplyDaily, true) && Is(Row(A, 4_743, 1, new[] { Supply(5401521, 4_743) }), WalletSource.SupplyWeekly, true)
            && Is(Row(A, 1_990, 1, new[] { Supply(5403141, 1_990) }), WalletSource.Quest, true) && Is(Row(A, 23_021, 504013, new[] { chest }), WalletSource.Corridor, true)
            && Is(Row(K, 75_983, 504014, new[] { chest }), WalletSource.Corridor, true) && Is(Row(K, 75_983, 600011, new[] { chest }), WalletSource.Dungeon, true) && Is(Row(K, 75_984, 504013, new[] { chest }), WalletSource.Unknown, true);
        Console.WriteLine($"  -> supply requests of the day and of the week, chests of the Abyss Corridor with the amount they name: {named}");

        // told from the frame of the moment only; the cost of drawing a duty scroll again and the goods of the shop with purchase limits are checked against the table
        byte[] Limited(int goods, int quantity) => Raw(0x8c56, Join(new byte[2], Int(goods), Int(quantity)));
        tables.Redraw.Add(1_900);
        bool told = Row(F, -420_000, 1, new[] { Limited(100348, 14) }) is { Source: WalletSource.Shop, Flags: WalletFlags.None, Detail: "shop 0: 100348x14" } && Is(Row(K, -1_900, 1, new[] { Raw(0x148d) }), WalletSource.DutyRedraw, true) && Is(Row(K, -1_901, 1, new[] { Raw(0x148d) }), WalletSource.Unknown, true)
            && Is(Row(F, -300_000, 1, new[] { Raw(0x3056) }), WalletSource.SoulBind, false) && Is(Row(F, -1_000_000, 1, new[] { Raw(0xb356) }), WalletSource.SoulBind, false) && Is(Row(A, -300, 1, new[] { Raw(0x3056) }), WalletSource.Unknown, true)
            && Is(Row(F, -500_000, 1, new[] { Limited(1262, 1) }), WalletSource.Shop, false) && Is(Row(K, -18_000, 1, new[] { Raw(0x5c8d) }), WalletSource.SkinCombine, false) && Is(Row(K, -100_000, 1, new[] { Raw(0xba56) }), WalletSource.Enhance, false) && Is(Row(F, 1_404_000, 1, new[] { Raw(0x70e2) }), WalletSource.Market, false)
            && Is(Row(A, 100_000, 1, new[] { Raw(0x8b8d) }), WalletSource.Conversion, false) && Is(Row(K, 420_000, 900003, new[] { Raw(0x1560) }), WalletSource.Dungeon, false) && Is(Row(K, -2_000, 1, new[] { Raw(0x2a56) }), WalletSource.StatReroll, false);
        Console.WriteLine($"  -> drawing a duty scroll again, soul binding, strengthening an arcana, combining appearances, shops with a purchase limit, a sale on the market, conversion, the daily dungeon: {told}");

        // the shipped tables know today's rewards, quests and goods
        WalletTables shipped = WalletTables.Shipped;
        bool data = shipped.Rewards.GetValueOrDefault((234411700, 3)) == (0, 0, 20_000) && shipped.Quests.GetValueOrDefault(1302110) == (WalletSource.DutyMission, 50_000, 0, 2_500)
            && shipped.Quests.GetValueOrDefault(1309012).Source == WalletSource.DutyScroll && shipped.Shop.Values.All(g => Aion2.Protocol.Aion2ItemNames.Knows(g.Item));
        Console.WriteLine($"  -> the shipped tables: weekly mission 3 of 3 = 20,000 AP, a duty mission = 2,500 AP and 50,000 Kinah, every shop good has an item with a name: {data}");
        return claims && quests && named && told && data;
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
        // a recording read once more with newer rules: a row gets the name it lacked or a finer one, nothing is added; never back to unknown, a proven source is not replaced by one only told from the moment
        using SqliteConnection renamed = NewLedger();
        WalletSource[] old = { WalletSource.Unknown, WalletSource.Quest, WalletSource.Kill, WalletSource.DutyMission, WalletSource.Market }, now = { WalletSource.Shop, WalletSource.SupplyDaily, WalletSource.Dungeon, WalletSource.QuestReward, WalletSource.Unknown };
        WalletFlags[] oldFlags = { 0, 0, WalletFlags.FrameOnly, 0, WalletFlags.FrameOnly }, nowFlags = { 0, 0, WalletFlags.FrameOnly, WalletFlags.FrameOnly, 0 };
        List<WalletEntry> Five(WalletSource[] s, WalletFlags[] f) => s.Select((x, i) => W(d1 + 10_000 * i, 1000 + 500 * i, 500, x, f[i]) with { Detail = x == WalletSource.Shop ? "shop 0: 5x1" : "" }).ToList();
        Historic(renamed, Five(old, oldFlags));
        int none = Historic(renamed, Five(now, nowFlags));
        using SqliteCommand src = renamed.CreateCommand();
        src.CommandText = "SELECT group_concat(source || detail || flags) FROM (SELECT * FROM wallet_log ORDER BY ts_ms)";
        bool relabel = none == 0 && src.ExecuteScalar() as string == "shopshop 0: 5x10,supplydaily0,dungeon2,dutymission0,market2";

        // the kills of a day bundled into one row are not added again
        using SqliteConnection bundled = NewLedger();
        using (SqliteCommand kill = bundled.CreateCommand())
        {
            kill.CommandText = $"INSERT INTO wallet_log (ts_ms,char_id,server_id,currency,balance,delta,source,detail,flags) VALUES ({d1 + 50_000},7,1304,0,1500,500,'kill','n=3',2)";
            kill.ExecuteNonQuery();
        }

        bool bundle = Historic(bundled, file1) == 2 && Dump(bundled).Split(';').Count(x => x.Contains("/kill/")) == 1;
        Console.WriteLine($"  -> a recording read again names what was unknown (never back, nothing doubled)={relabel}; bundled kills are not added again={bundle}");
        Console.WriteLine($"  -> history from recordings: any order of the recordings gives the rows of the time order (start row turns into a gap of +700 once the earlier one is there)={order}; the live rows are not doubled, a second read adds nothing={noDoubles}; equal kills in one second kept={twins}; a thinned day is left alone, character 0 not added={skipDay}; a known name stays={names}");
        return order && noDoubles && twins && skipDay && names && relabel && bundle;
    }
}
