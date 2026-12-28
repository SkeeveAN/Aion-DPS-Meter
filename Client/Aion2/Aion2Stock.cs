using System.Buffers.Binary;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Aion2;

/// <summary>Where a stock lies: the three places the crafting tool counts (the container numbers are the game's).</summary>
[Flags]
public enum StockSources
{
    None = 0,
    Inventory = 1,
    CharacterStorage = 2,
    AccountStorage = 4,
    All = Inventory | CharacterStorage | AccountStorage,
}

/// <summary>
/// What the local player owns, read from the data stream: the inventory, the character storage and the account (server) storage.
/// <para>At world entry the server sends one big frame (0x1156) with every container: <c>10 02 | number of records | records</c>, a record being
/// <c>flag (1 = gear) | the stack's own number, 8 bytes | item id u32 | quantity u64 | container u8 | place u16 | ...</c>
/// (container 1 = the cube of the inventory with the currencies, 15 = character storage, 2 = account storage, 11 = the worn gear, 14 = a second gear set).
/// Gear carries more bytes after the place, so a record is found by its shape, not by a fixed size; checked on 2026-12-28 at 29 logins: as many records as the frame announces, every time.</para>
/// <para>Later changes arrive in 0x1B56, the same records with a kind byte in front of each (0 new, 1 changed or moved, 2 gone), of the storages too. What moves is followed by its own number,
/// see <see cref="StackBook"/>.</para>
/// </summary>
public static class Aion2Stock
{
    public const int InventoryContainer = 1;
    public const int CharacterStorageContainer = 15;
    public const int AccountStorageContainer = 2;

    private static readonly object Gate = new();
    private static readonly StackBook Stacks = new();

    /// <summary>Raised after the stock changed (on the thread that decoded the frame).</summary>
    public static event Action? Changed;

    /// <summary>When the last full frame (login) was read; null before the first.</summary>
    public static DateTime? SnapshotAt { get; private set; }

    /// <summary>True once a login frame was read in this run.</summary>
    public static bool HasData => SnapshotAt is not null;

    /// <summary>Forgets everything (a new connection, the test modes).</summary>
    public static void Reset()
    {
        lock (Gate)
        {
            Stacks.Clear();
            SnapshotAt = null;
        }

        Changed?.Invoke();
    }

    /// <summary>The login frame (0x1156, with its opcode): replaces everything.</summary>
    public static void NoteSnapshot(ReadOnlySpan<byte> frame, DateTime at)
    {
        // the login frame is always 15 KB or more; a smaller one of that opcode would be something else
        if (frame.Length < 5000)
        {
            return;
        }

        List<Record> records = Read(frame, login: true);
        if (records.Count == 0)
        {
            return;
        }

        lock (Gate)
        {
            Stacks.Clear();
            foreach (Record r in records)
            {
                Stacks.Note(r);
            }

            SnapshotAt = at;
        }

        Changed?.Invoke();
    }

    /// <summary>A change of the inventory or a storage (0x1B56, with its opcode).</summary>
    public static void NoteChange(ReadOnlySpan<byte> frame, DateTime at)
    {
        List<Record> records = Read(frame, login: false);
        if (records.Count == 0)
        {
            return;
        }

        lock (Gate)
        {
            // Nothing to add to before the login frame: a recording that starts later has no stock to follow. Only the Odyle energy items are kept
            // (what the meter saw arrive is a number the website may show, marked as not complete).
            foreach (Record r in SnapshotAt is null ? records.Where(r => IsOdyleItem(r.Item)) : records)
            {
                Stacks.Note(r);
            }

            if (SnapshotAt is null)
            {
                return;
            }
        }

        Changed?.Invoke();
    }

    /// <summary>How many of an item lie in the chosen places.</summary>
    public static long Count(int item, StockSources sources)
    {
        long total = 0;
        lock (Gate)
        {
            foreach ((int container, StockSources source) in Places)
            {
                if ((sources & source) != 0)
                {
                    total += Stacks.In(container).Where(v => v.Item == item).Sum(v => v.Quantity);
                }
            }
        }

        return total;
    }

    /// <summary>Every item of the chosen places with its quantity.</summary>
    public static Dictionary<int, long> Totals(StockSources sources)
    {
        var totals = new Dictionary<int, long>();
        lock (Gate)
        {
            foreach ((int container, StockSources source) in Places)
            {
                if ((sources & source) != 0)
                {
                    foreach (StackBook.Stack stack in Stacks.In(container))
                    {
                        totals[stack.Item] = totals.GetValueOrDefault(stack.Item) + stack.Quantity;
                    }
                }
            }
        }

        return totals;
    }

    /// <summary>True for the keys that open Hidden Cubes (bound or not, with or without a term): the game's English name starts with "Key: Hidden Cube".</summary>
    public static bool IsCubeKey(int item) => Aion2ItemNames.NameOf(item, "en") is { } name && name.StartsWith("Key: Hidden Cube", StringComparison.Ordinal);

    /// <summary>How many Hidden Cube keys the character carries in the inventory (a cube is opened with keys from there); null while the login frame is not read yet.
    /// A key with a term (7/10/30 days) that has run out stays in the bag but opens nothing: it does not count.</summary>
    public static long? CubeKeys() => CubeKeyCounts() is { } c ? c.Valid : null;

    /// <summary>The Hidden Cube keys in the inventory, the usable ones and the ones whose term has run out; null while the login frame is not read yet.</summary>
    public static (long Valid, long Expired)? CubeKeyCounts() => CubeKeyPlaces() is { } p ? (p.Valid, p.Expired) : null;

    /// <summary>Where the Hidden Cube keys lie: the usable and the run-out ones in the inventory (the only place a cube takes them from), and the usable ones in the character storage and in the account storage.</summary>
    public sealed record CubeKeyStock(long Valid, long Expired, long Storage, long Account);

    /// <summary>The keys by place; null while the login frame is not read yet.</summary>
    public static CubeKeyStock? CubeKeyPlaces()
    {
        if (!HasData)
        {
            return null;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (Gate)
        {
            (long valid, long expired) = CubeKeysIn(InventoryContainer, now);
            return new CubeKeyStock(valid, expired, CubeKeysIn(CharacterStorageContainer, now).Valid, CubeKeysIn(AccountStorageContainer, now).Valid);
        }
    }

    /// <summary>The keys of one container (call under the lock): usable, and run out (a key with a term that has passed stays in the bag but opens nothing).</summary>
    private static (long Valid, long Expired) CubeKeysIn(int container, long now)
    {
        long valid = 0, expired = 0;
        foreach (StackBook.Stack stack in Stacks.In(container).Where(s => IsCubeKey(s.Item)))
        {
            if (stack.Expires <= 0 || stack.Expires > now)
            {
                valid += stack.Quantity;
            }
            else
            {
                expired += stack.Quantity;
            }
        }

        return (valid, expired);
    }

    /// <summary>One stack of an Odyle energy item: where it lies and when it runs out (UTC ms, 0 = no term seen).</summary>
    public sealed record OdyleStack(int Item, long Quantity, StockSources Place, long ExpiresMs);

    /// <summary>True for the items that recharge Odyle energy (small and large, bound or not, with or without a term): the game's English name says "Odyle Energy".</summary>
    public static bool IsOdyleItem(int item) => Aion2ItemNames.NameOf(item, "en") is { } name && name.Contains("Odyle Energy", StringComparison.Ordinal);

    /// <summary>The energy one piece recharges: 10 for the small item, 40 for the large one (as the item texts of the game say).</summary>
    public static int OdyleUnitOf(int item) => Aion2ItemNames.NameOf(item, "en") is { } name && name.Contains("Small", StringComparison.Ordinal) ? 10 : 40;

    /// <summary>Every stack of Odyle energy items in the inventory and both storages.</summary>
    public static List<OdyleStack> OdyleStacks()
    {
        var stacks = new List<OdyleStack>();
        lock (Gate)
        {
            foreach ((int container, StockSources source) in Places)
            {
                stacks.AddRange(Stacks.In(container).Where(s => IsOdyleItem(s.Item)).OrderBy(s => s.Slot).Select(s => new OdyleStack(s.Item, s.Quantity, source, s.Expires)));
            }
        }

        return stacks;
    }

    /// <summary>The energy that all Odyle items in the inventory and the storages recharge together (quantity times 10 or 40), the way the guild list on the website adds it up; null while no item list was seen.</summary>
    public static int? OdyleItemEnergy() => HasData ? (int)Math.Min(int.MaxValue, OdyleStacks().Sum(x => x.Quantity * OdyleUnitOf(x.Item))) : null;

    private static readonly (int Container, StockSources Source)[] Places =
    {
        (InventoryContainer, StockSources.Inventory),
        (CharacterStorageContainer, StockSources.CharacterStorage),
        (AccountStorageContainer, StockSources.AccountStorage),
    };

    /// <param name="Kind">0 new, 1 changed or moved, 2 gone; the login list has no kinds (1).</param>
    /// <param name="Id">The stack's own number.</param>
    internal readonly record struct Record(int Kind, int Container, int Slot, int Item, long Quantity, long Expires, ulong Id)
    {
        public bool Gone => Kind == 2 || Quantity <= 0;
    }

    /// <summary>The records of a frame (opcode, then the body), found by their shape; see the class remarks.</summary>
    internal static List<Record> Read(ReadOnlySpan<byte> frame, bool login)
    {
        var records = new List<Record>();
        ReadOnlySpan<byte> body = frame.Length > 2 ? frame[2..] : default;
        for (int i = login ? 9 : 10; i + 15 <= body.Length; i++)
        {
            // before the item: the flag and the stack's number, whose bytes 3, 4 and 7 are always 0; behind it a quantity that fits
            int item = unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(body[i..]));
            if (item < 100_000_000 || body[i - 9] > 1 || body[i - 5] != 0 || body[i - 4] != 0 || body[i - 1] != 0 || (!login && body[i - 10] > 2)
                || body[i + 9] != 0 || body[i + 10] != 0 || body[i + 11] != 0 || !Aion2ItemNames.Knows(item))
            {
                continue;
            }

            // three bytes after the place, then the term as UTC ms (0 or absent for an item without one); a mark in the third byte pushes it one byte further. Only a date of the game's years counts
            int term = i + 17 < body.Length && body[i + 17] != 0 ? i + 19 : i + 18;
            long expires = term + 8 <= body.Length ? unchecked((long)BinaryPrimitives.ReadUInt64LittleEndian(body[term..])) : 0;
            records.Add(new Record(login ? 1 : body[i - 10], body[i + 12], BinaryPrimitives.ReadUInt16LittleEndian(body[(i + 13)..]), item, unchecked((long)BinaryPrimitives.ReadUInt64LittleEndian(body[(i + 4)..])),
                expires is > 1_700_000_000_000 and < 2_300_000_000_000 ? expires : 0, BinaryPrimitives.ReadUInt64LittleEndian(body[(i - 8)..])));
            i += 14;
        }

        return records;
    }
}
