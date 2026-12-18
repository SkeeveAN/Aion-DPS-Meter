namespace AionDPS.Combat;

/// <summary>
/// How much of a fight each player was active in. A player is active for <see cref="GapSeconds"/> after each hit or heal; a longer silence is
/// inactive (running about, waiting, being dead). A healer who runs and heals keeps healing, so he stays active; the same holds for a damage dealer
/// who keeps hitting while moving. The share is taken of the time the whole group was active, so a break between two pulls, in which nobody does
/// anything, is not held against anybody.
/// </summary>
public sealed class ActivityMeter
{
    /// <summary>Longest silence still counted as active; a longer one is inactive (measured on real fights: normal casts and steps stay below it, a real pause does not).</summary>
    public const double GapSeconds = 3;

    private readonly Dictionary<int, (DateTime Last, double Active)> _bySource = new();
    private DateTime _groupLast = DateTime.MinValue;
    private double _groupActive;

    /// <summary>The seconds the group did something: the base of every share.</summary>
    public double GroupSeconds => _groupActive;

    public void Clear()
    {
        _bySource.Clear();
        _groupLast = DateTime.MinValue;
        _groupActive = 0;
    }

    /// <summary>Notes one hit or heal of <paramref name="source"/> at <paramref name="at"/>.</summary>
    public void Add(int source, DateTime at)
    {
        if (_bySource.TryGetValue(source, out var own))
        {
            double gap = (at - own.Last).TotalSeconds;
            if (gap > 0)
            {
                _bySource[source] = (at, own.Active + Math.Min(gap, GapSeconds));
            }
        }
        else
        {
            _bySource[source] = (at, 0);
        }

        if (_groupLast != DateTime.MinValue)
        {
            double gap = (at - _groupLast).TotalSeconds;
            if (gap > 0)
            {
                _groupActive += Math.Min(gap, GapSeconds);
                _groupLast = at;
            }
        }
        else
        {
            _groupLast = at;
        }
    }

    /// <summary>The share of the group's active time this player was active in, 0 to 100; null while there is nothing to compare with.</summary>
    public double? ActivePercentOf(int source)
    {
        if (_groupActive < 5 || !_bySource.TryGetValue(source, out var own))
        {
            return null;
        }

        return Math.Clamp(own.Active / _groupActive * 100, 0, 100);
    }
}
