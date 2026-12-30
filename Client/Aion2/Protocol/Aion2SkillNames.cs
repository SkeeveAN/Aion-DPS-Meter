using System.IO;
using System.Text.Json;
using AionDPS.Update;

namespace AionDPS.Aion2.Protocol;

/// <summary>
/// Aion 2 skill id → English name, from assets/aion2/skills/skill_names.json ({"11010000": "Cleave", …}).
/// Aion 2 skill ids are 8 digits; the last four carry level/specialisation, so a lookup falls back
/// to the base id (id rounded down to a multiple of 10000) before giving up and returning the raw
/// number - a meter that shows "12040130" is more useful than one that shows nothing.
/// </summary>
public static class Aion2SkillNames
{
    private static readonly string FilePath = AssetStore.Path("aion2", "skills", "skill_names.json");
    private static IReadOnlyDictionary<int, string>? _cache;

    public static IReadOnlyDictionary<int, string> Load()
    {
        if (_cache is { } cached)
        {
            return cached;
        }

        var table = new Dictionary<int, string>();
        try
        {
            if (File.Exists(FilePath))
            {
                var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? new();
                foreach ((string key, string name) in raw)
                {
                    if (int.TryParse(key, out int id))
                    {
                        table[id] = name;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // Missing or broken table: names degrade to numbers, the meter keeps working.
        }

        _cache = table;
        return table;
    }

    private static readonly string WatchlistPath = AssetStore.Path("aion2", "skills", "rdps_watchlist.json");
    private static IReadOnlySet<int>? _buffBases;

    /// <summary>The Abyss Outland's own blows, millions on everyone at once and no player's doing (round of 30 December 2026): the System skills 5002001 to 5002003, written on a player, and 5009009, the only skill
    /// of an invisible object of the map, which hit all 167 players of the round for 117 billion in all.</summary>
    public static bool IsOutlandZoneBlow(int skillId) => skillId is (>= 5_002_001 and <= 5_002_003) or 5_009_009;

    /// <summary>True for ids that show up in damage frames but are not damage: consumable uses
    /// (item ids 2,000,000-2,999,999, e.g. "Life Potion" with an amount of 1) and the passive/party
    /// buffs listed in rdps_watchlist.json (e.g. "Experienced Counterstrike" with an amount of 7).
    /// The list's target debuffs are left out: they are cast on the target and hit it, and their
    /// hits are damage. A Cleric's Chain of Torment (21,818 and 4,316) and a Templar's Taunt (3,010)
    /// are exactly what the HP check found missing on four boss captures (2026-10-02/04), each one
    /// at 100.0 % once they are counted (98.8 / 99.5 / 99.5 / 99.6 % before).</summary>
    public static bool IsNonDamageEffect(int skillId)
    {
        if (skillId is >= 2_000_000 and < 3_000_000 || IsOutlandZoneBlow(skillId))
        {
            return true;
        }

        // The arena's own refills at the start of a round and between rounds (full HP and MP, cooldowns reset): nameless "System" skills
        // (1900908, 1900910, 1900911) whose frames look like damage - a player "hit" himself for his whole HP, up to half of what the meter showed
        // for the arena (recording of 2026-10-22, the tables say HpHealRatio / MpHealRatio).
        if (skillId is 1_900_908 or 1_900_910 or 1_900_911)
        {
            return true;
        }

        if (_buffBases is null)
        {
            var set = new HashSet<int>();
            try
            {
                if (File.Exists(WatchlistPath))
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(WatchlistPath));
                    foreach (JsonElement buff in doc.RootElement.GetProperty("buffs").EnumerateArray())
                    {
                        if (buff.TryGetProperty("kind", out JsonElement kind) && kind.GetString() == "target_debuff")
                        {
                            continue;
                        }

                        set.Add(buff.GetProperty("skillId").GetInt32() / 10000 * 10000);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                // No watchlist: only the consumable range is filtered.
            }

            _buffBases = set;
        }

        return _buffBases.Contains(skillId / 10000 * 10000);
    }

    /// <summary>
    /// A "heal" that is no heal: the break-free skill of each class, "Defiance" (German: Schockaufhebung), heals its caster for a few thousand - but now and then the same event
    /// arrives with exactly 100,000 on the caster, a placeholder far above the 3,000 - 9,000 it really gives, which swelled the shield and healing sums. Such an amount is dropped.
    /// Found and measured in StacysView's fork (2026-11-02, two of ten fights; her fix); taken over here.
    /// </summary>
    public static bool IsPlaceholderHeal(int skillId, long amount) => amount == 100_000 && NameOf(skillId) == "Defiance";

    private static readonly string HealFamiliesPath = AssetStore.Path("aion2", "skills", "heal_skill_families.json");
    private static IReadOnlySet<int>? _healBases;

    /// <summary>Whether the skill belongs to a heal family (assets/aion2/skills/heal_skill_families.json,
    /// keyed by base id = id rounded down to a multiple of 10000, like <see cref="NameOf"/>).</summary>
    public static bool IsHealFamily(int skillId)
    {
        if (_healBases is null)
        {
            var set = new HashSet<int>();
            try
            {
                if (File.Exists(HealFamiliesPath))
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(HealFamiliesPath));
                    if (doc.RootElement.TryGetProperty("heal", out JsonElement heal) && heal.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement e in heal.EnumerateArray())
                        {
                            if (e.TryGetInt32(out int id))
                            {
                                set.Add(id);
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                // No table: nothing is classified as a heal, everything stays damage.
            }

            _healBases = set;
        }

        return _healBases.Contains(skillId / 10000 * 10000);
    }

    private static IReadOnlySet<int>? _monsterHeals;

    /// <summary>A monster's skill that only heals (the "monster_heal" list of the same file: every skill of the client's tables whose effects have HpHeal or
    /// HpHealRatio and no damage). It arrives in the shape of a blow.</summary>
    public static bool IsMonsterHeal(int skillId)
    {
        if (_monsterHeals is null)
        {
            var set = new HashSet<int>();
            try
            {
                if (File.Exists(HealFamiliesPath))
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(HealFamiliesPath));
                    if (doc.RootElement.TryGetProperty("monster_heal", out JsonElement heal) && heal.ValueKind == JsonValueKind.Array)
                    {
                        set.UnionWith(heal.EnumerateArray().Where(e => e.TryGetInt32(out _)).Select(e => e.GetInt32()));
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                // No table: the skill counts as a blow, as it did before.
            }

            _monsterHeals = set;
        }

        return _monsterHeals.Contains(skillId);
    }

    private static readonly string[] ClassByPrefix =
    {
        "Gladiator", "Templar", "Assassin", "Ranger", "Sorcerer", "Spiritmaster", "Cleric", "Chanter", "Brawler",
    };

    /// <summary>The class a player skill belongs to: its first two digits (11 = Gladiator ... 19 =
    /// Brawler, the order AionFlex's skills.json lists them in and the captured skills confirm).
    /// Null for ids outside the class ranges (NPC attacks, effects).</summary>
    public static string? ClassOf(int skillId)
    {
        int prefix = skillId / 1000000;
        return skillId >= 10000000 && prefix is >= 11 and <= 19 ? ClassByPrefix[prefix - 11] : null;
    }

    /// <summary>The class by class id (code = 4 * id + 1..4). The Brawler is id 11 (codes 45 to 48): seen on a new character (code 46, 20 December 2026) and in NC's class list; ids 9 and 10 are not used (yet).</summary>
    private static readonly Dictionary<int, string> ClassById = new()
    {
        [1] = "Gladiator", [2] = "Templar", [3] = "Ranger", [4] = "Assassin", [5] = "Spiritmaster", [6] = "Sorcerer", [7] = "Cleric", [8] = "Chanter", [11] = "Brawler",
    };

    /// <summary>
    /// True for a summon's own attack, which only a summoned entity casts: a Spiritmaster spirit's
    /// "Fire Spirit: Leaping Slam" / "Ancient Spirit: Destruction" (the player's own casts are
    /// "Summon: ..." or have no "Spirit:" in their name), a Cleric's Divine Aura, a Sorcerer's
    /// Bittercold Wind.
    /// </summary>
    public static bool IsSummonAttack(int skillId)
    {
        string name = NameOf(skillId);
        return name is "Divine Aura" or "Bittercold Wind"
            || (name.Contains("Spirit:", StringComparison.Ordinal) && !name.StartsWith("Summon", StringComparison.Ordinal));
    }

    /// <summary>
    /// The class whose summon casts this attack, or null when it is no summon attack. A summon's
    /// class skills carry the class in their id; a spirit's basic attack does not ("Fire Spirit:
    /// Basic Attack" is 100011-100018, "Ancient Spirit: Basic Attack" 100051 and 100055), so there
    /// the spirit in its name stands for the Spiritmaster.
    /// </summary>
    public static string? SummonAttackClass(int skillId) =>
        !IsSummonAttack(skillId) ? null
        : ClassOf(skillId) ?? (NameOf(skillId).Contains("Spirit:", StringComparison.Ordinal) ? "Spiritmaster" : null);

    /// <summary>
    /// The class in a character record's class code: <c>4 * class id + faction bit</c> (Gladiator 5/6,
    /// Templar 9/10, Ranger 13/14, Assassin 17/18, Spiritmaster 21/22, Sorcerer 25/26, Cleric 29/30,
    /// Chanter 33/34). Verified on four known characters; null for anything outside that pattern.
    /// </summary>
    /// <summary>The class id of a class code (4 * id + 1..4), 0 when the code is none.</summary>
    public static int ClassIdOfCode(int classCode) => classCode >= 1 ? (classCode - 1) / 4 : 0;

    /// <summary>The last part of a class code, 1..4: 1 and 2 on Elyos characters, 3 on Asmodian ones (seen on two; 4 is expected).</summary>
    public static int ClassBitsOfCode(int classCode) => classCode >= 1 ? (classCode - 1) % 4 + 1 : 0;

    /// <summary>The faction a class code points to: 1 and 2 are Elyos, 3 and 4 Asmodian (the profiles of the database: 4,630 of 4,640 Elyos have 1 or 2, 1,122 of 1,157 Asmodians have 3 or 4).
    /// Only for a character whose server is not known; null when the code is none.</summary>
    public static string? FactionOfCode(int classCode) => ClassBitsOfCode(classCode) switch { 1 or 2 => "Elyos", 3 or 4 => "Asmodian", _ => null };

    public static string? ClassFromCode(int classCode)
    {
        // 4 * class id + 1..4: the last part is faction and sex (1, 2 Elyos; 3, 4 Asmodian), so the class id is (code - 1) / 4 for all of them.
        int id = (classCode - 1) / 4;
        return classCode >= 1 && ClassById.TryGetValue(id, out string? name) ? name : null;
    }

    /// <summary>
    /// The class in a party roster member's code: <c>4 * class id + 1..4</c> (Gladiator 5-8 ...
    /// Chanter 33-36). Verified on 15 members of three Draupnir/Krao Cave rosters (2026-10-02)
    /// against the classes their skills show: Gladiator 6, Templar 10, Elementalist 21/24,
    /// Sorcerer 26/27/28, Cleric 30/32, Chanter 34.
    /// </summary>
    public static string? ClassFromRosterCode(int code)
    {
        int id = (code - 1) / 4;
        return code >= 1 && ClassById.TryGetValue(id, out string? name) ? name : null;
    }

    private static readonly string LocalizedPath = AssetStore.Path("aion2", "skills", "skill_names_i18n.json");
    private static IReadOnlyDictionary<int, Dictionary<string, string>>? _localized;

    /// <summary>The UI language (an ISO 639-1 code; the UI sets it) for <see cref="Display"/>. The
    /// names in the events stay English (<see cref="NameOf"/>): they are uploaded and grouped by,
    /// and "Vent glacial" from one player and "Bittercold Wind" from another would split a skill.</summary>
    public static string Language { get; set; } = "en";

    private static IReadOnlyDictionary<string, int>? _localizedIdsByName;

    /// <summary>
    /// The name to show for an English skill name (as <see cref="NameOf"/> gives it): the client's
    /// own text in the UI language (or in <paramref name="language"/>) when it has the skill, else the English name.
    /// </summary>
    public static string Display(string? englishName, string? language = null) =>
        englishName is null ? "" : Translated(englishName, language ?? Language) ?? englishName;

    /// <summary>The client's text in a language for an English skill name; null when it has none.</summary>
    private static string? Translated(string englishName, string language) =>
        language != "en" && LocalizedIdsByName().TryGetValue(englishName, out int id)
        && LoadLocalized().TryGetValue(id, out var names)
        && names.TryGetValue(language, out string? name) && !string.IsNullOrWhiteSpace(name) ? name : null;

    /// <summary>A plain "Attack": the skill has no name of its own (the client has no text for its id, or the text is just "Attack"), so a bar that names skills
    /// should lead with who casts instead.</summary>
    public static bool IsGeneric(int skillId)
    {
        if (!LoadLocalized().TryGetValue(skillId, out var names) || !names.TryGetValue("en", out string? english) || string.IsNullOrWhiteSpace(english))
        {
            return NameOf(skillId) is "Attack" || !LoadLocalized().ContainsKey(skillId);
        }

        return english == "Attack";
    }

    /// <summary>The client's own text of one skill id in the UI language, or in <paramref name="language"/> (English included: a monster's skill is "Attack" in
    /// <see cref="NameOf"/> but has its real name in the client), else <see cref="Display"/> of the English name. A monster's skill the client has no text for in the language is an "Attack",
    /// as in the game itself: an English name or a bare number between the words of another language helps nobody.</summary>
    public static string DisplayOf(int skillId, string? language = null)
    {
        language ??= Language;
        if (LoadLocalized().TryGetValue(skillId, out var names)
            && (names.TryGetValue(language, out string? name) || names.TryGetValue("en", out name)) && !string.IsNullOrWhiteSpace(name))
        {
            return WithoutInstruction(skillId, name);
        }

        string english = NameOf(skillId);
        string? shown = Translated(english, language);
        if (shown is null && skillId is >= 1_000_000 and < 2_000_000) // the monsters' skills
        {
            shown = Translated("Attack", language) ?? (english == skillId.ToString() ? "Attack" : null);
        }

        return shown ?? english;
    }

    /// <summary>The skill of a hit for the lists: the client's text for its id (what is "Attack" in English are many attacks with a name of their own); a hit without an id only has its name.</summary>
    public static string DisplayOf(Combat.DamageEvent hit) => hit.SkillId != 0 ? DisplayOf(hit.SkillId) : Display(hit.Skill);

    /// <summary>Boss mechanics whose text starts with what to do ("Run – Acid Rain", "Stack – Ring Wave"): shown without that word, only the mechanic's name.</summary>
    private static readonly HashSet<int> NamedWithInstruction = new() { 1802820, 1802840 };

    private static string WithoutInstruction(int skillId, string name)
    {
        if (!NamedWithInstruction.Contains(skillId))
        {
            return name;
        }

        int dash = name.IndexOf(" – ", StringComparison.Ordinal);
        return dash >= 0 && dash + 3 < name.Length ? name[(dash + 3)..] : name;
    }

    // English name -> the skill id with the localized names a list shows for it: the lowest one of a class skill (the lists are the players'; monsters have a "Flurry" too, named otherwise in German),
    // else the lowest one. The effects no skill explains follow, when the client's text of their id is theirs.
    private static IReadOnlyDictionary<string, int> LocalizedIdsByName()
    {
        if (_localizedIdsByName is { } cached)
        {
            return cached;
        }

        var localized = LoadLocalized();
        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach ((int id, string name) in Load().OrderBy(kv => kv.Key is < 11_000_000 or >= 20_000_000).ThenBy(kv => kv.Key))
        {
            if (localized.ContainsKey(id))
            {
                byName.TryAdd(name, id);
            }
        }

        foreach ((long effect, string name) in LoadEffectNames().OrderBy(kv => kv.Key))
        {
            int id = (int)(effect / 10); // an effect is the skill id and a level digit
            if (localized.TryGetValue(id, out var names) && names.TryGetValue("en", out string? english) && english == name)
            {
                byName.TryAdd(name, id);
            }
        }

        _localizedIdsByName = byName;
        return byName;
    }

    /// <summary>
    /// Skill id → name per game language, from assets/aion2/skills/skill_names_i18n.json
    /// ({"15280000": {"fr": "Vent glacial", ...}}): the client's own text tables, read by the
    /// upstream project's Tools/aion2-dat (SkeeveAN/Aion-DPS-Meter, MIT). 4,585 skills in en, de,
    /// fr, es, ru, ja, ko and pt; a skill missing there keeps its English name.
    /// </summary>
    private static IReadOnlyDictionary<int, Dictionary<string, string>> LoadLocalized()
    {
        if (_localized is { } cached)
        {
            return cached;
        }

        var table = new Dictionary<int, Dictionary<string, string>>();
        try
        {
            if (File.Exists(LocalizedPath))
            {
                var raw = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(LocalizedPath)) ?? new();
                foreach ((string key, Dictionary<string, string> names) in raw)
                {
                    if (int.TryParse(key, out int id))
                    {
                        table[id] = names;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // No table: English names.
        }

        _localized = table;
        return table;
    }

    private static Dictionary<string, Dictionary<string, string>>? _ownEffectNames;

    /// <summary>
    /// What the game itself calls an effect, where that is another name than its skill's (a Drill Dart leaves "Bleed"): effect_names_i18n.json, built by Tools/aion2-dat/build_effect_names.py.
    /// Null when it is the same, or when the skill has effects of different names and <paramref name="part"/> (the last digit of the effect's id, 0 = not known) does not tell which one it was.
    /// </summary>
    public static string? EffectNameOf(int skillId, int part, string? language = null)
    {
        if (_ownEffectNames is null)
        {
            try
            {
                _ownEffectNames = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(AssetStore.Path("aion2", "skills", "effect_names_i18n.json")));
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                // No table: an effect goes by the name of its skill.
            }

            _ownEffectNames ??= new();
        }

        return (_ownEffectNames.GetValueOrDefault(skillId.ToString()) ?? _ownEffectNames.GetValueOrDefault($"{skillId}.{part}")) is { } names
            ? names.GetValueOrDefault(language ?? Language) ?? names.GetValueOrDefault("en") : null;
    }

    /// <summary>The English name (the data model's; see <see cref="Display"/> for the UI).</summary>
    public static string NameOf(int skillId)
    {
        IReadOnlyDictionary<int, string> table = Load();
        if (table.TryGetValue(skillId, out string? exact))
        {
            return exact;
        }

        int baseId = skillId / 10000 * 10000;
        if (table.TryGetValue(baseId, out string? byBase))
        {
            return byBase;
        }

        // an effect the skill table does not name: the client's own names of its effects (key = effect id * 10 + the level digit)
        IReadOnlyDictionary<long, string> effects = LoadEffectNames();
        for (int level = 1; level <= 9; level++)
        {
            if (effects.TryGetValue(skillId * 10L + level, out string? effect))
            {
                return effect;
            }
        }

        return skillId.ToString();
    }

    private static IReadOnlyDictionary<long, string>? _effectNames;

    private static IReadOnlyDictionary<long, string> LoadEffectNames()
    {
        if (_effectNames is { } cached)
        {
            return cached;
        }

        var table = new Dictionary<long, string>();
        try
        {
            string path = AssetStore.Path("aion2", "skills", "abnormal_names_en.json");
            if (File.Exists(path))
            {
                foreach ((string key, string name) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new())
                {
                    if (long.TryParse(key, out long id))
                    {
                        table[id] = name;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // No table: effects without a skill name stay numbers.
        }

        _effectNames = table;
        return table;
    }
}
