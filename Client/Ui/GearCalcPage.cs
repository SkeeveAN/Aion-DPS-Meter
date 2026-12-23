using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Ui;

/// <summary>One piece a character wears, as the gear calculator reads it.</summary>
public sealed record GearPiece(int SlotIndex, int ItemId, int Enchant, IReadOnlyList<Aion2Stone>? Stones, IReadOnlyList<Aion2RolledStat>? Stats, IReadOnlyList<Aion2SkillBonus>? Skills);

/// <summary>A character the gear calculator can look at: the one in the game and the ones the client has saved.</summary>
public sealed record GearChar(string Name, string ClassKey, string ClassName, int Level, string Race, IReadOnlyList<GearPiece> Pieces);

/// <summary>
/// The gear calculator: for every slot of the character the piece it wears with a note (S+ to F by where it comes from), what the community guide wants on that slot,
/// the best item of its race and class with the chance of every soul binding line (from the client's own weights), the craft chain to it and the stones.
/// A reading page: it takes the equipment the game sent (or the client saved) and changes nothing.
/// </summary>
public sealed class GearCalcPage : Grid
{
    private sealed record SlotRow(GearSlotDef Slot, int Index, int Ordinal);

    private static readonly Dictionary<string, Color> TierColors = new()
    {
        ["S+"] = Color.FromRgb(0xFF, 0xC9, 0x48), ["S"] = Color.FromRgb(0xC9, 0xA9, 0xFF), ["A"] = Color.FromRgb(0x8F, 0xC9, 0xF0), ["B"] = Color.FromRgb(0x8F, 0xDB, 0xA8),
        ["C"] = Color.FromRgb(0xE8, 0xD9, 0x6A), ["D"] = Color.FromRgb(0xFF, 0xB0, 0x72), ["E"] = Color.FromRgb(0xFF, 0x9A, 0x8D), ["F"] = Color.FromRgb(0x8E, 0xA3, 0xB3),
    };

    private static readonly Color Gold = Color.FromRgb(0xFF, 0xC9, 0x48);
    private static readonly Color Good = Color.FromRgb(0x6F, 0xCF, 0x8E);
    private static readonly Color Bad = Color.FromRgb(0xFF, 0x7A, 0x6B);

    private readonly Func<Aion2EntityDirectory?>? _directory;
    private readonly IReadOnlyList<GearChar>? _fixture;
    private readonly GearCalcData? _data;
    private readonly SharedTimer _refresh = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal };
    private readonly Grid _legend = new();
    private readonly StackPanel _list = new();
    private readonly ScrollViewer _listScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ScrollViewer _detailScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly Dictionary<string, BitmapImage?> _images = new();
    private List<GearChar> _chars = new();
    private int _charIndex;
    private string _selected = "";
    private string _signature = "";

    public GearCalcPage(Func<Aion2EntityDirectory?> directory, IReadOnlyList<GearChar>? fixture = null)
    {
        _directory = directory;
        _fixture = fixture;
        _data = GearCalcData.Load();
        GearCalcData.AttributeSuffix = Loc("GearCalc.AttributeSuffix");
        Margin = new Thickness(14, 10, 14, 14);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var title = new TextBlock { Text = Loc("Hub.GearCalc"), FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Res("Brush.Text"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        DockPanel.SetDock(title, Dock.Left);
        head.Children.Add(title);
        DockPanel.SetDock(_chips, Dock.Left);
        head.Children.Add(_chips);
        _legend.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(_legend);
        SetRow(head, 0);
        Children.Add(head);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.40, GridUnitType.Star), MinWidth = 330, MaxWidth = 520 });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.60, GridUnitType.Star) });
        _listScroll.Content = _list;
        Grid.SetColumn(_listScroll, 0);
        Grid.SetColumn(_detailScroll, 2);
        body.Children.Add(_listScroll);
        body.Children.Add(_detailScroll);
        SetRow(body, 1);
        Children.Add(body);

        _refresh.Tick += (_, _) => Poll();
        _refresh.Start();
        LocalizationManager.Instance.PropertyChanged += OnLanguage;
        Poll(force: true);
    }

    public void Stop()
    {
        _refresh.Stop();
        LocalizationManager.Instance.PropertyChanged -= OnLanguage;
    }

    /// <summary>Selects a slot by its list position (used by the picture mode).</summary>
    public void Select(string key)
    {
        _selected = key;
        Render();
    }

    private void OnLanguage(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(() => Render());

    private static string Loc(string key) => LocalizationManager.Instance[key];

    private static string UiLanguage => LocalizationManager.Instance.Language;

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private static Brush Solid(Color c) => new SolidColorBrush(c);

    private static Brush Alpha(Color c, byte a) => new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));

    // ---------------------------------------------------------------- the characters

    private void Poll(bool force = false)
    {
        List<GearChar> chars = LoadCharacters();
        string signature = string.Join("|", chars.Select(c => $"{c.Name}:{string.Join(',', c.Pieces.Select(p => $"{p.SlotIndex}={p.ItemId}+{p.Enchant}/{string.Join(' ', p.Stats?.Select(k => $"{k.StatId}:{k.Value}") ?? Array.Empty<string>())}/{p.Skills?.Count}"))}"));
        if (!force && signature == _signature)
        {
            return;
        }

        string? keep = _charIndex < _chars.Count ? _chars[_charIndex].Name : null;
        _signature = signature;
        _chars = chars;
        _charIndex = keep is null ? 0 : Math.Max(0, chars.FindIndex(c => c.Name == keep));
        Render();
    }

    private List<GearChar> LoadCharacters()
    {
        if (_fixture is not null)
        {
            return _fixture.ToList();
        }

        var result = new List<GearChar>();
        Aion2EntityDirectory? live = _directory?.Invoke();
        if (live?.LocalCharacter is { } me)
        {
            string? cls = live.ClassOf(me.CombatId) ?? Aion2SkillNames.ClassFromCode(me.ClassCode);
            List<GearPiece> worn = live.LocalEquipment.Select(e => new GearPiece(e.SlotIndex, e.ItemId, e.Enchant, e.Stones, e.Stats, e.SkillBonuses)).ToList();
            if (worn.Count > 0)
            {
                // nothing read yet (the game has not sent the equipment): the saved copy of the character stands in
                result.Add(MakeChar(me.Name, me.ClassCode, cls, me.Level, worn));
            }
        }

        try
        {
            foreach (Aion2SavedCharacter saved in SavedCharacters())
            {
                if (result.Any(c => c.Name == saved.Name) || saved.Equipment.Count == 0)
                {
                    continue;
                }

                result.Add(MakeChar(saved.Name, saved.ClassCode, Aion2SkillNames.ClassFromCode(saved.ClassCode), saved.Level,
                    saved.Equipment.Select(e => new GearPiece(e.Slot, e.ItemId, e.Enchant, e.Stones, e.Stats, e.SkillBonuses)).ToList()));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // no saved characters: only the one in the game
        }

        return result;
    }

    private List<Aion2SavedCharacter> _saved = new();
    private string _savedStamp = "";

    /// <summary>The saved characters, read again only when one of the files changed.</summary>
    private List<Aion2SavedCharacter> SavedCharacters()
    {
        string folder = Aion2CharacterStore.FolderFor(Aion2CharacterStore.DefaultPath);
        string stamp = Directory.Exists(folder)
            ? string.Join("|", Directory.GetFiles(folder, "*.json").Select(f => f + File.GetLastWriteTimeUtc(f).Ticks))
            : "";
        if (stamp != _savedStamp)
        {
            _saved = Aion2CharacterStore.LoadAll(Aion2CharacterStore.DefaultPath);
            _savedStamp = stamp;
        }

        return _saved;
    }

    private static GearChar MakeChar(string name, int classCode, string? className, int level, IReadOnlyList<GearPiece> pieces)
    {
        string cls = className ?? "?";
        string key = cls.ToLowerInvariant() switch { "spiritmaster" => "elementalist", var other => other };
        string race = Aion2SkillNames.FactionOfCode(classCode) == "Asmodian" ? "dark" : "light";
        return new GearChar(name, key, cls, level, race, pieces);
    }

    // ---------------------------------------------------------------- the page

    private void Render()
    {
        _chips.Children.Clear();
        _legend.Children.Clear();
        _list.Children.Clear();
        _detailScroll.Content = null;

        if (_data is null)
        {
            _detailScroll.Content = Message(Loc("GearCalc.NoData"));
            return;
        }

        if (_chars.Count == 0)
        {
            _detailScroll.Content = Message(Loc("GearCalc.NoCharacter"));
            return;
        }

        _charIndex = Math.Clamp(_charIndex, 0, _chars.Count - 1);
        GearChar c = _chars[_charIndex];
        for (int i = 0; i < _chars.Count; i++)
        {
            int index = i;
            Button chip = Chip(_chars[i].Name, i == _charIndex);
            chip.Click += (_, _) =>
            {
                _charIndex = index;
                _selected = "";
                Render();
            };
            _chips.Children.Add(chip);
        }

        var classChip = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(11, 3, 11, 3), Margin = new Thickness(8, 0, 0, 0), Background = Res("Brush.Control"), BorderBrush = Res("Brush.Border"), BorderThickness = new Thickness(1) };
        classChip.Child = new TextBlock { Text = $"{c.ClassName} · {(c.Race == "dark" ? "Asmodian" : "Elyos")} · {c.Level}", Foreground = Res("Brush.TextSubtle"), VerticalAlignment = VerticalAlignment.Center };
        _chips.Children.Add(classChip);
        BuildLegend();

        List<SlotRow> rows = SlotsOf(c);
        if (rows.Count == 0)
        {
            _detailScroll.Content = Message(Loc("GearCalc.NoClass"));
            return;
        }

        if (!rows.Any(r => Key(r) == _selected))
        {
            // the first slot the character wears something on that is not the best item yet, else the first slot
            _selected = Key(rows.FirstOrDefault(r => PieceOf(c, r) is { } p && !Reached(c, r, p)) ?? rows[0]);
        }

        string lastGroup = "";
        foreach (SlotRow r in rows)
        {
            if (r.Slot.Group != lastGroup)
            {
                lastGroup = r.Slot.Group;
                _list.Children.Add(new TextBlock
                {
                    Text = Loc("GearCalc.Group." + lastGroup).ToUpperInvariant(), FontSize = 11, Foreground = Res("Brush.TextSubtle"), FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(4, _list.Children.Count == 0 ? 0 : 10, 0, 4),
                });
            }

            _list.Children.Add(ListRow(c, r));
        }

        _list.Children.Add(Muted(string.Format(Loc("GearCalc.Source"), _data.GuideDate), 11, new Thickness(4, 10, 4, 0)));

        SlotRow selected = rows.First(r => Key(r) == _selected);
        _detailScroll.Content = Detail(c, selected);
    }

    private static string Key(SlotRow r) => r.Slot.Key + ":" + r.Index;

    private List<SlotRow> SlotsOf(GearChar c)
    {
        var rows = new List<SlotRow>();
        if (_data is null || !_data.Classes.TryGetValue(c.ClassKey, out GearClassDef? cls))
        {
            return rows;
        }

        foreach (GearSlotDef slot in _data.Slots)
        {
            if (slot.Key == "offhand" && cls.Offhand.Length == 0)
            {
                continue;
            }

            for (int i = 0; i < slot.Indexes.Length; i++)
            {
                rows.Add(new SlotRow(slot, slot.Indexes[i], i));
            }
        }

        return rows;
    }

    private static GearPiece? PieceOf(GearChar c, SlotRow r) => c.Pieces.FirstOrDefault(p => p.SlotIndex == r.Index);

    /// <summary>The piece is as good as the best item: a crafted piece when the best one is crafted, else at least its level.</summary>
    private bool Reached(GearChar c, SlotRow r, GearPiece p)
    {
        if (_data is null || !_data.Items.TryGetValue(p.ItemId, out GearItem? own) || !_data.Items.TryGetValue(BestId(c, r), out GearItem? best))
        {
            return false;
        }

        return own.Level >= best.Level && (best.Kind != "craft" || own.Kind == "craft");
    }

    private int BestId(GearChar c, SlotRow r) =>
        _data is not null && _data.Best.TryGetValue(c.Race, out var byClass) && byClass.TryGetValue(c.ClassKey, out var bySlot) && bySlot.TryGetValue(r.Slot.Key, out int id) ? id : 0;

    private FrameworkElement Message(string text) => new TextBlock { Text = text, Foreground = Res("Brush.TextSubtle"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18), FontSize = 13 };

    // ---------------------------------------------------------------- the list

    private FrameworkElement ListRow(GearChar c, SlotRow r)
    {
        GearPiece? piece = PieceOf(c, r);
        int shownId = piece?.ItemId ?? BestId(c, r);
        bool selected = Key(r) == _selected;
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        FrameworkElement icon = ItemIcon(shownId, 34, piece is null ? 0.45 : 1);
        grid.Children.Add(icon);
        var name = new TextBlock
        {
            Text = (piece is { Enchant: > 0 } ? $"+{piece.Enchant} " : "") + (Aion2ItemNames.NameOf(shownId, UiLanguage) ?? ("#" + shownId)), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 8, 0), Foreground = piece is null ? Res("Brush.TextSubtle") : Res("Brush.Text"), FontSize = 13.5,
        };
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);

        string? status = null;
        string tip = "";
        if (piece is not null && _data is not null)
        {
            GearRating? rating = GearScoring.Rate(_data, r.Slot.Key, c.ClassKey, piece.ItemId, piece.Stats, piece.Skills, UiLanguage);
            if (rating is not null)
            {
                FrameworkElement badge = TierBadge(rating.ItemTier, false);
                badge.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetColumn(badge, 2);
                grid.Children.Add(badge);
            }

            bool reached = Reached(c, r, piece);
            status = reached ? "good" : "warn";
            tip = reached ? Loc("GearCalc.Tip.Reached") : Loc("GearCalc.Tip.NotReached");
        }
        else
        {
            status = "off";
            tip = Loc("GearCalc.Tip.NotRead");
        }

        FrameworkElement mark = StatusMark(status, tip);
        Grid.SetColumn(mark, 3);
        grid.Children.Add(mark);

        Color grade = GradeColor(shownId);
        var border = new Border
        {
            Padding = new Thickness(8, 4, 8, 4), CornerRadius = new CornerRadius(8), Cursor = System.Windows.Input.Cursors.Hand, BorderThickness = new Thickness(selected ? 2 : 1),
            Background = selected ? Res("Brush.ControlHover") : Res("Brush.Panel"), BorderBrush = Alpha(grade, piece is null ? (byte)0x55 : selected ? (byte)0xFF : (byte)0xA0), Child = grid,
        };
        border.MouseLeftButtonUp += (_, _) =>
        {
            _selected = Key(r);
            Render();
        };
        return border;
    }

    private FrameworkElement StatusMark(string kind, string tip)
    {
        (Color color, string symbol) = kind switch { "good" => (Good, "✓"), "warn" => (Gold, "!"), _ => (Color.FromRgb(0x62, 0x77, 0x8D), "–") };
        var mark = new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Alpha(color, 0x26), BorderBrush = Alpha(color, 0xAA), BorderThickness = new Thickness(1), ToolTip = tip, VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = symbol, Foreground = Solid(color), FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 },
        };
        return mark;
    }

    private static FrameworkElement TierBadge(string tier, bool big)
    {
        Color color = TierColors.GetValueOrDefault(tier, TierColors["F"]);
        bool top = tier == "S+";
        return new Border
        {
            MinWidth = big ? 34 : 26, Height = big ? 24 : 20, CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = top ? Solid(color) : Alpha(color, 0x33), BorderBrush = Alpha(color, 0x99), BorderThickness = new Thickness(top ? 0 : 1),
            Child = new TextBlock
            {
                Text = tier, FontWeight = FontWeights.ExtraBold, FontSize = big ? 14 : 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Foreground = top ? Solid(Color.FromRgb(0x3A, 0x26, 0x00)) : Solid(color),
            },
        };
    }

    private void BuildLegend()
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(Muted(Loc("GearCalc.Rating").ToUpperInvariant(), 11, new Thickness(0, 0, 8, 0), true));
        void Entry(string tier, string text)
        {
            FrameworkElement b = TierBadge(tier, false);
            b.Margin = new Thickness(0, 0, 4, 0);
            line.Children.Add(b);
            line.Children.Add(Muted(text, 12, new Thickness(0, 0, 8, 0)));
        }

        Entry("S+", Loc("GearCalc.Tier.Craft"));
        Entry("S", Loc("GearCalc.Tier.S"));
        Entry("A", "70–85");
        Entry("B", "54–69");
        Entry("C", "45–53");
        Entry("D", Loc("GearCalc.Tier.Below"));
        _legend.Children.Add(line);
    }

    // ---------------------------------------------------------------- the detail

    private FrameworkElement Detail(GearChar c, SlotRow r)
    {
        GearCalcData data = _data!;
        GearPiece? piece = PieceOf(c, r);
        int bestId = BestId(c, r);
        data.Items.TryGetValue(bestId, out GearItem? best);
        GearRating? rating = piece is null ? null : GearScoring.Rate(data, r.Slot.Key, c.ClassKey, piece.ItemId, piece.Stats, piece.Skills, UiLanguage);
        int shownId = piece?.ItemId ?? bestId;
        bool jewelry = r.Slot.Group == "jewelry";

        var page = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };

        // the head: the name of the item, the key facts
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        FrameworkElement icon = ItemIcon(shownId, 44, 1);
        icon.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(icon, Dock.Left);
        head.Children.Add(icon);
        var facts = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        facts.Children.Add(new TextBlock
        {
            Text = (piece is { Enchant: > 0 } ? $"+{piece.Enchant} " : "") + (Aion2ItemNames.NameOf(shownId, UiLanguage) ?? ("#" + shownId)), FontSize = 19, FontWeight = FontWeights.SemiBold,
            Foreground = Res("Brush.Text"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        if (piece is not null && data.Items.TryGetValue(piece.ItemId, out GearItem? own) && best is not null)
        {
            facts.Children.Add(FactChip(string.Format(Loc("GearCalc.LevelChange"), own.Level, best.Level), Gold));
        }

        if (rating is not null)
        {
            facts.Children.Add(FactChip(string.Format(Loc("GearCalc.LinesInGuide"), rating.InGuide, rating.Total), rating.InGuide == rating.Total && rating.Total > 0 ? Good : Gold));
            facts.Children.Add(FactChip(rating.WisdomUsed ? Loc("GearCalc.Wisdom.Used") : Loc("GearCalc.Wisdom.Free"), rating.WisdomUsed ? Good : Gold));
        }

        head.Children.Add(facts);
        page.Children.Add(head);

        // the three cards
        var cards = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        FrameworkElement yours = YourCard(c, r, piece, rating, data);
        FrameworkElement bestCard = BestCard(c, r, best, bestId, jewelry, data);
        FrameworkElement chain = ChainCard(c, r, piece, data);
        Grid.SetColumn(yours, 0);
        Grid.SetColumn(bestCard, 2);
        Grid.SetColumn(chain, 4);
        cards.Children.Add(yours);
        cards.Children.Add(bestCard);
        cards.Children.Add(chain);
        page.Children.Add(cards);

        if (best is not null)
        {
            page.Children.Add(LinesCard(c, r, best, rating, data));
        }

        if (piece?.Stones is { Count: > 0 } stones || jewelry || best is not null)
        {
            page.Children.Add(StonesCard(piece, best, jewelry));
        }

        return page;
    }

    private FrameworkElement YourCard(GearChar c, SlotRow r, GearPiece? piece, GearRating? rating, GearCalcData data)
    {
        var stack = new StackPanel();
        if (piece is null || rating is null)
        {
            stack.Children.Add(Muted(Loc("GearCalc.NotRead.Text"), 12.5, new Thickness(0, 4, 0, 0)));
            return Card(Loc("GearCalc.YourPiece"), stack);
        }

        data.Items.TryGetValue(piece.ItemId, out GearItem? own);
        var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        FrameworkElement icon = ItemIcon(piece.ItemId, 46, 1);
        icon.Margin = new Thickness(0, 0, 10, 0);
        top.Children.Add(icon);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = (piece.Enchant > 0 ? $"+{piece.Enchant} " : "") + (Aion2ItemNames.NameOf(piece.ItemId, UiLanguage) ?? "#" + piece.ItemId), Foreground = Solid(Gold), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        names.Children.Add(Muted(own is null ? "" : string.Format(Loc("GearCalc.LevelKind"), own.Level, Loc("GearCalc.Kind." + own.Kind)), 12));
        Grid.SetColumn(names, 1);
        top.Children.Add(names);
        stack.Children.Add(top);

        var notes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        notes.Children.Add(Muted(Loc("GearCalc.Item"), 12, new Thickness(0, 0, 6, 0)));
        notes.Children.Add(TierBadge(rating.ItemTier, true));
        notes.Children.Add(Muted(Loc("GearCalc.Rolls"), 12, new Thickness(16, 0, 6, 0)));
        notes.Children.Add(TierBadge(rating.RollTier, true));
        stack.Children.Add(notes);

        foreach (GearLine line in rating.Lines)
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 54 });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new TextBlock { Text = line.Label, Foreground = line.Wisdom ? Solid(Color.FromRgb(0xC9, 0xA9, 0xFF)) : Res("Brush.Text"), TextTrimming = TextTrimming.CharacterEllipsis };
            var value = new TextBlock { Text = line.Value, FontWeight = FontWeights.SemiBold, Foreground = Res("Brush.Text"), Margin = new Thickness(6, 0, 6, 0) };
            Grid.SetColumn(value, 1);
            row.Children.Add(label);
            row.Children.Add(value);
            if (line.Quality is { } q)
            {
                FrameworkElement bar = QualityBar(q, 60);
                Grid.SetColumn(bar, 2);
                row.Children.Add(bar);
                GearPoolEntry pe = own?.Pool.FirstOrDefault(p => p.Token == line.Token) ?? default;
                if (pe.Token is not null)
                {
                    TextBlock range = Muted(RangeText(data, pe).Replace(" – ", "–"), 10.5, new Thickness(6, 0, 0, 0));
                    Grid.SetColumn(range, 3);
                    row.Children.Add(range);
                }
            }

            stack.Children.Add(row);
        }

        if (rating.WisdomFree)
        {
            stack.Children.Add(new Border
            {
                Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(9, 5, 9, 5), CornerRadius = new CornerRadius(8), BorderBrush = Alpha(Gold, 0x88), BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = "+ " + Loc("GearCalc.Wisdom.Hint"), Foreground = Solid(Gold), TextWrapping = TextWrapping.Wrap, FontSize = 12.5 },
            });
        }

        stack.Children.Add(Muted(Loc("GearCalc.RollsRules"), 11, new Thickness(0, 8, 0, 0)));
        return Card(Loc("GearCalc.YourPiece"), stack);
    }

    private FrameworkElement BestCard(GearChar c, SlotRow r, GearItem? best, int bestId, bool jewelry, GearCalcData data)
    {
        var stack = new StackPanel();
        if (best is null)
        {
            stack.Children.Add(Muted(Loc("GearCalc.NoBest"), 12.5));
            return Card(Loc("GearCalc.Best"), stack);
        }

        var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        FrameworkElement icon = ItemIcon(bestId, 46, 1);
        icon.Margin = new Thickness(0, 0, 10, 0);
        top.Children.Add(icon);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = Aion2ItemNames.NameOf(bestId, UiLanguage) ?? "#" + bestId, Foreground = Solid(Gold), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        names.Children.Add(Muted(string.Format(Loc("GearCalc.LevelKind"), best.Level, Loc("GearCalc.Kind." + best.Kind)), 12));
        Grid.SetColumn(names, 1);
        top.Children.Add(names);
        stack.Children.Add(top);

        stack.Children.Add(Fact(Loc("GearCalc.Lines"), $"{best.Lines} + 1 ({Loc("GearCalc.Wisdom.Name")})"));
        stack.Children.Add(Fact(jewelry ? Loc("GearCalc.SoulStoneSlots") : Loc("GearCalc.ManaSlots"), best.Mana.ToString(CultureInfo.CurrentCulture)));
        if (data.Prios.TryGetValue(r.Slot.Key, out GearPrio? prio))
        {
            foreach (string token in prio.Must.Take(3))
            {
                GearPoolEntry e = best.Pool.FirstOrDefault(p => p.Token == token);
                if (e.Token is null)
                {
                    continue;
                }

                stack.Children.Add(Fact(data.StatName(token, UiLanguage) + " (" + Loc("GearCalc.Range") + ")", RangeText(data, e)));
            }
        }

        stack.Children.Add(Muted(Loc("GearCalc.SuccessionNote"), 11.5, new Thickness(0, 8, 0, 0)));
        return Card(Loc("GearCalc.Best"), stack);
    }

    private FrameworkElement ChainCard(GearChar c, SlotRow r, GearPiece? piece, GearCalcData data)
    {
        var stack = new StackPanel();
        string chainKey = r.Slot.Key;
        if (data.Classes.TryGetValue(c.ClassKey, out GearClassDef? chainClass))
        {
            chainKey = r.Slot.Key == "weapon" && chainClass.Weapons.Length > 0 ? chainClass.Weapons[0] : r.Slot.Key == "offhand" && chainClass.Offhand.Length > 0 ? chainClass.Offhand[0] : r.Slot.Key;
        }

        if (!data.Chains.TryGetValue(c.Race, out var bySlot) || !bySlot.TryGetValue(chainKey, out List<GearChainStep>? steps) || steps.Count == 0)
        {
            stack.Children.Add(Muted(Loc("GearCalc.NoChain"), 12.5));
            return Card(Loc("GearCalc.Chain"), stack);
        }

        int ownLevel = piece is not null && data.Items.TryGetValue(piece.ItemId, out GearItem? own) ? own.Level : -1;
        bool ownInChain = piece is not null && steps.Any(s => s.Ids.Contains(piece.ItemId));
        for (int i = 0; i < steps.Count; i++)
        {
            GearChainStep s = steps[i];
            bool here = ownInChain && s.Ids.Contains(piece!.ItemId);
            bool last = i == steps.Count - 1;
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Color tone = last ? Good : here ? Gold : Color.FromRgb(0x8E, 0xA3, 0xB3);
            var level = new Border
            {
                Width = 30, Height = 20, CornerRadius = new CornerRadius(5), Background = Alpha(tone, last || here ? (byte)0x30 : (byte)0x40), HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = s.Level.ToString(CultureInfo.CurrentCulture), Foreground = Solid(tone), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            var name = new TextBlock { Text = Aion2ItemNames.NameOf(s.Id, UiLanguage) ?? "#" + s.Id, TextWrapping = TextWrapping.Wrap, Foreground = Res("Brush.Text"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(name, 1);
            row.Children.Add(level);
            row.Children.Add(name);
            if (last)
            {
                FrameworkElement chip = FactChip(Loc("GearCalc.BestOption"), Good);
                chip.Margin = new Thickness(6, 0, 0, 0);
                Grid.SetColumn(chip, 2);
                row.Children.Add(chip);
            }

            stack.Children.Add(row);
            if (here)
            {
                stack.Children.Add(new Border
                {
                    Margin = new Thickness(34, 0, 0, 2), Padding = new Thickness(8, 1, 8, 1), CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left,
                    BorderBrush = Alpha(Gold, 0x88), BorderThickness = new Thickness(1), Child = new TextBlock { Text = Loc("GearCalc.YouAreHere"), Foreground = Solid(Gold), FontSize = 11.5 },
                });
            }
        }

        if (ownLevel >= 0 && !ownInChain)
        {
            stack.Children.Add(Muted(string.Format(Loc("GearCalc.OffChain"), ownLevel), 11.5, new Thickness(0, 6, 0, 0)));
        }

        data.Craft.TryGetValue(chainKey, out GearCraftInfo? craft);
        string note = Loc("GearCalc.CraftNote");
        if (craft is not null)
        {
            note = string.Format(Loc("GearCalc.CraftStart"), Loc("GearCalc.Craft." + craft.Category), craft.FirstMastery) + " " + note;
        }

        stack.Children.Add(Muted(note, 11.5, new Thickness(0, 8, 0, 0)));
        return Card(Loc("GearCalc.Chain"), stack);
    }

    private FrameworkElement LinesCard(GearChar c, SlotRow r, GearItem best, GearRating? rating, GearCalcData data)
    {
        var stack = new StackPanel();
        var table = new Grid();
        double[] widths = { 78, 3.2, 1.5, 2.0, 1.2, 1.4 };
        for (int i = 0; i < widths.Length; i++)
        {
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 ? new GridLength(widths[0]) : new GridLength(widths[i], GridUnitType.Star) });
        }

        string[] heads = { "GearCalc.Col.Guide", "GearCalc.Col.Stat", "GearCalc.Col.Range", "GearCalc.Col.Chance", "GearCalc.Col.Yours", "GearCalc.Col.Quality" };
        for (int i = 0; i < heads.Length; i++)
        {
            TextBlock h = Muted(Loc(heads[i]).ToUpperInvariant(), 10.5, new Thickness(6, 0, 6, 4), true);
            Grid.SetColumn(h, i);
            table.Children.Add(h);
        }

        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        int row = 1;
        void AddRow(string role, string name, string range, double chance, string have, double? quality, ImageSource? image = null)
        {
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var line = new Border { BorderBrush = Res("Brush.Border"), BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0), Padding = new Thickness(0, 4, 0, 4) };
            Grid.SetRow(line, row);
            Grid.SetColumnSpan(line, 6);
            table.Children.Add(line);
            void Put(UIElement e, int col)
            {
                Grid.SetRow(e, row);
                Grid.SetColumn(e, col);
                e.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 4, 6, 4));
                table.Children.Add(e);
            }

            Put(RoleChip(role), 0);
            var nameCell = new StackPanel { Orientation = Orientation.Horizontal };
            if (image is not null)
            {
                nameCell.Children.Add(new Image { Source = image, Width = 20, Height = 20, Margin = new Thickness(0, 0, 6, 0) });
            }

            nameCell.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, Foreground = Res("Brush.Text"), VerticalAlignment = VerticalAlignment.Center });
            Put(nameCell, 1);
            Put(new TextBlock { Text = range, Foreground = Res("Brush.Text"), VerticalAlignment = VerticalAlignment.Center }, 2);
            var chanceCell = new StackPanel { Orientation = Orientation.Horizontal };
            chanceCell.Children.Add(new TextBlock { Text = chance.ToString("0.0", CultureInfo.CurrentCulture) + " %", Foreground = Solid(Gold), FontWeight = FontWeights.SemiBold, Width = 58, VerticalAlignment = VerticalAlignment.Center });
            chanceCell.Children.Add(QualityBar(Math.Min(100, chance / 12 * 100), 62, Color.FromRgb(0x68, 0xA6, 0xD3)));
            Put(chanceCell, 3);
            Put(new TextBlock { Text = have, Foreground = have == Loc("GearCalc.Has") ? Solid(Good) : Solid(Bad), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }, 4);
            if (quality is { } q)
            {
                var qc = new StackPanel { Orientation = Orientation.Horizontal };
                qc.Children.Add(QualityBar(q, 60));
                qc.Children.Add(Muted(q.ToString("0", CultureInfo.CurrentCulture) + " %", 11.5, new Thickness(6, 0, 0, 0)));
                Put(qc, 5);
            }
            else
            {
                Put(Muted("–", 12), 5);
            }

            row++;
        }

        int total = best.TotalWeight;
        GearLine? Have(string token) => rating?.Lines.FirstOrDefault(l => l.Token == token);
        data.Prios.TryGetValue(r.Slot.Key, out GearPrio? prio);
        var used = new HashSet<string>();
        if (prio is not null)
        {
            foreach (string token in prio.Must)
            {
                GearPoolEntry e = best.Pool.FirstOrDefault(p => p.Token == token);
                if (e.Token is null)
                {
                    continue;
                }

                used.Add(token);
                GearLine? have = Have(token);
                AddRow(Loc("GearCalc.Must"), data.StatName(token, UiLanguage), RangeText(data, e), 100.0 * e.Weight / total, rating is null ? "–" : have is null ? Loc("GearCalc.Missing") : Loc("GearCalc.Has"), have?.Quality);
            }

            for (int g = 0; g < prio.List.Count; g++)
            {
                foreach (string token in prio.List[g])
                {
                    GearPoolEntry e = best.Pool.FirstOrDefault(p => p.Token == token);
                    if (e.Token is null)
                    {
                        continue;
                    }

                    used.Add(token);
                    GearLine? have = Have(token);
                    AddRow(string.Format(Loc("GearCalc.PrioN"), g + 2), data.StatName(token, UiLanguage), RangeText(data, e), 100.0 * e.Weight / total, rating is null ? "–" : have is null ? Loc("GearCalc.Missing") : Loc("GearCalc.Has"), have?.Quality);
                }
            }

            if (prio.Passives && data.Classes.TryGetValue(c.ClassKey, out GearClassDef? cls))
            {
                int pTotal = Math.Max(1, cls.Passives.Sum(p => p.Length > 1 ? p[1] : 0));
                int n = prio.List.Count + 2;
                for (int i = 0; i < cls.Best.Length; i++)
                {
                    int skill = cls.Best[i];
                    int prob = cls.Passives.FirstOrDefault(p => p.Length > 1 && p[0] == skill)?[1] ?? 0;
                    bool has = rating?.Lines.Any(l => l.Kind == GearLineKind.Skill && l.StatId == skill) == true;
                    AddRow(string.Format(Loc("GearCalc.PrioN"), n + i), Aion2SkillNames.Display(Aion2SkillNames.NameOf(skill)) + " · " + Loc("GearCalc.Passive"), Loc("GearCalc.Level1"), 100.0 * prob / pTotal,
                        rating is null ? "–" : has ? Loc("GearCalc.Has") : Loc("GearCalc.Missing"), null, SkillImage(skill));
                }
            }
        }

        stack.Children.Add(table);
        stack.Children.Add(Muted(Loc("GearCalc.OtherLines").ToUpperInvariant(), 10.5, new Thickness(0, 10, 0, 4), true));
        var wrap = new WrapPanel();
        foreach (GearPoolEntry e in best.Pool.Where(p => !used.Contains(p.Token)).OrderByDescending(p => p.Weight))
        {
            var chip = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 5), Background = Res("Brush.Control") };
            var inner = new StackPanel { Orientation = Orientation.Horizontal };
            inner.Children.Add(new TextBlock { Text = data.StatName(e.Token, UiLanguage), Foreground = Res("Brush.TextSubtle"), FontSize = 11.5 });
            inner.Children.Add(new TextBlock { Text = (100.0 * e.Weight / total).ToString("0.0", CultureInfo.CurrentCulture) + " %", Foreground = Res("Brush.Text"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(5, 0, 0, 0) });
            chip.Child = inner;
            wrap.Children.Add(chip);
        }

        stack.Children.Add(wrap);
        return Card(string.Format(Loc("GearCalc.LinesTitle"), best.Level), stack);
    }

    private FrameworkElement StonesCard(GearPiece? piece, GearItem? best, bool jewelry)
    {
        var stack = new WrapPanel();
        int slots = best?.Mana ?? 0;
        IReadOnlyList<Aion2Stone> stones = piece?.Stones ?? Array.Empty<Aion2Stone>();
        foreach (Aion2Stone s in stones.Where(s => s.StatId > 0))
        {
            Color tone = s.Tier switch { <= 1 => Color.FromRgb(0xDC, 0xDF, 0xE0), 2 => Good, 3 => Color.FromRgb(0x68, 0xA6, 0xD3), 4 => Color.FromRgb(0xC9, 0xA9, 0xFF), _ => Gold };
            stack.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 4), BorderBrush = Alpha(tone, 0x88), BorderThickness = new Thickness(1), Background = Res("Brush.Control"),
                Child = new TextBlock { Text = StoneName(s.StatId), Foreground = Solid(tone), FontSize = 12.5 },
            });
        }

        stack.Children.Add(Muted(Loc("GearCalc.StonesNote"), 12, new Thickness(6, 4, 0, 0)));
        string title = string.Format(Loc(jewelry ? "GearCalc.SoulStonesTitle" : "GearCalc.ManaStonesTitle"), slots);
        return Card(title, stack);
    }

    // ---------------------------------------------------------------- small pieces

    /// <summary>The stat of a stone: the calculator's own table first (it knows the stats of the equipment), then the species table.</summary>
    private string StoneName(int statId) =>
        _data is not null && _data.Ids.TryGetValue(statId, out string? token) ? _data.StatName(token, UiLanguage) : Aion2Artwork.SpeciesStat(statId, UiLanguage).Name;

    private static string RangeText(GearCalcData data, GearPoolEntry e)
    {
        data.Stats.TryGetValue(e.Token, out GearStatDef? def);
        return GearScoring.FormatValue(def, e.Min, true) + " – " + GearScoring.FormatValue(def, e.Max, true);
    }

    private FrameworkElement Card(string title, UIElement content)
    {
        var stack = new StackPanel();
        stack.Children.Add(Muted(title.ToUpperInvariant(), 10.5, new Thickness(0, 0, 0, 8), true));
        stack.Children.Add(content);
        return new Border { Background = Res("Brush.Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 0), Child = stack, VerticalAlignment = VerticalAlignment.Top };
    }

    private static TextBlock Muted(string text, double size, Thickness? margin = null, bool semi = false) => new()
    {
        Text = text, FontSize = size, Foreground = Res("Brush.TextSubtle"), TextWrapping = TextWrapping.Wrap, Margin = margin ?? new Thickness(0), FontWeight = semi ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
    };

    private static FrameworkElement Fact(string label, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = label, Foreground = Res("Brush.Text"), TextWrapping = TextWrapping.Wrap });
        var v = new TextBlock { Text = value, FontWeight = FontWeights.SemiBold, Foreground = Res("Brush.Text"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(8, 0, 0, 0) };
        Grid.SetColumn(v, 1);
        grid.Children.Add(v);
        return grid;
    }

    private FrameworkElement RoleChip(string text) => new Border
    {
        CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
        Background = text == Loc("GearCalc.Must") ? Alpha(Gold, 0x22) : Res("Brush.Control"),
        Child = new TextBlock { Text = text, FontSize = 11, Foreground = text == Loc("GearCalc.Must") ? Solid(Gold) : Res("Brush.TextSubtle") },
    };

    private static FrameworkElement FactChip(string text, Color color) => new Border
    {
        CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 2, 9, 2), Margin = new Thickness(0, 0, 8, 0), BorderBrush = Alpha(color, 0x88), BorderThickness = new Thickness(1), Background = Alpha(color, 0x14),
        VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = text, Foreground = Solid(color), FontSize = 11.5 },
    };

    private static FrameworkElement QualityBar(double percent, double width, Color? tone = null)
    {
        Color color = tone ?? Good;
        return new Border
        {
            Width = width, Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x2B, 0x3A)), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new Border { Width = Math.Max(0, Math.Min(width, width * percent / 100)), CornerRadius = new CornerRadius(3), Background = Solid(color), HorizontalAlignment = HorizontalAlignment.Left },
        };
    }

    private Button Chip(string text, bool on)
    {
        var button = new Button
        {
            Content = text, Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(0, 0, 6, 0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand,
            Foreground = on ? Solid(Gold) : Res("Brush.Text"), BorderBrush = on ? Solid(Gold) : Res("Brush.Border"), Background = Res("Brush.Control"), BorderThickness = new Thickness(1),
        };
        return button;
    }

    /// <summary>The colour of an item's grade (the one the character window uses).</summary>
    private static Color GradeColor(int itemId) => CharacterWindow.GradeColors.GetValueOrDefault(Aion2ItemNames.GradeOf(itemId), CharacterWindow.GradeColors[1]);

    private static Color Blend(Color top, Color bottom, double amount) => Color.FromRgb(
        (byte)(bottom.R + (top.R - bottom.R) * amount), (byte)(bottom.G + (top.G - bottom.G) * amount), (byte)(bottom.B + (top.B - bottom.B) * amount));

    private FrameworkElement ItemIcon(int itemId, double size, double opacity)
    {
        // the backdrop in the colour of the item's grade, as in the character window
        Color grade = GradeColor(itemId);
        var backdrop = new RadialGradientBrush { GradientOrigin = new Point(0.3, 0.25), Center = new Point(0.3, 0.25), RadiusX = 1, RadiusY = 1 };
        backdrop.GradientStops.Add(new GradientStop(Blend(grade, Color.FromRgb(0x20, 0x17, 0x0A), 0.55), 0));
        backdrop.GradientStops.Add(new GradientStop(Blend(grade, Color.FromRgb(0x0C, 0x0A, 0x08), 0.22), 1));
        var frame = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(6), Background = backdrop, BorderBrush = Alpha(grade, 0xAA), BorderThickness = new Thickness(1), Opacity = opacity,
            VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true,
        };
        if (Picture(Aion2Artwork.ItemIconPath(itemId)) is { } image)
        {
            frame.Child = new Image { Source = image, Stretch = Stretch.UniformToFill };
        }

        return frame;
    }

    private ImageSource? SkillImage(int skillId) => Picture(Aion2SkillIcons.PathFor(skillId));

    private BitmapImage? Picture(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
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
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException)
        {
            image = null;
        }

        _images[path] = image;
        return image;
    }
}
