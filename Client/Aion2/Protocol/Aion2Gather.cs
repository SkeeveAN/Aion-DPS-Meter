using System.IO;
using System.Text.Json;
using AionDPS.Aion2;
using AionDPS.Update;

namespace AionDPS.Aion2.Protocol;

/// <summary>One collectible the player can pick: its kind, its name (the key is the English one), and how many fixed places the world maps hold for it.</summary>
public sealed record Aion2GatherItem(string Kind, string Key, IReadOnlyDictionary<string, string> Names, int Count, int Elyos = 0, int Asmodian = 0)
{
    public string NameIn(string language) => Names.GetValueOrDefault(language) ?? Key;

    /// <summary>False for what grows only in the other faction's land (every side has its own herbs and cooking plants); what both sides have, or neither map holds, stays.</summary>
    public bool IsFor(string? faction) => faction switch
    {
        "Elyos" => !(Elyos == 0 && Asmodian > 0),
        "Asmodian" => !(Asmodian == 0 && Elyos > 0),
        _ => true,
    };
}

/// <summary>
/// The collectibles of the world maps (maps/gather.json, built by Tools/aion2-dat/build_gather.py out of the client's MapData.dat and EnvObjData):
/// every gather source of the game (Od, herbs, food plants, ores, wood, cotton, gems) and the region "traces", grouped by kind, with the places
/// the world maps hold for them. The settings list the items, the interactive map draws the chosen ones.
/// </summary>
public static class Aion2Gather
{
    /// <summary>The kinds in the order the settings list them.</summary>
    public static readonly string[] Kinds = { "Od", "Herb", "Food", "Ore", "Wood", "Cotton", "Gemstone", "Fragment", "Cube" };

    private const string ElyosMap = "World/World_L/World_L_A", AsmodianMap = "World/World_D/World_D_A";

    /// <summary>The player's own faction ("Elyos" / "Asmodian") from the saved character (the faction of its server), null while it is not known.</summary>
    public static string? OwnFaction()
    {
        var own = Aion2CharacterStore.Load(Aion2CharacterStore.DefaultPath);
        if (own is null)
        {
            return null;
        }

        return (own.ServerId / 1000) switch { 1 => "Elyos", 2 => "Asmodian", _ => Aion2SkillNames.FactionOfCode(own.ClassCode) };
    }

    /// <summary>The collectible (its kind and item key) an env object id of the data stream stands for, null for any other object.</summary>
    public static (string Kind, string Key)? Lookup(long envId)
    {
        Load();
        return _keyById!.TryGetValue(envId, out var found) ? found : null;
    }

    private static Dictionary<string, string>? _iconNames;

    /// <summary>Forgets the collectible tables and icons read so far (after the data delivery took newer files).</summary>
    public static void Reload()
    {
        _iconNames = null;
        _keyById = null;
        _items = null;
        _maps = null;
        lock (IconCache)
        {
            IconCache.Clear();
        }
    }
    private static readonly Dictionary<string, System.Windows.Media.Imaging.BitmapSource?> IconCache = new();

    /// <summary>The icon the game shows for a collectible (the item its gather source gives), by the collectible's key; null where the client has none (the map then draws a diamond).</summary>
    public static System.Windows.Media.Imaging.BitmapSource? Icon(string key)
    {
        lock (IconCache)
        {
            if (IconCache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            System.Windows.Media.Imaging.BitmapSource? icon = null;
            try
            {
                if (_iconNames is null)
                {
                    string list = AssetStore.Path("aion2", "maps", "gather_icons.json");
                    _iconNames = File.Exists(list) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(list)) ?? new() : new();
                }

                if (_iconNames.TryGetValue(key, out string? name))
                {
                    string file = AssetStore.Path("aion2", "maps", "gather_icons", name + ".png");
                    if (File.Exists(file))
                    {
                        var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                        bitmap.BeginInit();
                        bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                        bitmap.UriSource = new Uri(file);
                        bitmap.EndInit();
                        bitmap.Freeze();
                        icon = bitmap;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or NotSupportedException or UriFormatException)
            {
                // no icon: the diamond stays
            }

            IconCache[key] = icon;
            return icon;
        }
    }

    /// <summary>The icon of a kind (its first collectible that has one), for the heading of the kind in the settings.</summary>
    public static System.Windows.Media.Imaging.BitmapSource? IconOfKind(string kind) =>
        Items().Where(i => i.Kind == kind).Select(i => Icon(i.Key)).FirstOrDefault(i => i is not null);

    private static Dictionary<long, (string Kind, string Key)>? _keyById;
    private static List<Aion2GatherItem>? _items;
    private static Dictionary<string, Dictionary<string, List<float[]>>>? _maps;   // map table -> item key -> x,y pairs

    /// <summary>Every collectible, one entry per kind and name (the variants of a level count together).</summary>
    public static IReadOnlyList<Aion2GatherItem> Items()
    {
        Load();
        return _items!;
    }

    /// <summary>The places of the chosen items (by key) on a map, each with its kind.</summary>
    public static IReadOnlyList<(string Kind, float X, float Y)> PointsOf(Aion2MapInfo map, ISet<string> keys) =>
        NamedPointsOf(map, keys).Select(p => (p.Item.Kind, p.X, p.Y)).ToList();

    /// <summary>The places of the chosen items (by key) on a map, each with its item (for the list next to the map).</summary>
    public static IReadOnlyList<(Aion2GatherItem Item, float X, float Y)> NamedPointsOf(Aion2MapInfo map, ISet<string> keys)
    {
        Load();
        var result = new List<(Aion2GatherItem, float, float)>();
        if (keys.Count == 0 || !_maps!.TryGetValue(map.Table, out var perItem))
        {
            return result;
        }

        foreach (var item in _items!.Where(i => keys.Contains(i.Key)))
        {
            if (perItem.TryGetValue(item.Key, out var points))
            {
                result.AddRange(points.Select(p => (item, p[0], p[1])));
            }
        }

        return result;
    }

    private static void Load()
    {
        if (_items is not null)
        {
            return;
        }

        var items = new Dictionary<(string Kind, string Key), (Dictionary<string, string> Names, int Count)>();
        var maps = new Dictionary<string, Dictionary<string, List<float[]>>>();
        var keyById = new Dictionary<long, (string Kind, string Key)>();
        try
        {
            string path = AssetStore.Path("aion2", "maps", "gather.json");
            if (File.Exists(path))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var keyOf = new Dictionary<string, (string Kind, string Key)>();
                Dictionary<string, string>? odNames = null;
                foreach (var o in doc.RootElement.GetProperty("objects").EnumerateObject())
                {
                    string kind = o.Value.GetProperty("kind").GetString() ?? "";
                    var names = o.Value.GetProperty("names").EnumerateObject().ToDictionary(n => n.Name, n => n.Value.GetString() ?? "");
                    // an Od deposit is one source: its four levels and the special variants (splendent, mysterious) all count as plain Od
                    if (kind == "Od")
                    {
                        odNames ??= names;
                        names = odNames;
                    }

                    string key = names.GetValueOrDefault("en") ?? o.Name;
                    keyOf[o.Name] = (kind, key);
                    if (long.TryParse(o.Name, out long envId))
                    {
                        keyById[envId] = (kind, key);
                    }

                    int count = o.Value.GetProperty("count").GetInt32();
                    items[(kind, key)] = items.TryGetValue((kind, key), out var have) ? (have.Names, have.Count + count) : (names, count);
                }

                foreach (var map in doc.RootElement.GetProperty("maps").EnumerateObject())
                {
                    var perItem = new Dictionary<string, List<float[]>>();
                    foreach (var obj in map.Value.EnumerateObject())
                    {
                        if (!keyOf.TryGetValue(obj.Name, out var id))
                        {
                            continue;
                        }

                        if (!perItem.TryGetValue(id.Key, out var list))
                        {
                            perItem[id.Key] = list = new List<float[]>();
                        }

                        list.AddRange(obj.Value.EnumerateArray().Select(p => new[] { (float)p[0].GetDouble(), (float)p[1].GetDouble() }));
                    }

                    maps[map.Name] = perItem;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // no collectibles: the map shows only the pets
        }

        _maps = maps;
        _keyById = keyById;
        int Side(string map, string key) => maps.TryGetValue(map, out var per) && per.TryGetValue(key, out var pts) ? pts.Count : 0;
        // the Large Hidden Cube is gone from the game (as of 2026-12-23): no list entry, no places on the map (the live code stays, the game announces none)
        _items = items.Where(kv => kv.Key.Key != Aion2EntityDirectory.LargeCubeKey).Select(kv => new Aion2GatherItem(kv.Key.Kind, kv.Key.Key, kv.Value.Names, kv.Value.Count, Side(ElyosMap, kv.Key.Key), Side(AsmodianMap, kv.Key.Key)))
            .OrderBy(i => Array.IndexOf(Kinds, i.Kind)).ThenByDescending(i => i.Count > 0).ThenBy(i => i.Key, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
