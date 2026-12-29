using System.IO;
using System.Text.Json;
using AionDPS.Combat;

namespace AionDPS.Aion2;

/// <summary>A monster's (or a player's) skill that has begun: the game's "windup" frame. It names the caster, the
/// skill, whom it is aimed at and how long the cast takes; the damage follows a moment after the cast has ended.</summary>
public readonly record struct CastNotice(
    int Actor, int SkillId, int Target, DateTime Start, int DurationMs, double Facing, float X, float Y, float Z, bool HasPosition)
{
    public DateTime End => Start.AddMilliseconds(DurationMs);
}

/// <summary>An effect put on an entity (the game's buff frames). <see cref="DurationMs"/> is -1 for one that stays until it is taken off.</summary>
public readonly record struct BuffNotice(DateTime At, int Target, int Instance, int EffectId, int SkillId, int DurationMs, int Caster)
{
    public DateTime? Ends => DurationMs < 0 ? null : At.AddMilliseconds(DurationMs);
}

/// <summary>What the meter has learnt about one skill from watching it: how often it hit more than its target (an area),
/// when its damage lands after the cast has ended, and the highest hit it did.</summary>
public sealed class SkillLesson
{
    public int Seen { get; set; }

    /// <summary>Uses that hit more than one player, or someone other than the target.</summary>
    public int Wide { get; set; }

    /// <summary>Uses that hit only the one it was aimed at.</summary>
    public int Single { get; set; }

    /// <summary>The last delays (ms) between the end of the cast and the first hit on a player.</summary>
    public List<int> Land { get; set; } = new();

    /// <summary>The highest hit on the local player / on any player.</summary>
    public long MaxOnYou { get; set; }

    public long MaxAny { get; set; }

    public int CastMs { get; set; }

    /// <summary>How far (cm) players that this skill hit stood from where it was wound up: what the replay draws its area from.</summary>
    public List<int> Reach { get; set; } = new();

    /// <summary>The radius of the skill's area: 110 % of the 85th percentile of <see cref="Reach"/> and half a metre more, once five hits agree to count; null before.</summary>
    public int? RadiusCm
    {
        get
        {
            if (Reach.Count < 5)
            {
                return null;
            }

            var sorted = Reach.OrderBy(v => v).ToList();
            double p85 = sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(sorted.Count * 0.85) - 1)];
            return (int)Math.Clamp(p85 * 1.1 + 50, 200, 8500);
        }
    }

    /// <summary>An area when it has hit several players, in at least a quarter of its uses.</summary>
    public bool IsArea => Wide >= 1 && Wide * 4 >= Single;

    /// <summary>The delay from the end of the cast to the damage, once at least three observations agree within 200 ms
    /// (the median of them); null until then - a guess would mislead a dodge.</summary>
    public int? LandMs
    {
        get
        {
            if (Land.Count < 3)
            {
                return null;
            }

            int min = Land.Min();
            int max = Land.Max();
            if (max - min > 200)
            {
                return null;
            }

            int median = Land.OrderBy(v => v).ElementAt(Land.Count / 2);
            return median >= 150 ? median : null;
        }
    }
}

/// <summary>A cast as the overlay shows it.</summary>
public sealed record CastView(CastNotice Notice, bool IsArea, int? LandMs, long MaxOnYou, long MaxAny, bool Stopped);

/// <summary>
/// What the packet stream says about fights beyond damage: skills that are being cast (and how long), whom an entity last
/// aimed at, and the effects on each entity. Fed from the capture thread by <see cref="Protocol.Aion2FrameDecoder"/>, read by
/// the overlays on the UI thread, so everything sits behind one lock.
/// </summary>
public sealed class Aion2CombatState
{
    /// <summary>A cast stays known this long after it ended (its damage lands, the area is learnt).</summary>
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(4);

    private const int MaxActive = 200;
    private const int MaxLessons = 250;
    private const int MaxLandSamples = 6;
    private const int MaxBuffsPerTarget = 80;
    private const int MaxTargets = 3000;

    private readonly object _gate = new();
    private readonly Func<int, int?> _ownerOf;

    /// <param name="ownerOf">The player who summoned an entity: what a wall, a spirit or an aura puts on somebody is that player's.</param>
    public Aion2CombatState(Func<int, int?>? ownerOf = null) => _ownerOf = ownerOf ?? (_ => null);

    /// <summary>The effect as its player's when a summon gave it. Only the effects of the classes: ids are used again, and a monster's effect stays the monster's.</summary>
    private BuffEvent Owned(BuffEvent buff) => buff.SkillId is >= 11_000_000 and < 20_000_000 && _ownerOf(buff.Caster) is { } owner ? buff with { Caster = owner } : buff;

    private readonly List<ActiveCast> _active = new();
    private readonly Dictionary<int, SkillLesson> _lessons = new();
    private readonly Dictionary<int, (int Target, DateTime At)> _lastAim = new();
    private readonly Dictionary<int, Dictionary<int, BuffNotice>> _buffs = new();
    private bool _dirty;
    private readonly List<SkillUse> _uses = new();
    private readonly Dictionary<int, TrackBuffer> _tracks = new();
    private readonly List<WindupRecord> _windupLog = new();
    private readonly List<DeathRecord> _deathLog = new();
    private readonly List<TargetChange> _targetLog = new();
    private readonly Dictionary<int, int> _targetNow = new();
    private readonly List<(int Entity, DateTime At)> _reviveLog = new();
    private readonly List<BuffEvent> _buffLog = new();
    private readonly List<StaggerEvent> _staggerLog = new();
    private readonly List<CooldownMark> _cooldownLog = new();
    private readonly Dictionary<int, int> _cooldownLeft = new();
    private const int MaxLog = 200_000;

    /// <summary>
    /// The skill uses and effects are by far the biggest logs (a crowded stay adds about 26,000 of each a minute), so they hold more: 2,097,152 is the size the list grows to anyway,
    /// so this costs no extra copy. About 32 bytes an entry, so at most about 130 MB for both together.
    /// </summary>
    private const int MaxBigLog = 2_000_000;

    /// <summary>The time of the newest skill use / effect thrown away because its log was full (null: nothing was). A fight after this time has all its entries, one before it may miss some.</summary>
    private DateTime? _usesCutAt, _buffsCutAt;

    /// <summary>Where the learnt skills are kept between sessions; null keeps them in memory only (replays, pictures, tests).</summary>
    public string? FilePath { get; set; }

    private sealed class ActiveCast
    {
        public ActiveCast(CastNotice notice) => Notice = notice;

        public CastNotice Notice { get; }
        public HashSet<int> Victims { get; } = new();
        public bool Landed;
        public bool Stopped;
        public bool Finished;
    }

    public void Clear()
    {
        lock (_gate)
        {
            _active.Clear();
            _lastAim.Clear();
            _targetNow.Clear();
            _buffs.Clear();
        }
    }

    // ---- where everyone was: the replay's tracks ---------------------------------------------------------------

    private const int MaxTrackPoints = 20_000;
    private const int MaxTracks = 800;

    /// <summary>A step faster than this (cm per second) is a jump: it counts only once the next reading agrees with it.</summary>
    private const double JumpSpeed = 3500;

    private sealed class TrackBuffer
    {
        public readonly List<(DateTime At, float X, float Y)> Points = new();
        public (DateTime At, float X, float Y)? Pending;

        public void Add(DateTime at, float x, float y)
        {
            if (Points.Count == 0)
            {
                Points.Add((at, x, y));
                return;
            }

            var last = Points[^1];
            double dt = (at - last.At).TotalSeconds;
            if (dt < 0.15)
            {
                return; // a point every 150 ms is plenty
            }

            double speed = Math.Sqrt((x - last.X) * (x - last.X) + (y - last.Y) * (y - last.Y)) / dt;
            if (speed > JumpSpeed && dt < 5)
            {
                if (Pending is { } pending && Math.Abs(x - pending.X) < 600 && Math.Abs(y - pending.Y) < 600)
                {
                    Points.Add(pending); // two readings agree: it really moved there
                    Pending = null;
                }
                else
                {
                    Pending = (at, x, y);
                    return;
                }
            }

            Pending = null;
            if (Points.Count >= MaxTrackPoints)
            {
                Points.RemoveRange(0, MaxTrackPoints / 4);
            }

            Points.Add((at, x, y));
        }

        /// <summary>Where it was at a moment, between the two readings around it; null when none is within a second and a half.</summary>
        public (float X, float Y)? At(DateTime at)
        {
            if (Points.Count == 0)
            {
                return null;
            }

            int i = Points.FindLastIndex(p => p.At <= at);
            if (i < 0)
            {
                return (at - Points[0].At).TotalSeconds > -1.5 ? (Points[0].X, Points[0].Y) : null;
            }

            var a = Points[i];
            if (i == Points.Count - 1)
            {
                return (at - a.At).TotalSeconds <= 1.5 ? (a.X, a.Y) : null;
            }

            var b = Points[i + 1];
            double span = (b.At - a.At).TotalSeconds;
            if ((at - a.At).TotalSeconds > 1.5 || (b.At - at).TotalSeconds > 1.5)
            {
                return null;
            }

            double f = span > 0 ? (at - a.At).TotalSeconds / span : 0;
            return ((float)(a.X + (b.X - a.X) * f), (float)(a.Y + (b.Y - a.Y) * f));
        }
    }

    /// <summary>A position reading of any entity (the game sends them with its movements and skills). Places in centimetres.</summary>
    public void NotePosition(DateTime at, int entity, float x, float y)
    {
        lock (_gate)
        {
            if (!_tracks.TryGetValue(entity, out TrackBuffer? track))
            {
                if (_tracks.Count >= MaxTracks)
                {
                    int stale = _tracks.OrderBy(kv => kv.Value.Points.Count == 0 ? DateTime.MinValue : kv.Value.Points[^1].At).First().Key;
                    _tracks.Remove(stale);
                }

                track = new TrackBuffer();
                _tracks[entity] = track;
            }

            track.Add(at, x, y);
        }
    }

    /// <summary>An actor changed his target (0 = none). The game repeats nothing, but a repeat is dropped anyway.</summary>
    public void NoteTarget(int actor, int target, DateTime at)
    {
        lock (_gate)
        {
            if (_targetNow.TryGetValue(actor, out int before) && before == target)
            {
                return;
            }

            _targetNow[actor] = target;
            if (_targetNow.Count > 5000)
            {
                _targetNow.Clear();
            }

            Append(_targetLog, new TargetChange(at, actor, target));
        }
    }

    /// <summary>The target changes of a window, with for every actor the last change before it (so the target at the start is known).</summary>
    private List<TargetChange> TargetsIn(DateTime from, DateTime to)
    {
        var result = new List<TargetChange>();
        var before = new Dictionary<int, TargetChange>();
        foreach (TargetChange t in _targetLog)
        {
            if (t.At < from)
            {
                before[t.Actor] = t;
            }
            else if (t.At <= to)
            {
                result.Add(t);
            }
        }

        result.InsertRange(0, before.Values.Where(b => b.Target != 0).Select(b => b with { At = from }));
        return result;
    }

    public void NoteDeath(int entity, DateTime at)
    {
        lock (_gate)
        {
            Append(_deathLog, new DeathRecord(at, entity));
        }
    }

    /// <summary>An entity that had 0 hit points is at a reading above 0 again: it was revived.</summary>
    public void NoteRevive(int entity, DateTime at)
    {
        lock (_gate)
        {
            Append(_reviveLog, (entity, at));
        }
    }

    /// <summary>The deaths between two moments with the moment of the revive (null: none in the log). The game repeats a 0 reading, so a second death
    /// with no revive in between is the same one.</summary>
    public List<DeathRecord> DeathsIn(DateTime from, DateTime to, Func<int, bool>? keep = null)
    {
        lock (_gate)
        {
            var result = new List<DeathRecord>();
            var lastOf = new Dictionary<int, DeathRecord>();
            foreach (DeathRecord death in _deathLog.Where(d => d.At >= from && d.At <= to && (keep is null || keep(d.Entity))))
            {
                DateTime? revived = _reviveLog.Where(r => r.Entity == death.Entity && r.At > death.At).Select(r => (DateTime?)r.At).OrderBy(r => r).FirstOrDefault();
                if (lastOf.TryGetValue(death.Entity, out DeathRecord before) && before.RevivedAt == revived)
                {
                    continue; // repeated 0 reading
                }

                var record = death with { RevivedAt = revived };
                lastOf[death.Entity] = record;
                result.Add(record);
            }

            return result;
        }
    }

    /// <summary>Where an entity was at a moment (see <see cref="TrackBuffer.At"/>).</summary>
    public (float X, float Y)? PositionAt(int entity, DateTime at)
    {
        lock (_gate)
        {
            return _tracks.TryGetValue(entity, out TrackBuffer? track) ? track.At(at) : null;
        }
    }

    // ---- casts -----------------------------------------------------------------------------------------------

    public void NoteWindup(CastNotice cast)
    {
        lock (_gate)
        {
            Prune(cast.Start);
            _active.RemoveAll(a => a.Notice.Actor == cast.Actor && a.Notice.SkillId == cast.SkillId && a.Notice.Start == cast.Start);
            if (_active.Count >= MaxActive)
            {
                _active.RemoveAt(0);
            }

            _active.Add(new ActiveCast(cast));
            Append(_windupLog, new WindupRecord(cast.Start, cast.Actor, cast.SkillId, cast.Target, cast.DurationMs, cast.Facing, (int)cast.X, (int)cast.Y, cast.HasPosition));
            _lastAim[cast.Actor] = (cast.Target, cast.Start);
            Lesson(cast.SkillId).CastMs = cast.DurationMs;
        }
    }

    /// <summary>A skill used by <paramref name="actor"/> on <paramref name="target"/> (a cast notice or a hit): remembered as what
    /// the actor is aiming at, which is what "the target of the target" reads.</summary>
    public void NoteAim(int actor, int target, DateTime at)
    {
        if (target <= 0 || actor <= 0)
        {
            return;
        }

        lock (_gate)
        {
            _lastAim[actor] = (target, at);
            if (_lastAim.Count > 6000)
            {
                foreach (int key in _lastAim.Where(kv => at - kv.Value.At > TimeSpan.FromMinutes(5)).Select(kv => kv.Key).ToList())
                {
                    _lastAim.Remove(key);
                }
            }
        }
    }

    /// <summary>
    /// The one an entity has selected right now when the game said so (frames 0x3238 / 0x3138: no age limit, it holds until the entity changes or drops it), else the one it last aimed a skill at,
    /// when that was no longer ago than <paramref name="maxAge"/>.
    /// </summary>
    public int? TargetOf(int entity, DateTime now, TimeSpan maxAge)
    {
        lock (_gate)
        {
            if (_targetNow.TryGetValue(entity, out int selected) && selected != 0)
            {
                return selected;
            }

            return _lastAim.TryGetValue(entity, out var aim) && now - aim.At <= maxAge && aim.At <= now + TimeSpan.FromSeconds(2) ? aim.Target : null;
        }
    }

    /// <summary>A hit with damage: closes in on which casts it belongs to and what the skill does.</summary>
    public void NoteHit(DateTime at, int actor, int target, int skillId, long amount, bool targetIsPlayer, bool targetIsLocal)
    {
        lock (_gate)
        {
            SkillLesson? lesson = null;
            if (targetIsPlayer)
            {
                lesson = Lesson(skillId);
                lesson.MaxAny = Math.Max(lesson.MaxAny, amount);
                if (targetIsLocal)
                {
                    lesson.MaxOnYou = Math.Max(lesson.MaxOnYou, amount);
                }

                _dirty = true;
            }

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                ActiveCast cast = _active[i];
                if (cast.Notice.Actor != actor || cast.Notice.SkillId != skillId)
                {
                    continue;
                }

                if (at < cast.Notice.Start || at > cast.Notice.End + Linger)
                {
                    continue;
                }

                if (targetIsPlayer)
                {
                    cast.Victims.Add(target);
                    if (cast.Notice.HasPosition && at >= cast.Notice.End - TimeSpan.FromMilliseconds(300) && _tracks.TryGetValue(target, out TrackBuffer? victimTrack)
                        && victimTrack.At(at) is { } place)
                    {
                        // how far from the place the skill was wound up this player stood when it hit: what the area is learnt from
                        double reach = Math.Sqrt((place.X - cast.Notice.X) * (place.X - cast.Notice.X) + (place.Y - cast.Notice.Y) * (place.Y - cast.Notice.Y));
                        if (reach >= 25)
                        {
                            SkillLesson l = lesson ?? Lesson(skillId);
                            l.Reach.Add((int)reach);
                            if (l.Reach.Count > 60)
                            {
                                l.Reach.RemoveAt(0);
                            }
                        }
                    }

                    if (!cast.Landed && at >= cast.Notice.End - TimeSpan.FromMilliseconds(100))
                    {
                        cast.Landed = true;
                        int delay = (int)(at - cast.Notice.End).TotalMilliseconds;
                        if (delay is >= 0 and <= 3500)
                        {
                            SkillLesson l = lesson ?? Lesson(skillId);
                            l.Land.Add(delay);
                            if (l.Land.Count > MaxLandSamples)
                            {
                                l.Land.RemoveAt(0);
                            }
                        }
                    }
                }

                break;
            }
        }
    }

    /// <summary>The entity died or left: its casts are over ("stopped"), they do not run on to the end.</summary>
    public void NoteGone(int entity, DateTime at)
    {
        lock (_gate)
        {
            foreach (ActiveCast cast in _active.Where(c => c.Notice.Actor == entity && !c.Finished && at < c.Notice.End))
            {
                cast.Stopped = true;
            }

            _lastAim.Remove(entity);
        }
    }

    /// <summary>The casts that are running at <paramref name="now"/> (not yet ended, or ended for less than <paramref name="grace"/>), soonest to end first.</summary>
    public IReadOnlyList<CastView> Casts(DateTime now, TimeSpan grace)
    {
        lock (_gate)
        {
            Prune(now);
            var list = new List<CastView>();
            foreach (ActiveCast cast in _active)
            {
                if (cast.Stopped || now < cast.Notice.Start || now > cast.Notice.End + grace)
                {
                    continue;
                }

                SkillLesson? lesson = _lessons.GetValueOrDefault(cast.Notice.SkillId);
                bool aimedAtSelf = cast.Notice.Target == cast.Notice.Actor || cast.Notice.Target <= 0;
                list.Add(new CastView(cast.Notice, aimedAtSelf || (lesson?.IsArea ?? false), lesson?.LandMs, lesson?.MaxOnYou ?? 0, lesson?.MaxAny ?? 0, cast.Stopped));
            }

            return list.OrderBy(c => c.Notice.End).ToList();
        }
    }

    /// <summary>Every skill learnt, most seen first (diagnostics and the replay command).</summary>
    public IReadOnlyList<(int SkillId, SkillLesson Lesson)> Lessons()
    {
        lock (_gate)
        {
            Prune(DateTime.Now);
            return _lessons.OrderByDescending(kv => kv.Value.Seen).Select(kv => (kv.Key, kv.Value)).ToList();
        }
    }

    public SkillLesson? LessonOf(int skillId)
    {
        lock (_gate)
        {
            return _lessons.GetValueOrDefault(skillId);
        }
    }

    private SkillLesson Lesson(int skillId)
    {
        if (!_lessons.TryGetValue(skillId, out SkillLesson? lesson))
        {
            lesson = new SkillLesson();
            _lessons[skillId] = lesson;
            if (_lessons.Count > MaxLessons)
            {
                int drop = _lessons.OrderBy(kv => kv.Value.Seen).First().Key;
                _lessons.Remove(drop);
            }
        }

        return lesson;
    }

    /// <summary>Finishes the casts that are over: counts who they hit (an area or not) and drops the old ones.</summary>
    private void Prune(DateTime now)
    {
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            ActiveCast cast = _active[i];
            if (cast.Finished || now <= cast.Notice.End + Linger)
            {
                if (cast.Finished && now > cast.Notice.End + Linger + TimeSpan.FromSeconds(30))
                {
                    _active.RemoveAt(i);
                }

                continue;
            }

            cast.Finished = true;
            if (cast.Stopped)
            {
                continue;
            }

            SkillLesson lesson = Lesson(cast.Notice.SkillId);
            lesson.Seen++;
            if (cast.Victims.Count >= 2 || (cast.Victims.Count == 1 && cast.Notice.Target > 0 && !cast.Victims.Contains(cast.Notice.Target)))
            {
                lesson.Wide++;
            }
            else if (cast.Victims.Count == 1)
            {
                lesson.Single++;
            }

            _dirty = true;
        }
    }

    // ---- the log of a fight: what the rotation and buff views read -----------------------------------------------

    /// <summary>A skill a player used (the cast notice).</summary>
    public void NoteSkillUse(DateTime at, int actor, int skillId, int target = 0, int seq = -1, int aim = -1)
    {
        lock (_gate)
        {
            AppendBig(_uses, new SkillUse(at, actor, skillId, target, seq, aim), u => u.At, ref _usesCutAt);
        }
    }

    /// <summary>
    /// The player got a new combat id (a map change, or the same name on the same server under a new id): the damage events were already put under the new id
    /// (<see cref="History.SessionRecorder.MergeIds"/>), so the skills used, the effects, the places and everything else the log holds are put under it too. Without this a
    /// saved fight listed the same player twice: once in the damage, once in the rotation and the buffs.
    /// </summary>
    public void MergeIds(int from, int to)
    {
        if (from == to)
        {
            return;
        }

        int Map(int id) => id == from ? to : id;
        lock (_gate)
        {
            for (int i = 0; i < _uses.Count; i++)
            {
                if (_uses[i].Actor == from) { _uses[i] = _uses[i] with { Actor = to }; }
            }

            for (int i = 0; i < _buffLog.Count; i++)
            {
                if (_buffLog[i].Target == from || _buffLog[i].Caster == from) { _buffLog[i] = _buffLog[i] with { Target = Map(_buffLog[i].Target), Caster = Map(_buffLog[i].Caster) }; }
            }

            for (int i = 0; i < _staggerLog.Count; i++)
            {
                if (_staggerLog[i].Entity == from) { _staggerLog[i] = _staggerLog[i] with { Entity = to }; }
            }

            for (int i = 0; i < _windupLog.Count; i++)
            {
                if (_windupLog[i].Actor == from || _windupLog[i].Target == from) { _windupLog[i] = _windupLog[i] with { Actor = Map(_windupLog[i].Actor), Target = Map(_windupLog[i].Target) }; }
            }

            for (int i = 0; i < _deathLog.Count; i++)
            {
                if (_deathLog[i].Entity == from) { _deathLog[i] = _deathLog[i] with { Entity = to }; }
            }

            for (int i = 0; i < _reviveLog.Count; i++)
            {
                if (_reviveLog[i].Entity == from) { _reviveLog[i] = (to, _reviveLog[i].At); }
            }

            for (int i = 0; i < _cooldownLog.Count; i++)
            {
                if (_cooldownLog[i].Actor == from) { _cooldownLog[i] = _cooldownLog[i] with { Actor = to }; }
            }

            for (int i = 0; i < _targetLog.Count; i++)
            {
                if (_targetLog[i].Actor == from || _targetLog[i].Target == from) { _targetLog[i] = _targetLog[i] with { Actor = Map(_targetLog[i].Actor), Target = Map(_targetLog[i].Target) }; }
            }

            if (_targetNow.Remove(from, out int now))
            {
                _targetNow.TryAdd(to, now);
            }

            foreach (int key in _targetNow.Where(kv => kv.Value == from).Select(kv => kv.Key).ToList())
            {
                _targetNow[key] = to;
            }

            if (_tracks.Remove(from, out TrackBuffer? track))
            {
                if (_tracks.TryGetValue(to, out TrackBuffer? other))
                {
                    other.Points.AddRange(track.Points);
                    other.Points.Sort((a, b) => a.At.CompareTo(b.At));
                }
                else
                {
                    _tracks[to] = track;
                }
            }

            if (_buffs.Remove(from, out var buffsOf) && !_buffs.ContainsKey(to))
            {
                _buffs[to] = buffsOf;
            }

            if (_lastAim.Remove(from, out var aim) && !_lastAim.ContainsKey(to))
            {
                _lastAim[to] = aim;
            }
        }
    }

    /// <summary>
    /// A cooldown list of the local player arrived (<see cref="Aion2Cooldowns"/>): a skill that was ready and now has time left was used, one that had time left and now has
    /// none is ready again, one whose count jumped up before it ran out was used again. A skill met for the first time with time left is not a use (the cooldown began before we looked).
    /// Only skills (ids from 10,000,000) are kept, not the shared groups.
    /// </summary>
    public void NoteCooldowns(IReadOnlyList<CooldownEntry> entries, DateTime at, int actor)
    {
        lock (_gate)
        {
            foreach (CooldownEntry e in entries)
            {
                if (e.Id < 10_000_000)
                {
                    continue;
                }

                bool known = _cooldownLeft.TryGetValue(e.Id, out int before);
                _cooldownLeft[e.Id] = e.Remaining;
                if (!known)
                {
                    continue;
                }

                if (before <= 0 && e.Remaining > 0)
                {
                    Append(_cooldownLog, new CooldownMark(at, actor, e.Id, false));
                }
                else if (before > 0 && e.Remaining <= 0)
                {
                    Append(_cooldownLog, new CooldownMark(at, actor, e.Id, true));
                }
                else if (before > 0 && e.Remaining > before + 200)
                {
                    Append(_cooldownLog, new CooldownMark(at, actor, e.Id, false)); // used again before it ran out
                }
            }
        }
    }

    /// <summary>The first thing <paramref name="actor"/> did since <paramref name="since"/> besides hitting: a skill used, or an effect it put on or renewed. Null when nothing yet.</summary>
    public DateTime? FirstActivity(int actor, DateTime since)
    {
        lock (_gate)
        {
            DateTime? first = null;
            foreach (SkillUse u in _uses)
            {
                if (u.Actor == actor && u.At >= since && (first is null || u.At < first))
                {
                    first = u.At;
                }
            }

            foreach (BuffEvent b in _buffLog)
            {
                if (b.Kind != BuffKind.End && b.Caster == actor && b.At >= since && (first is null || b.At < first))
                {
                    first = b.At;
                }
            }

            return first;
        }
    }

    public void NoteStagger(StaggerEvent stagger)
    {
        lock (_gate)
        {
            Append(_staggerLog, stagger);
        }
    }

    private static void Append<T>(List<T> list, T item)
    {
        if (list.Count >= MaxLog)
        {
            list.RemoveRange(0, MaxLog / 4);
        }

        list.Add(item);
    }

    private static void AppendBig<T>(List<T> list, T item, Func<T, DateTime> at, ref DateTime? cutAt)
    {
        if (list.Count >= MaxBigLog)
        {
            int drop = MaxBigLog / 4;
            DateTime newest = at(list[0]);
            for (int i = 1; i < drop; i++)
            {
                DateTime t = at(list[i]);
                if (t > newest)
                {
                    newest = t;
                }
            }

            cutAt = cutAt is { } was && was > newest ? was : newest;
            list.RemoveRange(0, drop);
        }

        list.Add(item);
    }

    /// <summary>What was logged between two moments. Effects are taken from a few minutes earlier, so one put on before the fight began still has its start.</summary>
    public FightExtras Slice(DateTime from, DateTime to, Func<int, string?> nameOf, Func<int, bool>? keep = null, Func<int, DateTime, DateTime, HpSeries?>? hpOf = null)
    {
        lock (_gate)
        {
            DateTime buffFrom = from - TimeSpan.FromMinutes(10);
            var uses = _uses.Where(u => u.At >= from && u.At <= to).ToList();
            var buffs = _buffLog.Where(b => b.At >= buffFrom && b.At <= to).Select(Owned).ToList(); // whose a summon is may only have come out after its first effect
            var staggers = _staggerLog.Where(s => s.At >= from && s.At <= to).ToList();
            var ids = new HashSet<int>();
            foreach (SkillUse u in uses) { ids.Add(u.Actor); }
            foreach (BuffEvent b in buffs) { ids.Add(b.Target); ids.Add(b.Caster); }
            foreach (StaggerEvent s in staggers) { ids.Add(s.Entity); }
            var names = new Dictionary<int, string>();
            foreach (int id in ids)
            {
                if (nameOf(id) is { Length: > 0 } name)
                {
                    names[id] = name;
                }
            }

            // the replay: the places of the entities that matter (the group, the bosses), their windups, deaths and the bosses' health
            List<PositionTrack>? tracks = null;
            List<WindupRecord>? windups = null;
            // The deaths go with every slice (the upload reads them too, and it passes no filter): only the replay asks for the places and the windups.
            List<DeathRecord>? deaths = DeathsIn(from, to, keep);
            List<HpSeries>? hp = null;
            if (keep is not null)
            {
                tracks = new List<PositionTrack>();
                foreach (var (entity, buffer) in _tracks)
                {
                    if (!keep(entity))
                    {
                        continue;
                    }

                    int first = Math.Max(0, buffer.Points.FindLastIndex(p => p.At <= from));
                    var points = buffer.Points.Skip(first).TakeWhile(p => p.At <= to).ToList();
                    // one point is enough for a monster that stood where it appeared (the replay holds it there); the replay builder asks a walk of a player
                    if (points.Count < 1)
                    {
                        continue;
                    }

                    DateTime origin = points[0].At;
                    tracks.Add(new PositionTrack(entity, origin, points.Select(p => (int)(p.At - origin).TotalMilliseconds).ToArray(),
                        points.Select(p => (int)p.X).ToArray(), points.Select(p => (int)p.Y).ToArray()));
                    names.TryAdd(entity, nameOf(entity) ?? "");
                }

                windups = _windupLog.Where(w => w.At >= from && w.At <= to && keep(w.Actor)).ToList();
                if (hpOf is not null)
                {
                    hp = tracks.Select(t => hpOf(t.Entity, from, to)).Where(h => h is not null).Select(h => h!).ToList();
                }
            }

            List<TargetChange> targets = TargetsIn(from, to);
            var cooldowns = _cooldownLog.Where(c => c.At >= from && c.At <= to).ToList();
            return new FightExtras(uses, buffs, staggers, names, tracks, windups, deaths, hp, targets.Count > 0 ? targets : null, cooldowns.Count > 0 ? cooldowns : null,
                _usesCutAt is { } uc && uc >= from ? uc : null, _buffsCutAt is { } bc && bc >= buffFrom ? bc : null);
        }
    }

    // ---- effects ---------------------------------------------------------------------------------------------

    public void NoteBuff(BuffNotice buff, bool renewed = false)
    {
        lock (_gate)
        {
            AppendBig(_buffLog, Owned(new BuffEvent(buff.At, renewed ? BuffKind.Renewed : BuffKind.On, buff.Target, buff.Instance, buff.SkillId, buff.Caster, buff.DurationMs, buff.EffectId / 10 == buff.SkillId ? buff.EffectId % 10 : 0)), b => b.At, ref _buffsCutAt);
            if (!_buffs.TryGetValue(buff.Target, out var byInstance))
            {
                if (_buffs.Count >= MaxTargets)
                {
                    _buffs.Remove(_buffs.Keys.First());
                }

                byInstance = new Dictionary<int, BuffNotice>();
                _buffs[buff.Target] = byInstance;
            }

            if (byInstance.Count >= MaxBuffsPerTarget && !byInstance.ContainsKey(buff.Instance))
            {
                int oldest = byInstance.OrderBy(kv => kv.Value.At).First().Key;
                byInstance.Remove(oldest);
            }

            byInstance[buff.Instance] = buff;
        }
    }

    public void NoteBuffEnd(int target, int instance, DateTime? at = null)
    {
        lock (_gate)
        {
            if (at is DateTime when)
            {
                AppendBig(_buffLog, new BuffEvent(when, BuffKind.End, target, instance, 0, 0, 0), b => b.At, ref _buffsCutAt);
            }

            if (_buffs.TryGetValue(target, out var byInstance))
            {
                byInstance.Remove(instance);
            }
        }
    }

    /// <summary>The effects on an entity that are still running at <paramref name="now"/>, newest first.</summary>
    public IReadOnlyList<BuffNotice> BuffsOn(int target, DateTime now)
    {
        lock (_gate)
        {
            if (!_buffs.TryGetValue(target, out var byInstance))
            {
                return Array.Empty<BuffNotice>();
            }

            return byInstance.Values.Where(b => b.Ends is not { } end || end > now).OrderByDescending(b => b.At).ToList();
        }
    }

    public void ForgetEntity(int entity)
    {
        lock (_gate)
        {
            _buffs.Remove(entity);
            _lastAim.Remove(entity);
            _targetNow.Remove(entity);
        }
    }

    // ---- what is learnt, kept between sessions -----------------------------------------------------------------

    private sealed class FileShape
    {
        public int Version { get; set; } = 1;
        public Dictionary<string, SkillLesson> Skills { get; set; } = new();
    }

    public void Load()
    {
        if (FilePath is not { Length: > 0 } path || !File.Exists(path))
        {
            return;
        }

        try
        {
            FileShape? shape = JsonSerializer.Deserialize<FileShape>(File.ReadAllText(path));
            if (shape is null || shape.Version != 1)
            {
                return;
            }

            lock (_gate)
            {
                foreach (var (key, lesson) in shape.Skills)
                {
                    if (int.TryParse(key, out int id))
                    {
                        _lessons[id] = lesson;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // a damaged file only costs what was learnt; the next save writes a new one
        }
    }

    /// <summary>Writes what was learnt when it changed. Called now and then from the UI thread and when the meter closes.</summary>
    public void SaveIfChanged()
    {
        if (FilePath is not { Length: > 0 } path)
        {
            return;
        }

        string json;
        lock (_gate)
        {
            if (!_dirty)
            {
                return;
            }

            _dirty = false;
            Prune(DateTime.Now);
            var shape = new FileShape();
            foreach (var (id, lesson) in _lessons.Where(kv => kv.Value.Seen > 0 || kv.Value.MaxOnYou > 0).OrderByDescending(kv => kv.Value.Seen).Take(MaxLessons))
            {
                shape.Skills[id.ToString()] = lesson;
            }

            json = JsonSerializer.Serialize(shape);
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // not worth a message: the lessons are relearnt
        }
    }
}
