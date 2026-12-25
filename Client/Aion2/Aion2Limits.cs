using System.Buffers.Binary;

namespace AionDPS.Aion2;

/// <summary>
/// The limits of the day and the week that the login brings beside the ticket list (all of them right behind it, so they wait with it for the character's name):
/// <list type="bullet">
/// <item><c>0x56e2</c> the supply requests: <c>groups u8 | groups x ( group u32 | tab u8 | begin u64 ms | end u64 ms | n u8 | n x ( group u32 | request u32 | progress u32 ) )</c>. Behind the first and then behind
/// every eighth request (counted through all groups) stands one byte more: "finished" of these eight, the lowest bit first.</item>
/// <item><c>0x3ee2</c> one hand-in: <c>u16 | group u32 | request u32 | progress u32 | finished u8 | ...</c>.</item>
/// <item><c>0xaaff</c> one arena reward counter of the week: <c>kind + 1 u8 | count u8</c>, the kinds of the game's RewardLimit table (1 to 3 wins and 4 to 6 participations of Solitude, Cooperation, Strategy).</item>
/// <item><c>0xa6ff</c> the Kinah from fights today and <c>0xa8ff</c> what was gathered today (for the whole server): <c>value u64 | time u64 ms</c>.</item>
/// </list>
/// Read in the recordings of 11 to 25 December 2026 (an arena win raised the kinds 1 and 4 from 0 to 1; the finished bits agree with the targets of the game's table).
/// </summary>
public static class Aion2Limits
{
    /// <summary>Tickets of our own (no game ids). Supply requests: count = finished, time = when the game brings new ones; the others: time = when it was read.</summary>
    public const int SupplyDailyId = 99000101, SupplyWeeklyId = 99000102, KinahId = 99000103, GatherId = 99000104, ArenaId = 99000110;

    /// <summary>The caps of Kinah and gathering are not in the frames nor in the game's tables; they are what the game's window shows.</summary>
    public const int SupplyMax = 10, KinahMax = 1_000_000, GatherMax = 1000;

    /// <summary>The arena counters in the order they are shown: the kind, the week's cap, the text of the arena and the text of the reward.</summary>
    public static readonly (int Kind, int Cap, string Arena, string Reward)[] Arena =
    {
        (4, 10, "Checklist.Arena1", "Checklist.ArenaJoin"), (1, 30, "Checklist.Arena1", "Checklist.ArenaWin"),
        (5, 10, "Checklist.Arena2", "Checklist.ArenaJoin"), (2, 30, "Checklist.Arena2", "Checklist.ArenaWin"),
        (6, 3, "Checklist.Arena3", "Checklist.ArenaJoin"), (3, 3, "Checklist.Arena3", "Checklist.ArenaWin"),
    };

    private const int RequestBytes = 12, GroupBytes = 22;

    /// <summary>Which list a group of supply requests is: the tens digit is the tab (5402413 daily, 5402421 weekly; the crafting and boss lists have no end). 0 = none of the two.</summary>
    private static int SupplyIdOf(uint group) => (group / 1_000_000) is 5 or 6 ? (group / 10 % 10) switch { 1 => SupplyDailyId, 2 => SupplyWeeklyId, _ => 0 } : 0;

    private static bool IsTime(ulong ms) => ms is >= 1_500_000_000_000 and <= 4_000_000_000_000;

    /// <summary>The finished requests of the day and of the week. The frame must read to its last byte.</summary>
    public static bool TryParseSupply(ReadOnlySpan<byte> frame, out List<TicketReading> readings)
    {
        readings = new List<TicketReading>();
        if (frame.Length < 3)
        {
            return false;
        }

        int p = 3, seen = 0, finished = 0;
        var found = new List<(int Id, long End, int First, int Count)>();
        var done = new List<bool>();
        for (int g = 0; g < frame[2]; g++)
        {
            if (p + GroupBytes > frame.Length)
            {
                return false;
            }

            uint group = BinaryPrimitives.ReadUInt32LittleEndian(frame[p..]);
            ulong end = BinaryPrimitives.ReadUInt64LittleEndian(frame[(p + 13)..]);
            int n = frame[p + 21];
            p += GroupBytes;
            if (SupplyIdOf(group) is not 0 and int id && n > 0 && IsTime(end))
            {
                found.Add((id, (long)end, seen, n));
            }

            for (int i = 0; i < n; i++, seen++)
            {
                int size = RequestBytes + (seen % 8 == 0 ? 1 : 0);
                if (p + size > frame.Length || BinaryPrimitives.ReadUInt32LittleEndian(frame[p..]) != group)
                {
                    return false;
                }

                if (seen % 8 == 0)
                {
                    finished = frame[p + RequestBytes];
                }

                done.Add((finished >> (seen % 8) & 1) != 0);
                p += size;
            }
        }

        if (p != frame.Length)
        {
            return false;
        }

        foreach ((int id, long end, int first, int count) in found)
        {
            readings.Add(new TicketReading(id, new TicketValue(done.GetRange(first, count).Count(d => d), 0, end)));
        }

        return readings.Count > 0;
    }

    /// <summary>A hand-in that finished a request of the day or the week: which of the two lists gets one more.</summary>
    public static bool TryParseHandIn(ReadOnlySpan<byte> frame, out int id)
    {
        id = frame.Length >= 17 && frame[16] == 1 ? SupplyIdOf(BinaryPrimitives.ReadUInt32LittleEndian(frame[4..])) : 0;
        return id != 0;
    }

    public static bool TryParseArena(ReadOnlySpan<byte> frame, DateTime at, out TicketReading reading)
    {
        reading = default!;
        if (frame.Length != 4 || frame[2] is < 2 or > 7)
        {
            return false;
        }

        reading = new TicketReading(ArenaId + frame[2] - 1, new TicketValue(frame[3], 0, new DateTimeOffset(at.ToUniversalTime()).ToUnixTimeMilliseconds()));
        return true;
    }

    /// <summary>The Kinah from fights (<see cref="KinahId"/>) or the gathering (<see cref="GatherId"/>) of the day.</summary>
    public static bool TryParseDay(ReadOnlySpan<byte> frame, int id, out TicketReading reading)
    {
        reading = default!;
        if (frame.Length != 18)
        {
            return false;
        }

        ulong value = BinaryPrimitives.ReadUInt64LittleEndian(frame[2..]), time = BinaryPrimitives.ReadUInt64LittleEndian(frame[10..]);
        if (value > 1_000_000_000 || !IsTime(time))
        {
            return false;
        }

        reading = new TicketReading(id, new TicketValue((int)value, 0, (long)time));
        return true;
    }
}
