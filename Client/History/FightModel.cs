using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using AionDPS.Combat.Sources;

namespace AionDPS.History;

/// <summary>What is looked at in a fight: who dealt, who healed, who took.</summary>
public enum FightMode
{
    Damage,
    Heal,
    Taken,
}

/// <summary>What a player can be the best of in a fight.</summary>
public enum FightFeat
{
    Damage,
    Healing,
    StrongestHit,
    BackHits,
    CritRate,
    PerfectHits,
    DoubleHits,
    MultiHits,
    Hits,
}

/// <summary>The feat a player is shown with: the first of the list they are the best of, else the one with their best place.</summary>
public sealed record FightMedal(FightFeat Feat, int Place);

/// <summary>How a player's (or a skill's) hits landed, in percent: crits of the hits that are no ticks, the others of the hits whose frame said how they landed.</summary>
public sealed record FightRates(int Hits, int Known, double Crit, double Back, double Front, double Perfect, double Double, double Multi, double Parry)
{
    public static FightRates Of(IReadOnlyList<DamageEvent> events)
    {
        List<DamageEvent> hits = events.Where(e => !e.IsTick).ToList();
        HitKindCounts kinds = HitKindCounts.Of(hits);
        return new FightRates(hits.Count, kinds.Known, hits.Count > 0 ? 100.0 * hits.Count(e => e.IsCritical) / hits.Count : 0, kinds.Rate(kinds.Back), kinds.Rate(kinds.Front),
            kinds.Rate(kinds.Perfect), kinds.Rate(kinds.Double), kinds.Rate(kinds.Multi), kinds.Rate(kinds.Parry));
    }
}

/// <summary>A death in a fight: seconds from its start until the player was back (or the fight over), and what did it (skill 0: not known).</summary>
public sealed record FightDeath(int PlayerId, double At, double Until, int KillerId, int SkillId, long Amount);

/// <summary>One player in a fight or a whole run.</summary>
public sealed class FightPlayer
{
    internal FightPlayer(int id, string name, string className, bool isYou, List<DamageEvent> hits, List<DamageEvent> heals, List<DamageEvent> blows, List<FightDeath> deaths)
    {
        (Id, Name, ClassName, IsYou, Hits, Heals, Blows, Deaths) = (id, name, className, isYou, hits, heals, blows, deaths);
        Damage = hits.Sum(h => h.Amount);
        Healing = heals.Sum(h => h.Amount);
        Taken = blows.Sum(h => h.Amount);
        Rates = FightRates.Of(hits);
        Strongest = hits.Count > 0 ? hits.MaxBy(h => h.Amount) : null;
    }

    public int Id { get; }

    public string Name { get; }

    public string ClassName { get; }

    public bool IsYou { get; }

    /// <summary>The hits that count, oldest first: the ones on the boss, in a whole run all on monsters.</summary>
    public IReadOnlyList<DamageEvent> Hits { get; }

    public IReadOnlyList<DamageEvent> Heals { get; }

    /// <summary>What hit the player (from monsters, not from players).</summary>
    public IReadOnlyList<DamageEvent> Blows { get; }

    public IReadOnlyList<FightDeath> Deaths { get; }

    public double DeadSeconds => Deaths.Sum(d => Math.Max(0, d.Until - d.At));

    public long Damage { get; }

    public long Healing { get; }

    public long Taken { get; }

    public FightRates Rates { get; }

    public DamageEvent? Strongest { get; }

    /// <summary>1 = the most damage.</summary>
    public int Rank { get; internal set; }

    public FightMedal Medal { get; internal set; } = new(FightFeat.Damage, 1);

    public IReadOnlyList<DamageEvent> Events(FightMode mode) => mode switch { FightMode.Heal => Heals, FightMode.Taken => Blows, _ => Hits };

    public long Amount(FightMode mode) => mode switch { FightMode.Heal => Healing, FightMode.Taken => Taken, _ => Damage };

    /// <summary>The amount over the whole span from the own first to the own last event, pauses included (for damage the iDPS, see <see cref="DpsCalculator"/>); 0 with a single moment.</summary>
    public double PerSecond(FightMode mode)
    {
        IReadOnlyList<DamageEvent> events = Events(mode);
        double span = events.Count > 1 ? (events[^1].Timestamp - events[0].Timestamp).TotalSeconds : 0;
        return span > 0 ? Amount(mode) / span : 0;
    }

    internal double Feat(FightFeat feat) => feat switch
    {
        FightFeat.Healing => Healing,
        FightFeat.StrongestHit => Strongest?.Amount ?? 0,
        FightFeat.BackHits => Rates.Back,
        FightFeat.CritRate => Rates.Crit,
        FightFeat.PerfectHits => Rates.Perfect,
        FightFeat.DoubleHits => Rates.Double,
        FightFeat.MultiHits => Rates.Multi,
        FightFeat.Hits => Rates.Hits,
        _ => Damage,
    };
}

/// <summary>What the plausibility check says about a boss fight in one line.</summary>
public enum FightCheckKind
{
    /// <summary>The server sent no hit points of the boss.</summary>
    None,
    Counted,

    /// <summary>The boss lost much more than was in sight: the rest of the fight happened too far away.</summary>
    PartlySeen,

    /// <summary>More damage counted than the boss lost.</summary>
    TooMuch,
}

/// <summary>
/// One boss fight of a stay, or the whole stay (<see cref="Boss"/> null), worked out for the page "fights": who did what, when the boss had how much life, when he was out of sight or
/// staggered. Pure: everything comes from the stay and its extra data, so a test can run it. The parts that take longer (<see cref="PressesOf"/>, the effects) are made when they are asked for.
/// </summary>
public sealed class FightModel
{
    /// <summary>No hit points and no hits for longer than this: the group was out of sight.</summary>
    private const double GapSeconds = 20;

    private readonly Dictionary<int, IReadOnlyList<SkillPress>> _presses = new();
    private readonly HashSet<int> _playerIds;

    public SessionInfo Stay { get; }

    public BossAttempt? Boss { get; }

    public bool IsRun => Boss is null;

    public FightExtras? Extras { get; }

    public DateTime Start { get; }

    public DateTime End { get; }

    public double Seconds => Math.Max(1, (End - Start).TotalSeconds);

    /// <summary>Most damage first.</summary>
    public IReadOnlyList<FightPlayer> Players { get; }

    /// <summary>The order the page offers the players in: yourself first, then by damage.</summary>
    public IReadOnlyList<FightPlayer> Order { get; }

    public FightPlayer? You => Players.FirstOrDefault(p => p.IsYou);

    /// <summary>The damage of the group that counts here.</summary>
    public long Damage { get; }

    /// <summary>The deaths of the players of the stay in this time, oldest first.</summary>
    public IReadOnlyList<FightDeath> Deaths { get; }

    /// <summary>What the boss had left, in percent, as the game sent it: from the start to the end, oldest first. Empty for a whole run and where the hit points are not known.</summary>
    public IReadOnlyList<(double At, double Percent)> Life { get; }

    /// <summary>When the group was too far away to be seen.</summary>
    public IReadOnlyList<(double Start, double End)> Gaps { get; }

    /// <summary>When the boss was staggered (the moment the bar broke; it lasts <see cref="StaggerSeconds"/>).</summary>
    public IReadOnlyList<double> Staggers { get; }

    public const double StaggerSeconds = 5;

    /// <summary>The boss fights of a run (a fight: itself).</summary>
    public IReadOnlyList<BossAttempt> Fights { get; }

    public FightModel(SessionInfo stay, BossAttempt? boss, FightExtras? extras, IReadOnlyList<DeathRecord>? deaths, int? you)
    {
        (Stay, Boss, Extras) = (stay, boss, extras);
        IReadOnlyList<DamageEvent> all = stay.Data.Events;
        // the ids a class is known for are the players; a file of the plain meter session has no classes, then everyone who did something counts
        bool known = stay.Classes.Count > 0;
        _playerIds = known ? stay.Classes.Keys.ToHashSet() : all.Select(e => e.SourceObjectId).Distinct().ToHashSet();
        if (boss is not null)
        {
            (Start, End) = (boss.Start, boss.End);
        }
        else
        {
            List<DateTime> struck = all.Where(e => !e.IsHeal).Select(e => e.Timestamp).ToList();
            (Start, End) = struck.Count > 0 ? (struck.Min(), struck.Max()) : (stay.Start, stay.End ?? stay.Start);
        }

        Fights = boss is not null ? new[] { boss } : SessionAnalyzer.Analyze(stay).Attempts.OrderBy(a => a.Start).ToList();
        var hits = new Dictionary<int, List<DamageEvent>>();
        var heals = new Dictionary<int, List<DamageEvent>>();
        var blows = new Dictionary<int, List<DamageEvent>>();
        static void Put(Dictionary<int, List<DamageEvent>> into, int id, DamageEvent e)
        {
            if (!into.TryGetValue(id, out List<DamageEvent>? list))
            {
                into[id] = list = new List<DamageEvent>();
            }

            list.Add(e);
        }

        // in an arena and in the Abyss Outland the hits on players are the fight (30 December 2026: a round of the Outland showed the hits on chests and monsters alone, and nothing for yourself);
        // the game's own zone damage is written on the players there and is nobody's
        bool battle = boss is null && Aion2.Protocol.Aion2Zones.IsPlayerBattle(stay.ZoneId);
        foreach (DamageEvent e in all)
        {
            if (e.Timestamp < Start || e.Timestamp > End)
            {
                continue;
            }

            bool from = _playerIds.Contains(e.SourceObjectId), to = _playerIds.Contains(e.TargetObjectId);
            if (e.IsHeal)
            {
                if (from)
                {
                    Put(heals, e.SourceObjectId, e);
                }

                continue;
            }

            if (from && (boss is not null ? e.TargetObjectId == boss.TargetId : battle ? !IsZoneDamage(e) : !to || !known))
            {
                Put(hits, e.SourceObjectId, e);
            }

            if (to && (!from || battle) && !(battle && IsZoneDamage(e)))
            {
                Put(blows, e.TargetObjectId, e);
            }
        }

        Deaths = DeathsOf(stay, deaths ?? Array.Empty<DeathRecord>(), blows);
        List<DamageEvent> none = new();
        var players = _playerIds.Where(id => hits.ContainsKey(id) || heals.ContainsKey(id) || Deaths.Any(d => d.PlayerId == id))
            .Select(id => new FightPlayer(id, stay.Names.GetValueOrDefault(id) ?? $"0x{id:X8}", stay.Classes.GetValueOrDefault(id) ?? "", id == you,
                Ordered(hits.GetValueOrDefault(id) ?? none), Ordered(heals.GetValueOrDefault(id) ?? none), Ordered(blows.GetValueOrDefault(id) ?? none),
                Deaths.Where(d => d.PlayerId == id).ToList()))
            .OrderByDescending(p => p.Damage).ThenByDescending(p => p.Healing).ThenBy(p => p.Name, StringComparer.Ordinal).ToList();
        for (int i = 0; i < players.Count; i++)
        {
            players[i].Rank = i + 1;
        }

        Players = players;
        Order = players.OrderByDescending(p => p.IsYou).ToList();
        Damage = players.Sum(p => p.Damage);
        GiveMedals(players);
        Life = boss is null ? Array.Empty<(double, double)>() : LifeOf(boss);
        Gaps = GapsOf();
        var bosses = Fights.Select(f => f.TargetId).ToHashSet();
        Staggers = (extras?.Staggers ?? Array.Empty<StaggerEvent>()).Where(s => s.Broke && bosses.Contains(s.Entity) && s.At >= Start && s.At <= End)
            .Select(s => (s.At - Start).TotalSeconds).OrderBy(t => t).ToList();
    }

    /// <summary>The Outland's own blows (skills 5002001 to 5002003, of the type System in the client's table: millions of damage on everyone at once, written on a player).</summary>
    private static bool IsZoneDamage(DamageEvent e) => e.SkillId is >= 5002000 and <= 5002003;

    private static List<DamageEvent> Ordered(List<DamageEvent> events)
    {
        for (int i = 1; i < events.Count; i++)
        {
            if (events[i].Timestamp < events[i - 1].Timestamp)
            {
                return events.OrderBy(e => e.Timestamp).ToList();
            }
        }

        return events;
    }

    public bool IsPlayer(int id) => _playerIds.Contains(id);

    public FightPlayer? Find(int id) => Players.FirstOrDefault(p => p.Id == id);

    public FightPlayer? Find(string? name) => name is null ? null : Players.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The group's amount of a mode.</summary>
    public long Amount(FightMode mode) => Players.Sum(p => p.Amount(mode));

    /// <summary>The player's share of the group's amount, in percent.</summary>
    public double Share(FightPlayer player, FightMode mode) => Amount(mode) is > 0 and long all ? 100.0 * player.Amount(mode) / all : 0;

    /// <summary>The players of a mode, the most first; who did nothing of it comes last.</summary>
    public IReadOnlyList<FightPlayer> Ranked(FightMode mode) => mode == FightMode.Damage ? Players : Players.OrderByDescending(p => p.Amount(mode)).ThenBy(p => p.Rank).ToList();

    /// <summary>The events of a stay that belong to a boss: his attempt's time, and in damage mode only the hits on him. No boss: all of them.</summary>
    public static IReadOnlyList<DamageEvent> ScopedEvents(SessionInfo session, BossAttempt? boss, FightMode mode) => boss is null
        ? session.Data.Events
        : session.Data.Events.Where(ev => ev.Timestamp >= boss.Start && ev.Timestamp <= boss.End && (mode != FightMode.Damage || ev.TargetObjectId == boss.TargetId)).ToList();

    // ---- deaths ------------------------------------------------------------------------------------------------------------------------------------

    private List<FightDeath> DeathsOf(SessionInfo stay, IReadOnlyList<DeathRecord> records, Dictionary<int, List<DamageEvent>> blows)
    {
        var found = new List<FightDeath>();
        foreach (DeathRecord d in records.Where(d => _playerIds.Contains(d.Entity) && d.At >= Start && d.At <= End).OrderBy(d => d.At))
        {
            DateTime back = d.RevivedAt is { } revived && revived < End ? revived : End;
            // the game names the killer and the skill in the frame that follows the last hit; without it the last hit before the death did it
            KillEvent kill = stay.Kills.FirstOrDefault(k => k.VictimObjectId == d.Entity && Math.Abs((k.Timestamp - d.At).TotalSeconds) < 1.5);
            List<DamageEvent> before = (blows.GetValueOrDefault(d.Entity) ?? new List<DamageEvent>())
                .Where(h => h.Timestamp <= d.At.AddSeconds(0.3) && h.Timestamp >= d.At - Combat.Deaths.BlowWindow).ToList();
            DamageEvent? blow = before.Where(h => kill.SkillId != 0 && h.SkillId == kill.SkillId).Cast<DamageEvent?>().LastOrDefault() ?? before.Cast<DamageEvent?>().LastOrDefault();
            found.Add(new FightDeath(d.Entity, (d.At - Start).TotalSeconds, (back - Start).TotalSeconds, blow?.SourceObjectId ?? kill.KillerObjectId ?? 0,
                blow?.SkillId ?? kill.SkillId, blow?.Amount ?? 0));
        }

        return found;
    }

    // ---- medals ------------------------------------------------------------------------------------------------------------------------------------

    private static void GiveMedals(List<FightPlayer> players)
    {
        FightFeat[] feats = Enum.GetValues<FightFeat>();
        var taken = new HashSet<FightPlayer>();
        foreach (FightFeat feat in feats)
        {
            if (players.MaxBy(p => p.Feat(feat)) is { } best && best.Feat(feat) > 0 && taken.Add(best))
            {
                best.Medal = new FightMedal(feat, 1);
            }
        }

        foreach (FightPlayer player in players.Where(p => !taken.Contains(p)))
        {
            player.Medal = feats.Skip(1).Where(f => player.Feat(f) > 0).Select(f => new FightMedal(f, 1 + players.Count(p => p.Feat(f) > player.Feat(f))))
                .DefaultIfEmpty(new FightMedal(FightFeat.Damage, player.Rank)).MinBy(m => m.Place)!;
        }
    }

    // ---- the boss's life --------------------------------------------------------------------------------------------------------------------------

    private List<(double, double)> LifeOf(BossAttempt boss)
    {
        var points = new List<(double At, double Percent)>();
        foreach (HpSeries series in (Extras?.Hp ?? Array.Empty<HpSeries>()).Where(h => h.Entity == boss.TargetId))
        {
            for (int i = 0; i < series.T.Length; i++)
            {
                points.Add(((series.Start.AddMilliseconds(series.T[i]) - Start).TotalSeconds, series.Permille[i] / 10.0));
            }
        }

        if (points.Count == 0 && Stay.Hp.TryGetValue(boss.TargetId, out TargetHp? hp) && hp.Highest > 0)
        {
            points.AddRange(hp.Samples.Select(s => ((s.At - Start).TotalSeconds, 100.0 * s.Hp / hp.Highest)));
        }

        double end = Seconds;
        points = points.Where(p => p.At >= -0.5 && p.At <= end + 0.5).OrderBy(p => p.At).ToList();
        for (int i = 1; i < points.Count; i++)
        {
            if (points[i].Percent > points[i - 1].Percent + 15)
            {
                points.RemoveRange(i, points.Count - i); // back to full: this attempt was over
                break;
            }
        }

        if (points.Count == 0)
        {
            return points;
        }

        double first = points[0].Percent, last = points[^1].Percent;
        points = points.Where(p => p.At > 0 && p.At < end).ToList();
        points.Insert(0, (0, first));
        points.Add((end, boss.Killed ? 0 : last));
        return points;
    }

    /// <summary>What the boss had left at a second of the fight, in percent; null where his life is not known.</summary>
    public double? LifeAt(double at)
    {
        if (Life.Count == 0)
        {
            return null;
        }

        for (int i = 1; i < Life.Count; i++)
        {
            if (at <= Life[i].At)
            {
                (double At, double Percent) a = Life[i - 1], b = Life[i];
                return a.Percent + (b.Percent - a.Percent) * Math.Clamp((at - a.At) / Math.Max(0.01, b.At - a.At), 0, 1);
            }
        }

        return Life[^1].Percent;
    }

    private List<(double, double)> GapsOf()
    {
        var gaps = new List<(double, double)>();
        if (Boss is null || Life.Count == 0)
        {
            return gaps;
        }

        double[] hits = Players.SelectMany(p => p.Hits).Select(h => (h.Timestamp - Start).TotalSeconds).OrderBy(t => t).ToArray();
        for (int i = 1; i < Life.Count; i++)
        {
            double from = Life[i - 1].At, to = Life[i].At;
            if (to - from > GapSeconds && !hits.Any(t => t > from + 4 && t < to - 4))
            {
                gaps.Add((from, to));
            }
        }

        return gaps;
    }

    // ---- the check --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>The damage that was counted against the hit points the boss lost, in percent, and what that means.</summary>
    public static (FightCheckKind Kind, double Percent) CheckOf(BossAttempt boss)
    {
        if (boss.Check is not { Lost: > 0, Highest: > 0 } check)
        {
            return (FightCheckKind.None, 0);
        }

        double seen = 100.0 * check.Lost / check.Highest;
        if (check.Verdict == HpCheckVerdict.Excess || check.OverFullHealth)
        {
            return (FightCheckKind.TooMuch, 100 * check.Ratio);
        }

        return boss.Killed && seen < 95 ? (FightCheckKind.PartlySeen, seen) : (FightCheckKind.Counted, Math.Min(100, 100 * check.Ratio));
    }

    // ---- one player in detail ---------------------------------------------------------------------------------------------------------------------

    /// <summary>The player's real uses of skills (see <see cref="SkillPresses"/>).</summary>
    public IReadOnlyList<SkillPress> PressesOf(FightPlayer player)
    {
        if (!_presses.TryGetValue(player.Id, out IReadOnlyList<SkillPress>? list))
        {
            _presses[player.Id] = list = Extras is null ? Array.Empty<SkillPress>() : SkillPresses.Of(Extras.Uses, player.Id, Start, End, player.Hits);
        }

        return list;
    }

    /// <summary>When the player was at a boss: from the own first hit on him to the last one (a run has one stretch per boss fight).</summary>
    public IReadOnlyList<(double Start, double End)> PresenceOf(FightPlayer player)
    {
        var present = new List<(double, double)>();
        foreach (BossAttempt fight in Fights)
        {
            DamageEvent first = default, last = default;
            bool any = false;
            foreach (DamageEvent h in player.Hits)
            {
                if (h.TargetObjectId == fight.TargetId && h.Timestamp >= fight.Start && h.Timestamp <= fight.End)
                {
                    (first, last, any) = (any ? first : h, h, true);
                }
            }

            if (any)
            {
                present.Add(((first.Timestamp - Start).TotalSeconds, (last.Timestamp - Start).TotalSeconds));
            }
        }

        return present;
    }

    public List<(double Start, double End)> PausesOf(FightPlayer player) =>
        SkillPresses.Pauses(PressesOf(player), PresenceOf(player), player.Deaths.Select(d => (d.At, d.Until)).Concat(Gaps).ToList());

    public List<EffectRow> BuffsOf(FightPlayer player) => Extras is null ? new List<EffectRow>() : FightEffects.Buffs(Extras, player.Id, _playerIds, Start, End);

    public List<EffectRow> DebuffsOf(FightPlayer player) => Extras is null ? new List<EffectRow>() : FightEffects.Debuffs(Extras, player.Id, _playerIds, Start, End);

    public List<EffectRow> OnBoss() => Extras is null || Boss is null ? new List<EffectRow>() : FightEffects.OnBoss(Extras, Boss.TargetId, _playerIds, Start, End);

    /// <summary>Damage per second over the fight, one value per <paramref name="step"/> seconds, each the average of the last <paramref name="window"/> seconds. No player: the whole group.</summary>
    public double[] Course(FightPlayer? player, double window = 5, double step = 1, FightMode mode = FightMode.Damage)
    {
        var bins = new double[(int)(Seconds / step) + 2];
        foreach (DamageEvent h in player is null ? Players.SelectMany(p => p.Events(mode)) : player.Events(mode))
        {
            bins[Math.Clamp((int)((h.Timestamp - Start).TotalSeconds / step), 0, bins.Length - 1)] += h.Amount;
        }

        int wide = Math.Max(1, (int)(window / step));
        var course = new double[bins.Length];
        double sum = 0;
        for (int i = 0; i < bins.Length; i++)
        {
            sum += bins[i] - (i >= wide ? bins[i - wide] : 0);
            course[i] = Math.Max(0, sum) / (Math.Min(wide, i + 1) * step);
        }

        return course;
    }
}
