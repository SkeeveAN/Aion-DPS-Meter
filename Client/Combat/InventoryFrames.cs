using System.Buffers.Binary;

namespace AionDPS.Combat;

/// <summary>
/// Inventory messages the way the game sends them, for the checks: the list of everything at login (0x1156) and a change (0x1B56). A record is
/// <c>flag (1 = gear) | the stack's own number, 8 bytes | item u32 | quantity u64 | container | place u16 | 2 bytes | mark, and one byte more when it is not 0 | term u64 | the rest</c>;
/// a change has a kind byte before it (0 new, 1 changed or moved, 2 gone). The number stays with a stack wherever it goes.
/// </summary>
internal static class InventoryFrames
{
    internal const int Inventory = 1, CharacterStorage = 15, AccountStorage = 2;
    private const int LongestStep = 1 << 24;

    /// <param name="Id">The stack's own number; 0 = one made from the item and its place (for a stack that never moves).</param>
    /// <param name="Mark">Some stacks carry a mark (2, 10, 34 were seen): their term stands one byte later.</param>
    /// <param name="GearRest">Gear carries more bytes after the term: the last one is this value, the byte in front of the next record.</param>
    internal readonly record struct Row(byte Kind, int Container, int Slot, int Item, long Quantity, int Id = 0, long Expires = 0, byte Mark = 0, byte? GearRest = null);

    /// <summary>The list at login: 10 02, the number of records, the records; padded to the 15 KB and more a real one has.</summary>
    internal static byte[] Login(params Row[] rows) => Build(0x11, new byte[] { 0x10, 0x02 }, rows, 6000);

    internal static byte[] Change(params Row[] rows) => Build(0x1b, Array.Empty<byte>(), rows, 0);

    private static byte[] Build(byte opcode, byte[] head, Row[] rows, int minimumLength)
    {
        bool change = opcode == 0x1b;
        var frame = new List<byte> { opcode, 0x56 };
        frame.AddRange(head);
        for (int n = rows.Length; ; n >>= 7)
        {
            frame.Add((byte)(n > 0x7f ? n & 0x7f | 0x80 : n));
            if (n <= 0x7f)
            {
                break;
            }
        }

        var number = new byte[8];
        foreach (Row r in rows)
        {
            if (change)
            {
                frame.Add(r.Kind);
            }

            frame.Add((byte)(r.GearRest is null ? 0 : 1));
            // the game's numbers: a count in the lowest three bytes, two bytes further up, the others 0
            long id = r.Id != 0 ? r.Id : (long)(r.Item % 60_000) * LongestStep + r.Container * 1000 + r.Slot + 1;
            frame.AddRange(new[] { (byte)id, (byte)(id >> 8), (byte)(id >> 16), (byte)0, (byte)0, (byte)(id >> 24), (byte)(id >> 32), (byte)0 });
            BinaryPrimitives.WriteInt32LittleEndian(number, r.Item);
            frame.AddRange(number[..4]);
            BinaryPrimitives.WriteInt64LittleEndian(number, r.Quantity);
            frame.AddRange(number);
            frame.AddRange(new[] { (byte)r.Container, (byte)r.Slot, (byte)(r.Slot >> 8), (byte)0, (byte)0, r.Mark });
            if (r.Mark != 0)
            {
                frame.Add(0);
            }

            BinaryPrimitives.WriteInt64LittleEndian(number, r.Expires);
            frame.AddRange(number);
            if (change)
            {
                frame.AddRange(new byte[] { 2, 0, 0 });
            }

            if (r.GearRest is byte last)
            {
                frame.AddRange(new byte[60]);
                frame.Add(last);
            }
        }

        while (frame.Count < minimumLength)
        {
            frame.Add(0);
        }

        return frame.ToArray();
    }
}
