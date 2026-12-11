using System.Windows;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Ui;

/// <summary>
/// Runs the pet map and its list: twenty times a second the view glides towards the player's last reported position, once a second the
/// map is recognised (from the pet monsters around), and the chosen pets' spawn points are drawn. Both windows are shown while the game is
/// in front (always when unlocked, so they can be placed); with nothing to show they stay hidden.
/// </summary>
public sealed class PetMapController : IDisposable
{
    private readonly PetMapWindow _map = new();
    private readonly PetListWindow _list = new();
    private readonly Func<Aion2EntityDirectory?> _directory;
    private readonly System.Windows.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private Aion2MapInfo? _current;
    private double _x, _y;
    private bool _haveView;
    private (float X, float Y)? _lastTarget;
    private List<(int PetId, float X, float Y)> _points = new();
    private List<(int PetId, float X, float Y)> _pointsShown = new();
    private string _pointsKey = "";
    private List<(string Kind, float X, float Y)> _gather = new();
    private DateTime _lastDetect = DateTime.MinValue;
    private int _lastZone = -1;
    private int _ticks;
    private MeterSettings _settings = MeterSettings.Load();
    private DateTime _settingsAt = DateTime.UtcNow;
    private string? _faction = Aion2Gather.OwnFaction();
    private HashSet<int> _savedMax = SavedMaxPets();

    public PetMapController(Func<Aion2EntityDirectory?> directory)
    {
        _directory = directory;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    public void ApplyLocked(bool locked)
    {
        _map.ApplyLocked(locked);
        _list.ApplyLocked(_settings.PetListLocked ?? locked);
    }

    /// <summary>The map and the list are two overlays, each with its own switch (the module's switch is the master): shown only when both are on.</summary>
    private readonly List<PetMapWindow> _mapViews = new();
    private readonly List<PetListWindow> _listViews = new();

    /// <summary>Never shown copies of the map and of the list whose content a tool window shows live (see <see cref="MovableOverlay.DetachBody"/>).</summary>
    public (PetMapWindow Map, PetListWindow List) CreateViews()
    {
        var map = new PetMapWindow();
        var list = new PetListWindow();
        _mapViews.Add(map);
        _listViews.Add(list);
        return (map, list);
    }

    /// <summary>One never shown copy of the map, for a widget.</summary>
    public PetMapWindow CreateMapView()
    {
        var map = new PetMapWindow();
        _mapViews.Add(map);
        return map;
    }

    /// <summary>One never shown copy of the list, for a widget.</summary>
    public PetListWindow CreateListView()
    {
        var list = new PetListWindow();
        _listViews.Add(list);
        return list;
    }

    public void RemoveViews(PetMapWindow map, PetListWindow list)
    {
        _mapViews.Remove(map);
        _listViews.Remove(list);
        map.Close();
        list.Close();
    }


    private void RenderList(IReadOnlyList<(Color, string, string, string, bool)> rows)
    {
        _list.Render(rows);
        foreach (var view in _listViews)
        {
            view.Render(rows);
        }
    }

    private bool _hideOverlays;
    private string? _farmKeyFollowed;
    private int _lastZoneForFarm;
    private bool _lastMenu;
    private DateTime? _shopSeenAt;
    private (float X, float Y)? _shopFrom;
    private bool _shopOpen;
    private bool _inShop;
    private bool _listUseless;
    private const double ShopListOpacity = 0.95;

    /// <summary>The Black Cloud shop counts as open from the moment it sends a tab until the player walks away from where they stood (a closed shop sends nothing, so there is no other end to read).</summary>
    private void UpdateShopOpen(Aion2EntityDirectory? directory)
    {
        DateTime? at = directory?.ShopFrameAt;
        if (directory is null || at is null)
        {
            _shopOpen = false;
            _shopSeenAt = null;
            return;
        }

        // The shop needs the mouse cursor: where the game hides it while playing, a cursor that stays hidden for a while with the game in front means
        // the shop was closed (crafting or standing around afterwards no longer keeps the list). Where the cursor is always shown there is no such end.
        bool cursorHidden = MenuWatcher.Mode != ControlMode.Classic && GameWindow.ForegroundIsGame() && !GameWindow.IsCursorVisible();
        if (!cursorHidden)
        {
            _cursorHiddenSince = null;
        }
        else
        {
            _cursorHiddenSince ??= DateTime.UtcNow;
        }

        bool closedByCursor = _cursorHiddenSince is { } hiddenSince && DateTime.UtcNow - hiddenSince >= ShopCursorHiddenClose;
        if (closedByCursor && _shopOpen && at == _shopSeenAt)
        {
            _shopOpen = false;
        }

        // fighting, crafting or using an item after the shop's last tab: the player has left it
        if (_shopOpen && at == _shopSeenAt && (MenuWatcher.LastOwnHitAt.ToUniversalTime() > at.Value.ToUniversalTime() || directory.OwnActivityAt.ToUniversalTime() > at.Value.ToUniversalTime()))
        {
            _shopOpen = false;
        }

        var position = directory.BestPosition;
        bool exact = directory.PositionIsExact;
        if (at != _shopSeenAt)
        {
            _shopSeenAt = at;
            _shopOpen = !closedByCursor;
            _shopFrom = position is { } p ? (p.X, p.Y) : null;
            _shopFromExact = exact;
            return;
        }

        if (position is { } now)
        {
            if (_shopFrom is not { } from || (exact && !_shopFromExact))
            {
                // the place where the shop opened was only a guess from the monsters around (10 m off): the first exact report stands in for it
                _shopFrom = (now.X, now.Y);
                _shopFromExact = exact;
            }
            else
            {
                // An exact report is good to half a metre: 3 m away means the shop is closed. A guess from the monsters around is 10 m off and flips between
                // two estimates while the player stands still, so only a clearly larger step (30 m) counts - it must not close the shop under him.
                // (the exact report is only trusted for 4 s, then the guess takes over, and in a crowded town it swings by far more than 30 m: only a really
                // far step of the guess, 80 m, counts as walking away)
                double limit = exact ? 300 : 8000;
                if (_shopOpen && Math.Sqrt(Math.Pow(now.X - from.X, 2) + Math.Pow(now.Y - from.Y, 2)) > limit)
                {
                    _shopOpen = false;
                }
            }
        }
    }

    private bool _shopFromExact;
    private DateTime? _cursorHiddenSince;
    private static readonly TimeSpan ShopCursorHiddenClose = TimeSpan.FromSeconds(2.5); // longer than the cursor swap after a click (1.5 s)

    private bool InMenu => MenuWatcher.Hidden || _inShop;

    public bool HasViews => _mapViews.Count > 0;

    private void ShowMap(bool visible)
    {
        _map.IgnoreEyeOff = _cubeMapOverride; // the map for a hidden cube comes although its eye is closed
        ShowMapCore(visible);
    }

    private void ShowMapCore(bool visible) => _map.ShowOverlay(visible && !_hideOverlays && !InMenu && (_settings.PetMapShowMap || _cubeMapOverride));

    /// <summary>The Black Cloud shop is open and the player wants its pet list (the setting): the list shows then whatever the module's switches and the list's eye say.</summary>
    private bool _shopForced;

    private void ShowList(bool visible)
    {
        _list.IgnoreEyeOff = _shopForced;
        _list.ShowOverlay(visible && !_hideOverlays && ((_settings.ShowPetMap && _settings.PetMapShowList) || _shopForced));
    }

    /// <summary>Sample rows for the list while it is positioned: a few pets and collectibles of the game, in the settings' size.</summary>
    private static IReadOnlyList<(Color, string, string, string, bool)> SampleRows()
    {
        string language = LocalizationManager.Instance.Language;
        var rows = new List<(Color, string, string, string, bool)>();
        int i = 0;
        foreach (int pet in Aion2Pets.AllPetIds.OrderBy(p => p).Take(3))
        {
            rows.Add((PetMapPalette.Of(i++), Aion2Pets.PetName(pet, language) ?? $"#{pet}", string.Format(LocalizationManager.Instance["PetFarm.Level"], 1) + " · 5/" + Aion2Pets.ProgressNeeded(1), $"{40 + i * 35} m", false));
        }

        foreach (var item in Aion2Gather.Items().Take(3))
        {
            rows.Add((PetMapPalette.OfGather(item.Kind), item.NameIn(language), "", $"~{60 + i++ * 20} m", true));
        }

        return rows;
    }

    public void RaiseToFront()
    {
        _map.RaiseToFront();
        _list.RaiseToFront();
    }

    public void Dispose()
    {
        _timer.Stop();
        _map.Close();
        _list.Close();
    }

    /// <summary>The pseudo pet id under which the live Hidden Cubes travel with the live monsters.</summary>
    private const int CubePet = -1;
    private const int LargeCubePet = -2;

    private (float X, float Y)? _steady;
    private DateTime _steadyAt;

    /// <summary>
    /// The position the map follows. An exact report of the game is taken as it is; the guess from the monsters around is only a pull towards the
    /// estimate - slow (about a second) and at most 15 m/s - so a wrong or flipping guess cannot throw the view across the map. A jump of more than
    /// 300 m (a teleport, a new map) is taken at once.
    /// </summary>
    private (float X, float Y) Steady(Aion2EntityDirectory directory, (float X, float Y, DateTime At) p)
    {
        DateTime now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _steadyAt).TotalSeconds, 0, 1);
        _steadyAt = now;
        bool exact = directory.LocalPosition is { } lp && now - lp.At < TimeSpan.FromSeconds(6) && lp.X == p.X && lp.Y == p.Y;
        if (_steady is not { } cur)
        {
            return (_steady = (p.X, p.Y)).Value;
        }

        double dx = p.X - cur.X, dy = p.Y - cur.Y, dist = Math.Sqrt(dx * dx + dy * dy);
        if (exact || dist > 30000)
        {
            return (_steady = (p.X, p.Y)).Value;
        }

        double step = Math.Min(dist, Math.Min(dist * (1 - Math.Pow(0.94, dt * 20)), 1500 * dt));
        if (dist > 0)
        {
            _steady = ((float)(cur.X + dx / dist * step), (float)(cur.Y + dy / dist * step));
        }

        return _steady.Value;
    }

    private (float X, float Y)? _headingFrom;
    private double _heading;

    /// <summary>
    /// The game sends no facing, so the arrow points the way the player moves: from the point where he last stood to where he is now, once he has gone
    /// far enough (the reported position jitters by a few metres) - 8 m; standing still keeps the last direction.
    /// </summary>
    private void FollowHeading(float x, float y)
    {
        if (_headingFrom is not { } from)
        {
            _headingFrom = (x, y);
            return;
        }

        double dx = x - from.X, dy = y - from.Y;
        if (dx * dx + dy * dy >= 800.0 * 800.0)
        {
            _heading = Math.Atan2(dy, dx) * 180 / Math.PI + 90; // the arrow points up at 0 degrees; the map's y runs down the screen
            _headingFrom = (x, y);
        }
    }

    private DateTime _lastCubeBeep = DateTime.MinValue;
    private int _cubeArrivals = -1;
    private int _largeCubeArrivals = -1;
    private int _cubeDepartures = -1;
    private double _lastCubeInterval = 2.0;
    private DateTime _lastCubeFixAt = DateTime.MinValue;
    private bool _cubeMapOverride;
    private DateTime? _cubesGoneAt;

    /// <summary>How long the map stays after the last cube is gone (gathered, or out of range).</summary>
    private static readonly TimeSpan CubeMapStays = TimeSpan.FromSeconds(10);

    /// <summary>A Hidden Cube came into range and the map was shown for it although it was hidden (<see cref="MeterSettings.ShowMapOnCube"/>): until the switches are applied again.</summary>
    internal bool CubeMapOverride => _cubeMapOverride;

    /// <summary>The settings were applied (a hotkey, a switch, Save): a map shown for a cube goes back to what the settings say; the next cube brings it again.</summary>
    internal void ClearCubeOverride()
    {
        _cubeMapOverride = false;
        _cubesGoneAt = null;
    }

    /// <summary>The map shown for a cube goes away again 10 seconds after the last cube is gone (picked up, or left behind).</summary>
    private void ExpireCubeOverride()
    {
        if (!_cubeMapOverride)
        {
            return;
        }

        if (_directory() is { } live && (live.LiveCubes().Count > 0 || live.LiveLargeCubes().Count > 0))
        {
            _cubesGoneAt = null;
        }
        else if (_cubesGoneAt is null)
        {
            _cubesGoneAt = DateTime.UtcNow;
        }
        else if (DateTime.UtcNow - _cubesGoneAt >= CubeMapStays)
        {
            ClearCubeOverride();
        }
    }

    /// <summary>
    /// A new Hidden Cube in range (the game announces one within some 100 m, measured on our recordings of 5 to 29 October 2026 at 94 and 103 m and by dr89mh/aion2-cube-radar at 97 to 105 m, so its coming alone means "a cube nearby"): the arrival chime at once, before the radar beeps
    /// that wait for the player's own place, and the map comes back when it is hidden. Both are Stacy's ideas (her fork, 17 October 2026). The first reading only takes the count
    /// (no chime for cubes seen at the start).
    /// </summary>
    private void NoteCubeArrivals(MeterSettings settings)
    {
        int arrivals = _directory()?.CubeArrivals ?? -1;
        if (arrivals < 0)
        {
            return;
        }

        int largeArrivals = _directory()?.LargeCubeArrivals ?? -1;
        if (_cubeArrivals >= 0 && arrivals > _cubeArrivals)
        {
            // a Large Hidden Cube (five keys) gets its own sign: the chime twice
            OnCubeArrived(settings, large: _largeCubeArrivals >= 0 && largeArrivals > _largeCubeArrivals);
        }

        _cubeArrivals = arrivals;
        _largeCubeArrivals = largeArrivals;

        // a cube that leaves the range while the player walks away from it: the falling "out of sight" sound (the arrival chime rises), so he hears at once that he goes the wrong way
        int departures = _directory()?.CubeDepartures ?? -1;
        if (_cubeDepartures >= 0 && departures > _cubeDepartures && CubeSoundAllowed(settings))
        {
            NotifySounds.PlayCubeLeft(settings.CubeSoundVolume);
            _lastCubeBeep = DateTime.UtcNow;
        }

        _cubeDepartures = departures;
    }

    /// <summary>The cube sounds are on and, if the switch "only with keys" says so, the character has enough Hidden Cube keys: one, for a Large Hidden Cube five or ten (an unknown count is not enough: no sound).</summary>
    private bool CubeSoundAllowed(MeterSettings settings, bool large = false) =>
        settings.CubeSoundEnabled && CubeKeysEnough(settings, large);

    /// <summary>The switch "only with enough keys" is off, or the character has the keys for the cube (one, for a Large Hidden Cube five or ten). A count that is not known
    /// (no login of the character was read) is not enough: the sounds and the map stay off until the keys are known. It holds back the sounds and the map that opens for a cube.</summary>
    private bool CubeKeysEnough(MeterSettings settings, bool large = false) =>
        !settings.CubeSoundOnlyWithKeys || (Aion2Stock.CubeKeys() ?? 0) >= (large ? _directory()?.LastLargeCubeKeysNeeded ?? 5 : 1);

    /// <summary>A cube has just come into range: the chime (with the cube sound's switch and volume), and the map where the switches say so and the map shows cubes.</summary>
    internal void OnCubeArrived(MeterSettings settings, bool large = false)
    {
        if (CubeSoundAllowed(settings, large))
        {
            NotifySounds.PlayCubeArrival(settings.CubeSoundVolume);
            if (large)
            {
                // the Large Hidden Cube: the same rising chime once more a moment later
                _ = Task.Delay(450).ContinueWith(_ => NotifySounds.PlayCubeArrival(settings.CubeSoundVolume), TaskScheduler.Default);
            }

            _lastCubeBeep = DateTime.UtcNow; // the next radar beep waits its turn after the chime
        }

        if (settings.ShowMapOnCube && CubeKeysEnough(settings, large) && (settings.PetMapGatherItems.Contains("Hidden Cube") || settings.PetMapGatherItems.Contains(Aion2EntityDirectory.LargeCubeKey)))
        {
            _cubeMapOverride = true;
            _cubesGoneAt = null;
        }
    }

    /// <summary>
    /// The Hidden Cube sound works like a parking sensor: while a cube is in range the sound repeats, the faster the closer the player stands to the nearest one
    /// (about every 2.5 s from 100 m away, where the game announces a cube, down to 0.15 s within 3 m; 100 world units are a metre). The scale used to end at 60 m,
    /// so from the announcement at 100 m to 60 m the rhythm did not change at all and the rise only began near the cube. The own position comes only now and then
    /// (skills, hits, the monsters around): in between the last rhythm goes on for up to 8 s, and without any position for longer it stays silent.
    /// </summary>
    private void AnnounceCubes(MeterSettings settings)
    {
        if (!CubeSoundAllowed(settings))
        {
            return;
        }

        var directory = _directory();
        var cubes = directory?.LiveCubesWithHeight(settings.CubeSoundOnlyWithKeys ? Aion2Stock.CubeKeys() : null) ?? Array.Empty<(float X, float Y, float Z)>();
        if (cubes.Count == 0)
        {
            return;
        }

        if (directory!.BestPosition is { } me && DateTime.UtcNow - me.At < TimeSpan.FromSeconds(5))
        {
            // the height counts too: a cube two floors above or below is not "close" (the own height is known from his casts and moves, a minute old at most; without it the flat distance)
            bool heightKnown = directory.PlayerHeight is { } own && DateTime.UtcNow - own.At < TimeSpan.FromSeconds(60);
            float ownZ = heightKnown ? directory.PlayerHeight!.Value.Z : 0;
            double meters = cubes.Min(c =>
            {
                double dz = heightKnown ? c.Z - ownZ : 0;
                return Math.Sqrt((c.X - me.X) * (c.X - me.X) + (c.Y - me.Y) * (c.Y - me.Y) + dz * dz);
            }) / 100.0;
            _lastCubeInterval = Math.Clamp(0.15 + (meters - 3) / 97.0 * 2.35, 0.15, 2.5);
            _lastCubeFixAt = DateTime.UtcNow;
        }
        else if (DateTime.UtcNow - _lastCubeFixAt > TimeSpan.FromSeconds(8))
        {
            return; // no position for too long: the distance is unknown, silence
        }

        if ((DateTime.UtcNow - _lastCubeBeep).TotalSeconds >= _lastCubeInterval)
        {
            _lastCubeBeep = DateTime.UtcNow;
            NotifySounds.Play(settings.CubeSound, settings.CubeSoundVolume);
        }
    }

    private void Tick()
    {
        if ((DateTime.UtcNow - _settingsAt).TotalSeconds >= 1)
        {
            _settings = MeterSettings.Load(); // the settings file is read once a second, not every tick
            _faction = Aion2Gather.OwnFaction();
            _savedMax = SavedMaxPets();
            _settingsAt = DateTime.UtcNow;
        }

        var settings = _settings;
        NoteCubeArrivals(settings);
        ExpireCubeOverride();
        AnnounceCubes(settings);
        bool mapLocked = settings.PetFarmLocked, listLocked = settings.PetListLocked ?? settings.PetFarmLocked;
        bool locked = mapLocked && listLocked;
        _map.ApplyLockedIfChanged(mapLocked);
        _list.ApplyLockedIfChanged(listLocked);
        bool inGame = GameWindow.ForegroundClientArea(ignoreMenu: true) is not null;
        var directory = _directory();
        // the pets the Black Cloud shop offers: shown as a list while the shop is open, whichever pets are chosen for the map and even with the module off
        var states = directory?.LocalPetStates ?? Array.Empty<Aion2PetState>();
        UpdateShopOpen(directory);
        var offeredRows = settings.ShowShopPets ? ShopRows(directory, states) : Array.Empty<(Color, string, string, string, bool)>();
        _inShop = _shopOpen && offeredRows.Count > 0;
        _shopForced = _inShop;
        _hideOverlays = (!inGame && locked) || !(settings.ShowPetMap || _cubeMapOverride || _shopForced); // with the module's switch off only the tool window's views are fed (a cube that came into range shows the map all the same)
        // the map is detected (and the farm map follows it) even where nothing of the pet map is shown: with the module off the farm map overlay still goes with the zone
        bool inInstance = directory is not null && Aion2Zones.IsInstance(directory.ZoneId);

        // Which map? (once a second; the previous one stays when no pet monster is in sight)
        if (directory is not null && (DateTime.UtcNow - _lastDetect).TotalSeconds >= 1)
        {
            _lastDetect = DateTime.UtcNow;
            // the zone frame names the map (and the airship above it) outright; the monsters only vote where it does not
            var found = Aion2Maps.OfZone(directory.ZoneId) ?? (inInstance ? null : Aion2Maps.Detect(directory.RecentMobPositions()));
            // a zone that is none of the known maps (teleported to another place): the map of the place left must not stay, even where no pet monster is in sight to vote
            if (found is null && directory.ZoneId != _lastZone && _current is not null)
            {
                _current = null;
                _haveView = false;
                _pointsKey = "";
            }

            _lastZone = directory.ZoneId;
            if (found is not null && found.Key != _farmKeyFollowed)
            {
                // the farm map overlay / widget follows the map the player enters (whatever else set the pet map's own map before)
                _farmKeyFollowed = found.Key;
                if (settings.FarmMapAutoSwitch)
                {
                    FarmMapView.ShowKey(found.Key);
                }
            }
            else if (found is null && directory.ZoneId != _lastZoneForFarm)
            {
                _farmKeyFollowed = null; // a place with no map: coming back to the earlier map switches again
            }

            _lastZoneForFarm = directory.ZoneId;

            if (found is null && inInstance && _current is not null)
            {
                // an instance without a map of its own: the overworld one must not stay behind it
                _current = null;
                _haveView = false;
                _pointsKey = "";
            }
            else if (found is not null && found != _current)
            {
                _current = found;

                _haveView = false;
                _pointsKey = "";
            }
        }

        if (_hideOverlays)
        {
            Hide();
            if (_mapViews.Count == 0)
            {
                return; // nothing to show anywhere; with a tool window open the views go on
            }
        }

        // The chosen pets (those at the top level need no farming)
        // before the game's pet list has arrived (the meter started after the login) the levels saved at the last login stand in
        var maxPets = states.Count > 0 ? states.Where(s => s.Level >= Aion2Pets.TopLevel).Select(s => s.PetId).ToHashSet() : _savedMax;
        var chosen = settings.PetMapPets.Where(id => !maxPets.Contains(id)).ToHashSet();
        // only what the player's own faction can use (an earlier pick of the other side's plants no longer counts)
        var gatherKinds = Aion2Gather.Items().Where(i => settings.PetMapGatherItems.Contains(i.Key) && i.IsFor(_faction)).Select(i => i.Key).ToHashSet();
        // the offers stay in memory for half an hour, but the list shows them only while the shop is open (not after the player left it)
        var shopRows = _inShop ? offeredRows : Array.Empty<(Color, string, string, string, bool)>();
        // over the shop the list sits on the game's own window text: it gets a nearly opaque background for as long as the shop is open
        double? floor = InMenu && shopRows.Count > 0 ? ShopListOpacity : null;
        if (_list.OpacityFloor != floor)
        {
            _list.OpacityFloor = floor;
            _list.ApplyStoredOpacity();
        }

        if (chosen.Count == 0 && gatherKinds.Count == 0)
        {
            if (shopRows.Count == 0)
            {
                ShowEmpty(mapLocked, listLocked);
                return;
            }

            // only the pets of the open shop to show: the list without a map
            RenderList(shopRows.Take(_list.RowCapacity).ToList());
            ShowList(true);
            ShowMap(!mapLocked);
            return;
        }

        // Where is the player? Unknown (game closed, nothing received yet, teleported): the last known place stays on the map, marked with a "?"
        var position = directory?.BestPosition;
        bool known = directory is not null && position is not null && _current is not null && !PositionIsStale(directory, position.Value);
        float tx, ty;
        if (known)
        {
            (tx, ty) = Steady(directory!, position!.Value);
            RememberPosition(tx, ty);
            FollowHeading(tx, ty);
        }
        else
        {
            if (_current is null && !inInstance && settings.PetMapLastMap is { } lastMap)
            {
                _current = Aion2Maps.All.FirstOrDefault(m => m.Key == lastMap);
                _pointsKey = "";
            }

            if (_lastKnown is null && settings.PetMapLastX is { } lx && settings.PetMapLastY is { } ly)
            {
                _lastKnown = ((float)lx, (float)ly);
            }

            (tx, ty) = _lastKnown ?? (0f, 0f);
            if (_lastKnown is null)
            {
                _current = null;
            }
        }

        string key = (_current?.Key ?? "-") + "|" + string.Join(",", chosen.OrderBy(i => i)) + "|" + string.Join(",", gatherKinds.OrderBy(k => k));
        if (key != _pointsKey)
        {
            _pointsKey = key;
            _points = _current is null ? new() : Aion2Maps.PointsOf(_current, chosen).ToList();
            _gatherStatic = _current is null ? new() : Aion2Gather.NamedPointsOf(_current, gatherKinds).ToList();
        }

        ShowLiveGather(gatherKinds, known, tx, ty);

        // Glide to the reported position
        if (!_haveView || !known || Math.Abs(_x - tx) + Math.Abs(_y - ty) > 8000)
        {
            _x = tx;
            _y = ty;
            _haveView = true;
        }
        else
        {
            _x += (tx - _x) * 0.22;
            _y += (ty - _y) * 0.22;
        }

        // without a known map the list names everything chosen (no distances); with one, only what stands on it
        var live = known
            ? directory!.LiveMobs().SelectMany(m => Aion2Pets.PetsOfNpc(m.NpcId).Where(chosen.Contains).Select(pet => (pet, m.X, m.Y))).ToList()
            : new List<(int PetId, float X, float Y)>();
        // a chosen pet whose monster the game announces next to the player is listed even when the map files hold no spawn point for it
        // (the Schleuderer of the Horn Den: the dungeon sets it by script)
        var petsHere = _current is null
            ? chosen.OrderBy(i => i).ToList()
            : _points.Select(p => p.PetId).Concat(live.Select(l => l.Item1)).Distinct().OrderBy(i => i).ToList();
        var colors = petsHere.Select((id, i) => (id, i)).ToDictionary(t => t.id, t => PetMapPalette.Of(t.i));
        // within the range the game announces monsters in, a spawn point without a monster is empty (killed, not respawned, or never there): only the announced monsters count there
        _pointsShown = known ? _points.Where(p => (p.X - tx) * (double)(p.X - tx) + (p.Y - ty) * (double)(p.Y - ty) >= MobRange * MobRange).ToList() : _points;
        // the Hidden Cubes in range (the game announces them only when the player is near): large gold dots like the live monsters, when the map shows cubes
        List<(float X, float Y, float Dz)> cubeHeights = new();
        bool smallCubes = gatherKinds.Contains("Hidden Cube"), largeCubes = gatherKinds.Contains(Aion2EntityDirectory.LargeCubeKey);
        if ((smallCubes || largeCubes) && known)
        {
            if (smallCubes)
            {
                live.AddRange(directory!.LiveCubes().Select(c => (CubePet, c.X, c.Y)));
                colors[CubePet] = PetMapPalette.OfGather("Cube");
            }

            if (largeCubes)
            {
                // the Large Hidden Cubes: a purple cube mark of their own
                live.AddRange(directory!.LiveLargeCubes().Select(c => (LargeCubePet, c.X, c.Y)));
                colors[LargeCubePet] = Color.FromRgb(0xB5, 0x65, 0xFF);
            }

            // how much higher (+) or lower (-) each cube is than the player, in world units; only while his height is known
            if (directory!.PlayerHeight is { } own && DateTime.UtcNow - own.At < TimeSpan.FromSeconds(60))
            {
                cubeHeights = directory.LiveCubesWithHeight().Select(c => (c.X, c.Y, c.Z - own.Z)).ToList();
            }
        }

        bool estimated = known && directory is not null && !directory.PositionIsExact;
        _map.MeEstimated = estimated;
        _map.MeHeading = _heading;
        _map.ShowRoads = settings.PetMapRoads;
        _map.CubeHeights = cubeHeights;
        if (_current is not null)
        {
            // the militia guards, on the open maps of the other side only (they are friendly at home)
            var guards = settings.ShowGuards && known && Aion2Guards.IsHostileMap(_current.Table, _faction) ? directory!.LiveGuards() : null;
            _map.Render(_current, _x, _y, Math.Clamp(settings.PetMapRadius, 50, 500), Math.Clamp(settings.PetMapOpacity, 0.0, 1.0), _pointsShown, live, colors, _gather, known, settings.ShowPetArrows, settings.ShowGatherArrows, guards);
            foreach (var view in _mapViews)
            {
                view.MeEstimated = estimated;
                view.MeHeading = _heading;
                view.ShowRoads = settings.PetMapRoads;
                view.CubeHeights = cubeHeights;
                view.Render(_current, _x, _y, Math.Clamp(settings.PetMapRadius, 50, 500), Math.Clamp(settings.PetMapOpacity, 0.0, 1.0), _pointsShown, live, colors, _gather, known, settings.ShowPetArrows, settings.ShowGatherArrows, guards);
            }
            // a map with no pet, collectible or cube to place (the lower Abyss once everything chosen is found) has nothing to say: it steps aside
            ShowMap(_pointsShown.Count > 0 || live.Count > 0 || _gather.Count > 0 || !mapLocked); // unlocked: stays so it can be placed
        }
        else
        {
            ShowMap(!mapLocked);
        }

        bool menuNow = InMenu;
        if (++_ticks % 10 == 0 || _lastTarget != (tx, ty) || _lastKnownFlag != known || _lastMenu != menuNow)
        {
            _lastMenu = menuNow;
            _lastTarget = (tx, ty);
            _lastKnownFlag = known;
            // a game menu is open: the list stays only for the shop's pets (no chosen pets, no collectibles), the map steps aside
            var rows = InMenu ? shopRows : shopRows.Concat(Rows(petsHere, colors, tx, ty, states, live, known, gatherKinds)).ToList();
            RenderList(rows.Take(_list.RowCapacity).ToList()); // only what fits in the frame (plus a reserve)
            // with nothing chosen to list, or in an instance with no pet or collectible to place (no distance in any row) and no shop prices the list has nothing to say: it stays hidden
            _listUseless = !InMenu && (rows.Count == 0 || (inInstance && rows.All(r => string.IsNullOrEmpty(r.Item4))));
        }

        ShowList((!InMenu || shopRows.Count > 0) && !_listUseless);
    }

    /// <summary>
    /// The pets the Black Cloud shop offers on the tabs the player has opened, with what he has of them: the ones he lacks first, then by level (the ones he has stay in the list, up to the top level).
    /// The right column names the tab and the price. Without the game's pet list (the meter started after the login) the pets saved at the last login stand in.
    /// </summary>
    private static IReadOnlyList<(Color, string, string, string, bool)> ShopRows(Aion2EntityDirectory? directory, IReadOnlyList<Aion2PetState> states) =>
        directory?.ShopPets is { Count: > 0 } offers ? ShopRowsOf(offers, states) : Array.Empty<(Color, string, string, string, bool)>();

    public static IReadOnlyList<(Color, string, string, string, bool)> ShopRowsOf(IReadOnlyList<Aion2ShopPet> offers, IReadOnlyList<Aion2PetState> states)
    {
        var loc = LocalizationManager.Instance;
        var owned = states.Count > 0
            ? states.ToDictionary(p => p.PetId)
            : (Aion2CharacterStore.Load(Aion2CharacterStore.DefaultPath)?.Pets ?? new()).ToDictionary(p => p.Id, p => new Aion2PetState(p.Id, p.Level, p.Progress));
        var rows = new List<(int Rank, int Level, (Color, string, string, string, bool) Row)>();
        foreach (var offer in offers)
        {
            owned.TryGetValue(offer.PetId, out var state);
            string status;
            Color color;
            if (state is null)
            {
                status = loc["PetShop.Missing"];
                color = Color.FromRgb(0xFF, 0x5A, 0x4F);
            }
            else if (state.Level >= Aion2Pets.TopLevel)
            {
                status = string.Format(loc["PetFarm.Max"], state.Level);
                color = Color.FromRgb(0x4C, 0xC8, 0x78);
            }
            else
            {
                status = string.Format(loc["PetFarm.Level"], state.Level) + $" · {state.Progress}/{Aion2Pets.ProgressNeeded(state.Level)}";
                color = Color.FromRgb(0x9D, 0xB3, 0xC2);
            }

            string tab = loc[offer.Tab == 0 ? "PetShop.TabSpecial" : "PetShop.TabPet"];
            rows.Add((state is null ? 0 : 1, state?.Level ?? 0, (color, Aion2Pets.PetName(offer.PetId, loc.Language) ?? $"#{offer.PetId}", status, $"{tab} · {offer.Price:N0}", true)));
        }

        return rows.OrderBy(r => r.Rank).ThenBy(r => r.Level).Select(r => r.Row).ToList();
    }

    private static HashSet<int> SavedMaxPets() =>
        (Aion2CharacterStore.Load(Aion2CharacterStore.DefaultPath)?.Pets ?? new()).Where(p => p.Level >= Aion2Pets.TopLevel).Select(p => p.Id).ToHashSet();

    private (float X, float Y)? _lastKnown;
    private bool _lastKnownFlag;
    private List<(Aion2GatherItem Item, float X, float Y)> _gatherNamed = new();
    private List<(Aion2GatherItem Item, float X, float Y)> _gatherStatic = new();

    /// <summary>How close to the player a fixed place must be for the game's announcements to be complete: nothing announced there means nothing there (gathered, not grown yet).</summary>
    private const double AnnounceRange = 4000;

    /// <summary>How far around the player the game announces every monster (about 65 m, a margin kept for the position guess): a spawn point inside it without an announced monster is empty.</summary>
    private const double MobRange = 5500;

    /// <summary>
    /// What the map shows of the collectibles: the fixed places of the map files, except those in the player's range where the game announces nothing
    /// (gathered or not there yet; for the Hidden Cubes: the candidate places far away, only the real cube near), plus what the game announces - which also covers the places the map files do not hold (Od, the Hidden Cubes).
    /// </summary>
    private void ShowLiveGather(ISet<string> keys, bool known, float px, float py)
    {
        var live = known && _current is not null ? (_directory()?.LiveEnv().Where(e => keys.Contains(e.Key)).ToList()) : null;
        var items = Aion2Gather.Items().Where(i => keys.Contains(i.Key)).ToDictionary(i => i.Key);
        var shown = new List<(Aion2GatherItem Item, float X, float Y)>();
        foreach (var point in _gatherStatic)
        {
            bool inRange = known && Math.Abs(point.X - px) < AnnounceRange && Math.Abs(point.Y - py) < AnnounceRange
                && (point.X - px) * (double)(point.X - px) + (point.Y - py) * (double)(point.Y - py) < AnnounceRange * AnnounceRange;
            if (inRange && live is not null && !live.Any(e => e.Key == point.Item.Key && Math.Abs(e.X - point.X) < 300 && Math.Abs(e.Y - point.Y) < 300))
            {
                continue;
            }

            shown.Add(point);
        }

        foreach (var e in live ?? new())
        {
            if (items.TryGetValue(e.Key, out var item) && !shown.Any(s => s.Item.Key == e.Key && Math.Abs(s.X - e.X) < 300 && Math.Abs(s.Y - e.Y) < 300))
            {
                shown.Add((item, e.X, e.Y));
            }
        }

        _gatherNamed = shown;
        _gather = shown.Select(g => (g.Item.Kind + "|" + g.Item.Key, g.X, g.Y)).ToList(); // the kind, then the item whose icon the map draws
    }
    private DateTime _savedAt = DateTime.MinValue;

    /// <summary>Keeps the last known place (in memory at once, in the settings file every few seconds) for the times the position is not known.</summary>
    private void RememberPosition(float x, float y)
    {
        _lastKnown = (x, y);
        if (_current is null || _current.Instance || (DateTime.UtcNow - _savedAt).TotalSeconds < 10)
        {
            return;
        }

        _savedAt = DateTime.UtcNow;
        var onDisk = MeterSettings.Load();
        if (onDisk.PetMapLastMap == _current.Key && onDisk.PetMapLastX is { } ox && onDisk.PetMapLastY is { } oy && Math.Abs(ox - x) + Math.Abs(oy - y) < 500)
        {
            return;
        }

        onDisk.PetMapLastMap = _current.Key;
        onDisk.PetMapLastX = x;
        onDisk.PetMapLastY = y;
        onDisk.Save();
    }

    /// <summary>The reported position is old when the monsters announced around the player stand far from it (he was teleported, e.g. into a city).</summary>
    private static bool PositionIsStale(Aion2EntityDirectory directory, (float X, float Y, DateTime At) position)
    {
        var mobs = directory.RecentMobPositions();
        if (mobs.Count < 5 || DateTime.UtcNow - position.At < TimeSpan.FromSeconds(30))
        {
            return false;
        }

        var distances = mobs.Select(m => Math.Sqrt((m.X - position.X) * (double)(m.X - position.X) + (m.Y - position.Y) * (double)(m.Y - position.Y))).OrderBy(d => d).ToList();
        return distances[distances.Count / 2] > 60000; // more than 600 m
    }

    private IReadOnlyList<(Color, string, string, string, bool)> Rows(List<int> pets, Dictionary<int, Color> colors, float x, float y, IReadOnlyList<Aion2PetState> states,
        List<(int PetId, float X, float Y)> live, bool known, ISet<string> gatherKeys)
    {
        var loc = LocalizationManager.Instance;
        string language = loc.Language;
        double Dist(float px, float py) => Math.Sqrt((px - x) * (double)(px - x) + (py - y) * (double)(py - y));
        var gatherRows = new List<(double Nearest, (Color, string, string, string, bool) Row)>();
        var petRows = new List<(double Nearest, (Color, string, string, string, bool) Row)>();

        // collectibles: the chosen ones that stand on this map (all of them while the map is unknown)
        var items = Aion2Gather.Items().Where(i => gatherKeys.Contains(i.Key)).ToList();
        foreach (var item in items)
        {
            var mine = _gatherNamed.Where(g => g.Item.Key == item.Key).ToList();
            if (mine.Count == 0 && _current is not null)
            {
                continue;
            }

            double nearest = known && mine.Count > 0 ? mine.Min(g => Dist(g.X, g.Y)) : double.NaN;
            gatherRows.Add((nearest, (PetMapPalette.OfGather(item.Kind), item.NameIn(language), "", known && !double.IsNaN(nearest) ? $"~{nearest / 100:0} m" : "", true)));
        }

        // nearest point per pet in one pass over all points (not one pass per pet: the lists hold thousands of spawn points)
        var nearestPoint = new Dictionary<int, double>();
        var nearestLiveOf = new Dictionary<int, double>();
        if (known)
        {
            foreach (var (id, px, py) in _pointsShown)
            {
                double d = Dist(px, py);
                if (!nearestPoint.TryGetValue(id, out double best) || d < best)
                {
                    nearestPoint[id] = d;
                }
            }
        }

        foreach (var (id, px, py) in live)
        {
            double d = Dist(px, py);
            if (!nearestLiveOf.TryGetValue(id, out double best) || d < best)
            {
                nearestLiveOf[id] = d;
            }
        }

        foreach (int pet in pets)
        {
            double nearest = known ? nearestPoint.GetValueOrDefault(pet, double.NaN) : double.NaN;
            // a monster the game has announced around the player beats the general spawn points: its distance counts, the others show "~"
            double nearestLive = nearestLiveOf.GetValueOrDefault(pet, double.NaN);
            bool isLive = !double.IsNaN(nearestLive);
            if (isLive)
            {
                nearest = nearestLive;
            }
            string level;
            if (states.Count == 0)
            {
                level = "";
            }
            else if (states.FirstOrDefault(s => s.PetId == pet) is { } state)
            {
                level = string.Format(loc["PetFarm.Level"], state.Level) + $" · {state.Progress}/{Aion2Pets.ProgressNeeded(state.Level)}";
            }
            else
            {
                level = loc["PetFarm.New"];
            }

            petRows.Add((nearest, (colors.GetValueOrDefault(pet, Colors.White), Aion2Pets.PetName(pet, language) ?? $"#{pet}", level, double.IsNaN(nearest) ? "" : $"{(isLive ? "" : "~")}{nearest / 100:0} m", false)));
        }

        if (!known)
        {
            // position unknown: the collectibles on top, the pets below, no distances
            return gatherRows.Concat(petRows).Select(r => r.Row).ToList();
        }

        // nearest first; entries without a place on this map (unknown distance) last
        return gatherRows.Concat(petRows).OrderBy(r => double.IsNaN(r.Nearest) ? double.MaxValue : r.Nearest).Select(r => r.Row).ToList();
    }

    private void ShowEmpty(bool mapLocked, bool listLocked)
    {
        if (mapLocked && listLocked)
        {
            if (_listViews.Count > 0)
            {
                foreach (var view in _listViews)
                {
                    view.Render(Array.Empty<(Color, string, string, string, bool)>()); // nothing chosen, not positioned: nothing to list
                }
            }

            Hide();
            return;
        }

        // positioned: the frames (the list with sample rows), to grab and place; a locked one stays hidden
        RenderList(SampleRows());
        ShowList(!listLocked && !InMenu);
        ShowMap(!mapLocked);
    }

    private void Hide()
    {
        ShowMap(false);
        ShowList(false);
    }
}
