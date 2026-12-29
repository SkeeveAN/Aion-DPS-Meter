using System.IO;
using System.Text.Json;
using AionDPS.Update;

namespace AionDPS.Aion2.Protocol;

/// <summary>
/// Aion 2 boss NPC ids -> boss name and instance, from assets/aion2/npcs/boss_npcs.json. The game
/// sends the NPC id in the frame that announces a monster (see Aion2FrameDecoder.DecodeNpcSpawn);
/// the combat frames themselves carry only a per-spawn entity id, so this table is what turns "entity
/// 30410" into "Enhanced Harcon". Only bosses are listed - an id that is not here is an ordinary mob.
/// An entry may carry <c>maxHp</c>: the server sends no maximum, so a meter that joins mid-fight would take the first reading for it.
/// <c>hpScale</c> "party" marks an exploration boss whose hit points grow with the group: <c>maxHp</c> is then the value for one player.
/// </summary>
public static class Aion2BossCatalog
{
    public sealed record BossInfo(int NpcId, string Name, string Instance, long MaxHp = 0, bool PartyScaled = false);

    // Asked again at every load: a file the data delivery took while the meter runs changes where it lives.
    private static string FilePath => AssetStore.Path("aion2", "npcs", "boss_npcs.json");
    private static IReadOnlyDictionary<int, BossInfo>? _cache;

    /// <summary>Forgets the table read so far, so the next lookup reads the file again (after the data delivery took a newer one).</summary>
    public static void Reload()
    {
        _cache = null;
        _names = null;
        _idByName = null;
    }

    /// <summary>The instances the meter offers (those that have bosses in the table), each once, in the table's order.</summary>
    public static IReadOnlyList<string> Instances() => Load().Values.Select(b => b.Instance).Where(i => i.Length > 0).Distinct().ToList();

    /// <summary>The NPC id of the boss with this English name in an instance (the instance's name may carry a mode: "Fire Temple (Conquest)" belongs to "Fire Temple"); 0 when there is none.</summary>
    public static int IdOf(string bossName, string instanceBase) =>
        Load().Values.Where(b => b.Name == bossName && Aion2Zones.BaseName(b.Instance) == instanceBase).Select(b => b.NpcId).FirstOrDefault();

    public static BossInfo? Find(int npcId) => Load().GetValueOrDefault(npcId);

    private static Dictionary<string, int>? _idByName;

    /// <summary>What the game calls a boss in a language, by the English name a fight is stored and uploaded under; the name itself when the table has no boss called so.
    /// The variants of a boss share their name, except where the table keeps one English name for two of the game's ("Transcendent Bakarma"): the id the game calls so goes first.</summary>
    public static string NameIn(string bossName, string language)
    {
        _idByName ??= Load().Values.GroupBy(b => b.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(b => Aion2Npcs.NameOf(b.NpcId, "en") is not { } name ? 2 : name == g.Key ? 0 : 1).First().NpcId, StringComparer.Ordinal);
        return _idByName.TryGetValue(bossName, out int id) ? Aion2Npcs.NameOf(id, language) ?? bossName : bossName;
    }

    private static HashSet<string>? _names;

    /// <summary>True when the table has a boss of this (English) name: what tells a boss fight in the history, which keeps the names only, from a long one with an ordinary monster.</summary>
    public static bool Knows(string bossName)
    {
        _names ??= Load().Values.Select(b => b.Name).Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
        return _names.Contains(bossName);
    }

    /// <summary>True when a monster of this NPC id carries the (English) name of a boss of the table without being one: a copy a boss makes of itself (Singing Ellyde's
    /// clones use her skills) has an NPC id of its own and is no entry of the table, but what it casts is the boss's.</summary>
    public static bool IsBossNamed(int npcId)
    {
        return Aion2Npcs.NameOf(npcId, "en") is { Length: > 0 } name && Knows(name);
    }

    private static IReadOnlyDictionary<int, BossInfo> Load()
    {
        if (_cache is { } cached)
        {
            return cached;
        }

        var table = new Dictionary<int, BossInfo>();
        try
        {
            if (File.Exists(FilePath))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(FilePath));
                foreach (JsonProperty entry in doc.RootElement.GetProperty("bosses").EnumerateObject())
                {
                    if (int.TryParse(entry.Name, out int id))
                    {
                        table[id] = new BossInfo(id, entry.Value.GetProperty("name").GetString() ?? "", entry.Value.GetProperty("instance").GetString() ?? "",
                            entry.Value.TryGetProperty("maxHp", out JsonElement hp) && hp.TryGetInt64(out long maxHp) ? maxHp : 0,
                            entry.Value.TryGetProperty("hpScale", out JsonElement scale) && scale.ValueKind == JsonValueKind.String && scale.GetString() == "party");
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // Missing or broken table: no boss is recognised, the meter keeps working.
        }

        _cache = table;
        return table;
    }
}
