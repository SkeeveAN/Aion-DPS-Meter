using System.IO;

namespace AionDPS.Aion2;

/// <summary>
/// The Odyle energy that still lies in items of each character, kept between two starts in %AppData%\Aion DPS Meter\aion2-odyle-items.json.
/// <see cref="Aion2Stock"/> only knows the character that is logged in; the checklist shows all of them, so the reading of the login (and of every later change) is
/// written down under the character's name. The account storage is shared: the newest reading of any character counts for all.
/// </summary>
public static class Aion2OdyleItems
{
    /// <summary>The energy of one stack and when it runs out (UTC ms, 0 = no term seen).</summary>
    public sealed record Stack(long Energy, long ExpiresMs, bool Account);

    public sealed record Reading(List<Stack> Stacks, DateTime SavedAt);

    private static readonly object Gate = new();
    private static Dictionary<string, Reading>? _all;

    public static string StorePath => Path.Combine(Path.GetDirectoryName(Aion2CharacterStore.DefaultPath)!, "aion2-odyle-items.json");

    /// <summary>Writes down what the logged-in character has now (nothing before the login frame was read).</summary>
    public static void Capture(string name)
    {
        if (string.IsNullOrEmpty(name) || !Aion2Stock.HasData)
        {
            return;
        }

        Note(name, Aion2Stock.OdyleStacks().Select(s => new Stack(s.Quantity * Aion2Stock.OdyleUnitOf(s.Item), s.ExpiresMs, s.Place == StockSources.AccountStorage)).ToList(), DateTime.UtcNow);
    }

    internal static void Note(string name, List<Stack> stacks, DateTime at)
    {
        lock (Gate)
        {
            _all ??= ReadingFile.Read<Reading>(StorePath);
            if (_all.TryGetValue(name, out Reading? old) && old.Stacks.SequenceEqual(stacks) && _all.Values.All(r => r.SavedAt <= old.SavedAt))
            {
                return; // the same as before, and the newest reading already
            }

            _all[name] = new Reading(stacks, at);
            ReadingFile.Write(StorePath, _all);
        }
    }

    /// <summary>The energy in the items of the character and of the account storage, without what ran out since; null while the character was never read.</summary>
    public static long? Energy(string name, DateTime utcNow)
    {
        lock (Gate)
        {
            _all ??= ReadingFile.Read<Reading>(StorePath);
            return Energy(_all, name, utcNow);
        }
    }

    internal static long? Energy(IReadOnlyDictionary<string, Reading> all, string name, DateTime utcNow)
    {
        if (!all.TryGetValue(name, out Reading? own))
        {
            return null;
        }

        long now = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        Reading newest = all.Values.MaxBy(r => r.SavedAt)!;
        return own.Stacks.Where(s => !s.Account).Concat(newest.Stacks.Where(s => s.Account)).Where(s => s.ExpiresMs <= 0 || s.ExpiresMs > now).Sum(s => s.Energy);
    }
}
