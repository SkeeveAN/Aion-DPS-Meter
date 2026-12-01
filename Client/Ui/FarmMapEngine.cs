using System.IO;
using System.Text.Json;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;

namespace AionDPS.Ui;

/// <summary>One line of a farm spot: a monster (with the pet it drops) standing there, how many of them, and where the pet stands for the player. <see cref="BetterPlace"/>: another map where more of them stand together (with how many).</summary>
public sealed record FarmLine(string Mob, string Pet, int Count, int Level, int Progress, bool Missing, int BetterCount = 0, string? BetterPlace = null);

/// <summary>A place on a map to farm: the middle, the radius it covers (world units) and what stands there. <see cref="Unsafe"/> = a danger (guard, elite) is near and no better place was there.</summary>
public sealed record FarmSpot(int Number, double X, double Y, double Radius, IReadOnlyList<FarmLine> Lines, bool Unsafe);

/// <summary>Everything the picture of one map needs: the spots, the places of all missing pets, and the dangers.</summary>
public sealed record FarmPlan(Aion2MapInfo Map, IReadOnlyList<FarmSpot> Spots, IReadOnlyList<(float X, float Y)> Points,
    IReadOnlyList<(float X, float Y)> Guards, IReadOnlyList<(float X, float Y)> Elites, int MissingPets);

/// <summary>
/// The farm map: from what the player still lacks (pets under the top level, or not owned) it works out where on a map he farms most effectively next.
/// A spot is a place where several of the missing pets stand close together (50 m), kept away from the dangers (guards of the other side, elite and hero monsters,
/// 35 m); a missing pet that is in no such place gets the densest place of its own. The dangers come from pets/farm_danger.json (Tools/aion2-dat/build_farm_danger.py).
/// </summary>
public static class FarmMapEngine
{
    private const double SpotRadius = 5000, SingleRadius = 5000, DangerDistance = 3500, Separation = 10000;
    private const int MaxSpots = 10, MinScore = 4;

    /// <summary>A pet that needs no more than this much progress for its next level is nearly done: its place is worth a walk even with two spawn points.</summary>
    private const int NearlyDone = 15, NearlyDoneBonus = 10;

    private static Dictionary<string, (List<(float, float)> Guards, List<(float, float)> Elites)>? _danger;

    public static void Reload() => _danger = null;

    /// <summary>Works out the spots of one map. <paramref name="isLand"/> says whether a place lies on the drawn land (spawn points in the holes of the game's map are left out); null = all.</summary>
    public static FarmPlan Plan(Aion2MapInfo map, IReadOnlyDictionary<int, Aion2PetState> states, string? faction, string language, Func<float, float, bool>? isLand)
    {
        // the missing pets' spawn points, with the monster each belongs to
        var worldBosses = Aion2FieldBosses.Maps.SelectMany(m => m.Bosses).Select(x => x.Npc).ToHashSet();
        var points = new List<(int Pet, int Npc, float X, float Y)>();
        var seen = new HashSet<(int, float, float)>();
        foreach (string tableName in map.Tables is { Count: > 0 } ? map.Tables : new[] { map.Table })
        {
            if (!Aion2Maps.SpawnTables.TryGetValue(tableName, out var table))
            {
                continue;
            }

            foreach ((int npc, float[] xy) in table)
            {
                if (worldBosses.Contains(npc))
                {
                    continue; // a world boss is no place to farm: it is not listed
                }

                foreach (int pet in Aion2Pets.PetsOfNpc(npc))
                {
                    if (states.TryGetValue(pet, out var state) && state.Level >= Aion2Pets.TopLevel)
                    {
                        continue;
                    }

                    for (int i = 0; i + 1 < xy.Length; i += 2)
                    {
                        if ((isLand is null || isLand(xy[i], xy[i + 1])) && seen.Add((pet, xy[i], xy[i + 1])))
                        {
                            points.Add((pet, npc, xy[i], xy[i + 1]));
                        }
                    }

                    break; // a monster counts for the first pet it drops
                }
            }
        }

        var (guards, elites) = DangerOf(map);
        if (!Aion2Guards.IsHostileMap(map.Table, faction))
        {
            guards = new List<(float, float)>(); // the guards of the player's own side are friends
        }

        var dangers = guards.Concat(elites).ToList();
        int n = points.Count;
        var near = new List<int>[n]; // the points within a spot's radius of each point
        var safe = new bool[n];
        for (int a = 0; a < n; a++)
        {
            safe[a] = dangers.All(d => Dist(d.Item1, d.Item2, points[a].X, points[a].Y) > DangerDistance);
            near[a] = new List<int>();
            for (int b = 0; b < n; b++)
            {
                if (Dist(points[a].X, points[a].Y, points[b].X, points[b].Y) <= SpotRadius)
                {
                    near[a].Add(b);
                }
            }
        }

        // What a place is worth is the spawn points of the missing pets within its radius, whatever pets they belong to (three pets with three each are as good as one
        // with nine). A pet that is nearly at its next level adds a bonus once - to the first place that has at least two of its spawn points -, so that place counts even
        // with few spawn points; after that the pet is just another one.
        var bonus = points.Select(p => p.Pet).Distinct().ToDictionary(pet => pet, pet => states.TryGetValue(pet, out var st) && st.Level is 1 or 2 && Aion2Pets.ProgressNeeded(st.Level) - st.Progress <= NearlyDone ? NearlyDoneBonus : 0);
        var claimed = new HashSet<int>();
        var taken0 = new bool[n];
        (int Score, List<int> Inside) Weigh(int a)
        {
            var inside = near[a].Where(b => !taken0[b]).ToList();
            int score = inside.Count;
            foreach (var g in inside.GroupBy(b => points[b].Pet))
            {
                if (g.Count() >= 2 && !claimed.Contains(g.Key))
                {
                    score += bonus[g.Key];
                }
            }

            return (score, inside);
        }

        // 1. the places worth most, one after the other (what a chosen place covers no longer counts for the next), each at a distance from the ones before
        var chosen = new List<(int Center, double Radius, bool Unsafe)>();
        while (chosen.Count < MaxSpots)
        {
            int bestA = -1, bestScore = MinScore - 1;
            for (int a = 0; a < n; a++)
            {
                if (!safe[a] || chosen.Any(o => Dist(points[o.Center].X, points[o.Center].Y, points[a].X, points[a].Y) <= Separation))
                {
                    continue;
                }

                int score = Weigh(a).Score;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestA = a;
                }
            }

            if (bestA < 0)
            {
                break;
            }

            var (_, taken) = Weigh(bestA);
            foreach (var g in taken.GroupBy(b => points[b].Pet).Where(g => g.Count() >= 2))
            {
                claimed.Add(g.Key);
            }

            foreach (int b in near[bestA])
            {
                taken0[b] = true;
            }

            chosen.Add((bestA, SpotRadius, false));
        }

        // 2. a missing pet that is in no chosen place gets its own densest place (a wider one: it stands alone); the pets that are nearly at their next level come first
        // and get their place even when the list is full (a few more), as long as two of their spawn points stand together
        foreach (int pet in points.Select(p => p.Pet).Distinct().OrderByDescending(pt => bonus[pt]).ToList())
        {
            bool nearly = bonus[pet] > 0;
            if (chosen.Count >= (nearly ? MaxSpots + 3 : MaxSpots))
            {
                continue;
            }

            bool covered = points.Where(p => p.Pet == pet).Any(p => chosen.Any(o => Dist(points[o.Center].X, points[o.Center].Y, p.X, p.Y) <= o.Radius));
            if (covered)
            {
                continue;
            }

            int best = -1, bestCount = -1;
            bool bestSafe = false;
            for (int a = 0; a < n; a++)
            {
                if (points[a].Pet != pet)
                {
                    continue;
                }

                int count = 0;
                for (int b = 0; b < n; b++)
                {
                    if (points[b].Pet == pet && Dist(points[a].X, points[a].Y, points[b].X, points[b].Y) <= SingleRadius)
                    {
                        count++;
                    }
                }

                if ((safe[a] && !bestSafe) || (safe[a] == bestSafe && count > bestCount))
                {
                    best = a;
                    bestCount = count;
                    bestSafe = safe[a];
                }
            }

            if (best >= 0 && (!nearly || bestCount >= 2 || chosen.Count < MaxSpots))
            {
                chosen.Add((best, SingleRadius, !bestSafe));
            }
        }

        // the spots: the ones with several pets first, then by how many spawns; each lists what stands in it
        var spots = new List<FarmSpot>();
        var raw = new List<(double X, double Y, double R, bool Unsafe, List<FarmLine> Lines, int Score, int Count)>();
        foreach (var (center, radius, isUnsafe) in chosen)
        {
            var inside = Enumerable.Range(0, n).Where(b => Dist(points[center].X, points[center].Y, points[b].X, points[b].Y) <= radius).ToList();
            if (radius == SingleRadius)
            {
                inside = inside.Where(b => points[b].Pet == points[center].Pet).ToList();
            }

            double cx = inside.Average(b => (double)points[b].X), cy = inside.Average(b => (double)points[b].Y);
            var lines = inside.GroupBy(b => (points[b].Npc, points[b].Pet))
                .Select(g =>
                {
                    int pet = g.Key.Pet;
                    states.TryGetValue(pet, out var state);
                    string pn = Aion2Pets.PetName(pet, language) ?? $"#{pet}";
                    string mob = Aion2Npcs.NameOf(g.Key.Npc, language) ?? pn;
                    int here = inside.Count(b => points[b].Pet == pet);
                    var (betterCount, betterPlace) = BetterPlaceOf(pet, map, here, language, cx, cy, radius);
                    return new FarmLine(mob, pn, g.Count(), state?.Level ?? 0, state?.Progress ?? 0, state is null, betterCount, betterPlace);
                })
                .GroupBy(l => (l.Mob, l.Pet)).Select(g => g.First() with { Count = g.Sum(l => l.Count) })
                .OrderByDescending(l => l.Count).ToList();
            raw.Add((cx, cy, radius, isUnsafe, lines, 0, lines.Sum(l => l.Count)));
        }

        int number = 1;
        foreach (var r in raw.OrderBy(r => r.Unsafe)) // the order they were chosen in (the best first); the stable sort only moves the unsafe ones back
        {
            spots.Add(new FarmSpot(number++, r.X, r.Y, r.R, r.Lines, r.Unsafe));
        }

        return new FarmPlan(map, spots, points.Select(p => (p.X, p.Y)).ToList(), guards, elites, points.Select(p => p.Pet).Distinct().Count());
    }

    /// <summary>
    /// A place of this pet on ANOTHER map (any map or dungeon the spawn files hold) where more of its monsters stand together (within a spot's radius) than
    /// <paramref name="here"/>: its name and the number. (0, null) when this spot is the best there is.
    /// </summary>
    private static (int Count, string? Place) BetterPlaceOf(int pet, Aion2MapInfo current, int here, string language, double spotX, double spotY, double radius)
    {
        var maps = Aion2Maps.All.Concat(Aion2Maps.Instances).ToList();
        var offered = Aion2Maps.All.Concat(Aion2Maps.RankedInstances).ToList();
        int bestCount = here;
        string? bestPlace = null;
        foreach (var (tableName, table) in Aion2Maps.SpawnTables)
        {
            if (tableName.Contains("InstanceLayer", StringComparison.Ordinal) || tableName.StartsWith("Test", StringComparison.Ordinal))
            {
                continue;
            }

            // only places the player can find by name: a map or dungeon of the tool, or one of the world maps without a picture yet (World_L_B)
            var named = maps.FirstOrDefault(m => m.Table == tableName || (m.Tables?.Contains(tableName) ?? false));
            if (named is null && !tableName.StartsWith("World/", StringComparison.Ordinal))
            {
                continue;
            }

            // a dungeon the website does not rank is not offered as a better place either
            if (named is not null && !offered.Contains(named))
            {
                continue;
            }

            // Only ANOTHER map is a better place: a better place on this very map has no name to go by, and the spot the plan chose was weighed against all the pets the spot serves
            if (named is not null && named.Key == current.Key)
            {
                continue;
            }

            string? placeName = named?.NameIn(language) ?? Aion2PetRare.PlaceNameOfTable(tableName, language);
            if (placeName is null)
            {
                continue; // the client names it nowhere: no file name for the player
            }

            var xy = new List<(float X, float Y)>();
            var seenXy = new HashSet<(float, float)>();
            foreach (var (npc, coords) in table)
            {
                if (Aion2Pets.PetsOfNpc(npc).FirstOrDefault() != pet || Aion2FieldBosses.Maps.Any(m => m.Bosses.Any(x => x.Npc == npc)))
                {
                    continue;
                }

                for (int i = 0; i + 1 < coords.Length; i += 2)
                {
                    if (seenXy.Add((coords[i], coords[i + 1])))
                    {
                        xy.Add((coords[i], coords[i + 1]));
                    }
                }
            }

            if (xy.Count <= bestCount)
            {
                continue;
            }

            int best = 0;
            foreach (var a in xy)
            {
                int c = 0;
                foreach (var b in xy)
                {
                    if (Dist(a.X, a.Y, b.X, b.Y) <= radius)
                    {
                        c++;
                    }
                }

                best = Math.Max(best, c);
            }

            if (best > bestCount)
            {
                bestCount = best;
                bestPlace = placeName;
            }
        }

        // only a clearly better place is worth the walk: at least a half more, and three more
        return bestPlace is null || bestCount < here + 3 || bestCount < here * 1.5 ? (0, null) : (bestCount, bestPlace);
    }

    private static double Dist(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

    private static (List<(float, float)> Guards, List<(float, float)> Elites) DangerOf(Aion2MapInfo map)
    {
        _danger ??= LoadDanger();
        var guards = new List<(float, float)>();
        var elites = new List<(float, float)>();
        foreach (string table in map.Tables is { Count: > 0 } ? map.Tables : new[] { map.Table })
        {
            if (_danger.TryGetValue(table, out var d))
            {
                guards.AddRange(d.Guards);
                elites.AddRange(d.Elites);
            }
        }

        return (guards.Distinct().ToList(), elites.Distinct().ToList());
    }

    private static Dictionary<string, (List<(float, float)> Guards, List<(float, float)> Elites)> LoadDanger()
    {
        var result = new Dictionary<string, (List<(float, float)>, List<(float, float)>)>();
        try
        {
            string path = AssetStore.Path("aion2", "pets", "farm_danger.json");
            if (File.Exists(path))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var map in doc.RootElement.GetProperty("maps").EnumerateObject())
                {
                    result[map.Name] = (Points(map.Value, "g"), Points(map.Value, "e"));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // no dangers known: the spots are worked out without them
        }

        return result;
    }

    private static List<(float, float)> Points(JsonElement map, string key) =>
        map.TryGetProperty(key, out var list) ? list.EnumerateArray().Select(p => ((float)p[0].GetDouble(), (float)p[1].GetDouble())).ToList() : new();
}
