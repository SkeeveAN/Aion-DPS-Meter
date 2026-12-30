using System.IO;
using System.Text.Json;
using AionDPS.Update;

namespace AionDPS.Aion2.Protocol;

/// <summary>What a zone id of the game's zone frame (0x2136) is: an open map or an instance, and its name as the game client shows it
/// (assets/aion2/zones/zones.json). Ids the file does not list are told apart by their range alone (6xxxxx are instances) and have no name.</summary>
public static class Aion2Zones
{
    private static readonly string FilePath = AssetStore.Path("aion2", "zones", "zones.json");
    private static Dictionary<int, (bool Instance, Dictionary<string, string> Names)>? _zones;

    /// <summary>Whether the zone is an instance (a dungeon you enter and leave) and not an open map.</summary>
    public static bool IsInstance(int zoneId) =>
        Table().TryGetValue(zoneId, out var zone) ? zone.Instance : zoneId is >= 600000 and < 700000;

    /// <summary>The 10 against 10 arena (zone 62, "Odyle Shard Cradle", seen on 2026-10-22). The game evens everybody out there: the combat power is the
    /// same fixed number for all (397228) and every skill and stigma is at level 20, so what a client reads of a player there is not his real state.
    /// Only this zone is verified.</summary>
    public static bool IsEqualizedArena(int zoneId) => zoneId == 62;

    /// <summary>The arenas (60 Fire Temple Arena, 61 Impetusium Arena, 62 the 10 against 10 arena): the players met there are uploaded once the fight is over.</summary>
    public static bool IsArena(int zoneId) => zoneId is 60 or 61 or 62;

    /// <summary>The Abyss Outland (map and dungeon id 190 in the client's tables, open since 30 December 2026): a solo battle of up to 100 players, everyone against everyone.</summary>
    public static bool IsOutland(int zoneId) => zoneId == Outland;

    public const int Outland = 190;

    /// <summary>Where players fight players and nothing else counts: the arenas and the Abyss Outland. What a player does to another is his damage there.</summary>
    public static bool IsPlayerBattle(int zoneId) => IsArena(zoneId) || IsOutland(zoneId);

    /// <summary>The Abyss Corridor (zone ids 503001 to 503003, one per corridor; since the entrance from the safe zone one id per visit, 504013 seen on 18 December).</summary>
    public static bool IsAbyssCorridor(int zoneId) => zoneId is >= 503001 and < 505000;

    /// <summary>The zone's name in a language, else English; null when the id is not in the file.</summary>
    public static string? NameOf(int zoneId, string language) =>
        Table().TryGetValue(zoneId, out var zone) ? zone.Names.GetValueOrDefault(language) ?? zone.Names.GetValueOrDefault("en") : null;

    private static Dictionary<string, Dictionary<string, string>>? _byEnglish;

    /// <summary>The name of the zone or instance with this English name in a language, as the game client spells it; null when no zone has that English name or the language is missing.</summary>
    public static string? LocalName(string english, string language)
    {
        if (_byEnglish is null)
        {
            var map = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            foreach (var (_, zone) in Table())
            {
                if (zone.Names.TryGetValue("en", out string? en) && !map.ContainsKey(en))
                {
                    map[en] = zone.Names;
                }
            }

            _byEnglish = map;
        }

        if (_byEnglish.TryGetValue(english, out var names))
        {
            return names.GetValueOrDefault(language);
        }

        // some instances have a name in the client only together with their mode ("Sanctum of Loathing (Easy)"): that name without the mode
        Dictionary<string, string>? withMode = _byEnglish.FirstOrDefault(n => BaseName(n.Key) == english).Value;
        return withMode?.GetValueOrDefault(language) is { } full ? System.Text.RegularExpressions.Regex.Replace(full, @"\s*[(（][^)）]*[)）]$", "") : null;
    }

    /// <summary>An instance's name without the mode ("Fire Temple (Conquest)", "Nightmare Altar (Hard)" and "Fire Temple" are all "Fire Temple").</summary>
    public static string BaseName(string name) => System.Text.RegularExpressions.Regex.Replace(name, @" \((Conquest|Easy|Hard)[^)]*\)$", "");

    /// <summary>The key (English name without the mode) of the instance a zone id belongs to; null for an open map or an unknown id.</summary>
    public static string? InstanceKey(int zoneId) =>
        IsInstance(zoneId) && NameOf(zoneId, "en") is { } name ? BaseName(name) : null;

    /// <summary>The instances that are played now (the website's list of instances with runs, without the open-world bosses) with the boss each one is known for (English name), in the order of the website.</summary>
    private static readonly (string Key, string Boss)[] Offered =
    {
        ("Krao Cave", "Ultimate Berk"), ("Fire Temple", "Kromede's Desire"), ("Draupnir", "Transcendent Bakarma"), ("Vakron Sky Island", "Vakron"),
        ("Urugugu Canyon", "Divine Auldor"), ("Ferocious Horn Den", "Ferocious Horn Nuakum"),
        ("Shattered Arkanis", "Talisra of the Void"), ("Deus Research Base", "Atiel"), ("Abyssal Forge: Ludra", "Eternal Ludra"),
        ("Corroded Decontamination Facility", "Terminator Bargott"),
        ("Nightmare Altar", "Divided Aponos"), ("Tyrant's Hideout", "Menoch"), ("Sanctum of Loathing", "Featherstorm Duduri"),
        ("Depository of Fates", "Claudia"), ("Forgotten Repository", "Karlix"), ("Chamber of the Dead", "Eloen"),
        ("Root Cellar", "Gatekeeper Pinopi"), ("Dranactus Underkeep", "Furious Feruk"), ("Root of the Sacred Tree", "Fafnir's Poison Blood"),
        ("Crypt", "Wraith Giselle"), ("Destruction Archon Underground Fortress", "Fortress Guardian Notun"), ("Blades Hideout", "Mutated Gerod"),
        ("Impetusium", "Zikel's Apparition"),
    };

    /// <summary>The instances to choose from (the ones played now), as (key, name in the language, the boss it is known for in the language), in the order of the website.</summary>
    public static IReadOnlyList<(string Key, string Text, string Boss)> InstanceChoices(string language)
    {
        var shown = new Dictionary<string, string>();
        foreach (var (_, zone) in Table().Where(z => z.Value.Instance && z.Value.Names.ContainsKey("en")))
        {
            string key = BaseName(zone.Names["en"]);
            string text = System.Text.RegularExpressions.Regex.Replace(zone.Names.GetValueOrDefault(language) ?? zone.Names["en"], @" \([^)]*\)$", ""); // the mode in the language's own word ("Einfach") goes too
            shown.TryAdd(key, text);
        }

        return Offered.Where(o => shown.ContainsKey(o.Key))
            .Select(o => (o.Key, shown[o.Key], Aion2Npcs.NameOf(Aion2BossCatalog.IdOf(o.Boss, o.Key), language) ?? o.Boss))
            .ToList();
    }

    private static Dictionary<int, (bool Instance, Dictionary<string, string> Names)> Table() => _zones ??= Load();

    private static Dictionary<int, (Dictionary<string, string> Words, int Step)>? _difficulties;

    /// <summary>How hard the instance of a zone id is, in the game's words: "Conquest [Hard]", "Transcendence 2" (three zones are called "Fire Temple"). "" where the name says it already or there is only one kind.</summary>
    public static string DifficultyOf(int zoneId, string language)
    {
        _difficulties ??= LoadDifficulties();
        if (!_difficulties.TryGetValue(zoneId, out var held) || (held.Words.GetValueOrDefault(language) ?? held.Words.GetValueOrDefault("en")) is not { } word)
        {
            return "";
        }

        return held.Step > 0 ? $"{word} {held.Step}" : word;
    }

    /// <summary>zones/difficulty.json, written by Tools/aion2-dat/build_zone_difficulty.py.</summary>
    private static Dictionary<int, (Dictionary<string, string>, int)> LoadDifficulties()
    {
        var table = new Dictionary<int, (Dictionary<string, string>, int)>();
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(AssetStore.Path("aion2", "zones", "difficulty.json")));
            Dictionary<string, Dictionary<string, string>> words = doc.RootElement.GetProperty("words").Deserialize<Dictionary<string, Dictionary<string, string>>>()!;
            foreach (JsonProperty zone in doc.RootElement.GetProperty("zones").EnumerateObject())
            {
                table[int.Parse(zone.Name, System.Globalization.CultureInfo.InvariantCulture)] =
                    (words[zone.Value.GetProperty("word").GetString()!], zone.Value.TryGetProperty("step", out JsonElement step) ? step.GetInt32() : 0);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            table.Clear(); // without the file the names stand alone, as before
        }

        return table;
    }

    private static Dictionary<int, (bool, Dictionary<string, string>)> Load()
    {
        var table = new Dictionary<int, (bool, Dictionary<string, string>)>();
        try
        {
            if (File.Exists(FilePath))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(FilePath));
                foreach (JsonElement zone in doc.RootElement.GetProperty("zones").EnumerateArray())
                {
                    var names = new Dictionary<string, string>();
                    foreach (JsonProperty name in zone.GetProperty("names").EnumerateObject())
                    {
                        if (name.Value.GetString() is { Length: > 0 } text)
                        {
                            names[name.Name] = text;
                        }
                    }

                    table[zone.GetProperty("id").GetInt32()] = (zone.GetProperty("kind").GetString() == "instance", names);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // No zone names then: the session list shows numbers instead.
        }

        return table;
    }
}
