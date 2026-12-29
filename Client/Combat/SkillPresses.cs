using AionDPS.Aion2.Protocol;

namespace AionDPS.Combat;

/// <summary>What a cast notice of the game stands for (see <see cref="SkillPresses.KindOf"/>).</summary>
public enum PressKind
{
    /// <summary>A skill the player pressed.</summary>
    Skill,

    /// <summary>The dodge.</summary>
    Dodge,

    /// <summary>A potion, a scroll, food.</summary>
    Consumable,

    /// <summary>A passive or the godstone: it went off by itself.</summary>
    Passive,
}

/// <summary>The follow-up of a chain skill: the skill the game offered next and how many seconds later it was pressed (null: the chain was missed).</summary>
public sealed record ChainLink(int SkillId, double? After);

/// <summary>One real use of a skill: when (seconds from the start), what it hit for until its next use (at most <see cref="SkillPresses.DamageSeconds"/>), and whether the follow-up of a
/// chain was taken. <see cref="Number"/> of <see cref="OfTotal"/> counts the uses of the same skill.</summary>
public sealed record SkillPress(double At, int SkillId, string Name, PressKind Kind, long Damage, ChainLink? Chain, int Number, int OfTotal);

/// <summary>
/// The real uses of a player out of the game's cast notices (frame 0x0238). The notice is not only sent for a key that was pressed but for passives, for the godstone, for the parts of a
/// skill with several hits and for auras that report themselves every second, so counting the notices says how lively a class's effects are and not how fast it was played. Pure: no windows,
/// no packets, so a test can run it.
/// </summary>
public static class SkillPresses
{
    /// <summary>The damage of a use is what the skill hit for within this many seconds after it (or until its next use).</summary>
    public const double DamageSeconds = 3;

    /// <summary>The times of the notices are right to about a tenth of a second, so a chain's window gets this much more.</summary>
    private const double ChainSlack = 0.3;

    /// <summary>A notice of another part of the same skill this soon after it belongs to the same press.</summary>
    private const double SamePress = 1;

    /// <summary>Auras of the Chanter and the Cleric that report themselves every second while they are on.</summary>
    private static readonly HashSet<int> Auras = new() { 18190041, 17410041 };

    /// <summary>
    /// What a notice stands for by its skill id; null for one that is no use at all: the plain attack, an effect of a skill (the last digit tells) and what has no name. A class skill's id is
    /// class (2 digits), skill (2 digits), specialisation (3 digits) and part (1 digit); the client's table of passives knows the skill only, so it is asked for the id without the rest.
    /// </summary>
    public static PressKind? KindOf(int skillId)
    {
        if (skillId < 2_000_000)
        {
            return null;
        }

        if (skillId < 3_000_000)
        {
            return PressKind.Consumable;
        }

        if (skillId < 10_000_000)
        {
            return PressKind.Passive;
        }

        bool effect = skillId % 10 >= 6;
        if (skillId / 10000 % 100 == 0)
        {
            return effect ? null : PressKind.Dodge;
        }

        if (Aion2Artwork.IsPassive(skillId / 10000 * 10000))
        {
            return PressKind.Passive;
        }

        return effect || Auras.Contains(skillId) ? null : PressKind.Skill;
    }

    /// <summary>The uses of one player that were real ones, oldest first: without effects, auras and the second parts of a press.</summary>
    public static IEnumerable<(SkillUse Use, PressKind Kind)> Real(IEnumerable<SkillUse> uses)
    {
        var last = new Dictionary<int, SkillUse>();
        foreach (SkillUse use in uses.OrderBy(u => u.At))
        {
            if (KindOf(use.SkillId) is not { } kind)
            {
                continue;
            }

            if (kind == PressKind.Skill)
            {
                int family = use.SkillId / 10000;
                if (use.SkillId % 10 != 0 && last.TryGetValue(family, out var first) && first.SkillId % 10 == 0 && first.SkillId != use.SkillId && (use.At - first.At).TotalSeconds < SamePress)
                {
                    continue; // the second part of the press just seen
                }

                last[family] = use;
            }

            yield return (use, kind);
        }
    }

    /// <summary>The real uses of a player between two moments, oldest first. <paramref name="hits"/> are the hits of the player that count (for a boss fight the ones on the boss).</summary>
    public static List<SkillPress> Of(IEnumerable<SkillUse> uses, int playerId, DateTime start, DateTime end, IEnumerable<DamageEvent> hits)
    {
        var found = Real(uses.Where(u => u.Actor == playerId && u.At >= start && u.At <= end)).Select(r => (At: (r.Use.At - start).TotalSeconds, Id: r.Use.SkillId, Name: Aion2SkillNames.DisplayOf(r.Use.SkillId), r.Kind)).ToList();
        var damage = hits.Where(h => !h.IsHeal).GroupBy(Aion2SkillNames.DisplayOf).ToDictionary(g => g.Key, g => g.Select(h => ((h.Timestamp - start).TotalSeconds, h.Amount)).OrderBy(h => h.Item1).ToList());
        var ofName = found.GroupBy(u => u.Name).ToDictionary(g => g.Key, g => g.Select(u => u.At).ToList());
        var pressed = found.Where(u => u.Kind == PressKind.Skill).GroupBy(u => u.Id).ToDictionary(g => g.Key, g => g.Select(u => u.At).ToList());
        var seen = new Dictionary<string, int>();
        var result = new List<SkillPress>(found.Count);
        foreach (var (at, id, name, kind) in found)
        {
            int number = seen[name] = seen.GetValueOrDefault(name) + 1;
            List<double> same = ofName[name];
            double until = Math.Min(at + DamageSeconds, number < same.Count ? same[number] : double.MaxValue) - 0.05;
            long dealt = damage.TryGetValue(name, out var list) ? list.Where(h => h.Item1 >= at - 0.05 && h.Item1 < until).Sum(h => h.Amount) : 0;
            result.Add(new SkillPress(at, id, name, kind, dealt, kind == PressKind.Skill ? ChainOf(id, at, pressed) : null, number, same.Count));
        }

        return result;
    }

    /// <summary>The follow-up that was taken first within its window, else the first one the game offers as missed; null for a skill without one.</summary>
    private static ChainLink? ChainOf(int skillId, double at, Dictionary<int, List<double>> pressed)
    {
        IReadOnlyList<(int Next, int WindowMs)> follow = Aion2SkillChains.After(skillId);
        if (follow.Count == 0)
        {
            return null;
        }

        ChainLink? taken = null;
        foreach ((int next, int windowMs) in follow)
        {
            double limit = windowMs / 1000.0 + ChainSlack;
            foreach (double when in pressed.GetValueOrDefault(next) ?? new List<double>())
            {
                double after = when - at;
                if (after > 0 && after <= limit && (taken?.After is not { } best || after < best))
                {
                    taken = new ChainLink(next, after);
                }
            }
        }

        return taken ?? new ChainLink(follow[0].Next, null);
    }

    /// <summary>
    /// The stretches of <paramref name="shortest"/> seconds and more in which the player pressed nothing although they could have: <paramref name="present"/> says when they were at the boss (from
    /// the own first hit to the last one), <paramref name="away"/> when they were dead or out of sight.
    /// </summary>
    public static List<(double Start, double End)> Pauses(IReadOnlyList<SkillPress> presses, IReadOnlyList<(double Start, double End)> present, IReadOnlyList<(double Start, double End)> away, double shortest = 1.5)
    {
        var pauses = new List<(double, double)>();
        double? before = null;
        foreach (SkillPress press in presses)
        {
            if (press.Kind == PressKind.Passive)
            {
                continue;
            }

            if (before is double from && press.At - from >= shortest && !away.Any(a => from < a.End && press.At > a.Start) && present.Any(p => p.Start - 3 <= from && press.At <= p.End + 1))
            {
                pauses.Add((from, press.At));
            }

            before = press.At;
        }

        return pauses;
    }
}
