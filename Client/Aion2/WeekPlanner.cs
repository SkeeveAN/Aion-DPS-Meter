using System.Globalization;

namespace AionDPS.Aion2;

/// <summary>What a mission step of the plan is: reward waiting to be collected, in the plan, possible too, or cannot be done before the reset.</summary>
public enum PlanState
{
    Waiting,
    Plan,
    Spare,
    Blocked,
}

/// <summary>One line of the week plan. The steps of a mission the plan takes one after the other are one line: <c>Step</c> is the last of them, the points and minutes are the sum.</summary>
/// <param name="Count">The counter now (0 after a reset the character has not seen).</param>
/// <param name="Target">The count of the step.</param>
/// <param name="Minutes">Estimated minutes of play (0 for what runs along or comes with another line).</param>
/// <param name="Passive">Runs along with other play (time spent in the Abyss): its minutes are not added.</param>
/// <param name="With">The fights of another line count for this one too, it needs none of its own.</param>
/// <param name="When">When it becomes possible (a boss comes back, the artifact siege is on); null = now.</param>
/// <param name="Why">For a blocked step: "late" (comes after the reset), "unknown" (the game's list says nothing), "rare" (not often enough before the reset).</param>
/// <param name="StandAfter">The week's points after this line, when the plan is followed in order.</param>
public sealed record PlanRow(SeasonMission Mission, MissionStep Step, int Count, int Points, double Minutes, bool Passive, PlanState State, DateTime? When = null, string Why = "", bool With = false, int StandAfter = 0)
{
    public int Target => Step.Count;
}

/// <summary>The plan for one character: what to collect, what to play in what order, what else gives points, what cannot be done before the weekly reset.</summary>
public sealed record WeekPlan(bool HasData, int Claimed, int Waiting, DateTime Reset, double PlannedMinutes, IReadOnlyList<PlanRow> Rows)
{
    /// <summary>The week's points after collecting what waits and playing the plan.</summary>
    public int Final => Claimed + Waiting + Rows.Where(r => r.State == PlanState.Plan).Sum(r => r.Points);
}

/// <summary>
/// The week plan of the season missions: the points of the weekly reward (steps 1,500 / 3,000 / 4,500 / 6,000 / 8,000) come from collecting the rewards of the missions' steps, of the weekly ones and
/// of the ones that can be done once in the season, and the week ends on Wednesday 16:00 game time (<see cref="ChecklistManual.LastWeeklyReset"/>). With the counters of a character and the time the
/// player has, the plan picks the steps with the most points per minute until the 8,000 are full. One fight counts for every mission it fits (see Counts). A boss mission counts only when
/// the game's own boss list says the boss comes before the reset (<see cref="Aion2FieldBosses.ServerStatusOf"/>), an artifact siege mission only when the siege is on a day before it. The minutes are
/// estimates of ours, not game data.
/// </summary>
public static class WeekPlanner
{
    /// <summary>The estimated minutes of play per fight or unit of a mission's counter, by the game's objective type (the tab where the type means different things).
    /// Measured on real play of November and December 2026, rounded up: monsters in the Abyss (1,058 in 96 min), a Transcendence run from start to start (median of 47: 7.6 min), a Nightmare boss
    /// (median of 69: 2.2 min, about 1,800 fragments), Abyss scrolls (14 in 22 min). The others are guesses; clearing a stage stands between Deus / Arkanis (7 min) and the Life Temple (30 min).</summary>
    public static (double PerUnit, bool Passive) Cost(SeasonMission mission) => mission.Kind switch
    {
        "ElapsedTime" => (1, true),
        "KillPC" or "DieFromPC" => (4, false),
        "KillNpcAll" => (0.09, false),
        "KillNpc" => (mission.Tab == "PartyChallenge" ? 10 : 8, false),
        "AbyssArtifactEventComplete" or "AbyssArtifactEventWin" => (30, false),
        "ArenaWin" => (8, false),
        "ArenaKill" or "ArenaAssist" or "ArenaDie" => (3, false),
        "ClearDungeon" => (mission.Tab == "Arena" ? 6 : mission.Tab == "PartyChallenge" ? 10 : 25, false),
        "ClearDungeonLimitDeath" => (10, false),
        "ClearDungeonLimitTime" => (10, false),
        "ClearAchievement" or "ArcanaExtract" => (20, false),
        "ClearBossChallenge" => (3, false),
        "GetItem" => (0.003, false),
        "KillPCAbyssGrade" => (5, false),
        "GatherCategorySuccess" => (1.5, false),
        "ClearQuest" => (2, false),
        _ => (10, false),
    };

    /// <summary>A step that is still to do; <c>Need</c> is what the counter lacks from now on.</summary>
    private sealed record Item(SeasonMission Mission, int Index, int Count, int Need, bool Blocked, DateTime? When, string Why)
    {
        public MissionStep Step => Mission.Steps[Index];

        public bool Passive => Cost(Mission).Passive;

        /// <summary>The missions that can share a fight with this one.</summary>
        public string Group { get; } = GroupOf(Mission);

        /// <summary>The fights (or units) it takes; a run through a Transcendence dungeon has two of the bosses in between.</summary>
        public int Fights => Mission is { Kind: "KillNpc", Tab: "PartyChallenge" } ? (Need + 1) / 2 : Need;
    }

    /// <summary>The steps of a mission that are still to do; the first ones may be in the plan.</summary>
    private sealed class Chain(List<Item> steps)
    {
        public List<Item> Steps { get; } = steps;

        public int Taken { get; set; }

        public Item? Next => Taken < Steps.Count ? Steps[Taken] : null;
    }

    /// <summary>Whether the week's points are something for a character: the small ones beside the main characters are not; 0 is a level that was never read.</summary>
    public static bool Concerns(TicketCharacter character) => character.Level is 0 or >= 45;

    /// <summary>The week's points a character has collected; null while the missions of this season were never read for it.</summary>
    public static int? Collected(TicketCharacter character, DateTime now)
    {
        long reset = new DateTimeOffset(ChecklistManual.LastWeeklyReset(now)).ToUnixTimeMilliseconds();
        List<(SeasonMission Mission, TicketValue Value)> read = Aion2Missions.Missions.Where(m => character.Tickets.ContainsKey(m.Id)).Select(m => (m, character.Tickets[m.Id])).ToList();
        int sum = character.Tickets.TryGetValue(Aion2Tickets.WeeklyPointsId, out TicketValue points)
            ? points.TimeMs >= reset ? points.Count : 0
            : read.Where(x => x.Mission.Weekly && x.Value.TimeMs >= reset).Sum(x => x.Mission.Steps.Take(x.Value.Bonus).Sum(s => s.Points));
        return read.Count == 0 ? null : Math.Min(sum, Aion2Tickets.WeeklyPointsMax);
    }

    /// <summary>The plan for a character at <paramref name="now"/> (local time) with <paramref name="budgetMinutes"/> minutes of play (0 or less: all the time until the reset).</summary>
    public static WeekPlan Build(TicketCharacter character, DateTime now, int budgetMinutes, Func<int, BossStatus?> boss)
    {
        DateTime lastReset = ChecklistManual.LastWeeklyReset(now), reset = lastReset.AddDays(7);
        long lastResetMs = new DateTimeOffset(lastReset).ToUnixTimeMilliseconds();
        var rows = new List<PlanRow>();
        var chains = new List<Chain>();
        foreach (SeasonMission mission in Aion2Missions.Missions)
        {
            if (!character.Tickets.TryGetValue(mission.Id, out TicketValue t))
            {
                continue;
            }

            IReadOnlyList<MissionStep> steps = mission.Steps;
            int level = Math.Clamp(t.Bonus, 0, steps.Count), readyTo = level;
            bool stale = mission.Weekly && t.TimeMs > 0 && t.TimeMs < lastResetMs;
            while (readyTo < steps.Count && t.Count >= steps[readyTo].Count)
            {
                readyTo++;
            }

            if (stale && readyTo == level)
            {
                // a week the character has not seen end: nothing of it counts any more (a finished step that was never collected does; the game keeps it)
                level = readyTo = 0;
            }

            int count = stale ? 0 : t.Count;
            rows.AddRange(steps.Skip(level).Take(readyTo - level).Select(s => new PlanRow(mission, s, t.Count, s.Points, 0, false, PlanState.Waiting)));
            var open = new List<Item>();
            for (int i = readyTo; i < steps.Count; i++)
            {
                int need = Math.Max(1, steps[i].Count - count);
                (bool ok, DateTime? when, string why) = Gate(mission, need, now, reset, boss);
                open.Add(new Item(mission, i, Math.Min(count, steps[i].Count), need, !ok, when, why));
            }

            chains.Add(new Chain(open));
        }

        if (Collected(character, now) is not { } claimed)
        {
            return new WeekPlan(false, 0, 0, reset, 0, rows);
        }

        rows = rows.OrderByDescending(r => r.Points).ToList();
        int waiting = rows.Sum(r => r.Points), stand = claimed;
        for (int i = 0; i < rows.Count; i++)
        {
            rows[i] = rows[i] with { StandAfter = stand += rows[i].Points };
        }

        double budget = Math.Min(budgetMinutes > 0 ? budgetMinutes : double.MaxValue, (reset - now).TotalMinutes);
        List<Item> chosen = Choose(chains, stand, budget);
        foreach (PlanRow row in Lines(chosen, now))
        {
            rows.Add(row with { StandAfter = stand += row.Points });
        }

        // what gives points too (the next step of each mission), the week's own first, the most points per minute and the nearest to its end on top; and the week's missions that no longer work out
        var spare = chains.Where(c => c.Next is { Blocked: false }).Select(c => (Item: c.Next!, Minutes: Extra(c.Next!, chosen)));
        rows.AddRange(spare.OrderBy(x => !x.Item.Mission.Weekly).ThenByDescending(x => x.Item.Mission.Weekly ? x.Item.Step.Points / Math.Max(x.Minutes, 0.5) : (double)x.Item.Count / x.Item.Step.Count).ThenByDescending(x => x.Item.Step.Points)
            .Select(x => new PlanRow(x.Item.Mission, x.Item.Step, x.Item.Count, x.Item.Step.Points, x.Minutes, x.Item.Passive, PlanState.Spare, x.Item.When, With: !x.Item.Passive && x.Minutes < 0.01)));
        rows.AddRange(chains.SelectMany(c => c.Steps.Where(x => x.Blocked && x.Mission.Weekly).Take(1)).Select(x => new PlanRow(x.Mission, x.Step, x.Count, x.Step.Points, 0, false, PlanState.Blocked, x.When, x.Why)));
        return new WeekPlan(true, claimed, waiting, reset, Total(chosen), rows);
    }

    // ---------------------------------------------------------------- what to play

    /// <summary>The steps with the most points per minute, until the last step of the reward is reached or the time is used up.</summary>
    private static List<Item> Choose(List<Chain> chains, int stand, double budget)
    {
        var chosen = new List<Item>();
        while (stand < Aion2Tickets.WeeklyPointsMax)
        {
            double used = Total(chosen);
            List<(Item Item, double Minutes)> open = chains.Where(c => c.Next is { Blocked: false } x && Known(x) && (!x.Passive || x.Need <= Math.Min(60, budget))).Select(c => (Item: c.Next!, Minutes: Extra(c.Next!, chosen)))
                .Where(x => used + x.Minutes <= budget).ToList();
            if (open.Count == 0)
            {
                break;
            }

            // the points of the missions that need no fight of their own any more once this one is played count for it
            double Along(Item x) => open.Where(z => z.Minutes > 0.01 && Counts(x, z.Item) && !Counts(z.Item, x) && Extra(z.Item, chosen.Append(x)) < 0.01).Sum(z => z.Item.Step.Points);
            (Item Item, double Minutes) best = open.MaxBy(x => (x.Item.Step.Points + (x.Minutes > 0.01 ? Along(x.Item) : 0)) / Math.Max(x.Minutes, 0.5));
            // the last mission is the quickest one that fills the rest
            (Item Item, double Minutes) last = open.Where(x => stand + x.Item.Step.Points >= Aion2Tickets.WeeklyPointsMax).OrderBy(x => x.Minutes).FirstOrDefault();
            Item pick = last.Item is not null && last.Minutes <= best.Minutes ? last.Item : best.Item;
            chains.First(c => ReferenceEquals(c.Next, pick)).Taken++;
            chosen.Add(pick);
            stand += pick.Step.Points;
        }

        // what the later ones made superfluous goes again, the longest first
        while (true)
        {
            int over = stand - Aion2Tickets.WeeklyPointsMax;
            double all = Total(chosen);
            (Chain Chain, double Saves) gone = chains.Where(c => c.Taken > 0 && c.Steps[c.Taken - 1].Step.Points <= over)
                .Select(c => (Chain: c, Saves: all - Total(chosen.Where(x => !ReferenceEquals(x, c.Steps[c.Taken - 1]))))).Where(x => x.Saves > 0.01).OrderByDescending(x => x.Saves).FirstOrDefault();
            if (gone.Chain is null)
            {
                return chosen;
            }

            Item item = gone.Chain.Steps[--gone.Chain.Taken];
            chosen.RemoveAll(x => ReferenceEquals(x, item));
            stand -= item.Step.Points;
        }
    }

    /// <summary>Whether the effort of a step can be told: for the week's missions, except for what costs ten arcana, players of a given rank and the faster one of the two runs against the clock; of the
    /// season's ones time, monsters, runs, wins, sieges and the next stage of a Nightmare boss beaten before (the last one is a fight within one minute). The others are only offered.</summary>
    private static bool Known(Item x) => (x.Mission.Weekly && x.Mission.Kind is not ("ArcanaExtract" or "KillPCAbyssGrade") && !(x.Mission.Kind == "ClearDungeonLimitTime" && x.Index > 0)) || x.Mission.Kind is "ElapsedTime" or "KillNpcAll" or "ClearDungeon" or "ArenaWin" or "AbyssArtifactEventComplete" or "AbyssArtifactEventWin"
        || (IsStage(x.Mission) && x.Index > 0 && x.Index < x.Mission.Steps.Count - 1 && x.Need == 1);

    /// <summary>A Nightmare boss with its stages, each of them one fight.</summary>
    private static bool IsStage(SeasonMission m) => !m.Weekly && m.Kind == "ClearBossChallenge";

    /// <summary>One Nightmare boss within a time limit; the harder, the more points.</summary>
    private static bool IsLimited(SeasonMission m) => m.Weekly && m.Kind == "ClearBossChallenge" && m.Steps[0].Count == 1;

    // ---------------------------------------------------------------- fights that count for several missions

    private static string GroupOf(SeasonMission m) => m.Kind switch
    {
        "KillNpc" or "ClearDungeon" or "ClearDungeonLimitDeath" or "ClearDungeonLimitTime" when m.Tab == "PartyChallenge" => "runs",
        "ClearDungeon" or "ArenaWin" when m.Tab == "Arena" => "arena",
        "AbyssArtifactEventComplete" or "AbyssArtifactEventWin" => "siege",
        "KillNpcAll" or "KillNpc" or "ClearBossChallenge" => m.Kind,
        _ => m.Id.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>Whether a fight for <paramref name="y"/> counts for <paramref name="x"/> too: any monster; a boss both name; a win where taking part is asked for; a run through a Transcendence dungeon;
    /// any Nightmare boss for the week's number of them (a stage needs its own fight, a time limit one that is at least as short).</summary>
    private static bool Counts(Item y, Item x)
    {
        SeasonMission a = y.Mission, b = x.Mission;
        return y.Group == x.Group && (a.Id == b.Id || x.Group switch
        {
            "runs" => a.Kind != "KillNpc" && b.Kind is "ClearDungeon" or "KillNpc",
            "arena" or "siege" => a.Kind == b.Kind || a.Kind.EndsWith("Win", StringComparison.Ordinal),
            "KillNpc" => a.Npcs.Count > 0 && a.Npcs.All(b.Npcs.Contains),
            "ClearBossChallenge" => !IsStage(b) && (!IsLimited(b) || (IsLimited(a) && a.Steps[0].Points >= b.Steps[0].Points)),
            _ => true,
        });
    }

    /// <summary>The fights each mission of the plan needs of its own, and the one whose fights end it when it needs none. What counts for others comes first (a given boss before "any boss").</summary>
    private static List<(Item Item, int Own, Item? With)> Share(IEnumerable<Item> chosen)
    {
        var last = chosen.GroupBy(x => x.Mission.Id).Select(g => g.MaxBy(x => x.Index)!).ToList();
        var done = new List<(Item Item, int Own, Item? With)>();
        foreach (Item x in last.OrderByDescending(x => last.Count(y => Counts(x, y) && !Counts(y, x))).ThenBy(x => x.Fights))
        {
            int open = x.Fights;
            Item? with = null;
            foreach ((Item y, int own, _) in done.Where(d => d.Own > 0 && Counts(d.Item, x)).OrderBy(d => d.Item.When ?? DateTime.MinValue))
            {
                if (open <= 0)
                {
                    break;
                }

                open -= own;
                with = y;
            }

            done.Add((x, Math.Max(0, open), open <= 0 ? with : null));
        }

        return done;
    }

    private static double Total(IEnumerable<Item> chosen) => Share(chosen).Sum(x => x.Item.Passive ? 0 : x.Own * Cost(x.Item.Mission).PerUnit);

    /// <summary>The minutes a step adds to what is chosen.</summary>
    private static double Extra(Item x, IEnumerable<Item> chosen)
    {
        List<Item> near = chosen.Where(y => y.Group == x.Group).ToList();
        return Total(near.Append(x)) - Total(near);
    }

    /// <summary>The lines of the plan in the order it works: as chosen, and what has a fixed time where the clock gets there; what needs no fight of its own stands behind the line that brings it.</summary>
    private static List<PlanRow> Lines(List<Item> chosen, DateTime now)
    {
        List<(Item Item, int Own, Item? With)> shared = Share(chosen);
        PlanRow Row(Item x, double minutes, Item? with) =>
            new(x.Mission, x.Step, x.Count, chosen.Where(y => y.Mission.Id == x.Mission.Id).Sum(y => y.Step.Points), minutes, x.Passive, PlanState.Plan, with is null ? x.When : with.When, With: with is not null);
        List<PlanRow> own = chosen.Select(x => shared.Find(s => s.Item == x)).Where(s => s.Item is not null && s.With is null).Select(s => Row(s.Item, s.Item.Passive ? 0 : s.Own * Cost(s.Item.Mission).PerUnit, null)).ToList();
        var free = new Queue<PlanRow>(own.Where(r => r.When is null));
        var timed = new Queue<PlanRow>(own.Where(r => r.When is not null).OrderBy(r => r.When));
        var lines = new List<PlanRow>();
        DateTime clock = now;
        while (free.Count + timed.Count > 0)
        {
            PlanRow line = timed.Count > 0 && (free.Count == 0 || timed.Peek().When < clock.AddMinutes(free.Peek().Minutes)) ? timed.Dequeue() : free.Dequeue();
            clock = (line.When > clock ? line.When.Value : clock).AddMinutes(line.Minutes);
            lines.Add(line);
            lines.AddRange(shared.Where(s => s.With?.Mission.Id == line.Mission.Id).Select(s => Row(s.Item, 0, s.With)));
        }

        return lines;
    }

    // ---------------------------------------------------------------- what comes before the reset

    /// <summary>Whether a step that needs <paramref name="need"/> more of the counter can be done before the reset: the bosses the game's list gives times for, the siege's days.</summary>
    private static (bool Ok, DateTime? When, string Why) Gate(SeasonMission mission, int need, DateTime now, DateTime reset, Func<int, BossStatus?> boss)
    {
        if (mission.Kind == "KillNpc" && mission.Npcs.Count > 0)
        {
            var listed = mission.Npcs.Select(n => boss(n)).Where(s => s is not null).Select(s => s!).ToList();
            if (listed.Count == 0)
            {
                return (true, null, "");
            }

            var times = new List<DateTime>();
            DateTime? late = null;
            int unknown = 0;
            foreach (BossStatus s in listed)
            {
                if (s.Phase is BossPhase.Unknown or BossPhase.Fixed)
                {
                    unknown++;
                }
                else if (s.Phase == BossPhase.Now)
                {
                    times.Add(now);
                }
                else if (s.Phase == BossPhase.Respawn && s.At is { } at)
                {
                    if (at < reset)
                    {
                        times.Add(at);
                    }
                    else if (late is null || at < late)
                    {
                        late = at;
                    }
                }
            }

            times.Sort();
            if (times.Count >= need)
            {
                DateTime when = times[need - 1];
                return (true, when <= now.AddMinutes(1) ? null : when, "");
            }

            if (times.Count > 0)
            {
                return (false, null, "rare");
            }

            // a target the list says nothing about may come in time: only when every target is known to come late is the step out of reach
            return unknown == 0 && late is { } l ? (false, l, "late") : (false, null, "unknown");
        }

        if (mission.Event is { } key && Aion2Missions.EventOf(key) is { } ev && ev.Days.Count > 0)
        {
            var occurrences = new List<DateTime>();
            DateTime? after = null;
            for (int d = 0; d <= 14; d++)
            {
                DateTime day = now.Date.AddDays(d);
                if (!ev.Days.Contains((int)day.DayOfWeek))
                {
                    continue;
                }

                DateTime occurrence = day + TimeSpan.FromHours(ev.At.Count > 0 ? ev.At[0] : 0);
                if (occurrence.AddMinutes(60) <= now)
                {
                    continue;
                }

                if (occurrence < reset)
                {
                    occurrences.Add(occurrence);
                }
                else
                {
                    after ??= occurrence;
                }
            }

            if (occurrences.Count >= need)
            {
                DateTime when = occurrences[need - 1];
                return (true, when <= now ? null : when, "");
            }

            return occurrences.Count > 0 ? (false, null, "rare") : (false, after, "late");
        }

        return (true, null, "");
    }
}
