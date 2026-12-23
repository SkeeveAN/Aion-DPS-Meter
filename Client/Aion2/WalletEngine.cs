using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;

namespace AionDPS.Aion2;

/// <summary>The three currencies of the wallet: Kinah (bound and unbound are two items) and Abyss Points. The numbers are stored in the history database.</summary>
public enum WalletCurrency
{
    KinahBound = 0,
    KinahFree = 1,
    AbyssPoints = 2,
}

/// <summary>Why a balance changed. <see cref="Unknown"/> is never a guess: it stands where no rule of <see cref="WalletEngine"/> applies. The names are stored (lower case) in the history database.</summary>
public enum WalletSource
{
    Unknown,
    Kill,
    Shop,
    Dungeon,
    InstantTicket,
    Chest,
    WarehouseDeposit,
    WarehouseWithdraw,
    Decompose,
    DecomposeReward,
    DutyRedraw,
    Quest,
    Enhance,
    Market,
    Vendor,
    Conversion,
    PremiumTicket,
    StatReroll,
    /// <summary>A thinned old day (see the history's upkeep): the day's sum, no single sources.</summary>
    Day,
}

/// <summary>What is known about the proof of a row.</summary>
[Flags]
public enum WalletFlags
{
    None = 0,
    /// <summary>The first balance seen of this character (no balance before it): the change before it is unknown, the row only marks the start.</summary>
    StartUnknown = 1,
    /// <summary>The source rests on frames at the same time only; the amount was not checked against a table or a frame.</summary>
    FrameOnly = 2,
    /// <summary>The difference between two logins: nothing was seen in between (the program was off, the capture lost frames).</summary>
    Gap = 4,
}

/// <summary>One balance change of one character, as the ledger keeps it.</summary>
public sealed record WalletEntry(long TsMs, int CharId, int ServerId, WalletCurrency Currency, long Balance, long Delta, WalletSource Source, string Detail, int Zone, WalletFlags Flags);

/// <summary>The currencies in a storage as a login listed them (the character storage of one character, the account storage of all).</summary>
public sealed record WalletStorageReading(long TsMs, int CharId, int ServerId, int Place, long Bound, long Free);

/// <summary>Client tables the sources are checked against: shop prices (goods id -> bundle size, Kinah price, AP price), the Kinah cost of extracting an item, the redraw costs of the duty quests.</summary>
public sealed class WalletTables
{
    public Dictionary<int, (int Bundle, long Kinah, long Ap)> Shop { get; } = new();

    public Dictionary<int, long> Decompose { get; } = new();

    public HashSet<long> Redraw { get; } = new();

    private static WalletTables? _shipped;

    /// <summary>The tables of the shipped data (assets/aion2/wallet/wallet_tables.json); empty tables when the file is not there, so the rules that need them simply do not apply.</summary>
    public static WalletTables Shipped => _shipped ??= Load();

    private static WalletTables Load()
    {
        var tables = new WalletTables();
        try
        {
            string path = AssetStore.Path("aion2", "wallet", "wallet_tables.json");
            if (!File.Exists(path))
            {
                return tables;
            }

            using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(path));
            foreach (JsonProperty p in doc.RootElement.GetProperty("shop").EnumerateObject())
            {
                tables.Shop[int.Parse(p.Name)] = (p.Value[0].GetInt32(), p.Value[1].GetInt64(), p.Value[2].GetInt64());
            }

            foreach (JsonProperty p in doc.RootElement.GetProperty("decompose").EnumerateObject())
            {
                tables.Decompose[int.Parse(p.Name)] = p.Value.GetInt64();
            }

            foreach (JsonElement e in doc.RootElement.GetProperty("redraw").EnumerateArray())
            {
                tables.Redraw.Add(e.GetInt64());
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or FormatException or InvalidOperationException or UnauthorizedAccessException)
        {
            // a damaged file: the tables stay as far as they were read
        }

        return tables;
    }
}

/// <summary>
/// The delta and source logic of the Kinah/AP ledger, free of the database, the window and threads (the self check feeds it frames). One instance follows one stream of frames.
/// <para>The game sends the balance, not the change: the login frame 0x1156 (every container) and the change frame 0x1B56 (per slot the new absolute quantity) - see <see cref="Aion2Stock"/>.
/// The delta is the new balance minus the last balance of the SAME character (the character id of 0x43E3, which comes in each login after 0x5AE2; a zone change sends neither). The currencies are
/// summed by item id over all slots of the inventory container, not read from one slot (bound Kinah lies in changing slots, AP in slot 1 or 2).</para>
/// <para>The cause is not in the frame. It is taken from the frames of the same moment (the time is the arrival of the TCP segment, all frames of a segment share it):
/// +-150 ms around the change, and 0.2 to 0.55 s later for the marketplace (its frame 0x6DE2 comes about 0.3 s after the deduction). So a change is held for
/// <see cref="Hold"/> before it is written. Only the rules proven on the 218 debug recordings apply; whatever they do not catch is <see cref="WalletSource.Unknown"/>.</para>
/// </summary>
public sealed class WalletEngine
{
    public const int KinahBoundId = 930100001, KinahFreeId = 930100031, AbyssPointId = 930100003;

    /// <summary>How long a change waits for the frames that explain it.</summary>
    public static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(600);

    private static readonly TimeSpan Around = TimeSpan.FromMilliseconds(150), LateFrom = TimeSpan.FromMilliseconds(200), LateTo = TimeSpan.FromMilliseconds(550), KeepFrames = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan LoginWait = TimeSpan.FromSeconds(10);

    // opcodes (as the frame decoder reads them)
    public const int OpLoginStart = 0x5ae2, OpOwnId = 0x43e3, OpSnapshot = 0x1156, OpChange = 0x1b56;
    private const int OpKill = 0x048d, OpShopAp = 0x098c, OpShopKinah = 0x038c, OpDungeonReward = 0x1557, OpTicketInstant = 0x3257, OpDeposit = 0x4356, OpWithdraw = 0x4556,
        OpQuestReward = 0x3fe2, OpChestA = 0x1556, OpChestB = 0x1356, OpDecompose = 0x4156, OpMarket = 0x6de2, OpPremium = 0x2ee3, OpVendor = 0x9556, OpRedrawA = 0x1e8d,
        OpRedrawB = 0x1c8d, OpConversion = 0x8b8d, OpEnhanceA = 0x2356, OpEnhanceB = 0x2656, OpRerollA = 0x2a56, OpRerollB = 0x5636, OpRerollC = 0x1d56;

    private static readonly bool[] Relevant = BuildRelevant();
    private static readonly bool[] WithBytes = BuildWithBytes();

    private static bool[] BuildRelevant()
    {
        var map = new bool[65536];
        foreach (int op in new[] { OpLoginStart, OpOwnId, OpSnapshot, OpChange, OpKill, OpShopAp, OpShopKinah, OpDungeonReward, OpTicketInstant, OpDeposit, OpWithdraw, OpQuestReward, OpChestA, OpChestB,
            OpDecompose, OpMarket, OpPremium, OpVendor, OpRedrawA, OpRedrawB, OpConversion, OpEnhanceA, OpEnhanceB, OpRerollA, OpRerollB, OpRerollC })
        {
            map[op] = true;
        }

        return map;
    }

    private static bool[] BuildWithBytes()
    {
        var map = new bool[65536];
        foreach (int op in new[] { OpOwnId, OpSnapshot, OpChange, OpShopAp, OpShopKinah, OpDungeonReward, OpTicketInstant, OpDeposit, OpWithdraw, OpQuestReward })
        {
            map[op] = true;
        }

        return map;
    }

    /// <summary>True for the opcodes the ledger reads (the caller copies only these frames).</summary>
    public static bool IsRelevant(int opcode) => opcode is >= 0 and < 65536 && Relevant[opcode];

    /// <summary>True when the ledger needs the bytes of the frame (the others count only as "was there").</summary>
    public static bool NeedsBytes(int opcode) => opcode is >= 0 and < 65536 && WithBytes[opcode];

    private readonly WalletTables _tables;
    private readonly List<RingFrame> _ring = new();
    private readonly List<Pending> _pending = new();
    private readonly List<WalletEntry> _ready = new();
    private readonly List<WalletStorageReading> _storage = new();
    private readonly Dictionary<int, CharState> _chars = new();
    private readonly List<(int Op, byte[] Frame, DateTime At, int Zone)> _held = new();
    private int _charId;
    private int _server;
    private bool _loginOpen;
    private DateTime _loginAt;
    private DateTime _latest;

    /// <summary>Gives the last known balances of a character (bound, free, AP; null for one never seen) when the ledger meets it first: the program restarted, the balances of the last run are the start.</summary>
    public Func<int, long?[]?>? Seed { get; set; }

    public WalletEngine(WalletTables? tables = null) => _tables = tables ?? WalletTables.Shipped;

    /// <summary>The character the stream belongs to now (0 while unknown: started in the middle of a session, or in a login that has not named it yet).</summary>
    public int CurrentCharacter => _charId;

    public int CurrentServer => _server;

    private sealed class CharState
    {
        public readonly Dictionary<(int Container, int Slot), (int Item, long Quantity)> Inventory = new();
        public readonly long?[] Last = new long?[3];
        public bool Seeded;
    }

    private sealed record RingFrame(DateTime At, int Op, byte[]? Frame, List<(int Item, long Count)>? Vanished);

    private sealed record Pending(DateTime At, int CharId, int ServerId, WalletCurrency Currency, long Balance, long Delta, int Zone);

    /// <summary>Feeds one frame (its opcode and the whole frame with the opcode; null for a frame whose bytes are not needed, see <see cref="NeedsBytes"/>).</summary>
    public void Feed(int opcode, byte[]? frame, DateTime at, int zone)
    {
        if (!IsRelevant(opcode))
        {
            return;
        }

        if (at > _latest)
        {
            _latest = at;
        }

        switch (opcode)
        {
            case OpLoginStart:
                _loginOpen = true;
                _loginAt = at;
                _charId = 0;
                _server = 0;
                _held.Clear();
                return;
            case OpOwnId:
                if (frame is { Length: >= 40 })
                {
                    _charId = unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(3)));
                    _server = BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(8));
                    ReleaseHeld();
                }

                return;
            case OpSnapshot:
            case OpChange:
                if (frame is null)
                {
                    return;
                }

                if (_loginOpen)
                {
                    _held.Add((opcode, frame, at, zone));
                    return;
                }

                Apply(opcode, frame, at, zone);
                return;
        }

        _ring.Add(new RingFrame(at, opcode, frame, null));
    }

    /// <summary>The login named its character (or waited too long): the frames held back since 0x5AE2 are read now, for that character.</summary>
    private void ReleaseHeld()
    {
        _loginOpen = false;
        List<(int Op, byte[] Frame, DateTime At, int Zone)> held = _held.ToList();
        _held.Clear();
        foreach (var (op, frame, at, zone) in held)
        {
            Apply(op, frame, at, zone);
        }
    }

    private CharState StateOf(int charId)
    {
        if (!_chars.TryGetValue(charId, out CharState? state))
        {
            _chars[charId] = state = new CharState();
        }

        if (!state.Seeded)
        {
            state.Seeded = true;
            if (charId != 0 && Seed?.Invoke(charId) is { Length: 3 } seeded)
            {
                for (int i = 0; i < 3; i++)
                {
                    state.Last[i] = seeded[i];
                }
            }
        }

        return state;
    }

    private static int CurrencyIndex(int item) => item switch
    {
        KinahBoundId => 0,
        KinahFreeId => 1,
        AbyssPointId => 2,
        _ => -1,
    };

    private static int ItemOf(WalletCurrency c) => c switch
    {
        WalletCurrency.KinahBound => KinahBoundId,
        WalletCurrency.KinahFree => KinahFreeId,
        _ => AbyssPointId,
    };

    private void Apply(int opcode, byte[] frame, DateTime at, int zone)
    {
        CharState state = StateOf(_charId);
        List<Aion2Stock.Record> records = Aion2Stock.Read(frame);
        if (opcode == OpSnapshot)
        {
            if (frame.Length < 5000 || records.Count == 0)
            {
                return;
            }

            state.Inventory.Clear();
            var storage = new Dictionary<int, long[]>();
            foreach (Aion2Stock.Record r in records.Where(r => r.Kind != 2 && r.Quantity > 0))
            {
                if (r.Container == Aion2Stock.InventoryContainer)
                {
                    state.Inventory[(r.Container, r.Slot)] = (r.Item, r.Quantity);
                }
                else if ((r.Container is Aion2Stock.CharacterStorageContainer or Aion2Stock.AccountStorageContainer) && CurrencyIndex(r.Item) is 0 or 1)
                {
                    long[] sums = storage.TryGetValue(r.Container, out long[]? s) ? s : storage[r.Container] = new long[2];
                    sums[CurrencyIndex(r.Item)] += r.Quantity;
                }
            }

            foreach (int place in new[] { Aion2Stock.CharacterStorageContainer, Aion2Stock.AccountStorageContainer })
            {
                long[] sums = storage.TryGetValue(place, out long[]? s) ? s : new long[2];
                _storage.Add(new WalletStorageReading(Ms(at), _charId, _server, place, sums[0], sums[1]));
            }

            Compare(state, at, zone, login: true, new List<(int, long)>());
            return;
        }

        // a change frame: new slots, changed slots, vanished slots of the inventory
        List<Aion2Stock.Record> inventory = records.Where(r => r.Container == Aion2Stock.InventoryContainer).ToList();
        if (inventory.Count == 0)
        {
            return;
        }

        bool listing = inventory.Count >= 8 && inventory.All(r => r.Kind == 1) && inventory.Max(r => r.Slot) - inventory.Min(r => r.Slot) + 1 == inventory.Count;
        var vanished = new List<(int Item, long Count)>();
        foreach (Aion2Stock.Record r in inventory)
        {
            (int Item, long Quantity) before = state.Inventory.GetValueOrDefault((r.Container, r.Slot));
            bool gone = r.Kind == 2 || r.Quantity == 0;
            long now = gone ? 0 : r.Quantity;
            if (CurrencyIndex(r.Item) < 0 && !listing)
            {
                long lost = before.Item == r.Item ? before.Quantity - now : (gone ? 1 : 0);
                if (lost > 0)
                {
                    vanished.Add((r.Item, lost));
                }
            }

            if (gone)
            {
                state.Inventory.Remove((r.Container, r.Slot));
            }
            else
            {
                state.Inventory[(r.Container, r.Slot)] = (r.Item, r.Quantity);
            }
        }

        if (listing)
        {
            int first = inventory.Min(r => r.Slot);
            var listed = inventory.Select(r => r.Slot).ToHashSet();
            foreach ((int Container, int Slot) key in state.Inventory.Keys.Where(k => k.Slot >= first && !listed.Contains(k.Slot)).ToList())
            {
                state.Inventory.Remove(key);
            }
        }

        _ring.Add(new RingFrame(at, OpChange, null, vanished));
        Compare(state, at, zone, login: false, vanished);
    }

    private void Compare(CharState state, DateTime at, int zone, bool login, List<(int, long)> vanished)
    {
        var sums = new long[3];
        foreach ((int item, long quantity) in state.Inventory.Values)
        {
            int index = CurrencyIndex(item);
            if (index >= 0)
            {
                sums[index] += quantity;
            }
        }

        for (int i = 0; i < 3; i++)
        {
            long? last = state.Last[i];
            var currency = (WalletCurrency)i;
            if (last == sums[i])
            {
                continue;
            }

            state.Last[i] = sums[i];
            if (last is null)
            {
                if (login || sums[i] != 0)
                {
                    // the first balance of this character: where the line starts, the change before it is not known
                    _ready.Add(new WalletEntry(Ms(at), _charId, _server, currency, sums[i], 0, WalletSource.Unknown, "", zone, WalletFlags.StartUnknown));
                }

                continue;
            }

            long delta = sums[i] - last.Value;
            if (login)
            {
                // between two logins nothing was seen: the difference is recorded as it is
                _ready.Add(new WalletEntry(Ms(at), _charId, _server, currency, sums[i], delta, WalletSource.Unknown, "", zone, WalletFlags.Gap));
            }
            else
            {
                _pending.Add(new Pending(at, _charId, _server, currency, sums[i], delta, zone));
            }
        }
    }

    private static long Ms(DateTime t) => new DateTimeOffset(t).ToUnixTimeMilliseconds();

    /// <summary>Writes out what is settled: every change that waited <see cref="Hold"/> gets its source from the frames around it. <paramref name="now"/> is the clock of the frames' time stamps.</summary>
    public List<WalletEntry> Flush(DateTime now)
    {
        if (now < _latest)
        {
            now = _latest;
        }

        if (_loginOpen && now - _loginAt > LoginWait)
        {
            ReleaseHeld(); // the login never named the character: its frames count for "unknown character" (0)
        }

        var done = new List<WalletEntry>(_ready);
        _ready.Clear();
        for (int i = 0; i < _pending.Count; i++)
        {
            Pending p = _pending[i];
            if (now - p.At < Hold)
            {
                continue;
            }

            (WalletSource source, string detail, WalletFlags flags) = Classify(p);
            done.Add(new WalletEntry(Ms(p.At), p.CharId, p.ServerId, p.Currency, p.Balance, p.Delta, source, detail, p.Zone, flags));
            _pending.RemoveAt(i--);
        }

        // frames older than the longest look-back are not needed again (nothing pending older than that remains)
        DateTime oldest = _pending.Count > 0 ? _pending.Min(p => p.At) : now;
        DateTime cut = (oldest < now ? oldest : now) - KeepFrames;
        _ring.RemoveAll(f => f.At < cut);
        if (_ring.Count > 6000)
        {
            _ring.RemoveRange(0, _ring.Count - 4000);
        }

        return done;
    }

    /// <summary>The storage readings of the logins since the last call.</summary>
    public List<WalletStorageReading> TakeStorage()
    {
        var list = new List<WalletStorageReading>(_storage);
        _storage.Clear();
        return list;
    }

    /// <summary>Changes not yet written (for the self check).</summary>
    public int PendingCount => _pending.Count + _ready.Count;

    private (WalletSource, string, WalletFlags) Classify(Pending p)
    {
        long dl = p.Delta;
        int item = ItemOf(p.Currency);
        bool kinah = p.Currency != WalletCurrency.AbyssPoints;
        var early = new List<RingFrame>();
        var late = new List<RingFrame>();
        foreach (RingFrame f in _ring)
        {
            TimeSpan d = f.At - p.At;
            if (d >= -Around && d <= Around)
            {
                early.Add(f);
            }
            else if (d >= LateFrom && d <= LateTo)
            {
                late.Add(f);
            }
        }

        bool Has(int op) => early.Any(f => f.Op == op);
        long amount = Math.Abs(dl);

        // 1. shop purchase: the price of the goods times the quantity, from the client's table
        if (dl < 0)
        {
            foreach (RingFrame f in early.Where(f => f.Op is OpShopAp or OpShopKinah && f.Frame is not null))
            {
                if (TryShop(f.Frame!, p.Currency, out long expected, out string detail) && expected > 0 && expected >= amount)
                {
                    return (WalletSource.Shop, detail, expected == amount ? WalletFlags.None : WalletFlags.FrameOnly);
                }
            }
        }

        // 2. rewards and moves that name their amount in the frame
        foreach (RingFrame f in early.Where(f => f.Frame is not null))
        {
            byte[] b = f.Frame!;
            switch (f.Op)
            {
                case OpDungeonReward when dl > 0 && Contains(b, Pair(item, amount)):
                    return (WalletSource.Dungeon, "", WalletFlags.None);
                case OpTicketInstant when dl > 0 && Contains(b, PairLong(item, amount)):
                    return (WalletSource.InstantTicket, "", WalletFlags.None);
                case OpDeposit when kinah && dl < 0 && Contains(b, U32(amount)):
                    return (WalletSource.WarehouseDeposit, "", WalletFlags.None);
                case OpWithdraw when kinah && dl > 0 && Contains(b, U32(amount)):
                    return (WalletSource.WarehouseWithdraw, "", WalletFlags.None);
                case OpQuestReward when dl > 0 && RewardListHas(b, item, amount):
                    return (WalletSource.Quest, "", WalletFlags.None);
            }
        }

        // 3. Kinah chest opened: the chest stack vanishes (its name carries the value: "Kina Chest: 10,000,000 Kina") and the Kinah comes
        if (kinah && dl > 0)
        {
            long chests = early.Where(f => f.Vanished is not null).SelectMany(f => f.Vanished!).Sum(v => ChestValue((int)v.Item) * v.Count);
            if (chests == dl)
            {
                return (WalletSource.Chest, "", WalletFlags.None);
            }

            if (Has(OpChestA) || Has(OpChestB))
            {
                return (WalletSource.Chest, "", WalletFlags.FrameOnly);
            }
        }

        // 4. extracting gear: the cost is the sum of the table cost of the items that vanished at that moment
        if (Has(OpDecompose))
        {
            if (dl < 0 && kinah)
            {
                long cost = early.Where(f => f.Vanished is not null).SelectMany(f => f.Vanished!).Sum(v => _tables.Decompose.GetValueOrDefault((int)v.Item) * v.Count);
                return (WalletSource.Decompose, "", cost == amount ? WalletFlags.None : WalletFlags.FrameOnly);
            }

            if (dl > 0)
            {
                return (WalletSource.DecomposeReward, "", WalletFlags.FrameOnly);
            }
        }

        // 5. marketplace purchase: its frame comes 0.2 to 0.55 s after the deduction
        if (kinah && dl < 0 && late.Any(f => f.Op == OpMarket))
        {
            return (WalletSource.Market, "", WalletFlags.FrameOnly);
        }

        if (dl < 0)
        {
            if (Has(OpPremium))
            {
                return (WalletSource.PremiumTicket, "", WalletFlags.FrameOnly);
            }

            if (Has(OpVendor))
            {
                return (WalletSource.Vendor, "", WalletFlags.FrameOnly);
            }

            if (kinah && (Has(OpRedrawA) || Has(OpRedrawB)) && _tables.Redraw.Contains(amount))
            {
                return (WalletSource.DutyRedraw, "", WalletFlags.None);
            }

            if (Has(OpConversion))
            {
                return (WalletSource.Conversion, "", WalletFlags.FrameOnly);
            }

            if (Has(OpEnhanceA) || Has(OpEnhanceB))
            {
                return (WalletSource.Enhance, "", WalletFlags.FrameOnly);
            }

            if (kinah && Has(OpRerollA) && Has(OpRerollB) && Has(OpRerollC))
            {
                return (WalletSource.StatReroll, "", WalletFlags.FrameOnly);
            }
        }

        // 6. a kill at that moment (a correlation: the amount is not checked)
        if (dl > 0 && Has(OpKill))
        {
            return (WalletSource.Kill, "", WalletFlags.FrameOnly);
        }

        return (WalletSource.Unknown, "", WalletFlags.None);
    }

    /// <summary>The Kinah inside a chest item, read from the game's English name ("Kina Chest: 10,000,000 Kina"); 0 for any other item.</summary>
    internal static long ChestValue(int item)
    {
        if (Aion2ItemNames.NameOf(item, "en") is not { } name || !name.StartsWith("Kina Chest:", StringComparison.Ordinal))
        {
            return 0;
        }

        long value = 0;
        foreach (char c in name[11..])
        {
            if (c is >= '0' and <= '9')
            {
                value = value * 10 + (c - '0');
            }
            else if (c != ',' && c != ' ' && value > 0)
            {
                break;
            }
        }

        return value;
    }

    private static byte[] U32(long v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, unchecked((uint)v));
        return b;
    }

    private static byte[] Pair(int item, long amount)
    {
        var b = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(b, unchecked((uint)item));
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), unchecked((uint)amount));
        return b;
    }

    private static byte[] PairLong(int item, long amount)
    {
        var b = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(b, unchecked((uint)item));
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(4), unchecked((ulong)amount));
        return b;
    }

    private static bool Contains(byte[] frame, byte[] needle) => frame.Length > 2 && frame.AsSpan(2).IndexOf(needle) >= 0;

    /// <summary>The reward list of 0x3FE2: <c>... | count at byte 14 | count x (item u32, amount u32)</c> from byte 15.</summary>
    private static bool RewardListHas(byte[] f, int item, long amount)
    {
        if (f.Length < 15)
        {
            return false;
        }

        int n = f[14];
        if (15 + 8 * n > f.Length)
        {
            return false;
        }

        for (int i = 0; i < n; i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(f.AsSpan(15 + 8 * i)) == (uint)item && BinaryPrimitives.ReadUInt32LittleEndian(f.AsSpan(19 + 8 * i)) == (uint)amount)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A shop purchase frame (0x098C for AP and coins, 0x038C for Kinah): <c>... | shop id u32 at 4 | count at byte 8 | count x (goods id u32, quantity u32)</c>; the expected price in the currency from the table.</summary>
    private bool TryShop(byte[] f, WalletCurrency currency, out long expected, out string detail)
    {
        expected = 0;
        detail = "";
        if (f.Length < 9)
        {
            return false;
        }

        int n = f[8];
        if (n == 0 || 9 + 8 * n > f.Length)
        {
            return false;
        }

        uint shop = BinaryPrimitives.ReadUInt32LittleEndian(f.AsSpan(4));
        var parts = new List<string>();
        for (int i = 0; i < n; i++)
        {
            int goods = unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(f.AsSpan(9 + 8 * i)));
            long quantity = BinaryPrimitives.ReadUInt32LittleEndian(f.AsSpan(13 + 8 * i));
            if (!_tables.Shop.TryGetValue(goods, out var price))
            {
                continue;
            }

            long unit = currency == WalletCurrency.AbyssPoints ? price.Ap : price.Kinah;
            expected += unit * quantity / Math.Max(1, price.Bundle);
            parts.Add($"{goods}x{quantity}");
        }

        detail = $"shop {shop}: " + string.Join(", ", parts);
        return parts.Count > 0;
    }
}
