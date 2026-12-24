using System.IO;
using System.Text.Json;
using AionDPS.Update;

namespace AionDPS.Aion2.Protocol;

/// <summary>What the meter knows about one Aion 2 item from its id alone.</summary>
public sealed record Aion2ItemInfo(int Id, string Name, string Slot, int Grade, int Tier, int ItemLevel);

/// <summary>
/// Aion 2 item id -> name/slot/grade/tier/item level, from assets/aion2/items/item_info.json
/// (see its README for the source). The packet stream only carries ids; this is what turns
/// 110150026 into "Wind Breeze Greatsword, item level 32". Instance data - enchant level,
/// socketed stones, rolled sub-stats - is not in this table because it is not in the id.
/// </summary>
public static class Aion2ItemCatalog
{
    private static readonly string FilePath = AssetStore.Path("aion2", "items", "item_info.json");
    private static IReadOnlyDictionary<int, Aion2ItemInfo>? _cache;

    public static IReadOnlyDictionary<int, Aion2ItemInfo> Load()
    {
        if (_cache is { } cached)
        {
            return cached;
        }

        var table = new Dictionary<int, Aion2ItemInfo>();
        try
        {
            if (File.Exists(FilePath))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(FilePath));
                foreach (JsonProperty entry in doc.RootElement.EnumerateObject())
                {
                    if (!int.TryParse(entry.Name, out int id) || entry.Value.GetArrayLength() < 5)
                    {
                        continue;
                    }

                    JsonElement v = entry.Value;
                    table[id] = new Aion2ItemInfo(id, v[0].GetString() ?? id.ToString(), v[1].GetString() ?? "", v[2].GetInt32(), v[3].GetInt32(), v[4].GetInt32());
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException)
        {
            // Missing or broken table: items degrade to their bare ids, nothing else is affected.
        }

        _cache = table;
        return table;
    }

    public static Aion2ItemInfo? Find(int itemId) => Load().GetValueOrDefault(itemId);

    private static IReadOnlyDictionary<int, int>? _stones;

    /// <summary>The grade of a stone in a piece (1 white, 2 green, 3 blue, 4 gold, 0 = empty place). The game sends which stone was used and which of its three
    /// steps came out: the small stones begin at white, the ones of level 40 at green. A stone the table lacks is newer than it and begins at green too.</summary>
    public static int StoneGrade(int stoneItemId, int step) => step <= 0 ? 0 : step - 1 + (_stones ??= LoadStones()).GetValueOrDefault(stoneItemId, 2);

    private static IReadOnlyDictionary<int, int> LoadStones()
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<int, int>>(File.ReadAllText(AssetStore.Path("aion2", "items", "stone_grades.json"))) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new Dictionary<int, int>();
        }
    }
}
