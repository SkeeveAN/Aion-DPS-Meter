using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using AionDPS.Update;

namespace AionDPS.Aion2;

/// <summary>One step of a season mission: the target count and the points the weekly reward gets when the step's reward is collected.</summary>
public sealed record MissionStep(int Step, int Count, int Points, IReadOnlyDictionary<string, string> Title, IReadOnlyDictionary<string, string> Text)
{
    public string TitleIn(string language) => Title.GetValueOrDefault(language) ?? Title.GetValueOrDefault("en") ?? "";

    public string TextIn(string language) => Text.GetValueOrDefault(language) ?? Text.GetValueOrDefault("en") ?? "";
}

/// <summary>A mission of the season missions window of one race that gives points for the weekly reward.</summary>
/// <param name="Weekly">Starts anew every week; otherwise it can be done once in the season (its points count for the week they are collected in).</param>
/// <param name="Symbol">The game's symbol of the content (assets/aion2/season/&lt;name&gt;.png).</param>
public sealed record SeasonMission(int Id, string Race, string Tab, bool Weekly, string Kind, string Symbol, IReadOnlyList<MissionStep> Steps, IReadOnlyList<int> Npcs, string? Event);

/// <summary>A step of the weekly reward: the points it needs and its items with their numbers, the most first.</summary>
public sealed record WeeklyReward(int Points, IReadOnlyList<(int Item, int Count)> Items);

/// <summary>The days (0 = Sunday) and times of day (hours, local) an event of the game's schedule happens.</summary>
public sealed record MissionEvent(IReadOnlyList<int> Days, IReadOnlyList<double> At);

/// <summary>
/// The season missions of the game. The catalog (assets/aion2/season/weekly_missions.json, built by Tools/aion2-dat/build_season_missions.py from the game's tables for ONE season) lists
/// the missions with their steps and points, the steps of the weekly reward, the achievement that holds the week's points and two counters of the checklist: everything a new season
/// changes. The frames bring the state of a character: the login's achievements frame <c>0x8356</c> (all counters) and the live frame <c>0x8456</c> (a counter changed). Both read
/// <c>n (varint) | n x ( id u32 | counter u32 | time u64 ms | level u8 )</c>; the id is the achievement's id and the level byte the last step whose reward was COLLECTED (a finished step
/// stays at the old level until the player collects it, and only the collecting adds the step's points to the week's points; checked against a recording: counter 60 of 60 with level 0,
/// after collecting level 1 and +140 points). A character's missions are kept like its tickets (the id of the achievement as the ticket id, the counter as the count, the level as the bonus).
/// </summary>
public static class Aion2Missions
{
    private static readonly object Gate = new();
    private static Catalog? _catalog;

    private sealed record Catalog(IReadOnlyList<SeasonMission> Missions, IReadOnlySet<int> Ids, IReadOnlyList<string> Tabs, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> TabNames,
        IReadOnlyDictionary<string, MissionEvent> Events, IReadOnlySet<int> Points, IReadOnlyList<WeeklyReward> Rewards, IReadOnlyDictionary<string, int[]> Counters);

    public readonly record struct Entry(uint Id, uint Count, ulong TimeMs, byte Level);

    public static IReadOnlyList<SeasonMission> Missions => Load().Missions;

    /// <summary>The steps of the weekly reward (1,500 to 8,000 points), the lowest first.</summary>
    public static IReadOnlyList<WeeklyReward> Rewards => Load().Rewards;

    /// <summary>The tabs of the window in the game's order (Abyss, Arena, Transcendence, Nightmare, Challenge).</summary>
    public static IReadOnlyList<string> Tabs => Load().Tabs;

    public static string TabName(string tab, string language)
    {
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> names = Load().TabNames;
        return names.TryGetValue(tab, out IReadOnlyDictionary<string, string>? byLanguage) ? byLanguage.GetValueOrDefault(language) ?? byLanguage.GetValueOrDefault("en") ?? tab : tab;
    }

    public static MissionEvent? EventOf(string key) => Load().Events.GetValueOrDefault(key);

    public static bool IsMission(int id) => Load().Ids.Contains(id);

    /// <summary>A weekly counter of the checklist (the runs of the Transcendence dungeon, those of the Shugo Festival): its id for the character's side and its last target; id 0 when the list has none.</summary>
    public static (int Id, int Cap) Counter(string name, bool asmodian) => Load().Counters.TryGetValue(name, out int[]? c) ? (c[asmodian ? 1 : 0], c[2]) : (0, 0);

    public static bool IsChecklistCounter(int id) => Load().Counters.Values.Any(c => c[0] == id || c[1] == id) || EventIndex(id) >= 0;

    /// <summary>The ten weekly missions of the "Event" tab of the season missions window (Group_Season_G2_*_Event, no season points): the first id of each side, the step between them,
    /// and the target of each (Abyss 10, Transcendence, Expedition, Ascension Trial, Nightmare, Login 3, Obtain Gear, Use Scrolls 5, Dimensional Invasion, Shugo Festival).</summary>
    public const int EventFirstElyos = 239242400, EventFirstAsmodian = 249242400, EventStep = 100;

    /// <summary>The run of the event missions (EventMission table, "Global_EventMission_S2_261216"): 16 Dec 2026 16:00 to 30 Dec 2026 16:00 on the game's clock (Korean time, UTC+9). Within it the checklist lists the ten missions
    /// even before a login has brought their counters (all open); after it they are gone.</summary>
    public static readonly DateTime EventStartUtc = new(2026, 12, 16, 7, 0, 0, DateTimeKind.Utc), EventEndUtc = new(2026, 12, 30, 7, 0, 0, DateTimeKind.Utc);

    public static bool EventRunning(DateTime utcNow) => utcNow >= EventStartUtc && utcNow < EventEndUtc;

    public static readonly int[] EventTargets = { 10, 1, 1, 1, 1, 3, 1, 5, 1, 1 };

    /// <summary>The place of an achievement id in the event tab (0..9), or -1.</summary>
    public static int EventIndex(int id)
    {
        foreach (int first in new[] { EventFirstElyos, EventFirstAsmodian })
        {
            int d = id - first;
            if (d >= 0 && d % EventStep == 0 && d / EventStep < EventTargets.Length)
            {
                return d / EventStep;
            }
        }

        return -1;
    }

    /// <summary>Test hook: a catalog of its own (null: read the file again).</summary>
    internal static void UseCatalogText(string? json)
    {
        lock (Gate)
        {
            _catalog = json is null ? null : Parse(json);
        }
    }

    private static Catalog Load()
    {
        lock (Gate)
        {
            if (_catalog is not null)
            {
                return _catalog;
            }

            try
            {
                string path = AssetStore.Path("aion2", "season", "weekly_missions.json");
                _catalog = File.Exists(path) ? Parse(File.ReadAllText(path)) : Empty();
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException)
            {
                _catalog = Empty();
            }

            return _catalog;
        }
    }

    private static Catalog Empty() => new(Array.Empty<SeasonMission>(), new HashSet<int>(), Array.Empty<string>(), new Dictionary<string, IReadOnlyDictionary<string, string>>(), new Dictionary<string, MissionEvent>(), new HashSet<int>(), Array.Empty<WeeklyReward>(), new Dictionary<string, int[]>());

    private static Dictionary<string, string> Texts(JsonElement element)
    {
        var result = new Dictionary<string, string>();
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty p in element.EnumerateObject())
            {
                result[p.Name] = p.Value.GetString() ?? "";
            }
        }

        return result;
    }

    private static Catalog Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        var missions = new List<SeasonMission>();
        foreach (JsonElement m in root.GetProperty("missions").EnumerateArray())
        {
            var steps = new List<MissionStep>();
            foreach (JsonElement s in m.GetProperty("steps").EnumerateArray())
            {
                steps.Add(new MissionStep(s.GetProperty("step").GetInt32(), s.GetProperty("count").GetInt32(), s.GetProperty("points").GetInt32(), Texts(s.GetProperty("title")), Texts(s.GetProperty("text"))));
            }

            var npcs = new List<int>();
            if (m.TryGetProperty("npcs", out JsonElement npcList))
            {
                foreach (JsonElement n in npcList.EnumerateArray())
                {
                    npcs.Add(n.GetInt32());
                }
            }

            missions.Add(new SeasonMission(m.GetProperty("id").GetInt32(), m.GetProperty("race").GetString() ?? "L", m.GetProperty("tab").GetString() ?? "", m.GetProperty("weekly").GetBoolean(),
                m.GetProperty("kind").GetString() ?? "", m.GetProperty("symbol").GetString() ?? "", steps, npcs, m.TryGetProperty("event", out JsonElement ev) ? ev.GetString() : null));
        }

        var tabs = new List<string>();
        foreach (JsonElement t in root.GetProperty("tabs").EnumerateArray())
        {
            tabs.Add(t.GetString() ?? "");
        }

        var tabNames = new Dictionary<string, IReadOnlyDictionary<string, string>>();
        foreach (JsonProperty p in root.GetProperty("tabNames").EnumerateObject())
        {
            tabNames[p.Name] = Texts(p.Value);
        }

        var events = new Dictionary<string, MissionEvent>();
        foreach (JsonProperty p in root.GetProperty("events").EnumerateObject())
        {
            events[p.Name] = new MissionEvent(p.Value.GetProperty("days").EnumerateArray().Select(d => d.GetInt32()).ToList(), p.Value.GetProperty("at").EnumerateArray().Select(d => d.GetDouble()).ToList());
        }

        IEnumerable<int> Numbers(JsonElement list) => list.EnumerateArray().Select(n => n.GetInt32());
        List<WeeklyReward> rewards = root.GetProperty("rewards").EnumerateArray()
            .Select(s => new WeeklyReward(s.GetProperty("points").GetInt32(), s.GetProperty("items").EnumerateArray().Select(i => (Item: i[0].GetInt32(), Count: i[1].GetInt32())).OrderByDescending(i => i.Count).ToList())).ToList();
        return new Catalog(missions, missions.Select(m => m.Id).ToHashSet(), tabs, tabNames, events, Numbers(root.GetProperty("points")).ToHashSet(), rewards,
            root.GetProperty("counters").EnumerateObject().ToDictionary(c => c.Name, c => Numbers(c.Value).ToArray()));
    }

    // ---- frames ----

    /// <summary>The entries of an achievements frame (<c>0x8356</c> at login, <c>0x8456</c> for a change): <c>n (varint) | n x 17 bytes</c> after the opcode.</summary>
    public static bool TryParseEntries(ReadOnlySpan<byte> frame, out List<Entry> entries)
    {
        entries = new List<Entry>();
        int p = 2, shift = 0;
        long n = 0;
        while (true)
        {
            if (p >= frame.Length || shift > 28)
            {
                return false;
            }

            byte b = frame[p++];
            n |= (long)(b & 0x7f) << shift;
            if ((b & 0x80) == 0)
            {
                break;
            }

            shift += 7;
        }

        if (n <= 0 || p + n * 17 > frame.Length)
        {
            return false;
        }

        for (long i = 0; i < n; i++, p += 17)
        {
            entries.Add(new Entry(BinaryPrimitives.ReadUInt32LittleEndian(frame[p..]), BinaryPrimitives.ReadUInt32LittleEndian(frame[(p + 4)..]), BinaryPrimitives.ReadUInt64LittleEndian(frame[(p + 8)..]), frame[p + 16]));
        }

        return true;
    }

    /// <summary>
    /// What the meter keeps of an achievements frame: the week's points (as <see cref="Aion2Tickets.WeeklyPointsId"/>) and the counter and level of every season mission
    /// (as a ticket with the achievement's id). Returns false when the frame holds none of them.
    /// </summary>
    public static bool TryParseReadings(ReadOnlySpan<byte> frame, out List<TicketReading> readings)
    {
        readings = new List<TicketReading>();
        if (!TryParseEntries(frame, out List<Entry> entries))
        {
            return false;
        }

        foreach (Entry e in entries)
        {
            if (Reading(e) is { } reading)
            {
                readings.Add(reading);
            }
        }

        return readings.Count > 0;
    }

    /// <summary>The reading of one entry, or null when it is neither the week's points nor a season mission.</summary>
    public static TicketReading? Reading(Entry e)
    {
        if (e.Id <= int.MaxValue && Load().Points.Contains((int)e.Id))
        {
            if (e.Count > 100_000 || e.TimeMs is < 1_500_000_000_000 or > 4_000_000_000_000)
            {
                return null;
            }

            return new TicketReading(Aion2Tickets.WeeklyPointsId, new TicketValue((int)e.Count, 0, (long)e.TimeMs));
        }

        if (e.Id <= int.MaxValue && (IsMission((int)e.Id) || IsChecklistCounter((int)e.Id)) && e.Count <= 100_000_000 && (e.TimeMs == 0 || e.TimeMs is >= 1_500_000_000_000 and <= 4_000_000_000_000))
        {
            return new TicketReading((int)e.Id, new TicketValue((int)e.Count, e.Level, (long)e.TimeMs));
        }

        return null;
    }
}
