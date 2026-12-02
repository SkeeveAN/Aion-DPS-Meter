using System.IO;
using System.Text.Json;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;

namespace AionDPS.Aion2;

/// <summary>One stat of the soul binding pools: the stream's id, the names in the client's languages and how the raw value reads (percent in hundredths).</summary>
public sealed class GearStatDef
{
    public int? Id { get; set; }
    public Dictionary<string, string> Names { get; set; } = new();
    public int Scale { get; set; } = 1;
    public bool Percent { get; set; }
}

public sealed class GearSlotDef
{
    public string Key { get; set; } = "";
    public string Group { get; set; } = "";
    public int[] Indexes { get; set; } = Array.Empty<int>();
}

public sealed class GearClassDef
{
    public string[] Weapons { get; set; } = Array.Empty<string>();
    public string[] Offhand { get; set; } = Array.Empty<string>();
    public List<int[]> Passives { get; set; } = new();
    public int[] Best { get; set; } = Array.Empty<int>();
}

/// <summary>What the community guide wants on a slot: the required stats (priority 1, all of them), then the wished stats in order, then the class's best passives.</summary>
public sealed class GearPrio
{
    public string[] Must { get; set; } = Array.Empty<string>();
    public List<string[]> List { get; set; } = new();
    public bool Passives { get; set; }
}

public readonly record struct GearPoolEntry(string Token, int Weight, int Min, int Max);

public sealed class GearItem
{
    public string Slot { get; set; } = "";
    public int Level { get; set; }
    /// <summary>craft, ludra, drop or other.</summary>
    public string Kind { get; set; } = "other";
    public string Race { get; set; } = "all";
    public int Lines { get; set; }
    public int Skills { get; set; }
    public int SkillProb { get; set; }
    public int Mana { get; set; }
    public int God { get; set; }
    public GearPoolEntry[] Pool { get; set; } = Array.Empty<GearPoolEntry>();
    public int TotalWeight => Pool.Sum(p => p.Weight);
}

public sealed record GearChainStep(int Id, int Level, bool Shiny, int[] Ids);

public sealed class GearCraftInfo
{
    public string Category { get; set; } = "";
    public int FirstMastery { get; set; }
}

/// <summary>
/// The data of the gear calculator (assets/aion2/gear/gear_calc.json, built by Tools/aion2-dat/build_gear_calc.py): the soul binding pools of the equipment with
/// the chance of every line (weight / 100000), what the community guide wants on every slot, the class passives, the best item per race, class and slot and the
/// craft chains. The names always come from the client; only the order of the wishes is the guide's.
/// </summary>
public sealed class GearCalcData
{
    public string GuideDate { get; private set; } = "";
    public Dictionary<string, GearStatDef> Stats { get; private set; } = new();
    public List<GearSlotDef> Slots { get; private set; } = new();
    public Dictionary<string, GearClassDef> Classes { get; private set; } = new();
    public Dictionary<string, GearPrio> Prios { get; private set; } = new();
    public Dictionary<int, GearItem> Items { get; private set; } = new();
    public Dictionary<string, Dictionary<string, Dictionary<string, int>>> Best { get; private set; } = new();
    public Dictionary<string, Dictionary<string, List<GearChainStep>>> Chains { get; private set; } = new();
    public Dictionary<string, GearCraftInfo> Craft { get; private set; } = new();
    /// <summary>The stream's stat id to the token.</summary>
    public Dictionary<int, string> Ids { get; private set; } = new();

    private static GearCalcData? _data;

    public static GearCalcData? Load()
    {
        if (_data is not null)
        {
            return _data;
        }

        try
        {
            string path = AssetStore.Path("aion2", "gear", "gear_calc.json");
            if (!File.Exists(path))
            {
                return null;
            }

            _data = Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }

        return _data;
    }

    /// <summary>Reads the file's text (public for the self check).</summary>
    public static GearCalcData Parse(string json)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        var data = new GearCalcData();
        if (root.TryGetProperty("meta", out JsonElement meta) && meta.TryGetProperty("guideDate", out JsonElement date))
        {
            data.GuideDate = date.GetString() ?? "";
        }

        data.Stats = Get<Dictionary<string, GearStatDef>>(root, "stats", options) ?? new();
        foreach (GearStatDef stat in data.Stats.Values)
        {
            stat.Names ??= new Dictionary<string, string>(); // the pseudo stats of the guide (skill levels of the rings) have no names
        }

        data.Slots = Get<List<GearSlotDef>>(root, "slots", options) ?? new();
        data.Classes = Get<Dictionary<string, GearClassDef>>(root, "classes", options) ?? new();
        data.Prios = Get<Dictionary<string, GearPrio>>(root, "prios", options) ?? new();
        data.Best = Get<Dictionary<string, Dictionary<string, Dictionary<string, int>>>>(root, "best", options) ?? new();

        if (root.TryGetProperty("ids", out JsonElement ids))
        {
            foreach (JsonProperty p in ids.EnumerateObject())
            {
                if (int.TryParse(p.Name, out int id) && p.Value.GetString() is { } token)
                {
                    data.Ids[id] = token;
                }
            }
        }

        if (root.TryGetProperty("items", out JsonElement items))
        {
            foreach (JsonProperty p in items.EnumerateObject())
            {
                if (!int.TryParse(p.Name, out int id))
                {
                    continue;
                }

                JsonElement e = p.Value;
                var item = new GearItem
                {
                    Slot = Str(e, "slot"),
                    Level = Int(e, "level"),
                    Kind = Str(e, "kind", "other"),
                    Race = Str(e, "race", "all"),
                    Lines = Int(e, "lines"),
                    Skills = Int(e, "skills"),
                    SkillProb = Int(e, "skillProb"),
                    Mana = Int(e, "mana"),
                    God = Int(e, "god"),
                };
                if (e.TryGetProperty("pool", out JsonElement pool))
                {
                    item.Pool = pool.EnumerateArray()
                        .Select(r => new GearPoolEntry(r[0].GetString() ?? "", r[1].GetInt32(), r[2].GetInt32(), r[3].GetInt32()))
                        .ToArray();
                }

                data.Items[id] = item;
            }
        }

        if (root.TryGetProperty("chains", out JsonElement chains))
        {
            foreach (JsonProperty race in chains.EnumerateObject())
            {
                if (race.Name == "comboMastery")
                {
                    continue; // the masteries of the combo steps: not shown
                }

                if (race.Name == "craft")
                {
                    foreach (JsonProperty slot in race.Value.EnumerateObject())
                    {
                        data.Craft[slot.Name] = new GearCraftInfo { Category = Str(slot.Value, "category"), FirstMastery = Int(slot.Value, "firstMastery") };
                    }

                    continue;
                }

                var bySlot = new Dictionary<string, List<GearChainStep>>();
                foreach (JsonProperty slot in race.Value.EnumerateObject())
                {
                    bySlot[slot.Name] = slot.Value.EnumerateArray()
                        .Select(s => new GearChainStep(Int(s, "id"), Int(s, "level"), s.TryGetProperty("shiny", out JsonElement sh) && sh.ValueKind == JsonValueKind.True,
                            s.TryGetProperty("ids", out JsonElement all) ? all.EnumerateArray().Select(x => x.GetInt32()).ToArray() : new[] { Int(s, "id") }))
                        .ToList();
                }

                data.Chains[race.Name] = bySlot;
            }
        }

        return data;
    }

    private static T? Get<T>(JsonElement root, string name, JsonSerializerOptions options) =>
        root.TryGetProperty(name, out JsonElement e) ? e.Deserialize<T>(options) : default;

    private static string Str(JsonElement e, string name, string fallback = "") =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? fallback : fallback;

    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

    /// <summary>The word that tells a main attribute from the stat of the same name ("Precision" is both); the page sets it from its texts.</summary>
    public static string AttributeSuffix { get; set; } = "attribute";

    private static readonly HashSet<string> Attributes = new() { "STR", "AGI", "DEX", "CON", "INT", "WIS" };

    /// <summary>The stat's name in a language, falling back to English and the token; a main attribute that shares its name with another stat gets the suffix.</summary>
    public string StatName(string token, string language)
    {
        string name = Stats.TryGetValue(token, out GearStatDef? s) ? s.Names.GetValueOrDefault(language) ?? s.Names.GetValueOrDefault("en") ?? token : token;
        if (Attributes.Contains(token) && Stats.Any(kv => kv.Key != token && !Attributes.Contains(kv.Key) && kv.Value.Names.GetValueOrDefault(language) == name))
        {
            return name + " (" + AttributeSuffix + ")";
        }

        return name;
    }
}

public enum GearLineKind { Stat, Skill, Unknown }

/// <summary>One soul binding line of the player's piece, rated against the guide.</summary>
public sealed record GearLine(GearLineKind Kind, string Token, int StatId, long Raw, string Label, string Value, bool InGuide, string Role, double? Quality, bool Wisdom);

/// <summary>What the calculator says about one slot: the notes of the piece and its lines.</summary>
public sealed record GearRating(string ItemTier, string RollTier, IReadOnlyList<GearLine> Lines, int InGuide, int Total, double AverageQuality, bool WisdomUsed, bool WisdomFree);

public static class GearScoring
{
    public static readonly string[] Tiers = { "S+", "S", "A", "B", "C", "D", "E", "F" };

    /// <summary>The note of an item by where it comes from: crafted 102 is S+; Ludra's items of 102, drops of 86 and crafted pieces of 86-101 are S; below by level.</summary>
    public static string ItemTier(string kind, int level)
    {
        if (kind == "craft" && level >= 102)
        {
            return "S+";
        }

        if (kind == "ludra" || level >= 86)
        {
            return "S";
        }

        return level >= 70 ? "A" : level >= 54 ? "B" : level >= 45 ? "C" : "D";
    }

    /// <summary>The note of the rolls: all lines in the guide with an average quality of 90 % and the wisdom line used is S+; S needs 80 %; the rest by the share of lines the guide wants.</summary>
    public static string RollTier(int inGuide, int total, double averageQuality, bool wisdomUsed)
    {
        if (total <= 0)
        {
            return "F";
        }

        double share = (double)inGuide / total;
        if (share >= 1)
        {
            return averageQuality >= 90 && wisdomUsed ? "S+" : averageQuality >= 80 ? "S" : "A";
        }

        return share >= 0.75 ? "B" : share >= 0.5 ? "C" : share >= 0.25 ? "D" : share > 0 ? "E" : "F";
    }

    /// <summary>The raw value of a stat as the game shows it (percent stats come in hundredths).</summary>
    public static string FormatValue(GearStatDef? def, long raw, bool range = false)
    {
        if (def is { Percent: true })
        {
            double v = raw / (double)Math.Max(1, def.Scale);
            return v.ToString(range ? "0.##" : "0.#", System.Globalization.CultureInfo.CurrentCulture) + " %";
        }

        return raw.ToString(System.Globalization.CultureInfo.CurrentCulture);
    }

    /// <summary>Rates the soul binding lines of a piece on a slot against the guide; null when the data does not know the slot.</summary>
    public static GearRating? Rate(GearCalcData data, string slotKey, string classKey, int itemId, IReadOnlyList<Aion2RolledStat>? stats, IReadOnlyList<Aion2SkillBonus>? skills, string language)
    {
        data.Items.TryGetValue(itemId, out GearItem? item);
        data.Prios.TryGetValue(slotKey, out GearPrio? prio);
        data.Classes.TryGetValue(classKey, out GearClassDef? cls);
        Aion2ItemInfo? info = Aion2ItemCatalog.Find(itemId);
        int level = item?.Level ?? info?.ItemLevel ?? 0;
        string itemTier = ItemTier(item?.Kind ?? "other", level);

        var lines = new List<GearLine>();
        var wanted = new List<string[]>();
        if (prio is not null)
        {
            if (prio.Must.Length > 0)
            {
                wanted.Add(prio.Must);
            }

            wanted.AddRange(prio.List);
        }

        string RoleOf(string token)
        {
            if (prio is null)
            {
                return "";
            }

            if (prio.Must.Contains(token))
            {
                return "must";
            }

            int i = prio.List.FindIndex(group => group.Contains(token));
            return i < 0 ? "" : "p" + (i + 2);
        }

        foreach (Aion2RolledStat s in stats ?? Array.Empty<Aion2RolledStat>())
        {
            if (!data.Ids.TryGetValue(s.StatId, out string? token))
            {
                lines.Add(new GearLine(GearLineKind.Unknown, "", s.StatId, s.Value, "Stat " + s.StatId, s.Value.ToString(), false, "", null, false));
                continue;
            }

            data.Stats.TryGetValue(token, out GearStatDef? def);
            double? quality = null;
            GearPoolEntry entry = item?.Pool.FirstOrDefault(p => p.Token == token) ?? default;
            if (entry.Token is not null && entry.Max > entry.Min)
            {
                quality = Math.Clamp((s.Value - entry.Min) / (double)(entry.Max - entry.Min), 0, 1) * 100;
            }

            string role = RoleOf(token);
            lines.Add(new GearLine(GearLineKind.Stat, token, s.StatId, s.Value, data.StatName(token, language), FormatValue(def, s.Value), role.Length > 0, role, quality, false));
        }

        foreach (Aion2SkillBonus b in skills ?? Array.Empty<Aion2SkillBonus>())
        {
            int rank = cls is null ? -1 : Array.IndexOf(cls.Best, b.SkillId);
            bool skillLevels = prio is not null && (prio.Must.Concat(prio.List.SelectMany(g => g)).Any(t => t.StartsWith("SkillsLevel", StringComparison.Ordinal)));
            bool inGuide = (prio is { Passives: true } && rank >= 0) || skillLevels;
            string role = inGuide ? (rank >= 0 ? "pass" + (rank + 1) : "skill") : "";
            lines.Add(new GearLine(GearLineKind.Skill, "", b.SkillId, b.Level, Aion2SkillNames.Display(Aion2SkillNames.NameOf(b.SkillId)), "+" + b.Level, inGuide, role, null, false));
        }

        int total = lines.Count;
        int baseLines = item?.Lines ?? 0;
        bool wisdomUsed = baseLines > 0 && total > baseLines;
        int inGuideCount = lines.Count(l => l.InGuide);
        double[] qualities = lines.Where(l => l.Quality is not null).Select(l => l.Quality!.Value).ToArray();
        double average = qualities.Length > 0 ? qualities.Average() : 0;
        bool free = baseLines > 0 && !wisdomUsed && (item?.Kind is "craft" or "drop" or "ludra" or "other");
        return new GearRating(itemTier, RollTier(inGuideCount, total, average, wisdomUsed), lines, inGuideCount, total, average, wisdomUsed, free);
    }
}
