using AionDPS.Aion2.Protocol;

namespace AionDPS.History;

/// <summary>A best time: how long, when it was and in which run (the start of its stay).</summary>
public sealed record FightRecord(TimeSpan Time, DateTime At, DateTime RunStart);

/// <summary>
/// The group's best times over the whole history (<see cref="FightHistory.All"/>): per boss the shortest fight that was won, per instance the shortest run with every boss. Pure, so a test can run it.
/// </summary>
public sealed class FightRecords
{
    /// <summary>A fight counts when the damage that was seen is about what the boss has: one joined halfway or fought out of sight looks short and is none.</summary>
    private const double Least = 0.92, Most = 1.15;

    private readonly Dictionary<(int Zone, string Boss), List<(AttemptRecord Fight, StayRecord Stay)>> _won = new();
    private readonly Dictionary<int, List<(StayRecord Stay, HashSet<string> Won)>> _runs = new();
    private readonly Dictionary<int, List<string>> _bosses = new();

    public static FightRecords Empty { get; } = new(Array.Empty<StayRecord>());

    public FightRecords(IEnumerable<StayRecord> stays)
    {
        var order = new Dictionary<(int, string), (double Sum, int Count)>();
        foreach (StayRecord stay in stays)
        {
            var won = new HashSet<string>(StringComparer.Ordinal);
            int place = 0;
            foreach (AttemptRecord a in stay.Attempts.Where(a => Aion2BossCatalog.Knows(a.Boss)).OrderBy(a => a.Start))
            {
                (int, string) key = (stay.ZoneId, a.Boss);
                (double sum, int count) = order.GetValueOrDefault(key);
                order[key] = (sum + place++, count + 1);
                if (!a.Killed)
                {
                    continue;
                }

                won.Add(a.Boss);
                if (!_won.TryGetValue(key, out var list))
                {
                    _won[key] = list = new();
                }

                list.Add((a, stay));
            }

            if (stay.Kind == SessionKind.Instance && won.Count > 1)
            {
                if (!_runs.TryGetValue(stay.ZoneId, out var runs))
                {
                    _runs[stay.ZoneId] = runs = new();
                }

                runs.Add((stay, won));
            }
        }

        foreach (var zone in order.GroupBy(o => o.Key.Item1))
        {
            _bosses[zone.Key] = zone.OrderBy(o => o.Value.Sum / o.Value.Count).ThenBy(o => o.Key.Item2, StringComparer.Ordinal).Select(o => o.Key.Item2).ToList();
        }
    }

    /// <summary>The bosses fought in a map or instance, in the order they usually come.</summary>
    public IReadOnlyList<string> BossesOf(int zoneId) => _bosses.GetValueOrDefault(zoneId) ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>The shortest fight won against a boss with these hit points (a boss of the same name can come in several strengths); null when there is none or his hit points are not known.</summary>
    public FightRecord? OfBoss(int zoneId, string boss, long hitPoints)
    {
        if (hitPoints <= 0 || !_won.TryGetValue((zoneId, boss), out var fights))
        {
            return null;
        }

        var same = fights.Where(f => f.Fight.Counted >= hitPoints * Least && f.Fight.Counted <= hitPoints * Most).ToList();
        return same.Count == 0 ? null : same.MinBy(f => f.Fight.Duration) is var best ? new FightRecord(best.Fight.Duration, best.Fight.Start, best.Stay.Start) : null;
    }

    /// <summary>How many fights won against this boss there are to compare with.</summary>
    public int CountOf(int zoneId, string boss, long hitPoints) =>
        hitPoints > 0 && _won.TryGetValue((zoneId, boss), out var fights) ? fights.Count(f => f.Fight.Counted >= hitPoints * Least && f.Fight.Counted <= hitPoints * Most) : 0;

    /// <summary>The shortest run of an instance in which all its bosses were beaten; null for an instance with a single boss or without a complete run.</summary>
    public FightRecord? OfRun(int zoneId)
    {
        if (!_runs.TryGetValue(zoneId, out var runs))
        {
            return null;
        }

        int all = BossesOf(zoneId).Count;
        var complete = runs.Where(r => r.Won.Count >= all).Select(r => r.Stay).ToList();
        return complete.MinBy(s => s.End - s.Start) is { } best ? new FightRecord(best.End - best.Start, best.Start, best.Start) : null;
    }

    /// <summary>What a boss's hit points are for the comparison: what the server said, else what a won fight counted.</summary>
    public static long HitPointsOf(BossAttempt fight) => fight.Check is { Highest: > 0 } check ? check.Highest : fight.Killed ? fight.Counted : 0;
}
