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
    /// <summary>The skills a new line can bring, each with its weight: passives on armour and jewellery, actives on weapons and rings.</summary>
    public List<int[]> Passives { get; set; } = new();
    public List<int[]> Actives { get; set; } = new();
    /// <summary>The guide's two best passives, and the skills it wants on a level (16 or 20), which is what it wants on a ring.</summary>
    public int[] Best { get; set; } = Array.Empty<int>();
    public Dictionary<int, int[]> Rings { get; set; } = new();
}

/// <summary>What the community guide wants on a slot: the required stats (priority 1, all of them), then the wished stats in order, then the class's best passives.</summary>
public sealed class GearPrio
{
    public string[] Must { get; set; } = Array.Empty<string>();
    public List<string[]> List { get; set; } = new();
    public bool Passives { get; set; }
}

/// <summary>A guide a player can choose: who made it, where it is and from when, and what it wants per class and slot. The community guide and our own PvP list have no lists here, they are <see cref="GearCalcData.Prios"/> and <see cref="GearCalcData.PriosPvp"/>.</summary>
public sealed class GearGuide
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public string Date { get; set; } = "";
    public bool Pvp { get; set; }
    /// <summary>How many players of each class it was counted on, where it was.</summary>
    public Dictionary<string, int> Players { get; set; } = new();
    public Dictionary<string, Dictionary<string, GearPrio>> Prios { get; set; } = new();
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

    /// <summary>The skills a class can get on this piece, as entries of the pool.</summary>
    public GearPoolEntry[] SkillPool(GearClassDef cls) => Skills == 0 ? Array.Empty<GearPoolEntry>()
        : (Slot is "ring" or "weapon" or "offhand" ? cls.Actives : cls.Passives).Select(s => new GearPoolEntry(GearWeights.SkillKey(s[0]), s[1], 1, 1)).ToArray();

    /// <summary>How often one try of Sync (one Sync Stone) brings a line that is wanted, in percent. A part of the new lines are skills (<see cref="SkillProb"/>, of 10,000), and a stat the piece has
    /// does not come again. Checked on 190 tries in the recordings of December 2026: 34 skills, the stats spread like the weights, never the line that was replaced. That a skill does not come
    /// again either is assumed.</summary>
    public double SyncChance(GearClassDef cls, IReadOnlyCollection<string> have, Func<string, bool> wanted)
    {
        double Share(IEnumerable<GearPoolEntry> pool)
        {
            List<GearPoolEntry> open = pool.Where(p => !have.Contains(p.Token)).ToList();
            return open.Count == 0 ? 0 : (double)open.Where(p => wanted(p.Token)).Sum(p => p.Weight) / open.Sum(p => p.Weight);
        }

        double skills = SkillProb / 100.0;
        return (100 - skills) * Share(Pool) + skills * Share(SkillPool(cls));
    }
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

    /// <summary>The date of the list for fights against players (our own, see build_gear_calc.py).</summary>
    public string PvpDate { get; private set; } = "";
    /// <summary>Gold pieces whose lines are fixed (the spirit-forged weapons, the bracelets of the ascension): they cannot be rolled and a succession does not take them along.</summary>
    public HashSet<int> Fixed { get; private set; } = new();

    /// <summary>The lines of the piece can be swapped and go along to a better one by succession: every gold piece with rolled lines, whatever its level. Blue pieces have no succession in the game.</summary>
    public bool Carries(int itemId) => Items.TryGetValue(itemId, out GearItem? item) && item.Lines > 0 && Aion2ItemNames.GradeOf(itemId) >= GoldGrade;

    /// <summary>The piece is known to end with itself: blue or lower, or gold with fixed lines.</summary>
    public bool DeadEnd(int itemId) => Fixed.Contains(itemId) || Aion2ItemNames.GradeOf(itemId) is > 0 and < GoldGrade;

    private const int GoldGrade = 4;

    /// <summary>The guide's note: how much of a stat is enough for Ludra (accuracy, critical hit).</summary>
    public Dictionary<string, int> Caps { get; private set; } = new();

    /// <summary>The limits a stat works on: its own, and for the attribute precision those of accuracy and critical hit, the only two stats it raises.</summary>
    public string[] CapsOf(string token) => token == "AGI" ? Caps.Keys.ToArray() : Caps.ContainsKey(token) ? new[] { token } : Array.Empty<string>();

    /// <summary>Whether a character has as much of a stat as the guide calls enough. <paramref name="own"/>: what the character has of a stat, null when it is not known.</summary>
    public bool AtCap(string token, Func<string, double?> own) => CapsOf(token) is { Length: > 0 } caps && caps.All(t => own(t) >= Caps[t]);
    private const string Attack = "WeaponFixingDamage";

    /// <summary>The skills the guide wants on a level, by their key: the level the character has and the one that is wanted. Empty while the levels are not known.</summary>
    public IReadOnlyDictionary<string, (int Level, int Goal)> SkillLevels { get; private set; } = new Dictionary<string, (int, int)>();

    /// <summary>A skill that is on its level needs no further line; one that is there already stays wanted, as the level needs it.</summary>
    // shortcut: two rings with the same skill both count, also when one of them alone would do; add up the lines when that comes up
    public bool SkillDone(string key) => SkillLevels.TryGetValue(key, out var s) && s.Level >= s.Goal;

    /// <summary>The place of a wish in the guide's order on a slot: 1 for the Must, from 2 its Prio, 0 when it is not wanted.</summary>
    public int PlaceOf(string slot, string key) => Prios.TryGetValue(slot, out GearPrio? prio) ? prio.List.Prepend(prio.Must).ToList().FindIndex(g => g.Contains(key)) + 1 : 0;

    /// <summary>The level all required skills of a slot have reached, 0 while one is missing, not known, or none is required.</summary>
    public int SkillsReached(string slot) => Prios.TryGetValue(slot, out GearPrio? prio) && prio.Must.Where(GearWeights.IsSkill).ToList() is { Count: > 0 } must && must.All(SkillDone)
        ? must.Min(k => SkillLevels[k].Goal) : 0;

    /// <summary>The same data for a character: "skills on level 20" becomes the skills of its class and the best passives stand behind the stats of the armour. A stat that has reached its limit is
    /// worth less than attack and those passives, so it moves to the end. Below the limit, and on slots where attack is not wanted or comes first anyway, the order stays.
    /// <paramref name="pvp"/>: the wishes for fights against players; the limits do not count there, they are Ludra's. <paramref name="guide"/>: the key of the chosen guide.</summary>
    public GearCalcData For(string classKey, Func<string, double?>? own = null, Func<int, int?>? skillLevel = null, bool pvp = false, string guide = "")
    {
        if (GuideOf(pvp, guide)?.Prios.GetValueOrDefault(classKey) is { } wishes)
        {
            var chosen = (GearCalcData)MemberwiseClone();
            (chosen.Prios, chosen.PriosPvp, chosen.Guides, chosen.Caps) = (wishes, new(), new(), pvp ? new() : Caps);
            return chosen.For(classKey, own, skillLevel);
        }

        if (pvp && PriosPvp.Count > 0)
        {
            var players = (GearCalcData)MemberwiseClone();
            (players.Prios, players.PriosPvp, players.Guides, players.Caps) = (PriosPvp, new(), new(), new());
            return players.For(classKey, own, skillLevel);
        }

        GearClassDef cls = Classes.GetValueOrDefault(classKey) ?? new GearClassDef();
        HashSet<string> full = own is null ? new() : Caps.Keys.Append("AGI").Where(t => AtCap(t, own)).ToHashSet();
        string[] Skills(string[] group) => group.SelectMany(t => t.StartsWith("SkillsLevel", StringComparison.Ordinal)
            ? cls.Rings.GetValueOrDefault(int.Parse(t["SkillsLevel".Length..])) is { } ids ? ids.Select(GearWeights.SkillKey) : Array.Empty<string>() : new[] { t }).ToArray();

        var data = (GearCalcData)MemberwiseClone();
        data.Guides = new(); // the choice is made: asked again, the data stays with it
        data.SkillLevels = cls.Rings.SelectMany(r => r.Value.Select(id => (Id: id, Level: skillLevel?.Invoke(id), Goal: r.Key))).Where(s => s.Level is not null)
            .ToDictionary(s => GearWeights.SkillKey(s.Id), s => (s.Level!.Value, s.Goal));
        data.Prios = Prios.ToDictionary(p => p.Key, p =>
        {
            List<string[]> list = p.Value.List.Select(Skills).Concat(p.Value.Passives ? cls.Best.Select(id => new[] { GearWeights.SkillKey(id) }) : Array.Empty<string[]>()).ToList();
            int attack = list.FindIndex(g => g.Contains(Attack));
            if (attack > 0)
            {
                List<string[]> before = list.Take(attack).ToList();
                list = before.Select(g => g.Where(t => !full.Contains(t)).ToArray()).Concat(list.Skip(attack)).Concat(before.Select(g => g.Where(full.Contains).ToArray())).ToList();
            }

            return new GearPrio { Must = Skills(p.Value.Must), List = list.Where(g => g.Length > 0).ToList() };
        });
        return data;
    }

    /// <summary>What a reset of all lines costs by the item's grade: Kinah and books.</summary>
    public Dictionary<int, int[]> ResetCost { get; private set; } = new();
    public Dictionary<string, GearStatDef> Stats { get; private set; } = new();
    public List<GearSlotDef> Slots { get; private set; } = new();
    public Dictionary<string, GearClassDef> Classes { get; private set; } = new();
    public Dictionary<string, GearPrio> Prios { get; private set; } = new();

    /// <summary>The same for fights against players; empty in a data file from before 2026-12-30.</summary>
    public Dictionary<string, GearPrio> PriosPvp { get; private set; } = new();

    /// <summary>The guides to choose from, those for PvE and those for PvP; the first of each is the one that counts until the player chooses.</summary>
    public List<GearGuide> Guides { get; private set; } = new();

    /// <summary>The chosen guide, or the first one when there is no such guide (any more).</summary>
    public GearGuide? GuideOf(bool pvp, string key) => Guides.FirstOrDefault(g => g.Pvp == pvp && g.Key == key) ?? Guides.FirstOrDefault(g => g.Pvp == pvp);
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
        if (root.TryGetProperty("meta", out JsonElement meta))
        {
            data.GuideDate = Str(meta, "guideDate");
            data.PvpDate = Str(meta, "pvpDate");
            data.Caps = Get<Dictionary<string, int>>(meta, "caps", options) ?? new();
        }

        data.Fixed = Get<HashSet<int>>(root, "fixed", options) ?? new();
        data.ResetCost = Get<Dictionary<int, int[]>>(root, "reset", options) ?? new();
        data.Stats = Get<Dictionary<string, GearStatDef>>(root, "stats", options) ?? new();
        foreach (GearStatDef stat in data.Stats.Values)
        {
            stat.Names ??= new Dictionary<string, string>(); // the pseudo stats of the guide (skill levels of the rings) have no names
        }

        data.Slots = Get<List<GearSlotDef>>(root, "slots", options) ?? new();
        data.Classes = Get<Dictionary<string, GearClassDef>>(root, "classes", options) ?? new();
        data.Prios = Get<Dictionary<string, GearPrio>>(root, "prios", options) ?? new();
        data.PriosPvp = Get<Dictionary<string, GearPrio>>(root, "priosPvp", options) ?? new();
        data.Guides = Get<List<GearGuide>>(root, "guides", options) ?? new();
        // behind what the best of the PvE rankings wear, which is per class (2026-12-31)
        data.Guides.Insert(data.Guides.FindIndex(g => g.Key == "top") + 1, new GearGuide { Key = "wakayashi", Name = "Wakayashi", Url = "https://wakayashi.gg/aion2", Date = data.GuideDate });
        data.Guides.Add(new GearGuide { Key = "own", Date = data.PvpDate, Pvp = true }); // behind what the best of the Abyss ranking wear, which is per class (2026-12-31)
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
        if (GearWeights.IsSkill(token))
        {
            return Aion2SkillNames.Display(Aion2SkillNames.NameOf(int.Parse(token)));
        }

        string name = Stats.TryGetValue(token, out GearStatDef? s) ? s.Names.GetValueOrDefault(language) ?? s.Names.GetValueOrDefault("en") ?? token : token;
        if (Attributes.Contains(token) && Stats.Any(kv => kv.Key != token && !Attributes.Contains(kv.Key) && kv.Value.Names.GetValueOrDefault(language) == name))
        {
            return name + " (" + AttributeSuffix + ")";
        }

        return name;
    }

    /// <summary>The name of a stat by the number the stream has for it. The species table knows some that never come as a line.</summary>
    public string NameOf(int statId, string language) => Ids.TryGetValue(statId, out string? token) ? StatName(token, language) : Aion2Artwork.SpeciesStat(statId, language).Name;
}

public enum GearLineKind { Stat, Skill, Unknown }

/// <summary>One soul binding line of the player's piece, rated against the guide. <paramref name="Wisdom"/>: the extra line of the Philosopher's Stone (it stays when the others are rolled again).</summary>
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
    public static string FormatValue(GearStatDef? def, long raw)
    {
        if (def is { Percent: true })
        {
            return (raw / (double)Math.Max(1, def.Scale)).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture) + " %";
        }

        return raw.ToString(System.Globalization.CultureInfo.CurrentCulture);
    }

    /// <summary>Rates the soul binding lines of a piece on a slot against the guide; null when the data does not know the slot.</summary>
    public static GearRating? Rate(GearCalcData data, string slotKey, string classKey, int itemId, IReadOnlyList<Aion2RolledStat>? stats, IReadOnlyList<Aion2SkillBonus>? skills, string language)
    {
        data.Items.TryGetValue(itemId, out GearItem? item);
        data.Prios.TryGetValue(slotKey, out GearPrio? prio);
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
                bool percent = Aion2Artwork.SpeciesStat(s.StatId, language).Percent;
                lines.Add(new GearLine(GearLineKind.Unknown, "", s.StatId, s.Value, data.NameOf(s.StatId, language), FormatValue(percent ? new GearStatDef { Percent = true, Scale = 100 } : null, s.Value), false, "", null, false));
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

        int stat = lines.Count;
        foreach (Aion2SkillBonus b in skills ?? Array.Empty<Aion2SkillBonus>())
        {
            string role = RoleOf(GearWeights.SkillKey(b.SkillId));
            lines.Add(new GearLine(GearLineKind.Skill, "", b.SkillId, b.Level, Aion2SkillNames.Display(Aion2SkillNames.NameOf(b.SkillId)), "+" + b.Level, role.Length > 0, role, null, b.Extra));
        }

        int total = lines.Count;
        int baseLines = item?.Lines ?? 0;
        bool wisdomUsed = baseLines > 0 && total > baseLines;
        for (int i = stat - 1, extra = wisdomUsed && !lines.Any(l => l.Wisdom) ? total - baseLines : 0; i >= 0 && extra > 0; i--, extra--)
        {
            lines[i] = lines[i] with { Wisdom = true }; // the stream sends the extra line behind the rolled stats (an extra skill says so itself)
        }

        int inGuideCount = lines.Count(l => l.InGuide);
        double[] qualities = lines.Where(l => l.Quality is not null).Select(l => l.Quality!.Value).ToArray();
        double average = qualities.Length > 0 ? qualities.Average() : 0;
        bool free = baseLines > 0 && !wisdomUsed && (item?.Kind is "craft" or "drop" or "ludra" or "other");
        return new GearRating(itemTier, RollTier(inGuideCount, total, average, wisdomUsed), lines, inGuideCount, total, average, wisdomUsed, free);
    }
}

/// <summary>
/// What a line is worth on a slot, 0 to 100. It follows only from the order the guide gives (required, priority 2, 3, …): half of it is the line's place on this slot, the other half the mean of
/// its places over every slot that can have it. So a line wanted nearly everywhere (combat speed) counts more than one that is wanted once. The points of the places are ours, the guide has none.
/// </summary>
public sealed class GearWeights
{
    /// <summary>The points of "required" and of the priorities 2 to 6.</summary>
    public static readonly int[] Points = { 100, 80, 65, 50, 40, 30 };

    private readonly Dictionary<string, List<(string Key, int Points)>> _slots = new();
    private readonly Dictionary<string, double> _overall = new();

    public GearWeights(GearCalcData data, string race, string classKey)
    {
        if (!data.Classes.ContainsKey(classKey) || !data.Best.TryGetValue(race, out var byClass) || !byClass.TryGetValue(classKey, out var best))
        {
            return;
        }

        foreach (string slot in data.Slots.Select(s => s.Key).Where(k => data.Prios.ContainsKey(k) && best.ContainsKey(k)))
        {
            GearPrio prio = data.Prios[slot];
            var wishes = new List<(string Key, int Points)>();
            foreach ((string[] group, int place) in prio.List.Prepend(prio.Must).Select((g, i) => (g, i)))
            {
                foreach (string key in group.Where(k => wishes.All(w => w.Key != k)))
                {
                    wishes.Add((key, Points[Math.Min(place, Points.Length - 1)]));
                }
            }

            _slots[slot] = wishes;
        }

        foreach (string key in _slots.Values.SelectMany(w => w.Select(x => x.Key)).Distinct().ToList())
        {
            _overall[key] = _slots.Where(s => s.Value.Any(w => w.Key == key) || (data.Items.TryGetValue(best[s.Key], out GearItem? item) && item.Pool.Any(p => p.Token == key)))
                .Average(s => PlaceOf(s.Key, key));
        }
    }

    /// <summary>The worth of every wanted line over all slots, the most important first.</summary>
    public IEnumerable<(string Key, double Worth)> Overall => _overall.Select(o => (o.Key, Worth: o.Value)).OrderByDescending(o => o.Worth);

    /// <summary>The slots of the guide that want a line.</summary>
    public IEnumerable<string> SlotsWanting(string key) => _slots.Where(s => s.Value.Any(w => w.Key == key)).Select(s => s.Key);

    /// <summary>The key of a line: its stat's token, or the number of its skill.</summary>
    public static string KeyOf(GearLine line) => line.Kind == GearLineKind.Skill ? SkillKey(line.StatId) : line.Token;

    public static string SkillKey(int skillId) => skillId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static bool IsSkill(string key) => key.Length > 0 && char.IsDigit(key[0]);

    private double PlaceOf(string slot, string key) => _slots.GetValueOrDefault(slot)?.FirstOrDefault(w => w.Key == key).Points ?? 0;

    public double Of(string slot, string key) => (PlaceOf(slot, key) + _overall.GetValueOrDefault(key)) / 2;

    /// <summary>What a rolled line is worth: its importance, half of it for the line itself, the other half by the quality of the roll.</summary>
    public double Of(string slot, GearLine line) => Of(slot, KeyOf(line)) * (line.Quality is { } quality ? 0.5 + quality / 200 : 1);

    /// <summary>What the guide wants on a slot, the most important first.</summary>
    public IReadOnlyList<(string Key, double Worth)> Goals(string slot) =>
        (_slots.GetValueOrDefault(slot) ?? new()).Select(w => (w.Key, Worth: Of(slot, w.Key))).OrderByDescending(g => g.Worth).ToList();

    /// <summary>The same in the guide's own order: by its Must and Prio, within one of them the more important first.</summary>
    public IEnumerable<string> InOrder(string slot) => Goals(slot).OrderByDescending(g => PlaceOf(slot, g.Key)).Select(g => g.Key);
}

/// <summary>What a character has above the limits: the plan gives a line away only while every limit that is reached stays reached.</summary>
public sealed class GearReserve
{
    /// <summary>One point of the attribute precision is 0.1 % accuracy and 0.1 % critical hit (the multipliers of the stat window, in hundredths of a percent).</summary>
    private static readonly int[] PrecisionRaises = { 427, 429 };

    private readonly GearCalcData _data;
    private readonly Func<string, IReadOnlyDictionary<int, int>, double?> _total;
    private readonly string[] _reached;
    private Dictionary<int, int> _stats;

    /// <param name="total">The value of a stat in the game's stat window, from the character's raw stats.</param>
    public GearReserve(GearCalcData data, IReadOnlyDictionary<int, int> stats, Func<string, IReadOnlyDictionary<int, int>, double?> total)
    {
        (_data, _total, _stats) = (data, total, stats.ToDictionary(s => s.Key, s => s.Value));
        _reached = data.Caps.Keys.Where(t => total(t, _stats) >= data.Caps[t]).ToArray();
    }

    public bool Spares(GearLine line) => _data.CapsOf(line.Token).Length == 0 || Without(line) is var left && _reached.All(t => _total(t, left) >= _data.Caps[t]);

    public void Take(GearLine line) => _stats = Without(line);

    /// <summary>The same reserve for another try of the plan.</summary>
    public GearReserve Copy() => (GearReserve)MemberwiseClone();

    private Dictionary<int, int> Without(GearLine line)
    {
        var left = new Dictionary<int, int>(_stats);
        void Less(int id, long value) => left[id] = left.GetValueOrDefault(id) - (int)value;
        Less(line.StatId, line.Raw);
        foreach (int id in line.Token == "AGI" ? PrecisionRaises : Array.Empty<int>())
        {
            Less(id, line.Raw * 10);
        }

        return left;
    }
}

/// <summary>A worn piece as the plan sees it: how much of the guide's goal (as many of the most important lines as the piece has room for, all perfectly rolled) its lines reach, now and after the changes.</summary>
public sealed class GearPlanPiece
{
    public required string Slot { get; init; }
    public required int Index { get; init; }
    public required int ItemId { get; init; }
    public required GearItem Item { get; init; }
    public required GearRating Rating { get; init; }
    public double Now { get; internal set; }
    public double Then { get; internal set; }
    internal double[] Worths { get; init; } = Array.Empty<double>();
    /// <summary>The key of every line, empty for the extra line (its stat can come among the rolled ones as well).</summary>
    internal string[] Stats { get; init; } = Array.Empty<string>();
    /// <summary>The keys of the lines the guide wants on it.</summary>
    internal IReadOnlySet<string> Wanted { get; init; } = new HashSet<string>();
    internal double Goal { get; init; }

    internal double Reached(double[] worths) => Math.Min(100, worths.OrderByDescending(w => w).Take(Item.Lines).Sum() / Goal * 100);
}

/// <summary>One change: the weakest line of a piece against the most important one it lacks. From and To are what the piece reaches in the order of the list. Chance is what one try of Sync has
/// for this line, AnyChance for any line of the guide that is worth more than the one that goes (percent).</summary>
public sealed record GearPlanStep(GearPlanPiece Piece, GearLine Line, GearPoolEntry Target, double Worth, double Chance, double AnyChance, double From, double To)
{
    /// <summary>The Sync Stones it takes on average, one per try.</summary>
    public double Stones => 100 / Chance;

    public double AnyStones => 100 / AnyChance;
}

/// <summary>What to change first: every worn piece against the guide's goal, and the changes of single lines in the order of what they gain.</summary>
public sealed class GearPlan
{
    /// <summary>A new line counts as rolled in the middle of its range; a skill always comes with one level.</summary>
    internal static double Expected(string key) => GearWeights.IsSkill(key) ? 1 : 0.75;

    /// <summary>A change that gains less of a piece's goal than this (percent) is not worth its material.</summary>
    public const double LeastGain = 5;

    public required GearCalcData Data { get; init; }
    public required GearWeights Weights { get; init; }
    public required IReadOnlyList<GearPlanPiece> Pieces { get; init; }
    public required IReadOnlyList<GearPlanStep> Steps { get; init; }

    /// <summary>Skills a piece needs no line of, by the piece's index: their level cannot be reached with the worn pieces, or others bring it already.</summary>
    private IReadOnlySet<(int Index, string Key)> Spared { get; init; } = new HashSet<(int, string)>();

    /// <summary>The mean of all pieces, now and after every step.</summary>
    public double Now => Pieces.Count == 0 ? 0 : Pieces.Average(p => p.Now);

    public double Then => Pieces.Count == 0 ? 0 : Pieces.Average(p => p.Then);

    /// <summary>The plan for the worn pieces. A skill gets only as many lines as its level needs, and one that is not required (Prio 2) none at all when the lines cannot bring it to its level.</summary>
    public static GearPlan Make(GearCalcData data, string race, string classKey, IEnumerable<(string Slot, int Index, int ItemId, GearRating? Rating)> worn, GearReserve? reserve = null)
    {
        var pieces = worn.ToList();
        var spared = new HashSet<(int Index, string Key)>();
        while (true)
        {
            GearPlan plan = Try(data, race, classKey, pieces, reserve?.Copy(), spared);
            int before = spared.Count;
            var open = data.SkillLevels.Where(s => s.Value.Level < s.Value.Goal)
                .Select(s => (s.Key, Need: s.Value.Goal - s.Value.Level, On: plan.Steps.Where(x => x.Target.Token == s.Key).Select(x => x.Piece.Index).ToList())).ToList();
            foreach ((string key, int need, List<int> on) in open.Where(o => o.On.Count >= o.Need))
            {
                Spare(key, on.Take(need));
            }

            // one at a time: without it the lines may be enough for the next one
            if (spared.Count == before && open.Where(o => o.On.Count < o.Need && !data.Prios.Values.Any(p => p.Must.Contains(o.Key)) && !pieces.All(p => spared.Contains((p.Index, o.Key))))
                .OrderByDescending(o => o.Need - o.On.Count).FirstOrDefault() is { Key: { } far })
            {
                Spare(far, Array.Empty<int>());
            }

            if (spared.Count == before)
            {
                return plan;
            }
        }

        void Spare(string key, IEnumerable<int> but) => spared.UnionWith(pieces.Select(p => p.Index).Except(but).Select(i => (i, key)));
    }

    private static GearPlan Try(GearCalcData data, string race, string classKey, IEnumerable<(string Slot, int Index, int ItemId, GearRating? Rating)> worn, GearReserve? reserve, IReadOnlySet<(int Index, string Key)> spared)
    {
        var weights = new GearWeights(data, race, classKey);
        GearClassDef cls = data.Classes.GetValueOrDefault(classKey) ?? new GearClassDef();
        var pieces = new List<GearPlanPiece>();
        var open = new List<(GearPlanPiece Piece, List<int> Lines, Queue<(double Worth, GearPoolEntry Entry)> Missing)>();
        foreach ((string slot, int index, int itemId, GearRating? rating) in worn)
        {
            if (rating is not { Total: > 0 } || !data.Items.TryGetValue(itemId, out GearItem? item) || !data.Carries(itemId) || IsQuestBracelet(slot, item))
            {
                continue;
            }

            HashSet<string> have = rating.Lines.Select(GearWeights.KeyOf).ToHashSet();
            List<(string Key, double Worth)> goals = weights.Goals(slot).Where(g => have.Contains(g.Key) || (!data.SkillDone(g.Key) && !spared.Contains((index, g.Key)))).ToList();
            double goal = goals.Take(item.Lines).Sum(g => g.Worth);
            if (goal <= 0)
            {
                continue;
            }

            var piece = new GearPlanPiece { Slot = slot, Index = index, ItemId = itemId, Item = item, Rating = rating, Goal = goal, Wanted = goals.Select(g => g.Key).ToHashSet(), Worths = rating.Lines.Select(l => weights.Of(slot, l)).ToArray(), Stats = rating.Lines.Select(l => l.Wisdom ? "" : GearWeights.KeyOf(l)).ToArray() };
            piece.Now = piece.Then = piece.Reached(piece.Worths);
            pieces.Add(piece);
            GearPoolEntry[] pool = item.Pool.Concat(item.SkillPool(cls)).ToArray();
            open.Add((piece, Enumerable.Range(0, rating.Total).Where(i => !rating.Lines[i].Wisdom).OrderBy(i => piece.Worths[i]).ToList(),
                new(goals.Where(g => !have.Contains(g.Key)).Select(g => (g.Worth, Entry: pool.FirstOrDefault(p => p.Token == g.Key))).Where(g => g.Entry.Token is not null))));
        }

        // always the change that gains most: on a piece the least worth line that can go, against the most important one that is missing and that the piece can get;
        // a skill that is not required waits until no piece lacks a required line any more
        var steps = new List<GearPlanStep>();
        while (true)
        {
            (GearPlanPiece Piece, List<int> Lines, Queue<(double Worth, GearPoolEntry Entry)> Missing, int Line, double Gain, bool Must) next = default;
            foreach ((GearPlanPiece piece, List<int> lines, var missing) in open.Where(o => o.Missing.Count > 0))
            {
                int line = lines.FindIndex(i => reserve?.Spares(piece.Rating.Lines[i]) != false);
                if (line < 0)
                {
                    continue;
                }

                double[] worths = piece.Worths.ToArray();
                worths[lines[line]] = missing.Peek().Worth * Expected(missing.Peek().Entry.Token);
                double gain = Math.Round(piece.Reached(worths) - piece.Then, 6);
                string wish = missing.Peek().Entry.Token;
                bool must = data.PlaceOf(piece.Slot, wish) == 1;
                bool Waits(string key, bool required) => GearWeights.IsSkill(key) && !required;
                bool sooner = next.Piece is null || (must && Waits(next.Missing.Peek().Entry.Token, next.Must)) || (gain > next.Gain && !(next.Must && Waits(wish, must)));
                if (gain > LeastGain && sooner) // two that gain the same stay in the order of the slots
                {
                    next = (piece, lines, missing, lines[line], gain, must);
                }
            }

            if (next.Piece is not { } best)
            {
                break;
            }

            (double worth, GearPoolEntry target) = next.Missing.Dequeue();
            next.Lines.Remove(next.Line);
            GearLine old = best.Rating.Lines[next.Line];
            reserve?.Take(old);
            double from = best.Then, was = best.Worths[next.Line];
            double chance = best.Item.SyncChance(cls, best.Stats, key => key == target.Token), any = best.Item.SyncChance(cls, best.Stats, key => best.Wanted.Contains(key) && weights.Of(best.Slot, key) * Expected(key) > was);
            best.Stats[next.Line] = target.Token;
            best.Worths[next.Line] = worth * Expected(target.Token);
            best.Then = best.Reached(best.Worths);
            steps.Add(new GearPlanStep(best, old, target, worth, chance, any, from, best.Then));
        }

        return new GearPlan { Data = data, Weights = weights, Pieces = pieces, Steps = steps, Spared = spared };
    }

    /// <summary>What belongs on a piece, one line for every place it has: the wanted lines it keeps, what the plan brings, and the guide's next wishes while a place is left. A piece that has all of it is finished.</summary>
    public IReadOnlyList<string> Belongs(string slot, int index, int places, IReadOnlyList<GearLine> lines)
    {
        List<GearPlanStep> steps = Steps.Where(s => s.Piece.Index == index).ToList();
        List<GearLine> keeps = lines.Where(l => l.InGuide && steps.All(s => s.Line != l)).ToList();
        List<string> keys = keeps.Select(GearWeights.KeyOf).Concat(steps.Select(s => s.Target.Token)).ToList();
        IEnumerable<string> next = Weights.InOrder(slot).Where(k => !keys.Contains(k) && !Data.SkillDone(k) && !Spared.Contains((index, k)));
        return keys.Concat(next.Take(places + keeps.Count(l => l.Wisdom) - keys.Count)).ToList(); // a wanted extra line has a place of its own
    }

    /// <summary>The bracelets from quests: their lines cannot be rolled again (the guide's note), so they do not count.</summary>
    public static bool IsQuestBracelet(string slot, GearItem item) => slot == "bracelet" && item.Kind == "other";
}
