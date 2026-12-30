using AionDPS.Aion2.Protocol;

namespace AionDPS.Ui;

/// <summary>
/// What the screen calls a player, a boss or a side. A fight keeps the English name of its boss (the website groups by it) and "Player #12" for a player whose name has not arrived yet (the uploads leave
/// those out by it); what is shown is in the program's language. Only for texts on the screen or for the clipboard, never for an upload, a stored fight or a comparison.
/// </summary>
public static class ShownNames
{
    /// <summary>How the entity directory calls a player without a name, followed by the object id.</summary>
    public const string Unnamed = "Player #";

    /// <summary>A player: the name, or "Spieler #12" while it is not known; "Magier #7" for a nameless challenger of the Abyss Outland (<see cref="Aion2.Aion2EntityDirectory.ChallengerName"/>).</summary>
    public static string Player(string name)
    {
        if (!name.StartsWith(Unnamed, StringComparison.Ordinal))
        {
            return name;
        }

        string rest = name[Unnamed.Length..];
        return rest.LastIndexOf(' ') is > 0 and int gap
            ? $"{Data.ClassCatalog.DisplayName(rest[..gap], LocalizationManager.Instance.Language)} #{rest[(gap + 1)..]}"
            : string.Format(LocalizationManager.Instance["Main.UnnamedPlayer"], rest);
    }

    /// <summary>A name that can be a player's or a boss's (what hit whom): a boss by its English name is what the game calls it in the program's language.</summary>
    public static string Of(string name) => Aion2BossCatalog.NameIn(Player(name), LocalizationManager.Instance.Language);

    /// <summary>What was fought, never a player: also an ordinary monster, kept under the name it had in the program's language of that day, and a stay without a name (until 2026-12-06 its number, "0x00005BE4").</summary>
    public static string Boss(string name)
    {
        LocalizationManager loc = LocalizationManager.Instance;
        if (name.StartsWith("0x", StringComparison.Ordinal) || LocalizationManager.SupportedLanguages.Any(l => loc.In("Sessions.Boss.Unknown", l.Code) == name))
        {
            return loc["Sessions.Boss.Unknown"];
        }

        string boss = Of(name);
        return boss != name ? boss : Aion2Npcs.Translate(name, loc.Language) ?? name;
    }

    /// <summary>A boss where there is little room: his name without the title ("Nayatman" for "Broodkeeper Nayatman"); the whole name where that cannot be told for sure.</summary>
    public static string BossShort(string name) => Aion2BossCatalog.ShortNameOf(name, Boss(name), LocalizationManager.Instance.Language);

    /// <summary>"Elyos" or "Asmodian" in the program's language.</summary>
    public static string Faction(string faction) => faction switch
    {
        "Elyos" => LocalizationManager.Instance["Settings.FarmMap.Elyos"],
        "Asmodian" => LocalizationManager.Instance["Settings.FarmMap.Asmodians"],
        _ => faction,
    };
}
