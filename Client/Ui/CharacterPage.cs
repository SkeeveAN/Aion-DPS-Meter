using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Data;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>
/// The profile of a character. On top stands who it is and, on five tiles, how far it is: gear, skills, Daevanion, species knowledge and arcana. A tile is the door to its page; the overview under
/// them shows where the values come from. The data is what the game sent at login and zone changes (<see cref="Aion2EntityDirectory"/>), the saved copy of another character or what aiondps.com holds
/// for one. This file has the characters, the data, the head and the small parts; the overview is in CharacterPage.Overview.cs, the skills page in CharacterPage.Skills.cs, the other pages in
/// CharacterPage.Details.cs.
/// </summary>
public sealed partial class CharacterPage : Grid
{
    // Rarity colours as the website paints them (the grade letters of the game's UI atlas).
    internal static readonly Dictionary<int, Color> GradeColors = new()
    {
        [1] = Color.FromRgb(0xAA, 0xB2, 0xBD), [2] = Color.FromRgb(0x4C, 0xC4, 0x6A), [3] = Color.FromRgb(0x3A, 0x9B, 0xE8),
        [4] = Color.FromRgb(0xF0, 0xB0, 0x30), [5] = Color.FromRgb(0xF0, 0x7A, 0x20), [6] = Color.FromRgb(0xD9, 0x4F, 0x4F),
        [7] = Color.FromRgb(0x2F, 0xD0, 0xC0),
    };

    private const string Overview = "character";
    private const double Edge = 16, CardGap = 12;
    private const int ArcanaPlaces = 6, TopSpeciesLevel = 10;

    /// <summary>How much room the page has.</summary>
    private enum Room { Small, Medium, Wide }

    private sealed record GearRow(Aion2EquippedItem Item, Aion2ItemInfo? Info);

    /// <summary>A character as the page shows it, whether the game sent it, its file on this computer holds it or the server answered. What nobody told is empty.</summary>
    private sealed record Shown(string Name, string ClassName)
    {
        public int ServerId { get; init; }
        public int Level { get; init; }
        public string? Faction { get; init; }
        public string? Legion { get; init; }
        public int CombatPower { get; init; }
        public int ItemLevel { get; init; }

        /// <summary>From when the data is.</summary>
        public string Stand { get; init; } = "";

        /// <summary>The data came from aiondps.com: what is missing or still on its way there, and its page there.</summary>
        public bool Remote { get; init; }
        public string? Status { get; init; }
        public string? Slug { get; init; }

        public IReadOnlyList<GearRow> Gear { get; init; } = Array.Empty<GearRow>();
        public IReadOnlyList<GearRow> Arcana { get; init; } = Array.Empty<GearRow>();
        public GearCalcPage.Sheet? Guide { get; init; }
        public GearPlan? Plan => Guide?.Plan;
        public IReadOnlyDictionary<int, int>? Attributes { get; init; }
        public IReadOnlyDictionary<int, int>? Stats { get; init; }
        public IReadOnlyList<Aion2SkillEntry> Skills { get; init; } = Array.Empty<Aion2SkillEntry>();
        public IReadOnlyList<Aion2PresetInfo> Presets { get; init; } = Array.Empty<Aion2PresetInfo>();
        public Aion2ActionBars? Bars { get; init; }
        public IReadOnlyDictionary<int, IReadOnlyList<Aion2MacroStep>>? Macros { get; init; }
        public IReadOnlyList<Aion2DaevanionBoard> Boards { get; init; } = Array.Empty<Aion2DaevanionBoard>();
        public int BoardPoints { get; init; }
        public IReadOnlyList<Aion2SpeciesKnowledge> Species { get; init; } = Array.Empty<Aion2SpeciesKnowledge>();
        public IReadOnlyList<Aion2Pet> Pets { get; init; } = Array.Empty<Aion2Pet>();
        public IReadOnlyList<Aion2TitleSlot> Titles { get; init; } = Array.Empty<Aion2TitleSlot>();
        public int WingId { get; init; }
        public int WingSkinId { get; init; }
        public int PetId { get; init; }
        public int PetLevel { get; init; }
        public int PetCount { get; init; }
        public IReadOnlyDictionary<string, int> Owned { get; init; } = new Dictionary<string, int>();

        /// <summary>The skill levels the boards, the arcana and the gear add, by skill.</summary>
        public IReadOnlyDictionary<int, int> FromBoards { get; init; } = new Dictionary<int, int>();
        public IReadOnlyDictionary<int, int> FromArcana { get; init; } = new Dictionary<int, int>();
        public IReadOnlyDictionary<int, int> FromGear { get; init; } = new Dictionary<int, int>();
    }

    private readonly Aion2EntityDirectory _live;
    private readonly Action<string, string?>? _openGearCalc;
    private readonly SharedTimer _refresh = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly WrapPanel _names = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 14, 0) };
    private readonly TextBlock _title = Text("", "Brush.Text", 20, true), _stand = Text("", "Brush.TextSubtle", 13);
    private readonly Border _head = new(), _page = new();
    private readonly QuietScroll _scroll;
    private volatile bool _changed;
    private double _width = 1432;
    private string _tab = Overview;

    /// <summary>The character chosen instead of the one in the game.</summary>
    private string? _viewing;
    private (Aion2SavedCharacter File, Aion2EntityDirectory Directory)? _restored;
    private string? _remoteKey;
    private Upload.RemoteLookup? _remote;
    private bool _pictureMode;
    private Upload.RemoteCharacter? _pictureRemote;
    private string? _pointed;
    private readonly HashSet<string> _portraitAsked = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BitmapImage> _portraits = new(StringComparer.Ordinal);

    /// <param name="openGearCalc">Opens the gear calculator with a character and one of its pieces (null: the plan).</param>
    public CharacterPage(Aion2EntityDirectory directory, Action<string, string?>? openGearCalc = null)
    {
        _live = directory;
        _openGearCalc = openGearCalc;
        Margin = new Thickness(Edge, 12, Edge, 8);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        Grid top = Columns(0, -1, 0);
        top.MinHeight = 34;
        Put(top, _title, 0);
        Put(top, _names, 1);
        Put(top, _stand, 2);
        Children.Add(top);

        SetRow(_head, 1);
        Children.Add(_head);

        _scroll = new QuietScroll(_page, Edge) { Margin = new Thickness(0, CardGap, -Edge, 0) };
        _scroll.SizeChanged += (_, e) =>
        {
            _page.MinHeight = Math.Floor(e.NewSize.Height);
            Room before = RoomNow;
            _width = e.NewSize.Width - Edge;
            if (before != RoomNow)
            {
                Render();
            }
        };
        SetRow(_scroll, 2);
        Children.Add(_scroll);

        // the game sends records of the character many times a minute: drawn again at most every two seconds, and only while somebody looks
        _refresh.Tick += (_, _) =>
        {
            if (_changed && IsVisible && !TooltipOpen())
            {
                Render();
            }
        };
        _refresh.Start();
        _live.CharacterChanged += OnCharacterChanged;
        LocalizationManager.Instance.PropertyChanged += OnLanguage;
        Render();
    }

    /// <summary>Whether a tooltip is open under the pointer: drawing the page again would close it while it is being read.</summary>
    private static bool TooltipOpen()
    {
        DependencyObject? at = Mouse.DirectlyOver as DependencyObject;
        while (at is not null && !ToolTipService.GetIsOpen(at))
        {
            at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at);
        }

        return at is not null;
    }

    private Room RoomNow => _width >= 1390 ? Room.Wide : _width >= 1220 ? Room.Medium : Room.Small;

    public void Stop()
    {
        _refresh.Stop();
        _live.CharacterChanged -= OnCharacterChanged;
        LocalizationManager.Instance.PropertyChanged -= OnLanguage;
    }

    private void OnCharacterChanged(Aion2CharacterInfo info) => _changed = true;

    private void OnLanguage(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(Render);

    /// <summary>Opens a page: character (the overview), stats, equipment, skills, board, species, arcana.</summary>
    public void ShowTab(string id)
    {
        _tab = id;
        Render();
        _scroll.ScrollToTop();
    }

    /// <summary>For the picture mode: shows another character of the account with the data given as the server's answer, without asking the server.</summary>
    public void ShowOtherForPicture(string name, Upload.RemoteCharacter? remote)
    {
        _pictureMode = true;
        _pictureRemote = remote;
        Choose(name);
    }

    /// <summary>For the pictures: a character, page and preset, the pointer on a value of the ring ("str"), and what no saved file has (the portrait, the combat power).</summary>
    internal void ChooseForRender(string? name, string? tab, string? preset, string? point, string? portrait, string? power)
    {
        if (name is { Length: > 0 })
        {
            Choose(name);
        }

        _preset = int.TryParse(preset, out int index) ? index : 0;
        ShowTab(tab is { Length: > 0 } ? tab : _tab);
        _pointed = point;
        if (Read() is { } v)
        {
            if (portrait is { Length: > 0 })
            {
                _portraits[v.ServerId + "/" + v.Name] = Picture(portrait);
            }

            if (int.TryParse(power, out int value))
            {
                _live.NoteLegionRoster(new[] { new LegionMember(0, v.ServerId, 0, v.Name, v.Level, 0, 0, 0, v.ItemLevel, value) });
            }
        }

        Render();
    }

    private static string Loc(string key) => LocalizationManager.Instance[key];

    private static string Say(string key, params object[] parts) => string.Format(CultureInfo.CurrentCulture, Loc(key), parts);

    /// <summary>A text that has a form of its own for one: "Profile.Swap" and "Profile.SwapOne".</summary>
    private static string Count(string key, int count) => count == 1 ? Loc(key + "One") : Say(key, Whole(count));

    private static string UiLanguage => LocalizationManager.Instance.Language;

    private static string Whole(double value) => value.ToString("N0", CultureInfo.CurrentCulture);

    private static string OneDigit(double value) => value.ToString("0.#", CultureInfo.CurrentCulture) + " %";

    // ---------------------------------------------------------------- the characters

    private void Choose(string name)
    {
        _viewing = name;
        _preset = 0;
        _remoteKey = null; // a character asked again: the server may have its data by now
        Render();
        _scroll.ScrollToTop();
    }

    /// <summary>The characters of the logged-in character's account that the character list of the login named (all of them, also those the tool never saw log in).</summary>
    private List<string> AccountNames()
    {
        string? account = _live.AccountKeyHash();
        return Aion2Tickets.Snapshot().Where(c => c.ClassCode > 0 && (account is null || c.Account == account)).Select(c => c.Name).ToList();
    }

    /// <summary>All characters to choose from, the one in the game first.</summary>
    private IEnumerable<string> Names() =>
        (_live.LocalCharacter is { } me ? new[] { me.Name } : Array.Empty<string>()).Concat(AccountNames()).Concat(Aion2CharacterStore.Saved().Select(c => c.Name)).Distinct();

    private Shown? Read()
    {
        Aion2CharacterInfo? me = _live.LocalCharacter;
        string? wanted = _viewing == me?.Name ? null : _viewing;
        if (wanted is null && me is not null)
        {
            return FromDirectory(_live, me);
        }

        IReadOnlyList<Aion2SavedCharacter> saved = Aion2CharacterStore.Saved();
        wanted ??= saved.FirstOrDefault()?.Name ?? AccountNames().FirstOrDefault();
        if (saved.FirstOrDefault(c => c.Name == wanted) is { } file)
        {
            if (!ReferenceEquals(_restored?.File, file))
            {
                var directory = new Aion2EntityDirectory();
                directory.RestoreFrom(file);
                _restored = (file, directory);
            }

            if (_restored!.Value.Directory is { LocalCharacter: { } kept } restored)
            {
                return FromDirectory(restored, kept);
            }
        }

        return Aion2Tickets.Snapshot().FirstOrDefault(c => c.Name == wanted) is { } listed ? FromServer(listed) : null;
    }

    private Shown FromDirectory(Aion2EntityDirectory d, Aion2CharacterInfo c)
    {
        TicketCharacter? listed = Aion2Tickets.Snapshot().FirstOrDefault(t => t.Name == c.Name);
        IReadOnlyList<Aion2DaevanionBoard> boards = d.LocalDaevanion;
        IReadOnlyList<Aion2PetState> pets = d.LocalPetStates;
        int pet = d.LocalActivePet ?? 0;
        StartPortraitLoad(c.Name, c.ServerId);
        return WithGear(new Shown(c.Name, d.ClassOf(c.CombatId) ?? Aion2SkillNames.ClassFromCode(c.ClassCode) ?? "?")
        {
            ServerId = c.ServerId, Level = c.Level, Legion = d.GuildOf(c.CombatId) ?? listed?.Legion,
            // the faction the game's server names; the class code's last part (1, 2 Elyos, 3, 4 Asmodian) only where there is none
            Faction = d.FactionOf(c.CombatId) ?? Aion2SkillNames.FactionOfCode(c.ClassCode),
            CombatPower = _live.CombatPowerOfName(c.Name) ?? 0, ItemLevel = listed?.ItemLevel ?? 0, Stand = StandOf(d, c),
            Attributes = d.LocalAttributes, Stats = d.LocalStats, Skills = Trained(d.LocalSkills), Presets = d.LocalPresets, Bars = d.LocalActionBars, Macros = d.LocalMacros,
            Boards = boards, BoardPoints = boards.Sum(b => Aion2DaevanionCatalog.Summarize(b.BoardId, b.NodeIds).ActivePoints),
            FromBoards = Sum(boards.SelectMany(b => Aion2DaevanionCatalog.Summarize(b.BoardId, b.NodeIds).SkillBonuses.Select(x => (x.Key, x.Value)))),
            Species = d.LocalSpecies, Pets = d.LocalPets, Titles = d.LocalTitles, WingId = d.LocalWing?.WingId ?? 0, WingSkinId = d.LocalWing?.SkinId ?? 0,
            PetId = pet, PetLevel = pets.FirstOrDefault(p => p.PetId == pet)?.Level ?? 0, PetCount = pets.Count, Owned = d.OwnedCounts(),
        }, d.LocalEquipment, c.ClassCode);
    }

    private static string StandOf(Aion2EntityDirectory d, Aion2CharacterInfo c)
    {
        DateTime at = !c.Restored && d.LocalListsAt is { } lists && lists > c.ReceivedAt ? lists : c.ReceivedAt;
        return at.Date != DateTime.Today ? Say("Profile.Stand.Date", at.ToString("g", CultureInfo.CurrentCulture)) : Say(c.Restored ? "Profile.Stand.Today" : "Profile.Stand.Live", at.ToString("t", CultureInfo.CurrentCulture));
    }

    /// <summary>Another character of the account: the basics from the character list of the login, the rest as the server holds it. Fetched only with the profile upload on - the character is only on
    /// the server then, and it is the one place the tool asks about it.</summary>
    private Shown FromServer(TicketCharacter listed)
    {
        Upload.RemoteCharacter? remote = null;
        string? status = null;
        if (_pictureMode)
        {
            remote = _pictureRemote;
            status = remote is null ? Loc("Character.OtherNotFound") : null;
        }
        else if (AppCore.Headless)
        {
            status = Loc("Character.OtherNeedUpload");
        }
        else
        {
            StartPortraitLoad(listed.Name, listed.ServerId);
            string key = FingerprintOf(listed.ServerId) + "/" + listed.Name;
            if (_remoteKey != key)
            {
                _remoteKey = key;
                _remote = null;
                _ = LoadRemoteAsync(listed.Name, listed.ServerId, key);
            }

            remote = _remote?.Character;
            status = _remote?.Status switch
            {
                Upload.RemoteLookupStatus.Found => null,
                Upload.RemoteLookupStatus.NotFound => Loc("Character.OtherNotFound"),
                Upload.RemoteLookupStatus.Unreachable => Loc("Character.OtherOffline"),
                _ => Loc("Character.OtherLoading"),
            };
        }

        var basics = new Shown(listed.Name, Aion2SkillNames.ClassFromCode(listed.ClassCode) ?? "?")
        {
            Remote = true, Status = status, ServerId = listed.ServerId, Level = listed.Level > 0 ? listed.Level : remote?.Level ?? 0, Legion = listed.Legion ?? remote?.Guild,
            Faction = (listed.ServerId / 1000) switch { 1 => "Elyos", 2 => "Asmodian", _ => remote?.Faction }, ItemLevel = listed.ItemLevel,
            Stand = Say("Profile.Stand.Server", remote?.UpdatedAt is { Length: > 0 } at ? Say("Character.OtherUpdated", ServerTime(at)) : ""),
        };
        return remote is null ? basics : WithGear(basics with
        {
            Slug = remote.Slug, CombatPower = remote.CombatPower, Attributes = remote.Attributes, Skills = Trained(remote.Skills ?? Array.Empty<Aion2SkillEntry>()), BoardPoints = remote.DaevanionPoints,
            Species = remote.Species ?? Array.Empty<Aion2SpeciesKnowledge>(), Pets = remote.Pets ?? Array.Empty<Aion2Pet>(), Titles = remote.Titles,
            WingId = remote.WingId, WingSkinId = remote.WingSkinId, PetId = remote.ActivePetId, PetLevel = remote.ActivePetLevel,
        }, remote.Gear, listed.ClassCode);
    }

    /// <summary>A time of the server (UTC) in the player's own.</summary>
    internal static string ServerTime(string at) => DateTime.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTime time) ? time.ToString("g", CultureInfo.CurrentCulture) : at;

    private async Task LoadRemoteAsync(string name, int serverId, string key)
    {
        Upload.RemoteLookup result = await Upload.RemoteCharacterClient.GetAsync(name, FingerprintOf(serverId));
        await Dispatcher.BeginInvoke(() =>
        {
            if (_remoteKey == key)
            {
                _remote = result;
                Render();
            }
        });
    }

    /// <summary>The skills a player trains (ids like 11000000 are the class's weapon-equip entry, others belong to a skill's follow-up hits).</summary>
    private static List<Aion2SkillEntry> Trained(IReadOnlyList<Aion2SkillEntry> skills) => skills.Where(s => s.SkillId % 10_000 == 0 && s.SkillId % 1_000_000 != 0).ToList();

    private static Shown WithGear(Shown v, IReadOnlyList<Aion2EquippedItem> worn, int classCode)
    {
        List<GearRow> rows = worn.Select(e => new GearRow(e, Aion2ItemCatalog.Find(e.ItemId))).OrderBy(r => r.Item.SlotIndex).ToList();
        List<GearRow> gear = rows.Where(r => r.Info?.Slot != "Arcana").ToList(), arcana = rows.Where(r => r.Info?.Slot == "Arcana").ToList();
        return v with
        {
            Gear = gear, Arcana = arcana, Guide = gear.Count > 0 && GearCalcData.Load() is { } data ? GearCalcPage.SheetFor(data, v.Name, classCode, v.ClassName, v.Level, worn) : null,
            FromGear = Sum(gear.SelectMany(r => r.Item.SkillBonuses ?? Array.Empty<Aion2SkillBonus>()).Select(b => (b.SkillId, b.Level))),
            FromArcana = Sum(arcana.SelectMany(r => r.Item.Arcana?.SkillBonuses ?? Array.Empty<Aion2SkillBonus>()).Select(b => (b.SkillId, b.Level))),
        };
    }

    private static Dictionary<int, int> Sum(IEnumerable<(int Skill, int Level)> bonuses) => bonuses.GroupBy(b => b.Skill).ToDictionary(g => g.Key, g => g.Sum(b => b.Level));

    private static string FingerprintOf(int serverId) =>
        "aion2:" + System.Text.RegularExpressions.Regex.Replace(Aion2Servers.NameOf(serverId).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    /// <summary>Fetches the portrait once per character and session (what the website holds for the character can always be read; the restricted mode excepted), never in the headless picture modes. Errors leave the page without it.</summary>
    private void StartPortraitLoad(string name, int serverId)
    {
        string key = serverId + "/" + name;
        if (AppCore.Headless || PrivacyConsent.Restricted || serverId <= 0 || string.IsNullOrEmpty(name) || _portraits.ContainsKey(key) || _portraitAsked.Contains(key) || !MeterSettings.Load().AutoUploadProfile)
        {
            return;
        }

        _portraitAsked.Add(key);
        string fingerprint = FingerprintOf(serverId);
        _ = Task.Run(async () =>
        {
            if (await Upload.PortraitClient.GetAsync(name, fingerprint) is not { } file)
            {
                return;
            }

            try
            {
                BitmapImage image = Picture(file);
                await Dispatcher.BeginInvoke(() =>
                {
                    _portraits[key] = image;
                    Render();
                });
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or TaskCanceledException)
            {
                // no portrait
            }
        });
    }

    private static BitmapImage Picture(string file)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(file, UriKind.Absolute);
        image.EndInit();
        image.Freeze();
        return image;
    }

    // ---------------------------------------------------------------- the page

    private void Render()
    {
        _changed = false;
        Shown? v = Read();
        _title.Text = Loc("Hub.Profile");
        _stand.Text = v?.Stand ?? "";
        _stand.ToolTip = v is { Remote: true } ? Say("Character.OtherFooter", "") : null;
        _names.Children.Clear();
        foreach (string name in Names())
        {
            _names.Children.Add(NameChip(name, name == v?.Name, () => Choose(name)));
        }

        _head.Child = null;
        _sources.Clear();
        if (v is null)
        {
            _page.Child = Message(Loc("GearCalc.NoCharacter"));
            return;
        }

        FrameworkElement head = Head(v), page = v.Status is { } status ? Message(status) : _tab switch
        {
            "stats" => StatsPage(v),
            "equipment" => EquipmentPage(v),
            "skills" => SkillsPage(v),
            "board" => BoardsPage(v),
            "species" => SpeciesPage(v),
            "arcana" => ArcanaPage(v),
            _ => OverviewPage(v),
        };
        if (v.Remote)
        {
            page = Below(1, WebsiteLine(v), page);
        }

        head.Margin = new Thickness(0, CardGap, 0, 0);
        if (RoomNow == Room.Small)
        {
            // a small window: the head scrolls with the page, else there would be no room left for it
            head.Margin = default;
            page = Below(1, head, page);
        }
        else
        {
            _head.Child = head;
        }

        _page.Child = page;
    }

    private static Border Message(string text)
    {
        TextBlock words = Text(text, "Brush.TextSubtle", 14);
        words.TextWrapping = TextWrapping.Wrap;
        Border card = Card(words, new Thickness(18, 16, 18, 16));
        card.VerticalAlignment = VerticalAlignment.Top;
        card.HorizontalAlignment = HorizontalAlignment.Left;
        card.MaxWidth = 720;
        return card;
    }

    /// <summary>Over a character the server answered for: everything the website shows about it is one click away, not rebuilt here.</summary>
    private static FrameworkElement WebsiteLine(Shown v) => v.Slug is { Length: > 0 } slug ? Link(Loc("Character.OpenWebsite") + " ›", () =>
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://aiondps.com/players/" + Uri.EscapeDataString(slug)) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // no browser to open: nothing to do
        }
    }) : new Border();

    // ---------------------------------------------------------------- the head

    /// <summary>What the card with the name takes of the width; in a small window the tiles have a row of their own.</summary>
    private double IdentityWidth => RoomNow switch { Room.Wide => 547, Room.Medium => 418, _ => -CardGap };

    /// <summary>The room a tile has for its name: without its padding, the arrow and, in a wide window, its symbol.</summary>
    private double NameRoom => (_width - IdentityWidth) / 5 - CardGap - (RoomNow == Room.Wide ? 63 : 37);

    private FrameworkElement Head(Shown v)
    {
        List<PlainButton> tiles = Tiles(v);
        if (RoomNow == Room.Small)
        {
            return Below(-1, Identity(v, false), Beside(tiles.Select(_ => 1.0).ToArray(), tiles.ToArray<FrameworkElement>()));
        }

        Grid head = Columns(new[] { IdentityWidth }.Concat(tiles.Select(_ => -1.0)).ToArray());
        Put(head, Identity(v, RoomNow == Room.Medium), 0);
        for (int i = 0; i < tiles.Count; i++)
        {
            tiles[i].Margin = new Thickness(CardGap, 0, 0, 0);
            Put(head, tiles[i], i + 1);
        }

        return head;
    }

    /// <summary>Who it is: portrait (when the website has one), name, class, server and legion, and the two numbers of the game.</summary>
    private FrameworkElement Identity(Shown v, bool stacked)
    {
        Color panel = Tone("Brush.Panel"), blue = Color.FromRgb(0x2A, 0x62, 0x93);
        double strength = ThemeManager.IsDark(panel) ? 0.385 : 0.2;
        var ground = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.3) };
        ground.GradientStops.Add(new GradientStop(ThemeManager.Mix(panel, blue, strength), 0));
        ground.GradientStops.Add(new GradientStop(ThemeManager.Mix(panel, blue, strength * 0.3), 0.55));
        ground.GradientStops.Add(new GradientStop(panel, 1));

        Grid row = Columns(0, -1, 0);
        BitmapImage? portrait = _portraits.GetValueOrDefault(v.ServerId + "/" + v.Name);
        if (portrait is not null)
        {
            var picture = new Image { Source = portrait, Width = 154, Stretch = Stretch.Uniform, Margin = new Thickness(-35, -2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            // a canvas does not cut the picture to its own size while measuring it, only when it is drawn
            var frame = new Canvas { Width = 86, ClipToBounds = true, OpacityMask = Fixed(new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0), GradientStops = { new GradientStop(Colors.Black, 0.78), new GradientStop(Colors.Transparent, 1) } }) };
            frame.Children.Add(picture);
            Put(row, frame, 0);
        }
        else if (OverlayPictures.Load(Aion2Artwork.ClassEmblemPath(v.ClassName)) is { } emblem)
        {
            Put(row, new Image { Source = emblem, Width = 58, Height = 58, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }, 0);
        }

        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(portrait is null ? 16 : 10, 0, 12, 2) };
        TextBlock name = Text(v.Name, "Brush.Text", 27);
        name.FontWeight = FontWeights.Bold;
        name.LineHeight = 31;
        name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        who.Children.Add(name);
        string server = v.ServerId > 0 ? Aion2Servers.ShortNameOf(v.ServerId, UiLanguage) : "", legion = v.Legion is { Length: > 0 } l ? $"{Loc("Main.FilterLegion")} {l}" : "";
        who.Children.Add(PictureLine(Aion2Artwork.ClassEmblemPath(v.ClassName), $"{ClassCatalog.DisplayName(v.ClassName, UiLanguage)} · {Say("PetFarm.Level", v.Level)}"));
        who.Children.Add(PictureLine(v.Faction is null ? null : Path.Combine(AppContext.BaseDirectory, "assets", "races", "icons", v.Faction + ".png"), string.Join(" · ", new[] { server, legion }.Where(x => x.Length > 0))));
        Put(row, who, 1);

        var numbers = new StackPanel { Orientation = stacked ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, stacked ? 16 : 22, 0) };
        foreach ((int value, string label, string tone) in new[] { (v.CombatPower, "Character.CombatPower", "Brush.Accent"), (v.ItemLevel, "Character.ItemLevel", "Brush.Text") })
        {
            if (value <= 0)
            {
                continue;
            }

            var number = new StackPanel { Margin = new Thickness(stacked || numbers.Children.Count == 0 ? 0 : 20, stacked && numbers.Children.Count > 0 ? 4 : 0, 0, 0) };
            TextBlock big = Number(Whole(value), stacked ? 23 : 31);
            big.Foreground = tone == "Brush.Accent" ? Ink(tone) : Solid(Tone(tone));
            big.HorizontalAlignment = HorizontalAlignment.Right;
            TextBlock small = Text(Loc(label), "Brush.TextSubtle", stacked ? 11.5 : 12.5);
            small.HorizontalAlignment = HorizontalAlignment.Right;
            number.Children.Add(big);
            number.Children.Add(small);
            numbers.Children.Add(number);
        }

        Put(row, numbers, 2);
        var card = new RoundedBox { Height = 110, CornerRadius = new CornerRadius(CardRadius), Background = Fixed(ground), Child = row };
        card.SetResourceReference(Border.BorderBrushProperty, "Brush.CardEdge");
        card.SetResourceReference(Border.BorderThicknessProperty, "Thickness.CardEdge");
        return card;
    }

    /// <summary>A small picture and the words behind it.</summary>
    private static Grid PictureLine(string? picture, string text)
    {
        Grid line = Columns(0, -1);
        line.Margin = new Thickness(0, 3, 0, 0);
        if (OverlayPictures.Load(picture) is { } image)
        {
            Put(line, new Image { Source = image, Width = 16, Height = 16, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center }, 0);
        }

        Put(line, new Fitted(Text(text, "Brush.TextSubtle", 13)) { ToolTip = text }, 1);
        return line;
    }

    private List<PlainButton> Tiles(Shown v)
    {
        var tiles = new List<PlainButton>();

        // the gear against the guide's goal; without a plan only its average level
        List<int> levels = v.Gear.Concat(v.Arcana).Where(r => r.Info is not null).Select(r => r.Info!.ItemLevel).ToList();
        tiles.Add(v.Plan is { Pieces.Count: > 0 } plan
            ? Tile("equipment", "hammer", Loc("Profile.Gear"), OneDigit(Math.Round(plan.Now)), Loc("Profile.OfGoal"), plan.Now / 100, plan.Steps.Count > 0 ? Count("Profile.Swap", plan.Steps.Count) : Loc(v.Guide!.Before ?? "Checklist.AllDone"), plan.Steps.Count == 0 && v.Guide!.Before is null)
            : levels.Count > 0
                ? Tile("equipment", "hammer", Loc("Profile.Gear"), levels.Average().ToString("F1", CultureInfo.CurrentCulture), Loc("Profile.AverageLevel"), null, v.Plan is null ? "" : Loc("GearCalc.Plan.Low"), false)
                : NotRead("equipment", "hammer", Loc("Profile.Gear")));

        (int set, int free, int shut) = CharacterProfile.Stones(PresetSkills(v, 0));
        int places = set + free + shut;
        tiles.Add(v.Skills.Count == 0 ? NotRead("skills", "bolt", Loc("Profile.Skills"))
            : places == 0 ? Tile("skills", "bolt", Loc("Profile.Skills"), Whole(v.Skills.Count), "", null, "", null)
            : Tile("skills", "bolt", Loc("Profile.Skills"), $"{set} / {places}", Loc("GearCalc.Col.Stones"), (double)set / places,
                free > 0 ? Count("Profile.Stones.Free", free) : shut > 0 ? Count("Profile.Stones.Shut", shut) : Loc("Checklist.AllDone"), free + shut == 0, Loc("Profile.Stones.Tip")));

        int all = v.Boards.Sum(b => Aion2DaevanionCatalog.TotalPoints(b.BoardId));
        tiles.Add(all > 0 ? Tile("board", "grid", Loc("Profile.Daevanion"), $"{Whole(v.BoardPoints)} / {Whole(all)}", "", (double)v.BoardPoints / all, v.BoardPoints >= all ? Loc("Checklist.AllDone") : Count("Profile.PointsOpen", all - v.BoardPoints), v.BoardPoints >= all)
            : v.BoardPoints > 0 ? Tile("board", "grid", Loc("Profile.Daevanion"), Whole(v.BoardPoints), Loc("Profile.Points"), null, "", null)
            : NotRead("board", "grid", Loc("Profile.Daevanion"), HasNoBoards(v)));

        // its name is a long word in most languages: the short one where a tile has no room for it
        string species = WidthOf(Text(Loc("Hub.Species"), "Brush.Text", 13.5, true)) <= NameRoom * 1.08 ? Loc("Hub.Species") : Loc("Profile.Species");
        int full = v.Species.Count(s => s.Level >= TopSpeciesLevel), missing = v.Species.Sum(s => Math.Max(0, TopSpeciesLevel - s.Level));
        tiles.Add(v.Species.Count == 0 ? NotRead("species", "paw", species)
            : Tile("species", "paw", species, $"{full} / {v.Species.Count}", Say("Profile.AtLevel", TopSpeciesLevel), v.Species.Sum(s => (double)Math.Min(s.Level, TopSpeciesLevel)) / (v.Species.Count * TopSpeciesLevel),
                missing == 0 ? Loc("Checklist.AllDone") : Count("Profile.LevelsOpen", missing), missing == 0));

        int most(GearRow r) => Aion2ArcanaCatalog.MaxLevel(r.Info?.Grade ?? 0) ?? r.Item.Enchant;
        int ready = v.Arcana.Count(r => r.Item.Enchant >= most(r)), empty = ArcanaPlaces - v.Arcana.Count, open = v.Arcana.Sum(r => Math.Max(0, most(r) - r.Item.Enchant));
        tiles.Add(v.Gear.Count == 0 && v.Arcana.Count == 0 ? NotRead("arcana", "card", Loc("Hub.Arcana"))
            : Tile("arcana", "card", Loc("Hub.Arcana"), $"{ready} / {ArcanaPlaces}", v.Arcana.Select(most).Distinct().ToList() is { Count: 1 } one ? Say("Profile.AtPlus", one[0]) : Loc("Profile.FullyPlus"), (double)ready / ArcanaPlaces,
                empty > 0 ? Count("Profile.PlacesEmpty", empty) : open > 0 ? Count("Profile.LevelsOpen", open) : Loc("Checklist.AllDone"), empty <= 0 && open == 0));
        return tiles;
    }

    private PlainButton NotRead(string tab, string icon, string name, bool none = false) => Tile(tab, icon, name, "–", "", null, Loc(none ? "Profile.Boards.None" : "GearCalc.NotRead.Title"), null, none ? null : Loc("Profile.Unknown"));

    /// <summary>A character of a low level has no Daevanion board: its login was read, and none was in it.</summary>
    private static bool HasNoBoards(Shown v) => v.Boards.Count == 0 && v.Skills.Count > 0 && !v.Remote;

    /// <summary>One of the five: how far it is, and under the bar in words what is left. Green with a tick: nothing is. A click opens its page, another one goes back to the overview.</summary>
    /// <param name="done">Null when nothing can be said about it.</param>
    private PlainButton Tile(string tab, string icon, string name, string big, string unit, double? share, string state, bool? done, string? tip = null)
    {
        string tone = done switch { true => "Brush.Heal", false => "Brush.Accent", _ => "Brush.TextMuted" };
        double pad = RoomNow == Room.Wide ? 14 : 12;
        var stack = new StackPanel();
        Grid head = Columns(0, -1, 0);
        if (RoomNow == Room.Wide)
        {
            Put(head, Icon(icon, 16, "Brush.TextSubtle", 1.8), 0);
        }

        Put(head, new Fitted(Text(name, "Brush.Text", 13.5, true)) { Margin = new Thickness(RoomNow == Room.Wide ? 6 : 0, 0, 0, 0) }, 1);
        Put(head, Icon(_tab == tab ? "close" : "next", 13, "Brush.TextMuted", 1.8), 2);
        stack.Children.Add(head);

        TextBlock value = Text("", "Brush.Text", RoomNow == Room.Wide ? 12 : 11.5);
        value.Inlines.Add(new Run(big) { FontFamily = Numbers, FontWeight = FontWeights.Bold, FontSize = RoomNow == Room.Wide ? 23 : 21 });
        if (unit.Length > 0)
        {
            value.Inlines.Add(new Run("  " + unit) { Foreground = Solid(Tone("Brush.TextMuted")) });
        }

        stack.Children.Add(new Fitted(value) { Margin = new Thickness(0, 3, 0, 0) });
        Grid bar = Bar(share ?? 0, tone, 6);
        bar.Margin = new Thickness(0, 3, 0, 5);
        bar.Visibility = share is null ? Visibility.Hidden : Visibility.Visible;
        stack.Children.Add(bar);

        Grid words = Columns(0, -1);
        if (done == true)
        {
            System.Windows.Shapes.Path tick = Icon("check", 14, null, 3);
            tick.Stroke = Ink(tone);
            tick.Margin = new Thickness(0, 0, 4, 0);
            Put(words, tick, 0);
        }

        TextBlock said = Text(state, tone, 12.5, true);
        said.Foreground = Ink(tone);
        Put(words, new Fitted(said) { ToolTip = state }, 1);
        stack.Children.Add(words);

        Border card = Card(stack, new Thickness(pad, 11, pad, 0));
        card.Height = 110;
        if (_tab == tab)
        {
            card.BorderBrush = Ink("Brush.Accent");
            card.BorderThickness = new Thickness(1.5);
            card.Padding = new Thickness(pad - 1.5, 9.5, pad - 1.5, 0); // the words keep the room and the place they have
        }

        var button = new PlainButton(card, $"{name}: {big} {unit} {state}", () => ShowTab(_tab == tab ? Overview : tab)) { ToolTip = tip };
        button.MouseEnter += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        button.MouseLeave += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        return button;
    }

    // ---------------------------------------------------------------- small parts

    /// <summary>Cards one below the other; the one with the number <paramref name="fill"/> takes the room that is left.</summary>
    private static Grid Below(int fill, params FrameworkElement[] cards)
    {
        var grid = new Grid();
        for (int i = 0; i < cards.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = i == fill ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            cards[i].Margin = new Thickness(0, i == 0 ? 0 : CardGap, 0, 0);
            SetRow(cards[i], i);
            grid.Children.Add(cards[i]);
        }

        return grid;
    }

    /// <summary>Cards side by side with these shares of the width.</summary>
    private static Grid Beside(double[] shares, params FrameworkElement[] cards)
    {
        Grid grid = Columns(shares.SelectMany((s, i) => i == 0 ? new[] { -s } : new[] { CardGap, -s }).ToArray());
        for (int i = 0; i < cards.Length; i++)
        {
            Put(grid, cards[i], i * 2);
        }

        return grid;
    }

    /// <summary>A card with its title, a quiet word behind it and something to click at the right.</summary>
    private static Border Section(string title, string? sub, FrameworkElement? right, FrameworkElement body, Thickness padding, double under = 8)
    {
        Grid head = Columns(-1, 0);
        Put(head, sub is null ? new Fitted(Text(title, "Brush.Text", 15, true)) : Heading(title, sub), 0);
        if (right is not null)
        {
            Put(head, right, 1);
        }

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        head.Margin = new Thickness(0, 0, 0, under);
        grid.Children.Add(head);
        SetRow(body, 1);
        if (body is TextBlock)
        {
            body.VerticalAlignment = VerticalAlignment.Top; // words alone stand under the title, not in the middle of a high card
        }

        grid.Children.Add(body);
        return Card(grid, padding);
    }

    private static TextBlock MoreLink(string text, Action click)
    {
        TextBlock link = Link(text + " ›", click);
        link.FontSize = 12.5;
        link.Foreground = Ink("Brush.Accent");
        return link;
    }

    /// <summary>A text with one number in it ("Level 10"): quiet words, the number stands out.</summary>
    private static TextBlock WithNumber(string key, int number, double size)
    {
        TextBlock words = Text("", "Brush.TextMuted", size);
        string[] parts = Loc(key).Split("{0}");
        words.Inlines.Add(new Run(parts[0]));
        words.Inlines.Add(new Run(Whole(number)) { FontWeight = FontWeights.SemiBold, Foreground = Solid(Tone("Brush.Text")) });
        words.Inlines.Add(new Run(parts.ElementAtOrDefault(1)));
        return words;
    }

    /// <summary>How wide a text is when nothing cuts it.</summary>
    private static double WidthOf(TextBlock words)
    {
        words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return words.DesiredSize.Width;
    }

    private static TextBlock Wrapped(string text, string brush, double size, double lineHeight = 0)
    {
        TextBlock words = Text(text, brush, size);
        words.TextWrapping = TextWrapping.Wrap;
        if (lineHeight > 0)
        {
            words.LineHeight = lineHeight;
        }

        return words;
    }
}
