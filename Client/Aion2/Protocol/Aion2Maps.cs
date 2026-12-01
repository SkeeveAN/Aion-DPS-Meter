using System.IO;
using System.Text.Json;
using AionDPS.Update;

namespace AionDPS.Aion2.Protocol;

/// <summary>One world map of the game as the pet map draws it: its tiles (assets/aion2/maps/&lt;key&gt;), the size of a tile and the grid, and
/// how a world coordinate becomes a pixel of the whole map (<c>pixel = offset + scale * world</c>, no flip, no rotation).</summary>
public sealed record Aion2MapInfo(string Key, string Title, string Table, int Tile, int Grid, double Scale, double OffsetX, double OffsetY,
    IReadOnlyList<string>? Tables = null, IReadOnlyList<int>? Zones = null, IReadOnlyDictionary<string, string>? Names = null, IReadOnlyList<int>? OpenZones = null)
{
    /// <summary>The map's name in a language (maps.json "names"), else its English title.</summary>
    public string NameIn(string language)
    {
        if (Names is not null && Names.TryGetValue(language, out string? n) && n.Length > 0)
        {
            return n;
        }

        // an instance: the client's own name of its zone in the language (the file holds only an English title)
        if (Zones is { Count: > 0 })
        {
            foreach (int zone in Zones)
            {
                if (Aion2Zones.NameOf(zone, language) is { Length: > 0 } zoneName)
                {
                    return zoneName;
                }
            }
        }

        return Title;
    }

    /// <summary>An instance (dungeon) map: it belongs to the zone ids of its entrance and not to the open world.</summary>
    public bool Instance => Zones is { Count: > 0 };
}

/// <summary>
/// The three world maps (Verteron, Altgard, the Abyss), the spawn points of the pet monsters on them (pets/spawns.json, read out of the client's
/// MapData.dat files) and what the pet map needs from both: which map the player is on, and where the monsters of the chosen pets stand.
/// Built by Tools/aion2-maps (calibration against recordings and the game's own map screenshots).
/// </summary>
public static class Aion2Maps
{
    private static List<Aion2MapInfo>? _maps;
    private static List<Aion2MapInfo>? _instances;
    private static Dictionary<string, Dictionary<int, float[]>>? _spawns;

    public static IReadOnlyList<Aion2MapInfo> All => _maps ??= LoadMaps("maps.json");

    /// <summary>Forgets the maps and spawn tables read so far, so the next lookup reads the files again (after the data delivery took a newer one: a refitted map shows without a restart).</summary>
    public static void Reload()
    {
        _maps = null;
        _instances = null;
        _spawns = null;
    }

    /// <summary>The maps of the instances (maps/instances.json, built by Tools/aion2-maps/build_instance_maps.py); apart from <see cref="All"/>, which stays the open world.</summary>
    public static IReadOnlyList<Aion2MapInfo> Instances => _instances ??= LoadMaps("instances.json");

    /// <summary>The instance maps of the dungeons the website ranks (the farm map and the pet lists offer only these).</summary>
    public static IEnumerable<Aion2MapInfo> RankedInstances => Instances.Where(m => Aion2PetRare.RankedInstances.Contains(m.Title));

    /// <summary>The spawn points of the pet monsters of every map file: {map table: {npc id: x, y, x, y ...}} (instances and event phases included).</summary>
    internal static IReadOnlyDictionary<string, Dictionary<int, float[]>> SpawnTables => Spawns();

    /// <summary>The map a zone id belongs to: the instance maps, the open maps and the legion airships that hover above them (the airship's places are the map's own
    /// coordinates: the spawn at the middle of the Verteron airship fell on the airship's arrow of the game's Verteron map). Null for every other zone.</summary>
    public static Aion2MapInfo? OfZone(int zoneId)
    {
        if (Instances.FirstOrDefault(m => m.Zones!.Contains(zoneId)) is { } instance)
        {
            return instance;
        }

        // the zones of an open map (and of the airships above it) are in maps.json ("openZones"); a file from before that knows only the first two maps
        if (All.FirstOrDefault(m => m.OpenZones is not null && m.OpenZones.Contains(zoneId)) is { } open)
        {
            return open;
        }

        string? key = zoneId switch
        {
            1010 or 902 => "verteron",
            1110 or 901 => "altgard",
            _ => null,
        };
        return key is null ? null : All.FirstOrDefault(m => m.Key == key);
    }

    public static string TileFolder(Aion2MapInfo map) => AssetStore.Path("aion2", "maps", map.Key);

    public static (double X, double Y) ToNative(Aion2MapInfo map, double worldX, double worldY) =>
        (map.OffsetX + map.Scale * worldX, map.OffsetY + map.Scale * worldY);

    /// <summary>
    /// The map the player is on, from the pet monsters announced around him: each monster that stands (within 40 m) at a spawn point of its
    /// species on a map votes for that map. Null when none of the monsters seen is a pet monster (then the caller keeps what it knew).
    /// </summary>
    public static Aion2MapInfo? Detect(IReadOnlyList<(int NpcId, float X, float Y)> mobs)
    {
        var spawns = Spawns();
        var votes = new Dictionary<string, int>();
        foreach ((int npc, float x, float y) in mobs)
        {
            foreach (Aion2MapInfo map in All)
            {
                if (spawns.TryGetValue(map.Table, out var table) && table.TryGetValue(npc, out float[]? points) && Near(points, x, y, 4000f))
                {
                    votes[map.Key] = votes.GetValueOrDefault(map.Key) + 1;
                }
            }
        }

        string? best = votes.OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault();
        return best is null ? null : All.First(m => m.Key == best);
    }

    private static bool Near(float[] xy, float x, float y, float limit)
    {
        float limit2 = limit * limit;
        for (int i = 0; i + 1 < xy.Length; i += 2)
        {
            float dx = xy[i] - x, dy = xy[i + 1] - y;
            if (dx * dx + dy * dy <= limit2)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Every spawn point on a map of a monster that drops one of the pets (the pet it belongs to with it).</summary>
    public static IReadOnlyList<(int PetId, float X, float Y)> PointsOf(Aion2MapInfo map, ISet<int> pets)
    {
        var result = new List<(int, float, float)>();
        if (pets.Count == 0)
        {
            return result;
        }

        // an instance has one spawn table per difficulty: the same places, so each place is drawn once
        var seen = new HashSet<(int, float, float)>();
        foreach (string tableName in map.Tables is { Count: > 0 } ? map.Tables : new[] { map.Table })
        {
            if (!Spawns().TryGetValue(tableName, out var table))
            {
                continue;
            }

            foreach ((int npc, float[] points) in table)
            {
                foreach (int pet in Aion2Pets.PetsOfNpc(npc))
                {
                    if (pets.Contains(pet))
                    {
                        for (int i = 0; i + 1 < points.Length; i += 2)
                        {
                            if (seen.Add((pet, points[i], points[i + 1])))
                            {
                                result.Add((pet, points[i], points[i + 1]));
                            }
                        }
                    }
                }
            }
        }

        return result;
    }

    private static List<Aion2MapInfo> LoadMaps(string file)
    {
        var list = new List<Aion2MapInfo>();
        try
        {
            string path = AssetStore.Path("aion2", "maps", file);
            if (File.Exists(path))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var m in doc.RootElement.GetProperty("maps").EnumerateObject())
                {
                    var v = m.Value;
                    list.Add(new Aion2MapInfo(m.Name, v.GetProperty("title").GetString() ?? m.Name, v.GetProperty("table").GetString() ?? "",
                        v.GetProperty("tile").GetInt32(), v.GetProperty("grid").GetInt32(), v.GetProperty("scale").GetDouble(),
                        v.GetProperty("offsetX").GetDouble(), v.GetProperty("offsetY").GetDouble(),
                        v.TryGetProperty("tables", out var tables) ? tables.EnumerateArray().Select(t => t.GetString() ?? "").ToList() : null,
                        v.TryGetProperty("zones", out var zones) ? zones.EnumerateArray().Select(z => z.GetInt32()).ToList() : null,
                        v.TryGetProperty("names", out var names) && names.ValueKind == JsonValueKind.Object ? names.EnumerateObject().ToDictionary(n => n.Name, n => n.Value.GetString() ?? "") : null,
                        v.TryGetProperty("openZones", out var openZones) && openZones.ValueKind == JsonValueKind.Array ? openZones.EnumerateArray().Select(z => z.GetInt32()).ToList() : null));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // no maps: the pet map stays off
        }

        return list;
    }

    private static Dictionary<string, Dictionary<int, float[]>> Spawns()
    {
        if (_spawns is not null)
        {
            return _spawns;
        }

        var result = new Dictionary<string, Dictionary<int, float[]>>();
        try
        {
            string path = AssetStore.Path("aion2", "pets", "spawns.json");
            if (File.Exists(path))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var map in doc.RootElement.GetProperty("maps").EnumerateObject())
                {
                    var table = new Dictionary<int, float[]>();
                    foreach (var npc in map.Value.EnumerateObject())
                    {
                        var xy = new List<float>();
                        foreach (var point in npc.Value.EnumerateArray())
                        {
                            xy.Add((float)point[0].GetDouble());
                            xy.Add((float)point[1].GetDouble());
                        }

                        table[int.Parse(npc.Name)] = xy.ToArray();
                    }

                    result[map.Name] = table;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // no spawn points: the pet map stays empty
        }

        return _spawns = result;
    }
}
