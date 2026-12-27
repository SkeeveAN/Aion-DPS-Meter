using System.Buffers.Binary;

namespace AionDPS.Aion2;

/// <summary>
/// The own character's hit points, MP and stamina (German client: SP) as the server last sent them; a null current value was not sent yet.
/// The stream has them in two places: the full set in the own character record (0x3336, see <see cref="TryRead"/>) after a login and a zone change, and every change in
/// the stats frame (0x008d): 4-byte kinds 1 = MP, 8 = most MP, 3 = stamina, 10 = most stamina, 8-byte kinds 0 and 7 = hit points and their maximum. Checked 27 December 2026
/// against a video of the same fight (the numbers of the game's own bars, the thin stamina bar under the name); kind 10 equals stat 242 "Stamina" of the stat frame.
/// Kind 6 / 13 is the arc of gliding, not the stamina.
/// </summary>
public sealed record Aion2OwnVitals(int Entity, long? Hp = null, long? HpMax = null, long? Mp = null, long? MpMax = null, long? Stamina = null, long? StaminaMax = null)
{
    /// <summary>The set with what a stats frame changed.</summary>
    public Aion2OwnVitals With(IReadOnlyList<(byte Kind, uint Value)> small, long? hp, long? hpMax)
    {
        var v = this with { Hp = hp ?? Hp, HpMax = hpMax ?? HpMax };
        foreach (var (kind, value) in small)
        {
            v = kind switch
            {
                1 => v with { Mp = value },
                8 => v with { MpMax = value },
                3 => v with { Stamina = value },
                10 => v with { StaminaMax = value },
                _ => v,
            };
        }

        return v;
    }

    /// <summary>What a bar shows: the value and its maximum. A value that was not sent yet is full (the server sends every change, so nothing has been used); a maximum below the
    /// value (the first steps after a zone change) or not known (the tool was started in the middle) is at least the value. Null: nothing known.</summary>
    public static (long Value, long Max)? Bar(long? value, long? max)
    {
        long most = Math.Max(value ?? 0, max ?? 0);
        return most > 0 ? (value ?? most, most) : null;
    }

    private const uint GaugeMax = 100_000;

    /// <summary>
    /// The set in the own character record: <c>hp varint | max varint | mp u32 | max u32 | 0 u32 | 0 u32 | stamina u32 | max u32 | gauge u32 | max u32 | gauge step u32 | u32 | 100000 u32 |
    /// glide u32 | max u32</c>. Found by its shape (every current value at most its maximum, the constants in their places); null when there is not exactly one such place.
    /// </summary>
    public static Aion2OwnVitals? TryRead(ReadOnlySpan<byte> frame, int entity)
    {
        Aion2OwnVitals? found = null;
        for (int at = 4; at + 52 <= frame.Length; at++)
        {
            ReadOnlySpan<byte> f = frame;
            uint U(ReadOnlySpan<byte> s, int index) => BinaryPrimitives.ReadUInt32LittleEndian(s[(at + index * 4)..]);

            uint mp = U(f, 0), mpMax = U(f, 1), stamina = U(f, 4), staminaMax = U(f, 5), gauge = U(f, 6), gaugeMaximum = U(f, 7);
            if (U(f, 8) > 20 || U(f, 9) > GaugeMax || U(f, 10) != GaugeMax || U(f, 11) > U(f, 12) || U(f, 12) is 0 or > 100_000_000
                || mpMax is 0 or > 10_000_000 || mp > mpMax || staminaMax is 0 or > 100_000_000 || stamina > staminaMax || gauge > gaugeMaximum)
            {
                continue;
            }

            int end = at;
            if (!TryReadVarintBefore(f, ref end, out long hpMax) || !TryReadVarintBefore(f, ref end, out long hp) || hpMax <= 0 || hp > hpMax)
            {
                continue;
            }

            if (found is not null)
            {
                return null;
            }

            found = new Aion2OwnVitals(entity, hp, hpMax, mp, mpMax, stamina, staminaMax);
        }

        return found;
    }

    /// <summary>The varint that ends right before <paramref name="end"/> (its last byte has the high bit clear, all before it have it set).</summary>
    private static bool TryReadVarintBefore(ReadOnlySpan<byte> frame, ref int end, out long value)
    {
        value = 0;
        if (end < 1 || (frame[end - 1] & 0x80) != 0)
        {
            return false;
        }

        int start = end - 1;
        while (start > 0 && end - start < 6 && (frame[start - 1] & 0x80) != 0)
        {
            start--;
        }

        for (int i = end - 1; i >= start; i--)
        {
            value = value << 7 | (long)(frame[i] & 0x7f);
        }

        end = start;
        return true;
    }
}
