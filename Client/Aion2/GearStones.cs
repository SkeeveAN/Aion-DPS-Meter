using AionDPS.Combat;

namespace AionDPS.Aion2;

/// <summary>One change of the order by stones: the line that goes, every new line that is good enough to keep, and what they bring on average. Gain is percent of damage, or of the piece's goal when
/// the plan has no damage to go by. Chance is what one try of Sync has for any of the targets (percent).</summary>
public sealed record GearStoneStep(GearPlanPiece Piece, GearLine Line, IReadOnlyList<GearPoolEntry> Targets, double Chance, double Gain)
{
    /// <summary>The Sync Stones it takes on average, one per try.</summary>
    public double Stones => 100 / Chance;

    /// <summary>What ten Sync Stones bring here on average: the order of the list.</summary>
    public double PerTen => Gain / Stones * 10;
}

/// <summary>
/// The other order of the gear calculator: what brings most for the stones that are there. The plan of the guide's goal (<see cref="GearPlan"/>) takes the most important line however rare it is;
/// this one keeps every line that is good enough and starts where a stone brings most. In PvE it goes by the damage of the stat calculator (<see cref="StatCalc"/>), for players as enemies and for
/// classes whose attack the stat calculator does not know by the guide's points.
/// </summary>
public sealed class GearStonePlan
{
    /// <summary>A new line is good enough when it brings at least this part of the best one that can come.</summary>
    private const double GoodEnough = 1.0 / 3;

    /// <summary>The same for the guide's points: they lie close together, with a third nearly every wish of a piece would be good enough.</summary>
    private const double GoodPoints = 0.75;

    /// <summary>A change that brings less damage than this (percent) is not worth its stones.</summary>
    private const double LeastDamage = 0.25;

    /// <summary>The gains are percent of damage, else percent of a piece's goal.</summary>
    public required bool ByDamage { get; init; }
    public required IReadOnlyList<GearStoneStep> Steps { get; init; }

    /// <summary>What the guide wants on these pieces and the order cannot count in damage (combat speed, movement speed, perfection, skills): worth keeping when it comes along.</summary>
    public required IReadOnlyList<string> AlsoGood { get; init; }

    public double Stones => Steps.Sum(s => s.Stones);

    public double Gain => ByDamage ? (Steps.Aggregate(1.0, (all, s) => all * (1 + s.Gain / 100)) - 1) * 100 : Steps.Sum(s => s.Gain);

    /// <param name="data">The data for the character (<see cref="GearCalcData.For"/>).</param>
    /// <param name="stats">The character's raw stats; without them, or against players, the order goes by the guide's points.</param>
    public static GearStonePlan Make(GearCalcData data, string classKey, GearPlan plan, IReadOnlyDictionary<int, int>? stats, GearReserve? reserve, Func<string, bool> atCap, bool pvp)
    {
        GearClassDef cls = data.Classes.GetValueOrDefault(classKey) ?? new GearClassDef();
        Func<string, double, double>? damage = !pvp && stats is not null && StatCalc.IsSupported(stats) ? DamageOf(stats) : null;
        reserve = reserve?.Copy();
        double least = damage is null ? GearPlan.LeastGain : LeastDamage;

        // the guide's points of a worn line; not GearPlanPiece.Worths, which has the lines after the other plan
        double Points(GearPlanPiece piece, int i) => plan.Weights.Of(piece.Slot, piece.Rating.Lines[i]);

        // what a line of the piece is worth now; null: it stays
        double? Now(GearPlanPiece piece, int i)
        {
            GearLine line = piece.Rating.Lines[i];
            if (line.Wisdom || reserve?.Spares(line) == false)
            {
                return null;
            }

            if (damage is null)
            {
                return Points(piece, i) / piece.Goal * 100;
            }

            double own = damage(line.Token, line.Raw);
            return !line.InGuide || own > 0 || atCap(line.Token) ? own : null; // wanted, but no damage to compare: it stays
        }

        var open = plan.Pieces.Select(p => (Piece: p, Keys: p.Rating.Lines.Select(l => l.Wisdom ? "" : GearWeights.KeyOf(l)).ToArray(), Left: Enumerable.Range(0, p.Rating.Total).ToHashSet(),
            Pool: p.Item.Pool.Concat(p.Item.SkillPool(cls)).ToArray(), Goals: plan.Weights.Goals(p.Slot).ToDictionary(g => g.Key, g => g.Worth))).ToList();
        double Worth(GearPlanPiece piece, Dictionary<string, double> goals, GearPoolEntry e) => damage is not null ? damage(e.Token, (e.Min + e.Max) / 2.0)
            : piece.Wanted.Contains(e.Token) ? goals.GetValueOrDefault(e.Token) * GearPlan.Expected(e.Token) / piece.Goal * 100 : 0;

        var steps = new List<GearStoneStep>();
        while (true)
        {
            GearStoneStep? best = null;
            int bestAt = -1, bestLine = -1;
            for (int at = 0; at < open.Count; at++)
            {
                (GearPlanPiece piece, string[] keys, HashSet<int> left, GearPoolEntry[] pool, Dictionary<string, double> goals) = open[at];
                // the line that is worth least goes, of two equal ones the one the guide needs less
                if (left.Select(i => (Line: i, Now: Now(piece, i))).Where(l => l.Now is not null).OrderBy(l => l.Now).ThenBy(l => Points(piece, l.Line)).Cast<(int Line, double? Now)?>().FirstOrDefault() is not { } weakest)
                {
                    continue;
                }

                List<(GearPoolEntry Entry, double Gain)> can = pool.Where(e => !keys.Contains(e.Token)).Select(e => (Entry: e, Gain: Worth(piece, goals, e) - weakest.Now!.Value)).Where(e => e.Gain >= least).ToList();
                if (can.Count == 0)
                {
                    continue;
                }

                double top = can.Max(e => e.Gain) * (damage is null ? GoodPoints : GoodEnough);
                can = can.Where(e => e.Gain >= top).ToList();
                List<(GearPoolEntry Entry, double Gain, double Chance)> good = can.Select(e => (e.Entry, e.Gain, Chance: piece.Item.SyncChance(cls, keys, key => key == e.Entry.Token)))
                    .Where(e => e.Chance > 0).OrderByDescending(e => e.Chance).ThenByDescending(e => e.Gain).ToList();
                double chance = good.Sum(e => e.Chance);
                if (chance <= 0)
                {
                    continue;
                }

                var step = new GearStoneStep(piece, piece.Rating.Lines[weakest.Line], good.Select(e => e.Entry).ToList(), chance, good.Sum(e => e.Chance * e.Gain) / chance);
                if (best is null || step.PerTen > best.PerTen + 1e-9)
                {
                    (best, bestAt, bestLine) = (step, at, weakest.Line);
                }
            }

            if (best is null)
            {
                break;
            }

            steps.Add(best);
            reserve?.Take(best.Line);
            open[bestAt].Keys[bestLine] = best.Targets[0].Token; // the likeliest one stands on the piece for what comes after
            open[bestAt].Left.Remove(bestLine);
        }

        // a piece whose best lines are done has more left that are good enough, so a later step can bring more per stone than one before it: the lines do not depend on each other, it moves up
        steps = steps.OrderByDescending(s => s.PerTen).ToList();
        return new GearStonePlan { ByDamage = damage is not null, Steps = steps, AlsoGood = damage is null ? Array.Empty<string>() : NoNumber() };

        // the guide's required lines and its passives that a piece still lacks and that are in no step of it
        List<string> NoNumber() => open.Where(o => steps.Any(s => s.Piece == o.Piece)).SelectMany(o => o.Pool.Select(e => e.Token)
                .Where(t => o.Piece.Wanted.Contains(t) && !o.Keys.Contains(t) && !atCap(t) && !data.SkillDone(t) && steps.All(s => s.Piece != o.Piece || s.Targets.All(e => e.Token != t))
                    && (GearWeights.IsSkill(t) || data.PlaceOf(o.Piece.Slot, t) == 1 || data.CapsOf(t).Length > 0)))
            .GroupBy(t => t).OrderBy(g => GearWeights.IsSkill(g.Key)).ThenByDescending(g => g.Count()).Select(g => g.Key).ToList();
    }

    /// <summary>How much damage a line gives by the formula of the stat calculator, in percent: the token of the stat and its raw value. 0 for what the formula does not have.</summary>
    private static Func<string, double, double> DamageOf(IReadOnlyDictionary<int, int> frame)
    {
        Dictionary<StatKey, double> stats = StatCalc.FromFrame(frame);
        var setup = new StatCalcSetup(StatCalc.MaxCritChance, AttackSide.Unknown, 0);
        double before = StatCalc.Index(stats, setup);
        return (token, raw) =>
        {
            (StatKey Key, double Add)? change = token switch
            {
                "WeaponFixingDamage" => (StatKey.GearAttack, raw),
                "STR" => (StatKey.AttackRatio, raw / 10), // one point is 0.1 % attack
                "DamageRatio" => (StatKey.AttackRatio, raw / 100),
                "AmplifyWeaponDamage" => (StatKey.WeaponAmp, raw / 100),
                "AmplifyAllDamage" => (StatKey.AllAmp, raw / 100),
                "AmplifyCriticalDamage" => (StatKey.CritAmp, raw / 100),
                "Perfect" => (StatKey.Perfect, raw / 100),
                "HardHit" => (StatKey.Smite, raw / 100),
                _ => null,
            };
            if (change is not { } c || before <= 0)
            {
                return 0;
            }

            var changed = new Dictionary<StatKey, double>(stats) { [c.Key] = stats[c.Key] + c.Add };
            return (StatCalc.Index(changed, setup) / before - 1) * 100;
        };
    }
}
