using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using AionDPS.Combat.Sources;

namespace AionDPS.History;

/// <summary>What the server said about one target's hit points during a stay: the highest value seen, the readings and the moments it came back to full health.</summary>
public sealed record TargetHp(long Highest, IReadOnlyList<HpSample> Samples, IReadOnlyList<DateTime> Resets);

/// <summary>What a saved log keeps of a player besides the name: the game's permanent character id (it survives a rename and a new session, unlike the combat id), the server and
/// the combat power (the party roster's value). Null where the capture did not know it.</summary>
public sealed record PlayerMeta(int? CharacterId, int? ServerId, int? CombatPower);

public enum SessionKind
{
    Map,
    Instance,
}

/// <summary>One stay in one map or instance: from the zone change that began it to the one that ended it. Its events are its own
/// (a LiveAggregator each), so any session can be shown, saved or dropped without touching the others.</summary>
public sealed class SessionInfo
{
    public SessionInfo(int number, int zoneId, SessionKind kind, DateTime start)
    {
        Number = number;
        ZoneId = zoneId;
        Kind = kind;
        Start = start;
    }

    /// <summary>Counts up for the life of the recorder; the stable handle for the menu.</summary>
    public int Number { get; }

    /// <summary>The game's zone id; 0 for the stretch before the first zone frame (the meter started in the middle of a map).</summary>
    public int ZoneId { get; }

    public SessionKind Kind { get; }

    public DateTime Start { get; }

    /// <summary>Null while the player is still there.</summary>
    public DateTime? End { get; internal set; }

    public bool IsOpen => End is null;

    public LiveAggregator Data { get; } = new();

    /// <summary>Names and classes as they were while the session ran: the entity directory forgets or reuses ids later.</summary>
    public Dictionary<int, string> Names { get; } = new();

    public Dictionary<int, string> Classes { get; } = new();

    /// <summary>The bosses of the stay that are in the boss catalog: entity id -> the catalog's NPC id and the level of its spawn frame (0 = not known).</summary>
    public Dictionary<int, (int Npc, int Level)> Bosses { get; } = new();

    /// <summary>The own character's combat id in this stay (another character can be played in the next one); null while it is not known.</summary>
    public int? OwnId { get; internal set; }

    /// <summary>Character id, server and combat power of the players, as they were while the session ran (see <see cref="PlayerMeta"/>).</summary>
    public Dictionary<int, PlayerMeta> Players { get; } = new();

    /// <summary>The hit points of the stay's big targets (see <see cref="SessionRecorder.CaptureHp"/>); what the plausibility check holds the damage against.</summary>
    public Dictionary<int, TargetHp> Hp { get; } = new();

    /// <summary>The boss rages the server announced during the stay (see <see cref="EnrageMark"/>).</summary>
    public List<EnrageMark> Enrages { get; } = new();

    /// <summary>The attacks that missed or were resisted during the stay (see <see cref="AvoidKind"/>).</summary>
    public List<AvoidEvent> Avoids { get; } = new();

    /// <summary>The deaths of the stay (monsters, bosses, players) with the skill that did it and who the game names as the killer.</summary>
    public List<KillEvent> Kills { get; } = new();

    /// <summary>The capture's counters when the stay began and when it ended (or last was left); null for a stay loaded from a file or without a live capture.</summary>
    public CaptureCounters? CaptureStart { get; internal set; }

    public CaptureCounters? CaptureEnd { get; internal set; }

    /// <summary>The own character's setup when the stay began and when it ended, see <see cref="BuildSnapshot"/>.</summary>
    public BuildSnapshot? BuildStart { get; internal set; }

    public BuildSnapshot? BuildEnd { get; internal set; }

    /// <summary>What the capture knew of the players' level and gear when the stay ended, by combat id: of the others from the "player appeared" frame, of the own character (whom that frame
    /// never names) its equipment list.</summary>
    public Dictionary<int, Aion2SeenProfile> SeenProfiles { get; } = new();

    /// <summary>The finished analysis, kept while the session has not changed (see SessionAnalyzer).</summary>
    internal (int EventCount, SessionAnalysis Value)? CachedAnalysis { get; set; }

    /// <summary>The rotation, effect, stagger and replay data that came with a file the session was loaded from (null for a live session: that reads them from the capture).</summary>
    public Combat.FightExtras? Extras { get; set; }

    /// <summary>Kept by the user (written to a file or loaded from one): never dropped by the age or memory limits.</summary>
    public bool IsSaved { get; set; }

    /// <summary>Loaded from a file. Its ids belong to another run of the game, so it stays out of the "all" view and of id merging.</summary>
    public bool FromFile { get; init; }

    /// <summary>The time spent elsewhere while the stay was open again: the instance runs between two visits of the same map (see <see cref="SessionRecorder.Enter"/>).</summary>
    public TimeSpan Away { get; internal set; }

    /// <summary>The stay's length without the time spent away.</summary>
    public TimeSpan Duration(DateTime now) => (End ?? now) - Start - Away;
}

/// <summary>
/// Cuts the endless stream of damage events into sessions at every zone change (map to map, map to instance and back), and keeps them
/// apart from what the meter shows: the live view can be cleared or switched to another session while this goes on recording.
/// Stays that did nothing (no hit, under <see cref="TrivialStay"/>: a pass through a portal hall) are dropped when they end.
/// </summary>
public sealed class SessionRecorder
{
    /// <summary>A stay shorter than this without a single hit is not worth a menu entry.</summary>
    public static readonly TimeSpan TrivialStay = TimeSpan.FromMinutes(2);

    /// <summary>Ended sessions older than this are forgotten (saving one keeps it).</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    /// <summary>The most events held in memory over all sessions; the oldest ended sessions go first.</summary>
    public int MaxEvents { get; init; } = 2_000_000;

    private readonly Func<int, SessionKind> _kindOf;
    private readonly List<SessionInfo> _sessions = new();
    private int _nextNumber = 1;

    public SessionRecorder(Func<int, SessionKind> kindOf) => _kindOf = kindOf;

    /// <summary>Gives the name and class an id has right now; the names are kept with the session because the entity directory
    /// forgets or reuses ids later. A name that is still a placeholder ("Gladiator #331") is replaced when the real one arrives
    /// (<see cref="RefreshNames"/>) and a last time when the stay ends.</summary>
    public Func<int, (string? Name, string? Class)>? Identify { get; set; }

    /// <summary>The boss NPC id and level the capture knows for a monster id (see <see cref="SessionInfo.Bosses"/>); null for a player or a monster that is no boss of the catalog.</summary>
    public Func<int, (int Npc, int Level)?>? IdentifyBoss { get; set; }

    /// <summary>The permanent character id, server and combat power the capture knows for a player id; null for none of them or for a monster.</summary>
    public Func<int, PlayerMeta?>? IdentifyPlayer { get; set; }

    /// <summary>The capture's counters right now; what a stay's loss indicators are the change of (see <see cref="CaptureCounters"/>).</summary>
    public Func<CaptureCounters?>? CountersSource { get; set; }

    /// <summary>The own character's setup right now (see <see cref="BuildSnapshot"/>).</summary>
    public Func<BuildSnapshot?>? BuildSource { get; set; }

    /// <summary>What the capture knows of a player's level and equipment right now.</summary>
    public Func<int, Aion2SeenProfile?>? SeenProfileSource { get; set; }

    /// <summary>The own character's combat id right now (see <see cref="SessionInfo.OwnId"/>).</summary>
    public Func<int?>? OwnIdSource { get; set; }

    private void NoteStart(SessionInfo session)
    {
        session.CaptureStart ??= CountersSource?.Invoke();
        session.BuildStart ??= BuildSource?.Invoke();
    }

    /// <summary>Oldest first; the last one is <see cref="Current"/> once anything was recorded.</summary>
    public IReadOnlyList<SessionInfo> Sessions => _sessions;

    public SessionInfo? Current => _sessions.Count > 0 && _sessions[^1].IsOpen ? _sessions[^1] : null;

    /// <summary>The stay in which <paramref name="targetId"/> was hit last (null: in none), for the uploads: they read a fight from here and not from the list on show. The newest hit
    /// decides, because the game hands an id out again in another instance.</summary>
    public SessionInfo? LastFightWith(int targetId)
    {
        (SessionInfo? Stay, DateTime Hit) newest = default;
        foreach (SessionInfo stay in _sessions.Where(s => !s.FromFile && s.Data.Events.Count > 0).OrderByDescending(s => s.Data.Events[^1].Timestamp))
        {
            if (stay.Data.Events[^1].Timestamp <= newest.Hit)
            {
                break; // nothing in this stay or in the ones before it is newer
            }

            DateTime hit = stay.Data.Events.LastOrDefault(e => e.TargetObjectId == targetId && !e.IsHeal).Timestamp;
            if (hit > newest.Hit)
            {
                newest = (stay, hit);
            }
        }

        return newest.Stay;
    }

    /// <summary>Raised when a session starts or ends (not for every event).</summary>
    public event Action? Changed;

    /// <summary>Raised once a stay has ended and is kept (a stay too short and empty to keep is dropped without it): the moment to write it to a file.</summary>
    public event Action<SessionInfo>? Ended;

    /// <summary>
    /// Takes one poll's worth: the events before a zone change belong to the stay it ended, the ones after to the new stay.
    /// </summary>
    public void Feed(CombatBatch batch)
    {
        // A rage belongs to the stay it came in (the newest stay that began before it).
        foreach (EnrageMark mark in batch.EnrageMarks)
        {
            _sessions.Where(s => s.Start <= mark.Timestamp && (s.End is null || s.End >= mark.Timestamp)).MaxBy(s => s.Start)?.Enrages.Add(mark);
        }

        // An avoided attack and a kill belong to the stay they came in as well.
        foreach (AvoidEvent avoid in batch.Avoids)
        {
            (_sessions.Where(s => s.Start <= avoid.Timestamp && (s.End is null || s.End >= avoid.Timestamp)).MaxBy(s => s.Start) ?? Current)?.Avoids.Add(avoid);
        }

        foreach (KillEvent kill in batch.Kills)
        {
            (_sessions.Where(s => s.Start <= kill.Timestamp && (s.End is null || s.End >= kill.Timestamp)).MaxBy(s => s.Start) ?? Current)?.Kills.Add(kill);
        }

        IReadOnlyList<DamageEvent> events = batch.Damage;
        int next = 0;
        foreach (ZoneChange zone in batch.ZoneChanges)
        {
            int end = next;
            while (end < events.Count && events[end].Timestamp < zone.Timestamp)
            {
                end++;
            }

            AddRange(events, next, end);
            next = end;
            Enter(zone);
        }

        AddRange(events, next, events.Count);
    }

    /// <summary>Starts a stay in <paramref name="zone"/> and ends the one before. Coming back to a map after instance runs (and nothing else in between)
    /// picks up the stay the player left there, so the totals of that map are still on show; it moves to the end of the list as the current one.</summary>
    public void Enter(ZoneChange zone)
    {
        if (Current is { } open)
        {
            if (open.ZoneId == zone.ZoneId && !zone.Restart)
            {
                return;
            }

            Close(open, zone.Timestamp);
        }

        SessionKind kind = _kindOf(zone.ZoneId);
        if (kind == SessionKind.Map && ResumableStay(zone.ZoneId) is { } resumed)
        {
            resumed.Away += zone.Timestamp - resumed.End!.Value;
            resumed.End = null;
            _sessions.Remove(resumed);
            _sessions.Add(resumed);
            Changed?.Invoke();
            return;
        }

        var stay = new SessionInfo(_nextNumber++, zone.ZoneId, kind, zone.Timestamp);
        NoteStart(stay);
        _sessions.Add(stay);
        Prune(zone.Timestamp);
        Changed?.Invoke();
    }

    /// <summary>The latest stay of the live stream, looking past instance runs: it counts when it is this map and still unsaved.</summary>
    private SessionInfo? ResumableStay(int zoneId)
    {
        for (int i = _sessions.Count - 1; i >= 0; i--)
        {
            SessionInfo s = _sessions[i];
            if (s.FromFile || s.Kind == SessionKind.Instance)
            {
                continue;
            }

            return s.ZoneId == zoneId && !s.IsOpen && !s.IsSaved ? s : null;
        }

        return null;
    }

    /// <summary>Ends the open stay (the meter is closing or the capture stopped).</summary>
    public void CloseCurrent(DateTime now)
    {
        if (Current is { } open)
        {
            Close(open, now);
            Changed?.Invoke();
        }
    }

    /// <summary>Gives the hit-point readings of a target between two moments; the meter hands in what the capture's entity directory has.</summary>
    public Func<int, DateTime, DateTime, TargetHp?>? HpSource { get; set; }

    /// <summary>The targets that took the most damage in a stay and are big enough to be bosses: at least <see cref="BossMinDamage"/> and
    /// <see cref="BossMinHits"/> hits, players excluded.</summary>
    public static List<int> BossCandidates(SessionInfo session, int max = 5)
    {
        return session.Data.Events
            .Where(ev => !ev.IsHeal && ev.TargetObjectId != ev.SourceObjectId && !session.Classes.ContainsKey(ev.TargetObjectId))
            .GroupBy(ev => ev.TargetObjectId)
            .Select(g => (Id: g.Key, Damage: g.Sum(ev => ev.Amount), Hits: g.Count()))
            .Where(t => t.Damage >= BossMinDamage && t.Hits >= BossMinHits)
            .OrderByDescending(t => t.Damage)
            .Take(max)
            .Select(t => t.Id)
            .ToList();
    }

    public const long BossMinDamage = 50_000;
    public const int BossMinHits = 10;

    /// <summary>Takes the hit points of the stay's big targets from the capture, while it still has them; a stay loaded from a file brought its own.</summary>
    public void CaptureHp(SessionInfo session)
    {
        if (HpSource is not { } source || session.FromFile || session.Data.Events.Count == 0)
        {
            return;
        }

        DateTime end = session.End ?? session.Data.Events[^1].Timestamp;
        foreach (int id in BossCandidates(session))
        {
            if (source(id, session.Start, end) is { } hp)
            {
                session.Hp[id] = hp;
            }
        }
    }

    /// <summary>Takes from the capture who the own character is and what is known of the players' equipment; a stay loaded from a file brought its own.</summary>
    public void CaptureProfiles(SessionInfo session)
    {
        if (session.FromFile)
        {
            return;
        }

        if (OwnIdSource?.Invoke() is { } own && session.Classes.ContainsKey(own))
        {
            session.OwnId = own;
        }

        if (SeenProfileSource is not { } seen)
        {
            return;
        }

        foreach (int id in session.Players.Keys)
        {
            if (seen(id) is { } profile)
            {
                session.SeenProfiles[id] = profile;
            }
        }
    }

    private void Close(SessionInfo session, DateTime end)
    {
        RefreshNames(session);
        session.End = end;
        CaptureHp(session);
        session.CaptureEnd = CountersSource?.Invoke() ?? session.CaptureEnd;
        session.BuildEnd = BuildSource?.Invoke() ?? session.BuildEnd;
        CaptureProfiles(session);

        if (session.Data.Events.Count == 0 && end - session.Start < TrivialStay)
        {
            _sessions.Remove(session);
        }
        else if (session.Data.Events.Count > 0)
        {
            Ended?.Invoke(session);
        }
    }

    /// <summary>Asks again for the name and class of every id of the open stay (names arrive some time after the first hit).</summary>
    public void RefreshNames()
    {
        if (Current is { } open)
        {
            RefreshNames(open);
        }
    }

    private void RefreshNames(SessionInfo session)
    {
        if (Identify is not { } identify)
        {
            return;
        }

        foreach (int id in session.Names.Keys.ToList())
        {
            Remember(session, id, identify, replace: true);
        }
    }

    private void AddRange(IReadOnlyList<DamageEvent> events, int from, int to)
    {
        if (to <= from)
        {
            return;
        }

        SessionInfo session = Current ?? Open(events[from].Timestamp);
        var slice = new List<DamageEvent>(to - from);
        for (int i = from; i < to; i++)
        {
            slice.Add(events[i]);
            if (Identify is { } identify)
            {
                Remember(session, events[i].SourceObjectId, identify);
                Remember(session, events[i].TargetObjectId, identify);
            }
        }

        session.Data.IngestEvents(slice);
        Trim();
    }

    /// <summary>The first events came before any zone frame: that stay is of an unknown map, from the first hit on.</summary>
    private SessionInfo Open(DateTime start)
    {
        var session = new SessionInfo(_nextNumber++, 0, SessionKind.Map, start);
        NoteStart(session);
        _sessions.Add(session);
        Changed?.Invoke();
        return session;
    }

    private void Remember(SessionInfo session, int id, Func<int, (string? Name, string? Class)> identify, bool replace = false)
    {
        if (!replace && session.Names.ContainsKey(id))
        {
            return;
        }

        if (IdentifyBoss is { } boss && boss(id) is { } known)
        {
            session.Bosses[id] = known; // asked again at the end of the stay (replace), when the level of the spawn frame is there
        }

        (string? name, string? cls) = identify(id);
        if (name is not null)
        {
            session.Names[id] = name;
            if (cls is { Length: > 0 } and not "?")
            {
                session.Classes[id] = cls;
                if (IdentifyPlayer?.Invoke(id) is { } meta)
                {
                    // the newest reading wins, but a value the capture lost since is kept
                    session.Players[id] = session.Players.TryGetValue(id, out PlayerMeta? old)
                        ? new PlayerMeta(meta.CharacterId ?? old.CharacterId, meta.ServerId ?? old.ServerId, meta.CombatPower ?? old.CombatPower)
                        : meta;
                }
            }
        }
    }

    /// <summary>The player got a new combat id (a map change): the same player in every session, so the "All" view is one row.</summary>
    public void MergeIds(int from, int to)
    {
        foreach (SessionInfo session in _sessions.Where(s => !s.FromFile))
        {
            session.Data.MergeIds(from, to);
            if (session.OwnId == from)
            {
                session.OwnId = to;
            }

            if (session.Extras is { } kept)
            {
                try
                {
                    session.Extras = kept.Remap(id => id == from ? to : id); // the copy a stay made of the capture's log when it ended
                }
                catch (Exception ex)
                {
                    CrashLog.Write("merging the ids of a stay's log failed (the log keeps its old ids)", ex);
                }
            }

            if (session.Names.Remove(from, out string? name))
            {
                session.Names.TryAdd(to, name);
            }

            if (session.Classes.Remove(from, out string? cls))
            {
                session.Classes.TryAdd(to, cls);
            }

            if (session.Players.Remove(from, out PlayerMeta? meta))
            {
                session.Players.TryAdd(to, meta);
            }

            if (session.SeenProfiles.Remove(from, out Aion2SeenProfile? seen))
            {
                session.SeenProfiles.TryAdd(to, seen);
            }

            for (int i = 0; i < session.Kills.Count; i++)
            {
                KillEvent kill = session.Kills[i];
                if (kill.KillerObjectId == from || kill.VictimObjectId == from)
                {
                    session.Kills[i] = kill with
                    {
                        KillerObjectId = kill.KillerObjectId == from ? to : kill.KillerObjectId,
                        VictimObjectId = kill.VictimObjectId == from ? to : kill.VictimObjectId,
                    };
                }
            }

            for (int i = 0; i < session.Avoids.Count; i++)
            {
                AvoidEvent avoid = session.Avoids[i];
                if (avoid.SourceObjectId == from || avoid.TargetObjectId == from)
                {
                    session.Avoids[i] = avoid with
                    {
                        SourceObjectId = avoid.SourceObjectId == from ? to : avoid.SourceObjectId,
                        TargetObjectId = avoid.TargetObjectId == from ? to : avoid.TargetObjectId,
                    };
                }
            }
        }
    }

    /// <summary>A summon's earlier hits go to its owner once the owner is known.</summary>
    public void Reattribute(int summon, int owner)
    {
        foreach (SessionInfo session in _sessions.Where(s => !s.FromFile))
        {
            session.Data.Reattribute(summon, owner);
        }
    }

    /// <summary>The events of all sessions (or of one) in time order, for the "All" view.</summary>
    public List<DamageEvent> AllEvents() => _sessions.Where(s => !s.FromFile).SelectMany(s => s.Data.Events).OrderBy(e => e.Timestamp).ToList();

    public List<DamageEvent> AllShields() => _sessions.Where(s => !s.FromFile).SelectMany(s => s.Data.Shields).OrderBy(e => e.Timestamp).ToList();

    /// <summary>A session made outside the live stream (loaded from a file): it goes in by its start time, before the open stay.</summary>
    public SessionInfo Import(int zoneId, SessionKind kind, DateTime start, DateTime? end)
    {
        var session = new SessionInfo(_nextNumber++, zoneId, kind, start) { FromFile = true, IsSaved = true, End = end ?? start };
        int at = Current is null ? _sessions.Count : _sessions.Count - 1;
        while (at > 0 && _sessions[at - 1].Start > start)
        {
            at--;
        }

        _sessions.Insert(at, session);
        Changed?.Invoke();
        return session;
    }

    /// <summary>A round of the Abyss Outland saved before 2.15.1 still has the names of the others, whom the game keeps nameless: they become class and number, in the order they struck or were struck.</summary>
    private static void HideChallengers(SessionInfo session)
    {
        if (!Aion2Zones.IsOutland(session.ZoneId) || session.OwnId is not { } own)
        {
            return;
        }

        int number = 0;
        foreach (int id in session.Data.Events.SelectMany(e => new[] { e.SourceObjectId, e.TargetObjectId }).Concat(session.Names.Keys).Distinct().ToList())
        {
            if (id == own || !session.Classes.TryGetValue(id, out string? cls) || !session.Names.TryGetValue(id, out string? name))
            {
                continue;
            }

            number++;
            if (!name.StartsWith("Player #", StringComparison.Ordinal))
            {
                session.Names[id] = Aion2EntityDirectory.ChallengerName(cls, number);
            }

            if (session.Players.TryGetValue(id, out PlayerMeta? meta))
            {
                session.Players[id] = new PlayerMeta(null, null, meta.CombatPower);
            }
        }
    }

    /// <summary>A loaded file as a session: a file of one stay comes back as that stay with all it holds, a plain meter-session file becomes a stay of an unknown map, from its first to its last hit.</summary>
    public SessionInfo Import(SessionFile.LoadedSession file)
    {
        SessionInfo session;
        if (file.Stay is { } stay)
        {
            session = Import(stay.ZoneId, stay.Kind, stay.Start, stay.End);
            session.Data.IngestEvents(file.Events.Concat(stay.Shields));
            session.Extras = stay.Extras;
            session.Avoids.AddRange(file.Avoids);
            session.Kills.AddRange(file.Kills);
            session.Enrages.AddRange(stay.Enrages);
            Take(stay.Classes, session.Classes);
            Take(stay.Hp, session.Hp);
            Take(stay.SeenProfiles, session.SeenProfiles);
            Take(stay.Bosses, session.Bosses);
            (session.BuildStart, session.BuildEnd) = (stay.BuildStart, stay.BuildEnd);
            // only the own character's cooldowns are in the stream: what tells the own character in a file from before 2.14.20
            session.OwnId = stay.OwnId ?? stay.Extras?.Cooldowns?.Select(c => (int?)c.Actor).FirstOrDefault();
        }
        else
        {
            DateTime first = file.Events.Count > 0 ? file.Events.Min(ev => ev.Timestamp) : file.SavedAt;
            DateTime last = file.Events.Count > 0 ? file.Events.Max(ev => ev.Timestamp) : file.SavedAt;
            session = Import(0, SessionKind.Map, first, last);
            session.Data.IngestEvents(file.Events);
        }

        Take(file.Names, session.Names);
        Take(file.Players, session.Players);
        HideChallengers(session);
        if (session.Bosses.Count == 0 && Aion2Zones.NameOf(session.ZoneId, "en") is { } zone)
        {
            // a file from before 2.14.20 only has the bosses' names
            foreach ((int id, string name) in session.Names.Where(n => !session.Classes.ContainsKey(n.Key) && Aion2BossCatalog.Knows(n.Value)))
            {
                if (Aion2BossCatalog.IdOf(name, Aion2Zones.BaseName(zone)) is > 0 and int npc)
                {
                    session.Bosses[id] = (npc, 0);
                }
            }
        }

        return session;
    }

    private static void Take<T>(IReadOnlyDictionary<int, T>? from, Dictionary<int, T> into)
    {
        foreach ((int id, T value) in from ?? new Dictionary<int, T>())
        {
            into[id] = value;
        }
    }

    /// <summary>Drops a finished session (the open one cannot be removed).</summary>
    public bool Remove(SessionInfo session)
    {
        if (session.IsOpen || !_sessions.Remove(session))
        {
            return false;
        }

        Changed?.Invoke();
        return true;
    }

    private void Prune(DateTime now)
    {
        int removed = _sessions.RemoveAll(s => !s.IsOpen && !s.IsSaved && now - s.End!.Value > Retention);
        if (removed > 0)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Keeps the memory in check: drops the oldest ended sessions while there are too many events.</summary>
    private void Trim()
    {
        long total = 0;
        foreach (SessionInfo session in _sessions)
        {
            total += session.Data.Events.Count;
        }

        bool changed = false;
        while (total > MaxEvents)
        {
            int oldest = _sessions.FindIndex(s => !s.IsOpen && !s.IsSaved);
            if (oldest < 0)
            {
                break;
            }

            total -= _sessions[oldest].Data.Events.Count;
            _sessions.RemoveAt(oldest);
            changed = true;
        }

        if (changed)
        {
            Changed?.Invoke();
        }
    }
}
