using System.IO;

namespace AionDPS.Aion2;

/// <summary>
/// The coins of the shops each character has (season shop, nightmare shop, Shugo Festa shop, Daeva Pass shop), kept between two starts in
/// %AppData%\Aion DPS Meter\aion2-coins.json. They lie in the inventory like Kinah; <see cref="Aion2Stock"/> only knows the character that is logged in,
/// the checklist shows every character. Checked on 2026-12-25 against the game's own windows (18,410 / 11,040 / 840 / 5,500).
/// </summary>
public static class Aion2Coins
{
    public const int PhantasmalFragment = 930100017;
    public const int CenturyrootToken = 930100011;

    /// <summary>The coins of the season shop and of the Daeva Pass shop: a new one every season (the old one runs out), from the oldest to the newest.</summary>
    public static readonly int[] Oath = { 930100019, 930100029, 930100033, 930100036, 930100041 };
    public static readonly int[] DaevaPass = { 930100024, 930100032, 930100035, 930100040 };

    /// <summary>The season that ran when this was written (until 10 March 2027); a later coin takes its place as soon as a character has one.</summary>
    private const int KnownSeason = 1;

    private static readonly int[] All = Oath.Concat(DaevaPass).Append(PhantasmalFragment).Append(CenturyrootToken).ToArray();
    private static readonly object Gate = new();
    private static Dictionary<string, Dictionary<int, long>>? _all;

    public static string StorePath => Path.Combine(Path.GetDirectoryName(Aion2CharacterStore.DefaultPath)!, "aion2-coins.json");

    /// <summary>What the inventory of the logged-in character holds now.</summary>
    public static Dictionary<int, long> Read() => All.ToDictionary(id => id, id => Aion2Stock.Count(id, StockSources.Inventory));

    /// <summary>Writes down what the logged-in character has now (nothing before the login frame was read).</summary>
    public static void Capture(string name)
    {
        if (string.IsNullOrEmpty(name) || !Aion2Stock.HasData)
        {
            return;
        }

        Dictionary<int, long> now = Read();
        lock (Gate)
        {
            _all ??= ReadingFile.Read<Dictionary<int, long>>(StorePath);
            if (_all.TryGetValue(name, out var old) && All.All(id => old.GetValueOrDefault(id) == now[id]))
            {
                return;
            }

            _all[name] = now;
            ReadingFile.Write(StorePath, _all);
        }
    }

    /// <summary>How many of a coin a character has; null while no login of it was read.</summary>
    public static long? Get(string name, int coin) => Of(name)?.GetValueOrDefault(coin);

    public static IReadOnlyDictionary<int, long>? Of(string name)
    {
        lock (Gate)
        {
            _all ??= ReadingFile.Read<Dictionary<int, long>>(StorePath);
            return _all.GetValueOrDefault(name);
        }
    }

    /// <summary>The coin of the running season: the newest one any of the characters has, at least that of the season known here.</summary>
    public static int Current(int[] seasons, IEnumerable<IReadOnlyDictionary<int, long>?> characters)
    {
        List<IReadOnlyDictionary<int, long>?> all = characters.ToList();
        return seasons.Skip(KnownSeason).LastOrDefault(id => all.Any(c => c?.GetValueOrDefault(id) > 0), seasons[KnownSeason]);
    }
}
