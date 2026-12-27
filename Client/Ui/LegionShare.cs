using AionDPS.Aion2;

namespace AionDPS.Ui;

/// <summary>
/// Who sees the two switches of the legion Akatsuki on Kaisinel (the complete login, the complete network log) and for whom they work: a player with a character in that
/// legion. One answer for the settings, the hotkey, the recording and the sending, so a switch that is seen works and one that is not seen does nothing.
/// </summary>
internal static class LegionShare
{
    internal const string Legion = "Akatsuki";
    internal const int ServerId = 1304;

    /// <summary>What the last login lists said about the own characters, or what the running game said last (kept in the settings).</summary>
    internal static bool IsMember(MeterSettings settings) => settings.LoginShareEligible || HasMember(Aion2Tickets.Snapshot());

    /// <summary>Whether one of the own characters is in the legion. <paramref name="now"/>: the character that is played, whose legion the game may name newer than the list.</summary>
    internal static bool HasMember(IEnumerable<TicketCharacter> own, (string Name, int ServerId, string? Legion)? now = null)
    {
        if (now is { ServerId: ServerId } me && !string.IsNullOrWhiteSpace(me.Legion))
        {
            return IsLegion(me.Legion) || own.Any(c => c.Name != me.Name && Belongs(c));
        }

        return own.Any(Belongs);
    }

    internal static bool IsLegion(string? name) => string.Equals(name?.Trim(), Legion, StringComparison.OrdinalIgnoreCase);

    private static bool Belongs(TicketCharacter c) => c.ServerId == ServerId && IsLegion(c.Legion);
}
