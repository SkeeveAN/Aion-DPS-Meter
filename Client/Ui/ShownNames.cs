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

    /// <summary>A player: the name, or "Spieler #12" while it is not known.</summary>
    public static string Player(string name) =>
        name.StartsWith(Unnamed, StringComparison.Ordinal) ? string.Format(LocalizationManager.Instance["Main.UnnamedPlayer"], name[Unnamed.Length..]) : name;

    /// <summary>A boss by its English name: what the game calls it in the program's language.</summary>
    public static string Boss(string name) => Aion2BossCatalog.NameIn(name, LocalizationManager.Instance.Language);

    /// <summary>A name that can be a player's or a boss's (what hit whom).</summary>
    public static string Of(string name) => Boss(Player(name));

    /// <summary>"Elyos" or "Asmodian" in the program's language.</summary>
    public static string Faction(string faction) => faction switch
    {
        "Elyos" => LocalizationManager.Instance["Settings.FarmMap.Elyos"],
        "Asmodian" => LocalizationManager.Instance["Settings.FarmMap.Asmodians"],
        _ => faction,
    };
}
