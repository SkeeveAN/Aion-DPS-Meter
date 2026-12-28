namespace AionDPS.History;

public enum StepKind
{
    Gear,
    Enchant,
    Board,
}

/// <summary>One step of a character: another piece in a slot, a higher enchantment or more nodes on a Daevanion board. <paramref name="Place"/> is the slot or the board, an old item of 0 means the slot was empty.</summary>
public sealed record CharacterStep(DateTime At, string Character, StepKind Kind, int Place, int OldItem, int OldValue, int NewItem, int NewValue);

/// <summary>What a day brought: gear score and combat power at its start and at its end (0 = not known).</summary>
public sealed record CharacterDay(DateTime Day, string Character, int OldGear, int NewGear, int OldPower, int NewPower);

/// <summary>
/// Reads the steps of a character out of its snapshots. A snapshot is taken every minute, so it also catches what is no step: a piece taken off for a moment, an enchantment the game sends
/// as 0 for a while, a second piece worn for one fight, the combat power of a place that makes everybody equal. Such a state goes back to what it was, and that is how it is told apart.
/// </summary>
public static class CharacterSteps
{
    /// <summary>A change that is undone within this time was none.</summary>
    private static readonly TimeSpan Undone = TimeSpan.FromHours(24);

    /// <summary>A combat power this far from the last one is only believed after it has stayed for <see cref="PowerHolds"/>.</summary>
    private const double PowerJump = 0.25;

    private static readonly TimeSpan PowerHolds = TimeSpan.FromHours(6);

    /// <summary>"slot:item:enchant;" as the snapshots keep it.</summary>
    public static Dictionary<int, (int Item, int Value)> ParseEquip(string equip)
    {
        var worn = new Dictionary<int, (int Item, int Value)>();
        foreach (string part in equip.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Split(':') is { Length: 3 } p && int.TryParse(p[0], out int slot) && int.TryParse(p[1], out int item) && int.TryParse(p[2], out int enchant))
            {
                worn[slot] = (item, enchant);
            }
        }

        return worn;
    }

    /// <summary>"board:nodes;" as the snapshots keep it.</summary>
    public static Dictionary<int, int> ParseBoards(string boards)
    {
        var nodes = new Dictionary<int, int>();
        foreach (string part in boards.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Split(':') is { Length: 2 } p && int.TryParse(p[0], out int board) && int.TryParse(p[1], out int count))
            {
                nodes[board] = count;
            }
        }

        return nodes;
    }

    /// <summary>The snapshots with the combat power of places that make everybody equal taken out (0 = not known there); everything else stays as it is.</summary>
    public static List<GameLog.Snapshot> Steady(IReadOnlyList<GameLog.Snapshot> snapshots)
    {
        var steady = new List<GameLog.Snapshot>(snapshots.Count);
        double last = snapshots.FirstOrDefault(s => s.CombatPower > 0)?.CombatPower ?? 0;
        bool Far(int power) => Math.Abs(power - last) > last * PowerJump;
        for (int i = 0; i < snapshots.Count; i++)
        {
            GameLog.Snapshot s = snapshots[i];
            if (s.CombatPower > 0 && Far(s.CombatPower))
            {
                // does it stay? the next snapshot near the old value, or the end of the log, before the time is over means no
                bool holds = false;
                for (int k = i + 1; k < snapshots.Count; k++)
                {
                    if (snapshots[k].CombatPower > 0 && !Far(snapshots[k].CombatPower))
                    {
                        break;
                    }

                    if (snapshots[k].CombatPower > 0 && snapshots[k].At - s.At >= PowerHolds)
                    {
                        holds = true;
                        break;
                    }
                }

                if (!holds)
                {
                    steady.Add(s with { CombatPower = 0 });
                    continue;
                }
            }

            if (s.CombatPower > 0)
            {
                last = s.CombatPower;
            }

            steady.Add(s);
        }

        return steady;
    }

    /// <summary>The steps of one character, newest first. Several steps of one slot or board on one day are one.</summary>
    public static List<CharacterStep> Of(string character, IReadOnlyList<GameLog.Snapshot> snapshots)
    {
        var steps = new List<CharacterStep>();
        if (snapshots.Count == 0)
        {
            return steps;
        }

        // every slot and every board on its own; one missing in a snapshot keeps what it had
        var slots = new Dictionary<int, List<(DateTime At, int Item, int Value)>>();
        var boards = new Dictionary<int, List<(DateTime At, int Item, int Value)>>();
        bool wornKnown = false, boardsKnown = false;
        foreach (GameLog.Snapshot s in snapshots)
        {
            Dictionary<int, (int Item, int Value)> worn = ParseEquip(s.Equip);
            Note(slots, worn, s.At, wornKnown);
            wornKnown |= worn.Count > 0;
            Dictionary<int, int> nodes = ParseBoards(s.Boards);
            Note(boards, nodes.ToDictionary(b => b.Key, b => (0, b.Value)), s.At, boardsKnown);
            boardsKnown |= nodes.Count > 0;
        }

        DateTime end = snapshots[^1].At;
        foreach (var (slot, states) in slots)
        {
            Read(character, slot, false, Settled(states, end), steps);
        }

        foreach (var (board, states) in boards)
        {
            Read(character, board, true, Settled(states, end), steps);
        }

        return steps.OrderByDescending(s => s.At).ThenBy(s => s.Kind).ThenBy(s => s.Place).ToList();
    }

    /// <summary>The days on which gear score or combat power ended elsewhere than the day before.</summary>
    public static List<CharacterDay> Days(string character, IReadOnlyList<GameLog.Snapshot> steady)
    {
        var days = new List<CharacterDay>();
        int gear = steady.FirstOrDefault(s => s.ItemLevel > 0)?.ItemLevel ?? 0, power = steady.FirstOrDefault(s => s.CombatPower > 0)?.CombatPower ?? 0;
        foreach (var day in steady.GroupBy(s => s.At.Date).OrderBy(g => g.Key))
        {
            int newGear = day.LastOrDefault(s => s.ItemLevel > 0)?.ItemLevel ?? gear, newPower = day.LastOrDefault(s => s.CombatPower > 0)?.CombatPower ?? power;
            if (newGear != gear || newPower != power)
            {
                days.Add(new CharacterDay(day.Key, character, gear, newGear, power, newPower));
            }

            (gear, power) = (newGear, newPower);
        }

        return days;
    }

    /// <summary>One value a day, gear score or combat power: the first one known, then the last one of every day (a piece worn for one fight is gone again by then).</summary>
    public static List<(DateTime At, int Value)> Daily(IReadOnlyList<GameLog.Snapshot> steady, bool power)
    {
        var known = steady.Select(s => (s.At, Value: power ? s.CombatPower : s.ItemLevel)).Where(s => s.Value > 0).ToList();
        var daily = known.GroupBy(s => s.At.Date).Select(g => g.Last()).ToList();
        if (known.Count > 0 && known[0].At != daily[0].At)
        {
            daily.Insert(0, known[0]);
        }

        return daily;
    }

    private static void Note(Dictionary<int, List<(DateTime At, int Item, int Value)>> places, Dictionary<int, (int Item, int Value)> now, DateTime at, bool known)
    {
        foreach (var (place, state) in now)
        {
            if (!places.TryGetValue(place, out var states))
            {
                places[place] = states = new List<(DateTime At, int Item, int Value)>();
                if (known)
                {
                    states.Add((DateTime.MinValue, 0, 0)); // empty until now, not only unknown
                }
            }

            if (states.Count == 0 || states[^1].Item != state.Item || states[^1].Value != state.Value)
            {
                states.Add((at, state.Item, state.Value));
            }
        }
    }

    /// <summary>The states without those that went back to an earlier one within a day, and without a fall at the very end that may still go back.</summary>
    private static List<(DateTime At, int Item, int Value)> Settled(List<(DateTime At, int Item, int Value)> states, DateTime end)
    {
        var kept = new List<(DateTime At, int Item, int Value)>();
        foreach (var state in states)
        {
            // back to a state of before: everything in between is dropped when it began less than a day ago
            int back = kept.FindLastIndex(k => k.Item == state.Item && k.Value == state.Value);
            if (back >= 0 && (back == kept.Count - 1 || state.At - kept[back + 1].At < Undone))
            {
                kept.RemoveRange(back + 1, kept.Count - back - 1);
                continue;
            }

            kept.Add(state);
        }

        while (kept.Count > 1 && kept[^1].Item == kept[^2].Item && kept[^1].Value < kept[^2].Value && end - kept[^1].At < Undone)
        {
            kept.RemoveAt(kept.Count - 1);
        }

        return kept;
    }

    private static void Read(string character, int place, bool board, List<(DateTime At, int Item, int Value)> states, List<CharacterStep> steps)
    {
        int from = 0;
        for (int i = 1; i < states.Count; i++)
        {
            if (i + 1 < states.Count && states[i + 1].At.Date == states[i].At.Date)
            {
                continue; // more on the same day: one step
            }

            var (_, oldItem, oldValue) = states[from];
            var (at, item, value) = states[i];
            from = i;
            if (oldItem == item && oldValue == value)
            {
                continue;
            }

            steps.Add(new CharacterStep(at, character, board ? StepKind.Board : oldItem == item ? StepKind.Enchant : StepKind.Gear, place, oldItem, oldValue, item, value));
        }
    }
}
