using AionDPS.Aion2.Protocol;
using AionDPS.Combat;

namespace AionDPS.History;

/// <summary>A player of a stay as the fight list shows them.</summary>
public sealed record FightGuest(int Id, string Name, string ClassName, bool IsYou);

/// <summary>One stay in the fight list: its boss fights in the order they were fought, who was there and how often somebody died.</summary>
public sealed class FightRow
{
    private FightRow(SessionInfo stay, IReadOnlyList<BossAttempt> fights, IReadOnlyList<BossAttempt> others, IReadOnlyList<FightGuest> group, int? deaths)
    {
        (Stay, Fights, Others, Group, Deaths, Events, Named) = (stay, fights, others, group, deaths, stay.Data.Events.Count, stay.Names.Count);
        Bosses = fights.Select(f => f.Name).Distinct(StringComparer.Ordinal).ToList();
        Beaten = fights.Where(f => f.Killed).Select(f => f.Name).Distinct(StringComparer.Ordinal).Count();
    }

    public SessionInfo Stay { get; }

    /// <summary>The fights against bosses. An instance without a boss of the table shows every longer fight instead; a map shows bosses only.</summary>
    public IReadOnlyList<BossAttempt> Fights { get; }

    /// <summary>The longer fights with other monsters, when there are bosses too.</summary>
    public IReadOnlyList<BossAttempt> Others { get; }

    /// <summary>Who fought the bosses: yourself first, then by class.</summary>
    public IReadOnlyList<FightGuest> Group { get; }

    /// <summary>How often a player of the group died in the stay; null while that is not known.</summary>
    public int? Deaths { get; }

    /// <summary>The different bosses in the order they were fought.</summary>
    public IReadOnlyList<string> Bosses { get; }

    /// <summary>How many of them were beaten.</summary>
    public int Beaten { get; }

    /// <summary>How much of the stay the row was made from: a running one grows.</summary>
    public int Events { get; }

    public int Named { get; }

    public bool IsCurrent => Events == Stay.Data.Events.Count && Named == Stay.Names.Count;

    public static FightRow Of(SessionInfo stay, IReadOnlyList<DeathRecord>? deaths, int? you)
    {
        List<BossAttempt> all = SessionAnalyzer.Analyze(stay).Attempts.OrderBy(a => a.Start).ToList();
        List<BossAttempt> bosses = all.Where(a => Aion2BossCatalog.Knows(a.Name)).ToList();
        if (bosses.Count == 0 && stay.Kind == SessionKind.Instance)
        {
            bosses = all;
        }

        var there = new HashSet<int>();
        if (bosses.Count > 0)
        {
            var spans = bosses.GroupBy(b => b.TargetId).ToDictionary(g => g.Key, g => g.Select(b => (b.Start, b.End)).ToList());
            foreach (DamageEvent e in stay.Data.Events)
            {
                if (!e.IsHeal && !there.Contains(e.SourceObjectId) && stay.Classes.ContainsKey(e.SourceObjectId) && spans.TryGetValue(e.TargetObjectId, out var span)
                    && span.Any(s => e.Timestamp >= s.Start && e.Timestamp <= s.End))
                {
                    there.Add(e.SourceObjectId);
                }
            }
        }

        List<FightGuest> group = there.Select(id => new FightGuest(id, stay.Names.GetValueOrDefault(id) ?? "", stay.Classes[id], id == you))
            .OrderByDescending(p => p.IsYou).ThenBy(p => p.ClassName, StringComparer.Ordinal).ThenBy(p => p.Name, StringComparer.Ordinal).ToList();
        return new FightRow(stay, bosses, all.Except(bosses).ToList(), group, deaths?.Count(d => there.Contains(d.Entity)));
    }

    /// <summary>Which player of a stay is the one at this PC: what the recording says, else whose cooldowns the game sent (it does so for the own character only), else one of the own characters by name.</summary>
    public static int? OwnIdOf(SessionInfo stay, IReadOnlyCollection<string> own)
    {
        if (stay.OwnId is { } id)
        {
            return id;
        }

        if (stay.Extras?.Cooldowns is { Count: > 0 } marks && stay.Classes.ContainsKey(marks[0].Actor))
        {
            return marks[0].Actor;
        }

        foreach ((int key, string name) in stay.Names)
        {
            if (stay.Classes.ContainsKey(key) && own.Contains(name))
            {
                return key;
            }
        }

        return null;
    }
}

/// <summary>The stays of a day that belong together in the fight list: the visits of one instance (or map with a boss), the newest first; a stay without a boss fight stands alone.</summary>
public sealed class FightGroup
{
    /// <summary>More bosses than this do not fit beside each other.</summary>
    public const int MostColumns = 5;

    public FightGroup(IReadOnlyList<FightRow> rows, IReadOnlyList<string> columns) => (Rows, Columns) = (rows, columns);

    public IReadOnlyList<FightRow> Rows { get; }

    /// <summary>The bosses that have a column of their own; none: the visits had different ones, each row shows its own one after the other.</summary>
    public IReadOnlyList<string> Columns { get; }

    public int ZoneId => Rows[0].Stay.ZoneId;

    public bool HasBosses => Rows[0].Fights.Count > 0;

    /// <summary>How many bosses there were to beat in a visit.</summary>
    public int BossesOf(FightRow row) => Columns.Count > 0 && row.Stay.Kind == SessionKind.Instance ? Columns.Count : row.Bosses.Count;

    /// <summary>Puts the rows of a day into groups, the one with the newest visit first.</summary>
    public static List<FightGroup> Of(IEnumerable<FightRow> rows, FightRecords records)
    {
        List<FightRow> all = rows.OrderByDescending(r => r.Stay.Start).ToList();
        var groups = all.Where(r => r.Fights.Count == 0).Select(r => new FightGroup(new[] { r }, Array.Empty<string>())).ToList();
        foreach (var zone in all.Where(r => r.Fights.Count > 0).GroupBy(r => r.Stay.ZoneId))
        {
            List<FightRow> visits = zone.ToList();
            groups.Add(new FightGroup(visits, ColumnsOf(visits, records)));
        }

        return groups.OrderByDescending(g => g.Rows[0].Stay.Start).ToList();
    }

    private static IReadOnlyList<string> ColumnsOf(List<FightRow> visits, FightRecords records)
    {
        int zone = visits[0].Stay.ZoneId;
        List<string> seen = visits.SelectMany(r => r.Bosses).Distinct(StringComparer.Ordinal).ToList();
        List<string> all = visits[0].Stay.Kind == SessionKind.Instance ? records.UsualBossesOf(zone).Union(seen, StringComparer.Ordinal).ToList() : seen;
        if (all.Count > MostColumns)
        {
            all = seen;
        }

        if (all.Count > MostColumns)
        {
            return Array.Empty<string>();
        }

        // in the order they usually come; one the history does not know yet by its place in the visits of the day
        List<string> usual = records.BossesOf(zone).ToList();
        double Place(string boss)
        {
            int at = usual.IndexOf(boss);
            return at >= 0 ? at : visits.Where(r => r.Bosses.Contains(boss)).Average(r => r.Bosses.ToList().IndexOf(boss) + 0.5);
        }

        return all.OrderBy(Place).ToList();
    }
}
