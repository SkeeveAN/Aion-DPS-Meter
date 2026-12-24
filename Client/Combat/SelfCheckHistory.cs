using AionDPS.History;

namespace AionDPS.Combat;

/// <summary>Fight segmentation by silence gap (used by the session analysis).</summary>
public static class SelfCheckHistory
{
    public static bool Run()
    {
        bool ok = true;
        ok &= RunSegmenterScenario();
        ok &= RunCountOnceScenario();
        return ok;
    }

    /// <summary>The kept history: what the live program and the recordings both have, and an instance run inside a map stay that goes on, count once.</summary>
    private static bool RunCountOnceScenario()
    {
        Console.WriteLine("[selftest] Fight history, nothing counted twice:");
        var day = new DateTime(2026, 12, 20, 20, 0, 0);
        DateTime At(int minute) => day.AddMinutes(minute);
        AttemptRecord Fight(string boss, int from, int to) => new(boss, At(from), At(to), 1000, true);
        StayRecord Stay(int from, int to, int zone, SessionKind kind, string who, params AttemptRecord[] fights) => new(At(from), At(to), zone, kind, 100, fights.ToList(), who);
        const int map = 1010, instance = 600093;

        var live = new List<StayRecord> { Stay(0, 60, map, SessionKind.Map, "", Fight("A", 6, 8), Fight("B", 52, 55)) }; // the running program does not name the character
        var stored = new[]
        {
            Stay(0, 40, map, SessionKind.Map, "Aahz"), // the same stay, stored when it ended for the first time
            Stay(50, 70, map, SessionKind.Map, "Aahz", Fight("B", 52, 55), Fight("C", 62, 64)), // its end from a second recording
            Stay(5, 10, map, SessionKind.Map, "Skeeve", Fight("A", 6, 8)), // another character on the same map for five minutes
            Stay(20, 35, instance, SessionKind.Instance, "Aahz", Fight("D", 25, 27)), // an instance run while the map stay goes on
            Stay(24, 35, 0, SessionKind.Map, "Aahz", Fight("D", 25, 27)), // a recording that began in the middle of that run: it does not know where it was
            Stay(100, 110, instance, SessionKind.Instance, "Aahz"), Stay(110, 120, instance, SessionKind.Instance, "Aahz"), // two runs back to back
        };
        List<StayRecord> all = FightHistory.CountOnce(live, stored);
        StayRecord? main = all.SingleOrDefault(s => s.ZoneId == map && s.Character == "Aahz");
        bool joined = all.Count == 5 && main is not null && main.Start == At(0) && main.End == At(70);
        bool time = all.Sum(s => s.Time.TotalMinutes) == 90 && main?.Time == TimeSpan.FromMinutes(50) && all.Single(s => s.Character == "Skeeve").Time == TimeSpan.FromMinutes(5);
        bool fights = string.Join(" ", all.OrderBy(s => s.Start).Select(s => string.Concat(s.Attempts.Select(a => a.Boss)))) == "BC A D  ";
        Console.WriteLine($"  -> a stay the recordings gave again in part is one stay with its character's name, two runs back to back stay two: {joined}");
        Console.WriteLine($"  -> every moment counts for one stay only, the shortest it lies in: {time}");
        Console.WriteLine($"  -> a boss fight two stays have counts for one of them: {fights}");
        return joined && time && fights;
    }

    private const int You = 1;
    private const int Healer = 2;
    private const int Boss = 100;
    private const int Dummy = 101;

    private static List<DamageEvent> TwoRuns(DateTime start)
    {
        var events = new List<DamageEvent>();
        for (int i = 0; i < 30; i++)
        {
            events.Add(new DamageEvent(start.AddSeconds(i * 2), You, Boss, 1000 + i, IsHeal: false, Skill: "Cleave"));
        }
        events.Add(new DamageEvent(start.AddSeconds(20), Boss, You, 500, IsHeal: false));
        events.Add(new DamageEvent(start.AddSeconds(21), Healer, You, 400, IsHeal: true, Skill: "Healing Light"));
        // Ten minutes later: the same boss again - a separate run.
        DateTime second = start.AddMinutes(10);
        for (int i = 0; i < 20; i++)
        {
            events.Add(new DamageEvent(second.AddSeconds(i * 3), You, Boss, 2000, IsHeal: false));
        }
        // A training dummy poke that must never be recorded.
        events.Add(new DamageEvent(start.AddMinutes(20), You, Dummy, 1, IsHeal: false));
        events.Add(new DamageEvent(start.AddMinutes(20).AddSeconds(30), You, Dummy, 1, IsHeal: false));
        return events;
    }

    private static bool RunSegmenterScenario()
    {
        Console.WriteLine("[selftest] Fight segmentation (120 s silence gap):");
        var start = new DateTime(2026, 9, 22, 20, 0, 0);
        List<FightSegment> segments = FightSegmenter.Segment(TwoRuns(start), Boss);
        bool twoRuns = segments.Count == 2;
        bool firstBounds = twoRuns && segments[0].Start == start && segments[0].End == start.AddSeconds(58) && segments[0].Hits.Count == 30;
        bool secondBounds = twoRuns && segments[1].Start == start.AddMinutes(10) && segments[1].Hits.Count == 20;
        bool healsExcluded = twoRuns && segments[0].Hits.All(h => !h.IsHeal && h.TargetObjectId == Boss);
        Console.WriteLine($"  -> two runs, split at the ten-minute gap: {twoRuns}");
        Console.WriteLine($"  -> first run spans its own hits only: {firstBounds}");
        Console.WriteLine($"  -> second run picked up whole: {secondBounds}");
        Console.WriteLine($"  -> heals and the boss's own hits are not part of a run: {healsExcluded}");
        return twoRuns && firstBounds && secondBounds && healsExcluded;
    }
}
