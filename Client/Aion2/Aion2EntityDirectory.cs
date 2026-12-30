using AionDPS.Combat.Sources;

using AionDPS.Aion2.Protocol;

namespace AionDPS.Aion2;

/// <summary>One equipped item as the character record lists it: its position and its id, the enchant level and,
/// where the frame carries them, the mana stones set into it and the rolled stats of the piece (null = not read).</summary>
/// <summary><paramref name="Uid"/>: the 8 byte key the game gives the piece (read at login, 0 = not known); a later frame names the piece by it.
/// <paramref name="BaseStatCount"/>: how many of the <paramref name="Stats"/> are the rolled lines (the ones behind are the purple extra line of the Philosopher's Stone), -1 = not known.</summary>
public sealed record Aion2EquippedItem(int SlotIndex, int ItemId, int Enchant = 0, IReadOnlyList<Aion2Stone>? Stones = null, IReadOnlyList<Aion2RolledStat>? Stats = null, int GodstoneId = 0, IReadOnlyList<Aion2SkillBonus>? SkillBonuses = null, Aion2ArcanaDetails? Arcana = null, long Uid = 0, int BaseStatCount = -1, int ItemLevel = 0);

/// <summary>A mana stone slot of an item: the stat the stone gives (the game's stat id, 0 = empty slot) and its grade
/// (1 white, 2 green, 3 blue, 4 gold; the amount the stone adds is not in the frame).</summary>
public sealed record Aion2Stone(int StatId, int Tier);

/// <summary>What an arcana piece carries besides its level (login list; read for the screen only, never uploaded): the experience
/// collected towards the next level, the god stat (the game's god id 7 Nezekan, 8 Vaizel, 9 Kaisinel, 10 Yustiel, 11 Siel, and its value)
/// and the skill levels the piece adds (the piece's own bonus and the rolled extra levels added up per skill).
/// A piece of level 90 (the newer generation) carries a second god stat: <c>ExtraGods</c> holds it (null for the older pieces with one).</summary>
public sealed record Aion2ArcanaDetails(int EnchantExp, int GodStatId, int GodValue, IReadOnlyList<Aion2SkillBonus> SkillBonuses, IReadOnlyList<Aion2GodStat>? ExtraGods = null)
{
    /// <summary>Every god stat of the piece, the first one first.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<Aion2GodStat> Gods => new[] { new Aion2GodStat(GodStatId, GodValue) }.Concat(ExtraGods ?? Array.Empty<Aion2GodStat>());
}

/// <summary>One god stat of an arcana piece: the lord's id (7-11, 13-17) and its value.</summary>
public sealed record Aion2GodStat(int Id, int Value);

/// <summary>A skill level bonus on an item ("Abwärtsschlag St. +1"). <paramref name="Extra"/>: it is the purple extra line of the Philosopher's Stone.</summary>
public sealed record Aion2SkillBonus(int SkillId, int Level, bool Extra = false);

/// <summary>What an equipment entry carries behind the enchant level (see Aion2FrameDecoder.TryReadItemDetails).</summary>
public sealed record Aion2ItemDetails(IReadOnlyList<Aion2Stone> Stones, IReadOnlyList<Aion2RolledStat>? Stats, int GodstoneId, IReadOnlyList<Aion2SkillBonus>? SkillBonuses, int BaseStatCount = -1, int ItemLevel = 0);

/// <summary>A stat that was rolled on the item itself (stat id and its value, in the game's own units).</summary>
public sealed record Aion2RolledStat(int StatId, long Value);

/// <summary>One learned skill: total level (what the game shows) and the trained base level; the
/// difference is a bonus from gear or other sources.</summary>
/// <summary><paramref name="Stones"/>: the choice in each specialisation slot of an active skill (1-5 = the five stones of that skill, 0 = empty); null = not read.</summary>
public sealed record Aion2SkillEntry(int SkillId, int Level, int BaseLevel, bool Stigma = false, bool Equipped = false, IReadOnlyList<int>? Stones = null);

/// <summary>One of the skill presets of the local player (the game keeps up to three; the server only ever sends the active one,
/// so the others are known from the time they were last active).</summary>
public sealed record Aion2PresetInfo(int Index, bool Active, DateTime SeenAt, IReadOnlyList<Aion2SkillEntry> Skills);

/// <summary>What the "player appeared" frame says about another player: class and the class bits (decoded
/// from its class code; the low two bits are NOT a faction - Elyos characters carry 1 and 2) and the visible
/// equipment (no enchant levels in that list).</summary>
public sealed record Aion2SeenProfile(
    int? ClassId,
    int? ClassBits,
    IReadOnlyList<Aion2EquippedItem> Gear,
    int? Level = null,
    int? ItemLevel = null,
    // Read for the screen only: the game's combat power as the frame carries it (the number is fixed in the 10 against 10 arena). Never uploaded.
    int? CombatPower = null,
    // The pieces the frame lists with the sum of enchant level and excess level (0 = not told); for the screen only, the upload uses <see cref="Gear"/>.
    IReadOnlyList<Aion2WornItem>? Worn = null);

/// <summary>A worn piece as the newer "player appeared" frame lists it: its position (1 main hand, 2 helmet, 3 shoulder, 4 chest, 5 legs, 6 gloves, 7 boots, 8 cape,
/// 9 necklace, 10 and 11 earrings), its id and the enchant level plus the excess level together (the two are not told apart; 0 = not told).</summary>
public sealed record Aion2WornItem(int SlotIndex, int ItemId, int EnchantTotal);

/// <summary>Another player's character window as the server sent it (opcode 0x5036): no object id, only the
/// name. <see cref="ClassCode"/> is <c>4 * class id + class bits</c> (no faction); the gear carries enchant levels.</summary>
public sealed record Aion2InspectedPlayer(
    string Name,
    int ClassCode,
    int Level,
    int GearScore,
    string? Guild,
    IReadOnlyList<Aion2EquippedItem> Gear,
    DateTime ReceivedAt,
    IReadOnlyList<Aion2TitleSlot>? Titles = null,
    IReadOnlyList<Aion2Pet>? Pets = null,
    IReadOnlyList<Aion2BoardCount>? BoardCounts = null,
    // Faction ("Elyos"/"Asmodian") and server id of the player, as far as the stream named him when his window was opened (or later): kept with the
    // window because a restart of the meter forgets the stream, and the community server leaves out a player without them.
    string? Faction = null,
    int? ServerId = null,
    // When this window went to the community server (by itself, see AppCore.UploadInspectedAsync); null = not yet. Kept with the window so a restart does not send it twice.
    DateTime? UploadedAt = null);

/// <summary>The wing item id (30xxxxxx) and the wing skin id (304xxxxx, 0 = no skin) of the local player.</summary>
public sealed record Aion2Wing(int WingId, int SkinId);

/// <summary>Constants of the stat frame (opcode 0x4936 = 18742, own character only). Verified 2026-10-10 on Aahz: the
/// ids 1..6 are the base attributes (1 Might, 2 Agility, 3 Intelligence, 4 Vitality, 5 Precision, 6 Willpower;
/// Intelligence is not sent while 0) and 7..17 the Lord values (7 Justice, 8 Freedom, 9 Illusion, 10 Life, 11 Time,
/// 12 always 0, 13 Destruction, 14 Death, 15 Wisdom, 16 Destiny, 17 Space); all matched the website's character page.</summary>
public static class Aion2Attributes
{
    public const int FirstId = 1;
    public const int LastId = 17;
}

/// <summary>A worn title: the slot (1..3) and the game's title id (see Table/Title.dat).</summary>
public sealed record Aion2TitleSlot(int Slot, int TitleId);

/// <summary>One decoration of the Pantheon: slot 1-12 painting, 13-16 statue, 17 colossus; the id is the game's own decoration number.</summary>
public sealed record Aion2PantheonSlot(int Slot, int Id);

/// <summary>The own Pantheon: the setups seen per preset (1..3; the login sends the active one, a tab change the others) and every registered decoration.</summary>
public sealed record Aion2Pantheon(IReadOnlyDictionary<int, IReadOnlyList<Aion2PantheonSlot>> Presets, IReadOnlyList<int> Owned);

/// <summary>One filled slot of the action bar: the slot number (0-7 and 20-23), the skill that is shown first (priority 0) and the skills that step in when it is not ready (priority 1-3, in that order).</summary>
public sealed record Aion2ActionSlot(int Slot, int SkillId, IReadOnlyList<int> Fallbacks);

/// <summary>One step of an ability macro: the quick slot it presses and the delay in milliseconds before the next step.</summary>
public sealed record Aion2MacroStep(int Slot, int DelayMs);

/// <summary>The own action bars: page 1..3 (the skill presets) to the filled slots of that page. Empty slots are left out; a page without any slot is an unused preset.</summary>
public sealed record Aion2ActionBars(IReadOnlyDictionary<int, IReadOnlyList<Aion2ActionSlot>> Pages);

/// <summary>One pet circle of the growth overview: the species (2 Cognia .. 6 Specia), its level and the quality of
/// each effect slot (0 empty, 1 white, 2 green, 3 blue, 4 gold, 5 orange).</summary>
public sealed record Aion2Pet(int SpeciesId, int Level, IReadOnlyList<int> Kinds);

/// <summary>How many nodes of a Daevanion board another player has activated (the start node included).</summary>
public sealed record Aion2BoardCount(int BoardId, int Count);

/// <summary>The activated node ids of one Daevanion board (the start node included).</summary>
public sealed record Aion2DaevanionBoard(int BoardId, IReadOnlyList<int> NodeIds);

/// <summary>One analysed effect of a species knowledge: the page (1..3), the slot on it, the game's stat id and
/// the value (percent stats are in hundredths).</summary>
public sealed record Aion2SpeciesEffect(int Page, int Slot, int StatId, long Value, int Kind = 0);

/// <summary>One species knowledge of the pet window: id 2 Cognia, 3 Fera, 4 Natura, 5 Varia, 6 Specia.</summary>
public sealed record Aion2SpeciesKnowledge(int SpeciesId, int Level, long Progress, IReadOnlyList<Aion2SpeciesEffect> Effects);

/// <summary>The local player's character record (opcode 0x3336), as of when the server last sent it
/// - at login and on every zone change.</summary>
public sealed record Aion2CharacterInfo(int CombatId, string Name, int ClassCode, int Level, IReadOnlyList<Aion2EquippedItem> Equipment, DateTime ReceivedAt, bool Restored = false, int ServerId = 0,
    int ItemLevel = 0, int BestItemLevel = 0);

/// <summary>Aion 2 frames carry the game's own object ids, so this maps those to names as nickname
/// frames reveal them. The local player is whichever id the session frame names. Names that never
/// came with a game id (hand-entered characters) get synthetic negative ids so they can never
/// collide with a real object id.</summary>
/// <summary>What the directory has learned about the objects around: enough to carry a session across a
/// client restart (the game keeps running, so its object ids stay valid; only the meter forgets who is
/// who - the "appeared" frames of players already in view are not sent again).</summary>
public sealed record Aion2DirectorySnapshot(
    Dictionary<int, string> Names,
    Dictionary<int, string> Classes,
    Dictionary<int, string> Guilds,
    Dictionary<int, int> BossNpcs,
    int LocalPlayerId,
    // null in a file of a version before 2.14.3
    Dictionary<string, int>? Servers = null,
    Dictionary<string, int>? PartyPowers = null,
    Dictionary<int, int>? SummonOwners = null,
    Dictionary<int, int>? Npcs = null,
    Dictionary<string, int>? Ids = null,
    // null in a file of a version before 2.15.1
    Dictionary<int, int>? Challengers = null,
    Dictionary<string, int>? ChallengerNumbers = null,
    bool InOutland = false);

public sealed class Aion2EntityDirectory : IEntityDirectory
{
    private readonly Dictionary<int, string> _names = new();
    private readonly Dictionary<string, int> _ids = new();
    // Per object: how often each class's skills were seen with it as the actor. A received buff
    // (a Chanter's Mantra on a Gladiator) arrives with the recipient as actor, so the LAST class
    // seen is wrong - the most frequent one is right.
    private readonly Dictionary<int, Dictionary<string, int>> _classVotes = new();
    private readonly object _gate = new();

    // Name -> how many roster frames listed it. The party's own members are listed in every update;
    // a stray look-alike (a member who left, a byte run that happens to fit) is listed once.
    private readonly Dictionary<string, int> _roster = new(StringComparer.Ordinal);
    private readonly HashSet<string> _notPlayers = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _guilds = new();
    private int _explicitLocalId = -1;
    private Aion2CharacterInfo? _character;
    private string? _configuredLocalName;

    /// <summary>
    /// The local player: a session frame's id when one is decoded, else the object whose name is the
    /// configured character name (<see cref="SetConfiguredLocalName"/>), else the one inferred from
    /// the stream (see <see cref="InferLocalPlayer"/>). -1 while none is known.
    /// </summary>
    public int LocalPlayerId
    {
        get
        {
            if (_explicitLocalId >= 0)
            {
                return _explicitLocalId;
            }

            lock (_gate)
            {
                if (_configuredLocalName is not null && _ids.TryGetValue(_configuredLocalName, out int byName))
                {
                    return byName;
                }
            }

            return InferLocalPlayer() ?? -1;
        }

        internal set => _explicitLocalId = value;
    }

    /// <summary>The user's own Aion 2 character name from Settings (empty = none).</summary>
    public void SetConfiguredLocalName(string? name)
    {
        lock (_gate)
        {
            _configuredLocalName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        }
    }

    /// <summary>The local player's name as its own character record states it - what the meter then
    /// remembers in Settings so the next session knows it from the start. It used to be the party
    /// roster's leftover name (the one no visible player carries), which, once the roster was read on
    /// every server, could be a team mate not named yet: that name was then saved as one's own and the
    /// own row showed under a team mate's name.</summary>
    public string? LearnedLocalName
    {
        get
        {
            lock (_gate)
            {
                return _character is { Restored: false } own && own.Name.Length > 0 ? own.Name : null;
            }
        }
    }

    /// <summary>The local player's own record. It is only ever sent for yourself (everyone else gets
    /// the "appeared" frame), so it also settles who the local player is.</summary>
    public void SetLocalCharacter(Aion2CharacterInfo info)
    {
        int? renamedFrom = null;
        lock (_gate)
        {
            if (_character is { } previous && previous.Name != info.Name)
            {
                DropPreviousCharacter(info);
            }

            int previousId = _explicitLocalId;
            string? previousName = _character?.Name;
            _standIn = IsStandIn(info, out Aion2SavedCharacter? own);
            if (_standIn)
            {
                // what came with this login is the stand-in's: the character's own data from his file takes its place, and nothing is saved or uploaded until his next record (Restored)
                _character = null;
                if (own is not null)
                {
                    _owned.Clear();
                    RestoreFrom(own);
                }

                info = (_character ?? info with { Restored = true }) with { CombatId = info.CombatId, ReceivedAt = info.ReceivedAt };
            }

            _character = info;
            _characterAt = Now;
            _loginFramesAt = DateTime.MinValue;
            _explicitLocalId = info.CombatId;
            if (previousId >= 0 && previousId != info.CombatId && previousName == info.Name)
            {
                renamedFrom = previousId;
            }

            _names[info.CombatId] = info.Name;
            _ids[info.Name] = info.CombatId;
        }

        if (renamedFrom is int oldId)
        {
            ForgetPlace();
            LocalIdChanged?.Invoke(oldId, info.CombatId);
        }

        CharacterChanged?.Invoke(info);
    }

    /// <summary>
    /// The own record is of a stand-in: an event lets everybody start as level 1 with the starter weapon, under his own name and server (2026-12-30: at 12:40, 13:10, 13:40, 21:42 and 22:10, for three to
    /// five minutes; the file of the level 45 character became one of level 1 and the stand-in's skills stayed in a preset). A level never falls, and the record still names the best item level the character ever had.
    /// </summary>
    private bool _standIn;

    private bool IsStandIn(Aion2CharacterInfo info, out Aion2SavedCharacter? own)
    {
        own = null;
        if (info.BestItemLevel <= info.ItemLevel)
        {
            return false; // a character that was made again under the same name has no better one
        }

        own = SavedOf?.Invoke(info.Name, info.ServerId) is { } saved && saved.Level > info.Level ? saved : null;
        return own is not null || (_character is { } before && before.Name == info.Name && before.Level > info.Level) || (info.Level == 1 && info.BestItemLevel >= 1000);
    }

    // When each list of the local player last came from the game (one that was only read from the file has no entry), and when a login last began.
    private readonly Dictionary<string, DateTime> _arrivedAt = new();
    private DateTime _loginAt = DateTime.MinValue;

    private void Arrived(string list) => _arrivedAt[list] = Now;

    /// <summary>The character file of a name and server (set by the source): the presets another character does not wear at the login are only there.</summary>
    public Func<string, int, Aion2SavedCharacter?>? SavedOf { get; set; }

    /// <summary>The login state (0x8ce2) is among the first frames of a login and of a zone change, the record that names the character follows a few seconds later. It says which skill preset is active.</summary>
    public void BeginLogin(int activePreset)
    {
        lock (_gate)
        {
            _loginAt = Now;
            _standIn = false; // the record of this login says who it is
        }

        SwitchPreset(activePreset);
    }

    /// <summary>Called under _gate when the record names another character: what came with this login is his, everything older is the previous character's (or from the file of another one) and goes.</summary>
    private void DropPreviousCharacter(Aion2CharacterInfo next)
    {
        // Titles, Pantheon and settings come in the same breath as the login state, just before it. Without a login state the lists of the last half minute count.
        bool login = _loginAt > _characterAt;
        DateTime since = login ? _loginAt - TimeSpan.FromSeconds(2) : Now - TimeSpan.FromSeconds(30);
        bool New(string list) => _arrivedAt.TryGetValue(list, out DateTime at) && at >= since;

        _skills = _skills?.Where(k => New($"skill {k.SkillId}")).ToList();
        var ids = (_skills ?? Array.Empty<Aion2SkillEntry>()).Select(k => k.SkillId).ToHashSet();
        _stigmas.IntersectWith(ids);
        foreach (int id in _stones.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            _stones.Remove(id);
        }

        _titles = _titles?.Where(k => New($"title {k.Slot}")).ToList();
        _pantheon = _pantheon is null ? null : new Aion2Pantheon(_pantheon.Presets.Where(k => New($"pantheon {k.Key}")).ToDictionary(k => k.Key, k => k.Value), New("pantheon") ? _pantheon.Owned : Array.Empty<int>());
        foreach (string kind in _owned.Keys.Where(kind => !New($"owned {kind}")).ToList())
        {
            _owned.Remove(kind);
        }

        if (!New(nameof(_fullEquipment))) { _fullEquipment = null; }
        if (!New(nameof(_daevanion))) { _daevanion = null; }
        if (!New(nameof(_species))) { _species = null; }
        if (!New(nameof(_petStates))) { _petStates = null; _petStatesLive = false; _petsStarted = NoPets; }
        if (!New(nameof(_activePet))) { _activePet = null; }
        if (!New(nameof(_wing))) { _wing = null; }
        if (!New(nameof(_macros))) { _macros = null; }
        if (!New(nameof(_stats))) { _stats = null; _attributes = null; }
        if (!New(nameof(_actionBars))) { _actionBars = null; }
        if (!login) { _activePreset = 1; }
        _shopPets.Clear(); // the offers of the Black Cloud shop: the next character gets his own with the first tab he opens

        _bar = BarOf(_activePreset);
        _presetAt = DateTime.Now;
        _presets.Clear();
        if (SavedOf?.Invoke(next.Name, next.ServerId) is { } own)
        {
            _presetAt = own.Presets.FirstOrDefault(k => k.Index == _activePreset)?.SeenAt ?? _presetAt;
            RestorePresets(own);
        }
    }

    /// <summary>The own character was announced again under another combat id (a map change); the old id and the new one are the same player.</summary>
    public event Action<int, int>? LocalIdChanged;

    public Aion2CharacterInfo? LocalCharacter
    {
        get
        {
            lock (_gate)
            {
                return _character;
            }
        }
    }

    public event Action<Aion2CharacterInfo>? CharacterChanged;

    /// <summary>Loads what an earlier session saved (see <see cref="Aion2CharacterStore"/>). The combat
    /// id of a saved record is meaningless in this session, so it is not made the local player; the
    /// record just fills the Character view and the profile upload until the game sends the real one.</summary>
    public void RestoreFrom(Aion2SavedCharacter saved)
    {
        lock (_gate)
        {
            if (_character is not null)
            {
                return; // fresh data already arrived
            }

            var equipment = saved.Equipment.Select(i => new Aion2EquippedItem(i.Slot, i.ItemId, i.Enchant, i.Stones, i.Stats, i.GodstoneId, i.SkillBonuses, i.Arcana, ItemLevel: i.ItemLevel)).ToList();
            _character = new Aion2CharacterInfo(-1, saved.Name, saved.ClassCode, saved.Level, equipment, saved.SavedAt, Restored: true, ServerId: saved.ServerId);
            _fullEquipment = equipment;
            _skills = saved.Skills.Select(s => new Aion2SkillEntry(s.Id, s.Level, s.BaseLevel, s.Stigma, s.Equipped, s.Stones)).ToList();
            _activePreset = saved.ActivePreset is >= 1 and <= 9 ? saved.ActivePreset : 1;
            // A file from before the presets (1.5.x) does not say which preset its lists belong to.
            _presetKnown = saved.Presets.Count > 0;
            _liveLists = false;
            _presetAt = saved.SavedAt;
            _stigmas.Clear();
            _stigmas.UnionWith(_skills.Where(k => k.Stigma).Select(k => k.SkillId));
            _stones.Clear();
            foreach (var k in _skills.Where(k => k.Stones is not null))
            {
                _stones[k.SkillId] = k.Stones!.ToArray();
            }

            RestorePresets(saved);
            _daevanion = saved.Daevanion.Select(b => new Aion2DaevanionBoard(b.Board, b.Nodes)).ToList();
            _species = saved.Species.Select(k => new Aion2SpeciesKnowledge(k.Id, k.Level, k.Progress,
                k.Effects.Select(e => new Aion2SpeciesEffect(e.Page, e.Slot, e.Stat, e.Value, e.Kind)).ToList())).ToList();
            _titles = saved.Titles.Select(t => new Aion2TitleSlot(t.Slot, t.TitleId)).ToList();
            _pantheon = saved.Pantheon is { } sp
                ? new Aion2Pantheon(sp.Presets.ToDictionary(x => x.Preset, x => (IReadOnlyList<Aion2PantheonSlot>)x.Slots.Select(k => new Aion2PantheonSlot(k.Slot, k.Id)).ToList()), sp.Owned.ToList())
                : null;
            _actionBars = saved.ActionBars is { Count: > 0 } sab
                ? new Aion2ActionBars(sab.ToDictionary(x => x.Page, x => (IReadOnlyList<Aion2ActionSlot>)x.Slots.Select(k => new Aion2ActionSlot(k.Slot, k.Skill, k.Fallbacks.ToList())).ToList()))
                : null;
            _bar = BarOf(_activePreset);
            _macros = saved.Macros is { Count: > 0 } smc
                ? smc.ToDictionary(x => x.Page, x => (IReadOnlyList<Aion2MacroStep>)x.Steps.Select(k => new Aion2MacroStep(k.Slot, k.DelayMs)).ToList())
                : null;
            _attributes = saved.Attributes is { Count: > 0 } ? new Dictionary<int, int>(saved.Attributes) : null;
            _stats = saved.Stats is { Count: > 0 } ? new Dictionary<int, int>(saved.Stats) : null;
            if (saved.Owned is { Count: > 0 })
            {
                foreach (var pair in saved.Owned)
                {
                    _owned.TryAdd(pair.Key, pair.Value);
                }
            }
            _wing = saved.WingId is int savedWing ? new Aion2Wing(savedWing, saved.WingSkinId ?? 0) : null;
            _activePet = saved.ActivePet;
            _petStates = saved.Pets.Select(p => new Aion2PetState(p.Id, p.Level, p.Progress)).ToList();
            _petsStarted = new Dictionary<int, int>(saved.PetsStarted);
        }
    }

    /// <summary>The presets of a file; the active one is what the login sends.</summary>
    private void RestorePresets(Aion2SavedCharacter saved)
    {
        _presets.Clear();
        foreach (var preset in saved.Presets.Where(x => x.Index != _activePreset && x.Index is >= 1 and <= 9))
        {
            var list = preset.Skills.Select(k => new Aion2SkillEntry(k.Id, k.Level, k.BaseLevel, k.Stigma, k.Equipped, k.Stones)).ToList();
            _presets[preset.Index] = new PresetSlot
            {
                Skills = list,
                Stigmas = list.Where(k => k.Stigma).Select(k => k.SkillId).ToHashSet(),
                Stones = list.Where(k => k.Stones is not null).ToDictionary(k => k.SkillId, k => k.Stones!.ToArray()),
                At = preset.SeenAt,
            };
        }
    }

    /// <summary>The local player's data as it should be kept on disk, or null before any is known.</summary>
    public Aion2SavedCharacter? ToSaved()
    {
        lock (_gate)
        {
            if (_character is not { Restored: false } c || LoginPendingLocked())
            {
                return null;
            }

            return new Aion2SavedCharacter
            {
                Name = c.Name,
                ClassCode = c.ClassCode,
                Level = c.Level,
                ServerId = c.ServerId,
                SavedAt = DateTime.Now,
                Equipment = (_fullEquipment ?? c.Equipment).Select(i => new Aion2SavedCharacter.SavedItem(i.SlotIndex, i.ItemId, i.Enchant, i.Stones, i.Stats, i.GodstoneId, i.SkillBonuses, i.Arcana, i.ItemLevel)).ToList(),
                Skills = (_skills ?? Array.Empty<Aion2SkillEntry>()).Select(s => new Aion2SavedCharacter.SavedSkill(s.SkillId, s.Level, s.BaseLevel, s.Stigma, s.Equipped, s.Stones?.ToArray())).ToList(),
                ActivePreset = _activePreset,
                Presets = PresetsLocked().Select(x => new Aion2SavedCharacter.SavedPreset(x.Index, x.SeenAt,
                    x.Skills.Select(s => new Aion2SavedCharacter.SavedSkill(s.SkillId, s.Level, s.BaseLevel, s.Stigma, s.Equipped, s.Stones?.ToArray())).ToList())).ToList(),
                Daevanion = (_daevanion ?? Array.Empty<Aion2DaevanionBoard>()).Select(b => new Aion2SavedCharacter.SavedBoard(b.BoardId, b.NodeIds.ToList())).ToList(),
                Species = (_species ?? Array.Empty<Aion2SpeciesKnowledge>()).Select(k => new Aion2SavedCharacter.SavedSpecies(k.SpeciesId, k.Level, k.Progress,
                    k.Effects.Select(e => new Aion2SavedCharacter.SavedEffect(e.Page, e.Slot, e.StatId, e.Value, e.Kind)).ToList())).ToList(),
                Titles = (_titles ?? Array.Empty<Aion2TitleSlot>()).Select(t => new Aion2SavedCharacter.SavedTitle(t.Slot, t.TitleId)).ToList(),
                Pantheon = _pantheon is null ? null : new Aion2SavedCharacter.SavedPantheon(
                    _pantheon.Presets.OrderBy(x => x.Key).Select(x => new Aion2SavedCharacter.SavedPantheonPreset(x.Key, x.Value.Select(k => new Aion2SavedCharacter.SavedPantheonSlot(k.Slot, k.Id)).ToList())).ToList(),
                    _pantheon.Owned.ToList()),
                ActionBars = _actionBars is null ? null : _actionBars.Pages.OrderBy(x => x.Key)
                    .Select(x => new Aion2SavedCharacter.SavedActionPage(x.Key, x.Value.Select(k => new Aion2SavedCharacter.SavedActionSlot(k.Slot, k.SkillId, k.Fallbacks.ToList())).ToList())).ToList(),
                Macros = _macros is null ? null : _macros.OrderBy(x => x.Key)
                    .Select(x => new Aion2SavedCharacter.SavedMacroPage(x.Key, x.Value.Select(k => new Aion2SavedCharacter.SavedMacroStep(k.Slot, k.DelayMs)).ToList())).ToList(),
                Attributes = _attributes is null ? null : new Dictionary<int, int>(_attributes),
                Stats = _stats is null ? null : new Dictionary<int, int>(_stats),
                Owned = _owned.Count > 0 ? new Dictionary<string, int>(_owned) : null,
                WingId = _wing?.WingId,
                WingSkinId = _wing?.SkinId,
                ActivePet = _activePet,
                Pets = (_petStates ?? Array.Empty<Aion2PetState>()).Select(p => new Aion2SavedCharacter.SavedPet(p.PetId, p.Level, p.Progress)).ToList(),
                PetsStarted = new Dictionary<int, int>(_petsStarted),
            };
        }
    }

    private DateTime _listsAt = DateTime.MinValue;

    // A login of another character sends its lists (settings with the macros, the Daevanion boards) a few seconds BEFORE the character record that names it.
    // Whatever is saved or uploaded in that gap would carry the new lists under the previous character's name (a twink switch wrote the new character's boards
    // into the file of the old one). The frames that only a login or zone change sends mark the gap; the record ends it.
    // 5 s: in 442 logins the lists never came sooner than 7.9 s after the previous record. With 20 s a switch back after 14 s wrote the next character's gear into the file of the previous one.
    internal static TimeSpan RecordSettled = TimeSpan.FromSeconds(5); // settable for the self-check only
    private static readonly TimeSpan LoginGapMax = TimeSpan.FromSeconds(15);
    private DateTime _characterAt = DateTime.MinValue;
    private DateTime _loginFramesAt = DateTime.MinValue;

    /// <summary>Login frames of a character that its record has not named yet arrived within the last seconds: the lists do not belong to the record that stands.</summary>
    public bool LoginPending
    {
        get
        {
            lock (_gate)
            {
                return LoginPendingLocked();
            }
        }
    }

    // The login state is always followed by the record (29 of 29 logins, 3 to 7 s later): the gap lasts until it is there. The boards and the settings can come outside of a login, too: their gap closes by itself.
    private bool LoginPendingLocked() => _character is { Restored: false } && _loginAt > _characterAt || _loginFramesAt != DateTime.MinValue && Now - _loginFramesAt < LoginGapMax;

    /// <summary>Call under the lock when a frame that only a login or zone change sends has arrived: it opens the gap, unless the record is fresh (then it is the same login).</summary>
    private void NoteLoginFrame()
    {
        if (_character is { Restored: false } && Now - _characterAt > RecordSettled)
        {
            _loginFramesAt = Now;
        }
    }

    /// <summary>When the game last sent one of the setup lists (skills, stigmas, presets, gear, action bars) in this run; null when none came yet.</summary>
    public DateTime? LocalListsAt
    {
        get
        {
            lock (_gate)
            {
                return _listsAt == DateTime.MinValue ? null : _listsAt.ToLocalTime();
            }
        }
    }
    private IReadOnlyList<Aion2EquippedItem>? _fullEquipment;
    private IReadOnlyList<Aion2SkillEntry>? _skills;

    /// <summary>Every slot with its enchant level (the login equipment record); falls back to the
    /// 11 visible slots of the character record until that arrives.</summary>
    public IReadOnlyList<Aion2EquippedItem> LocalEquipment
    {
        get
        {
            lock (_gate)
            {
                return _fullEquipment ?? _character?.Equipment ?? Array.Empty<Aion2EquippedItem>();
            }
        }
    }

    public IReadOnlyList<Aion2SkillEntry> LocalSkills
    {
        get
        {
            lock (_gate)
            {
                return _skills ?? Array.Empty<Aion2SkillEntry>();
            }
        }
    }

    /// <summary>
    /// The rolled lines of a worn piece changed in the game (a re-roll at the soul binding): the piece is named by its key, the new lines replace the rolled ones and the purple
    /// extra line of the Philosopher's Stone stays. False when no worn piece has that key.
    /// </summary>
    public bool UpdateLocalItemStats(long uid, IReadOnlyList<Aion2RolledStat> stats)
    {
        lock (_gate)
        {
            IReadOnlyList<Aion2EquippedItem>? worn = _fullEquipment;
            if (uid == 0 || worn is null || !worn.Any(i => i.Uid == uid))
            {
                return false;
            }

            _fullEquipment = worn.Select(i =>
            {
                if (i.Uid != uid)
                {
                    return i;
                }

                // behind the rolled lines of the old list sits the extra line (if the piece has one): it is kept
                IReadOnlyList<Aion2RolledStat> kept = i.BaseStatCount >= 0 && i.Stats is { } old && old.Count > i.BaseStatCount ? old.Skip(i.BaseStatCount).ToList() : Array.Empty<Aion2RolledStat>();
                return i with { Stats = stats.Concat(kept).ToList(), BaseStatCount = stats.Count };
            }).ToList();
            _listsAt = DateTime.UtcNow;
        }

        NotifyCharacterChanged();
        return true;
    }

    /// <summary>
    /// One rolled line of a worn piece was changed in the game (the soul binding's "change the chosen effect"): the line with the old stat id is replaced by the new one in its place.
    /// False when no worn piece has that key or the piece has no line of that stat.
    /// </summary>
    public bool ReplaceLocalItemStat(long uid, int oldStatId, Aion2RolledStat replacement)
    {
        lock (_gate)
        {
            IReadOnlyList<Aion2EquippedItem>? worn = _fullEquipment;
            Aion2EquippedItem? piece = uid == 0 ? null : worn?.FirstOrDefault(i => i.Uid == uid);
            if (worn is null || piece?.Stats is null)
            {
                return false;
            }

            int index = piece.Stats.ToList().FindIndex(s => s.StatId == oldStatId);
            if (index < 0)
            {
                return false;
            }

            var lines = piece.Stats.ToList();
            lines[index] = replacement;
            _fullEquipment = worn.Select(i => i.Uid == uid ? i with { Stats = lines } : i).ToList();
            _listsAt = DateTime.UtcNow;
        }

        NotifyCharacterChanged();
        return true;
    }

    public void SetLocalEquipment(IReadOnlyList<Aion2EquippedItem> equipment)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _fullEquipment = equipment;
            Arrived(nameof(_fullEquipment));
            _listsAt = DateTime.UtcNow;
        }

        NotifyCharacterChanged();
    }

    private IReadOnlyList<Aion2DaevanionBoard>? _daevanion;

    public IReadOnlyList<Aion2DaevanionBoard> LocalDaevanion
    {
        get
        {
            lock (_gate)
            {
                return _daevanion ?? Array.Empty<Aion2DaevanionBoard>();
            }
        }
    }

    private IReadOnlyList<Aion2PetState>? _petStates;
    private bool _petStatesLive;
    private static readonly IReadOnlyDictionary<int, int> NoPets = new Dictionary<int, int>();
    private IReadOnlyDictionary<int, int> _petsStarted = NoPets; // replaced, never changed in place

    /// <summary>The souls given for pets the player does not own yet (pet id to count): they are not in <see cref="LocalPetStates"/>.</summary>
    public IReadOnlyDictionary<int, int> LocalPetsStarted
    {
        get
        {
            lock (_gate)
            {
                return _petsStarted;
            }
        }
    }

    /// <summary>True when the pet list was sent by the game in this session; the list restored from the saved file may lack pets collected since.</summary>
    public bool LocalPetStatesLive
    {
        get
        {
            lock (_gate)
            {
                return _petStatesLive && _petStates is not null;
            }
        }
    }

    /// <summary>Every pet the local player owns with its level and progress: the pet list the game sends at login and map change, kept
    /// up to date by the game's own messages (progress gained, level reached, pet added). Empty until the list arrived.</summary>
    public IReadOnlyList<Aion2PetState> LocalPetStates
    {
        get
        {
            lock (_gate)
            {
                return _petStates ?? Array.Empty<Aion2PetState>();
            }
        }
    }

    /// <summary>The game announced progress for a pet (a soul given: +1, two dropped at once: +2).</summary>
    public void NotePetProgress(int petId, int gained)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            if (_petStates is not null && _petStates.All(p => p.PetId != petId))
            {
                _petsStarted = new Dictionary<int, int>(_petsStarted) { [petId] = _petsStarted.GetValueOrDefault(petId) + gained };
            }
        }

        ChangePet(petId, p => p with { Progress = p.Progress + gained });
    }

    /// <summary>A pet reached a new level (its progress starts again at 0).</summary>
    public void NotePetLevel(int petId, int level)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            if (_petStates is not null && _petStates.All(p => p.PetId != petId))
            {
                _petStates = _petStates.Append(new Aion2PetState(petId, level, 0)).ToList(); // a pet the saved list did not know yet
            }
        }

        ChangePet(petId, p => p with { Level = level, Progress = 0 });
    }

    /// <summary>A pet joined the collection.</summary>
    public void NotePetAdded(int petId, int level)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            if (_petStates is not null && _petStates.All(p => p.PetId != petId))
            {
                _petStates = _petStates.Append(new Aion2PetState(petId, level, 0)).ToList();
            }
        }
    }

    private void ChangePet(int petId, Func<Aion2PetState, Aion2PetState> change)
    {
        lock (_gate)
        {
            if (_petStates is null || _petStates.All(p => p.PetId != petId))
            {
                return;
            }

            _petStates = _petStates.Select(p => p.PetId == petId ? change(p) : p).ToList();
        }

        NotifyCharacterChanged();
    }

    private readonly Dictionary<int, (DateTime At, IReadOnlyList<Aion2ShopPet> Pets)> _shopPets = new();

    /// <summary>How long a shop tab counts: the game sends one only when a tab is opened, so a player who stays in the shop for a while must keep what it says.</summary>
    private static readonly TimeSpan ShopKeep = TimeSpan.FromMinutes(30);

    /// <summary>The pets on a tab of the Black Cloud shop (0 special, 1 pets, 2 skins), empty until the player opened it (the shop sends a tab when it is opened);
    /// dropped half an hour after its frame (the shop renews its offers every hour, a closed shop sends nothing).</summary>
    public IReadOnlyList<Aion2ShopPet> ShopPetsOf(int tab)
    {
        lock (_gate)
        {
            return _shopPets.TryGetValue(tab, out var offer) && offer.At >= DateTime.UtcNow - ShopKeep ? offer.Pets : Array.Empty<Aion2ShopPet>();
        }
    }

    /// <summary>The newest shop tab and when it arrived (while its offers are kept), else null: the shop was opened, or a tab of it, then.</summary>
    public (int Tab, DateTime At)? NewestShopTab
    {
        get
        {
            lock (_gate)
            {
                var cutoff = DateTime.UtcNow - ShopKeep;
                var fresh = _shopPets.Where(kv => kv.Value.At >= cutoff).Select(kv => (kv.Key, kv.Value.At)).ToList();
                return fresh.Count > 0 ? fresh.MaxBy(t => t.At) : null;
            }
        }
    }

    private DateTime _ownActivityAt = DateTime.MinValue;

    /// <summary>When the player last did something that cannot be done inside the shop (crafting, using an item).</summary>
    public DateTime OwnActivityAt
    {
        get
        {
            lock (_gate)
            {
                return _ownActivityAt;
            }
        }
    }

    public void NoteOwnActivity()
    {
        lock (_gate)
        {
            _ownActivityAt = DateTime.UtcNow;
        }
    }

    /// <summary>A shop tab arrived: replaces what the same tab offered before (an empty list, e.g. the skin tab, clears it).</summary>
    public void NoteShopTab(int tab, IReadOnlyList<Aion2ShopPet> pets)
    {
        lock (_gate)
        {
            _shopPets[tab] = (DateTime.UtcNow, pets);
        }
    }

    public void SetLocalPetStates(IReadOnlyList<Aion2PetState> pets, IReadOnlyDictionary<int, int>? started = null)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            // the log tells where the kept-up-to-date state and the list of the game differ (login, map change)
            if (_petStates is not null)
            {
                foreach (var game in pets)
                {
                    var tracked = _petStates.FirstOrDefault(p => p.PetId == game.PetId);
                    if (tracked is not null && tracked != game)
                    {
                        PetFarmLog.Write($"CHECK {Aion2Pets.PetName(game.PetId, "en") ?? "?"} (pet {game.PetId}): counted L{tracked.Level} {tracked.Progress}, the game's list says L{game.Level} {game.Progress}");
                    }
                }
            }

            _petStates = pets;
            _petsStarted = started ?? NoPets;
            _petStatesLive = true;
            Arrived(nameof(_petStates));
            _listsAt = DateTime.UtcNow;
        }

        NotifyCharacterChanged();
    }

    private (float X, float Y, DateTime At)? _position;
    private readonly Queue<(int NpcId, float X, float Y)> _mobPositions = new();

    /// <summary>The time the position logic works with: the wall clock, a recording's own time when a replay measures the estimate (aion2-position-check).</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    private DateTime Now => Clock();

    /// <summary>An exact report of the player's own position is trusted for this long; after that the place of the entities around him is the better guess
    /// (measured on recordings, see aion2-position-check).</summary>
    public static TimeSpan FixTrust { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>Entities around the player (monsters, other players): their latest place, announced at spawn and moved by the movement frames; gone when removed.</summary>
    private readonly Dictionary<int, (float X, float Y, DateTime At)> _around = new();

    /// <summary>An entity around the player is at this place (spawn or movement frame); the local player himself is never noted here.</summary>
    public void NoteAround(int entityId, float x, float y)
    {
        lock (_gate)
        {
            _around[entityId] = (x, y, Now);
            // a monster that walks: the list and the map show where it is now, not where it appeared
            if (_liveMobs.TryGetValue(entityId, out var mob))
            {
                _liveMobs[entityId] = (mob.NpcId, x, y);
            }

            if (_around.Count > 1500)
            {
                _around.Clear(); // nothing is ever that close: the table lost its removals
            }
        }
    }

    /// <summary>The middle of the entities around the player that moved or appeared in the last seconds, and how many they are; null with fewer than three.</summary>
    public (float X, float Y, int Count)? EnvironmentEstimate()
    {
        lock (_gate)
        {
            return EnvironmentEstimateLocked(Now);
        }
    }

    /// <summary>How the middle of the entities around is taken.</summary>
    public enum AroundMode { Mean, Median, Trimmed }

    /// <summary>Seconds an entity's latest place counts as "around" and how the middle is taken; the defaults are what the recordings measured best.</summary>
    public static double AroundMaxAge { get; set; } = 5;
    public static AroundMode AroundHow { get; set; } = AroundMode.Trimmed;
    public static int AroundMinEntities { get; set; } = 3;

    // 46,446 exact reports of four recordings: the mean of the entities that moved or appeared in the last 5 s is 12 m off where the last exact report is 24 m off
    // after 5 to 15 s; with none that fresh, the last 20 s still beat an old report (14 m). On the Insel der Ewigkeit (27 October, 253 exact reports) the mean was 479 m off
    // in the median - the entities announced far away (2 to 3 km) pull it - where the trimmed middle (the ones within 45 m of the median) was 15 m off
    // and the median 19 m; the trimmed middle is the default since.
    private (float X, float Y, int Count)? EnvironmentEstimateLocked(DateTime now) => Around(now, AroundMaxAge, AroundHow, AroundMinEntities) ?? Around(now, 4 * AroundMaxAge, AroundHow, AroundMinEntities);

    /// <summary>The middle of the entities around the player that moved or appeared within <paramref name="maxAgeSeconds"/>; null with fewer than <paramref name="min"/>.</summary>
    public (float X, float Y, int Count)? Around(DateTime now, double maxAgeSeconds, AroundMode how, int min)
    {
        var pts = _around.Values.Where(e => (now - e.At).TotalSeconds <= maxAgeSeconds).Select(e => (e.X, e.Y)).ToList();
        if (pts.Count < min || pts.Count == 0)
        {
            return null;
        }

        static (float, float) Middle(List<(float X, float Y)> l, AroundMode m)
        {
            if (m == AroundMode.Mean)
            {
                return ((float)l.Average(p => p.X), (float)l.Average(p => p.Y));
            }

            var xs = l.Select(p => p.X).OrderBy(v => v).ToList();
            var ys = l.Select(p => p.Y).OrderBy(v => v).ToList();
            return (xs[xs.Count / 2], ys[ys.Count / 2]);
        }

        (float cx, float cy) = Middle(pts, how == AroundMode.Mean ? AroundMode.Mean : AroundMode.Median);
        if (how == AroundMode.Trimmed)
        {
            // the ones far from the median are monsters at the edge of the range (or announced far away): the middle of those within 45 m of the median
            for (int round = 0; round < 3; round++)
            {
                var near = pts.Where(p => (p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy) <= 4500f * 4500f).ToList();
                if (near.Count < Math.Max(min, 1))
                {
                    break;
                }

                (cx, cy) = Middle(near, AroundMode.Mean);
            }
        }

        return (cx, cy, pts.Count);
    }

    /// <summary>Raised for every exact own position with what the estimate would have said just before: the age of the previous exact place, its error and the environment's error (aion2-position-check).</summary>
    public event Action<(double PreviousAgeSeconds, double PreviousError, double EnvironmentError, int Entities, DateTime Now, double X, double Y)>? PositionProbe;

    /// <summary>For the measuring mode: the middle of the entities around at a time, with other settings than the live ones.</summary>
    public (float X, float Y, int Count)? AroundAt(DateTime now, double maxAgeSeconds, AroundMode how, int min)
    {
        lock (_gate)
        {
            return Around(now, maxAgeSeconds, how, min);
        }
    }

    /// <summary>The last known position of the local player (world units, 100 per metre) and when it was reported; null before any.</summary>
    public (float X, float Y, DateTime At)? LocalPosition
    {
        get
        {
            lock (_gate)
            {
                return _position;
            }
        }
    }

    private readonly Queue<(DateTime At, float X, float Y)> _recentSpawns = new();

    /// <summary>True while <see cref="BestPosition"/> is a fresh exact report of the game; false when it is only the guess from the entities around.</summary>
    public bool PositionIsExact
    {
        get
        {
            lock (_gate)
            {
                return _position is { } fix && Now - fix.At <= FixTrust;
            }
        }
    }

    /// <summary>
    /// The best guess of where the player is: the server reports the player's own position only at skills, hits and corrections, but it announces every
    /// monster and player that comes into range (a radius of roughly 65 m) with its place and moves them with the movement frames. A fresh exact report
    /// (up to <see cref="FixTrust"/>) is taken as it is; after that the middle of the entities around him, which is 10 m off in the median where an old
    /// report is 68 m off after 5 to 15 s.
    /// </summary>
    public (float X, float Y, DateTime At)? BestPosition
    {
        get
        {
            lock (_gate)
            {
                DateTime now = Now;
                // an exact report is good to half a metre while it is fresh; after a few seconds the player has walked on (68 m off on average after 5 to 15 s)
                if (_position is { } fix && now - fix.At <= FixTrust)
                {
                    return fix;
                }

                // The game reports the player's own position only for some movements (not when a monster is targeted), so it can stay unknown for a long
                // time (after a relog, or standing still). The monsters and players around him, announced or moved and not gone again, surround him
                // (within the ~65 m range): their middle is 10 m off in the median (measured on recordings), far better than an old report.
                if (EnvironmentEstimateLocked(now) is { } around && GuessIsPlausible(around.X, around.Y, now))
                {
                    return (around.X, around.Y, now);
                }

                return _position;
            }
        }
    }

    /// <summary>
    /// The middle of the monsters around the player is only a guess, and monsters far outside his range are announced too (a group that respawns
    /// 190 m away, seen at an obelisk: the guess jumped there every ten seconds and the map swung back and forth while he stood still). A guess that
    /// lies further from his last exact place than he could have walked since (10 m/s plus 30 m, for at most 12 s) is not taken; with no exact place
    /// known yet every guess counts.
    /// </summary>
    private bool GuessIsPlausible(float x, float y, DateTime now)
    {
        if (_position is not { } last)
        {
            return true;
        }

        double seconds = Math.Min((now - last.At).TotalSeconds, 12);
        double dx = x - last.X, dy = y - last.Y;
        return Math.Sqrt(dx * dx + dy * dy) <= 3000 + 1000 * seconds;
    }

    /// <summary>The player's height (world units, 100 = 1 m) from the last report that carried one (an effect he cast, a position or zone frame), and when.</summary>
    public (float Z, DateTime At)? PlayerHeight
    {
        get
        {
            lock (_gate)
            {
                return _playerZ;
            }
        }
    }

    private (float Z, DateTime At)? _playerZ;

    public void NoteLocalPosition(float x, float y, float z = float.NaN)
    {
        lock (_gate)
        {
            if (float.IsFinite(z))
            {
                _playerZ = (z, Now);
            }

            if (PositionProbe is { } probe && _position is { } before && EnvironmentEstimateLocked(Now) is { } env)
            {
                probe(((Now - before.At).TotalSeconds, Distance(before.X, before.Y, x, y), Distance(env.X, env.Y, x, y), env.Count, Now, x, y));
            }

            _position = (x, y, Now);
            _positionIsSpawn = false;
        }
    }

    private static double Distance(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by)) / 100.0;

    private bool _positionIsSpawn;

    /// <summary>Where a zone frame put the player (a teleport or a loading screen): an exact place, but of the new zone, so a map change keeps it.</summary>
    public event Action<DateTime, float, float>? SpawnProbe;

    public void NoteSpawnPosition(float x, float y, float z = float.NaN)
    {
        SpawnProbe?.Invoke(Now, x, y);
        lock (_gate)
        {
            if (float.IsFinite(z))
            {
                _playerZ = (z, Now);
            }

            _position = (x, y, Now);
            _positionIsSpawn = true;
            _around.Clear();
            // the monsters and cubes announced so far belong to the place he left (the game does not always announce their end): the ones of the new place
            // follow this frame
            _env.Clear();
            _mobPositions.Clear();
            _liveMobs.Clear();
            _recentSpawns.Clear();
        }
    }

    private int _zoneId;

    /// <summary>The zone the last zone frame named (0 before any).</summary>
    public int ZoneId
    {
        get
        {
            lock (_gate)
            {
                return _zoneId;
            }
        }
    }

    public void NoteZone(int zoneId)
    {
        lock (_gate)
        {
            if (zoneId != _zoneId)
            {
                // the game does not take the players away one by one when the zone changes: nobody is in view any more (Stacy's fork)
                _inView.Clear();
                _sideById.Clear();
                if (Aion2Zones.IsOutland(zoneId))
                {
                    // a new round, new numbers
                    _challengers.Clear();
                    _challengerNumbers.Clear();
                    _challengerIds.Clear();
                    _lastChallenger = 0;
                }
            }

            _zoneId = zoneId;
        }
    }

    // ---- The Abyss Outland's nameless challengers ----

    // The game calls every other player there "Nameless Challenger", although the stream carries the real names: the meter does not give away either who it was. Combat id -> a number
    // that only counts who was met first in this round; a player keeps it when he comes back into view under another combat id. It is kept after the round (its rows and its stay are still shown) until the id is announced again elsewhere.
    private readonly Dictionary<int, int> _challengers = new();
    private readonly Dictionary<string, int> _challengerNumbers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _challengerIds = new(StringComparer.Ordinal); // the round's own _idOfName: nobody is linked to who he is elsewhere
    private int _lastChallenger;

    /// <summary>Whether this is another player of an Abyss Outland round, who is shown by class and number only (see <see cref="NameFor"/>).</summary>
    public bool IsChallenger(int id)
    {
        lock (_gate)
        {
            return _challengers.ContainsKey(id) && id != LocalPlayerId;
        }
    }

    // Called under _gate for every id that is a player's; the name when it was just announced.
    private void NoteChallenger(int id, string? name = null)
    {
        if (!Aion2Zones.IsOutland(_zoneId))
        {
            _challengers.Remove(id);
            return;
        }

        if (id == LocalPlayerId)
        {
            return;
        }

        bool numbered = _challengers.TryGetValue(id, out int number);
        if (name is null)
        {
            if (!numbered)
            {
                _challengers[id] = ++_lastChallenger;
            }

            return;
        }

        if (!_challengerNumbers.TryGetValue(name, out int his))
        {
            // the number he fought under before he was announced, unless it is somebody else's (ids are handed out again)
            his = _challengerNumbers[name] = numbered && !_challengerNumbers.ContainsValue(number) ? number : ++_lastChallenger;
        }

        _challengers[id] = his;
    }

    /// <summary>What a nameless challenger is called: a player without a name (so no upload ever takes him), with class and number, "Player #Sorcerer 7"; <see cref="Ui.ShownNames"/> puts it into words.</summary>
    public static string ChallengerName(string? className, int number) => className is { Length: > 0 } and not "?" ? $"Player #{className} {number}" : $"Player #{number}";

    // ---- The PvP alerts' data (the idea and the frames are Stacy's fork's, 2026-11-14, MIT; see Ui/PvpWatch.cs): who is in view, who aims at whom ----

    private readonly HashSet<int> _inView = new();
    private readonly List<(int Actor, int Target, DateTime At)> _targetLog = new();
    private long _targetTotal;

    /// <summary>A player appeared (the first-sight frame): he is in view until the game says he is gone (0x4736) or the zone changes.</summary>
    public void NoteAppearance(int id)
    {
        lock (_gate)
        {
            _inView.Add(id);
            NoteChallenger(id);
        }
    }

    /// <summary>The game said this player is gone from view (0x4736).</summary>
    public void NotePlayerGone(int id)
    {
        lock (_gate)
        {
            _inView.Remove(id);
        }
    }

    /// <summary>An actor's new target (0 = none); the log keeps the last few thousand changes.</summary>
    public void NoteActorTarget(int actor, int target, DateTime at)
    {
        lock (_gate)
        {
            _targetLog.Add((actor, target, at));
            _targetTotal++;
            if (_targetLog.Count > 4000)
            {
                _targetLog.RemoveRange(0, 1000);
            }
        }
    }

    /// <summary>The target changes noted after the first <paramref name="after"/> ones (a running count); <paramref name="total"/> is the count now, to be handed back next time.</summary>
    public IReadOnlyList<(int Actor, int Target, DateTime At)> TargetsSince(long after, out long total)
    {
        lock (_gate)
        {
            total = _targetTotal;
            long first = _targetTotal - _targetLog.Count;
            int skip = (int)Math.Clamp(after - first, 0, _targetLog.Count);
            return _targetLog.Skip(skip).ToList();
        }
    }

    /// <summary>The faction byte of a player's first-sight frame (1 = a player of an Elyos server, 2 = of an Asmodian server); 0 when not seen.</summary>
    public int FactionByteOf(int id)
    {
        lock (_gate)
        {
            return _factionById.GetValueOrDefault(id);
        }
    }

    /// <summary>The local player's faction, from his own server (1xxx Elyos, 2xxx Asmodian); 0 while unknown.</summary>
    public int OwnFactionByte
    {
        get
        {
            lock (_gate)
            {
                int server = _character?.ServerId ?? 0;
                return server / 1000 is 1 or 2 ? server / 1000 : 0;
            }
        }
    }

    /// <summary>The side a player has in the running Abyss match (1 = Elyos, 2 = Asmodian), from the low bits of the byte two behind the faction byte of his first-sight frame; 0 outside the Abyss.
    /// Measured on the recording of Issue 33 (6 December 2026, Ludra against Marchutan, both Asmodian servers): the paired server's players carry 1, the own server's 2, while the faction byte
    /// says 2 for all; in the cross-faction match of 15 November the side equals the faction byte. So the Abyss matchmaking can set Asmodians against Asmodians (or Elyos against Elyos).</summary>
    private readonly Dictionary<int, int> _sideById = new();

    /// <summary>A player's side in the running match, from his first-sight frame (only 1 and 2 count; 0 = not in a match).</summary>
    public void NoteSide(int id, int side)
    {
        if (side is not (1 or 2))
        {
            return;
        }

        lock (_gate)
        {
            _sideById[id] = side;
        }
    }

    /// <summary>The side of a player in the running match; the faction byte when the match gave him none; 0 when unknown.</summary>
    public int SideOf(int id)
    {
        lock (_gate)
        {
            return _sideById.TryGetValue(id, out int side) ? side : _factionById.GetValueOrDefault(id);
        }
    }

    /// <summary>The local player's side in the match: what the players of his own server and his party carry (the most), else the faction of his server.</summary>
    public int OwnSide
    {
        get
        {
            int ownServer = LocalCharacter?.ServerId ?? 0;
            int[] ids;
            lock (_gate)
            {
                ids = _sideById.Keys.ToArray();
            }

            var party = PartyNames;
            int one = 0, two = 0;
            foreach (int id in ids)
            {
                bool mine = (ownServer > 0 && ServerIdOf(id) == ownServer) || (NameFor(id) is { } name && party.Contains(name));
                if (!mine)
                {
                    continue;
                }

                if (SideOf(id) == 1)
                {
                    one++;
                }
                else
                {
                    two++;
                }
            }

            return one + two > 0 ? (two >= one ? 2 : 1) : OwnFactionByte;
        }
    }

    /// <summary>Whether a player is an enemy: his side in the match differs from the own side (without a match side: his faction byte from the own faction). The side is what counts because the Abyss
    /// can pair two servers of one faction. Measured on 18 November 2026 in the lower Abyss (zone 20, 20:35 to 20:53): the 747 players seen with faction 1 and the
    /// 81 with faction 2 - the players who struck the own Elyos character with damage skills were all Asmodians (19 of 19), the friends who healed him Elyos.
    /// Stacy's fork reads the byte the other way round (1 = enemy); on our recording it is faction. False while the own or the player's side is unknown.</summary>
    public bool IsHostilePlayer(int id) => IsHostilePlayer(id, OwnSide);

    private bool IsHostilePlayer(int id, int own)
    {
        int his = SideOf(id);
        return own != 0 && his != 0 && own != his;
    }

    /// <summary>All players in view right now, friend or foe (for the free-for-all of the Abyss Outland).</summary>
    public IReadOnlyCollection<int> PlayersInView()
    {
        lock (_gate)
        {
            return _inView.ToList();
        }
    }

    /// <summary>Whether this is a player who is in view right now.</summary>
    public bool IsPlayerInView(int id)
    {
        lock (_gate)
        {
            return _inView.Contains(id);
        }
    }

    /// <summary>The enemies in view right now: appeared, counted as enemies, and not gone since.</summary>
    public IReadOnlyCollection<int> HostilePlayersInView()
    {
        int own = OwnSide;
        lock (_gate)
        {
            return _inView.Where(id => IsHostilePlayer(id, own)).ToList();
        }
    }

    /// <summary>The monsters announced most recently with their place (the last 60), to tell which map the player is on.</summary>
    public void NoteMobPosition(int entityId, int npcId, float x, float y)
    {
        lock (_gate)
        {
            _liveMobs[entityId] = (npcId, x, y);
            _around[entityId] = (x, y, Now);
            _recentSpawns.Enqueue((Now, x, y));
            while (_recentSpawns.Count > 0 && Now - _recentSpawns.Peek().At > TimeSpan.FromSeconds(30))
            {
                _recentSpawns.Dequeue();
            }
            if (_liveMobs.Count > 1000)
            {
                _liveMobs.Clear(); // nothing is ever that close: the table lost its removals
            }

            _mobPositions.Enqueue((npcId, x, y));
            while (_mobPositions.Count > 60)
            {
                _mobPositions.Dequeue();
            }
        }
    }

    private readonly Dictionary<int, (int NpcId, float X, float Y)> _liveMobs = new();

    /// <summary>The monsters around the player right now: announced when they come into range (with their place) and gone again when the
    /// game says they died or disappeared.</summary>
    public void ForgetLiveMob(int entityId)
    {
        lock (_gate)
        {
            _liveMobs.Remove(entityId);
            _around.Remove(entityId);
        }
    }

    public IReadOnlyList<(int NpcId, float X, float Y)> LiveMobs()
    {
        lock (_gate)
        {
            return _liveMobs.Values.ToArray();
        }
    }

    /// <summary>What happens to an environment object the game announced (a Hidden Cube goes through all of them).</summary>
    public enum EnvState { InSight, Opening, OutOfSight }

    private sealed class EnvObject
    {
        public required string Kind { get; init; }
        public required string Key { get; init; }
        public float X, Y, Z;
        public long CreatedMs;
        public DateTime At;
        public EnvState State;
        public int Actor;
        public int KeysNeeded = 1;
    }

    private readonly Dictionary<int, EnvObject> _env = new();

    // The way a Hidden Cube is told from its announcement (template list, the open frames 3836/3a36, the remove reason 04 opened / 01 out of sight, the spawn time and
    // height in the spawn frame) follows the findings of the open source project dr89mh/aion2-cube-radar (https://github.com/dr89mh/aion2-cube-radar, docs/FINDINGS.md B5-B12),
    // checked against our own recordings; no code of it is used.

    /// <summary>A collectible or Hidden Cube was announced by the game (env object spawn frame: it is in range and there). <paramref name="z"/> is the height and
    /// <paramref name="createdMs"/> the Unix time the object came into being (0 when the frame does not carry it).</summary>
    public void NoteEnv(int entityId, string kind, string key, float x, float y, float z = 0, long createdMs = 0, int keysNeeded = 1)
    {
        lock (_gate)
        {
            if (kind == "Cube" && !(_env.TryGetValue(entityId, out var known) && known.State != EnvState.OutOfSight))
            {
                CubeArrivals++; // new, or back in sight after it was out of sight
                if (key == LargeCubeKey)
                {
                    LargeCubeArrivals++;
                    LastLargeCubeKeysNeeded = keysNeeded;
                }
            }

            _env[entityId] = new EnvObject { Kind = kind, Key = key, X = x, Y = y, Z = z, CreatedMs = createdMs, At = Now, KeysNeeded = keysNeeded };
            if (_env.Count > 3000)
            {
                _env.Clear(); // nothing is ever that close: the table lost its removals
            }
        }
    }

    /// <summary>The object is gone: <paramref name="reason"/> 4 = gathered or opened, 1 = out of range. A Hidden Cube that is only out of range stays remembered (it most
    /// likely still stands there) and counts as a departure for the "out of sight" sound.</summary>
    public void ForgetEnv(int entityId, int reason = 0)
    {
        lock (_gate)
        {
            if (reason == 1 && _env.TryGetValue(entityId, out var obj) && obj.Kind == "Cube")
            {
                if (obj.State != EnvState.OutOfSight)
                {
                    CubeDepartures++;
                }

                obj.State = EnvState.OutOfSight;
                obj.At = Now;
                return;
            }

            _env.Remove(entityId);
        }
    }

    /// <summary>A player starts opening an environment object (frame 3836; the cube stays in sight, the actor is the player's entity id).</summary>
    public void NoteEnvOpening(int entityId, int actorId)
    {
        lock (_gate)
        {
            if (_env.TryGetValue(entityId, out var obj))
            {
                obj.State = EnvState.Opening;
                obj.Actor = actorId;
            }
        }
    }

    /// <summary>The Hidden Cubes with what is known of each, in sight or out of sight (an opened one is gone and no longer listed).</summary>
    public IReadOnlyList<(int Id, float X, float Y, float Z, long CreatedMs, EnvState State, int Actor)> CubeDetails()
    {
        lock (_gate)
        {
            return _env.Where(c => c.Value.Kind == "Cube").Select(c => (c.Key, c.Value.X, c.Value.Y, c.Value.Z, c.Value.CreatedMs, c.Value.State, c.Value.Actor)).ToArray();
        }
    }

    /// <summary>The collectibles in range right now (one that was never reported gone is dropped after 15 minutes; a cube out of range is not listed).</summary>
    public IReadOnlyList<(string Kind, string Key, float X, float Y)> LiveEnv()
    {
        lock (_gate)
        {
            foreach (int stale in _env.Where(c => Now - c.Value.At > (c.Value.State == EnvState.OutOfSight ? RememberedCubeFor : TimeSpan.FromMinutes(15))).Select(c => c.Key).ToList())
            {
                _env.Remove(stale);
            }

            return _env.Values.Where(c => c.State != EnvState.OutOfSight).Select(c => (c.Kind, c.Key, c.X, c.Y)).ToArray();
        }
    }

    /// <summary>How long a cube that left the player's range is remembered as standing where it was.</summary>
    private static readonly TimeSpan RememberedCubeFor = TimeSpan.FromMinutes(30);

    /// <summary>How many times a Hidden Cube has gone out of range (the player moved away from it): the "out of sight" sound plays when the number grows.</summary>
    public int CubeDepartures { get; private set; }

    /// <summary>How many Hidden Cubes have come into range so far (a new entity each, a repeated announcement of the same one does not count): the map
    /// plays its arrival chime when the number grows (Stacy's idea, 17 October 2026).</summary>
    public int CubeArrivals { get; private set; }

    /// <summary>The militia guards announced around the player right now (see <see cref="Aion2Guards"/>).</summary>
    public IReadOnlyList<(float X, float Y)> LiveGuards() => LiveMobs().Where(m => Aion2Guards.IsGuard(m.NpcId)).Select(m => (m.X, m.Y)).ToArray();

    /// <summary>The item key of the Large Hidden Cube (five keys to open; a cube of kind Cube like the small one, with its own name, picture and colour).</summary>
    public const string LargeCubeKey = "Large Hidden Cube";
    /// <summary>The keys the Large Hidden Cube that came into range last needs to be opened (five or ten, from its env id).</summary>
    public int LastLargeCubeKeysNeeded { get; private set; } = 5;

    /// <summary>How many Large Hidden Cubes have come into range so far (they count in <see cref="CubeArrivals"/> too): the map plays its double chime when this number grows.</summary>
    public int LargeCubeArrivals { get; private set; }

    /// <summary>The (small) Hidden Cubes in range right now.</summary>
    public IReadOnlyList<(float X, float Y)> LiveCubes() => LiveEnv().Where(e => e.Kind == "Cube" && e.Key != LargeCubeKey).Select(e => (e.X, e.Y)).ToArray();

    /// <summary>The Large Hidden Cubes in range right now.</summary>
    public IReadOnlyList<(float X, float Y)> LiveLargeCubes() => LiveEnv().Where(e => e.Kind == "Cube" && e.Key == LargeCubeKey).Select(e => (e.X, e.Y)).ToArray();

    /// <summary>The Hidden Cubes of both sizes in range right now with their height (the game announces it with the place).</summary>
    /// <param name="keys">The Hidden Cube keys the character has, when known: a cube counts only when the keys suffice to open it (a Large Hidden Cube needs five or ten).</param>
    public IReadOnlyList<(float X, float Y, float Z)> LiveCubesWithHeight(long? keys = null)
    {
        lock (_gate)
        {
            return _env.Values.Where(c => c.Kind == "Cube" && c.State != EnvState.OutOfSight && (keys is null || keys >= c.KeysNeeded)).Select(c => (c.X, c.Y, c.Z)).ToArray();
        }
    }

    public IReadOnlyList<(int NpcId, float X, float Y)> RecentMobPositions()
    {
        lock (_gate)
        {
            return _mobPositions.ToArray();
        }
    }

    /// <summary>A new map: what was learnt about the old one no longer applies. The place a zone frame put the player at is of the new map and stays
    /// (the character record that triggers this arrives a few seconds after the zone frame).</summary>
    public void ForgetPlace()
    {
        lock (_gate)
        {
            if (!(_positionIsSpawn && _position is { } spawn && Now - spawn.At < TimeSpan.FromSeconds(60)))
            {
                _position = null;
            }

            _around.Clear();

            _env.Clear();
            _mobPositions.Clear();
            _liveMobs.Clear();
            _recentSpawns.Clear();
        }
    }

    private int _zoneEpoch;

    /// <summary>Counts the zone changes: what hangs on an entity of the zone left (the boss bar) must not outlive it.</summary>
    public int ZoneEpoch
    {
        get
        {
            lock (_gate)
            {
                return _zoneEpoch;
            }
        }
    }

    /// <summary>The player entered another zone: the marked monster and the last one hit are gone with the zone.</summary>
    public void ForgetFight()
    {
        lock (_gate)
        {
            _target = null;
            _lastHit = null;
            _zoneEpoch++;
        }
    }

    private (int EntityId, DateTime At)? _target;

    /// <summary>The monster the local player marked last (tab or click), with the time it was marked; null before any or after it died.</summary>
    public (int EntityId, int? NpcId, DateTime At)? LocalTarget
    {
        get
        {
            lock (_gate)
            {
                return _target is { } t ? (t.EntityId, _npcIds.TryGetValue(t.EntityId, out int npc) ? npc : null, t.At) : null;
            }
        }
    }

    public void SetLocalTarget(int entityId)
    {
        // After a death the game sends the killer as the new target (Stacy's fork, recordings of 2026-11-14): it is kept, so the dead player sees who killed him.
        lock (_gate)
        {
            _target = (entityId, DateTime.UtcNow);
        }
    }

    /// <summary>False while the last hit points read for the local player are 0 (he is dead); true otherwise, also while unknown.</summary>
    public bool LocalPlayerAlive => LocalPlayerId < 0 || HitPoints.Latest(LocalPlayerId) is not { Hp: 0 };

    private (int EntityId, DateTime At)? _lastHit;

    /// <summary>The monster the local player hit last, with the time: stands in for the target when the player aims with the camera (no mark message is sent then).</summary>
    public (int EntityId, int? NpcId, DateTime At)? LocalHitTarget
    {
        get
        {
            lock (_gate)
            {
                return _lastHit is { } t ? (t.EntityId, _npcIds.TryGetValue(t.EntityId, out int npc) ? npc : null, t.At) : null;
            }
        }
    }

    public void NoteLocalHit(int entityId)
    {
        lock (_gate)
        {
            _lastHit = (entityId, DateTime.UtcNow);
        }
    }

    public void ClearLocalTarget(int entityId)
    {
        lock (_gate)
        {
            if (_lastHit is { } h && h.EntityId == entityId)
            {
                _lastHit = null;
            }

            if (_target is { } t && t.EntityId == entityId)
            {
                _target = null;
            }
        }
    }

    /// <summary>The NPC id a monster was announced with, when its spawn frame was seen.</summary>
    public int? NpcIdOf(int entityId)
    {
        lock (_gate)
        {
            return _npcIds.TryGetValue(entityId, out int npcId) ? npcId : null;
        }
    }

    private IReadOnlyList<Aion2SpeciesKnowledge>? _species;

    public IReadOnlyList<Aion2SpeciesKnowledge> LocalSpecies
    {
        get
        {
            lock (_gate)
            {
                return _species ?? Array.Empty<Aion2SpeciesKnowledge>();
            }
        }
    }

    private IReadOnlyList<Aion2TitleSlot>? _titles;
    private Aion2Pantheon? _pantheon;
    private Aion2ActionBars? _actionBars;
    private Dictionary<int, IReadOnlyList<Aion2MacroStep>>? _macros;

    /// <summary>The own ability macros per skill preset (page 1..3): the steps in order; null before the login sent them.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<Aion2MacroStep>>? LocalMacros
    {
        get
        {
            lock (_gate)
            {
                return _macros;
            }
        }
    }

    /// <summary>The login's settings replace the stored macros (they always carry every preset that has one).</summary>
    public void SetMacros(Dictionary<int, IReadOnlyList<Aion2MacroStep>> macros)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _macros = macros;
            Arrived(nameof(_macros));
            _listsAt = DateTime.UtcNow;
            NoteLoginFrame();
        }

        ActionBarsChanged?.Invoke();
    }

    /// <summary>The own action bars (the three pages = the three skill presets) as the login sent them; null before it did.</summary>
    public Aion2ActionBars? LocalActionBars
    {
        get
        {
            lock (_gate)
            {
                return _actionBars;
            }
        }
    }

    /// <summary>The login's action bars replace the stored ones (the login always carries all three pages).</summary>
    public void SetActionBars(IReadOnlyDictionary<int, IReadOnlyList<Aion2ActionSlot>> pages)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _actionBars = new Aion2ActionBars(pages);
            Arrived(nameof(_actionBars));
            _listsAt = DateTime.UtcNow;
            _bar = BarOf(_activePreset);
            _skills = _skills?.Select(s => s with { Equipped = _bar.Contains(s.SkillId) }).ToList();
        }

        ActionBarsChanged?.Invoke();
    }

    /// <summary>The own action bars were read (the login).</summary>
    public event Action? ActionBarsChanged;

    /// <summary>The own Pantheon as the game sent it (login: the active setup and the registered decorations; later each setup it shows); null before it did.</summary>
    public Aion2Pantheon? LocalPantheon
    {
        get
        {
            lock (_gate)
            {
                return _pantheon;
            }
        }
    }

    /// <summary>The login's registered decorations replace the stored list; the setups are kept as they were.</summary>
    public void SetPantheonOwned(IReadOnlyList<int> owned)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _pantheon = new Aion2Pantheon(_pantheon?.Presets ?? new Dictionary<int, IReadOnlyList<Aion2PantheonSlot>>(), owned);
            Arrived("pantheon");
            _listsAt = DateTime.UtcNow;
        }

        PantheonChanged?.Invoke();
    }

    /// <summary>A decoration was registered: it joins the login's list. Without that list nothing is stored, one decoration would look like all of them.</summary>
    public void AddPantheonOwned(int id)
    {
        IReadOnlyList<int> owned = LocalPantheon?.Owned ?? Array.Empty<int>();
        if (owned.Count > 0 && !owned.Contains(id))
        {
            SetPantheonOwned(owned.Append(id).ToList());
        }
    }

    /// <summary>The own Pantheon changed (the login's list, a setup seen when a preset is shown or saved).</summary>
    public event Action? PantheonChanged;

    /// <summary>The setup of one preset (empty = nothing set up) replaces the one seen before; the other presets stay.</summary>
    public void SetPantheonPreset(int preset, IReadOnlyList<Aion2PantheonSlot> slots)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            var presets = new Dictionary<int, IReadOnlyList<Aion2PantheonSlot>>(_pantheon?.Presets ?? new Dictionary<int, IReadOnlyList<Aion2PantheonSlot>>()) { [preset] = slots };
            _pantheon = new Aion2Pantheon(presets, _pantheon?.Owned ?? Array.Empty<int>());
            Arrived($"pantheon {preset}");
            _listsAt = DateTime.UtcNow;
        }

        PantheonChanged?.Invoke();
    }

    /// <summary>The titles the local player wears (slot 1..3); empty before the game sent them.</summary>
    public IReadOnlyList<Aion2TitleSlot> LocalTitles
    {
        get
        {
            lock (_gate)
            {
                return _titles ?? Array.Empty<Aion2TitleSlot>();
            }
        }
    }

    public void SetLocalTitles(IReadOnlyList<Aion2TitleSlot> titles)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            // A frame with all three slots is the full set (login); a shorter one is taken as a change of just those
            // slots, so the titles it does not mention stay.
            if (titles.Count < 3 && _titles is { Count: > 0 })
            {
                _titles = _titles.Where(t => titles.All(n => n.Slot != t.Slot)).Concat(titles).OrderBy(t => t.Slot).ToList();
            }
            else
            {
                _titles = titles;
            }

            foreach (var title in titles)
            {
                Arrived($"title {title.Slot}");
            }

            _listsAt = DateTime.UtcNow;
        }

        NotifyCharacterChanged();
    }

    private Dictionary<int, int>? _attributes;
    private Dictionary<int, int>? _stats;
    private Aion2Wing? _wing;
    private int? _activePet;

    /// <summary>The base attributes (ids 1..6) and Lord values (7..17) of the local player, as the stat frame
    /// (<see cref="OpcodeFamily.Attributes"/>) last reported them; null before it arrived.</summary>
    public IReadOnlyDictionary<int, int>? LocalAttributes
    {
        get
        {
            lock (_gate)
            {
                return _attributes is null ? null : new Dictionary<int, int>(_attributes);
            }
        }
    }

    /// <summary>The attributes of a stat frame. It always carries the whole table and leaves out what is zero (133 to 137 values in every one of 41 frames of one character), so an id it does not name is zero.</summary>
    public void SetLocalAttributes(IReadOnlyDictionary<int, int> values)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _attributes = Enumerable.Range(Aion2Attributes.FirstId, Aion2Attributes.LastId - Aion2Attributes.FirstId + 1).ToDictionary(id => id, id => values.GetValueOrDefault(id));

            _listsAt = DateTime.UtcNow;
        }

        NotifyCharacterChanged();
    }

    /// <summary>Every value of the stat frame (<see cref="OpcodeFamily.Attributes"/>) of the local player by stat id, the base attributes and
    /// Lord values included (the stat window's attack, damage boni and rates: see <see cref="Aion2StatIds"/>); null before it arrived.
    /// Kept in the character file (the last values seen), so a restart of the tool still shows the stat window.</summary>
    public IReadOnlyDictionary<int, int>? LocalStats
    {
        get
        {
            lock (_gate)
            {
                return _stats is null ? null : new Dictionary<int, int>(_stats);
            }
        }
    }

    /// <summary>The whole stat table of a stat frame; it replaces the one before (see <see cref="SetLocalAttributes"/>).</summary>
    public void SetLocalStats(IReadOnlyDictionary<int, int> values)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _stats = new Dictionary<int, int>(values);
            Arrived(nameof(_stats));
        }

        NotifyCharacterChanged();
    }

    /// <summary>The wing and wing skin of the local player; null when the login record did not carry them.</summary>
    private readonly Dictionary<string, int> _owned = new();

    /// <summary>How many titles, wings and teleporters the character owns, as the login lists say (keys "titles", "wings", "teleporters"); empty before them.</summary>
    public IReadOnlyDictionary<string, int> OwnedCounts()
    {
        lock (_gate)
        {
            return new Dictionary<string, int>(_owned);
        }
    }

    public void NoteOwned(string kind, int count)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _owned[kind] = count;
            Arrived($"owned {kind}");
        }

        NotifyCharacterChanged();
    }

    public Aion2Wing? LocalWing
    {
        get
        {
            lock (_gate)
            {
                return _wing;
            }
        }
    }

    public void SetLocalWing(Aion2Wing wing)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _wing = wing;
            Arrived(nameof(_wing));
        }

        NotifyCharacterChanged();
    }

    /// <summary>The species id of the pet the local player has summoned (0 = none); null before the pet list arrived.</summary>
    public int? LocalActivePet
    {
        get
        {
            lock (_gate)
            {
                return _activePet;
            }
        }
    }

    public void SetLocalActivePet(int petSpecies)
    {
        if (_standIn)
        {
            return;
        }

        bool changed;
        lock (_gate)
        {
            changed = _activePet != petSpecies;
            _activePet = petSpecies;
            Arrived(nameof(_activePet));
        }

        if (changed)
        {
            NotifyCharacterChanged();
        }
    }

    /// <summary>The pet circles of the local player: one per species, the quality of every effect slot of page 1.</summary>
    public IReadOnlyList<Aion2Pet> LocalPets
    {
        get
        {
            lock (_gate)
            {
                return (_species ?? Array.Empty<Aion2SpeciesKnowledge>())
                    .Select(k =>
                    {
                        var page = k.Effects.Where(e => e.Page == 1).ToList();
                        var kinds = new int[page.Count == 0 ? 0 : page.Max(e => e.Slot) + 1];
                        foreach (var e in page)
                        {
                            kinds[e.Slot] = e.Kind;
                        }

                        return new Aion2Pet(k.SpeciesId, k.Level, kinds);
                    })
                    .ToList();
            }
        }
    }

    public void SetLocalSpecies(IReadOnlyList<Aion2SpeciesKnowledge> species)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _species = species;
            Arrived(nameof(_species));
            _listsAt = DateTime.UtcNow;
        }

        NotifyCharacterChanged();
    }

    public void SetLocalDaevanion(IReadOnlyList<Aion2DaevanionBoard> boards)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _daevanion = boards;
            Arrived(nameof(_daevanion));
            _listsAt = DateTime.UtcNow;
            NoteLoginFrame();
        }

        NotifyCharacterChanged();
    }

    /// <summary>One skill entry the game sent (its level changed, or a preset switch named it): replaces that skill in the list, everything else stays as it was. It is not a list, so it
    /// does not trigger what the first full list after a preset switch does to the stigmas.</summary>
    public void UpdateLocalSkill(Aion2SkillEntry entry)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _listsAt = DateTime.UtcNow;
            Arrived($"skill {entry.SkillId}");
            _liveLists = true;
            var list = (_skills ?? Array.Empty<Aion2SkillEntry>()).ToList();
            Aion2SkillEntry shown = entry with { Stigma = _stigmas.Contains(entry.SkillId), Equipped = _bar.Contains(entry.SkillId), Stones = StonesOf(entry.SkillId) };
            int at = list.FindIndex(s => s.SkillId == entry.SkillId);
            if (at >= 0)
            {
                list[at] = shown;
            }
            else
            {
                list.Add(shown);
            }

            _skills = list;
        }

        NotifyCharacterChanged();
    }

    /// <summary>A variant skill the game took away: gone from the list (the new variant arrives as an entry of its own).</summary>
    public void RemoveLocalSkill(int skillId)
    {
        lock (_gate)
        {
            if (_skills is null || _skills.All(s => s.SkillId != skillId))
            {
                return;
            }

            _skills = _skills.Where(s => s.SkillId != skillId).ToList();
        }

        NotifyCharacterChanged();
    }

    /// <summary>True when the game sent skill levels in this session (the login list or an entry), not only a saved file: the levels are then the game's own, kept up to date by the entries it sends when one changes.</summary>
    public bool SkillLevelsLive
    {
        get
        {
            lock (_gate)
            {
                return _liveLists && _skills is { Count: > 0 };
            }
        }
    }

    public void SetLocalSkills(IReadOnlyList<Aion2SkillEntry> skills)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            // The game re-sends the list on a zone change, and not every zone sends every skill (a stigma
            // went missing after one): what an earlier list had and the new one lacks is kept, what the
            // new one has wins.
            _listsAt = DateTime.UtcNow;
            // A list can arrive before the new character's own record (and so before the twink reset
            // above could run): the old character's class skills (id prefix 10-19) would then stay
            // merged into the new one for good. The class the new list is mostly made of decides.
            int? classPrefix = skills.Select(s => s.SkillId / 1_000_000).Where(k => k is >= 10 and < 20)
                .GroupBy(k => k).OrderByDescending(g => g.Count()).Select(g => (int?)g.Key).FirstOrDefault();
            // The list that follows a preset switch (and the first one of a login) names the stigmas of that preset and no others: a stigma
            // of the old list that it lacks is in another preset (it would otherwise show as a fifth and sixth one).
            bool replaceStigmas = _pruneStigmas;
            var merged = (_skills ?? Array.Empty<Aion2SkillEntry>())
                .Where(old => skills.All(s => s.SkillId != old.SkillId))
                .Where(old => !replaceStigmas || !old.Stigma && !_stigmas.Contains(old.SkillId))
                .Where(old => classPrefix is null || old.SkillId / 1_000_000 is < 10 or >= 20 || old.SkillId / 1_000_000 == classPrefix)
                .Concat(skills);
            _liveLists = true;
            if (_pruneStigmas)
            {
                // The first full list after a switch: a stigma it does not list is not in that preset.
                _stigmas.IntersectWith(skills.Select(k => k.SkillId));
                _pruneStigmas = false;
            }

            foreach (var skill in skills)
            {
                Arrived($"skill {skill.SkillId}");
            }

            _skills = merged.Select(s => s with { Stigma = _stigmas.Contains(s.SkillId), Equipped = _bar.Contains(s.SkillId), Stones = StonesOf(s.SkillId) }).ToList();
        }

        NotifyCharacterChanged();
    }

    // ---- skill presets -------------------------------------------------------------------------------------------------
    // The server sends only the active preset. The skill list, stigmas and stone choices of the preset that was active are kept
    // in _skills/_stigmas/_stones; on a switch they go to _presets and the data of the new preset (or, if it was never seen, the
    // unchanged part of the old one, which the burst of frames after the switch overwrites) takes their place.

    private sealed class PresetSlot
    {
        public IReadOnlyList<Aion2SkillEntry>? Skills;
        public HashSet<int> Stigmas = new();
        public Dictionary<int, int[]> Stones = new();
        public DateTime At;
    }

    private int _activePreset = 1;
    private DateTime _presetAt = DateTime.Now;
    private bool _pruneStigmas;
    private bool _presetKnown;
    private bool _liveLists; // the game sent a skill list, stigma list or slot choices in this session (not only a restored file)
    private readonly Dictionary<int, PresetSlot> _presets = new();
    private readonly Dictionary<int, int[]> _stones = new();

    private IReadOnlyList<int>? StonesOf(int skillId) => _stones.TryGetValue(skillId, out var v) ? v : null;

    /// <summary>The number of the active skill preset (1 until the game says otherwise).</summary>
    public int ActivePreset
    {
        get
        {
            lock (_gate)
            {
                return _activePreset;
            }
        }
    }

    /// <summary>The preset the game switched to (frame 0x90e2 or 0x92e2, and the login state: see <see cref="BeginLogin"/>).</summary>
    public void SwitchPreset(int number)
    {
        if (_standIn)
        {
            return;
        }

        if (number is < 1 or > 9)
        {
            return;
        }

        lock (_gate)
        {
            _listsAt = DateTime.UtcNow;
            if (!_presetKnown)
            {
                _presetKnown = true;
                if (!_liveLists)
                {
                    // The first word of the game on the active preset and only a restored list from before the presets is held: it is taken to
                    // belong to that preset - the lists of the login overwrite it, it is not parked as another preset.
                    _activePreset = number;
                    _pruneStigmas = true;
                    return;
                }
            }

            if (number == _activePreset)
            {
                return;
            }

            // The time a preset shows is when it was last left (the active one: when it became active), so the profile upload only changes
            // with its content and not with every list the game re-sends.
            _presetAt = DateTime.Now;
            FlushPreset();
            _activePreset = number;
            _bar = BarOf(number);
            if (_presets.TryGetValue(number, out PresetSlot? known))
            {
                _skills = known.Skills?.Select(k => k with { Equipped = _bar.Contains(k.SkillId) }).ToList();
                _stigmas.Clear();
                _stigmas.UnionWith(known.Stigmas);
                _stones.Clear();
                foreach (var (id, v) in known.Stones)
                {
                    _stones[id] = v;
                }

                _presetAt = known.At;
                _pruneStigmas = true;
            }
            else
            {
                _skills = null;
                _pruneStigmas = true;
            }
        }

        NotifyCharacterChanged();
    }

    private void FlushPreset()
    {
        if (_skills is null && _stigmas.Count == 0 && _stones.Count == 0)
        {
            return;
        }

        _presets[_activePreset] = new PresetSlot { Skills = _skills, Stigmas = new HashSet<int>(_stigmas), Stones = new Dictionary<int, int[]>(_stones), At = _presetAt };
    }

    private IReadOnlyList<Aion2PresetInfo> PresetsLocked()
    {
        FlushPreset();
        return _presets.OrderBy(kv => kv.Key)
            .Where(kv => kv.Value.Skills is { Count: > 0 })
            .Select(kv =>
            {
                HashSet<int> bar = BarOf(kv.Key);
                return new Aion2PresetInfo(kv.Key, kv.Key == _activePreset, kv.Value.At,
                    kv.Value.Skills!.Select(k => k with { Stigma = kv.Value.Stigmas.Contains(k.SkillId), Equipped = bar.Contains(k.SkillId), Stones = kv.Value.Stones.TryGetValue(k.SkillId, out var v) ? v : null }).ToList());
            })
            .ToList();
    }

    /// <summary>Every preset seen so far, the active one marked; one entry when the character has no presets.</summary>
    public IReadOnlyList<Aion2PresetInfo> LocalPresets
    {
        get
        {
            lock (_gate)
            {
                return PresetsLocked();
            }
        }
    }

    /// <summary>The choices in the specialisation slots of skills (skill id to the stone numbers; 0 = empty). A stigma has
    /// five slots, an active skill three; <paramref name="stigmas"/> are the ones seen with five slots.</summary>
    public void SetLocalSpecSlots(IReadOnlyDictionary<int, int[]> slots, IReadOnlySet<int> stigmas)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            _liveLists = true;
            foreach (var (id, v) in slots)
            {
                _stones[id] = v;
            }

            _stigmas.UnionWith(stigmas);
            if (_skills is not null)
            {
                _skills = _skills.Select(s => s with { Stigma = _stigmas.Contains(s.SkillId), Stones = StonesOf(s.SkillId) }).ToList();
            }
        }

        NotifyCharacterChanged();
    }

    private readonly HashSet<int> _stigmas = new();

    /// <summary>The skill ids the game lists as stigmas; marks them in the skill list whichever of the two
    /// login frames arrives first.</summary>
    public void SetLocalStigmas(IReadOnlySet<int> ids, IReadOnlySet<int> listed)
    {
        if (_standIn)
        {
            return;
        }

        lock (_gate)
        {
            // The login list names the stigmas of the active preset and no others: it replaces the set (a leftover from a restored file or
            // from the other preset would show as a fifth stigma). A frame that names none leaves the set as it was.
            _liveLists = true;
            if (ids.Count > 0)
            {
                _stigmas.Clear();
            }
            else
            {
                _stigmas.RemoveWhere(listed.Contains);
            }

            _stigmas.UnionWith(ids);
            if (_skills is not null)
            {
                _skills = _skills.Select(s => s with { Stigma = _stigmas.Contains(s.SkillId) }).ToList();
            }
        }

        NotifyCharacterChanged();
    }

    private HashSet<int> _bar = new(); // the bar of the active preset

    // The key bound to the class's break-free skill ("Defiance", one per class) is in no bar frame; it is always on the bar (level 13 on the Space key in the checked character).
    private static readonly Lazy<HashSet<int>> BreakFree = new(() => Protocol.Aion2SkillNames.Load().Where(k => k.Value == "Defiance" && k.Key % 10000 == 0).Select(k => k.Key).ToHashSet());

    /// <summary>The base ids of the skills on the action bar of a preset (its page), the ones that step in for another included; empty before the login sent the bars.</summary>
    private HashSet<int> BarOf(int preset)
    {
        var bar = new HashSet<int>();
        if (_actionBars is not null && _actionBars.Pages.TryGetValue(preset, out var slots) && slots.Count > 0)
        {
            bar.UnionWith(slots.SelectMany(k => k.Fallbacks.Prepend(k.SkillId)).Select(id => id / 10000 * 10000));
            bar.UnionWith(BreakFree.Value);
        }

        return bar;
    }

    private readonly Dictionary<string, Aion2InspectedPlayer> _inspected = new(StringComparer.Ordinal);

    /// <summary>Remembers a character window of another player; a newer one for the same name replaces it.</summary>
    public void SetInspected(Aion2InspectedPlayer player)
    {
        player = WithKnownOrigin(player);
        lock (_gate)
        {
            _inspected[player.Name] = player;
        }

        InspectedChanged?.Invoke();
    }

    /// <summary>Notes that this very window (same name, same time) was uploaded.</summary>
    public void MarkInspectedUploaded(string name, DateTime receivedAt)
    {
        lock (_gate)
        {
            if (_inspected.TryGetValue(name, out var window) && window.ReceivedAt == receivedAt)
            {
                _inspected[name] = window with { UploadedAt = DateTime.Now };
            }
        }

        InspectedChanged?.Invoke();
    }

    /// <summary>The window with the faction and the server the stream knows for the name filled in where they are still missing.</summary>
    private Aion2InspectedPlayer WithKnownOrigin(Aion2InspectedPlayer player) =>
        player.Faction is { Length: > 0 } && player.ServerId is > 0
            ? player
            : player with
            {
                Faction = player.Faction is { Length: > 0 } ? player.Faction : FactionOfName(player.Name),
                ServerId = player.ServerId is > 0 ? player.ServerId : ServerIdOfName(player.Name),
            };

    /// <summary>Raised after a character window was remembered (the owner saves the list).</summary>
    public event Action? InspectedChanged;

    /// <summary>Takes over windows saved earlier; one the live stream already delivered is newer and wins.</summary>
    public void RestoreInspected(IEnumerable<Aion2InspectedPlayer> players)
    {
        lock (_gate)
        {
            foreach (var player in players)
            {
                _inspected.TryAdd(player.Name, player);
            }
        }
    }

    public IReadOnlyList<Aion2InspectedPlayer> InspectedPlayers()
    {
        lock (_gate)
        {
            // A player named after his window was opened gets his faction and server now; the next save keeps them.
            foreach (var entry in _inspected.ToList())
            {
                var known = WithKnownOrigin(entry.Value);
                if (known.Faction != entry.Value.Faction || known.ServerId != entry.Value.ServerId)
                {
                    _inspected[entry.Key] = known;
                }
            }

            return _inspected.Values.ToList();
        }
    }

    private void NotifyCharacterChanged()
    {
        Aion2CharacterInfo? current = LocalCharacter;
        if (current is not null)
        {
            CharacterChanged?.Invoke(current);
        }
    }

    private readonly Dictionary<int, Aion2SeenProfile> _seen = new();

    // Entity id -> NPC id of every monster the game announced, for its name (see MonsterNameFor).
    private readonly Dictionary<int, int> _npcIds = new();

    /// <summary>The name of a monster from its NPC id (see <see cref="Protocol.Aion2Npcs"/>), in the app's language; null for a
    /// player, a summon the game did not name, or an NPC the table does not list. Apart from <see cref="NameFor"/>, which
    /// the player recognition relies on.</summary>
    public string? MonsterNameFor(int entityId)
    {
        int npcId;
        lock (_gate)
        {
            if (!_npcIds.TryGetValue(entityId, out npcId))
            {
                return null;
            }
        }

        return Protocol.Aion2Npcs.NameOf(npcId, Protocol.Aion2SkillNames.Language);
    }

    /// <summary>Whether this entity is a training dummy.</summary>
    public bool IsTrainingDummy(int entityId)
    {
        lock (_gate)
        {
            return _npcIds.TryGetValue(entityId, out int npcId) && Protocol.Aion2Npcs.IsTrainingDummy(npcId);
        }
    }

    // Entity id -> NPC id, kept only for monsters that are bosses (see Aion2BossCatalog).
    private readonly Dictionary<int, int> _bossNpcs = new();

    /// <summary>Remembers that the monster with this entity id is the boss with this NPC id. Called
    /// when the game announces a monster; ids that are no boss are ignored.</summary>
    public void RegisterNpc(int entityId, int npcId)
    {
        lock (_gate)
        {
            _npcIds[entityId] = npcId;
            _npcLevels.Remove(entityId); // the id is reused: the level of its earlier life no longer applies
        }

        if (Protocol.Aion2BossCatalog.Find(npcId) is null)
        {
            return;
        }

        lock (_gate)
        {
            _bossNpcs[entityId] = npcId;
        }
    }

    // Entity id -> the monster's level as its spawn frame names it (the difficulty step of an Ascension rite boss).
    private readonly Dictionary<int, int> _npcLevels = new();

    /// <summary>Remembers the level a monster's spawn frame carried.</summary>
    public void NoteNpcLevel(int entityId, int level)
    {
        lock (_gate)
        {
            _npcLevels[entityId] = level;
        }
    }

    /// <summary>The level of a monster, when its spawn frame named one.</summary>
    public int? NpcLevelOf(int entityId)
    {
        lock (_gate)
        {
            return _npcLevels.TryGetValue(entityId, out int level) ? level : null;
        }
    }

    /// <summary>Every entity's hit points as the server reports them, and when a monster was reset
    /// to full health (a wipe and retry under the same entity id).</summary>
    public Aion2HitPoints HitPoints { get; } = new();

    /// <summary>A monster this tough counts as a boss even when the game data does not say so (new bosses, Abyss bosses); no player has that many.</summary>
    public const long BossHitPoints = 500_000;

    private volatile Aion2OwnVitals? _ownVitals;

    /// <summary>The own character's hit points, MP and stamina; null before the server sent any.</summary>
    public Aion2OwnVitals? OwnVitals => _ownVitals;

    /// <summary>The full set, from the own character record.</summary>
    public void SetOwnVitals(Aion2OwnVitals vitals) => _ownVitals = vitals;

    /// <summary>A stats frame: the 4-byte kinds only ever go to the player they belong to, so they name the own entity (its id changes with the zone); one without them counts only for the entity already known.</summary>
    public void NoteOwnVitals(int entity, IReadOnlyList<(byte Kind, uint Value)> small, long? hp, long? hpMax)
    {
        Aion2OwnVitals? now = _ownVitals;
        if (now?.Entity != entity)
        {
            if (small.Count == 0)
            {
                return;
            }

            now = new Aion2OwnVitals(entity);
        }

        _ownVitals = now.With(small, hp, hpMax);
    }

    private readonly Dictionary<int, DateTime> _engagedSince = new();

    /// <summary>An entity went into combat (the game's own signal 0x218d, which also fires when someone only stands too close to a boss).
    /// <paramref name="exact"/>: the signal that carries the start time; the plain "in combat" flag only marks the first time it was seen and
    /// yields to the exact one.</summary>
    public void NoteEngaged(int entity, DateTime at, bool exact = false)
    {
        lock (_gate)
        {
            if (_engagedSince.Count > 5000)
            {
                _engagedSince.Clear();
            }

            if (exact)
            {
                _engagedSince[entity] = at;
            }
            else
            {
                _engagedSince.TryAdd(entity, at);
            }
        }

        HitPoints.NoteCombat(entity, inCombat: true, at);
    }

    /// <summary>An entity left combat (the boss was reset, died or the fight ended).</summary>
    public void NoteDisengaged(int entity, DateTime at = default)
    {
        lock (_gate)
        {
            _engagedSince.Remove(entity);
        }

        HitPoints.NoteCombat(entity, inCombat: false, at);
    }

    /// <summary>When the entity went into combat; null when it is not in combat or the meter did not see it start.</summary>
    public DateTime? EngagedSince(int entity)
    {
        lock (_gate)
        {
            return _engagedSince.TryGetValue(entity, out DateTime at) ? at : null;
        }
    }

    /// <summary>Casts, whom entities aim at and the effects on them (see <see cref="Aion2CombatState"/>).</summary>
    public Aion2CombatState Combat { get; }

    public Aion2EntityDirectory() => Combat = new Aion2CombatState(SummonOwnerOf);

    // Every entity announced by the monster-appears frame: monsters and summons, never players.
    private readonly HashSet<int> _spawned = new();

    /// <summary>Notes that the server announced this entity as a monster (or a summon). An entity id is
    /// reused, so a new spawn wipes the removal of an earlier one.</summary>
    public void NoteSpawned(int entityId)
    {
        lock (_gate)
        {
            _spawned.Add(entityId);
            _removed.Remove(entityId);
        }
    }

    /// <summary>Why and when a monster disappeared; reason 3 = it died, 7 = it vanished alive.</summary>
    public readonly record struct Removal(DateTime At, byte Reason);

    public const byte RemovedDead = 3;

    private readonly Dictionary<int, Removal> _removed = new();

    public void NoteRemoved(int entityId, byte reason, DateTime at)
    {
        lock (_gate)
        {
            _removed[entityId] = new Removal(at, reason);
            _liveMobs.Remove(entityId);
            _around.Remove(entityId);
        }
    }

    /// <summary>The removal of the monster's current spawn, or null while it is still there.</summary>
    public Removal? RemovalOf(int entityId)
    {
        lock (_gate)
        {
            return _removed.TryGetValue(entityId, out Removal removal) ? removal : null;
        }
    }

    /// <summary>True for an entity the server announced with the monster-appears frame (monsters
    /// and summons, never players).</summary>
    public bool IsSpawned(int entityId)
    {
        lock (_gate)
        {
            return _spawned.Contains(entityId);
        }
    }

    /// <summary>The ids of the party members (see <see cref="PartyNames"/>) who play this class.</summary>
    public IReadOnlyList<int> PartyMemberIdsOfClass(string className)
    {
        var party = PartyNames;
        lock (_gate)
        {
            return party.Where(name => _ids.ContainsKey(name)).Select(name => _ids[name]).Distinct()
                .Where(id => _classVotes.TryGetValue(id, out var votes) && votes.MaxBy(v => v.Value).Key == className)
                .ToList();
        }
    }

    /// <summary>The ids of the party members the roster names (the local player included) that are known by id.</summary>
    public IReadOnlyList<int> PartyMemberIds()
    {
        var party = PartyNames;
        lock (_gate)
        {
            var ids = party.Where(name => _ids.ContainsKey(name)).Select(name => _ids[name]).ToList();
            if (LocalPlayerId >= 0 && party.Count > 0)
            {
                ids.Add(LocalPlayerId);
            }

            return ids.Distinct().ToList();
        }
    }

    /// <summary>True for an entity the server announced as a monster that is nobody's summon.</summary>
    public bool IsKnownMonster(int entityId)
    {
        lock (_gate)
        {
            return _spawned.Contains(entityId) && !_summonOwners.ContainsKey(entityId);
        }
    }

    // Summoned entity id -> the player who summoned it (see Aion2FrameDecoder.DecodeNpcSpawn).
    private readonly Dictionary<int, int> _summonOwners = new();

    // Owners found since the last DrainResolvedOwners: hits the summon dealt before (credited to its
    // own id while nobody knew whose it was) can be handed to its owner.
    private readonly List<(int Summon, int Owner)> _resolvedOwners = new();

    /// <summary>The summon owners found since the last call - for re-crediting the hits a summon
    /// dealt before its owner was known (a meter started mid-fight, its first seconds).</summary>
    public IReadOnlyList<(int Summon, int Owner)> DrainResolvedOwners()
    {
        lock (_gate)
        {
            var drained = _resolvedOwners.ToList();
            _resolvedOwners.Clear();
            return drained;
        }
    }

    /// <summary>Records who summoned an entity, or (null) that it is nobody's summon - entity ids
    /// are reused, so a later spawn under the same id clears an earlier owner.</summary>
    /// <param name="handOver">True when what was recorded under this id so far is the summon's and goes to the owner (see <see cref="DrainResolvedOwners"/>); false when the id was
    /// something else before, a monster whose blows are its own.</param>
    public void SetSummonOwner(int entityId, int? ownerId, bool handOver = true)
    {
        lock (_gate)
        {
            if (ownerId is int owner)
            {
                if (handOver && (!_summonOwners.TryGetValue(entityId, out int known) || known != owner) && _resolvedOwners.Count < 4096)
                {
                    _resolvedOwners.Add((entityId, owner));
                }

                _summonOwners[entityId] = owner;
            }
            else
            {
                _summonOwners.Remove(entityId);
            }
        }
    }

    /// <summary>The player who summoned this entity, or null when it is not a known summon.</summary>
    public int? SummonOwnerOf(int entityId)
    {
        lock (_gate)
        {
            return _summonOwners.TryGetValue(entityId, out int owner) ? owner : null;
        }
    }

    /// <summary>Every monster recognised as a boss so far: entity id and NPC id.</summary>
    public IReadOnlyList<(int EntityId, int NpcId)> KnownBosses()
    {
        lock (_gate)
        {
            return _bossNpcs.Select(kv => (kv.Key, kv.Value)).ToList();
        }
    }

    /// <summary>The boss NPC id of an entity, or null when it is no known boss.</summary>
    public int? BossNpcIdOf(int entityId)
    {
        lock (_gate)
        {
            return _bossNpcs.TryGetValue(entityId, out int npcId) ? npcId : null;
        }
    }

    // Players whose first sight was in the 10 against 10 arena: the game evens everybody out there (combat power, skill levels), so nothing a client read
    // of them is real. Only name, server and legion may go online for them.
    private readonly HashSet<string> _metInEqualizedArena = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _lastMet = new(StringComparer.Ordinal);
    private static readonly TimeSpan EqualizedArenaLeadTime = TimeSpan.FromSeconds(15);

    /// <summary>A player's "appeared" frame came at that time. In the arena the player is marked; seen anywhere else he is unmarked again.</summary>
    public void NoteMet(string name, DateTime at)
    {
        lock (_gate)
        {
            if (_lastMet.Count > 20_000)
            {
                _lastMet.Clear(); // nothing is ever that many: a table that lost its way
            }

            _lastMet[name] = at;
            if (Aion2Zones.IsArena(_zoneId))
            {
                _metInArena.Add(name);
                _arenaUploaded.Remove(name); // met again in a new fight: sent again after it
            }

            if (Aion2Zones.IsEqualizedArena(_zoneId))
            {
                _metInEqualizedArena.Add(name);
            }
            else
            {
                _metInEqualizedArena.Remove(name);
            }
        }
    }

    /// <summary>The player entered the arena: the players announced just before the zone frame (the game sends the teams ahead of it) belong to it.</summary>
    public void NoteEqualizedArenaEntered(DateTime at)
    {
        lock (_gate)
        {
            _equalizedArenaEnteredAt = at;
            _arenaBlue.Clear();
            _arenaRed.Clear();
            foreach ((string name, DateTime met) in _lastMet)
            {
                if (at - met >= TimeSpan.Zero && at - met <= EqualizedArenaLeadTime)
                {
                    _metInEqualizedArena.Add(name);
                }
            }
        }
    }

    private DateTime? _equalizedArenaEnteredAt;
    private readonly HashSet<string> _arenaBlue = new(StringComparer.Ordinal);
    private readonly HashSet<string> _arenaRed = new(StringComparer.Ordinal);

    /// <summary>The two teams of the 10 against 10 fight just entered, as the game's start frame names them (see <see cref="Aion2ArenaTeams"/>).</summary>
    public void NoteArenaTeams(IEnumerable<string> blue, IEnumerable<string> red)
    {
        lock (_gate)
        {
            _arenaBlue.Clear();
            _arenaRed.Clear();
            _arenaBlue.UnionWith(blue);
            _arenaRed.UnionWith(red);
        }
    }

    /// <summary>"Blue" or "Red" for a player of the current 10 against 10 fight, null while the game has not named the teams or the name is in neither.</summary>
    public string? ArenaTeamOf(string name)
    {
        lock (_gate)
        {
            return _arenaBlue.Contains(name) ? "Blue" : _arenaRed.Contains(name) ? "Red" : null;
        }
    }

    /// <summary>The ids of the players announced for the 10 against 10 arena the local player entered last (the teams come ahead of the zone frame),
    /// those whose name the directory has an id for.</summary>
    public IReadOnlyList<int> EqualizedArenaPlayerIds()
    {
        lock (_gate)
        {
            if (_equalizedArenaEnteredAt is not DateTime entered)
            {
                return Array.Empty<int>();
            }

            return _metInEqualizedArena
                .Where(name => _lastMet.TryGetValue(name, out DateTime met) && met >= entered - EqualizedArenaLeadTime)
                .Concat(_arenaBlue).Concat(_arenaRed)
                .Select(name => _idOfName.TryGetValue(name, out int id) ? id : 0)
                .Where(id => id != 0)
                .Distinct()
                .ToList();
        }
    }

    // Players met in an arena (any of them): they go online once, when the fight is over.
    private readonly HashSet<string> _metInArena = new(StringComparer.Ordinal);
    private readonly HashSet<string> _arenaUploaded = new(StringComparer.Ordinal);

    /// <summary>The player entered an arena: the players announced just before the zone frame belong to it.</summary>
    public void NoteArenaEntered(DateTime at)
    {
        lock (_gate)
        {
            foreach ((string name, DateTime met) in _lastMet)
            {
                if (at - met >= TimeSpan.Zero && at - met <= EqualizedArenaLeadTime)
                {
                    _metInArena.Add(name);
                }
            }
        }
    }

    /// <summary>The names of the players met in an arena that were not uploaded yet.</summary>
    public IReadOnlySet<string> ArenaNamesToUpload()
    {
        lock (_gate)
        {
            return _metInArena.Where(n => !_arenaUploaded.Contains(n)).ToHashSet(StringComparer.Ordinal);
        }
    }

    public void MarkArenaUploaded(IEnumerable<string> names)
    {
        lock (_gate)
        {
            foreach (string name in names)
            {
                _arenaUploaded.Add(name);
            }
        }
    }

    public bool MetInEqualizedArena(string name)
    {
        lock (_gate)
        {
            return _metInEqualizedArena.Contains(name);
        }
    }

    public void SetSeenProfile(int id, Aion2SeenProfile profile)
    {
        lock (_gate)
        {
            _seen[id] = profile;
        }
    }

    /// <summary>The faction of a player: that of his server, else the faction byte of his "player appeared" frame; null otherwise.
    /// The low bits of the class code are NOT a faction (Elyos characters carry 1 and 2 there) and are not used.</summary>
    public string? FactionOf(int id)
    {
        // The server the player named (every player is announced with his server id): Elyos servers are 1xxx, Asmodian ones 2xxx -
        // the faction of a player is the faction of his server (Elyos and Asmodians never share a server, only the worlds are matched).
        if (ServerIdOf(id) is int server && server / 1000 is 1 or 2)
        {
            return server / 1000 == 1 ? "Elyos" : "Asmodian";
        }

        lock (_gate)
        {
            if (_factionById.TryGetValue(id, out int announced))
            {
                return announced == 1 ? "Elyos" : "Asmodian";
            }
        }

        return null;
    }

    /// <summary>The faction of a player known by name only (a character window has no combat id): through the server he was
    /// named with, else through the combat id the game announced him under.</summary>
    public string? FactionOfName(string name)
    {
        int? id;
        lock (_gate)
        {
            if (_serverOfName.TryGetValue(name, out int server) && server / 1000 is 1 or 2)
            {
                return server / 1000 == 1 ? "Elyos" : "Asmodian";
            }

            id = _names.FirstOrDefault(kv => string.Equals(kv.Value, name, StringComparison.Ordinal)).Key is int found && found != 0 ? found : null;
        }

        return id is int known ? FactionOf(known) : null;
    }

    private readonly Dictionary<int, int> _factionById = new();

    /// <summary>The faction byte of the "player appeared" frame: 1 Elyos, 2 Asmodian.</summary>
    public void NoteFaction(int id, int faction)
    {
        lock (_gate)
        {
            _factionById[id] = faction;
        }
    }

    private readonly Dictionary<string, int> _idOfName = new(StringComparer.Ordinal);
    // name -> server -> permanent character id. A name listed on two servers belongs to two players (a matched world holds both).
    private readonly Dictionary<string, Dictionary<int, int>> _characterOfName = new(StringComparer.Ordinal);

    /// <summary>The permanent character id of a player, as the frames that list players carry it (see OpcodeFamily.PlayerList). It never changes with the
    /// combat id, so it tells two players of one name apart (two servers of a matched world) and confirms that two combat ids are one player.</summary>
    public void NoteCharacterId(string name, int serverId, int characterId)
    {
        if (serverId is < 1000 or > 9999 || characterId <= 0 || name.Length < 2)
        {
            return;
        }

        lock (_gate)
        {
            if (!_characterOfName.TryGetValue(name, out var servers))
            {
                _characterOfName[name] = servers = new Dictionary<int, int>();
            }

            servers[serverId] = characterId;
            if (!_serverOfName.ContainsKey(name))
            {
                _serverOfName[name] = serverId;
            }
        }
    }

    // name -> character number from the party roster (the lower 48 bits of the id in front of a member's name). A party holds one player of a name, so no server is kept with it.
    private readonly Dictionary<string, int> _rosterNumberOfName = new(StringComparer.Ordinal);

    /// <summary>The character number of a party member as the roster prints it in front of his name (see Aion2FrameDecoder.DecodeRoster).</summary>
    public void NoteRosterCharacterNumber(string name, int number)
    {
        if (number <= 0 || name.Length < 2)
        {
            return;
        }

        lock (_gate)
        {
            if (_rosterNumberOfName.Count > 5000)
            {
                _rosterNumberOfName.Clear();
            }

            _rosterNumberOfName[name] = number;
        }
    }

    /// <summary>The permanent character id of the player of this name on this server, when a player list named him, else the character number the party roster gave for the name (0 = not known).</summary>
    public int CharacterIdOf(string name, int serverId)
    {
        lock (_gate)
        {
            if (_characterOfName.TryGetValue(name, out var servers) && servers.TryGetValue(serverId, out int characterId))
            {
                return characterId;
            }

            return _rosterNumberOfName.TryGetValue(name, out int number) ? number : 0;
        }
    }

    /// <summary>A player is one name (unique per server): when the game announces him under another combat id - a map change gives everybody new ones,
    /// and so does coming back into view - the old id is the same player and <see cref="IdentityMoved"/> says so. Called for every frame that
    /// names a combat id; <paramref name="serverId"/> is 0 where the frame does not carry it (the nickname frame). Not the same player when
    /// the servers differ, when the name is listed for two servers (two permanent character ids) and the frame does not say which, or when the two ids play other classes (a namesake of another server).</summary>
    public void NoteIdentity(int id, string name, int serverId)
    {
        if (name.Length < 2)
        {
            return;
        }

        int? moved = null;
        lock (_gate)
        {
            bool challenger = IsChallenger(id);
            Dictionary<string, int> idOfName = challenger ? _challengerIds : _idOfName;
            if (serverId is >= 1000 and <= 9999 && !_serverOfName.ContainsKey(name))
            {
                _serverOfName[name] = serverId;
            }

            if (idOfName.TryGetValue(name, out int previous) && previous != id && !AreNamesakes(previous, id, name, serverId))
            {
                moved = previous;
                IdentityMovesSeen++;
            }

            idOfName[name] = id;
        }

        if (moved is int old)
        {
            IdentityMoved?.Invoke(old, id);
        }
    }

    // Called under _gate: two ids that carry the same name but cannot be one player.
    private bool AreNamesakes(int previous, int id, string name, int serverId)
    {
        if (serverId is >= 1000 and <= 9999 && _serverOfName.TryGetValue(name, out int known) && known != serverId
            && !(_otherServerIds.TryGetValue(name, out var aliases) && aliases.Contains(serverId)))
        {
            return true;
        }

        // A frame without a server (the nickname frame): a name the player lists know on two servers is two players, and which one this is stays open.
        if (serverId == 0 && _characterOfName.TryGetValue(name, out var servers) && servers.Count > 1)
        {
            return true;
        }

        string? before = ClassOf(previous), now = ClassOf(id);
        return before is not null && now is not null && before != now;
    }

    public int IdentityMovesSeen { get; private set; }

    /// <summary>A player known under one combat id was announced under another (same name, same server).</summary>
    public event Action<int, int>? IdentityMoved;

    private readonly Dictionary<string, int> _serverOfName = new(StringComparer.Ordinal);

    // Players whose server came from the party roster's second id (see NoteHomeServerOfName), and the other ids the game printed in front of their name.
    private readonly HashSet<string> _homeServerKnown = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<int>> _otherServerIds = new(StringComparer.Ordinal);

    /// <summary>
    /// A player's server id as the game announced it next to his name (appearance and party frames). For a player whose home server is known from the party roster
    /// (<see cref="NoteHomeServerOfName"/>) the id is only remembered as one the game prints for him, it does not replace the home server.
    /// </summary>
    public void NoteServerOfName(string name, int serverId)
    {
        if (serverId is >= 1000 and <= 9999)
        {
            lock (_gate)
            {
                if (_announcedInView.Contains(name))
                {
                    NoteListServerOfViewedName(name, serverId);
                    return;
                }

                if (_homeServerKnown.Contains(name))
                {
                    if (_serverOfName.TryGetValue(name, out int home) && home != serverId)
                    {
                        NoteOtherServerId(name, serverId);
                    }

                    return;
                }

                _serverOfName[name] = serverId;
            }
        }
    }

    /// <summary>
    /// The server id the party roster prints after a member's name: the character's server as NC lists it. The id in front of the name is the same for most players but
    /// differs for some (SaintlyOrder 2306 in front, 2303 behind; NC: Triniel 2303), and NC agreed with the one behind the name for every such player checked (2026-10-17).
    /// It wins over every other source from then on; the id in front stays known as an alias so the player's frames are not taken for a namesake.
    /// </summary>
    public void NoteHomeServerOfName(string name, int serverId)
    {
        if (serverId is < 1000 or > 9999)
        {
            return;
        }

        lock (_gate)
        {
            if (_announcedInView.Contains(name))
            {
                NoteListServerOfViewedName(name, serverId);
                return;
            }

            if (_serverOfName.TryGetValue(name, out int previous) && previous != serverId)
            {
                NoteOtherServerId(name, previous);
            }

            _serverOfName[name] = serverId;
            _homeServerKnown.Add(name);
        }
    }

    // Names whose server a "player appeared" frame announced for a player in view. The lists (a friend or legion entry, a character window, the party roster) name
    // other players of the same name as well - hundreds of names of both sides and of every server in one frame - so a list entry never replaces the server of a player
    // in view; it is only remembered as an id the game prints for that name. Without this a namesake of the other side or another server was filed as the
    // server of a player of a world boss crowd (valid ids of other characters, 0.3-2 % of a crowd, the same ones for the whole session).
    private readonly HashSet<string> _announcedInView = new(StringComparer.Ordinal);

    /// <summary>The server id a "player appeared" frame names next to a player in view: his own frame, so it beats everything a list said about that name.</summary>
    public void NoteServerOfNameInView(string name, int serverId)
    {
        if (serverId is < 1000 or > 9999)
        {
            return;
        }

        lock (_gate)
        {
            if (_serverOfName.TryGetValue(name, out int before) && before != serverId)
            {
                NoteOtherServerId(name, before);
            }

            _serverOfName[name] = serverId;
            _announcedInView.Add(name);
            _homeServerKnown.Remove(name);
        }
    }

    // Called under _gate.
    private void NoteListServerOfViewedName(string name, int serverId)
    {
        if (_serverOfName.TryGetValue(name, out int shown) && shown != serverId)
        {
            NoteOtherServerId(name, serverId);
        }
    }

    // Called under _gate.
    private void NoteOtherServerId(string name, int serverId)
    {
        if (!_otherServerIds.TryGetValue(name, out var others))
        {
            _otherServerIds[name] = others = new HashSet<int>();
        }

        others.Add(serverId);
    }

    /// <summary>The server id the game announced next to a name (a player known only by his name, e.g. one whose character window was opened); null when none was seen.</summary>
    public int? ServerIdOfName(string name)
    {
        lock (_gate)
        {
            return _serverOfName.TryGetValue(name, out int server) ? server : null;
        }
    }

    /// <summary>The server of a player: the own one from the character record, another one's from the frames that named him.</summary>
    public int? ServerIdOf(int id)
    {
        lock (_gate)
        {
            if (IsLocalPlayer(id) && _character is { ServerId: > 0 } own)
            {
                return own.ServerId;
            }

            return !_challengers.ContainsKey(id) && _names.TryGetValue(id, out string? name) && _serverOfName.TryGetValue(name, out int server) ? server : null;
        }
    }

    /// <summary>Who is who right now. <paramref name="ownToo"/> false leaves out who the own character is: by the time it is read another one may be logged in.</summary>
    public Aion2DirectorySnapshot Snapshot(bool ownToo = true)
    {
        lock (_gate)
        {
            string? own = ownToo ? null : _names.GetValueOrDefault(LocalPlayerId) ?? _character?.Name ?? _configuredLocalName;
            return new Aion2DirectorySnapshot(
                _names.Where(kv => kv.Value != own).ToDictionary(),
                _classVotes.Where(kv => kv.Value.Count > 0).ToDictionary(kv => kv.Key, kv => kv.Value.MaxBy(v => v.Value).Key),
                new Dictionary<int, string>(_guilds),
                new Dictionary<int, int>(_bossNpcs),
                ownToo ? _explicitLocalId : -1,
                new Dictionary<string, int>(_serverOfName),
                _partyPower.ToDictionary(kv => kv.Key, kv => kv.Value.Value),
                new Dictionary<int, int>(_summonOwners),
                new Dictionary<int, int>(_npcIds),
                _ids.Where(kv => kv.Key != own).ToDictionary(),
                _challengers.Count > 0 ? new Dictionary<int, int>(_challengers) : null,
                _challengerNumbers.Count > 0 ? new Dictionary<string, int>(_challengerNumbers) : null,
                Aion2Zones.IsOutland(_zoneId));
        }
    }

    /// <summary>Takes over a snapshot from before a restart. Anything the live stream already knows wins;
    /// restored classes count as strong evidence (they were voted on for the whole session).</summary>
    public void RestoreFrom(Aion2DirectorySnapshot snapshot)
    {
        lock (_gate)
        {
            HashSet<string> live = _ids.Keys.ToHashSet();
            foreach ((int id, string name) in snapshot.Names)
            {
                // A player who was given another number on the way (a map change) stands there with every one of them: the name leads to the current one.
                if (!live.Contains(name) && _names.TryAdd(id, name) && (snapshot.Ids is not { } current || current.GetValueOrDefault(name, id) == id))
                {
                    _ids[name] = id;
                    _idOfName.TryAdd(name, id); // so that the next change of his number is noticed as well
                }
            }

            foreach ((int id, string className) in snapshot.Classes)
            {
                if (!_classVotes.ContainsKey(id))
                {
                    _classVotes[id] = new Dictionary<string, int> { [className] = 50 };
                }
            }

            foreach ((int id, string guild) in snapshot.Guilds)
            {
                // Only for the player the snapshot knew under that id; an id reused since belongs to somebody else.
                if (snapshot.Names.TryGetValue(id, out string? savedName) && _names.GetValueOrDefault(id) == savedName)
                {
                    _guilds.TryAdd(id, guild);
                }
            }

            foreach ((int entityId, int npcId) in snapshot.BossNpcs)
            {
                _bossNpcs.TryAdd(entityId, npcId);
            }

            foreach ((string name, int server) in snapshot.Servers ?? new())
            {
                _serverOfName.TryAdd(name, server);
            }

            foreach ((string name, int power) in snapshot.PartyPowers ?? new())
            {
                _partyPower.TryAdd(name, new PartyPower { Value = power });
            }

            foreach ((int summon, int owner) in snapshot.SummonOwners ?? new())
            {
                _summonOwners.TryAdd(summon, owner);
            }

            foreach ((int entityId, int npcId) in snapshot.Npcs ?? new())
            {
                _npcIds.TryAdd(entityId, npcId);
                _spawned.Add(entityId);
            }

            if (_explicitLocalId < 0 && snapshot.LocalPlayerId >= 0)
            {
                _explicitLocalId = snapshot.LocalPlayerId;
            }

            foreach ((int id, int number) in snapshot.Challengers ?? new())
            {
                _challengers.TryAdd(id, number);
                _lastChallenger = Math.Max(_lastChallenger, number);
            }

            foreach ((string name, int number) in snapshot.ChallengerNumbers ?? new())
            {
                _challengerNumbers.TryAdd(name, number);
            }

            if (_zoneId == 0 && snapshot.InOutland)
            {
                _zoneId = Aion2Zones.Outland; // the game does not say it again before the next change of the map
            }
        }
    }

    /// <summary>The ids of every player whose equipment has been seen so far.</summary>
    public IReadOnlyList<int> SeenProfileIds()
    {
        lock (_gate)
        {
            return _seen.Keys.ToList();
        }
    }

    public Aion2SeenProfile? SeenProfileOf(int id)
    {
        lock (_gate)
        {
            return _seen.GetValueOrDefault(id);
        }
    }

    public void SetGuild(int id, string guild)
    {
        lock (_gate)
        {
            _guilds[id] = guild;
        }
    }

    /// <summary>The legion of a named player: only when the id is known under that very name, so a legion left over from another player of the same id is never reported.</summary>
    public string? GuildOf(int id, string name)
    {
        lock (_gate)
        {
            return _names.GetValueOrDefault(id) == name ? _guilds.GetValueOrDefault(id) : null;
        }
    }

    private readonly Dictionary<(int Type, int Scope), OwnRank> _ranks = new();

    /// <summary>The own rank in a content, as the game sent it when the ranking window was opened (the last one of each type and scope).</summary>
    public void NoteOwnRank(OwnRank rank)
    {
        lock (_gate)
        {
            _ranks[(rank.Type, rank.Scope)] = rank;
        }
    }

    /// <summary>The own ranks read in this session whose entry names the local character (a frame of another character, sent after a character change, is left out).</summary>
    public IReadOnlyList<OwnRank> OwnRanks()
    {
        lock (_gate)
        {
            string? me = _character?.Name;
            return _ranks.Values.Where(r => me is not null && string.Equals(r.Entry.Name, me, StringComparison.OrdinalIgnoreCase)).OrderBy(r => r.Type).ThenBy(r => r.Scope).ToList();
        }
    }

    private List<LegionMember> _legion = new();

    /// <summary>The own legion's list from the login (frame 0x058a). Its server is the game's own record of each character, so it counts as the home server (see
    /// <see cref="NoteHomeServerOfName"/>), and its character ids are the permanent ones.</summary>
    public void NoteLegionRoster(IReadOnlyList<LegionMember> members)
    {
        foreach (LegionMember m in members)
        {
            NoteHomeServerOfName(m.Name, m.ServerId);
            NoteCharacterId(m.Name, m.ServerId, m.CharacterId);
        }

        lock (_gate)
        {
            _legion = members.ToList();
        }
    }

    /// <summary>The members of the own legion as the last login's list named them (empty before it).</summary>
    public IReadOnlyList<LegionMember> LegionRoster()
    {
        lock (_gate)
        {
            return _legion.ToList();
        }
    }

    private readonly Dictionary<string, string> _accountLegions = new(StringComparer.Ordinal);
    private string? _accountKey;

    /// <summary>The account key of the login's character list (the same on every character of one account); replaced at every login.</summary>
    public void NoteAccountKey(string key)
    {
        lock (_gate)
        {
            _accountKey = key;
        }
    }

    /// <summary>A hash of the account key of the current login (16 hex digits), or null before the character list arrived. The key itself is never sent.</summary>
    public string? AccountKeyHash()
    {
        lock (_gate)
        {
            if (_accountKey is null)
            {
                return null;
            }

            byte[] digest = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes("aiondps-account:" + _accountKey));
            return Convert.ToHexString(digest, 0, 8).ToLowerInvariant();
        }
    }

    /// <summary>A character of the own account with its legion, from the login's character list.</summary>
    public void NoteAccountLegion(string name, string legion)
    {
        lock (_gate)
        {
            _accountLegions[name] = legion;
        }
    }

    private readonly Dictionary<string, AccountCharacter> _accountCharacters = new(StringComparer.Ordinal);

    /// <summary>The characters of the own account from the login's character list (all of them, not only the one that logged in); replaced at every login.</summary>
    public void NoteAccountCharacters(IReadOnlyList<AccountCharacter> characters)
    {
        lock (_gate)
        {
            _accountCharacters.Clear();
            foreach (AccountCharacter character in characters)
            {
                _accountCharacters[character.Name] = character;
            }
        }

        AccountCharactersNoted?.Invoke(characters);
    }

    /// <summary>Raised (on the capturing thread) with every character list of a login; the live meter keeps it between two starts, the replay tools do not.</summary>
    public event Action<IReadOnlyList<AccountCharacter>>? AccountCharactersNoted;

    /// <summary>The characters of the own account as the last character list showed them, in the order of the list.</summary>
    public IReadOnlyList<AccountCharacter> AccountCharacters()
    {
        lock (_gate)
        {
            return _accountCharacters.Values.ToList();
        }
    }

    /// <summary>The legion of a character of the own account (the login's character list), or null.</summary>
    public string? AccountLegionOf(string name)
    {
        lock (_gate)
        {
            return _accountLegions.GetValueOrDefault(name);
        }
    }

    public string? GuildOf(int id)
    {
        lock (_gate)
        {
            return IsChallenger(id) ? null : _guilds.GetValueOrDefault(id);
        }
    }

    /// <summary>Adds a name from the party roster frame. The roster lists the local player too, who
    /// is the one member whose own nickname frame never arrives (everyone else "appears" to you).</summary>
    public void NoteRosterName(string name)
    {
        lock (_gate)
        {
            _roster[name] = _roster.GetValueOrDefault(name) + 1;
        }
    }

    // The members the latest roster frame listed, the local player included.
    private HashSet<string> _party = new(StringComparer.Ordinal);

    /// <summary>Notes a party roster frame: it lists the group as it is now, so it replaces the previous one.
    /// A frame changes only when somebody joins or leaves, and a party breaking up ends with a frame naming the
    /// local player alone. Names used to be kept for 90 s after their last mention, so whoever left within 90 s
    /// of the last frame stayed in the group for good (found in StacysView's fork, 2026-10-17).</summary>
    public void NoteParty(IReadOnlyCollection<string> names, DateTime at)
    {
        lock (_gate)
        {
            _party = new HashSet<string>(names, StringComparer.Ordinal);
            MatchPartyMembersByClass();
        }
    }

    // Party member name -> class, from the roster's class code.
    private readonly Dictionary<string, string> _partyClasses = new(StringComparer.Ordinal);

    // Monsters the local player or a named party member hit, and the unnamed players who hit one too.
    private readonly HashSet<int> _partyTargets = new();
    private readonly HashSet<int> _fightingAlongside = new();

    // Unnamed players fighting alongside the party -> the skills (base ids) they were seen using.
    private readonly Dictionary<int, HashSet<int>> _skillsSeen = new();

    /// <summary>A player uses many skills; a spirit summoned before the meter started (owner
    /// unknown) a few: 16 against 3 on a Krao Cave capture replayed from mid-fight.</summary>
    private const int MinSkillsOfAPlayer = 4;

    /// <summary>True when a name is registered for this id - a player, never a summon.</summary>
    public bool HasName(int id)
    {
        lock (_gate)
        {
            return _names.ContainsKey(id);
        }
    }

    /// <summary>The party's players of a class by id: the members a frame named, and the local
    /// player when it plays that class (its own name may be known only from Settings).</summary>
    public IReadOnlyList<int> PartyPlayerIdsOfClass(string className)
    {
        var ids = PartyMemberIdsOfClass(className).ToList();
        if (InferLocalPlayer() is int local && !ids.Contains(local) && ClassOf(local) == className)
        {
            ids.Add(local);
        }

        return ids;
    }

    /// <summary>Notes a party member's class, as the roster gives it.</summary>
    public void NotePartyClass(string name, string className)
    {
        lock (_gate)
        {
            _partyClasses[name] = className;
        }
    }

    // Party member name -> the combat power the roster gave last (see NotePartyPower).
    private readonly Dictionary<string, PartyPower> _partyPower = new(StringComparer.Ordinal);

    private sealed class PartyPower
    {
        public int Value;
        public DateTime LowSince;
        public bool Low;
    }

    /// <summary>How long a combat power that fell far below the last one has to stay there before it counts. The roster shows a drop to about 74 % for a few seconds
    /// whenever an instance is entered (117,350 and 127,372 between two readings of 158,256, seen in every member of a party); a real change (another
    /// preset) stays.</summary>
    private static readonly TimeSpan PowerDropHold = TimeSpan.FromSeconds(20);

    /// <summary>Notes the combat power the party roster gives for a member. A rise counts at once; a fall of more than 15 % only once it has held for
    /// <see cref="PowerDropHold"/>, so the brief drop on entering an instance never replaces the real value.</summary>
    public void NotePartyPower(string name, int power, DateTime at)
    {
        if (power is < 5_000 or > 4_000_000 || power == 397_228)
        {
            return;
        }

        lock (_gate)
        {
            if (!_partyPower.TryGetValue(name, out PartyPower? known) || known.Value == 0)
            {
                _partyPower[name] = new PartyPower { Value = power };
                return;
            }

            if (power * 100L >= known.Value * 85L)
            {
                known.Value = power;
                known.Low = false;
                return;
            }

            if (!known.Low)
            {
                known.Low = true;
                known.LowSince = at;
            }
            else if (at - known.LowSince >= PowerDropHold)
            {
                known.Value = power;
                known.Low = false;
            }
        }
    }

    /// <summary>The combat power of a player of this name: the party roster's (the current value, also for members seen from afar), else what the
    /// "player appeared" frame said (not the fixed value of the equalised arena). Null when neither was read.</summary>
    public int? CombatPowerOfName(string name, int? objectId = null)
    {
        lock (_gate)
        {
            if (_partyPower.TryGetValue(name, out PartyPower? known) && known.Value > 0)
            {
                return known.Value;
            }

            if (objectId is int id && _seen.TryGetValue(id, out Aion2SeenProfile? seen) && seen.CombatPower is > 0 and not 397_228 && !MetInEqualizedArena(name))
            {
                return seen.CombatPower;
            }
        }

        // The own character (and the others of the own legion) is never "seen" by the game's profile frame: the legion list of the login tells their combat power
        // (as of the login; the same figure the character window uses). The equalised value of an arena (397,228) is no real power.
        foreach (LegionMember member in LegionRoster())
        {
            if (string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return member.CombatPower is > 0 and not 397_228 ? member.CombatPower : null;
            }
        }

        return null;
    }

    /// <summary>Notes a player's hit on a monster, for <see cref="MatchPartyMembersByClass"/>.</summary>
    public void NoteMonsterHit(int playerId, int monsterId, int skillId)
    {
        lock (_gate)
        {
            bool partySide = _names.TryGetValue(playerId, out string? name)
                ? CurrentPartyNames().Contains(name)
                : IsLocalPlayer(playerId) || InferLocalPlayer() == playerId;
            if (partySide)
            {
                if (_partyTargets.Count > 4096)
                {
                    _partyTargets.Clear();
                }

                _partyTargets.Add(monsterId);
            }
            else if (!_names.ContainsKey(playerId) && !_spawned.Contains(playerId) && _partyTargets.Contains(monsterId))
            {
                _fightingAlongside.Add(playerId);
                if (!_skillsSeen.TryGetValue(playerId, out var skills))
                {
                    skills = new HashSet<int>();
                    _skillsSeen[playerId] = skills;
                }

                if (skills.Add(skillId / 10000) && skills.Count == MinSkillsOfAPlayer)
                {
                    MatchPartyMembersByClass();
                }
            }
        }
    }

    /// <summary>
    /// A player's name arrives only when they "appear" (zone entry, teleport): started inside a
    /// dungeon, the meter knows the party from the roster - names and classes, no combat ids - while
    /// the members fight as unnamed ids. When the party has exactly one member of a class still
    /// without an id, and exactly one unnamed player of that class fights the party's monsters, they
    /// are the same character. Summons do not count (an unclaimed Divine Aura or Bittercold Wind
    /// casts its class's skills too). With two such members or two such players nothing is
    /// guessed; the local player is left to its own rules. (Draupnir and Krao Cave captures
    /// replayed from mid-fight, 2026-10-02.)
    /// </summary>
    private void MatchPartyMembersByClass()
    {
        var party = CurrentPartyNames();
        int? local = _explicitLocalId >= 0 ? _explicitLocalId : InferLocalPlayer();
        string? localName = _character?.Name ?? _configuredLocalName;
        var unnamedMembers = party
            .Where(n => !_ids.ContainsKey(n) && n != localName && _partyClasses.ContainsKey(n))
            .GroupBy(n => _partyClasses[n])
            .Where(g => g.Count() == 1)
            .ToList();
        string? ownClass = _character is { } own ? Aion2SkillNames.ClassFromCode(own.ClassCode) : null;
        foreach (var member in unnamedMembers)
        {
            // The player's own object has no name yet either while the meter does not know which object is his: a member of the same class would be
            // matched to it (a Gladiator among Gladiators was called by another one's name for a while). Then the member waits for the nickname frame.
            if (local is null && ownClass is not null && member.Key == ownClass)
            {
                continue;
            }

            // A spirit summoned before the meter started has no known owner and casts its class's
            // skills too, but few different ones (MinSkillsOfAPlayer). Then one candidate, or one
            // clearly ahead (three times the next one's casts), the same rule as InferLocalPlayer.
            var candidates = _fightingAlongside
                .Where(id => !_names.ContainsKey(id) && id != local && !_spawned.Contains(id)
                    && _skillsSeen.TryGetValue(id, out var skills) && skills.Count >= MinSkillsOfAPlayer
                    && _classVotes.TryGetValue(id, out var votes) && votes.MaxBy(v => v.Value).Key == member.Key)
                .Select(id => (Id: id, Casts: _classVotes[id].Values.Sum()))
                .OrderByDescending(c => c.Casts)
                .ToList();
            if (candidates.Count == 1 || (candidates.Count > 1 && candidates[0].Casts >= 3 * candidates[1].Casts))
            {
                Register(candidates[0].Id, member.First());
                _fightingAlongside.Remove(candidates[0].Id);
            }
        }
    }

    /// <summary>Names in the local player's party: those of the latest roster frame. Empty when no roster has
    /// arrived yet.</summary>
    public IReadOnlySet<string> PartyNames
    {
        get
        {
            lock (_gate)
            {
                return CurrentPartyNames();
            }
        }
    }

    /// <summary>How many players the latest roster frame listed (the local player included); 0 when none has arrived.</summary>
    public int PartySize
    {
        get
        {
            lock (_gate)
            {
                return _party.Count;
            }
        }
    }

    private HashSet<string> CurrentPartyNames() => new(_party, StringComparer.Ordinal);

    /// <summary>A name the roster shows that is not a party member - the guild name, which every
    /// member's nickname frame repeats after its own name.</summary>
    public void NoteNonPlayerName(string name)
    {
        lock (_gate)
        {
            _notPlayers.Add(name);
        }
    }

    // Per entity: a decaying count of its detailed-stats frames (see NoteDetailedStats).
    private readonly Dictionary<int, double> _detailedStats = new();

    /// <summary>
    /// The server sends an entity's detailed stats (the 4-byte group of the stats frame) to that
    /// player alone: on four captures (2026-10-02) the local player received 651 to 1,477 of them,
    /// any other entity 0 to 5. Older counts decay, so after a zone change hands the local player a
    /// new id, the new one takes over within a few frames.
    /// </summary>
    public void NoteDetailedStats(int entityId)
    {
        lock (_gate)
        {
            foreach (int id in _detailedStats.Keys.ToList())
            {
                _detailedStats[id] *= 0.95;
            }

            _detailedStats[entityId] = _detailedStats.GetValueOrDefault(entityId) + 1;
        }
    }

    /// <summary>
    /// The local player, worked out from the stream: first the entity receiving the detailed-stats
    /// frames (see <see cref="NoteDetailedStats"/>) - reliable in a crowd; else the object seen
    /// casting class skills that never got a nickname frame. Only claimed when it is unambiguous - one
    /// such object, or one clearly dominant - otherwise null and nobody is called "you".
    /// </summary>
    public int? InferLocalPlayer()
    {
        lock (_gate)
        {
            // Two passes without sorting or allocating: this runs for every row of the list on every refresh, and
            // sorting all known players each time grew with the square of their number. The picks are the ones the
            // sorted lists gave (the first of equals comes first).
            double bestStat = double.NegativeInfinity, secondStat = double.NegativeInfinity;
            int bestStatId = 0;
            foreach (KeyValuePair<int, double> stat in _detailedStats)
            {
                if (stat.Value > bestStat)
                {
                    secondStat = bestStat;
                    bestStat = stat.Value;
                    bestStatId = stat.Key;
                }
                else if (stat.Value > secondStat)
                {
                    secondStat = stat.Value;
                }
            }

            if (_detailedStats.Count > 0 && bestStat >= 5 && (_detailedStats.Count == 1 || bestStat >= 3 * secondStat))
            {
                return bestStatId;
            }

            int unnamed = 0, bestId = 0, bestVotes = int.MinValue, secondVotes = int.MinValue;
            foreach (KeyValuePair<int, Dictionary<string, int>> entry in _classVotes)
            {
                if (_names.ContainsKey(entry.Key))
                {
                    continue;
                }

                int votes = 0;
                foreach (int count in entry.Value.Values)
                {
                    votes += count;
                }

                unnamed++;
                if (votes > bestVotes)
                {
                    secondVotes = bestVotes;
                    bestVotes = votes;
                    bestId = entry.Key;
                }
                else if (votes > secondVotes)
                {
                    secondVotes = votes;
                }
            }

            if (unnamed == 0 || (unnamed > 1 && bestVotes < 3 * secondVotes))
            {
                return null;
            }

            return bestId;
        }
    }

    /// <summary>Diagnostic line for the replay tool.</summary>
    public string Describe()
    {
        lock (_gate)
        {
            return $"named [{string.Join(", ", _names.Values)}] roster [{string.Join(", ", _roster.Select(kv => kv.Key + "x" + kv.Value))}] notPlayers [{string.Join(", ", _notPlayers)}] leftover [{LocalRosterName()}]";
        }
    }

    // The roster name nobody else claimed: the local player's, when exactly one is left over.
    private string? LocalRosterName()
    {
        var left = _roster.Where(kv => !_ids.ContainsKey(kv.Key) && !_notPlayers.Contains(kv.Key))
            .OrderByDescending(kv => kv.Value)
            .ToList();
        if (left.Count == 0 || (left.Count > 1 && left[0].Value < 3 * left[1].Value))
        {
            return null;
        }

        return left[0].Key;
    }

    /// <summary>The registered name; else, for an object seen casting class skills, "Player #id" -
    /// the combat frames carry only ids, and a player's name arrives separately (and sometimes
    /// late), so this keeps players apart until it does. The class is shown by the row's icon and
    /// class column, so it is deliberately not repeated in the name.</summary>
    public string? NameFor(int id)
    {
        string? registered;
        lock (_gate)
        {
            if (IsChallenger(id))
            {
                return ChallengerName(ClassOf(id), _challengers[id]);
            }

            registered = _names.GetValueOrDefault(id);
            if (registered is null && _bossNpcs.TryGetValue(id, out int npcId) && Protocol.Aion2BossCatalog.Find(npcId) is { } boss)
            {
                return boss.Name;
            }

            // The local player is never announced to itself, so its id has no name of its own until
            // the character record (login, zone change) arrives. Until then: the name set in
            // Settings, else the character saved from the last login, else the party roster's
            // leftover name - solo, only the first two exist, and "Player #id" used to stay.
            // Not once the local player is known for certain (a session frame's id) or the name is
            // already registered to another object: the inference then only picked the busiest
            // unnamed caster, a team mate, who used to show up as a second row under one's own name.
            if (registered is null && InferLocalPlayer() == id && !LocalPlayerKnownElsewhere(id))
            {
                // The roster's leftover name is safe here: the local player is not named yet, so its
                // own name is still among the leftovers, and a single leftover is it.
                // A remembered name that is not in the known group cannot be the one being played (a twink of the
                // same account is never in the same instance), so it is never put on a row then.
                registered = OwnNameInParty()
                    ?? (RememberedOwnName() is { } remembered && (_party.Count <= 1 || _party.Contains(remembered))
                        ? remembered
                        : LocalRosterName());
            }

            if (registered is null && Aion2Zones.IsOutland(_zoneId) && LocalPlayerId >= 0 && ClassOf(id) is { } fighter)
            {
                NoteChallenger(id); // seen fighting before he was announced
                return _challengers.TryGetValue(id, out int number) ? ChallengerName(fighter, number) : null;
            }
        }

        return registered ?? (ClassOf(id) is not null ? $"Player #{id}" : null);
    }

    // Called under _gate. The name remembered from an earlier session (Settings or the saved character record).
    private string? RememberedOwnName()
        => _configuredLocalName ?? (_character is { Restored: true } saved && saved.Name.Length > 0 ? saved.Name : null);

    // Called under _gate. The character of the own account (the login's character list) that stands in the current group,
    // when exactly one does: that is the one being played, whatever name was remembered from the last session
    // (a twink of the same account is never in the same group at once).
    private string? OwnNameInParty()
    {
        string? found = null;
        foreach (string name in _party)
        {
            if (_accountLegions.ContainsKey(name))
            {
                if (found is not null)
                {
                    return null;
                }

                found = name;
            }
        }

        return found;
    }

    // Called under _gate. True when something other than `id` is the local player: the explicit id
    // names someone else, or the configured / saved character name already belongs to another object.
    private bool LocalPlayerKnownElsewhere(int id)
    {
        if (_explicitLocalId >= 0)
        {
            return _explicitLocalId != id;
        }

        string? own = OwnNameInParty() ?? _configuredLocalName ?? (_character is { Restored: true } saved ? saved.Name : null);
        return own is not null && _ids.TryGetValue(own, out int owner) && owner != id;
    }

    /// <summary>The class of an object: for a member of the player's party the class the game's own group window gives (the roster's class code, exact), else the class code
    /// of the frame that announced the player, else the one he has most often been seen casting; null when none is known. The skill votes alone put a Chanter among the Rangers when a hit of another player was counted for him.</summary>
    public string? ClassOf(int id)
    {
        lock (_gate)
        {
            if (_names.TryGetValue(id, out string? name) && _partyClasses.TryGetValue(name, out string? rosterClass))
            {
                return rosterClass;
            }

            // a player the game announced ("player appeared" frame) came with his class code, exact too
            if (_seen.TryGetValue(id, out Aion2SeenProfile? seen) && seen.ClassId is int seenClass && Aion2SkillNames.ClassFromCode(seenClass * 4 + 1) is string announced)
            {
                // the skills a player really cast outweigh the announcement when they clearly disagree (the own Gladiator Aahz was announced as a Chanter on 2026-12-16 and
                // cast 2300 Gladiator skills, none of a Chanter): a class with no vote at all against a leader of 30 or more casts
                if (_classVotes.TryGetValue(id, out var cast) && !cast.ContainsKey(announced) && cast.MaxBy(v => v.Value) is { Value: >= 30 } leader)
                {
                    return leader.Key;
                }

                return announced;
            }

            return _classVotes.TryGetValue(id, out var votes) ? votes.MaxBy(v => v.Value).Key : null;
        }
    }

    /// <summary>Remembers which class an object plays, learned from the class prefix of its skills.</summary>
    public void NoteClass(int id, string className)
    {
        if (!HasName(id) && (HitPoints.MaxOf(id) ?? 0) >= BossHitPoints)
        {
            return; // a boss next to a class skill (an effect on it, a barrier absorbing its blow) is no player: as one, its casts and health bar would be hidden
        }

        lock (_gate)
        {
            if (!_classVotes.TryGetValue(id, out var votes))
            {
                votes = new Dictionary<string, int>();
                _classVotes[id] = votes;
            }

            votes[className] = votes.GetValueOrDefault(className) + 1;
        }
    }

    /// <summary>True once the object has been seen using a class skill - i.e. it is a player.</summary>
    public bool IsKnownPlayer(int id)
    {
        lock (_gate)
        {
            return _classVotes.ContainsKey(id);
        }
    }

    public int GetOrAssignId(string name)
    {
        if (_ids.TryGetValue(name, out int id))
        {
            return id;
        }

        id = -(_ids.Count + 2);
        Register(id, name);
        return id;
    }

    public bool IsLocalPlayer(int id) => LocalPlayerId is >= 0 and var local && id == local;

    public void Register(int id, string name)
    {
        lock (_gate)
        {
            // An id that now belongs to another player must not keep the legion of the one before (ids are handed out again).
            if (_names.TryGetValue(id, out string? before) && before != name)
            {
                _guilds.Remove(id);
                // The id now belongs to another player: the old name must not point to it any more.
                if (_ids.TryGetValue(before, out int ofBefore) && ofBefore == id)
                {
                    _ids.Remove(before);
                }
            }

            _names[id] = name;
            _ids[name] = id;
            NoteChallenger(id, name);
        }
    }
}
