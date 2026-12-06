using System.IO;
using System.Text.Json;

namespace AionDPS.Aion2;

/// <summary>
/// How many Hidden Cube keys each character carries in the inventory (usable and run out), kept between two starts in %AppData%\Aion DPS Meter\aion2-cubekeys.json
/// the way <see cref="Aion2Stones"/> does, for the checklist. For the character that is logged in now the checklist asks the live stock instead.
/// </summary>
public static class Aion2CubeKeys
{
    public sealed record Reading(long Valid, long Expired, DateTime SavedAt);

    private static readonly object Gate = new();
    private static Dictionary<string, Reading>? _all;

    /// <summary>The character the stock belongs to (the last one written down).</summary>
    public static string? LiveName { get; private set; }

    public static string StorePath => Path.Combine(Path.GetDirectoryName(Aion2CharacterStore.DefaultPath)!, "aion2-cubekeys.json");

    public static void Capture(string name)
    {
        if (string.IsNullOrEmpty(name) || Aion2Stock.CubeKeyCounts() is not { } c)
        {
            return;
        }

        lock (Gate)
        {
            LiveName = name;
            Load();
            if (_all!.TryGetValue(name, out Reading? old) && old.Valid == c.Valid && old.Expired == c.Expired)
            {
                return;
            }

            _all[name] = new Reading(c.Valid, c.Expired, DateTime.UtcNow);
            Save();
        }
    }

    /// <summary>The keys of a character: live for the one logged in, else what was written down last.</summary>
    public static (long Valid, long Expired)? Get(string name)
    {
        lock (Gate)
        {
            if (name == LiveName && Aion2Stock.CubeKeyCounts() is { } live)
            {
                return live;
            }

            Load();
            return _all!.TryGetValue(name, out Reading? r) ? (r.Valid, r.Expired) : null;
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
