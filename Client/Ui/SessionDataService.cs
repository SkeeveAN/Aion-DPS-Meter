using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using AionDPS.Combat.Sources;
using AionDPS.Data;
using AionDPS.History;
using AionDPS.Update;
using AionDPS.Upload;
using VelopackUpdateInfo = Velopack.UpdateInfo;

namespace AionDPS.Ui;

/// <summary>Moved out of the main window: SessionData.</summary>
internal sealed class SessionDataService
{
    private readonly AppCore _h;

    public SessionDataService(AppCore host) => _h = host;

    /// <summary>An id of the live capture as the grid knows it (the same, except while a session is on view).</summary>
    internal int GridId(int liveId) => _h._historyMode ? _h._historyReplayIds.GetValueOrDefault(liveId, -1) : liveId;

    internal HashSet<int> _replayAdds = new();

    internal int _replayAddsFor = -1;

    /// <summary>The most monsters besides the boss the replay follows.</summary>
    internal const int MaxReplayAdds = 12;

    /// <summary>The skills learnt so far, also while a stored fight is shown (that has no live directory): from the file the learning is kept in.</summary>
    internal Aion2.Aion2CombatState? _lessonFile;

    internal SessionManagerWindow? _sessionManager;

    internal void FeedSessions(CombatBatch batch)
    {
        if (!batch.IsEmpty)
        {
            _h._sessions.Feed(batch);
            _h._dummy?.Feed(batch, _h._liveSource?.Entities);
        }
    }

    /// <summary>"Save every finished stay automatically" (session manager): the stay that has just ended goes to the Sessions folder (subfolder Auto), the same file again when the
    /// stay is taken up and ended once more. A failure to write is not worth interrupting anything for.</summary>
    internal void AutoSaveStay(SessionInfo stay)
    {
        if (AppCore.Headless || stay.FromFile)
        {
            return;
        }

        // every ended stay joins the lasting history of the fights (the dashboard's data when the game is off)
        string own = (_h._liveSource?.Entities as Aion2EntityDirectory)?.LocalCharacter?.Name ?? "";
        if (FightHistory.Summarize(stay, own) is { } record)
        {
            FightHistory.Add(new[] { record });
        }

        // The capture's log of skill uses and effects holds the newest 200,000 entries and drops the oldest quarter beyond that (a boss run adds about 19,000), so a stay
        // saved by hand an hour or two later would find its uses and effects gone while its positions are still there. The stay keeps its own copy from the moment it ends.
        FightExtras? kept = ExtrasForSession(stay);
        if (kept is not null && (stay.Extras is null || kept.Uses.Count + kept.Buffs.Count >= stay.Extras.Uses.Count + stay.Extras.Buffs.Count))
        {
            stay.Extras = kept;
        }

        MeterSettings settings = MeterSettings.Load();
        if (!settings.SessionAutoSave)
        {
            return;
        }

        try
        {
            string written = SessionFile.AutoSave(stay, settings.SessionAutoSaveFolder, settings.SessionSaveExtras ? stay.Extras : null);
            FightHistory.SetFile(stay.ZoneId, stay.Start, written); // the best fights page opens the fight from this file
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // the disk is full or the folder is locked: the stay stays in the session list all the same
        }
    }

    /// <summary>The own character's setup as the live capture knows it right now (null before anything of it came); saved with a log, see <see cref="History.BuildSnapshot"/>.</summary>
    internal History.BuildSnapshot? BuildSnapshotForSession()
    {
        if (_h._liveSource?.Entities is not Aion2EntityDirectory directory)
        {
            return null;
        }

        IReadOnlyList<Aion2PresetInfo> presets = directory.LocalPresets;
        IReadOnlyList<Aion2EquippedItem> gear = directory.LocalEquipment;
        return presets.Count == 0 && gear.Count == 0
            ? null
            : new History.BuildSnapshot(DateTime.Now, directory.LocalListsAt, directory.ActivePreset, presets, gear, directory.LocalDaevanion, directory.LocalPantheon, directory.LocalActionBars);
    }

    internal History.SessionMeta SessionMetaNow() =>
        new(BuildSnapshotForSession(), (_h._liveSource as Aion2PacketCombatSource)?.Counters());

    /// <summary>The permanent character id, server and combat power the live capture knows for a player's object id right now; null for none of them.</summary>
    internal History.PlayerMeta? IdentifyPlayerForSession(int id)
    {
        if (_h._liveSource?.Entities is not Aion2EntityDirectory directory || directory.NameFor(id) is not { } name)
        {
            return null;
        }

        int? server = directory.ServerIdOf(id);
        int? character = UploadCoordinator.CharacterIdFor(directory, name, server);
        int? power = directory.CombatPowerOfName(name, id);
        return character is null && server is null && power is null ? null : new History.PlayerMeta(character, server, power);
    }

    /// <summary>What the live capture knows of a player's level and equipment right now: the "player appeared" frame of the others; the own character is never named there, so its own lists.</summary>
    internal Aion2SeenProfile? SeenProfileForSession(int id)
    {
        if (_h._liveSource?.Entities is not Aion2EntityDirectory directory)
        {
            return null;
        }

        if (id != directory.LocalPlayerId)
        {
            return directory.SeenProfileOf(id);
        }

        string? name = directory.LocalCharacter?.Name ?? directory.NameFor(id);
        LegionMember? legion = name is null ? null : directory.LegionRoster().FirstOrDefault(m => m.Name == name);
        return new Aion2SeenProfile(null, null, directory.LocalEquipment, directory.LocalCharacter?.Level ?? legion?.Level, legion?.ItemLevel,
            legion?.CombatPower ?? (name is null ? null : directory.CombatPowerOfName(name, id)));
    }

    /// <summary>The old per-fight history (fights.db) is gone for good - sessions replaced it - so a file left by an earlier version is removed.</summary>
    internal static void DeleteLegacyFightHistory()
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aion DPS Meter");
        foreach (string name in new[] { "fights.db", "fights.db-wal", "fights.db-shm" })
        {
            try
            {
                File.Delete(Path.Combine(folder, name));
            }
            catch (Exception)
            {
                // Locked or read-only: harmless, it is tried again at the next start.
            }
        }
    }

    internal void ExitHistoryMode()
    {
        if (!_h._historyMode)
        {
            return;
        }

        _h._historyMode = false;
        _h._viewedSessionNumber = null;
        _h.Copying._historyExtras = null;
        if (_h._liveSource is null)
        {
            _h.ClearDamageData();
            _h.StartCapture(MeterSettings.Load());
            _h.RefreshRows();
            return;
        }

        // The capture never stopped: drop the replay and show the live view again.
        if (!ReferenceEquals(_h._source, _h._liveSource))
        {
            _h._source?.Dispose();
        }

        _h._source = _h._liveSource;
        ShowLiveView(_h._sessionView);
    }

    /// <summary>Shows a stored fight or session from a replay source while the live capture goes on in the background (see <see cref="_liveSource"/>).</summary>
    internal void ShowReplay(ICombatSource replay)
    {
        if (!ReferenceEquals(_h._source, _h._liveSource))
        {
            _h._source?.Dispose();
        }

        _h._source = replay;
        replay.StatusChanged += _h.OnSourceStatusChanged;
        replay.Start();
    }

    /// <summary>The live grid again, filled for <paramref name="view"/>: the stay in progress so far, or everything recorded.</summary>
    internal void ShowLiveView(AppCore.SessionView view)
    {
        _h._sessionView = view;
        _h.ClearDamageData();
        if (view == AppCore.SessionView.All)
        {
            _h._aggregator.IngestEvents(_h._sessions.AllEvents().Concat(_h._sessions.AllShields()));
        }
        else
        {
            if (_h._sessions.Current is { } stay)
            {
                _h._aggregator.IngestEvents(stay.Data.Events.Concat(stay.Data.Shields));
            }

        }

        _h.RefreshRows();
    }

    /// <summary>A banner click: back to the live view of the current stay (from a stored session, a fight, or the all-sessions view).</summary>
    internal void OnSessionBannerLeave()
    {
        if (_h._historyMode)
        {
            _h._sessionView = AppCore.SessionView.Current;
            ExitHistoryMode();
        }
        else if (_h._sessionView == AppCore.SessionView.All)
        {
            ShowLiveView(AppCore.SessionView.Current);
        }
    }

    /// <summary>The combat analyzer for one player of a session: the same details as a double click in the meter, but on the hits of that session only,
    /// whatever the meter itself shows; skills, rotation, effects and the replay map.</summary>
    /// <summary>The deaths of a session with the revive: from the file it came from, else from the live capture.</summary>
    internal IReadOnlyList<DeathRecord>? DeathsForSession(SessionInfo session)
    {
        if (session.Extras?.Deaths is { } stored)
        {
            return stored;
        }

        return _h._liveSource?.Entities is Aion2.Aion2EntityDirectory dir
            ? dir.Combat.DeathsIn(session.Start, session.End ?? DateTime.Now, id => session.Classes.ContainsKey(id) || dir.IsKnownPlayer(id))
            : null;
    }

    internal UIElement? BuildSessionAnalyzer(SessionInfo session, SessionManagerWindow.PlayerRow row, SessionManagerWindow.PlayerMode mode, SessionManagerWindow.BossRow? boss)
    {
        if (session.Data.Events.Count == 0)
        {
            return null;
        }

        // The picked boss narrows everything to its attempt (its time, and in damage mode the hits on it); no boss: the whole stay.
        IReadOnlyList<DamageEvent> scoped = SessionManagerWindow.ScopedEvents(session, boss?.Attempt, mode);
        var all = scoped.Where(ev => !ev.IsHeal).ToList();
        string title = $"{boss?.Name ?? LocalizationManager.Instance["Sessions.Boss.Total"]}  \u203A  {row.ShownName}";
        Func<int, string?> nameOf = id => session.Names.GetValueOrDefault(id) ?? _h.MeterRows.ResolveDisplayName(id);
        if (mode == SessionManagerWindow.PlayerMode.Taken)
        {
            // what hit _h player in the session, one row per attacker and attack
            var hits = all.Where(ev => ev.TargetObjectId == row.Id && !session.Classes.ContainsKey(ev.SourceObjectId)).ToList();
            var deaths = (DeathsForSession(session) ?? Array.Empty<DeathRecord>()).Where(d => d.Entity == row.Id)
                .Select(d => new Death(d.At, d.Entity, hits.Where(h => h.Timestamp <= d.At && h.Timestamp >= d.At - Deaths.BlowWindow).Cast<DamageEvent?>().LastOrDefault(), d.RevivedAt)).ToList();
            return new PlayerDetailsView(title, row.ClassName, "", hits, nameOf, deaths: deaths, taken: true);
        }

        if (mode == SessionManagerWindow.PlayerMode.Heal)
        {
            var heals = scoped.Where(ev => ev.IsHeal).ToList();
            return new PlayerDetailsView(title, row.ClassName, "", heals.Where(ev => ev.SourceObjectId == row.Id).ToList(), nameOf, heals: true, fightEvents: heals);
        }

        var mine = scoped.Where(ev => ev.SourceObjectId == row.Id).ToList();
        DateTime from = boss?.Attempt?.Start ?? (all.Count > 0 ? all.Min(ev => ev.Timestamp) : session.Start);
        DateTime to = boss?.Attempt?.End ?? (all.Count > 0 ? all.Max(ev => ev.Timestamp) : session.End ?? session.Start);
        FightExtras? extras = session.Extras ?? ExtrasForSession(session);
        return new PlayerDetailsView(title, row.ClassName, "", mine, nameOf, fightEvents: all, extras: extras, playerId: row.Id, fightStart: from, fightEnd: to,
            replay: BuildSessionReplay(session, all, extras, from, to));
    }

    /// <summary>The replay of the picked boss (or the whole stay), shown by the button of the combat analyzer; null when there is no replay data.</summary>
    internal ReplayData? BuildSessionReplay(SessionInfo session, List<DamageEvent> all, FightExtras? extras, DateTime from, DateTime to)
    {
        if (extras is null || all.Count == 0)
        {
            return null;
        }

        Func<int, string?> nameOf = id => session.Names.GetValueOrDefault(id) ?? _h.MeterRows.ResolveDisplayName(id);
        bool IsPlayer(int id) => session.Classes.Count == 0 || session.Classes.ContainsKey(id);
        return ReplayBuilder.Build(SessionLabels.NameOf(session), extras, all, from, to,
            id => (nameOf(id) ?? "", session.Classes.GetValueOrDefault(id) ?? "", IsPlayer(id) && session.Classes.ContainsKey(id)), SkillRadius,
            id => Aion2.Protocol.Aion2SkillNames.DisplayOf(id));
    }

    /// <summary>The replay of a boss fight or of a whole stay for the page of the fights, with the place where the ways other clients sent are asked for.</summary>
    internal ReplayData? BuildFightReplay(SessionInfo stay, BossAttempt? fight, FightExtras extras)
    {
        List<DamageEvent> all = FightModel.ScopedEvents(stay, fight, FightMode.Damage).Where(ev => !ev.IsHeal).ToList();
        if (all.Count == 0)
        {
            return null;
        }

        DateTime from = fight?.Start ?? all.Min(ev => ev.Timestamp), to = fight?.End ?? all.Max(ev => ev.Timestamp);
        return BuildSessionReplay(stay, all, extras, from, to);
    }

    /// <summary>The rotation, effect, stagger and replay data of a session, read from the live capture, for saving it with the file: the players of the session and the bosses.</summary>
    internal FightExtras? ExtrasForSession(SessionInfo session)
    {
        if (_h._liveSource?.Entities is not Aion2.Aion2EntityDirectory dir)
        {
            return null;
        }

        FightExtras extras = dir.Combat.Slice(session.Start, session.End ?? DateTime.Now, id => dir.NameFor(id) ?? dir.MonsterNameFor(id),
            id => session.Classes.ContainsKey(id) || dir.IsKnownPlayer(id) || dir.BossNpcIdOf(id) is not null,
            (id, from, to) => HpSeriesOf(dir, id, from, to, dir.IsKnownPlayer(id)));
        return extras.IsEmpty ? null : extras;
    }

    /// <summary>Whose positions the replay keeps: the group (the players in the rows) and the bosses.</summary>
    internal bool ReplayKeeps(int id)
    {
        int gridId = GridId(id);
        return _h._rowsByObjectId.ContainsKey(gridId) && _h.MeterRows.IsPlayerName(gridId)
            || _h.Copying.ReplayDirectory?.BossNpcIdOf(id) is not null
            || _h._selectedTargetId == gridId
            || IsReplayAdd(id);
    }

    /// <summary>
    /// A monster (not a player, not a boss) the group hit in _h fight - an add. The ones hit most are kept, at most <see cref="MaxReplayAdds"/>. Only for the fight on screen:
    /// a stored session shows its own ids, which the damage events here no longer name.
    /// </summary>
    internal bool IsReplayAdd(int id)
    {
        if (_h._historyMode || _h.Copying.ReplayDirectory is null)
        {
            return false;
        }

        if (_replayAddsFor != _h._aggregator.Events.Count)
        {
            _replayAddsFor = _h._aggregator.Events.Count;
            _replayAdds = _h._aggregator.Events
                .Where(e => !e.IsHeal && e.TargetObjectId != _h._selectedTargetId && !_h.MeterRows.IsPlayerName(e.TargetObjectId) && _h.Copying.ReplayDirectory.BossNpcIdOf(e.TargetObjectId) is null)
                .GroupBy(e => e.TargetObjectId).OrderByDescending(g => g.Count()).Take(MaxReplayAdds).Select(g => g.Key).ToHashSet();
        }

        return _replayAdds.Contains(id);
    }

    /// <summary>A boss's health over the fight as thousandths of its highest reading, one reading a second at most.</summary>
    internal HpSeries? ReplayHp(int id, DateTime from, DateTime to) =>
        _h.Copying.ReplayDirectory is { } directory ? HpSeriesOf(directory, id, from, to, _h.MeterRows.IsPlayerName(GridId(id))) : null;

    internal static HpSeries? HpSeriesOf(Aion2.Aion2EntityDirectory directory, int id, DateTime from, DateTime to, bool isPlayer)
    {
        if (isPlayer || (directory.HitPoints.HighestSeen(id) ?? 0) <= 0)
        {
            return null;
        }

        long highest = directory.HitPoints.HighestSeen(id)!.Value;
        var samples = directory.HitPoints.SamplesAround(id, from, to);
        var thinned = new List<HpSample>();
        foreach (HpSample sample in samples)
        {
            if (thinned.Count == 0 || (sample.At - thinned[^1].At).TotalSeconds >= 1)
            {
                thinned.Add(sample);
            }
        }

        if (thinned.Count < 2)
        {
            return null;
        }

        DateTime origin = thinned[0].At;
        return new HpSeries(id, origin, thinned.Select(s => (int)(s.At - origin).TotalMilliseconds).ToArray(),
            thinned.Select(s => (short)Math.Clamp(s.Hp * 1000 / highest, 0, 1000)).ToArray());
    }

    internal double? SkillRadius(int skillId)
    {
        if (_h.Copying.ReplayDirectory?.Combat.LessonOf(skillId)?.RadiusCm is int live)
        {
            return live;
        }

        if (_lessonFile is null)
        {
            _lessonFile = new Aion2.Aion2CombatState { FilePath = System.IO.Path.Combine(MeterSettings.DataDirectory, "cast-skills.json") };
            _lessonFile.Load();
        }

        return _lessonFile.LessonOf(skillId)?.RadiusCm;
    }

    internal ReplayData BuildReplayData(FightExtras? extras, DateTime? start, DateTime? end, IReadOnlyList<DamageEvent> events)
    {
        if (extras is null || start is not DateTime from || end is not DateTime to)
        {
            return ReplayBuilder.Build("", null, events, DateTime.Now, DateTime.Now, _ => ("", "", false), _ => null, _ => "");
        }

        string title = (_h._selectedTargetId is int target ? ShownNames.Of(_h.MeterRows.ResolveDisplayName(target)) : "") + " " + from.ToString("g");
        if (_h._historyMode)
        {
            // the extras speak in ids of the live capture, the shown session in replay ids
            events = events.Select(ev => ev with
            {
                SourceObjectId = _h.Copying._historyLiveIds.GetValueOrDefault(ev.SourceObjectId, ev.SourceObjectId),
                TargetObjectId = _h.Copying._historyLiveIds.GetValueOrDefault(ev.TargetObjectId, ev.TargetObjectId),
            }).ToList();
        }

        ReplayData built = ReplayBuilder.Build(title.Trim(), extras, events, from, to,
            id => (_h.MeterRows.ResolveDisplayName(GridId(id)), _h.MeterRows.ResolveClassName(GridId(id)), _h.MeterRows.IsPlayerName(GridId(id))), SkillRadius, id => Aion2.Protocol.Aion2SkillNames.DisplayOf(id),
            IsReplayAdd, id => _h.Copying.ReplayDirectory is { } own && own.LocalPlayerId == id);
        // what the replay window needs to fetch the paths the other clients of _h fight sent
        if (_h._selectedTargetId is int bossEntity && _h.Copying.ReplayDirectory?.BossNpcIdOf(bossEntity) is int bossNpc && _h.ResolveServerIdentity() is (string fingerprint, _))
        {
            built = built with { Lookup = new ReplayLookup(fingerprint, bossNpc, from.ToUniversalTime()) };
        }

        return built;
    }

    /// <summary>The character id, server and combat power the live capture knows of the players among these ids, for a saved session file.</summary>
    internal Dictionary<int, History.PlayerMeta> CollectSessionPlayers(IEnumerable<int> ids)
    {
        var players = new Dictionary<int, History.PlayerMeta>();
        foreach (int id in ids)
        {
            if (IdentifyPlayerForSession(id) is { } meta)
            {
                players[id] = meta;
            }
        }

        return players;
    }

    /// <summary>Every object id the events/avoids/kills can reference, resolved to a real name now while the
    /// live source can still answer it - a session file has no other way to carry identity.</summary>
    internal Dictionary<int, string> CollectSessionNames()
    {
        var ids = new HashSet<int>();
        foreach (DamageEvent ev in _h._aggregator.Events)
        {
            ids.Add(ev.SourceObjectId);
            ids.Add(ev.TargetObjectId);
        }

        foreach (AvoidEvent av in _h._avoids)
        {
            ids.Add(av.SourceObjectId);
            ids.Add(av.TargetObjectId);
        }

        foreach (KillEvent k in _h._kills)
        {
            ids.Add(k.VictimObjectId);
            if (k.KillerObjectId is int killer)
            {
                ids.Add(killer);
            }
        }

        return ids.ToDictionary(id => id, _h.MeterRows.ResolveDisplayName);
    }

    internal void OpenSessionManager()
    {
        if (_sessionManager is not null)
        {
            _sessionManager.Activate();
            return;
        }

        _sessionManager = new SessionManagerWindow(_h._sessions) { Owner = _h.OwnerWindow };
        _sessionManager.ExtrasFor = ExtrasForSession;
        _sessionManager.AnalyzerFactory = BuildSessionAnalyzer;
        _sessionManager.DeathsFor = DeathsForSession;
        _sessionManager.Closed += (_, _) => _sessionManager = null;
        _sessionManager.Show();
    }

    /// <summary>A double click on a player of the live meter: the session manager opens at the stay the meter shows (the one running, or the past one in view) with
    /// the combat analyzer on that player.</summary>
    internal void OpenSessionManagerAt(string playerName)
    {
        SessionInfo? session = _h._historyMode && _h._viewedSessionNumber is int viewed
            ? _h._sessions.Sessions.FirstOrDefault(s => s.Number == viewed)
            : _h._sessions.Current ?? _h._sessions.Sessions.LastOrDefault();
        OpenSessionManager();
        if (session is null || _sessionManager is null)
        {
            return;
        }

        var mode = _h._takenMode ? SessionManagerWindow.PlayerMode.Taken : _h._healMode ? SessionManagerWindow.PlayerMode.Heal : SessionManagerWindow.PlayerMode.Damage;
        _sessionManager.ShowSession(session.Number, playerName, mode);
    }

    internal void ShowLiveViewFromMenu(AppCore.SessionView view)
    {
        if (_h._historyMode)
        {
            _h._sessionView = view;
            ExitHistoryMode();
        }
        else
        {
            ShowLiveView(view);
        }
    }

    /// <summary>Puts a finished session into the grid. Like a stored fight it runs on a replay source (ids remapped by name), but the
    /// live capture keeps going and recording behind it; the banner is the way back.</summary>
    internal void ShowPastSession(SessionInfo session)
    {
        _h._historyMode = true;
        _h._viewedSessionNumber = session.Number;

        var replay = new FakeCombatSource();
        var idMap = session.Names.ToDictionary(kv => kv.Key, kv => replay.Entities.GetOrAssignId(kv.Value));
        int Remap(int id)
        {
            if (!idMap.TryGetValue(id, out int mapped))
            {
                // No name was known for _h id: a stand-in name keeps it apart from every real one.
                idMap[id] = mapped = replay.Entities.GetOrAssignId($"0x{id:X8}");
            }

            return mapped;
        }

        ShowReplay(replay);
        _h.ClearDamageData();

        IEnumerable<DamageEvent> events = session.Data.Events.Concat(session.Data.Shields)
            .Select(ev => ev with { SourceObjectId = Remap(ev.SourceObjectId), TargetObjectId = Remap(ev.TargetObjectId) })
            .ToList();
        foreach ((int id, string className) in session.Classes)
        {
            if (session.Names.TryGetValue(id, out string? name))
            {
                _h._playerIdentities[Remap(id)] = (name, className, 0);
            }
        }

        _h._aggregator.IngestEvents(events);

        // two live ids with the same name share one replay id (the replay merges by name), so the way back keeps the first of them
        _h.Copying._historyLiveIds = new Dictionary<int, int>();
        foreach (var (live, mapped) in idMap)
        {
            _h.Copying._historyLiveIds.TryAdd(mapped, live);
        }

        _h._historyReplayIds = new Dictionary<int, int>(idMap);
        _h.Copying._historyExtras = session.Extras ?? ((_h._liveSource?.Entities as Aion2.Aion2EntityDirectory) is { } liveDir
            ? liveDir.Combat.Slice(session.Start, session.End ?? DateTime.Now, id => liveDir.NameFor(id), ReplayKeeps, ReplayHp)
            : null);

        _h.RefreshRows();
    }
}
