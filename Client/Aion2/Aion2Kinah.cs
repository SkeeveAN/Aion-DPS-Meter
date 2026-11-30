using System.IO;
using System.Text.Json;

namespace AionDPS.Aion2;

/// <summary>
/// How much Kinah each character has, bound (930100001) and unbound (930100031), in the inventory, the character storage and the account storage,
/// kept between two starts in %AppData%\Aion DPS Meter\aion2-kinah.json (the same way <see cref="Aion2Stones"/> keeps the Enhance Stones).
/// The account storage is one for all characters: the newest reading of any of them is the one to show.
/// </summary>
public static class Aion2Kinah
{
    public const int BoundId = 930100001;
    public const int UnboundId = 930100031;

    /// <summary>The Kinah of one place: bound and unbound.</summary>
    public sealed record Place(long Bound, long Unbound)
    {
        public long Total => Bound + Unbound;
    }

    public sealed record Reading(Place Inventory, Place CharacterStorage, Place AccountStorage, DateTime SavedAt)
    {
        public long Bound => Inventory.Bound + CharacterStorage.Bound + AccountStorage.Bound;

        public long Unbound => Inventory.Unbound + CharacterStorage.Unbound + AccountStorage.Unbound;

        public long Total => Bound + Unbound;
    }

    private static readonly object Gate = new();
    private static Dictionary<string, Reading>? _all;

    public static string StorePath => Path.Combine(Path.GetDirectoryName(Aion2CharacterStore.DefaultPath)!, "aion2-kinah.json");

    private static Place Read(StockSources sources) => new(Aion2Stock.Count(BoundId, sources), Aion2Stock.Count(UnboundId, sources));

    /// <summary>Writes down what the logged-in character has now (nothing before the login frame was read).</summary>
    public static void Capture(string name)
    {
        if (string.IsNullOrEmpty(name) || !Aion2Stock.HasData)
        {
            return;
        }

        var now = new Reading(Read(StockSources.Inventory), Read(StockSources.CharacterStorage), Read(StockSources.AccountStorage), DateTime.UtcNow);
        lock (Gate)
        {
            Load();
            if (_all!.TryGetValue(name, out Reading? old) && old.Inventory == now.Inventory && old.CharacterStorage == now.CharacterStorage && old.AccountStorage == now.AccountStorage)
            {
                return;
            }

            _all[name] = now;
            Save();
        }
    }

    public static Reading? Get(string name)
    {
        lock (Gate)
        {
            Load();
            return _all!.GetValueOrDefault(name);
        }
    }

    /// <summary>The account storage as the newest reading of any character saw it; null when none was read.</summary>
    public static Place? AccountStorage()
    {
        lock (Gate)
        {
            Load();
            return _all!.Values.OrderByDescending(r => r.SavedAt).FirstOrDefault()?.AccountStorage;
        }
    }

    private static void Load()
    {
        if (_all is not null)
        {
            return;
        }

        try
        {
            _all = File.Exists(StorePath)
                ? JsonSerializer.Deserialize<Dictionary<string, Reading>>(File.ReadAllText(StorePath)) ?? new()
                : new();
        }
        catch (Exception)
        {
            _all = new();
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            File.WriteAllText(StorePath, JsonSerializer.Serialize(_all));
        }
        catch (Exception)
        {
            // a read-only profile folder: the numbers stay in memory
        }
    }
}
