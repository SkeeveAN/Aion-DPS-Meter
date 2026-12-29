using AionDPS.Aion2.Protocol;

namespace AionDPS.Combat;

/// <summary>
/// An effect that was on a player or a boss during a fight: how long (percent of the fight), when, and who gave it (combat ids, the one who kept it up longest first). <see cref="Beside"/> is the
/// second share: for a buff how long the player's own was on them, for a debuff how long anyone of the group had it.
/// </summary>
public sealed record EffectRow(int SkillId, string Name, bool Helpful, double Uptime, double Beside, IReadOnlyList<int> Givers, IReadOnlyList<(double Start, double End)> Spans, int Part = 0)
{
    /// <summary>The skill the effect comes from, when the game calls the effect otherwise; else empty.</summary>
    public string Skill { get; init; } = "";

    /// <summary>Both names, for a tooltip.</summary>
    public string Names => Skill.Length > 0 ? $"{Name} ({Skill})" : Name;
}

/// <summary>
/// The effects of a fight, for one player at a time: what helped them, what a monster put on them, and what the group put on the boss. Pure, so a test can run it. (The upload has its own reading
/// in <see cref="RotationAnalysis"/> and <see cref="BuffUpload"/>.)
/// </summary>
public static class FightEffects
{
    /// <summary>An effect under this share of the fight is a flicker and left out.</summary>
    public const double MinUptime = 0.5;

    /// <summary>What has no name a player would know: the game's own markers and switches (sitting, gliding, weapon equipped, shield raised, updraft), a monster's plain attack and the names in
    /// brackets its makers wrote for themselves.</summary>
    public static bool IsNameless(int skillId)
    {
        if (skillId < 1_000_000 || skillId is >= 1_900_000 and < 1_900_010 || skillId >= 11_000_000 && skillId % 1_000_000 == 0)
        {
            return true;
        }

        string name = Aion2SkillNames.DisplayOf(skillId, "en");
        return name is "Attack" || name.All(char.IsAsciiDigit) || name.StartsWith('[') || Aion2SkillNames.DisplayOf(skillId).StartsWith('[');
    }

    /// <summary>The helpful effects that were on a player.</summary>
    public static List<EffectRow> Buffs(FightExtras extras, int playerId, IReadOnlyCollection<int> players, DateTime start, DateTime end) =>
        Rows(Spans(extras, start, end, id => id == playerId, ev => !IsHarmful(ev, players)), (end - start).TotalSeconds, helpful: true, s => s.Caster == playerId, _ => true);

    /// <summary>The harmful effects that were on a player; <see cref="EffectRow.Beside"/> says how long anyone of the group had them.</summary>
    public static List<EffectRow> Debuffs(FightExtras extras, int playerId, IReadOnlyCollection<int> players, DateTime start, DateTime end)
    {
        var group = players as HashSet<int> ?? players.ToHashSet();
        return Rows(Spans(extras, start, end, id => id == playerId || group.Contains(id), ev => IsHarmful(ev, players)), (end - start).TotalSeconds, helpful: false, _ => true, s => s.Target == playerId);
    }

    /// <summary>What was put on a boss (his own rage and shields are not what the group did to him).</summary>
    public static List<EffectRow> OnBoss(FightExtras extras, int bossId, IReadOnlyCollection<int> players, DateTime start, DateTime end) =>
        Rows(Spans(extras, start, end, id => id == bossId, ev => ev.Caster != bossId && IsHarmful(ev, players)), (end - start).TotalSeconds, helpful: false, _ => true, _ => true);

    /// <summary>For the upload: everything the others put on a boss, helpful or not, under the names <paramref name="nameOf"/> gives (one language for all clients).</summary>
    internal static List<EffectRow> FromOthersOn(FightExtras extras, int bossId, DateTime start, DateTime end, Func<int, string> nameOf) =>
        Rows(Spans(extras, start, end, id => id == bossId, ev => ev.Caster != bossId && ev.Caster > 0 && !Aion2Artwork.IsPassiveEffect(ev.SkillId)), (end - start).TotalSeconds, helpful: false, _ => true, _ => true, nameOf);

    /// <summary>What the game lists as a debuff, and what someone outside the group put on the target that is neither a buff nor a passive.</summary>
    private static bool IsHarmful(BuffEvent ev, IReadOnlyCollection<int> players) =>
        ev.Caster > 0 && ev.SkillId >= 1000 && !Aion2Artwork.IsPassiveEffect(ev.SkillId)
        && (Aion2Artwork.IsDebuffEffect(ev.SkillId) || !players.Contains(ev.Caster) && !Aion2Artwork.IsBeneficialEffect(ev.SkillId));

    private readonly record struct Span(int SkillId, int Part, int Caster, int Target, double Start, double End);

    /// <summary>When each wanted effect was on, cut to the fight. An effect ends when the game takes it off, when its time is over, or with the fight.</summary>
    private static List<Span> Spans(FightExtras extras, DateTime start, DateTime end, Func<int, bool> onTarget, Func<BuffEvent, bool> wanted)
    {
        var spans = new List<Span>();
        double length = (end - start).TotalSeconds;
        var open = new Dictionary<(int Target, int Instance), (BuffEvent On, DateTime? Until)>();

        void Close((int, int) key, DateTime at)
        {
            if (!open.Remove(key, out var o))
            {
                return;
            }

            DateTime stop = o.Until is { } until && until < at ? until : at;
            double from = Math.Max(0, (o.On.At - start).TotalSeconds), to = Math.Min(length, (stop - start).TotalSeconds);
            if (to > from)
            {
                spans.Add(new Span(o.On.SkillId, o.On.Part, o.On.Caster, o.On.Target, from, to));
            }
        }

        foreach (BuffEvent ev in extras.Buffs.Where(b => b.At <= end && onTarget(b.Target)).OrderBy(b => b.At))
        {
            (int, int) key = (ev.Target, ev.Instance);
            if (ev.Kind == BuffKind.End)
            {
                Close(key, ev.At); // names no skill: whatever ran under this number is over
                continue;
            }

            if (!wanted(ev))
            {
                continue;
            }

            DateTime? expect = ev.DurationMs >= 0 ? ev.At.AddMilliseconds(ev.DurationMs) : null;
            if (ev.Kind == BuffKind.Renewed && open.TryGetValue(key, out var running) && (running.Until is not { } over || over >= ev.At))
            {
                open[key] = running with { Until = expect };
                continue;
            }

            Close(key, ev.At);
            open[key] = (ev, expect);
        }

        foreach ((int, int) key in open.Keys.ToList())
        {
            Close(key, end);
        }

        return spans;
    }

    private static List<EffectRow> Rows(List<Span> spans, double seconds, bool helpful, Func<Span, bool> beside, Func<Span, bool> shown, Func<int, string>? nameOf = null)
    {
        // on the page an effect goes by the game's own name for it, with its skill beside it; the upload names the skill
        (string Name, string Skill) Called(Span s)
        {
            string skill = nameOf is null ? Aion2SkillNames.DisplayOf(s.SkillId) : nameOf(s.SkillId);
            return nameOf is null && Aion2SkillNames.EffectNameOf(s.SkillId, s.Part) is { } own && own != skill ? (own, own.StartsWith(skill, StringComparison.Ordinal) ? "" : skill) : (skill, "");
        }

        var rows = new List<EffectRow>();
        foreach (var same in spans.Where(s => !IsNameless(s.SkillId)).GroupBy(Called))
        {
            List<Span> own = same.Where(shown).ToList();
            if (own.Count == 0)
            {
                continue;
            }

            var bars = Merge(own);
            double uptime = 100 * Length(bars) / Math.Max(1, seconds);
            if (uptime < MinUptime)
            {
                continue;
            }

            var givers = own.GroupBy(s => s.Caster).OrderByDescending(g => Length(Merge(g))).Select(g => g.Key).ToList();
            rows.Add(new EffectRow(own[0].SkillId, same.Key.Name, helpful, Math.Min(100, uptime), Math.Min(100, 100 * Length(Merge(same.Where(beside))) / Math.Max(1, seconds)), givers, bars, own[0].Part) { Skill = same.Key.Skill });
        }

        return rows.OrderByDescending(r => r.Uptime).ThenBy(r => r.Name, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>The union as separate bars, oldest first: an effect two givers kept up at once is one bar.</summary>
    private static List<(double Start, double End)> Merge(IEnumerable<Span> spans)
    {
        var merged = new List<(double Start, double End)>();
        foreach (Span s in spans.OrderBy(s => s.Start))
        {
            if (merged.Count > 0 && s.Start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, s.End));
            }
            else
            {
                merged.Add((s.Start, s.End));
            }
        }

        return merged;
    }

    private static double Length(IEnumerable<(double Start, double End)> bars) => bars.Sum(b => b.End - b.Start);
}
