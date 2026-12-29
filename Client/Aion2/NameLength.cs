namespace AionDPS.Aion2;

/// <summary>How long a player's or legion's name in a frame can be.</summary>
internal static class NameLength
{
    /// <summary>
    /// Up to 24 bytes, or up to 36 when that is not more than twelve characters: a name of nine Chinese ones takes 27 bytes (Verteron, 2026-12-29), and the longest the website knows takes 36.
    /// The count keeps longer runs of plain letters out, which are texts of the game and no names.
    /// </summary>
    public static bool Fits(ReadOnlySpan<byte> frame, int at, int length)
    {
        if (length <= 24)
        {
            return true;
        }

        if (length > 36 || at + length > frame.Length)
        {
            return false;
        }

        int characters = 0;
        foreach (byte b in frame.Slice(at, length))
        {
            characters += (b & 0xC0) != 0x80 ? 1 : 0;
        }

        return characters <= 12;
    }
}
