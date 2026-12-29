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

    /// <summary>Last words of a boss's English name that are no name ("Mau Mender", "Water Spirit"): such a boss keeps the whole one.</summary>
    private static readonly HashSet<string> PlainWords = new(StringComparer.Ordinal)
    {
        "Brawler", "Mender", "Soldier", "Totem", "Spirit", "Sword", "Reactor", "Ordeal", "Chief", "Device", "Specimen",
    };

    /// <summary>
    /// The name of a boss without his title: "Nayatman" for "Broodkeeper Nayatman", in every language of the game. In English it is the last word before "of"; the languages written with Latin or
    /// Cyrillic letters have it as the word that is most like that one, Korean puts it last, Japanese writes it in Katakana at the end. Where none of this fits, the whole name.
    /// </summary>
    public static string ShortNameOf(string english, string local, string language)
    {
        static string Bare(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\s*[(（][^)）]*[)）]", "").Trim();
        string whole = Bare(local);
        string[] title = System.Text.RegularExpressions.Regex.Split(Bare(english), " (?:of|the) ")[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (whole.Length == 0 || title.Length == 0 || english.Contains("'s ", StringComparison.Ordinal) || PlainWords.Contains(title[^1]))
        {
            return local;
        }

        string proper = title[^1];
        if (language == "en")
        {
            return Bare(english) == whole ? proper : local;
        }

        if (language == "ja")
        {
            int from = whole.Length;
            while (from > 0 && whole[from - 1] is (>= 'ァ' and <= 'ヺ') or 'ー')
            {
                from--;
            }

            return whole.Length - from >= 2 ? whole[from..] : local;
        }

        string[] words = whole.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (language is "zh" or "zh-TW")
        {
            return local;
        }

        if (words.Length < 2)
        {
            return local;
        }

        if (language == "ko")
        {
            return words[^1];
        }

        string wanted = Plain(proper);
        (string word, int off) = words.Select(w => (w, Distance(Plain(w), wanted))).MinBy(w => w.Item2);
        return off <= Math.Max(1, wanted.Length * (language == "ru" ? 0.55 : 0.34)) ? word : local;
    }

    /// <summary>Small letters without accents; Russian ones as they are spoken.</summary>
    private static string Plain(string word)
    {
        const string cyrillic = "абвгдежзийклмнопрстуфхцчшщыэюя";
        string[] latin = { "a", "b", "v", "g", "d", "e", "j", "z", "i", "i", "k", "l", "m", "n", "o", "p", "r", "s", "t", "u", "f", "h", "c", "c", "s", "s", "y", "e", "u", "a" };
        var plain = new System.Text.StringBuilder();
        foreach (char c in word.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark || c is 'ь' or 'ъ')
            {
                continue;
            }

            int at = cyrillic.IndexOf(c);
            plain.Append(at >= 0 ? latin[at] : c.ToString());
        }

        return plain.ToString();
    }

    /// <summary>How many letters have to be changed, added, taken away or swapped with their neighbour to get from one word to the other.</summary>
    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++)
        {
            for (int j = 0; j <= b.Length; j++)
            {
                if (i == 0 || j == 0)
                {
                    d[i, j] = i + j;
                    continue;
                }

                d[i, j] = Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
        }

        return d[a.Length, b.Length];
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
