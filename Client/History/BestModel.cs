using System.Globalization;
using System.Text.RegularExpressions;

namespace AionDPS.History;

/// <summary>What a record is measured by.</summary>
public enum BestMeasure { Idps, Damage }

/// <summary>The whole fights of a character against one boss on one step, oldest first (at least one), and the records in them.</summary>
public sealed record BossRecord(BossKind Kind, List<StoredFight> Fights)
{
    public StoredFight Last => Fights[^1];

    /// <summary>The record; of equal fights the first.</summary>
    public StoredFight Best(BestMeasure by) => Fights.MaxBy(f => f.Value(by))!;

    /// <summary>The record is from this time on and beat an earlier fight (the first fight ever beat nothing).</summary>
    public bool NewSince(DateTime since, BestMeasure by) => Best(by) is var best && best != Fights[0] && best.Fight.Start >= since;
}

/// <summary>One boss as it stands on the page: on one step, or a Nightmare boss with all steps fought (lowest first).</summary>
public sealed record BossTile(List<BossRecord> Steps)
{
    /// <summary>The boss on its highest step.</summary>
    public BossKind Kind => Steps[^1].Kind;

    public DateTime Last => Steps.Max(s => s.Last.Fight.Start);

    /// <summary>The highest step of a Nightmare boss: how far you got is the record there. 0 for every other boss.</summary>
    public int Top => Kind.Category == BestModel.Nightmare ? BestModel.Step(Kind) : 0;

    /// <summary>The step with the best fight.</summary>
    public BossRecord BestStep(BestMeasure by) => Steps.MaxBy(s => s.Best(by).Value(by))!;

    /// <summary>The record is new: a better fight, for a Nightmare boss a higher step than before.</summary>
    public bool NewSince(DateTime since, BestMeasure by) => Top > 0 ? Steps.Count > 1 && Steps[^1].Fights[0].Fight.Start >= since : Steps[0].NewSince(since, by);
}

/// <summary>Bosses that stand together: those of an instance on one step in the order they are fought, or all Nightmare bosses (Instance and Mode are empty then).</summary>
public sealed record BossGroup(string Category, string Instance, string Mode, List<BossTile> Tiles)
{
    public DateTime Last => Tiles.Max(t => t.Last);
}

/// <summary>The personal records as the page shows them (<see cref="BestFights"/> has the fights).</summary>
public static class BestModel
{
    public const string Nightmare = "nightmare";

    public static double Value(this StoredFight f, BestMeasure by) => by == BestMeasure.Idps ? f.Fight.Idps : f.Fight.Own;

    /// <summary>A day without its year as Windows writes it ("18.12.", "12/18").</summary>
    internal static string ShortDay(DateTime day, CultureInfo culture) => day.ToString(Regex.Replace(culture.DateTimeFormat.ShortDatePattern, @"^y+[^dM]*|[^dM.]*y+.*$", ""), culture);

    internal static int Step(BossKind kind) => int.TryParse(kind.Mode, out int n) ? n : 0;

    /// <summary>The bosses of these fights (oldest first) in their groups, the one fought last first; a fight without a kind of content is left out.</summary>
    public static List<BossGroup> Groups(IEnumerable<StoredFight> fights, Func<StoredFight, BossKind?> kindOf)
    {
        List<BossRecord> records = fights.Select(f => (Fight: f, Kind: kindOf(f))).Where(x => x.Kind is { Category.Length: > 0 }).GroupBy(x => x.Kind!.Key)
            .Select(g => new BossRecord(g.First().Kind!, g.Select(x => x.Fight).OrderBy(f => f.Fight.Start).ToList())).ToList();
        var groups = new List<BossGroup>();
        ILookup<bool, BossRecord> night = records.ToLookup(r => r.Kind.Category == Nightmare);
        if (night[true].Any())
        {
            groups.Add(new BossGroup(Nightmare, "", "", night[true].GroupBy(r => (r.Kind.Name, r.Kind.Instance)).Select(g => new BossTile(g.OrderBy(r => Step(r.Kind)).ToList())).OrderByDescending(t => t.Last).ToList()));
        }

        foreach (var instance in night[false].GroupBy(r => (r.Kind.Category, r.Kind.Instance, r.Kind.Mode)))
        {
            groups.Add(new BossGroup(instance.Key.Category, instance.Key.Instance, instance.Key.Mode, InOrder(instance.ToList()).Select(r => new BossTile(new List<BossRecord> { r })).ToList()));
        }

        return groups.OrderByDescending(g => g.Last).ToList();
    }

    /// <summary>The bosses in the order they are fought: their place in the runs that had more than one of them, else the order they were fought in for the first time.</summary>
    private static IEnumerable<BossRecord> InOrder(List<BossRecord> bosses)
    {
        var places = new Dictionary<BossRecord, List<double>>(ReferenceEqualityComparer.Instance);
        foreach (var run in bosses.SelectMany(b => b.Fights.Select(f => (Boss: b, Fight: f))).GroupBy(x => (x.Fight.ZoneId, x.Fight.StayStart)))
        {
            List<BossRecord> order = run.OrderBy(x => x.Fight.Fight.Start).Select(x => x.Boss).Distinct(ReferenceEqualityComparer.Instance).Cast<BossRecord>().ToList();
            for (int i = 0; i < order.Count && order.Count > 1; i++)
            {
                if (!places.TryGetValue(order[i], out List<double>? seen))
                {
                    places[order[i]] = seen = new List<double>();
                }

                seen.Add((double)i / (order.Count - 1));
            }
        }

        return bosses.OrderBy(b => places.TryGetValue(b, out List<double>? seen) ? seen.Average() : 0.5).ThenBy(b => b.Fights[0].Fight.Start);
    }

    /// <summary>The groups in rows of so many bosses: a later group moves up where it fills a gap, one with more bosses than a row has a row (or several lines) of its own.</summary>
    public static List<List<BossGroup>> Rows(IEnumerable<BossGroup> groups, int columns)
    {
        List<BossGroup> left = groups.ToList();
        var rows = new List<List<BossGroup>>();
        while (left.Count > 0)
        {
            var row = new List<BossGroup> { left[0] };
            int free = columns - left[0].Tiles.Count;
            foreach (BossGroup g in left.Skip(1))
            {
                if (g.Tiles.Count <= free)
                {
                    row.Add(g);
                    free -= g.Tiles.Count;
                }
            }

            left.RemoveAll(g => row.Contains(g, ReferenceEqualityComparer.Instance));
            rows.Add(row);
        }

        return rows;
    }
}
