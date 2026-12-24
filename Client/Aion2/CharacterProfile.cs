using AionDPS.Aion2.Protocol;

namespace AionDPS.Aion2;

/// <summary>Where the level of a skill comes from; the parts add up to it.</summary>
public readonly record struct SkillParts(int Learned, int Daevanion, int Arcana, int Gear, int Other);

/// <summary>What the profile works out of the lists the game sends.</summary>
public static class CharacterProfile
{
    /// <summary>The skill levels at which the three places for stones of an active skill open (the game's table SpecializedSkillSlot). A place that was open once stays open.</summary>
    public static readonly int[] StoneLevels = { 8, 12, 20 };

    /// <summary>A stigma has five places for stones, also where the game's list does not flag it (the preset does not have it in use).</summary>
    public static bool IsStigma(Aion2SkillEntry skill) => skill.Stigma || skill.Stones is { Count: 5 };

    /// <summary>Whether a stat of the Daevanion boards counts in hundredths of a percent.</summary>
    public static bool IsPercent(string token) => new[] { "Amplify", "Decrease", "Rat", "Speed", "Restoration", "IronWall", "Abnormal" }.Any(part => token.Contains(part, StringComparison.Ordinal));

    /// <summary>What the known sources do not explain is "other". When they say more than the level has (a preset from before a change of gear), only learned and the rest are told apart.</summary>
    public static SkillParts PartsOf(Aion2SkillEntry skill, IReadOnlyDictionary<int, int> daevanion, IReadOnlyDictionary<int, int> arcana, IReadOnlyDictionary<int, int> gear)
    {
        int d = daevanion.GetValueOrDefault(skill.SkillId), a = arcana.GetValueOrDefault(skill.SkillId), g = gear.GetValueOrDefault(skill.SkillId), bonus = skill.Level - skill.BaseLevel;
        return bonus >= d + a + g ? new(skill.BaseLevel, d, a, g, bonus - d - a - g) : new(skill.BaseLevel, 0, 0, 0, bonus);
    }

    /// <summary>The follow-ups of a chain have no level of their own, they come with the one of the chain's first skill. Every other skill is its own first one.</summary>
    public static Aion2SkillEntry FirstOfChain(Aion2SkillEntry skill, IReadOnlyList<Aion2SkillEntry> all)
    {
        for (int step = 0; step < 5; step++)
        {
            if (all.FirstOrDefault(s => s.Level == skill.Level && Aion2SkillChains.After(s.SkillId).Any(n => n.Next == skill.SkillId)) is not { } before)
            {
                break;
            }

            skill = before;
        }

        return skill;
    }

    /// <summary>The places of an active skill that are open.</summary>
    public static int OpenPlaces(Aion2SkillEntry skill) => Math.Max(StoneLevels.Count(level => skill.Level >= level), skill.Stones is { } stones ? stones.Select((stone, i) => stone > 0 ? i + 1 : 0).DefaultIfEmpty().Max() : 0);

    /// <summary>The places for stones over all active skills: with a stone, open without one, still shut. A stigma's effects come by themselves and the follow-ups of a chain have no places.</summary>
    public static (int Set, int Free, int Shut) Stones(IEnumerable<Aion2SkillEntry> skills)
    {
        int set = 0, free = 0, shut = 0;
        foreach (Aion2SkillEntry skill in skills.Where(s => !IsStigma(s) && s.Stones is not null))
        {
            int filled = skill.Stones!.Count(stone => stone > 0), open = OpenPlaces(skill);
            set += filled;
            free += open - filled;
            shut += StoneLevels.Length - open;
        }

        return (set, free, shut);
    }

    /// <summary>What a worn piece adds to an attribute or Lord value: its rolled lines and the Lord values of an arcanum.</summary>
    public static int Gives(Aion2EquippedItem item, int statId) =>
        (int)(item.Stats?.Where(s => s.StatId == statId).Sum(s => s.Value) ?? 0) + (item.Arcana?.Gods.Where(g => g.Id == statId).Sum(g => g.Value) ?? 0);
}
