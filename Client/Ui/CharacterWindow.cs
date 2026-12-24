using AionDPS.Data;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;

namespace AionDPS.Ui;

/// <summary>
/// The local player's Aion 2 character, laid out like the player page on the website: a strip with the class
/// emblem, name, level, legion and the key numbers, and below it tabs - equipment (the doll with the game's own
/// item icons in their rarity colours and the enchant level), skills (icon grid: active, passive, stigma),
/// the Daevanion boards (the game's node tiles) and the species knowledge of the pet window. Built in code
/// from the data the game sends at login and zone changes - see <see cref="Aion2EntityDirectory"/> - and
/// redrawn whenever a fresh record arrives.
/// </summary>
public sealed class CharacterWindow : Window
{
    private static readonly Color Gold = Color.FromRgb(0xF0, 0xB8, 0x40);

    // Rarity colours as the website paints them (the grade letters of the game's UI atlas).
    internal static readonly Dictionary<int, Color> GradeColors = new()
    {
        [1] = Color.FromRgb(0xAA, 0xB2, 0xBD), [2] = Color.FromRgb(0x4C, 0xC4, 0x6A), [3] = Color.FromRgb(0x3A, 0x9B, 0xE8),
        [4] = Color.FromRgb(0xF0, 0xB0, 0x30), [5] = Color.FromRgb(0xF0, 0x7A, 0x20), [6] = Color.FromRgb(0xD9, 0x4F, 0x4F),
        [7] = Color.FromRgb(0x2F, 0xD0, 0xC0),
    };

    private static readonly string[] GradeNames = { "", "Common", "Rare", "Legend", "Unique", "Epic", "Mythic", "Special" };
    private static readonly string[] ArmorSlots = { "Helmet", "Shoulder", "Torso", "Gloves", "Pants", "Boots", "Cape", "Belt" };
    private static readonly string[] AccessorySlots = { "Necklace", "Earring", "Ring", "Bracelet", "Amulet", "Brooch", "Pendant" };

    /// <summary>The directory of what is shown: the live one, or one restored from the file of another character the tool saw (shown offline).</summary>
    private Aion2EntityDirectory _directory;
    private readonly Aion2EntityDirectory _live;
    private readonly Dictionary<string, Aion2EntityDirectory> _savedDirectories = new(StringComparer.Ordinal);
    private readonly ContentControl _host = new();
    private readonly Dictionary<string, BitmapImage?> _images = new();
    private string _tab = "character";
    private BitmapImage? _portrait;
    private readonly HashSet<string> _portraitAsked = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BitmapImage> _portraits = new(StringComparer.Ordinal);
    /// <summary>The other character of the account whose data the window shows instead of the logged-in one (null = the logged-in one).</summary>
    private string? _viewing;
    private string? _remoteKey;
    private Upload.RemoteLookup? _remote;
    private bool _pictureMode;
    private Upload.RemoteCharacter? _pictureRemote;
    private int _boardIndex;

    private sealed record GearRow(Aion2EquippedItem Item, Aion2ItemInfo? Info);

    /// <summary>Opens a tab by its id (character, equipment, arcana, skills, board, species) - for the picture render.</summary>
    public void ShowTab(string id)
    {
        _tab = id;
        Render();
    }

    /// <summary>For the picture mode: shows another character of the account with the data given as the server's answer, without asking the server.</summary>
    public void ShowOtherForPicture(string name, Upload.RemoteCharacter? remote)
    {
        _pictureMode = true;
        _pictureRemote = remote;
        _viewing = name;
        Render();
    }

    public CharacterWindow(Aion2EntityDirectory directory)
    {
        _directory = directory;
        _live = directory;
        Title = "Character";
        Width = 1180;
        Height = 760;
        MinWidth = 820;
        MinHeight = 480;
        FontSize = 12.5;
        SetResourceReference(BackgroundProperty, "Brush.Window");
        SetResourceReference(ForegroundProperty, "Brush.Text");
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _host };
        ThemedChrome.Apply(this);

        _live.CharacterChanged += OnCharacterChanged;
        Closed += (_, _) => _live.CharacterChanged -= OnCharacterChanged;
        Render();
        Loaded += (_, _) => FitHeightToContent();
    }

    /// <summary>Opens (and grows, when a re-render adds rows) to the height the content needs, so
    /// everything is visible at once - never taller than the screen's work area, where the scroll
    /// bar takes over.</summary>
    private void FitHeightToContent()
    {
        if (_host.Content is not UIElement content)
        {
            return;
        }

        content.Measure(new Size(Math.Max(ActualWidth - 20, 200), double.PositiveInfinity));
        double wanted = content.DesiredSize.Height + 30 /* title bar */ + 4;
        Rect area = SystemParameters.WorkArea;
        double height = Math.Min(wanted, area.Height);
        if (height > ActualHeight + 1)
        {
            Height = height;
            Top = Math.Max(area.Top, Math.Min(Top, area.Bottom - height));
        }
    }

    /// <summary>Puts the window to the right of the meter, or to its left when the screen ends
    /// there, level with its top edge.</summary>
    public void PlaceBeside(Window meter)
    {
        Rect area = SystemParameters.WorkArea;
        double left = meter.Left + meter.ActualWidth + 6;
        if (left + Width > area.Right)
        {
            left = Math.Max(area.Left, meter.Left - Width - 6);
        }

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = left;
        Top = Math.Max(area.Top, Math.Min(meter.Top, area.Bottom - Height));
    }

    private void OnCharacterChanged(Aion2CharacterInfo info) => Dispatcher.BeginInvoke(new Action(Render));

    // ---------------------------------------------------------------- building blocks

    private Brush Res(string key) => (Brush)FindResource(key);

    private static SolidColorBrush Solid(Color color) => new(color);

    private static Color Blend(Color top, Color bottom, double amount) => Color.FromRgb(
        (byte)(bottom.R + (top.R - bottom.R) * amount), (byte)(bottom.G + (top.G - bottom.G) * amount), (byte)(bottom.B + (top.B - bottom.B) * amount));

    private Color PanelColor => Res("Brush.Panel") is SolidColorBrush panel ? panel.Color : Color.FromRgb(0x15, 0x25, 0x32);

    private TextBlock Text(string text, double size = 12.5, FontWeight? weight = null, Brush? brush = null, Thickness? margin = null, TextWrapping wrap = TextWrapping.NoWrap) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight ?? FontWeights.Normal,
        Foreground = brush ?? Res("Brush.Text"),
        Margin = margin ?? new Thickness(0),
        TextWrapping = wrap,
        TextTrimming = wrap == TextWrapping.NoWrap ? TextTrimming.CharacterEllipsis : TextTrimming.None,
    };

    private Border Card(UIElement child, Thickness? padding = null, Thickness? margin = null) => new()
    {
        Background = Res("Brush.Panel"),
        BorderBrush = Res("Brush.Border"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = padding ?? new Thickness(14),
        Margin = margin ?? new Thickness(0),
        Child = child,
    };

    private TextBlock Heading(string text) => Text(text.ToUpperInvariant(), 11, FontWeights.Bold, Res("Brush.TextMuted"), new Thickness(0, 0, 0, 10));

    private BitmapImage? Picture(string? path)
    {
        if (path is null)
        {
            return null;
        }

        if (_images.TryGetValue(path, out BitmapImage? cached))
        {
            return cached;
        }

        BitmapImage? image = null;
        try
        {
            image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or InvalidOperationException)
        {
            image = null;
        }

        _images[path] = image;
        return image;
    }

    /// <summary>A square item / skill tile like the website's: the game's icon over a rarity-coloured backdrop,
    /// the initials when there is no icon, and a small number in the corner (enchant, skill level).</summary>
    /// <summary>The plain enchant of a piece: +15 for the gold ones (Unique), +20 for the Epic ones (grade 5 and above).</summary>
    private static int PlainCap(int grade) => grade >= 5 ? 20 : 15;

    /// <summary>The 1..5 Zenit ("Amplify") stages above the plain cap of the piece's grade; anything else is the plain level.</summary>
    private static int ZenitStage(int enchant, int grade) => enchant > PlainCap(grade) && enchant <= PlainCap(grade) + 5 ? enchant - PlainCap(grade) : 0;

    private static string EnchantBadge(int enchant, int grade) => ZenitStage(enchant, grade) > 0 ? $"+{PlainCap(grade)} \u25C6{ZenitStage(enchant, grade)}" : $"+{enchant}";

    private FrameworkElement IconTile(string? iconPath, string name, Color color, double size, string? badge = null, bool bonusBadge = false)
    {
        var backdrop = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.3, 0.25),
            Center = new Point(0.3, 0.25),
            RadiusX = 1,
            RadiusY = 1,
        };
        backdrop.GradientStops.Add(new GradientStop(Blend(color, Color.FromRgb(0x20, 0x17, 0x0A), 0.55), 0));
        backdrop.GradientStops.Add(new GradientStop(Blend(color, Color.FromRgb(0x0C, 0x0A, 0x08), 0.22), 1));

        var inner = new Grid();
        if (Picture(iconPath) is { } image)
        {
            inner.Children.Add(new Image { Source = image, Stretch = Stretch.UniformToFill, SnapsToDevicePixels = true });
        }
        else
        {
            inner.Children.Add(new TextBlock
            {
                Text = name.Length >= 2 ? name[..2] : name,
                FontWeight = FontWeights.Bold,
                Foreground = Res("Brush.TextMuted"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        if (!string.IsNullOrEmpty(badge))
        {
            inner.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(3, 0, 3, 0),
                Margin = new Thickness(0, 0, 2, 2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock
                {
                    Text = badge,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = bonusBadge ? Solid(Color.FromRgb(0xFF, 0xD6, 0x6B)) : Brushes.White,
                },
            });
        }

        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(2),
            BorderBrush = Solid(color),
            Background = backdrop,
            ClipToBounds = true,
            Child = inner,
        };
    }

    // ---------------------------------------------------------------- the page

    /// <summary>The characters the tool saved on this computer (one file each), except the one that is live.</summary>
    private List<Aion2SavedCharacter> SavedCharacters()
    {
        string? live = _live.LocalCharacter?.Name;
        return AppCore.Headless && !_pictureMode ? new() : Aion2CharacterStore.LoadAll(Aion2CharacterStore.DefaultPath).Where(c => c.Name != live).ToList();
    }

    private void Render()
    {
        _directory = _live;
        if (_viewing is not null && _viewing != _live.LocalCharacter?.Name)
        {
            if (!_savedDirectories.TryGetValue(_viewing, out Aion2EntityDirectory? restored))
            {
                if (SavedCharacters().FirstOrDefault(c => c.Name == _viewing) is { } file)
                {
                    restored = new Aion2EntityDirectory();
                    restored.RestoreFrom(file);
                    _savedDirectories[_viewing] = restored;
                }
            }

            if (restored is not null)
            {
                _directory = restored;
            }
        }
        else if (_live.LocalCharacter is null && _viewing is null && SavedCharacters().FirstOrDefault() is { } latest)
        {
            _viewing = latest.Name;
            Render();
            return;
        }

        Aion2CharacterInfo? character = _directory.LocalCharacter;
        if (!ReferenceEquals(_directory, _live))
        {
            goto showCharacter;
        }

        // another character of the account: its basics come from the character list, the rest from the server
        if ((_viewing is not null && (character is null || _viewing != character.Name) && AccountCharacterNames().Contains(_viewing))
            || (character is null && AccountCharacterNames().Count > 0 && (_viewing ??= AccountCharacterNames()[0]) is not null))
        {
            RenderOther(_viewing!, character?.Name);
            return;
        }

        _viewing = null;
    showCharacter:
        if (character is null)
        {
            Title = "Character";
            _host.Content = new Border
            {
                Padding = new Thickness(24),
                Child = Text("No character data yet. The game sends it when you log in or change zone - log in once with the meter running and it is kept for the next time.",
                    13, brush: Res("Brush.TextMuted"), wrap: TextWrapping.Wrap),
            };
            return;
        }

        string className = _directory.ClassOf(character.CombatId) ?? Aion2SkillNames.ClassFromCode(character.ClassCode) ?? "?";
        string? guild = _directory.GuildOf(character.CombatId);
        var gear = _directory.LocalEquipment
            .Select(e => new GearRow(e, Aion2ItemCatalog.Find(e.ItemId)))
            .OrderBy(x => x.Item.SlotIndex)
            .ToList();
        // Like the website's profile: the five arcana have their own tab, the equipment tab holds the rest.
        var arcana = gear.Where(x => x.Info?.Slot == "Arcana").OrderBy(x => x.Item.SlotIndex).ToList();
        var equipmentRows = gear.Where(x => x.Info?.Slot != "Arcana").ToList();
        var known = gear.Where(x => x.Info is not null).Select(x => x.Info!).ToList();
        double average = known.Count > 0 ? known.Average(i => i.ItemLevel) : 0;
        var skills = _directory.LocalSkills
            .Where(k => k.SkillId % 10000 == 0)
            .ToList();
        var boards = _directory.LocalDaevanion;
        var species = _directory.LocalSpecies;
        int nodes = boards.Sum(b => Aion2DaevanionCatalog.Summarize(b.BoardId, b.NodeIds).ActivePoints);

        Title = $"{character.Name} - Character";
        _portrait = _portraits.GetValueOrDefault(character.ServerId + "/" + character.Name);

        var tabs = new List<(string Id, string Label, int Count, Func<UIElement> Build)>();
        // The attributes arrive with the stat frame; until it was seen there is no tab.
        if (_directory.LocalAttributes is { } attributes)
        {
            tabs.Add(("character", Loc("Character.Tab"), MainAttributes.Length + Lords.Length, () => BuildCharacter(attributes)));
            StartPortraitLoad(character.Name, character.ServerId);
        }

        if (equipmentRows.Count > 0)
        {
            tabs.Add(("equipment", "Equipment", equipmentRows.Count, () => BuildEquipment(equipmentRows, className, average)));
        }

        if (skills.Count > 0)
        {
            tabs.Add(("skills", "Skills", skills.Count, () => BuildSkills(skills, _directory.LocalPresets)));
        }

        if (boards.Count > 0)
        {
            tabs.Add(("board", "Daevanion Board", nodes, () => BuildBoards(boards, skills, className)));
        }

        if (species.Count > 0)
        {
            tabs.Add(("species", "Species Knowledge", species.Count, () => BuildSpecies(species, _directory.LocalPets)));
        }

        if (arcana.Count > 0)
        {
            tabs.Add(("arcana", "Arcana", arcana.Count, () => BuildArcana(arcana, gear, skills)));
        }

        if (tabs.Count > 0 && tabs.All(t => t.Id != _tab))
        {
            _tab = tabs[0].Id;
        }

        var page = new StackPanel { Margin = new Thickness(16, 14, 16, 0) };
        if (BuildSwitcher(_live.LocalCharacter?.Name) is { } switcher)
        {
            page.Children.Add(switcher);
        }

        page.Children.Add(BuildStrip(character, className, guild, average, skills.Count, nodes));
        if (tabs.Count > 0)
        {
            page.Children.Add(BuildTabBar(tabs.Select(t => (t.Id, t.Label, t.Count)).ToList()));
            page.Children.Add(new Border { Margin = new Thickness(0, 14, 0, 0), Child = tabs.First(t => t.Id == _tab).Build() });
        }
        else
        {
            page.Children.Add(Text("Not sent yet - it comes with the login.", 12, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 14, 0, 0)));
        }

        page.Children.Add(Text(
            (character.Restored
                ? $"Saved from your last login ({character.ReceivedAt:yyyy-MM-dd HH:mm}); updated on every relog. "
                : $"As sent by the game at login / zone change ({character.ReceivedAt:HH:mm:ss}). ")
            + (ReferenceEquals(_directory, _live) ? "" : "Kept on this computer; it is shown without the game running."),
            11, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 16, 0, 12), wrap: TextWrapping.Wrap));
        _host.Content = page;
        if (IsLoaded)
        {
            Dispatcher.BeginInvoke(new Action(FitHeightToContent), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private UIElement BuildStrip(Aion2CharacterInfo character, string className, string? guild, double average, int skillCount, int nodeCount)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        UIElement badge = EmblemBadge(className, 56, 12);
        Grid.SetColumn(badge, 0);
        row.Children.Add(badge);

        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        names.Children.Add(Text(character.Name, 22, FontWeights.Bold));
        names.Children.Add(Text($"{ClassCatalog.DisplayName(className, LocalizationManager.Instance.Language)} · Level {character.Level}", 12.5, brush: Res("Brush.TextMuted")));
        // Faction, legion and server on one line, like the website's profile header.
        var meta = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        // the faction the game's server names; the class code's last part (1, 2 Elyos, 3, 4 Asmodian) only where there is none
        string? faction = _directory.FactionOf(character.CombatId) ?? Aion2.Protocol.Aion2SkillNames.FactionOfCode(character.ClassCode);
        if (faction is not null)
        {
            if (Picture(Path.Combine(AppContext.BaseDirectory, "assets", "races", "icons", faction + ".png")) is { } flag)
            {
                meta.Children.Add(new Image { Source = flag, Width = 16, Height = 16, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            }

            meta.Children.Add(Text(faction, 12, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 0, 14, 0)));
        }

        if (guild is not null)
        {
            meta.Children.Add(Text($"Legion: {guild}", 12, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 0, 14, 0)));
        }

        if (character.ServerId > 0)
        {
            meta.Children.Add(Text(Aion2Servers.LocalizedNameOf(character.ServerId, LocalizationManager.Instance.Language), 12, brush: Res("Brush.TextMuted")));
        }

        if (meta.Children.Count > 0)
        {
            names.Children.Add(meta);
        }

        Grid.SetColumn(names, 1);
        row.Children.Add(names);

        var numbers = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        numbers.Children.Add(Number(average.ToString("F1", CultureInfo.CurrentCulture), "Avg item level", Gold));
        if (skillCount > 0)
        {
            numbers.Children.Add(Number(skillCount.ToString(), "Skills", null));
        }

        if (nodeCount > 0)
        {
            numbers.Children.Add(Number(nodeCount.ToString(), "Daevanion points", null));
        }

        Grid.SetColumn(numbers, 2);
        row.Children.Add(numbers);

        // The worn titles as chips under the header, tinted by grade; behind them, after a thin divider,
        // the wings, the wing skin and the summoned pet.
        var content = new StackPanel();
        content.Children.Add(row);
        string language = LocalizationManager.Instance.Language;
        var chips = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (Aion2TitleSlot slot in _directory.LocalTitles.OrderBy(t => t.Slot))
        {
            if (Aion2Titles.Find(slot.TitleId, language) is { } title)
            {
                chips.Children.Add(Chip(title.Name, GradeChipColor(title.Grade)));
            }
        }

        var looks = new List<UIElement>();
        if (_directory.LocalWing is { } wing)
        {
            if (Aion2Wings.Find(wing.WingId, language) is { } wingInfo)
            {
                looks.Add(Chip(wingInfo.Name, GradeChipColor(wingInfo.Grade), wingInfo.IconPath));
            }

            if (wing.SkinId > 0 && Aion2Wings.Find(wing.SkinId, language) is { } skinInfo)
            {
                looks.Add(Chip(skinInfo.Name, GradeChipColor(skinInfo.Grade), skinInfo.IconPath, badge: Loc("Character.Skin")));
            }
        }

        if (_directory.LocalActivePet is > 0 and int petId && Aion2Pets.PetName(petId, language) is { } petName)
        {
            int? petLevel = _directory.LocalPetStates.Where(p => p.PetId == petId).Select(p => (int?)p.Level).FirstOrDefault();
            looks.Add(Chip(petName, GradeChipColor("Common"), Aion2Pets.PetIconPath(petId), level: petLevel));
        }

        if (looks.Count > 0)
        {
            if (chips.Children.Count > 0)
            {
                chips.Children.Add(new Border { Width = 1, Height = 24, Margin = new Thickness(2, 4, 10, 10), Background = Res("Brush.Border") });
            }

            foreach (UIElement look in looks)
            {
                chips.Children.Add(look);
            }
        }

        if (chips.Children.Count > 0)
        {
            content.Children.Add(chips);
        }

        // what the character owns, from the login lists: counts only (the game's totals differ with every patch and zone)
        IReadOnlyDictionary<string, int> owned = _directory.OwnedCounts();
        var ownedParts = new List<string>();
        foreach ((string key, string label) in new[] { ("titles", "Character.OwnedTitles"), ("wings", "Character.OwnedWings"), ("teleporters", "Character.OwnedTeleporters") })
        {
            if (owned.TryGetValue(key, out int count))
            {
                ownedParts.Add($"{Loc(label)} {count.ToString(CultureInfo.CurrentCulture)}");
            }
        }

        if (ownedParts.Count > 0)
        {
            content.Children.Add(Text(string.Join("  ·  ", ownedParts), 12, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 8, 0, 0)));
        }

        return Card(content, new Thickness(16, 14, 22, 14));
    }

    // ---------------------------------------------------------------- the other characters of the account

    /// <summary>The characters of the logged-in character's account that the character list of the login named (all of them, also those the meter never saw log in).</summary>
    private List<string> AccountCharacterNames()
    {
        string? account = _live.AccountKeyHash();
        return Aion2Tickets.Snapshot().Where(c => c.ClassCode > 0 && (account is null || c.Account == account)).Select(c => c.Name).ToList();
    }

    /// <summary>The row of characters to switch between (the logged-in one first); null when the account has only one.</summary>
    private UIElement? BuildSwitcher(string? localName)
    {
        List<string> names = AccountCharacterNames();
        foreach (Aion2SavedCharacter saved in SavedCharacters())
        {
            if (!names.Contains(saved.Name))
            {
                names.Add(saved.Name);
            }
        }

        if (localName is not null)
        {
            names.Remove(localName);
            names.Insert(0, localName);
        }

        if (names.Count < 2)
        {
            return null;
        }

        string shown = _viewing ?? localName ?? names[0];
        var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (string name in names)
        {
            bool active = name == shown;
            var chip = new Border
            {
                Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 6), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
                Cursor = Cursors.Hand, Background = Res(active ? "Brush.ControlRaised" : "Brush.Control"), BorderBrush = Res(active ? "Brush.Accent" : "Brush.Border"),
                Child = Text(name, 12.5, FontWeights.SemiBold, Res(active ? "Brush.Text" : "Brush.TextSubtle")),
            };
            string target = name;
            chip.MouseLeftButtonDown += (_, _) =>
            {
                _viewing = target == localName ? null : target;
                _remoteKey = null; // a character asked again: the server may have its data by now
                Render();
            };
            wrap.Children.Add(chip);
        }

        return wrap;
    }

    private async Task LoadRemoteAsync(string name, int serverId, string key)
    {
        Upload.RemoteLookup result = await Upload.RemoteCharacterClient.GetAsync(name, FingerprintOf(serverId));
        await Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_remoteKey == key)
            {
                _remote = result;
                Render();
            }
        }));
    }

    /// <summary>Another character of the account: the basics from the character list of the login, the rest (equipment, attributes, wings, pet) as the server holds it.
    /// Fetched only with the profile upload on - the character is only on the server then, and it is the one place the meter asks about it.</summary>
    private void RenderOther(string name, string? localName)
    {
        TicketCharacter? basics = Aion2Tickets.Snapshot().FirstOrDefault(c => c.Name == name);
        if (basics is null)
        {
            _viewing = null;
            _host.Content = new Border { Padding = new Thickness(24), Child = Text(Loc("Character.OtherNotFound"), 13, brush: Res("Brush.TextMuted"), wrap: TextWrapping.Wrap) };
            return;
        }

        string className = Aion2SkillNames.ClassFromCode(basics.ClassCode) ?? "?";
        Title = $"{name} - Character";
        _portrait = _portraits.GetValueOrDefault(basics.ServerId + "/" + name);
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
            StartPortraitLoad(name, basics.ServerId);
            string key = FingerprintOf(basics.ServerId) + "/" + name;
            if (_remoteKey != key)
            {
                _remoteKey = key;
                _remote = null;
                _ = LoadRemoteAsync(name, basics.ServerId, key);
            }

            switch (_remote?.Status)
            {
                case Upload.RemoteLookupStatus.Found:
                    remote = _remote.Character;
                    break;
                case Upload.RemoteLookupStatus.NotFound:
                    status = Loc("Character.OtherNotFound");
                    break;
                case Upload.RemoteLookupStatus.Unreachable:
                    status = Loc("Character.OtherOffline");
                    break;
                default:
                    status = Loc("Character.OtherLoading");
                    break;
            }
        }

        var gear = (remote?.Gear ?? Array.Empty<Aion2EquippedItem>())
            .Select(e => new GearRow(e, Aion2ItemCatalog.Find(e.ItemId)))
            .OrderBy(x => x.Item.SlotIndex)
            .ToList();
        var arcana = gear.Where(x => x.Info?.Slot == "Arcana").ToList();
        var equipmentRows = gear.Where(x => x.Info?.Slot != "Arcana").ToList();
        var known = gear.Where(x => x.Info is not null).Select(x => x.Info!).ToList();
        double average = known.Count > 0 ? known.Average(i => i.ItemLevel) : remote?.AverageItemLevel ?? 0;

        var tabs = new List<(string Id, string Label, int Count, Func<UIElement> Build)>();
        if (remote?.Attributes is { } attributes)
        {
            tabs.Add(("character", Loc("Character.Tab"), MainAttributes.Length + Lords.Length, () => BuildCharacter(attributes)));
        }

        if (equipmentRows.Count > 0)
        {
            tabs.Add(("equipment", "Equipment", equipmentRows.Count, () => BuildEquipment(equipmentRows, className, average)));
        }

        // the skills the server holds (as the character's own client uploaded them); the Daevanion boards are only counts there, so their tab stays with the website
        var skills = (remote?.Skills ?? Array.Empty<Aion2SkillEntry>()).Where(k => k.SkillId % 10000 == 0).ToList();
        if (skills.Count > 0)
        {
            tabs.Add(("skills", "Skills", skills.Count, () => BuildSkills(skills)));
        }

        var species = remote?.Species ?? Array.Empty<Aion2SpeciesKnowledge>();
        if (species.Count > 0)
        {
            tabs.Add(("species", "Species Knowledge", species.Count, () => BuildSpecies(species, remote!.Pets ?? Array.Empty<Aion2Pet>())));
        }

        if (arcana.Count > 0)
        {
            tabs.Add(("arcana", "Arcana", arcana.Count, () => BuildArcana(arcana, gear, skills)));
        }

        if (tabs.Count > 0 && tabs.All(t => t.Id != _tab))
        {
            _tab = tabs[0].Id;
        }

        var page = new StackPanel { Margin = new Thickness(16, 14, 16, 0) };
        if (BuildSwitcher(localName) is { } switcher)
        {
            page.Children.Add(switcher);
        }

        page.Children.Add(BuildOtherStrip(basics, className, remote, average, skills.Count));
        if (tabs.Count > 0)
        {
            page.Children.Add(BuildTabBar(tabs.Select(t => (t.Id, t.Label, t.Count)).ToList()));
            page.Children.Add(new Border { Margin = new Thickness(0, 14, 0, 0), Child = tabs.First(t => t.Id == _tab).Build() });
        }
        else if (status is not null)
        {
            page.Children.Add(Text(status, 12.5, brush: Res("Brush.Accent"), margin: new Thickness(2, 14, 0, 0), wrap: TextWrapping.Wrap));
        }

        if (remote?.Slug is { Length: > 0 } slug)
        {
            // everything the website shows about the character (Daevanion boards, item tooltips, fight history) is one click away, not rebuilt here
            var open = new Border
            {
                Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand, Background = Res("Brush.Control"), BorderBrush = Res("Brush.Accent"),
                Child = Text(Loc("Character.OpenWebsite"), 12.5, FontWeights.SemiBold, Res("Brush.Accent")),
            };
            open.MouseLeftButtonDown += (_, _) =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://aiondps.com/players/" + Uri.EscapeDataString(slug)) { UseShellExecute = true });
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // no browser to open: nothing to do
                }
            };
            page.Children.Add(open);
        }

        string updated = remote?.UpdatedAt is { Length: > 0 } at ? string.Format(CultureInfo.CurrentCulture, Loc("Character.OtherUpdated"), at) : "";
        page.Children.Add(Text(string.Format(CultureInfo.CurrentCulture, Loc("Character.OtherFooter"), updated), 11, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 16, 0, 12), wrap: TextWrapping.Wrap));
        _host.Content = page;
        if (IsLoaded)
        {
            Dispatcher.BeginInvoke(new Action(FitHeightToContent), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    /// <summary>The strip of another character: emblem, name, class, level, faction, legion and server, the item level of the list, the combat power the server has
    /// from NC, the average item level of the worn pieces, and the titles, wings and pet the server knows.</summary>
    private UIElement BuildOtherStrip(TicketCharacter basics, string className, Upload.RemoteCharacter? remote, double average, int skillCount)
    {
        string language = LocalizationManager.Instance.Language;
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        UIElement badge = EmblemBadge(className, 56, 12);
        Grid.SetColumn(badge, 0);
        row.Children.Add(badge);

        int level = basics.Level > 0 ? basics.Level : remote?.Level ?? 0;
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        names.Children.Add(Text(basics.Name, 22, FontWeights.Bold));
        names.Children.Add(Text($"{ClassCatalog.DisplayName(className, language)} · Level {level}", 12.5, brush: Res("Brush.TextMuted")));
        var meta = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        string? faction = (basics.ServerId / 1000) switch { 1 => "Elyos", 2 => "Asmodian", _ => remote?.Faction };
        if (faction is not null)
        {
            if (Picture(Path.Combine(AppContext.BaseDirectory, "assets", "races", "icons", faction + ".png")) is { } flag)
            {
                meta.Children.Add(new Image { Source = flag, Width = 16, Height = 16, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            }

            meta.Children.Add(Text(faction, 12, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 0, 14, 0)));
        }

        string? legion = basics.Legion ?? remote?.Guild;
        if (!string.IsNullOrEmpty(legion))
        {
            meta.Children.Add(Text($"Legion: {legion}", 12, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 0, 14, 0)));
        }

        if (basics.ServerId > 0)
        {
            meta.Children.Add(Text(Aion2Servers.LocalizedNameOf(basics.ServerId, LocalizationManager.Instance.Language), 12, brush: Res("Brush.TextMuted")));
        }

        if (meta.Children.Count > 0)
        {
            names.Children.Add(meta);
        }

        Grid.SetColumn(names, 1);
        row.Children.Add(names);

        var numbers = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (basics.ItemLevel > 0)
        {
            numbers.Children.Add(Number(basics.ItemLevel.ToString("N0", CultureInfo.CurrentCulture), Loc("Character.ItemLevel"), Gold));
        }

        if (remote is { CombatPower: > 0 })
        {
            numbers.Children.Add(Number(remote.CombatPower.ToString("N0", CultureInfo.CurrentCulture), Loc("Character.CombatPower"), null));
        }

        if (average > 0)
        {
            numbers.Children.Add(Number(average.ToString("F1", CultureInfo.CurrentCulture), "Avg item level", null));
        }

        if (skillCount > 0)
        {
            numbers.Children.Add(Number(skillCount.ToString(), "Skills", null));
        }

        if (remote is { DaevanionPoints: > 0 })
        {
            numbers.Children.Add(Number(remote.DaevanionPoints.ToString(), "Daevanion points", null));
        }

        Grid.SetColumn(numbers, 2);
        row.Children.Add(numbers);

        var content = new StackPanel();
        content.Children.Add(row);
        var chips = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        if (remote is not null)
        {
            foreach (Aion2TitleSlot slot in remote.Titles.OrderBy(t => t.Slot))
            {
                if (Aion2Titles.Find(slot.TitleId, language) is { } title)
                {
                    chips.Children.Add(Chip(title.Name, GradeChipColor(title.Grade)));
                }
            }

            var looks = new List<UIElement>();
            if (remote.WingId > 0 && Aion2Wings.Find(remote.WingId, language) is { } wingInfo)
            {
                looks.Add(Chip(wingInfo.Name, GradeChipColor(wingInfo.Grade), wingInfo.IconPath));
            }

            if (remote.WingSkinId > 0 && Aion2Wings.Find(remote.WingSkinId, language) is { } skinInfo)
            {
                looks.Add(Chip(skinInfo.Name, GradeChipColor(skinInfo.Grade), skinInfo.IconPath, badge: Loc("Character.Skin")));
            }

            if (remote.ActivePetId > 0 && Aion2Pets.PetName(remote.ActivePetId, language) is { } petName)
            {
                looks.Add(Chip(petName, GradeChipColor("Common"), Aion2Pets.PetIconPath(remote.ActivePetId), level: remote.ActivePetLevel > 0 ? remote.ActivePetLevel : null));
            }

            if (looks.Count > 0)
            {
                if (chips.Children.Count > 0)
                {
                    chips.Children.Add(new Border { Width = 1, Height = 24, Margin = new Thickness(2, 4, 10, 10), Background = Res("Brush.Border") });
                }

                foreach (UIElement look in looks)
                {
                    chips.Children.Add(look);
                }
            }
        }

        if (chips.Children.Count > 0)
        {
            content.Children.Add(chips);
        }

        return Card(content, new Thickness(16, 14, 22, 14));
    }

    private static string Loc(string key) => LocalizationManager.Instance[key];

    /// <summary>The website's chip colours by grade (titles and wings alike).</summary>
    private static Color GradeChipColor(string grade) => grade switch
    {
        "Rare" => Color.FromRgb(0x5B, 0xD3, 0x6B),
        "Epic" => Color.FromRgb(0xB4, 0x8C, 0xFF),
        "Legend" => Color.FromRgb(0x4A, 0xA8, 0xFF),
        "Unique" => Color.FromRgb(0xFF, 0xC9, 0x4D),
        "Special" => Color.FromRgb(0xFF, 0x5A, 0x4F),
        _ => Color.FromRgb(0x9D, 0xB3, 0xC2),
    };

    private const double ChipHeight = 32;

    /// <summary>A rounded chip of fixed height in a grade's colour: optional icon, the name, an optional small
    /// marker ("Skin") and an optional "Lv N". Titles, wings and the pet share it so they line up.</summary>
    private UIElement Chip(string text, Color color, string? iconPath = null, string? badge = null, int? level = null)
    {
        var inner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (Picture(iconPath) is { } icon)
        {
            inner.Children.Add(new Image { Source = icon, Width = 24, Height = 24, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        }

        inner.Children.Add(new TextBlock { Text = text, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Solid(color), VerticalAlignment = VerticalAlignment.Center });
        if (!string.IsNullOrEmpty(badge))
        {
            inner.Children.Add(new Border
            {
                BorderBrush = Solid(color),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6, 0, 6, 0),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = badge, FontSize = 10.5, Foreground = Solid(color) },
            });
        }

        if (level is { } lv)
        {
            inner.Children.Add(Text($"Lv {lv}", 11.5, brush: Res("Brush.TextMuted"), margin: new Thickness(8, 0, 0, 0)));
        }

        return new Border
        {
            Height = ChipHeight,
            CornerRadius = new CornerRadius(ChipHeight / 2),
            BorderThickness = new Thickness(1),
            BorderBrush = Solid(color),
            Background = Solid(Color.FromArgb(0x24, color.R, color.G, color.B)),
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(0, 0, 8, 6),
            Child = inner,
        };
    }

    /// <summary>The class emblem in a gold-rimmed rounded square; the class's first letters when the emblem is missing.</summary>
    private UIElement EmblemBadge(string className, double size, double corner)
    {
        UIElement content = Picture(Aion2Artwork.ClassEmblemPath(className)) is { } image
            ? new Image { Source = image, Stretch = Stretch.Uniform, Margin = new Thickness(4) }
            : new TextBlock
            {
                Text = className.Length >= 2 ? className[..2].ToUpperInvariant() : "?",
                FontWeight = FontWeights.ExtraBold,
                FontSize = size / 3,
                Foreground = Solid(Gold),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(corner),
            BorderBrush = Solid(Gold),
            BorderThickness = new Thickness(2),
            Background = Res("Brush.Control"),
            Child = content,
        };
    }

    private UIElement Number(string value, string label, Color? color)
    {
        var s = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0) };
        s.Children.Add(new TextBlock { Text = value, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = color is { } c ? Solid(c) : Res("Brush.Text"), HorizontalAlignment = HorizontalAlignment.Center });
        s.Children.Add(new TextBlock { Text = label, FontSize = 10.5, Foreground = Res("Brush.TextMuted"), HorizontalAlignment = HorizontalAlignment.Center });
        return s;
    }

    private UIElement BuildTabBar(IReadOnlyList<(string Id, string Label, int Count)> tabs)
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        foreach ((string id, string label, int count) in tabs)
        {
            bool selected = id == _tab;
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(Text(label, 13, selected ? FontWeights.SemiBold : FontWeights.Normal, selected ? Res("Brush.Text") : Res("Brush.TextMuted")));
            content.Children.Add(Text(count.ToString(), 11, brush: Res("Brush.TextMuted"), margin: new Thickness(8, 2, 0, 0)));
            string tabId = id;
            var tab = new Border
            {
                Padding = new Thickness(14, 8, 14, 7),
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(0, 0, 0, 2),
                BorderBrush = selected ? Solid(Gold) : Brushes.Transparent,
                Background = selected ? Res("Brush.Control") : Brushes.Transparent,
                CornerRadius = new CornerRadius(6, 6, 0, 0),
                Child = content,
            };
            tab.MouseLeftButtonUp += (_, _) =>
            {
                if (_tab != tabId)
                {
                    _tab = tabId;
                    Render();
                }
            };
            bar.Children.Add(tab);
        }

        return new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Res("Brush.Border"), Child = bar };
    }

    // ---------------------------------------------------------------- character (attributes)

    // Stat-frame ids (Aion2Attributes): the six main attributes in the order of the website's hexagon (Might on top,
    // clockwise) and the ten Lord values in the order of its ring (Justice first, half a step left of the top, clockwise).
    private static readonly (string Key, int Id)[] MainAttributes =
    {
        ("str", 1), ("dex", 2), ("agi", 5), ("wis", 6), ("int", 3), ("con", 4),
    };

    private static readonly (string Key, int Id)[] Lords =
    {
        ("justice", 7), ("destruction", 13), ("death", 14), ("wisdom", 15), ("destiny", 16),
        ("space", 17), ("time", 11), ("life", 10), ("illusion", 9), ("freedom", 8),
    };

    private const double RingSize = 440;

    /// <summary>The round symbol of an attribute or Lord on a dark disc (assets/aion2/stats).</summary>
    private UIElement AttrIcon(string key, bool lord, double size)
    {
        string file = (lord ? "lords_" : "") + (key == "con" ? "constitution" : key) + ".png";
        var disc = new RadialGradientBrush(Color.FromRgb(0x2B, 0x47, 0x62), Color.FromRgb(0x11, 0x1F, 0x2D));
        var grid = new Grid { Width = size, Height = size };
        grid.Children.Add(new System.Windows.Shapes.Ellipse { Fill = disc, Stroke = Res("Brush.Border"), StrokeThickness = 1 });
        if (Picture(AssetStore.Path("aion2", "stats", file)) is { } image)
        {
            grid.Children.Add(new Image { Source = image, Stretch = Stretch.Uniform, Margin = new Thickness(size * 0.12) });
        }

        return grid;
    }

    private UIElement BuildCharacter(IReadOnlyDictionary<int, int> values)
    {
        int Value(int id) => values.GetValueOrDefault(id);

        // The portrait (when the server has it and the profile upload is on) and the ring: the main attributes and the ten Lord values stand in the ring with their numbers (the Lord's
        // name is in the tooltip), so the two lists that repeated them are gone.
        var page = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        if (_portrait is not null)
        {
            var portrait = new Image { Source = _portrait, Height = 340, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
            Border portraitCard = Card(portrait, new Thickness(16, 14, 16, 14));
            portraitCard.VerticalAlignment = VerticalAlignment.Top;
            page.Children.Add(portraitCard);
        }

        var middle = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        middle.Children.Add(Heading(Loc("Character.AttrLords")));
        middle.Children.Add(BuildRing(Value));
        Border middleCard = Card(middle, new Thickness(14, 14, 14, 10), new Thickness(_portrait is not null ? 12 : 0, 0, 0, 0));
        middleCard.VerticalAlignment = VerticalAlignment.Top;
        page.Children.Add(middleCard);
        if (_directory.LocalStats is { Count: > 0 } stats)
        {
            Border sheet = Card(BuildStatSheet(stats), new Thickness(16, 14, 16, 12), new Thickness(12, 0, 0, 0));
            sheet.VerticalAlignment = VerticalAlignment.Top;
            page.Children.Add(sheet);
        }

        return page;
    }

    /// <summary>Where an attribute's number comes from, as far as the stream shows it: the rolled bonuses of the worn items (one line each), and the rest (base value of the level, points, titles, Daevanion ...), which the game does not send apart.</summary>
    private string AttributeSources(int statId, int total)
    {
        var lines = new List<string>();
        int fromItems = 0;
        foreach (Aion2EquippedItem item in _directory.LocalEquipment)
        {
            foreach (Aion2RolledStat rolled in item.Stats ?? Array.Empty<Aion2RolledStat>())
            {
                if (rolled.StatId != statId || rolled.Value == 0)
                {
                    continue;
                }

                Aion2ItemInfo? info = Aion2ItemCatalog.Find(item.ItemId);
                lines.Add($"{(rolled.Value > 0 ? "+" : "")}{rolled.Value}  {info?.Name ?? "#" + item.ItemId}{(info is null ? "" : " (" + info.Slot + ")")}");
                fromItems += (int)rolled.Value;
            }
        }

        lines.Sort((a, b) => string.CompareOrdinal(b, a));
        int rest = total - fromItems;
        if (rest != 0 || lines.Count == 0)
        {
            lines.Add($"{(rest > 0 ? "+" : "")}{rest}  {Loc("Character.Source.Rest")}");
        }

        lines.Add($"= {total}");
        return string.Join("\n", lines);
    }

    private sealed record SheetRow(Dictionary<string, string> Names, string Fmt, int Id, int Mult, int Div, List<(int Id, double Weight)>? Sum, bool Ceil = false);

    private sealed record SheetGroup(string Id, List<SheetRow> Rows);

    private static List<SheetGroup>? _sheet;
    private bool _statsRelevantOnly = Environment.GetEnvironmentVariable("AIONDPS_STATS_ALL") is null; // the picture mode can ask for the full list
    private readonly HashSet<string> _statsClosed = new();

    /// <summary>The layout of the game's own stat window (assets/aion2/stats/stat_sheet.json, made by Tools/aion2-dat/build_stat_sheet.py).</summary>
    private static List<SheetGroup> Sheet()
    {
        if (_sheet is not null)
        {
            return _sheet;
        }

        var groups = new List<SheetGroup>();
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(AssetStore.Path("aion2", "stats", "stat_sheet.json")));
            foreach (System.Text.Json.JsonElement g in doc.RootElement.GetProperty("groups").EnumerateArray())
            {
                var rows = new List<SheetRow>();
                foreach (System.Text.Json.JsonElement r in g.GetProperty("rows").EnumerateArray())
                {
                    var names = r.GetProperty("names").EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetString() ?? "");
                    List<(int, double)>? sum = r.TryGetProperty("sum", out var sumElement)
                        ? sumElement.EnumerateArray().Select(e => (e[0].GetInt32(), e[1].GetDouble())).ToList()
                        : null;
                    rows.Add(new SheetRow(names, r.GetProperty("fmt").GetString() ?? "n", r.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
                        r.TryGetProperty("mult", out var mult) && mult.ValueKind == System.Text.Json.JsonValueKind.Number ? mult.GetInt32() : 0,
                        r.TryGetProperty("div", out var div) ? div.GetInt32() : 1, sum, r.TryGetProperty("ceil", out var ceil) && ceil.GetBoolean()));
                }

                groups.Add(new SheetGroup(g.GetProperty("id").GetString() ?? "", rows));
            }
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // no stat sheet: the card stays empty
        }

        return _sheet = groups;
    }

    /// <summary>A row's number: the frame's value, or the parts put together the way the game does (checked against the stat window of Aahz on 13 November 2026), without the unit.</summary>
    private static double SheetValue(SheetRow row, IReadOnlyDictionary<int, int> stats)
    {
        double V(int id) => stats.GetValueOrDefault(id);
        double value = row.Sum is null ? V(row.Id) : row.Sum.Sum(t => t.Weight * V(t.Id));
        if (row.Mult != 0)
        {
            value *= 1 + V(row.Mult) / 10000.0;
            value = row.Fmt == "n" ? (row.Ceil ? Math.Ceiling(value - 1e-9) : Math.Floor(value)) : value; // the game rounds HP and MP up and the others down (checked on one character)
        }

        return value / row.Div;
    }

    /// <summary>One of the totals on top of the stat window by its English name ("Accuracy"), as the game shows it; null when the values were never read.</summary>
    internal static double? StatTotal(string englishName, IReadOnlyDictionary<int, int>? stats) =>
        stats is { Count: > 0 } && Sheet().FirstOrDefault(g => g.Id == "total")?.Rows.FirstOrDefault(r => r.Names.GetValueOrDefault("en") == englishName) is { } row
            ? Math.Round(SheetValue(row, stats), MidpointRounding.AwayFromZero)
            : null;

    private static string SheetText(SheetRow row, double value) => row.Fmt == "p"
        ? (value / 100.0).ToString("0.#", CultureInfo.CurrentCulture) + " %"
        : Math.Round(value, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.CurrentCulture);

    private UIElement StatCell(string name, string shown)
    {
        var cell = new Grid { Margin = new Thickness(0, 0, 0, 3) };
        cell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = Text(name, 12.5, brush: Res("Brush.TextMuted"), margin: new Thickness(10, 0, 10, 0));
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.ToolTip = name;
        cell.Children.Add(text);
        TextBlock number = Text(shown, 12.5, FontWeights.SemiBold, margin: new Thickness(0, 0, 10, 0));
        Grid.SetColumn(number, 1);
        cell.Children.Add(number);
        return new Border { Background = Res("Brush.Control"), CornerRadius = new CornerRadius(3), Padding = new Thickness(0, 5, 0, 5), Margin = new Thickness(0, 0, 4, 0), Child = cell };
    }

    /// <summary>The character's stat sheet like the game's stat window: the totals on top, then the groups (fold open and shut), two values to a line; "only relevant" leaves out what is zero.</summary>
    private UIElement BuildStatSheet(IReadOnlyDictionary<int, int> stats)
    {
        string language = LocalizationManager.Instance.Language;
        var host = new StackPanel { Width = 640 };
        void Fill()
        {
            host.Children.Clear();
            var header = new Grid();
            header.Children.Add(Heading(Loc("Character.StatSheet")));
            var relevant = new CheckBox { Content = Loc("Character.StatRelevant"), IsChecked = _statsRelevantOnly, HorizontalAlignment = HorizontalAlignment.Right, Foreground = Res("Brush.TextMuted"), Margin = new Thickness(0, 0, 0, 8) };
            relevant.Click += (_, _) =>
            {
                _statsRelevantOnly = relevant.IsChecked == true;
                Fill();
            };
            header.Children.Add(relevant);
            host.Children.Add(header);
            foreach (SheetGroup group in Sheet())
            {
                var shown = new List<(string Name, string Value)>();
                foreach (SheetRow row in group.Rows)
                {
                    double value = SheetValue(row, stats);
                    if (value == 0 && _statsRelevantOnly)
                    {
                        continue;
                    }

                    shown.Add((row.Names.GetValueOrDefault(language) ?? row.Names.GetValueOrDefault("en") ?? "?", SheetText(row, value)));
                }

                if (shown.Count == 0)
                {
                    continue;
                }

                bool open = group.Id == "total" || !_statsClosed.Contains(group.Id);
                if (group.Id != "total")
                {
                    var bar = new Border { Background = Res("Brush.Control"), CornerRadius = new CornerRadius(3), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 10, 4, 6), Cursor = Cursors.Hand };
                    bar.Child = Text((open ? "\u25BE  " : "\u25B8  ") + Loc("Character.Stat." + group.Id), 12.5, FontWeights.Bold, Res("Brush.Accent"));
                    string id = group.Id;
                    bar.MouseLeftButtonUp += (_, _) =>
                    {
                        if (!_statsClosed.Remove(id))
                        {
                            _statsClosed.Add(id);
                        }

                        Fill();
                    };
                    host.Children.Add(bar);
                }

                if (!open)
                {
                    continue;
                }

                var grid = new UniformGrid { Columns = 2 };
                foreach ((string name, string value) in shown)
                {
                    grid.Children.Add(StatCell(name, value));
                }

                host.Children.Add(grid);
            }
        }

        Fill();
        return host;
    }

    /// <summary>True when the current theme has a light panel colour (the symbols are light grey line art and must be darkened there).</summary>
    private bool LightTheme() => Res("Brush.Panel") is SolidColorBrush panel && (0.299 * panel.Color.R + 0.587 * panel.Color.G + 0.114 * panel.Color.B) > 140;

    /// <summary>A symbol of the ring: the picture's shape filled with one colour (light grey, or the theme's text colour on light themes).</summary>
    private UIElement RingIcon(string key, bool lord, double size, Brush fill)
    {
        string file = (lord ? "lords_" : "") + (key == "con" ? "constitution" : key) + ".png";
        var rect = new System.Windows.Shapes.Rectangle { Width = size, Height = size, Fill = fill };
        if (Picture(AssetStore.Path("aion2", "stats", file)) is { } image)
        {
            rect.OpacityMask = new ImageBrush(image) { Stretch = Stretch.Uniform };
        }

        return rect;
    }

    /// <summary>The ring like the website's and the game's: ten Lords on a double circle (the first half a step left of the top,
    /// the value at the lower right of the symbol), the six main attributes as a hexagon inside it (Might on top) with big
    /// symbols, spokes and a star in the middle. Positioned on a canvas from the website's proportions (Lord radius 228,
    /// hexagon radius 112 of 600); the colours follow the theme.</summary>
    private UIElement BuildRing(Func<int, int> value)
    {
        const double Scale = RingSize / 600;
        double centre = RingSize / 2;
        bool light = LightTheme();
        Brush line = new SolidColorBrush(light ? Color.FromRgb(0x6D, 0x7F, 0x90) : Color.FromRgb(0x81, 0x96, 0xAA));
        Brush lineSoft = new SolidColorBrush(light ? Color.FromRgb(0x8D, 0x9C, 0xAB) : Color.FromRgb(0x55, 0x6B, 0x80));
        Brush iconFill = light ? Res("Brush.Text") : new SolidColorBrush(Color.FromRgb(0xB4, 0xBF, 0xCB));
        Brush mainName = new SolidColorBrush(light ? Color.FromRgb(0x07, 0x6F, 0x7B) : Color.FromRgb(0x3C, 0xE1, 0xF0));
        Brush panel = Res("Brush.Panel");
        Brush text = Res("Brush.Text");
        var canvas = new Canvas { Width = RingSize, Height = RingSize };

        // Soft glow in the middle.
        var glow = new System.Windows.Shapes.Ellipse
        {
            Width = RingSize, Height = RingSize,
            Fill = new RadialGradientBrush(light ? Color.FromRgb(0xE8, 0xED, 0xF2) : Color.FromRgb(0x2E, 0x45, 0x59), Colors.Transparent) { RadiusX = 0.62, RadiusY = 0.62 },
        };
        canvas.Children.Add(glow);

        void Circle(double radius, Brush stroke, double thickness, DoubleCollection? dash = null)
        {
            var circle = new System.Windows.Shapes.Ellipse { Width = 2 * radius * Scale, Height = 2 * radius * Scale, Stroke = stroke, StrokeThickness = thickness, StrokeDashArray = dash };
            Canvas.SetLeft(circle, centre - radius * Scale);
            Canvas.SetTop(circle, centre - radius * Scale);
            canvas.Children.Add(circle);
        }

        Circle(235, line, 2);
        Circle(220, line, 1.5);
        Circle(160, lineSoft, 1, new DoubleCollection { 3, 5 });

        // Spokes from the middle to the six main attributes.
        for (int i = 0; i < 6; i++)
        {
            double angle = -Math.PI / 2 + i * Math.PI / 3;
            canvas.Children.Add(new System.Windows.Shapes.Line
            {
                X1 = centre + Math.Cos(angle) * 30 * Scale, Y1 = centre + Math.Sin(angle) * 30 * Scale,
                X2 = centre + Math.Cos(angle) * 160 * Scale, Y2 = centre + Math.Sin(angle) * 160 * Scale,
                Stroke = lineSoft, StrokeThickness = 1, Opacity = 0.7,
            });
        }

        // The star in the middle.
        double core = 27 * Scale;
        var star = new System.Windows.Shapes.Ellipse
        {
            Width = core, Height = core,
            Fill = new RadialGradientBrush { GradientStops = { new GradientStop(Colors.White, 0.18), new GradientStop(Color.FromRgb(0x6F, 0x9B, 0xD0), 0.2) } },
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Color.FromRgb(0x6F, 0x9B, 0xD0), BlurRadius = 14, ShadowDepth = 0, Opacity = 0.8 },
        };
        Canvas.SetLeft(star, centre - core / 2);
        Canvas.SetTop(star, centre - core / 2);
        canvas.Children.Add(star);

        // Places a node so that the point (anchor = share of the height) sits on the circle.
        void Place(UIElement node, double width, double height, double index, int count, double radius, double anchor = 0.5)
        {
            double angle = -Math.PI / 2 + index * 2 * Math.PI / count;
            Canvas.SetLeft(node, centre + Math.Cos(angle) * radius * Scale - width / 2);
            Canvas.SetTop(node, centre + Math.Sin(angle) * radius * Scale - height * anchor);
            canvas.Children.Add(node);
        }

        const double LordIcon = 54;
        for (int i = 0; i < Lords.Length; i++)
        {
            (string key, int id) = Lords[i];
            var stack = new Grid { Width = 84, Height = 76, ToolTip = $"{Loc("Character.Attr." + key)} [{Loc("Character.Lord." + key)}]\n{AttributeSources(id, value(id))}" };
            stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(LordIcon) });
            stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var icon = new Grid { Width = LordIcon, Height = LordIcon, VerticalAlignment = VerticalAlignment.Top };
            icon.Children.Add(new System.Windows.Shapes.Ellipse { Fill = panel });
            icon.Children.Add(RingIcon(key, true, LordIcon, iconFill));
            icon.Children.Add(new Border
            {
                Background = panel,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(3, 0, 3, 0),
                Margin = new Thickness(0, 0, -20, 4),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = value(id).ToString(CultureInfo.CurrentCulture), FontSize = 15, FontWeight = FontWeights.Bold, Foreground = text },
            });
            stack.Children.Add(icon);
            TextBlock label = Text(Loc("Character.Attr." + key), 10.5, FontWeights.Bold, text);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetRow(label, 1);
            stack.Children.Add(label);
            Place(stack, 84, 76, i - 0.5, Lords.Length, 228, LordIcon / 2 / 76);
        }

        // the six main attributes in the style of the outer ring: the symbol on a dark disc, the number in a dark badge at its lower right, the name below in bold white
        const double MainIcon = 50;
        for (int i = 0; i < MainAttributes.Length; i++)
        {
            (string key, int id) = MainAttributes[i];
            var stack = new Grid { Width = 84, Height = 72, ToolTip = Loc("Character.Attr." + key) + "\n" + AttributeSources(id, value(id)) };
            stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(MainIcon) });
            stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var icon = new Grid { Width = MainIcon, Height = MainIcon, VerticalAlignment = VerticalAlignment.Top };
            icon.Children.Add(new System.Windows.Shapes.Ellipse { Fill = panel });
            icon.Children.Add(RingIcon(key, false, MainIcon, iconFill));
            icon.Children.Add(new Border
            {
                Background = panel,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(3, 0, 3, 0),
                Margin = new Thickness(0, 0, -20, 4),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = value(id).ToString(CultureInfo.CurrentCulture), FontSize = 15, FontWeight = FontWeights.Bold, Foreground = text },
            });
            stack.Children.Add(icon);
            TextBlock label = Text(Loc("Character.Attr." + key), 10.5, FontWeights.Bold, text);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetRow(label, 1);
            stack.Children.Add(label);
            Place(stack, 84, 72, i, MainAttributes.Length, 112, MainIcon / 2 / 72);
        }

        return canvas;
    }

    private static string FingerprintOf(int serverId) =>
        "aion2:" + System.Text.RegularExpressions.Regex.Replace(Aion2Servers.NameOf(serverId).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    /// <summary>Fetches the portrait once per character and session - (what the website holds for the character can always be read; the restricted mode excepted), never in the headless picture modes. Errors leave the tab without it.</summary>
    private void StartPortraitLoad(string name, int serverId)
    {
        if (AppCore.Headless || PrivacyConsent.Restricted || serverId <= 0 || string.IsNullOrEmpty(name))
        {
            return;
        }

        string key = serverId + "/" + name;
        if (_portraits.ContainsKey(key) || _portraitAsked.Contains(key) || !MeterSettings.Load().AutoUploadProfile)
        {
            return;
        }

        _portraitAsked.Add(key);
        string fingerprint = FingerprintOf(serverId);
        _ = Task.Run(async () =>
        {
            string? file = await Upload.PortraitClient.GetAsync(name, fingerprint);
            if (file is null)
            {
                return;
            }

            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(file, UriKind.Absolute);
                image.EndInit();
                image.Freeze();
                await Dispatcher.BeginInvoke(new Action(() =>
                {
                    _portraits[key] = image;
                    Render();
                }));
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or TaskCanceledException)
            {
                // no portrait
            }
        });
    }

    // ---------------------------------------------------------------- equipment

    private static Color GradeColor(int grade) => GradeColors.GetValueOrDefault(grade, GradeColors[1]);

    private UIElement BuildEquipment(IReadOnlyList<GearRow> gear, string className, double average)
    {
        static int Rank(string[] order, GearRow g)
        {
            int index = Array.IndexOf(order, g.Info?.Slot ?? "");
            return index < 0 ? 99 : index;
        }

        var armor = gear.Where(g => ArmorSlots.Contains(g.Info?.Slot ?? "")).OrderBy(g => Rank(ArmorSlots, g)).ThenBy(g => g.Item.SlotIndex).ToList();
        var accessories = gear.Where(g => AccessorySlots.Contains(g.Info?.Slot ?? "")).OrderBy(g => Rank(AccessorySlots, g)).ThenBy(g => g.Item.SlotIndex).ToList();
        var other = gear.Except(armor).Except(accessories).ToList();

        var doll = new Grid();
        doll.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        doll.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        doll.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        UIElement left = SlotColumn(armor);
        UIElement middle = BuildCenter(className, average);
        UIElement right = SlotColumn(accessories);
        Grid.SetColumn(left, 0);
        Grid.SetColumn(middle, 1);
        Grid.SetColumn(right, 2);
        middle.SetValue(FrameworkElement.MarginProperty, new Thickness(22, 0, 22, 0));
        doll.Children.Add(left);
        doll.Children.Add(middle);
        doll.Children.Add(right);

        var page = new StackPanel();
        page.Children.Add(doll);
        if (other.Count > 0)
        {
            var wrap = new UniformGrid { Columns = 3, Margin = new Thickness(0, 12, 0, 0) };
            foreach (GearRow g in other)
            {
                UIElement slot = GearSlot(g);
                slot.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 10));
                wrap.Children.Add(slot);
            }

            page.Children.Add(wrap);
        }

        return page;
    }

    /// <summary>
    /// The arcana tab. With the login list (own character) every piece shows what the game's window shows: the level and the experience
    /// towards the next, the god stat, the four skill bonuses; above them the set effect and the god values, and a last tile adds the
    /// skill bonuses of all pieces up. Without those details (a character seen through the server) it stays the plain grid of tiles.
    /// </summary>
    private UIElement BuildArcana(IReadOnlyList<GearRow> arcana, IReadOnlyList<GearRow> gear, IReadOnlyList<Aion2SkillEntry> skills)
    {
        if (arcana.All(a => a.Item.Arcana is null))
        {
            var plain = new UniformGrid { Columns = 3 };
            foreach (GearRow g in arcana)
            {
                UIElement slot = GearSlot(g);
                slot.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 10));
                plain.Children.Add(slot);
            }

            return plain;
        }

        string language = LocalizationManager.Instance.Language;
        var gearBonus = gear.Where(g => g.Info?.Slot != "Arcana").SelectMany(g => g.Item.SkillBonuses ?? Array.Empty<Aion2SkillBonus>())
            .GroupBy(b => b.SkillId).ToDictionary(g => g.Key, g => g.Sum(b => b.Level));
        var arcanaBonus = arcana.SelectMany(a => a.Item.Arcana?.SkillBonuses ?? Array.Empty<Aion2SkillBonus>())
            .GroupBy(b => b.SkillId).ToDictionary(g => g.Key, g => g.Sum(b => b.Level));
        var known = skills.ToDictionary(k => k.SkillId, k => k);

        // what the tooltip of a skill says: the final level and where it comes from (the game's levels: trained + equipment + arcana + other sources);
        // without the skill list only the two parts known from the pieces
        string SkillTip(int skillId)
        {
            string tip = Aion2SkillNames.Display(Aion2SkillNames.NameOf(skillId));
            int fromGear = gearBonus.GetValueOrDefault(skillId);
            int fromArcana = arcanaBonus.GetValueOrDefault(skillId);
            if (known.TryGetValue(skillId, out Aion2SkillEntry? entry))
            {
                tip += "\n" + string.Format(Loc("Arcana.TipTotal"), entry.Level) + "\n" + string.Format(Loc("Arcana.TipBase"), entry.BaseLevel);
            }

            tip += "\n" + string.Format(Loc("Arcana.TipGear"), fromGear) + "\n" + string.Format(Loc("Arcana.TipArcana"), fromArcana);
            if (known.TryGetValue(skillId, out entry) && entry.Level - entry.BaseLevel - fromGear - fromArcana is > 0 and int other)
            {
                tip += "\n" + string.Format(Loc("Arcana.TipOther"), other);
            }

            return tip;
        }

        UIElement SkillRow(int skillId, int level)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 5), Background = Brushes.Transparent, ToolTip = SkillTip(skillId) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock name = Text(Aion2SkillNames.Display(Aion2SkillNames.NameOf(skillId)), 12.5, brush: Solid(Color.FromRgb(0x6F, 0xE3, 0xF0)));
            name.TextDecorations = TextDecorations.Underline;
            Grid.SetColumn(name, 0);
            TextBlock value = Text($"Lv +{level}", 12.5, level >= 3 ? FontWeights.Bold : FontWeights.Normal, level >= 3 ? Solid(Color.FromRgb(0xFF, 0xD6, 0x6B)) : Res("Brush.TextMuted"), new Thickness(8, 0, 0, 0));
            Grid.SetColumn(value, 1);
            row.Children.Add(name);
            row.Children.Add(value);
            return row;
        }

        UIElement PieceCard(GearRow g)
        {
            Aion2ArcanaDetails? d = g.Item.Arcana;
            Aion2ItemInfo? info = g.Info;
            Color color = GradeColor(info?.Grade ?? 1);
            string name = info?.Name ?? $"Item {g.Item.ItemId}";
            var stack = new StackPanel();

            var head = new Grid { Height = 56 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            FrameworkElement icon = IconTile(Aion2Artwork.ItemIconPath(g.Item.ItemId), name, color, 56, g.Item.Enchant > 0 ? EnchantBadge(g.Item.Enchant, g.Info?.Grade ?? 0) : null);
            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            titles.Children.Add(Text(name, 13, FontWeights.SemiBold, wrap: TextWrapping.Wrap));
            titles.Children.Add(Text(info is { ItemLevel: > 0 } ? $"{info.Slot} \u00B7 IL {info.ItemLevel}" : info?.Slot ?? "", 11.5, brush: Res("Brush.TextMuted")));
            Grid.SetColumn(titles, 1);
            head.Children.Add(icon);
            head.Children.Add(titles);
            stack.Children.Add(head);

            if (d is not null)
            {
                // experience towards the next level; the limit comes from the game's table (none for the other card types)
                int? limit = Aion2ArcanaCatalog.ExpToNext(g.Item.ItemId, info?.Grade ?? 0, g.Item.Enchant);
                bool maxed = limit is null && Aion2ArcanaCatalog.IsBaseCard(g.Item.ItemId) && info is { Grade: >= 1 and <= 4 } && Aion2ArcanaCatalog.ExpToNext(g.Item.ItemId, info.Grade, Math.Max(0, g.Item.Enchant - 1)) is not null;
                var expLine = new Grid { Margin = new Thickness(0, 12, 0, 0) };
                expLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                expLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                expLine.Children.Add(Text(Loc("Arcana.Reinforcement"), 11.5, brush: Res("Brush.TextMuted")));
                string amount = maxed ? Loc("Arcana.Max") : limit is { } cap ? $"{d.EnchantExp.ToString("N0", CultureInfo.CurrentCulture)} / {cap.ToString("N0", CultureInfo.CurrentCulture)}" : d.EnchantExp.ToString("N0", CultureInfo.CurrentCulture);
                TextBlock amountText = Text(amount, 11.5, FontWeights.SemiBold, margin: new Thickness(8, 0, 0, 0));
                Grid.SetColumn(amountText, 1);
                expLine.Children.Add(amountText);
                stack.Children.Add(expLine);
                if (limit is { } total && total > 0)
                {
                    double fraction = Math.Clamp((double)d.EnchantExp / total, 0, 1);
                    var bar = new Grid { Height = 5, Margin = new Thickness(0, 4, 0, 0) };
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(fraction, 0.0001), GridUnitType.Star) });
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - fraction, 0.0001), GridUnitType.Star) });
                    bar.Children.Add(new Border { Background = Solid(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), CornerRadius = new CornerRadius(2.5), Opacity = 1 });
                    Grid.SetColumnSpan(bar.Children[0], 2);
                    var fill = new Border { Background = Solid(Color.FromRgb(0xF0, 0xB0, 0x30)), CornerRadius = new CornerRadius(2.5) };
                    bar.Children.Add(fill);
                    stack.Children.Add(bar);
                }

                List<Aion2GodStat> godList = d.Gods.ToList();
                for (int godAt = 0; godAt < godList.Count; godAt++)
                {
                    Aion2GodStat godStat = godList[godAt];
                    bool firstGod = godAt == 0, lastGod = godAt == godList.Count - 1;
                    var lord = Lords.FirstOrDefault(l => l.Id == godStat.Id);
                    if (lord.Key is not null)
                    {
                        var god = new Grid();
                        god.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        god.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
                        label.Inlines.Add(new System.Windows.Documents.Run(Loc("Character.Attr." + lord.Key)) { FontWeight = FontWeights.SemiBold, FontSize = 13 });
                        label.Inlines.Add(new System.Windows.Documents.Run($" [{Loc("Character.Lord." + lord.Key)}]") { Foreground = Res("Brush.TextMuted"), FontSize = 11.5 });
                        label.Foreground = Res("Brush.Text");
                        TextBlock value = Text(godStat.Value.ToString(CultureInfo.CurrentCulture), 13, FontWeights.SemiBold);
                        Grid.SetColumn(value, 1);
                        god.Children.Add(label);
                        god.Children.Add(value);
                        stack.Children.Add(new Border
                        {
                            BorderBrush = Res("Brush.Border"),
                            BorderThickness = new Thickness(0, firstGod ? 1 : 0, 0, 1),
                            Padding = new Thickness(0, 7, 0, 7),
                            Margin = new Thickness(0, firstGod ? 12 : 0, 0, lastGod ? 10 : 0),
                            Child = god,
                        });
                    }
                }

                foreach (Aion2SkillBonus bonus in d.SkillBonuses)
                {
                    stack.Children.Add(SkillRow(bonus.SkillId, bonus.Level));
                }
            }

            Color panel = PanelColor;
            return new Border
            {
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 10, 10),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                BorderBrush = Solid(Blend(color, ((SolidColorBrush)Res("Brush.Border")).Color, 0.65)),
                Background = new LinearGradientBrush(Blend(color, panel, 0.24), Blend(color, panel, 0.07), 0),
                ToolTip = $"{name}{(g.Item.Enchant > 0 ? $" +{g.Item.Enchant}" : "")}",
                Child = stack,
            };
        }

        var page = new StackPanel();

        // set effect (one card per set the pieces belong to) and the god values of the five pieces
        var topRow = new Grid { Margin = new Thickness(0, 0, 10, 10) };
        var sets = arcana.GroupBy(a => Aion2ArcanaCatalog.SetOf(a.Item.ItemId)).Select(g => (Set: Aion2ArcanaCatalog.SetFor(g.First().Item.ItemId), Count: g.Count())).Where(x => x.Set is not null).ToList();
        int topColumns = 0;
        if (sets.Count > 0)
        {
            var setStack = new StackPanel();
            foreach ((Aion2ArcanaSet? set, int count) in sets)
            {
                Color green = Color.FromRgb(0x2F, 0xC5, 0x8B);
                var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
                title.Children.Add(Text(Aion2ArcanaCatalog.Pick(set!.Name, language), 15, FontWeights.Bold, Solid(green)));
                title.Children.Add(new Border
                {
                    Margin = new Thickness(10, 0, 0, 0),
                    Padding = new Thickness(9, 0, 9, 0),
                    CornerRadius = new CornerRadius(9),
                    BorderThickness = new Thickness(1),
                    BorderBrush = Solid(green),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = Text($"{count} / {arcana.Count}", 11.5, FontWeights.SemiBold, Solid(green)),
                });
                setStack.Children.Add(title);
                foreach (Aion2ArcanaSetEffect effect in set.Effects)
                {
                    bool active = count >= effect.Pieces;
                    var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5), Opacity = active ? 1 : 0.5 };
                    line.Children.Add(new Border
                    {
                        Width = 20, Height = 20, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = Solid(green),
                        Margin = new Thickness(0, 0, 8, 0),
                        Child = Centered(Text(effect.Pieces.ToString(CultureInfo.InvariantCulture), 11.5, FontWeights.SemiBold, Solid(green))),
                    });
                    line.Children.Add(Text(Aion2ArcanaCatalog.Pick(effect.Text, language), 12.5));
                    setStack.Children.Add(line);
                }
            }

            Border setCard = Card(setStack, new Thickness(14), new Thickness(0, 0, 10, 0));
            setCard.BorderBrush = Solid(Color.FromRgb(0x1F, 0x9D, 0x6B));
            setCard.Background = new LinearGradientBrush(Color.FromArgb(0x38, 0x1F, 0x9D, 0x6B), Color.FromArgb(0x0C, 0x1F, 0x9D, 0x6B), 0);
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(setCard, topColumns++);
            topRow.Children.Add(setCard);
        }

        var gods = new UniformGrid { Rows = 1 };
        foreach ((GearRow g, Aion2GodStat godStat) in arcana.Where(r => r.Item.Arcana is not null).SelectMany(r => r.Item.Arcana!.Gods.Select(x => (r, x))))
        {
            var lord = Lords.FirstOrDefault(l => l.Id == godStat.Id);
            if (lord.Key is null || g.Item.Arcana is null)
            {
                continue;
            }

            var cell = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, ToolTip = $"{Loc("Character.Attr." + lord.Key)} [{Loc("Character.Lord." + lord.Key)}]" };
            // symbol, value and name all on the middle line of the cell
            var icon = (FrameworkElement)AttrIcon(lord.Key, true, 34);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(icon);
            TextBlock value = Text(godStat.Value.ToString(CultureInfo.CurrentCulture), 15, FontWeights.Bold, margin: new Thickness(0, 4, 0, 0));
            value.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(value);
            TextBlock caption = Text(Loc("Character.Attr." + lord.Key), 11, brush: Res("Brush.TextMuted"));
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(caption);
            gods.Children.Add(cell);
        }

        if (gods.Children.Count > 0)
        {
            var godStack = new StackPanel();
            godStack.Children.Add(Heading(Loc("Character.AttrLords")));
            godStack.Children.Add(gods);
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border godCard = Card(godStack);
            Grid.SetColumn(godCard, topColumns++);
            topRow.Children.Add(godCard);
        }

        if (topColumns > 0)
        {
            page.Children.Add(topRow);
        }

        // the pieces, three to a row; the sum of all their skill bonuses is a column of its own on the right
        var wrap = new Grid();
        for (int c = 0; c < 3; c++)
        {
            wrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (int r = 0; r < (arcana.Count + 2) / 3; r++)
        {
            wrap.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (int i = 0; i < arcana.Count; i++)
        {
            UIElement card = PieceCard(arcana[i]);
            Grid.SetRow(card, i / 3);
            Grid.SetColumn(card, i % 3);
            wrap.Children.Add(card);
        }

        var sum = arcanaBonus.OrderByDescending(kv => kv.Value).ThenBy(kv => Aion2SkillNames.Display(Aion2SkillNames.NameOf(kv.Key)), StringComparer.CurrentCultureIgnoreCase).ToList();
        if (sum.Count > 0)
        {
            wrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
            var sumStack = new StackPanel();
            sumStack.Children.Add(Heading(Loc("Arcana.SkillSum")));
            foreach ((int skillId, int level) in sum)
            {
                sumStack.Children.Add(SkillRow(skillId, level));
            }

            Border sumCard = Card(sumStack, new Thickness(12), new Thickness(0, 0, 10, 10));
            Grid.SetColumn(sumCard, 3);
            Grid.SetRowSpan(sumCard, Math.Max(1, wrap.RowDefinitions.Count));
            wrap.Children.Add(sumCard);
        }

        page.Children.Add(wrap);
        return page;
    }

    private static readonly Dictionary<string, string> PetGlyphs = new()
    {
        ["cognia"] = "M30,40 l6,-10 8,6 8,-6 6,10 -6,14 H36 z",
        ["fera"] = "M44,28 l14,26 H30 z",
        ["natura"] = "M32,44 a12,12 0 1 0 24,0 a12,12 0 1 0 -24,0 z",
        ["varia"] = "M44,28 a16,16 0 1 0 0,32 a12,12 0 1 1 0,-24 z",
        ["specia"] = "M44,26 l6,14 14,4 -14,4 -6,14 -6,-14 -14,-4 14,-4 z",
    };

    /// <summary>One species' pet circle: a disc with the species' glyph, one dot per effect place coloured by its quality
    /// (dark while not unlocked), and the level underneath. The right side of the ring stays open, like the game's.</summary>
    private UIElement PetCircle(Aion2Pet pet, string key)
    {
        var canvas = new Canvas { Width = 88, Height = 88 };
        canvas.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 84, Height = 84, Fill = Res("Brush.Control"), Stroke = Res("Brush.Border"), StrokeThickness = 1,
        });
        Canvas.SetLeft(canvas.Children[0], 2);
        Canvas.SetTop(canvas.Children[0], 2);
        if (PetGlyphs.TryGetValue(key, out string? glyph))
        {
            canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(glyph), Fill = Res("Brush.TextMuted") });
        }

        Color[] quality =
        {
            Colors.Transparent, Color.FromRgb(0xD9, 0xDD, 0xE0), Color.FromRgb(0x5B, 0xD3, 0x6B),
            Color.FromRgb(0x4A, 0xA8, 0xFF), Color.FromRgb(0xFF, 0xC9, 0x4D), Color.FromRgb(0xFF, 0x8A, 0x3D),
        };
        int places = Math.Max(9, pet.Kinds.Count);
        for (int i = 0; i < places; i++)
        {
            int kind = i < pet.Kinds.Count ? pet.Kinds[i] : 0;
            double angle = (double)i / 12 * Math.PI * 2 - Math.PI / 2 - 0.4;
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 8.4, Height = 8.4,
                Fill = kind is >= 1 and <= 5 ? Solid(quality[kind]) : Res("Brush.Border"),
            };
            Canvas.SetLeft(dot, 44 - 34 * Math.Cos(angle) - 4.2);
            Canvas.SetTop(dot, 44 + 34 * Math.Sin(angle) - 4.2);
            canvas.Children.Add(dot);
        }

        var box = new Viewbox { Width = 96, Height = 96, Child = canvas };
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 14, 10) };
        stack.Children.Add(box);
        stack.Children.Add(new TextBlock
        {
            Text = $"Level {pet.Level}", FontSize = 12, Foreground = Res("Brush.TextMuted"), HorizontalAlignment = HorizontalAlignment.Center,
        });
        return stack;
    }

    private UIElement SlotColumn(IReadOnlyList<GearRow> rows)
    {
        var column = new StackPanel();
        foreach (GearRow g in rows)
        {
            UIElement slot = GearSlot(g);
            slot.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 10));
            column.Children.Add(slot);
        }

        return column;
    }

    private UIElement BuildCenter(string className, double average)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        UIElement emblem = Picture(Aion2Artwork.ClassEmblemPath(className)) is { } image
            ? new Image { Source = image, Stretch = Stretch.Uniform, Margin = new Thickness(10) }
            : Text(className.Length >= 2 ? className[..2].ToUpperInvariant() : "?", 30, FontWeights.ExtraBold, Solid(Gold));
        stack.Children.Add(new Border
        {
            Width = 110,
            Height = 140,
            CornerRadius = new CornerRadius(55, 55, 16, 16),
            BorderBrush = Solid(Gold),
            BorderThickness = new Thickness(2),
            Background = Res("Brush.Control"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = emblem is TextBlock tb ? Centered(tb) : emblem,
        });
        stack.Children.Add(Text(average > 0 ? average.ToString("F1", CultureInfo.CurrentCulture) : "-", 36, FontWeights.Bold, Solid(Gold), new Thickness(0, 12, 0, 0)));
        stack.Children.Add(Text("Avg item level", 12, brush: Res("Brush.TextMuted")));
        stack.Children.Add(Text("Hover an item for details", 10.5, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 4, 0, 0)));
        return new Border
        {
            Padding = new Thickness(12, 22, 12, 22),
            VerticalAlignment = VerticalAlignment.Top,
            BorderBrush = Res("Brush.Border"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Background = new RadialGradientBrush(Color.FromArgb(0x24, Gold.R, Gold.G, Gold.B), Colors.Transparent) { Center = new Point(0.5, 0.3), GradientOrigin = new Point(0.5, 0.3), RadiusX = 0.8, RadiusY = 0.7 },
            Child = stack,
        };
    }

    private static UIElement Centered(TextBlock text)
    {
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.VerticalAlignment = VerticalAlignment.Center;
        return text;
    }

    private UIElement GearSlot(GearRow g)
    {
        Aion2ItemInfo? info = g.Info;
        Color color = GradeColor(info?.Grade ?? 1);
        string name = info?.Name ?? $"Item {g.Item.ItemId}";

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        FrameworkElement icon = IconTile(Aion2Artwork.ItemIconPath(g.Item.ItemId), name, color, 56, g.Item.Enchant > 0 ? EnchantBadge(g.Item.Enchant, g.Info?.Grade ?? 0) : null);
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        text.Children.Add(Text(name, 13, FontWeights.SemiBold, wrap: TextWrapping.Wrap));
        string slotName = info?.Slot is { Length: > 0 } s ? s : $"#{g.Item.SlotIndex}";
        text.Children.Add(Text(info is { ItemLevel: > 0 } ? $"{slotName} · IL {info.ItemLevel}{ItemLevelBonus(g.Item, info)}" : slotName, 11.5, brush: Res("Brush.TextMuted")));
        if (info is { Grade: >= 4, Tier: > 0 })
        {
            text.Children.Add(new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 3, 0, 0),
                Padding = new Thickness(7, 0, 7, 0),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                BorderBrush = Solid(Color.FromArgb(0x99, color.R, color.G, color.B)),
                Child = Text($"{GradeNames[Math.Clamp(info.Grade, 0, GradeNames.Length - 1)]} Tier {info.Tier}", 10.5, FontWeights.SemiBold, Solid(color)),
            });
        }

        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        Color panel = PanelColor;
        var background = new LinearGradientBrush(Blend(color, panel, 0.24), Blend(color, panel, 0.07), 0);
        var slot = new Border
        {
            Padding = new Thickness(6, 6, 10, 6),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            BorderBrush = Solid(Blend(color, ((SolidColorBrush)Res("Brush.Border")).Color, 0.65)),
            Background = background,
            Child = grid,
        };
        slot.ToolTip = ItemTooltip(g, name, info);
        return slot;
    }


    private static string StatValueText(int statId, long value, bool percent)
    {
        if (!percent)
        {
            return (value > 0 ? "+" : "") + value.ToString("N0", CultureInfo.CurrentCulture);
        }

        string text = (value / 100.0).ToString("0.#", CultureInfo.CurrentCulture);
        return (value > 0 ? "+" : "") + text + " %";
    }

    /// <summary>The bonus the game shows behind the item level, " (+42)": what the entry carries as the shown level minus the piece's own level; empty when it was not read.</summary>
    private static string ItemLevelBonus(Aion2EquippedItem item, Aion2ItemInfo info) => item.ItemLevel > info.ItemLevel ? $" (+{item.ItemLevel - info.ItemLevel})" : "";

    /// <summary>The tooltip of a worn piece, as on the website: name with enchant, grade, item level, then the rolled stats with the skill bonuses, the stones and the god stone.</summary>
    private UIElement ItemTooltip(GearRow g, string name, Aion2ItemInfo? info)
    {
        string language = LocalizationManager.Instance.Language;
        var tip = new StackPanel { MaxWidth = 340 };
        int stage = ZenitStage(g.Item.Enchant, info?.Grade ?? 0);
        tip.Children.Add(new TextBlock { Text = $"{name}{(g.Item.Enchant > 0 ? $" +{(stage > 0 ? PlainCap(info?.Grade ?? 0) : g.Item.Enchant)}" : "")}", FontWeight = FontWeights.SemiBold, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        var sub = new List<string>();
        if (stage > 0)
        {
            sub.Add($"Amplify stage {stage}");
        }

        if (info is not null)
        {
            sub.Add($"{GradeNames[Math.Clamp(info.Grade, 0, GradeNames.Length - 1)]}{(info.Tier > 0 ? $" \u00B7 Tier {info.Tier}" : "")}  {info.Slot}");
            if (info.ItemLevel > 0)
            {
                sub.Add($"Item level {info.ItemLevel}{ItemLevelBonus(g.Item, info)}");
            }
        }

        foreach (string line in sub)
        {
            tip.Children.Add(new TextBlock { Text = line, Foreground = Res("Brush.TextMuted") });
        }

        static Grid Row(string left, string right, Brush? leftBrush = null)
        {
            var row = new Grid { Margin = new Thickness(0, 1, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var l = new TextBlock { Text = left, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 14, 0) };
            if (leftBrush is not null)
            {
                l.Foreground = leftBrush;
            }

            row.Children.Add(l);
            var r = new TextBlock { Text = right, FontWeight = FontWeights.SemiBold };
            Grid.SetColumn(r, 1);
            row.Children.Add(r);
            return row;
        }

        Border Section(string title)
        {
            tip.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Res("Brush.TextMuted"), Margin = new Thickness(0, 8, 0, 2) });
            return new Border();
        }

        var stats = g.Item.Stats ?? Array.Empty<Aion2RolledStat>();
        var bonuses = g.Item.SkillBonuses ?? Array.Empty<Aion2SkillBonus>();
        if (stats.Count > 0 || bonuses.Count > 0)
        {
            Section("Rolled stats");
            foreach (Aion2RolledStat rolled in stats)
            {
                (string statName, bool percent) = Aion2Artwork.SpeciesStat(rolled.StatId, language);
                tip.Children.Add(Row(statName, StatValueText(rolled.StatId, rolled.Value, percent)));
            }

            foreach (Aion2SkillBonus bonus in bonuses)
            {
                tip.Children.Add(Row(Aion2SkillNames.Display(Aion2SkillNames.NameOf(bonus.SkillId)), $"Lv +{bonus.Level}", Solid(Color.FromRgb(0xFF, 0xD6, 0x6B))));
            }
        }

        if (g.Item.Stones is { Count: > 0 } stones)
        {
            Section("Stones");
            foreach (Aion2Stone stone in stones)
            {
                if (stone.StatId <= 0)
                {
                    tip.Children.Add(new TextBlock { Text = "empty", Opacity = 0.5, Margin = new Thickness(0, 1, 0, 0) });
                    continue;
                }

                Color tier = stone.Tier switch { 4 => Color.FromRgb(0xF0, 0xB8, 0x40), 3 => Color.FromRgb(0xB5, 0x7B, 0xFF), 2 => Color.FromRgb(0x5B, 0xA8, 0xFF), _ => Color.FromRgb(0xCC, 0xCC, 0xCC) };
                tip.Children.Add(new TextBlock { Text = Aion2Artwork.SpeciesStat(stone.StatId, language).Name, Foreground = Solid(tier), Margin = new Thickness(0, 1, 0, 0) });
            }
        }

        if (g.Item.GodstoneId > 0 && Aion2ItemCatalog.Find(g.Item.GodstoneId) is { } god)
        {
            Section("God stone");
            tip.Children.Add(new TextBlock { Text = god.Name, TextWrapping = TextWrapping.Wrap });
        }

        return tip;
    }

    // ---------------------------------------------------------------- skills

    private int _presetShown; // 0 = the active preset

    /// <summary>The preset chips of the skills tab (the game keeps up to three; the others are known from when they were last active).</summary>
    private UIElement? BuildPresetChips(IReadOnlyList<Aion2PresetInfo> presets, int shown)
    {
        if (presets.Count < 2)
        {
            return null;
        }

        var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (Aion2PresetInfo preset in presets.OrderBy(x => x.Index))
        {
            bool active = preset.Index == shown;
            var chip = new Border
            {
                Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 0), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
                Cursor = Cursors.Hand, Background = Res(active ? "Brush.ControlRaised" : "Brush.Control"), BorderBrush = Res(active ? "Brush.Accent" : "Brush.Border"),
                ToolTip = preset.Active ? "Active in the game" : $"Last seen {preset.SeenAt.ToLocalTime():yyyy-MM-dd HH:mm}",
                Child = Text($"Preset {preset.Index}{(preset.Active ? " \u2022" : "")}", 12.5, FontWeights.SemiBold, Res(active ? "Brush.Text" : "Brush.TextSubtle")),
            };
            int index = preset.Index;
            chip.MouseLeftButtonDown += (_, _) =>
            {
                _presetShown = index;
                Render();
            };
            wrap.Children.Add(chip);
        }

        return wrap;
    }

    private UIElement BuildSkills(IReadOnlyList<Aion2SkillEntry> skills, IReadOnlyList<Aion2PresetInfo>? presets = null)
    {
        UIElement? chips = null;
        if (presets is { Count: > 1 })
        {
            int shown = presets.Any(x => x.Index == _presetShown) ? _presetShown : presets.First(x => x.Active || presets.All(y => !y.Active)).Index;
            chips = BuildPresetChips(presets, shown);
            skills = presets.First(x => x.Index == shown).Skills.Where(k => k.SkillId % 10000 == 0).ToList();
        }

        bool hasBar = skills.Any(s => s.Equipped);
        var active = skills.Where(s => !Aion2Artwork.IsPassive(s.SkillId) && !s.Stigma && (!hasBar || s.Equipped));
        // Ids like 11000000 are the class's weapon-equip entry, not a skill the player trains.
        var passive = skills.Where(s => Aion2Artwork.IsPassive(s.SkillId) && s.SkillId % 1000000 != 0);
        var stigma = skills.Where(s => s.Stigma);

        var blocks = new List<UIElement>
        {
            SkillBlock("Active", Color.FromRgb(0xF0, 0xA0, 0x30), active),
            SkillBlock("Passive", Color.FromRgb(0x3F, 0xCF, 0x55), passive),
        };
        if (skills.Any(s => s.Stigma))
        {
            blocks.Add(SkillBlock("Stigma", Color.FromRgb(0xF0, 0xA0, 0x30), stigma));
        }

        var grid = new Grid();
        for (int i = 0; i < blocks.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (blocks[i] is FrameworkElement element)
            {
                element.Margin = new Thickness(i == 0 ? 0 : 8, 0, i == blocks.Count - 1 ? 0 : 8, 0);
            }

            Grid.SetColumn(blocks[i], i);
            grid.Children.Add(blocks[i]);
        }

        var page = new StackPanel();
        if (chips is not null)
        {
            page.Children.Add(chips);
        }

        page.Children.Add(grid);
        var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        legend.Children.Add(Text("Lv = skill level;", 11, brush: Res("Brush.TextMuted")));
        legend.Children.Add(Text("  gold = includes a bonus (Daevanion, gear)", 11, brush: Solid(Color.FromRgb(0xFF, 0xD6, 0x6B))));
        page.Children.Add(legend);
        return page;
    }


    // ---------------------------------------------------------------- skill stones (specialisations)

    private static Dictionary<string, string[]>? _specTexts;
    private static string? _specLanguage;

    /// <summary>What the specialisation stones of a skill do (the five of an active skill; the four effects of a stigma), in the game's language.</summary>
    private static string[]? SpecTexts(int skillId)
    {
        string lang = Aion2SkillNames.Language;
        if (_specTexts is null || _specLanguage != lang)
        {
            _specLanguage = lang;
            _specTexts = new();
            foreach (string l in new[] { lang, "en" })
            {
                string file = AssetStore.Path("aion2", "skills", "spec", l + ".json");
                if (File.Exists(file))
                {
                    try
                    {
                        _specTexts = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(file)) ?? new();
                        break;
                    }
                    catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
                    {
                    }
                }
            }
        }

        return _specTexts.GetValueOrDefault(skillId.ToString(CultureInfo.InvariantCulture));
    }

    private BitmapImage? StoneImage(int number)
    {
        string? cls = Aion2SkillNames.ClassFromCode(_directory.LocalCharacter?.ClassCode ?? 0)?.ToLowerInvariant().Replace(" ", "");
        foreach (string dir in new[] { cls ?? "", "" })
        {
            string path = dir.Length > 0 ? AssetStore.Path("aion2", "stones", dir, $"stone{number}.png") : AssetStore.Path("aion2", "stones", $"stone{number}.png");
            if (File.Exists(path))
            {
                return Picture(path);
            }
        }

        return null;
    }

    /// <summary>The three slots of an active skill as small shields under its icon: a stone, an empty slot or (the third) a shut one.</summary>
    private UIElement StoneRow(Aion2SkillEntry skill)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
        for (int i = 0; i < 3; i++)
        {
            int stone = i < skill.Stones!.Count ? skill.Stones[i] : 0;
            var box = new Border
            {
                Width = 16, Height = 16, Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1),
                BorderBrush = Res("Brush.Border"), Opacity = stone > 0 ? 1 : 0.45,
            };
            if (stone > 0 && StoneImage(stone) is { } image)
            {
                box.Child = new Image { Source = image, Stretch = Stretch.Uniform };
            }

            row.Children.Add(box);
        }

        return row;
    }

    /// <summary>The tooltip of a skill: name, level (with the bonus) and what its specialisations do - the chosen stones lit, the others dim.</summary>
    private UIElement SkillTooltip(Aion2SkillEntry skill, string name)
    {
        var tip = new StackPanel { MaxWidth = 340 };
        tip.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, FontSize = 13 });
        int bonus = skill.Level - skill.BaseLevel;
        tip.Children.Add(new TextBlock
        {
            Text = $"Skill level {skill.BaseLevel}{(bonus > 0 ? $" (+{bonus})" : "")}",
            Foreground = bonus > 0 ? Solid(Color.FromRgb(0xFF, 0xD6, 0x6B)) : Res("Brush.TextMuted"),
            Margin = new Thickness(0, 0, 0, 4),
        });
        string[]? texts = SpecTexts(skill.SkillId);
        if (texts is null)
        {
            return tip;
        }

        if (skill.Stigma)
        {
            int[] need = { 5, 10, 15, 20 };
            for (int i = 0; i < Math.Min(4, texts.Length); i++)
            {
                bool on = skill.Level >= need[i];
                tip.Children.Add(new TextBlock { Text = (on ? "\u2022 " : $"{need[i]} \u00B7 ") + texts[i], TextWrapping = TextWrapping.Wrap, Opacity = on ? 1 : 0.5, Margin = new Thickness(0, 2, 0, 0) });
            }
        }
        else if (skill.Stones is not null && !Aion2Artwork.IsPassive(skill.SkillId))
        {
            for (int n = 1; n <= Math.Min(5, texts.Length); n++)
            {
                bool on = skill.Stones.Contains(n);
                var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0), Opacity = on ? 1 : 0.5 };
                var image = StoneImage(n);
                line.Children.Add(new Image { Source = image, Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0) });
                line.Children.Add(new TextBlock { Text = texts[n - 1], TextWrapping = TextWrapping.Wrap, MaxWidth = 300, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal });
                tip.Children.Add(line);
            }
        }

        return tip;
    }

    private UIElement SkillBlock(string title, Color color, IEnumerable<Aion2SkillEntry> skills)
    {
        var list = skills.OrderByDescending(s => s.Level).ThenBy(s => Aion2SkillNames.NameOf(s.SkillId), StringComparer.CurrentCultureIgnoreCase).ToList();
        var stack = new StackPanel();
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        heading.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Solid(color), Margin = new Thickness(0, 2, 8, 0) });
        heading.Children.Add(Text($"{title.ToUpperInvariant()} · {list.Count}", 11, FontWeights.Bold, Res("Brush.TextMuted")));
        stack.Children.Add(heading);

        var tiles = new UniformGrid { Columns = 5 };
        foreach (Aion2SkillEntry skill in list)
        {
            string name = Aion2SkillNames.Display(Aion2SkillNames.NameOf(skill.SkillId));
            var tile = new StackPanel { Margin = new Thickness(2, 0, 2, 12), HorizontalAlignment = HorizontalAlignment.Center };
            FrameworkElement icon = IconTile(Aion2SkillIcons.PathFor(skill.SkillId), name, color, 46, $"Lv {skill.Level}", skill.Level > skill.BaseLevel);
            tile.Children.Add(icon);
            tile.Children.Add(new TextBlock
            {
                Text = name,
                FontSize = 10.5,
                Foreground = Res("Brush.Text"),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 70,
                MaxHeight = 28,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 0),
            });
            if (skill.Stones is { Count: > 0 } && !skill.Stigma && !Aion2Artwork.IsPassive(skill.SkillId))
            {
                tile.Children.Add(StoneRow(skill));
            }

            tile.ToolTip = SkillTooltip(skill, name);
            tiles.Children.Add(tile);
        }

        stack.Children.Add(tiles);
        return Card(stack, new Thickness(14, 14, 14, 2));
    }

    // ---------------------------------------------------------------- Daevanion boards

    private UIElement BuildBoards(IReadOnlyList<Aion2DaevanionBoard> boards, IReadOnlyList<Aion2SkillEntry> skills, string className)
    {
        _boardIndex = Math.Clamp(_boardIndex, 0, boards.Count - 1);
        var page = new StackPanel();

        var pills = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        for (int i = 0; i < boards.Count; i++)
        {
            var summary = Aion2DaevanionCatalog.Summarize(boards[i].BoardId, boards[i].NodeIds);
            int total = Aion2DaevanionCatalog.TotalPoints(boards[i].BoardId);
            bool selected = i == _boardIndex;
            int index = i;
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(Text(summary.Name, 12.5, selected ? FontWeights.SemiBold : FontWeights.Normal));
            content.Children.Add(Text($"  {summary.ActivePoints} / {(total > 0 ? total.ToString() : "?")}", 12, FontWeights.SemiBold, Solid(Gold)));
            var pill = new Border
            {
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1),
                BorderBrush = selected ? Solid(Gold) : Res("Brush.Border"),
                Background = selected ? Res("Brush.Control") : Brushes.Transparent,
                Child = content,
            };
            pill.MouseLeftButtonUp += (_, _) =>
            {
                _boardIndex = index;
                Render();
            };
            pills.Children.Add(pill);
        }

        page.Children.Add(pills);

        Aion2DaevanionBoard board = boards[_boardIndex];
        var detail = new StackPanel();
        detail.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Center, Child = BoardMap(board, className) });

        var sum = Aion2DaevanionCatalog.Summarize(board.BoardId, board.NodeIds);
        string bonuses = string.Join(", ", sum.SkillBonuses.Select(kv => $"{Aion2SkillNames.Display(Aion2SkillNames.NameOf(kv.Key))} +{kv.Value}"));
        if (bonuses.Length > 0)
        {
            detail.Children.Add(Text($"Skills: {bonuses}", 12, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 12, 0, 0), wrap: TextWrapping.Wrap));
        }

        string stats = string.Join(", ", sum.Stats.OrderByDescending(kv => kv.Value).Select(kv => $"{SpacedToken(kv.Key)} +{kv.Value}"));
        if (stats.Length > 0)
        {
            detail.Children.Add(Text(stats, 11, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 4, 0, 0), wrap: TextWrapping.Wrap));
        }

        detail.Children.Add(Text("The maps show the nodes the node table knows (about half of what is active).", 10.5, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 10, 0, 0), wrap: TextWrapping.Wrap));
        page.Children.Add(Card(detail, new Thickness(18)));
        return page;
    }

    /// <summary>"CriticalResist" -> "Critical Resist".</summary>
    private static string SpacedToken(string token) => System.Text.RegularExpressions.Regex.Replace(token, "([a-z])([A-Z])", "$1 $2");

    /// <summary>One board as the game draws it: every node of the board map with the game's tile by rarity (common,
    /// rare, legend, unique), the dark variant when it is not unlocked, and the class's start tile.</summary>
    private FrameworkElement BoardMap(Aion2DaevanionBoard board, string className)
    {
        var nodes = Aion2DaevanionCatalog.NodesOfBoard(board.BoardId);
        if (nodes.Count == 0)
        {
            return Text("No node table for this board.", 11.5, brush: Res("Brush.TextMuted"));
        }

        int r0 = nodes.Min(n => n.Row), r1 = nodes.Max(n => n.Row), c0 = nodes.Min(n => n.Col), c1 = nodes.Max(n => n.Col);
        const double cell = 38;
        var active = board.NodeIds.ToHashSet();
        var grid = new Grid { Width = (c1 - c0 + 1) * cell, Height = (r1 - r0 + 1) * cell };
        for (int r = r0; r <= r1; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(cell) });
        }

        for (int c = c0; c <= c1; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cell) });
        }

        foreach (Aion2DaevanionNode node in nodes)
        {
            bool on = active.Contains(node.Id) || node.Type == "Start";
            string art = node.Type == "Start"
                ? Aion2Artwork.BoardStartTile(className)
                : node.Grade.ToLowerInvariant() switch { "rare" => "rare", "legend" => "legend", "unique" => "unique", _ => "common" } + (on ? "" : "-off");
            FrameworkElement tile = Picture(Aion2Artwork.BoardTilePath(art)) is { } image
                ? new Image { Source = image, Stretch = Stretch.Uniform, Margin = new Thickness(2) }
                : new Border { Margin = new Thickness(4), CornerRadius = new CornerRadius(4), Background = on ? Solid(Gold) : Res("Brush.Control") };
            tile.ToolTip = node.Type switch
            {
                "Start" => "Start",
                "SkillLevel" => int.TryParse(node.Key, out int skillId) ? $"{Aion2SkillNames.Display(Aion2SkillNames.NameOf(skillId))} +{node.Value}" : $"Skill +{node.Value}",
                _ => $"{SpacedToken(node.Key)} +{node.Value}",
            } + (on ? "" : "  (locked)");
            Grid.SetRow(tile, node.Row - r0);
            Grid.SetColumn(tile, node.Col - c0);
            grid.Children.Add(tile);
        }

        return new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(12),
            BorderBrush = Res("Brush.Border"),
            BorderThickness = new Thickness(1),
            Background = Solid(Blend(Colors.Black, ((SolidColorBrush)Res("Brush.Window")).Color, 0.3)),
            Child = grid,
        };
    }

    // ---------------------------------------------------------------- species knowledge

    private UIElement BuildSpecies(IReadOnlyList<Aion2SpeciesKnowledge> species, IReadOnlyList<Aion2Pet> pets)
    {
        string language = LocalizationManager.Instance.Language;
        var cards = new WrapPanel();
        foreach (Aion2SpeciesKnowledge k in species.OrderBy(s => s.SpeciesId))
        {
            var stack = new StackPanel();
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(Text(Aion2Artwork.SpeciesName(k.SpeciesId, language).ToUpperInvariant(), 11, FontWeights.Bold, Res("Brush.TextMuted")));
            TextBlock level = Text($"Level {k.Level}", 12.5, FontWeights.SemiBold);
            Grid.SetColumn(level, 1);
            head.Children.Add(level);
            stack.Children.Add(head);

            bool maxed = k.Progress == 0 && k.Level >= 10;
            stack.Children.Add(Text(maxed ? "Max." : $"Progress: {k.Progress:N0}", 11.5, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 6, 0, 8)));
            // Only the first page: the nine analysis slots the game shows (a second page the game sends is not shown in the game).
            foreach (Aion2SpeciesEffect effect in k.Effects.Where(e => e.Page == 1).OrderBy(e => e.Slot))
            {
                (string name, bool percent) = Aion2Artwork.SpeciesStat(effect.StatId, language);
                var row = new Grid { Margin = new Thickness(0, 0, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                // The effect names take the colour of their quality, as in the game's pet window and on the website.
                Brush labelBrush = effect.Kind switch
                {
                    1 => Res("Brush.Text"),
                    2 => Solid(Color.FromRgb(0x5B, 0xD3, 0x6B)),
                    3 => Solid(Color.FromRgb(0x4A, 0xA8, 0xFF)),
                    4 => Solid(Color.FromRgb(0xFF, 0xC9, 0x4D)),
                    5 => Solid(Color.FromRgb(0xFF, 0x8A, 0x3D)),
                    _ => Res("Brush.TextMuted"),
                };
                TextBlock label = Text(name, 12.5, brush: labelBrush);
                label.Margin = new Thickness(0, 0, 12, 0);
                TextBlock value = Text(percent ? $"{(effect.Value / 100.0).ToString("F1", CultureInfo.CurrentCulture)} %" : effect.Value.ToString("N0"), 12.5, FontWeights.SemiBold);
                Grid.SetColumn(value, 1);
                row.Children.Add(label);
                row.Children.Add(value);
                stack.Children.Add(new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Res("Brush.Border"), Padding = new Thickness(0, 6, 0, 6), Child = row });
            }

            Border card = Card(stack, new Thickness(14, 14, 14, 8), new Thickness(0, 0, 14, 14));
            card.Width = 290;

            // The species' circle sits centred above its table, as on the website.
            var column = new StackPanel();
            Aion2Pet? pet = pets.FirstOrDefault(p => p.SpeciesId == k.SpeciesId);
            if (pet is not null)
            {
                column.Children.Add(PetCircle(pet, Aion2Artwork.SpeciesName(pet.SpeciesId, "en").ToLowerInvariant()));
            }

            column.Children.Add(card);
            cards.Children.Add(column);
        }

        var page = new StackPanel();
        page.Children.Add(cards);
        page.Children.Add(Text("As of the last login or zone change.", 11, brush: Res("Brush.TextMuted"), margin: new Thickness(0, 2, 0, 0)));
        return page;
    }
}
