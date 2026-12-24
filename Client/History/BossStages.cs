using System.IO;
using System.Text.Json;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;

namespace AionDPS.History;

/// <summary>What a boss of the catalog is: the kind of content (as the website groups it), the difficulty step, and its English name and instance (the key of the personal best fights).</summary>
public sealed record BossKind(string Category, string Mode, string Name, string Instance)
{
    /// <summary>One card of the best fights page: the same boss in the same instance on the same step.</summary>
    public string Key => Category + "|" + Instance + "|" + Name + "|" + Mode;
}

/// <summary>
/// The kind and the difficulty step of a boss by its NPC id, from assets/aion2/npcs/boss_stages.json (made from the website's boss data with the same rules the website
/// uses: the n-th id of a Nightmare boss is level n, Transcendence steps by id, Ascension by the level of the spawn frame or a table of ids).
/// </summary>
public static class BossStages
{
    private static Dictionary<int, (string Category, string Mode)>? _table;

    private static Dictionary<int, (string Category, string Mode)> Table() => _table ??= Load();

    private static Dictionary<int, (string Category, string Mode)> Load()
    {
        var table = new Dictionary<int, (string, string)>();
        try
        {
            string path = AssetStore.Path("aion2", "npcs", "boss_stages.json");
            if (File.Exists(path))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (JsonProperty entry in doc.RootElement.GetProperty("npcs").EnumerateObject())
                {
                    if (int.TryParse(entry.Name, out int id) && entry.Value.GetArrayLength() == 2)
                    {
                        table[id] = (entry.Value[0].GetString() ?? "", entry.Value[1].GetString() ?? "");
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // no table: no boss has a kind, the page stays empty
        }

        return table;
    }

    /// <summary>How many steps a Nightmare boss has (0 for a boss without numbered steps).</summary>
    internal static int Steps(BossKind kind) =>
        Table().Where(e => e.Value.Category == kind.Category && Aion2BossCatalog.Find(e.Key) is { } boss && boss.Name == kind.Name && boss.Instance == kind.Instance).Select(e => int.TryParse(e.Value.Mode, out int n) ? n : 0).DefaultIfEmpty().Max();

    /// <summary>The kind of the boss with this NPC id (<paramref name="level"/> is the level of its spawn frame, 0 when not known); null when the id is no boss of the catalog.</summary>
    public static BossKind? Of(int npcId, int level)
    {
        if (Aion2BossCatalog.Find(npcId) is not { } boss)
        {
            return null;
        }

        (string category, string mode) = Table().TryGetValue(npcId, out var kind) ? kind : ("", "");
        if (category == "ascension")
        {
            // the level the game names wins over the table (the website does the same)
            mode = level switch { 45 => "easy", 50 => "medium", 55 => "hard", 60 => "extreme", _ => mode };
        }

        return new BossKind(category, mode, boss.Name, boss.Instance);
    }
}
