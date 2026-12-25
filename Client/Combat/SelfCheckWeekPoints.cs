using System.IO;
using AionDPS.Aion2;

namespace AionDPS.Combat;

/// <summary>The week points plan: the achievements frames (login and live), what counts as stale, held-back rewards, boss and siege gates, the plan itself, the season's list.</summary>
public static class SelfCheckWeekPoints
{
    private const string Catalog = """
    {"points":[210000200,220000200],"rewards":[],"counters":{},"tabs":["Abyss"],"tabNames":{"Abyss":{"en":"Abyss"}},"events":{"siege":{"days":[4,6],"at":[21.0]}},"missions":[
     {"id":1001,"race":"L","weekly":true,"symbol":"abyss","tab":"Abyss","kind":"KillNpcAll","steps":[{"step":1,"count":200,"points":110,"title":{"en":"Purify I"},"text":{"en":"Hunt 200"}},{"step":2,"count":400,"points":160,"title":{"en":"Purify II"},"text":{"en":"Hunt 400"}}]},
     {"id":1002,"race":"L","weekly":true,"symbol":"abyss","tab":"Abyss","kind":"KillNpc","npcs":[2600089],"steps":[{"step":1,"count":1,"points":90,"title":{"en":"Boss"},"text":{"en":"Boss"}},{"step":2,"count":5,"points":190,"title":{"en":"Boss II"},"text":{"en":"Boss x5"}}]},
     {"id":1003,"race":"L","weekly":true,"symbol":"abyss","tab":"Abyss","kind":"ElapsedTime","steps":[{"step":1,"count":60,"points":140,"title":{"en":"Time"},"text":{"en":"1 hour"}}]},
     {"id":1004,"race":"L","weekly":true,"symbol":"abyss","tab":"Abyss","kind":"AbyssArtifactEventComplete","event":"siege","steps":[{"step":1,"count":1,"points":90,"title":{"en":"Siege"},"text":{"en":"Siege"}}]}]}
    """;

    /// <summary>Missions that share their fights, and the ones that can be done once in the season.</summary>
    private const string Season = """
    {"points":[210000200,220000200],"rewards":[{"points":1500,"items":[[930100023,400]]},{"points":8000,"items":[[930100023,2000]]}],"counters":{"transcendence":[3001,3002,10]},
     "tabs":["Abyss","Arena","Nightmare"],"tabNames":{},"events":{},"missions":[
     {"id":2001,"race":"L","weekly":false,"symbol":"wing","tab":"Abyss","kind":"ElapsedTime","steps":[{"step":1,"count":60,"points":300,"title":{},"text":{"en":"Fly 60"}},{"step":2,"count":180,"points":420,"title":{},"text":{}}]},
     {"id":2002,"race":"L","weekly":false,"symbol":"nightmare","tab":"Nightmare","kind":"ClearBossChallenge","steps":[{"step":1,"count":1,"points":300,"title":{},"text":{}},{"step":2,"count":2,"points":310,"title":{},"text":{}},{"step":3,"count":3,"points":320,"title":{},"text":{}}]},
     {"id":2003,"race":"L","weekly":false,"symbol":"nightmare","tab":"Nightmare","kind":"ClearBossChallenge","steps":[{"step":1,"count":1,"points":500,"title":{},"text":{}},{"step":2,"count":2,"points":500,"title":{},"text":{}}]},
     {"id":2004,"race":"L","weekly":true,"symbol":"nightmare","tab":"Nightmare","kind":"ClearBossChallenge","steps":[{"step":1,"count":5,"points":180,"title":{},"text":{}},{"step":2,"count":10,"points":380,"title":{},"text":{}}]},
     {"id":2005,"race":"L","weekly":true,"symbol":"arena","tab":"Arena","kind":"ClearDungeon","steps":[{"step":1,"count":3,"points":140,"title":{},"text":{}}]},
     {"id":2006,"race":"L","weekly":true,"symbol":"arena","tab":"Arena","kind":"ArenaWin","steps":[{"step":1,"count":1,"points":230,"title":{},"text":{}},{"step":2,"count":3,"points":320,"title":{},"text":{}}]},
     {"id":2007,"race":"L","weekly":true,"symbol":"boss","tab":"Abyss","kind":"KillNpc","npcs":[2600084],"steps":[{"step":1,"count":1,"points":180,"title":{},"text":{}}]},
     {"id":2008,"race":"L","weekly":true,"symbol":"boss","tab":"Thema","kind":"KillNpc","npcs":[2600084,2600089],"steps":[{"step":1,"count":1,"points":140,"title":{},"text":{}}]},
     {"id":2009,"race":"L","weekly":true,"symbol":"monsters","tab":"Abyss","kind":"KillNpcAll","steps":[{"step":1,"count":400,"points":160,"title":{},"text":{}}]},
     {"id":2010,"race":"L","weekly":false,"symbol":"players","tab":"Abyss","kind":"KillPC","steps":[{"step":1,"count":50,"points":500,"title":{},"text":{}}]},
     {"id":2011,"race":"L","weekly":true,"symbol":"arcana","tab":"PartyChallenge","kind":"ArcanaExtract","steps":[{"step":1,"count":1,"points":90,"title":{},"text":{}},{"step":2,"count":2,"points":260,"title":{},"text":{}}]},
     {"id":2012,"race":"L","weekly":true,"symbol":"transcendence","tab":"PartyChallenge","kind":"ClearDungeonLimitTime","steps":[{"step":1,"count":1,"points":200,"title":{},"text":{}},{"step":2,"count":2,"points":300,"title":{},"text":{}}]},
     {"id":2013,"race":"L","weekly":true,"symbol":"players","tab":"Thema","kind":"KillPCAbyssGrade","steps":[{"step":1,"count":2,"points":180,"title":{},"text":{}}]}]}
    """;

    private static byte[] Frame(ushort opcodeLow, params (uint Id, uint Count, ulong Time, byte Level)[] entries)
    {
        var bytes = new List<byte> { (byte)(opcodeLow & 0xff), (byte)(opcodeLow >> 8), (byte)entries.Length };
        foreach ((uint id, uint count, ulong time, byte level) in entries)
        {
            bytes.AddRange(BitConverter.GetBytes(id));
            bytes.AddRange(BitConverter.GetBytes(count));
            bytes.AddRange(BitConverter.GetBytes(time));
            bytes.Add(level);
        }

        return bytes.ToArray();
    }

    private static long Ms(DateTime local) => new DateTimeOffset(local).ToUnixTimeMilliseconds();

    public static bool Run()
    {
        Console.WriteLine("[selftest] Week points (achievements frames, stale weeks, held-back rewards, boss and siege gates, the plan):");
        ServerTime.UseDatesAsServerTimes(); // the dates below are read as the game's own clock
        Aion2Missions.UseCatalogText(Catalog);
        try
        {
            // Tuesday evening; the week ends on Wednesday 16:00 game time
            var now = new DateTime(2026, 11, 24, 22, 34, 0);
            long fresh = Ms(now.AddHours(-3)), stale = Ms(now.AddDays(-8)); // before Wednesday 18 November 16:00, the start of this week

            // frames: the weekly points and the missions are kept, anything else is not; a frame cut short is refused
            byte[] login = Frame(0x8356, (100030000, 1, 1_791_499_543_290, 0), (1001, 38, (ulong)fresh, 0), (1003, 60, (ulong)fresh, 0), (1002, 0, 0, 0), (210000200, 2160, (ulong)fresh, 0), (210000100, 8000, (ulong)fresh, 0));
            bool parsed = Aion2Missions.TryParseReadings(login, out List<TicketReading> readings)
                && readings.Count == 4 && readings.First(r => r.Id == 1001).Value is { Count: 38, Bonus: 0 } && readings.First(r => r.Id == 1003).Value.Count == 60
                && readings.First(r => r.Id == Aion2Tickets.WeeklyPointsId).Value.Count == 2160 && !readings.Any(r => r.Id == 100030000)
                && !Aion2Missions.TryParseReadings(login.Take(login.Length - 3).ToArray(), out _);
            byte[] live = Frame(0x8456, (1003, 60, (ulong)fresh, 1), (999, 5, (ulong)fresh, 0));
            bool liveOk = Aion2Missions.TryParseReadings(live, out List<TicketReading> changes) && changes.Count == 1 && changes[0].Id == 1003 && changes[0].Value.Bonus == 1;
            Console.WriteLine($"  -> the login's and the live frame keep the weekly points and missions, nothing else (not the points of the season before): {parsed && liveOk}");

            TicketCharacter Make(params (int Id, int Count, int Level, long Time)[] values)
            {
                var tickets = values.ToDictionary(v => v.Id, v => new TicketValue(v.Count, v.Level, v.Time));
                return new TicketCharacter("Test", 1301, DateTime.UtcNow, tickets);
            }

            DateTime thursday = new(2026, 11, 26, 21, 40, 0);
            BossStatus? Dead(int npc) => npc == 2600089 ? new BossStatus(BossPhase.Respawn, thursday, now) : null;
            BossStatus? Alive(int npc) => npc == 2600089 ? new BossStatus(BossPhase.Now, null, now) : null;

            TicketCharacter me = Make((1001, 38, 0, fresh), (1002, 0, 0, 0), (1003, 60, 0, fresh), (1004, 0, 0, 0), (Aion2Tickets.WeeklyPointsId, 2160, 0, fresh));
            WeekPlan plan = WeekPlanner.Build(me, now, 150, Dead);
            PlanRow? purify = plan.Rows.FirstOrDefault(r => r.Mission.Id == 1001 && r.State == PlanState.Plan);
            bool basics = plan.HasData && plan.Claimed == 2160 && plan.Waiting == 140 && plan.Reset == new DateTime(2026, 11, 25, 16, 0, 0)
                && plan.Rows.Any(r => r.State == PlanState.Waiting && r.Mission.Id == 1003 && r.Points == 140)
                && purify is { Count: 38, Target: 400, Points: 270, StandAfter: 2570 } && Math.Abs(purify.Minutes - 362 * 0.09) < 0.01 && !purify.Passive
                && plan.Final == 2160 + 140 + 110 + 160;
            Console.WriteLine($"  -> claimed 2160, waiting 140 (1 hour in the Abyss finished), Purify planned as one line of two steps (362 monsters), final {plan.Final}: {basics}");

            PlanRow? bossBlocked = plan.Rows.FirstOrDefault(r => r.Mission.Id == 1002);
            PlanRow? siegeBlocked = plan.Rows.FirstOrDefault(r => r.Mission.Id == 1004);
            bool gates = bossBlocked is { State: PlanState.Blocked, Why: "late" } && bossBlocked.When == thursday
                && siegeBlocked is { State: PlanState.Blocked, Why: "late" } && siegeBlocked.When is { DayOfWeek: DayOfWeek.Thursday, Hour: 21 };
            WeekPlan alive = WeekPlanner.Build(me, now, 150, Alive);
            bool bossNow = alive.Rows.Any(r => r.Mission.Id == 1002 && r.State == PlanState.Plan && r.When is null && r.Step.Step == 1)
                && alive.Rows.Any(r => r.Mission.Id == 1002 && r.State == PlanState.Blocked && r.Why == "rare" && r.Step.Step == 2);
            WeekPlan unknown = WeekPlanner.Build(me, now, 150, _ => new BossStatus(BossPhase.Unknown, null, null));
            bool bossUnknown = unknown.Rows.Any(r => r.Mission.Id == 1002 && r.State == PlanState.Blocked && r.Why == "unknown");
            // two targets: one known to come after the reset, one the list says nothing about: not excluded
            string twoTargets = Catalog.Replace("\"npcs\":[2600089]", "\"npcs\":[2600089,2600097]");
            Aion2Missions.UseCatalogText(twoTargets);
            WeekPlan mixed = WeekPlanner.Build(me, now, 150, npc => npc == 2600089 ? Dead(npc) : new BossStatus(BossPhase.Unknown, null, null));
            bool oneUnknown = mixed.Rows.Any(r => r.Mission.Id == 1002 && r.State == PlanState.Blocked && r.Why == "unknown" && r.When is null);
            Aion2Missions.UseCatalogText(Catalog);
            bossUnknown = bossUnknown && oneUnknown;
            Console.WriteLine($"  -> a boss that comes after the reset and a siege on Thursday cannot be planned; a living boss can (step 2 needs 5: too rare); no list entry = unknown: {gates && bossNow && bossUnknown}");

            WeekPlan tight = WeekPlanner.Build(me, now, 10, Dead);
            bool budget = tight.Rows.Any(r => r.Mission.Id == 1001 && r.State == PlanState.Spare) && tight.Final == 2160 + 140;
            Console.WriteLine($"  -> with 10 minutes the 15-minute step does not fit and is one of the other options: {budget}");

            // after the reset the character has not seen: last week's counters are nothing, what was finished but not collected is still there (the game keeps it)
            TicketCharacter old = Make((1001, 150, 0, stale), (1003, 20, 0, stale), (Aion2Tickets.WeeklyPointsId, 2710, 0, stale));
            WeekPlan afterReset = WeekPlanner.Build(old, now, 150, Dead);
            PlanRow? from0 = afterReset.Rows.FirstOrDefault(r => r.Mission.Id == 1001 && r.State == PlanState.Plan);
            bool staleOk = afterReset.Claimed == 0 && afterReset.Waiting == 0 && from0 is { Count: 0, Target: 400 } && Math.Abs(from0.Minutes - 400 * 0.09) < 0.01;
            TicketCharacter held = Make((1001, 450, 1, stale), (Aion2Tickets.WeeklyPointsId, 2710, 0, stale));
            WeekPlan keeps = WeekPlanner.Build(held, now, 150, Dead);
            bool heldOk = keeps.Waiting == 160 && keeps.Rows.Any(r => r.State == PlanState.Waiting && r.Mission.Id == 1001 && r.Step.Step == 2);
            Console.WriteLine($"  -> a stand from before the reset counts as 0 (400 monsters again); a finished, uncollected step survives it: {staleOk && heldOk}");

            // no data for the character: no plan
            bool none = !WeekPlanner.Build(Make((1, 5, 0, fresh)), now, 150, Dead).HasData;
            Console.WriteLine($"  -> a character without mission data gets no plan: {none}");

            bool season = SeasonMissions(now, fresh, stale, Make);
            Aion2Missions.UseCatalogText(null);
            bool real = RealList();
            return parsed && liveOk && basics && gates && bossNow && bossUnknown && budget && staleOk && heldOk && none && season && real;
        }
        finally
        {
            Aion2Missions.UseCatalogText(null);
        }
    }

    /// <summary>The missions that can be done once in the season, fights that count for several missions, and the end of the plan at 8,000.</summary>
    private static bool SeasonMissions(DateTime now, long fresh, long stale, Func<(int Id, int Count, int Level, long Time)[], TicketCharacter> make)
    {
        Aion2Missions.UseCatalogText(Season);
        const int stand = Aion2Tickets.WeeklyPointsId;
        PlanRow? Row(WeekPlan p, int id, PlanState state = PlanState.Plan) => p.Rows.FirstOrDefault(r => r.Mission.Id == id && r.State == state);
        WeekPlan Plan(int points, int budget, Func<int, BossStatus?> boss, params (int Id, int Count, int Level, long Time)[] values) =>
            WeekPlanner.Build(make(values.Append((stand, points, 0, fresh)).ToArray()), now, budget, boss);
        BossStatus? Unknown(int npc) => null;

        // begun or beaten weeks ago: still there after the weekly reset, and finished before it: still to collect; without the week's points only the weekly missions tell what was collected
        WeekPlan old = Plan(0, 0, Unknown, (2001, 30, 0, stale), (2002, 1, 0, stale));
        WeekPlan levels = WeekPlanner.Build(make(new[] { (2002, 1, 1, stale), (2006, 1, 1, fresh) }), now, 0, Unknown);
        bool kept = Row(old, 2001) is { Count: 30, Target: 60, Points: 300, Passive: true } && Row(old, 2002, PlanState.Waiting) is { Points: 300 } && old.Waiting == 300 && levels.Claimed == 230;
        Console.WriteLine($"  -> a mission of the season keeps its counter over the weekly reset, its points of last week are not this week's: {kept}");

        // the next stage of a boss beaten before (3 min) is one of the week's bosses too; a boss never beaten, the last stage (within one minute) and 50 players are only offered
        WeekPlan stage = Plan(0, 10, Unknown, (2002, 1, 1, stale), (2003, 0, 0, 0), (2004, 4, 0, fresh), (2010, 0, 0, 0));
        List<PlanRow> planned = stage.Rows.Where(r => r.State == PlanState.Plan).ToList();
        bool stages = planned.Count == 2 && planned[0] is { Mission.Id: 2002, Target: 2, With: false } && planned[1] is { Mission.Id: 2004, Target: 5, With: true, Minutes: 0 } && Math.Abs(stage.PlannedMinutes - 3) < 0.01
            && Row(stage, 2003, PlanState.Spare) is not null && Row(stage, 2010, PlanState.Spare) is not null && Row(stage, 2002, PlanState.Spare) is { Target: 3 };
        Console.WriteLine($"  -> a stage of a Nightmare boss counts for the week's bosses too, what nobody can estimate is not planned: {stages}");

        // ten arcana to give away, the faster run of the two, players of a given rank: nobody can promise them, they are only offered
        WeekPlan offers = Plan(0, 0, Unknown, (2011, 0, 0, 0), (2012, 0, 0, 0), (2013, 0, 0, 0));
        bool offered = Row(offers, 2011) is null && Row(offers, 2011, PlanState.Spare) is { Target: 1 } && Row(offers, 2012) is { Target: 1 } && Row(offers, 2012, PlanState.Spare) is { Target: 2 }
            && Row(offers, 2013) is null && Row(offers, 2013, PlanState.Spare) is not null;
        Console.WriteLine($"  -> what costs arcana, the run within 7 minutes and players of a rank are offered, not planned: {offered}");

        // the small characters beside the main ones would only be noise; one whose level was never read is shown
        TicketCharacter OfLevel(int level) => make(Array.Empty<(int, int, int, long)>()) with { Level = level };
        bool who = WeekPlanner.Concerns(OfLevel(45)) && WeekPlanner.Concerns(OfLevel(0)) && !WeekPlanner.Concerns(OfLevel(26));
        Console.WriteLine($"  -> the names are those of the grown characters: {who}");

        // two wins are two of the three fights that are missing for "take part"
        WeekPlan arena = Plan(0, 0, Unknown, (2005, 1, 0, fresh), (2006, 1, 1, fresh));
        bool wins = Row(arena, 2006) is { Points: 320, With: false } && Row(arena, 2005) is { With: true } && Math.Abs(arena.PlannedMinutes - 16) < 0.01;
        Console.WriteLine($"  -> wins in the arena are fights in the arena too: {wins}");

        // one boss for two missions: the second costs nothing, comes with the first and at its time; what is planned for the time until then stands before it, what would last longer behind it
        DateTime soon = now.AddMinutes(20);
        BossStatus? Soon(int npc) => npc == 2600084 ? new BossStatus(BossPhase.Respawn, soon, now) : new BossStatus(BossPhase.Unknown, null, null);
        WeekPlan boss = Plan(0, 0, Soon, (2002, 1, 1, stale), (2007, 0, 0, 0), (2008, 0, 0, 0), (2009, 0, 0, 0));
        List<int> order = boss.Rows.Where(r => r.State == PlanState.Plan).Select(r => r.Mission.Id).ToList();
        bool shared = order.SequenceEqual(new[] { 2002, 2007, 2008, 2009 }) && Row(boss, 2007) is { With: false } first && first.When == soon && Row(boss, 2008) is { With: true, Minutes: 0 } second && second.When == soon
            && boss.Rows.Where(r => r.State == PlanState.Plan).Select(r => r.StandAfter).SequenceEqual(new[] { 310, 490, 630, 790 });
        Console.WriteLine($"  -> one boss counts for two missions, and the plan is in the order of the clock ({string.Join(", ", order)}): {shared}");

        // 8,000 are the end: nothing more is planned, the last mission is the quickest that fills the rest, and what became superfluous is dropped again
        WeekPlan full = Plan(8000, 0, Unknown, (2009, 0, 0, 0)), nearly = Plan(7850, 0, Unknown, (2002, 1, 1, stale), (2006, 1, 1, fresh), (2009, 0, 0, 0));
        WeekPlan tidy = Plan(7700, 0, Unknown, (2002, 1, 1, stale), (2009, 390, 0, fresh)); // the ten monsters come first, the stage alone fills the rest
        bool end = full.Rows.All(r => r.State == PlanState.Spare) && nearly.Rows.Count(r => r.State == PlanState.Plan) == 1 && Row(nearly, 2002) is not null && nearly.Final == 8160
            && tidy.Rows.Single(r => r.State == PlanState.Plan) is { Mission.Id: 2002 } && tidy.Final == 8010 && Math.Abs(tidy.PlannedMinutes - 3) < 0.01;
        Console.WriteLine($"  -> the plan ends at 8,000 points and has nothing too much ({tidy.PlannedMinutes:0} min for the last 300): {end}");
        bool counter = Aion2Missions.Counter("transcendence", true) == (3002, 10) && Aion2Missions.Counter("shugofestival", false) == (0, 0) && Aion2Missions.IsChecklistCounter(3001) && !Aion2Missions.IsChecklistCounter(3003);
        Console.WriteLine($"  -> the counters of the checklist come from the list: {counter}");
        return kept && stages && offered && who && wins && shared && end && counter;
    }

    /// <summary>The list of the running season: both sides, every reward with a name and a picture, every symbol, the numbers the frames of season 2 have.</summary>
    private static bool RealList()
    {
        IReadOnlyList<SeasonMission> all = Aion2Missions.Missions;
        bool missions = new[] { "L", "D" }.All(side => all.Count(m => m.Race == side && m.Weekly) >= 25 && all.Count(m => m.Race == side && !m.Weekly) >= 30) && Aion2Missions.Tabs.Count == 5
            && all.Any(m => m.Id == 230411100 && m.Weekly && m.Steps.Count == 10 && m.Steps[0] is { Count: 200, Points: 110 }) && all.Where(m => m.Weekly && m.Race == "L").Sum(m => m.Steps.Sum(s => s.Points)) > 2 * Aion2Tickets.WeeklyPointsMax;
        IReadOnlyList<WeeklyReward> rewards = Aion2Missions.Rewards;
        bool pictures = rewards.Count == 5 && rewards[^1].Points == Aion2Tickets.WeeklyPointsMax && rewards.SelectMany(r => r.Items).All(i => i.Count > 0 && Aion2.Protocol.Aion2ItemNames.NameOf(i.Item, "de") is { Length: > 0 } && Aion2.Protocol.Aion2Artwork.ItemIconPath(i.Item) is not null)
            && rewards.All(r => r.Items.SequenceEqual(r.Items.OrderByDescending(i => i.Count))) && all.All(m => File.Exists(Update.AssetStore.Path("aion2", "season", m.Symbol + ".png")));
        bool season = Aion2Missions.Reading(new Aion2Missions.Entry(220000200, 500, 1_798_000_000_000, 0)) is { Id: Aion2Tickets.WeeklyPointsId, Value.Count: 500 } && Aion2Missions.Reading(new Aion2Missions.Entry(210000100, 500, 1_798_000_000_000, 0)) is null
            && Aion2Missions.Counter("transcendence", false) == (232410900, 10) && Aion2Missions.Counter("transcendence", true) == (242410900, 10) && Aion2Missions.Counter("shugofestival", false) == (234411700, 9)
            && Aion2Missions.Counter("shugofestival", true) == (244411700, 9);
        // the file says which reader it needs; the server hands it only to clients that have it
        using var file = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Update.AssetStore.Path("aion2", "season", "weekly_missions.json")));
        bool format = file.RootElement.GetProperty("format").GetInt32() == Update.AssetStore.SupportedFormat("aion2/season/weekly_missions.json") && Update.AssetStore.SupportedFormat("aion2/items/item_info.json") == 1;
        Console.WriteLine($"  -> the list of the season: missions of both sides {missions}, rewards and symbols {pictures}, the season's numbers {season}, the reader of its format {format}");
        return missions && pictures && season && format;
    }
}
