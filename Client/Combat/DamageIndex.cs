namespace AionDPS.Combat;

/// <summary>
/// Running totals over <see cref="LiveAggregator.Events"/>, kept up to date by looking only at the events that came in since
/// the last look. The list on screen used to be worked out again from the whole history once a second - per player, with a sort
/// in it - which a raid or a hundred fights at once turned into seconds per refresh. Everything here answers exactly what
/// that rescan answered (the stress test compares the two), so a total never differs, only the cost does.
/// <para>
/// The index only ever appends. Anything that rewrites events already counted (Clear, a summon credited to its owner,
/// two ids merged) changes <see cref="LiveAggregator.Version"/>, and the index then starts over from the first event.
/// </para>
/// </summary>
public sealed class DamageIndex
{
    /// <summary>Damage dealt by one source: total and the time of its first and last hit (the rate's base).</summary>
    public sealed class Stats
    {
        public long Sum;
        /// <summary>How many hits were counted.</summary>
        public int Hits;
        /// <summary>The part of <see cref="Sum"/> that is estimated (see <see cref="DamageEvent.Estimated"/>).</summary>
        public long EstimatedSum;
        public DateTime First = DateTime.MaxValue;
        public DateTime Last = DateTime.MinValue;

        internal void Add(DamageEvent ev)
        {
            Sum += ev.Amount;
            Hits++;
            if (ev.Estimated)
            {
                EstimatedSum += ev.Amount;
            }

            if (ev.Timestamp < First)
            {
                First = ev.Timestamp;
            }

            if (ev.Timestamp > Last)
            {
                Last = ev.Timestamp;
            }
        }

        /// <summary>Wall-clock rate as <see cref="DpsCalculator.AllDpsWallClock"/> gives it: null for a single instant.</summary>
        public double? Rate
        {
            get
            {
                double seconds = (Last - First).TotalSeconds;
                return seconds > 0 ? Sum / seconds : null;
            }
        }
    }

    private LiveAggregator? _aggregator;
    private int _version = -1;
    private int _consumed;

    // Every damage event (heals are not damage).
    public readonly Dictionary<int, Stats> BySource = new();
    public readonly Dictionary<int, long> TakenByTarget = new();
    public long DamageCount { get; private set; }
    public DateTime DamageFirst { get; private set; } = DateTime.MaxValue;
    public DateTime DamageLast { get; private set; } = DateTime.MinValue;

    /// <summary>Heals, in arrival order (they are few next to the hits).</summary>
    public readonly List<DamageEvent> Heals = new();

    /// <summary>When each player was active (hits and heals): the base of the active share.</summary>
    public readonly ActivityMeter Activity = new();

    /// <summary>The distinct targets of damage so far.</summary>
    public readonly HashSet<int> Targets = new();

    /// <summary>The sources of which at least one hit was left out (see <see cref="Update"/>).</summary>
    public readonly HashSet<int> LeftOut = new();

    /// <summary>Takes in the events added since the last call. Hits <paramref name="leaveOut"/> says yes to are not counted; when its answer changes for hits already
    /// taken in, the caller has to <see cref="StartOver"/>.</summary>
    public void Update(LiveAggregator aggregator, Func<DamageEvent, bool>? leaveOut = null)
    {
        IReadOnlyList<DamageEvent> events = aggregator.Events;
        if (!ReferenceEquals(aggregator, _aggregator) || aggregator.Version != _version || events.Count < _consumed)
        {
            Reset();
            _aggregator = aggregator;
            _version = aggregator.Version;
        }

        for (; _consumed < events.Count; _consumed++)
        {
            DamageEvent ev = events[_consumed];
            if (!ev.IsHeal && leaveOut?.Invoke(ev) == true)
            {
                LeftOut.Add(ev.SourceObjectId);
                continue;
            }

            Activity.Add(ev.SourceObjectId, ev.Timestamp);
            if (ev.IsHeal)
            {
                Heals.Add(ev);
                continue;
            }

            if (!BySource.TryGetValue(ev.SourceObjectId, out Stats? stats))
            {
                BySource[ev.SourceObjectId] = stats = new Stats();
            }

            stats.Add(ev);
            TakenByTarget[ev.TargetObjectId] = TakenByTarget.GetValueOrDefault(ev.TargetObjectId) + ev.Amount;
            Targets.Add(ev.TargetObjectId);
            DamageCount++;
            DamageFirst = ev.Timestamp < DamageFirst ? ev.Timestamp : DamageFirst;
            DamageLast = ev.Timestamp > DamageLast ? ev.Timestamp : DamageLast;
        }
    }

    /// <summary>The next <see cref="Update"/> counts everything from the first event again.</summary>
    public void StartOver() => _aggregator = null;

    private void Reset()
    {
        _consumed = 0;
        BySource.Clear();
        TakenByTarget.Clear();
        Targets.Clear();
        LeftOut.Clear();
        Heals.Clear();
        Activity.Clear();
        DamageCount = 0;
        DamageFirst = DateTime.MaxValue;
        DamageLast = DateTime.MinValue;
    }
}
