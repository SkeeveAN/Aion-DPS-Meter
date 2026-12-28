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
        ok &= RunRecordsScenario();
        return ok;
    }

    /// <summary>The records per boss: what counts as one, when it is new, a Nightmare boss with its steps, and how the bosses stand on the page.</summary>
    private static bool RunRecordsScenario()
    {
        Console.WriteLine("[selftest] Records per boss:");
        var now = new DateTime(2026, 12, 24, 18, 0, 0);
        var stays = new Dictionary<string, BossKind>();
        // the stay is named by its first minute: fights with the same one belong to the same run
        StoredFight Fight(string category, string instance, string mode, string boss, double daysAgo, int minute, int seconds, long own)
        {
            stays[boss + mode] = new BossKind(category, mode, boss, instance);
            DateTime stay = now.AddDays(-daysAgo), start = stay.AddMinutes(minute);
            return new StoredFight(new PersonalFight(0, 0, boss + mode, start, start.AddSeconds(seconds), own, 5), 600000, stay, null);
        }

        List<BossGroup> Groups(params StoredFight[] fights) => BestModel.Groups(fights, f => stays.GetValueOrDefault(f.Fight.Boss));

        StoredFight fast = Fight("expedition", "Temple", "", "Ignus", 3, 5, 50, 5_000_000), slow = Fight("expedition", "Temple", "", "Ignus", 2, 5, 100, 6_000_000);
        BossRecord ignus = Groups(Fight("expedition", "Temple", "", "Ignus", 9, 5, 100, 4_000_000), fast, slow)[0].Tiles[0].Steps[0];
        bool best = ignus.Best(BestMeasure.Idps) == fast && ignus.Best(BestMeasure.Damage) == slow && ignus.Last == slow;
        DateTime week = now.AddDays(-7);
        bool Fresh(params StoredFight[] fights) => Groups(fights)[0].Tiles[0].NewSince(week, BestMeasure.Idps);
        bool fresh = ignus.NewSince(week, BestMeasure.Idps) && ignus.NewSince(week, BestMeasure.Damage)
            && !Fresh(fast) // the first fight beat nothing
            && !Fresh(fast, slow) // the first one is still the record
            && !Fresh(Fight("expedition", "Temple", "", "Ignus", 20, 5, 100, 4_000_000), Fight("expedition", "Temple", "", "Ignus", 9, 5, 50, 5_000_000), Fight("expedition", "Temple", "", "Ignus", 1, 5, 100, 4_000_000)); // beaten, but long ago
        Console.WriteLine($"  -> the best iDPS and the highest damage are records of their own: {best}");
        Console.WriteLine($"  -> a record is new for a week, and only when it beat an earlier fight: {fresh}");

        List<BossGroup> wall = Groups(
            Fight("nightmare", "Altar", "1", "Aulak", 8, 0, 60, 6_000_000), Fight("nightmare", "Altar", "10", "Aulak", 6, 0, 60, 9_000_000), Fight("nightmare", "Altar", "2", "Aulak", 7.5, 0, 60, 12_000_000),
            Fight("nightmare", "Cave", "3", "Sura", 1, 0, 60, 6_000_000),
            Fight("transcendence", "Base", "4", "Atiel", 0.5, 2, 60, 6_000_000), // the last boss alone, in a run of its own
            Fight("transcendence", "Base", "4", "Gelcos", 4, 1, 60, 6_000_000), Fight("transcendence", "Base", "4", "Nazmun", 4, 5, 60, 6_000_000), Fight("transcendence", "Base", "4", "Atiel", 4, 9, 60, 6_000_000),
            Fight("transcendence", "Base", "3", "Atiel", 5, 9, 60, 6_000_000),
            Fight("", "", "", "Nobody", 1, 0, 60, 1));
        string Named(BossGroup g) => $"{g.Category} {g.Instance}{g.Mode}: " + string.Join(",", g.Tiles.Select(t => t.Kind.Name + t.Kind.Mode));
        bool grouped = string.Join(" | ", wall.Select(Named)) == "transcendence Base4: Gelcos4,Nazmun4,Atiel4 | nightmare : Sura3,Aulak10 | transcendence Base3: Atiel3";
        BossTile aulak = wall[1].Tiles[1], sura = wall[1].Tiles[0];
        bool ladder = aulak.Top == 10 && aulak.Steps.Count == 3 && aulak.BestStep(BestMeasure.Idps).Kind.Mode == "2" && aulak.NewSince(week, BestMeasure.Idps) && !sura.NewSince(week, BestMeasure.Idps) && wall[0].Tiles[2].Top == 0;
        Console.WriteLine($"  -> an instance on one step stands together in the order of its bosses, the last one played first, the Nightmare bosses as one group: {grouped}");
        Console.WriteLine($"  -> the steps of a Nightmare boss are one tile, new when a higher one was reached: {ladder}");

        BossGroup Of(string name, int bosses) => new("expedition", name, "", Enumerable.Repeat(sura, bosses).ToList());
        string Rows(int columns, params BossGroup[] groups) => string.Join(" ", BestModel.Rows(groups, columns).Select(r => string.Join("+", r.Select(g => g.Instance))));
        bool rows = Rows(6, Of("a", 6), Of("b", 3), Of("c", 4), Of("d", 3), Of("e", 1), Of("f", 1), Of("g", 24), Of("h", 1)) == "a b+d c+e+f g h" && Rows(2, Of("a", 3), Of("b", 1)) == "a b";
        Console.WriteLine($"  -> a row is filled up with later instances, a group with more bosses than a row stands alone: {rows}");

        // 2980012 is the third step of a Nightmare boss, 2300910 a boss of an expedition
        bool steps = BossStages.Of(2980012, 0) is { Mode: "3" } night && BossStages.Steps(night) == 10 && BossStages.Of(2300910, 0) is { } plain && BossStages.Steps(plain) == 0;
        string Day(string culture) => BestModel.ShortDay(new DateTime(2026, 12, 8), System.Globalization.CultureInfo.GetCultureInfo(culture));
        string days = string.Join(" ", new[] { "de-DE", "en-US", "en-GB", "ru-RU", "zh-CN", "nl-NL" }.Select(Day));
        bool shortDay = days == "08.12. 12/8 08/12 08.12. 12/8 08-12";
        Console.WriteLine($"  -> how many steps a Nightmare boss has comes from the table: {steps}");
        Console.WriteLine($"  -> a day without its year, as Windows writes it: {shortDay}{(shortDay ? "" : " (" + days + ")")}");
        return best && fresh && grouped && ladder && rows && steps && shortDay;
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

        // a recording begun before the game named the character is called "...-unknown.jsonl": that is no character (it stood among the own ones in the statistics until 2.14.17)
        string Owner(string file) => HistoryBuilder.OwnerOf(@"C:\logs\aion2-2026-12-28_22-20-21-" + file);
        string? before = FightHistory.CountOnce(new(), new[] { Stay(0, 10, map, SessionKind.Map, "unknown") }).Single().Character;
        bool unnamed = Owner("Aahz.jsonl") == "Aahz" && Owner("unknown.jsonl") == "" && before == "";
        Console.WriteLine($"  -> a recording without a character's name gives none, and the stays kept from one lose the placeholder: {unnamed}");
        return joined && time && fights && unnamed;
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
