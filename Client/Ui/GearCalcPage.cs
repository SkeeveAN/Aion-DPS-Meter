using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>One piece a character wears, as the gear calculator reads it.</summary>
public sealed record GearPiece(int SlotIndex, int ItemId, int Enchant, IReadOnlyList<Aion2Stone>? Stones, IReadOnlyList<Aion2RolledStat>? Stats, IReadOnlyList<Aion2SkillBonus>? Skills);

/// <summary>A character the gear calculator can look at: the one in the game and the ones the client has saved. <paramref name="Stats"/>: the values behind its stat window.</summary>
public sealed record GearChar(string Name, string ClassKey, string ClassName, int Level, string Race, IReadOnlyList<GearPiece> Pieces, IReadOnlyDictionary<int, int>? Stats = null, IReadOnlyDictionary<int, int>? SkillLevels = null);

/// <summary>
/// The gear calculator. On the left every slot of the character with a note (S+ to F by where the piece comes from) and how much of the guide's goal its soul binding reaches; on the right either
/// the plan (which line of which piece to change first, see <see cref="GearPlan"/>) or one piece: the best item of its race and class, the craft chain to it, the lines it has and the ones the guide
/// wants with the chance of each (from the client's own weights) and its stones. A reading page: it takes the equipment the game sent (or the client saved) and changes nothing.
/// This file has the characters, the list and the small parts; the two views on the right are in GearCalcPage.Slot.cs and GearCalcPage.Plan.cs.
/// </summary>
public sealed partial class GearCalcPage : Grid
{
    /// <summary>The first entry of the list, what to change first. The other keys are a slot and its place in the equipment ("ring:13").</summary>
    private const string PlanKey = "plan";

    /// <summary>A slot of the character: the piece it wears there, the best one and what the calculator says about it.</summary>
    internal sealed record SlotView(GearSlotDef Slot, int Index, GearPiece? Piece, int Level, GearItem? Own, int BestId, GearItem? Best, GearRating? Rating, GearPlanPiece? Goal, bool DeadEnd)
    {
        public string Key => Slot.Key + ":" + Index;

        public bool Jewelry => Slot.Group == "jewelry";

        /// <summary>The piece is as good as the best item: a crafted piece when the best one is crafted, else at least its level.</summary>
        public bool Reached => Own is not null && Best is not null && Own.Level >= Best.Level && (Best.Kind != "craft" || Own.Kind == "craft");
    }

    /// <param name="Stones">The changes in the order of what a Sync Stone brings.</param>
    internal sealed record Sheet(GearCalcData Data, GearChar Char, IReadOnlyList<SlotView> Slots, GearPlan Plan, GearStonePlan Stones, bool Pvp, GearGuide Guide)
    {
        /// <summary>What has to come before the lines of all pieces can be swapped (a text key): a soul binding, or gold pieces whose lines can go on to better ones. Null: nothing, a plan without swaps is finished.</summary>
        internal string? Before => Slots.Any(IsUnbound) ? "Profile.Unbound" : Slots.Any(s => EndsHere(s)) ? "GearCalc.Plan.Low" : null;
    }

    /// <summary>How much room the right side has.</summary>
    private enum Room { Small, Medium, Wide }

    private static readonly Dictionary<string, Color> TierColors = new()
    {
        ["S+"] = Color.FromRgb(0xFF, 0xC9, 0x48), ["S"] = Color.FromRgb(0xC9, 0xA9, 0xFF), ["A"] = Color.FromRgb(0x8F, 0xC9, 0xF0), ["B"] = Color.FromRgb(0x8F, 0xDB, 0xA8),
        ["C"] = Color.FromRgb(0xE8, 0xD9, 0x6A), ["D"] = Color.FromRgb(0xFF, 0xB0, 0x72), ["E"] = Color.FromRgb(0xFF, 0x9A, 0x8D), ["F"] = Color.FromRgb(0x8E, 0xA3, 0xB3),
    };

    private readonly Func<Aion2EntityDirectory?>? _directory;
    private readonly IReadOnlyList<GearChar>? _fixture;
    private readonly GearCalcData? _data;
    private readonly SharedTimer _refresh = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly TextBlock _title = HubLook.Text("", "Brush.Text", 20, true);
    private readonly WrapPanel _chips = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 14, 0) };
    private readonly StackPanel _purpose = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
    private readonly TextBlock _who = HubLook.Text("", "Brush.TextSubtle", 13);
    private readonly TextBlock _message = HubLook.Text("", "Brush.TextSubtle", 14);
    private readonly Grid _body = new();
    private readonly StackPanel _list = new();
    private readonly StackPanel _foot = new() { Margin = new Thickness(4, 10, 4, 0), Background = Brushes.Transparent };
    private readonly StackPanel _print = new() { Margin = new Thickness(0, 3, 0, 0) };
    private readonly Grid _left = new();
    private readonly QuietScroll _listScroll;
    private readonly Border _detail = new() { VerticalAlignment = VerticalAlignment.Top }; // never pulled apart by a higher window
    private readonly QuietScroll _detailScroll;
    private readonly Dictionary<string, (PlainButton Button, Action<bool> Mark)> _entries = new();
    private List<GearChar> _chars = new();
    private int _charIndex;
    private string _selected = PlanKey;
    private string _signature = "";
    private Sheet? _sheet;
    private bool _pvp, _byStone;
    private string _guide = "", _guidePvp = "";
    private readonly List<FrameworkElement> _asks = new();
    private double _width = 786;

    /// <summary>The margin of the page at the sides.</summary>
    private const double Edge = 16;

    public GearCalcPage(Func<Aion2EntityDirectory?> directory, IReadOnlyList<GearChar>? fixture = null)
    {
        _directory = directory;
        _fixture = fixture;
        _data = GearCalcData.Load();
        MeterSettings settings = MeterSettings.Load();
        (_pvp, _byStone, _guide, _guidePvp) = (settings.GearCalcPvp, settings.GearCalcByStone, settings.GearCalcGuide, settings.GearCalcGuidePvp);
        Margin = new Thickness(Edge, 14, Edge, 14);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        Grid head = Columns(0, -1, 0, 0);
        head.MinHeight = 34;
        head.Margin = new Thickness(0, 0, 0, 10);
        Put(head, _title, 0);
        Put(head, _chips, 1);
        Put(head, _purpose, 2);
        Put(head, _who, 3);
        head.RowDefinitions.Add(new RowDefinition());
        head.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        head.SizeChanged += (_, _) => FitHead();
        Children.Add(head);

        _message.TextWrapping = TextWrapping.Wrap;
        _message.MaxWidth = 640;
        _message.HorizontalAlignment = HorizontalAlignment.Left;
        _message.VerticalAlignment = VerticalAlignment.Top;
        _message.Margin = new Thickness(2, 12, 0, 0);
        SetRow(_message, 1);
        Children.Add(_message);

        _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.36, GridUnitType.Star), MinWidth = 340, MaxWidth = 452 });
        _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(HubLook.Gap) });
        _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.64, GridUnitType.Star) });
        SetRow(_body, 1);
        Children.Add(_body);

        // the list, under it what the notes mean: at the bottom while there is room, else behind the list
        _left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _left.RowDefinitions.Add(new RowDefinition());
        _left.Children.Add(HubLook.Card(_list, new Thickness(8)));
        _foot.VerticalAlignment = VerticalAlignment.Bottom;
        SetRow(_foot, 1);
        _left.Children.Add(_foot);
        _listScroll = new QuietScroll(_left);
        _listScroll.SizeChanged += (_, _) => FitFoot();
        _body.Children.Add(_listScroll);

        _detailScroll = new QuietScroll(_detail, Edge);
        _detailScroll.SizeChanged += (_, e) =>
        {
            (Room, TableShape, bool, bool) before = (RoomNow, ShapeNow, Broad, CapWords);
            _width = e.NewSize.Width - Edge;
            if (before != (RoomNow, ShapeNow, Broad, CapWords))
            {
                ShowDetail();
            }
        };
        SetColumn(_detailScroll, 2);
        _body.Children.Add(_detailScroll);

        _refresh.Tick += (_, _) => Poll();
        _refresh.Start();
        LocalizationManager.Instance.PropertyChanged += OnLanguage;
        Poll(force: true);
    }

    private Room RoomNow => _width >= 720 ? Room.Wide : _width >= 540 ? Room.Medium : Room.Small;

    /// <summary>A large window: the list of the stats takes three columns.</summary>
    private bool Broad => _width >= 1100;

    public void Stop()
    {
        _refresh.Stop();
        LocalizationManager.Instance.PropertyChanged -= OnLanguage;
    }

    /// <summary>Shows the plan or a piece (the key of its entry in the list).</summary>
    private void Select(string key)
    {
        if (_entries.TryGetValue(_selected, out var old))
        {
            old.Mark(false);
        }

        _selected = key;
        if (_entries.TryGetValue(key, out var entry))
        {
            entry.Mark(true);
            entry.Button.BringIntoView();
        }

        ShowDetail();
        _detailScroll.ScrollToTop();
    }

    /// <summary>What the equipment is meant for, and the order of the changes. Both stay as they were chosen.</summary>
    internal void Set(bool pvp, bool byStone, bool save = true)
    {
        if ((pvp, byStone) == (_pvp, _byStone))
        {
            return;
        }

        (_pvp, _byStone) = (pvp, byStone);
        if (save)
        {
            MeterSettings s = MeterSettings.Load();
            (s.GearCalcPvp, s.GearCalcByStone) = (pvp, byStone);
            s.Save();
        }

        Render();
    }

    /// <summary>The guide the notes and the plan follow, one for PvE and one for PvP.</summary>
    internal void SetGuide(string key, bool save = true)
    {
        if (key == (_pvp ? _guidePvp : _guide))
        {
            return;
        }

        (_guide, _guidePvp) = _pvp ? (_guide, key) : (key, _guidePvp);
        if (save)
        {
            MeterSettings s = MeterSettings.Load();
            (s.GearCalcGuide, s.GearCalcGuidePvp) = (_guide, _guidePvp);
            s.Save();
        }

        Render();
    }

    /// <summary>Shows a character and one of its entries, for the profile and the picture mode; "ring" is the first ring.</summary>
    internal void Choose(string? character, string? key)
    {
        if (character is { Length: > 0 } && _chars.FindIndex(c => c.Name == character) is >= 0 and int index)
        {
            Show(index);
        }

        if (key is { Length: > 0 } && _entries.Keys.FirstOrDefault(k => k == key || k.StartsWith(key + ":", StringComparison.Ordinal)) is { } entry)
        {
            Select(entry);
        }
    }

    private void OnLanguage(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(() => Render());

    private static string Loc(string key) => LocalizationManager.Instance[key];

    private static string UiLanguage => LocalizationManager.Instance.Language;

    // ---------------------------------------------------------------- the characters

    /// <summary>All of a piece the page shows: when this changes the page is drawn again. The skills by their id, not their number: a skill line changed into another skill keeps the number.</summary>
    internal static string MarkOf(GearPiece p) =>
        $"{p.SlotIndex}={p.ItemId}+{p.Enchant}/{string.Join(' ', p.Stats?.Select(k => $"{k.StatId}:{k.Value}") ?? Array.Empty<string>())}/{string.Join(' ', p.Skills?.Select(k => $"{k.SkillId}:{k.Level}:{k.Extra}") ?? Array.Empty<string>())}/{string.Join(' ', p.Stones?.Select(k => $"{k.StatId}:{k.Tier}") ?? Array.Empty<string>())}";

    private void Poll(bool force = false)
    {
        List<GearChar> chars = LoadCharacters();
        string signature = string.Join("|", chars.Select(c => $"{c.Name}:{string.Join(',', _data?.Caps.Keys.Where(t => _data.AtCap(t, k => CharacterPage.StatTotal(_data.StatName(k, "en"), c.Stats))) ?? Array.Empty<string>())}:{string.Join(',', c.Pieces.Select(MarkOf))}:{string.Join(',', _data?.Classes.GetValueOrDefault(c.ClassKey)?.Rings.Values.SelectMany(ids => ids).Select(id => c.SkillLevels?.GetValueOrDefault(id)) ?? Array.Empty<int?>())}"));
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
            List<GearPiece> worn = live.LocalEquipment.Select(PieceOf).ToList();
            if (worn.Count > 0)
            {
                // nothing read yet (the game has not sent the equipment): the saved copy of the character stands in
                result.Add(MakeChar(me.Name, me.ClassCode, cls, me.Level, worn, live.LocalStats, Levels(live.LocalSkills.Select(k => (k.SkillId, k.Level)))));
            }
        }

        foreach (Aion2SavedCharacter saved in Aion2CharacterStore.Saved())
        {
            if (result.Any(c => c.Name == saved.Name) || saved.Equipment.Count == 0)
            {
                continue;
            }

            result.Add(MakeChar(saved.Name, saved.ClassCode, Aion2SkillNames.ClassFromCode(saved.ClassCode), saved.Level,
                saved.Equipment.Select(e => new GearPiece(e.Slot, e.ItemId, e.Enchant, e.Stones, e.Stats, e.SkillBonuses)).ToList(), saved.Stats, Levels(saved.Skills.Select(k => (k.Id, k.Level)))));
        }

        return result;
    }

    private static GearChar MakeChar(string name, int classCode, string? className, int level, IReadOnlyList<GearPiece> pieces, IReadOnlyDictionary<int, int>? stats, IReadOnlyDictionary<int, int>? skills)
    {
        string cls = className ?? "?";
        string key = cls.ToLowerInvariant() switch { "spiritmaster" => "elementalist", "brawler" => "fighter", var other => other };
        string race = Aion2SkillNames.FactionOfCode(classCode) == "Asmodian" ? "dark" : "light";
        return new GearChar(name, key, cls, level, race, pieces, stats, skills);
    }

    private static Dictionary<int, int> Levels(IEnumerable<(int Id, int Level)> skills) => skills.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.Max(s => s.Level));

    private void Show(int character)
    {
        _charIndex = character;
        _selected = PlanKey;
        Render();
        _detailScroll.ScrollToTop();
    }

    // ---------------------------------------------------------------- the page

    /// <summary>The names of the characters stand in one line with the rest, or in a line of their own when that is too narrow.</summary>
    private void FitHead()
    {
        double Needs(FrameworkElement e)
        {
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return e.DesiredSize.Width;
        }

        var head = (Grid)_chips.Parent;
        if (head.ActualWidth <= 0)
        {
            return;
        }

        // in a small window the questions before the two choices go first, then the class
        FrameworkElement[] questions = _asks.ToArray();
        foreach (FrameworkElement part in questions.Append(_who))
        {
            part.Visibility = Visibility.Visible;
        }

        foreach (FrameworkElement[] part in new[] { questions, new FrameworkElement[] { _who } })
        {
            if (Needs(_title) + 14 + Needs(_purpose) + Needs(_who) > head.ActualWidth)
            {
                foreach (FrameworkElement one in part)
                {
                    one.Visibility = Visibility.Collapsed;
                }
            }
        }

        bool own = Needs(_title) + _chips.Children.OfType<FrameworkElement>().Sum(Needs) + 28 + Needs(_purpose) + Needs(_who) > head.ActualWidth;
        head.InvalidateMeasure(); // the parts were measured without a limit
        if (GetRow(_chips) == (own ? 1 : 0))
        {
            return;
        }

        SetRow(_chips, own ? 1 : 0);
        SetColumn(_chips, own ? 0 : 1);
        SetColumnSpan(_chips, own ? 4 : 1);
        _chips.Margin = own ? new Thickness(-4, 6, 0, 0) : new Thickness(14, 0, 14, 0);
    }

    private void Render()
    {
        _title.Text = Loc("Hub.GearCalc");
        _chips.Children.Clear();
        _purpose.Children.Clear();
        _asks.Clear();
        _list.Children.Clear();
        _foot.Children.Clear();
        _entries.Clear();
        _detail.Child = null;
        _sheet = null;

        _charIndex = Math.Clamp(_charIndex, 0, Math.Max(0, _chars.Count - 1));
        GearChar? c = _chars.ElementAtOrDefault(_charIndex);
        for (int i = 0; i < _chars.Count; i++)
        {
            int index = i;
            _chips.Children.Add(NameChip(_chars[i].Name, i == _charIndex, () => Show(index)));
        }

        _who.Text = c is null ? "" : $"{Data.ClassCatalog.DisplayName(c.ClassName, UiLanguage)} · {Loc(c.Race == "dark" ? "Settings.FarmMap.Asmodians" : "Settings.FarmMap.Elyos")} · {c.Level}";
        string? problem = _data is null ? "GearCalc.NoData" : c is null ? "GearCalc.NoCharacter" : _data.Classes.ContainsKey(c.ClassKey) ? null : "GearCalc.NoClass";
        _message.Text = problem is null ? "" : Loc(problem);
        _body.Visibility = problem is null ? Visibility.Visible : Visibility.Collapsed;
        if (problem is not null)
        {
            return;
        }

        _classKey = c!.ClassKey;
        if (_data!.PriosPvp.Count > 0)
        {
            TextBlock ask = HubLook.Text(Loc("GearCalc.Purpose"), "Brush.TextSubtle", 13);
            ask.Margin = new Thickness(0, 0, 9, 0);
            _purpose.Children.Add(ask);
            _asks.Add(ask);
            _purpose.Children.Add(HubLook.Switch(new (string, bool, Action, string?)[]
            {
                ("PvE", !_pvp, () => Set(false, _byStone), Loc("GearCalc.Purpose.Pve")),
                ("PvP", _pvp, () => Set(true, _byStone), Loc("GearCalc.Purpose.Pvp")),
            }, 13));
            _purpose.Children.Add(GuideButton(_data.GuideOf(_pvp, _pvp ? _guidePvp : _guide)!));
        }

        _sheet = Read(_data, c!, _pvp, _pvp ? _guidePvp : _guide);
        if (_sheet.Slots.All(s => s.Key != _selected))
        {
            _selected = PlanKey;
        }

        FillList(_sheet);
        FillFoot(_sheet);
        FitFoot();
        FitHead();
        _entries[_selected].Mark(true);
        ShowDetail();
    }

    /// <summary>Everything the page says about a character: each slot with its notes, and the plan over all of them.</summary>
    private static Sheet Read(GearCalcData data, GearChar c, bool pvp, string guideKey)
    {
        GearCalcData.AttributeSuffix = Loc("GearCalc.AttributeSuffix");
        double? Own(string token, IReadOnlyDictionary<int, int>? stats) => CharacterPage.StatTotal(data.StatName(token, "en"), stats);
        pvp &= data.PriosPvp.Count > 0;
        GearGuide guide = data.GuideOf(pvp, guideKey)!;
        GearReserve? reserve = !pvp && c.Stats is { Count: > 0 } own ? new GearReserve(data, own, Own) : null; // the limits are Ludra's
        data = data.For(c.ClassKey, token => Own(token, c.Stats), skill => c.SkillLevels is { } levels && levels.TryGetValue(skill, out int at) ? at : null, pvp, guideKey);
        GearClassDef cls = data.Classes[c.ClassKey];
        var rows = data.Slots.Where(slot => slot.Key != "offhand" || cls.Offhand.Length > 0).SelectMany(slot => slot.Indexes.Select(index => (Slot: slot, Index: index, Piece: c.Pieces.FirstOrDefault(p => p.SlotIndex == index))))
            .Select(r => (r.Slot, r.Index, r.Piece, Rating: r.Piece is null ? null : GearScoring.Rate(data, r.Slot.Key, c.ClassKey, r.Piece.ItemId, r.Piece.Stats, r.Piece.Skills, UiLanguage))).ToList();
        GearPlan plan = GearPlan.Make(data, c.Race, c.ClassKey, rows.Where(r => r.Piece is not null).Select(r => (r.Slot.Key, r.Index, r.Piece!.ItemId, r.Rating)), reserve);
        GearStonePlan stones = GearStonePlan.Make(data, c.ClassKey, plan, c.Stats, reserve, token => data.AtCap(token, t => Own(t, c.Stats)), pvp);
        Dictionary<string, int>? best = data.Best.GetValueOrDefault(c.Race)?.GetValueOrDefault(c.ClassKey);
        return new Sheet(data, c, rows.Select(r =>
        {
            GearItem? own = r.Piece is null ? null : data.Items.GetValueOrDefault(r.Piece.ItemId);
            int bestId = best?.GetValueOrDefault(r.Slot.Key) ?? 0;
            int level = own?.Level ?? (r.Piece is null ? 0 : Aion2ItemCatalog.Find(r.Piece.ItemId)?.ItemLevel ?? 0);
            return new SlotView(r.Slot, r.Index, r.Piece, level, own, bestId, data.Items.GetValueOrDefault(bestId), r.Rating, plan.Pieces.FirstOrDefault(p => p.Index == r.Index), r.Piece is not null && data.DeadEnd(r.Piece.ItemId));
        }).ToList(), plan, stones, pvp, guide);
    }

    /// <summary>The same for a character of the profile; null when the guide has nothing for its class.</summary>
    internal static Sheet? SheetFor(GearCalcData data, string name, int classCode, string className, int level, IEnumerable<Aion2EquippedItem> worn, IReadOnlyDictionary<int, int>? stats, IEnumerable<Aion2SkillEntry> skills)
    {
        GearChar c = MakeChar(name, classCode, className, level, worn.Select(PieceOf).ToList(), stats, Levels(skills.Select(k => (k.SkillId, k.Level))));
        MeterSettings s = MeterSettings.Load();
        return data.Classes.ContainsKey(c.ClassKey) ? Read(data, c, s.GearCalcPvp, s.GearCalcPvp ? s.GearCalcGuidePvp : s.GearCalcGuide) : null;
    }

    private static GearPiece PieceOf(Aion2EquippedItem e) => new(e.SlotIndex, e.ItemId, e.Enchant, e.Stones, e.Stats, e.SkillBonuses);

    private void ShowDetail()
    {
        if (_sheet is { } sheet)
        {
            _detail.Child = sheet.Slots.FirstOrDefault(s => s.Key == _selected) is { } slot ? SlotPage(sheet, slot) : PlanPage(sheet);
        }
    }

    // ---------------------------------------------------------------- the list

    private void FillList(Sheet v)
    {
        AddEntry(PlanKey, PlanEntry(v.Plan, _byStone ? StoneLine(v.Stones) : null), Loc("GearCalc.Plan.Title"), 42, Alpha(Tone("Brush.Heal"), 0x14));

        string group = "";
        foreach (SlotView s in v.Slots)
        {
            if (s.Slot.Group != group)
            {
                Grid head = Columns(-1, 38, 46);
                head.Margin = new Thickness(8, 5, 6, 2);
                Put(head, HubLook.Text(Loc("GearCalc.Group." + s.Slot.Group), "Brush.TextMuted", 12.5, true), 0);
                if (group.Length == 0)
                {
                    PutHeads(head);
                }

                group = s.Slot.Group;
                _list.Children.Add(head);
            }

            AddEntry(s.Key, ListRow(s), s.Piece is null ? Loc("GearCalc.NotRead.Title") : NameOf(s.Piece.ItemId), 38, Brushes.Transparent);
        }
    }

    /// <summary>What to change first, in two lines.</summary>
    internal static Grid PlanEntry(GearPlan plan, string? line = null)
    {
        Grid first = Columns(26, -1);
        Put(first, HubLook.Icon("up", 18, "Brush.Heal", 1.9), 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        words.Children.Add(Words(Loc("GearCalc.Plan.Title"), Ink("Brush.Heal"), 12.5, true));
        words.Children.Add(HubLook.Text(line ?? PlanLine(plan), "Brush.TextSubtle", 11.5));
        Put(first, words, 1);
        return first;
    }

    private static string PlanLine(GearPlan plan) =>
        plan.Pieces.Count == 0 ? Loc("GearCalc.Plan.Low")
        : plan.Steps.Count == 0 ? string.Format(Loc("GearCalc.Plan.SubNone"), Percent(plan.Now))
        : string.Format(Loc(plan.Steps.Count == 1 ? "GearCalc.Plan.SubOne" : "GearCalc.Plan.Sub"), plan.Steps.Count, Percent(plan.Now), Percent(plan.Then));

    private void AddEntry(string key, UIElement content, string name, double height, Brush rest)
    {
        var frame = new Border { Height = height, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(4, 0, 6, 0), Child = content };
        var button = new PlainButton(frame, name, () => Select(key)) { Margin = new Thickness(0, 0, 0, 2) };
        bool on = false;
        void Paint()
        {
            Color accent = Tone("Brush.Accent");
            frame.Background = on ? Across(Color.FromArgb(0x33, accent.R, accent.G, accent.B), Color.FromArgb(0x10, accent.R, accent.G, accent.B)) : button.IsMouseOver ? Solid(Tone("Brush.Control")) : rest;
            frame.BorderBrush = on ? Alpha(accent, 0x88) : Brushes.Transparent;
        }

        button.MouseEnter += (_, _) => Paint();
        button.MouseLeave += (_, _) => Paint();
        Paint();
        _entries[key] = (button, chosen =>
        {
            on = chosen;
            Paint();
        });
        _list.Children.Add(button);
    }

    private static Grid ListRow(SlotView s)
    {
        if (s.Piece is not { } piece)
        {
            return PieceRow(s.BestId, null, s.Best is null ? Array.Empty<Run>() : new[] { new Run($"{Loc("GearCalc.BestOption")}: {NameOf(s.BestId)}") }, null, null, Loc("GearCalc.Tip.NotRead"));
        }

        var about = new List<Run>();
        if (s.Reached)
        {
            about.Add(new Run(Loc("GearCalc.BestOption")) { Foreground = Ink("Brush.Heal") });
        }
        else if (s.Best is not null && s.Level > 0)
        {
            // "Level 98 → 126": where it goes is the brighter half
            string change = string.Format(Loc("GearCalc.LevelChange"), s.Level, s.Best.Level);
            int arrow = Math.Max(0, change.IndexOf('→'));
            about.Add(new Run(change[..arrow]));
            about.Add(new Run(change[arrow..]) { Foreground = Solid(Tone("Brush.TextSubtle")) });
        }

        about.Add(new Run((about.Count > 0 ? " · " : "") + (s.Rating is { Total: > 0 } r ? string.Format(Loc("GearCalc.InGuideShort"), r.InGuide, r.Total) : Loc("GearCalc.NoLines"))));
        return PieceRow(piece.ItemId, piece.Enchant, about, s.Rating?.ItemTier, s.Goal?.Now, WhyNoGoal(s));
    }

    /// <summary>A piece in a list, here and on the equipment page of the profile: its picture, the name with a line about it, the note of the item and how much of the guide's goal it reaches.</summary>
    /// <param name="enchant">Null for a place whose piece was not read: the picture is then the one of the best option.</param>
    /// <param name="whyNoGoal">The tooltip of the dash; null for a piece the guide has no goal for.</param>
    internal static Grid PieceRow(int itemId, int? enchant, IEnumerable<Run> about, string? tier, double? goal, string? whyNoGoal)
    {
        Grid row = Columns(36, -1, 38, 46);
        Put(row, ItemIcon(itemId, 34, 7, enchant is null ? 0.45 : 1), 0);

        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };
        TextBlock name = HubLook.Text(enchant is null ? Loc("GearCalc.NotRead.Title") : NameOf(itemId), enchant is null ? "Brush.TextMuted" : "Brush.Text", 12.5, true);
        name.ToolTip = name.Text;
        TextBlock line = HubLook.Text("", "Brush.TextMuted", 11.5);
        if (enchant > 0)
        {
            line.Inlines.Add(new Run("+" + enchant) { FontFamily = HubLook.Numbers, FontWeight = FontWeights.Bold, Foreground = Ink("Brush.Accent") });
            line.Inlines.Add(new Run("  "));
        }

        line.Inlines.AddRange(about);
        line.ToolTip = string.Concat(line.Inlines.OfType<Run>().Select(run => run.Text));
        names.Children.Add(name);
        names.Children.Add(line);
        Put(row, names, 1);
        SetColumnSpan(names, tier is null && goal is null && whyNoGoal is null ? 3 : 1);
        if (tier is not null)
        {
            FrameworkElement badge = TierBadge(tier);
            badge.HorizontalAlignment = HorizontalAlignment.Center;
            Put(row, badge, 2);
        }

        if (goal is { } percent)
        {
            string tone = GoalTone(percent);
            var reached = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 38, HorizontalAlignment = HorizontalAlignment.Right, ToolTip = Loc("GearCalc.Tip.Goal") };
            TextBlock number = HubLook.Number(Percent(percent), 12.5);
            number.Foreground = Ink(tone);
            number.HorizontalAlignment = HorizontalAlignment.Right;
            Grid bar = HubLook.Bar(percent / 100, tone, 4);
            bar.Margin = new Thickness(0, 3, 0, 0);
            reached.Children.Add(number);
            reached.Children.Add(bar);
            Put(row, reached, 3);
        }
        else if (whyNoGoal is not null)
        {
            TextBlock none = HubLook.Text("–", "Brush.TextMuted", 13);
            none.HorizontalAlignment = HorizontalAlignment.Center;
            none.ToolTip = whyNoGoal;
            Put(row, none, 3);
        }

        return row;
    }

    /// <summary>The names of the last two columns of such a list.</summary>
    internal static void PutHeads(Grid head)
    {
        TextBlock item = HubLook.Text(Loc("GearCalc.Item"), "Brush.TextMuted", 11), goal = HubLook.Text(Loc("GearCalc.Goal"), "Brush.TextMuted", 11);
        item.HorizontalAlignment = HorizontalAlignment.Center;
        item.Margin = new Thickness(-8, 0, -8, 0); // the word may be wider than the notes under it
        goal.HorizontalAlignment = HorizontalAlignment.Right;
        Put(head, item, 1);
        Put(head, goal, 2);
    }

    /// <summary>What the notes of the items mean.</summary>
    internal static WrapPanel TierNotes()
    {
        var notes = new WrapPanel();
        foreach ((string tier, string text) in new[] { ("S+", Loc("GearCalc.Tier.Craft")), ("S", Loc("GearCalc.Tier.S")), ("A", "70–85"), ("B", "54–69"), ("C", "45–53"), ("D", Loc("GearCalc.Tier.Below")) })
        {
            var note = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 4) };
            note.Children.Add(TierBadge(tier, 24, 17, 11));
            TextBlock words = HubLook.Text(text, "Brush.TextMuted", 11.5);
            words.Margin = new Thickness(5, 0, 0, 0);
            note.Children.Add(words);
            notes.Children.Add(note);
        }

        return notes;
    }

    private void FillFoot(Sheet v)
    {
        string rolls = Loc("GearCalc.RollsRules"), source = SourceText(v);
        _print.Children.Clear();
        _print.Children.Add(Note(rolls));
        _print.Children.Add(Note(source));
        _foot.ToolTip = rolls + "\n" + source;
        _foot.Children.Add(TierNotes());
        _foot.Children.Add(_print);
    }

    /// <summary>Where only the small print would make the list scroll (a maximised window on a Full HD screen), it stays in the tooltip.</summary>
    private void FitFoot()
    {
        double room = Math.Floor(_listScroll.ActualHeight);
        _left.MinHeight = 0;
        _print.Visibility = Visibility.Visible;
        _left.Measure(new Size(_listScroll.ActualWidth, double.PositiveInfinity));
        double over = _left.DesiredSize.Height - room;
        _print.Visibility = room > 0 && over > 0 && over <= _print.DesiredSize.Height ? Visibility.Collapsed : Visibility.Visible;
        _left.MinHeight = room;
    }

    // ---------------------------------------------------------------- small parts

    private static Brush Across(Color left, Color right) => Fixed(new LinearGradientBrush(left, right, 0));

    /// <summary>A deep ground in a colour of the theme (the ends of the large card on top).</summary>
    private static Color Deep(string key) => ThemeManager.IsDark(Tone("Brush.Panel")) ? ThemeManager.Mix(Tone(key), Colors.Black, 0.8) : ThemeManager.Mix(Tone("Brush.Panel"), Tone(key), 0.22);

    private static string Percent(double value) => value.ToString("0", CultureInfo.CurrentCulture) + " %";

    private static string NameOf(int itemId) => Aion2ItemNames.NameOf(itemId, UiLanguage) ?? "#" + itemId;

    private static TextBlock Words(string text, Brush ink, double size, bool bold = false)
    {
        TextBlock words = HubLook.Text(text, "Brush.Text", size, bold);
        words.Foreground = ink;
        return words;
    }

    /// <summary>How wide a text is.</summary>
    private static double Wide(string text, double size, bool bold = false) => Wide(HubLook.Text(text, "Brush.Text", size, bold));

    private static double Wide(TextBlock block)
    {
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(block.DesiredSize.Width);
    }

    /// <summary>The character has as much of the stat as the guide calls enough.</summary>
    private static bool AtCap(Sheet v, string token) => v.Data.AtCap(token, t => Total(v, t));

    private static double? Total(Sheet v, string token) => CharacterPage.StatTotal(v.Data.StatName(token, "en"), v.Char.Stats);

    /// <summary>How much of these stats is enough and how much the character has.</summary>
    private static string CapsText(Sheet v, IEnumerable<string> tokens) => string.Join(Marks.Comma, tokens.OrderBy(t => v.Data.Caps[t]).Select(t => Total(v, t) is { } own
        ? string.Format(Loc("GearCalc.Also.Cap"), v.Data.StatName(t, UiLanguage), v.Data.Caps[t].ToString("N0", CultureInfo.CurrentCulture), own.ToString("N0", CultureInfo.CurrentCulture))
        : $"{v.Data.StatName(t, UiLanguage)} ~{v.Data.Caps[t].ToString("N0", CultureInfo.CurrentCulture)}"));

    /// <summary>The flag of a limit that has been reached.</summary>
    private static InlineUIContainer CapFlag(Thickness margin)
    {
        System.Windows.Shapes.Path flag = HubLook.Icon("flag", 12, null, 2);
        flag.Stroke = Ink("Brush.Accent");
        flag.Margin = margin;
        return new InlineUIContainer(flag) { BaselineAlignment = BaselineAlignment.Center };
    }

    /// <summary>Behind a stat that has reached the limit known today: a flag, with words where there is room. It is only a hint, the player decides whether to replace such a line.</summary>
    private static void MarkCap(TextBlock text, Sheet v, string token, bool words = true)
    {
        if (!AtCap(v, token))
        {
            return;
        }

        text.Inlines.Add(CapFlag(new Thickness(7, 0, 1, 0)));
        if (words)
        {
            text.Inlines.Add(new Run(" " + Loc("GearCalc.AtCap")) { Foreground = Ink("Brush.Accent"), FontSize = 11.5, FontWeight = FontWeights.Normal });
        }

        text.ToolTip = (text.ToolTip is string tip ? tip + "\n" : "") + Loc("GearCalc.AtCap") + Marks.Colon + string.Format(Loc("GearCalc.AtCap.Text"), CapsText(v, v.Data.CapsOf(token)));
    }

    /// <summary>Small print that wraps.</summary>
    private static TextBlock Note(string text)
    {
        TextBlock note = HubLook.Text(text, "Brush.TextMuted", 11.5);
        note.TextWrapping = TextWrapping.Wrap;
        return note;
    }

    /// <summary>A sentence of the texts with what stands for {0}, {1}, … in colours of their own.</summary>
    private static TextBlock Sentence(string format, double size, string brush, params (string Text, Brush Ink)[] parts)
    {
        TextBlock line = HubLook.Text("", brush, size);
        line.TextWrapping = TextWrapping.Wrap;
        foreach (string piece in Regex.Split(format, @"(\{\d\})").Where(p => p.Length > 0))
        {
            line.Inlines.Add(piece.Length == 3 && piece[0] == '{' && parts.ElementAtOrDefault(piece[1] - '0') is { Text: not null } part
                ? new Run(part.Text) { Foreground = part.Ink, FontWeight = FontWeights.SemiBold }
                : new Run(piece));
        }

        return line;
    }

    /// <summary>The note of a piece or of its rolls on its colour; the best one is filled.</summary>
    private static Border TierBadge(string tier, double width = 30, double height = 22, double size = 13)
    {
        Color color = TierColors.GetValueOrDefault(tier, TierColors["F"]);
        bool top = tier == "S+";
        TextBlock letter = HubLook.Number(tier, size);
        letter.Foreground = Solid(top ? Color.FromRgb(0x3A, 0x26, 0x00) : ThemeManager.Readable(color));
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        return new Border { Width = width, Height = height, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center, Background = top ? Solid(color) : Alpha(color, 0x2B), Child = letter };
    }

    /// <summary>The colour of an item's grade (the one the character window uses).</summary>
    private static Color GradeColor(int itemId) => CharacterPage.GradeColors.GetValueOrDefault(Aion2ItemNames.GradeOf(itemId), CharacterPage.GradeColors[1]);

    /// <summary>The picture of an item on a ground in the colour of its grade; <paramref name="ring"/> marks it.</summary>
    private static RoundedBox ItemIcon(int itemId, double size, double radius, double opacity = 1, Color? ring = null) => ItemPicture(itemId, GradeColor(itemId), size, radius, opacity, ring);

    /// <summary>A soft light in a colour around what stands on it.</summary>
    private static Grid OnGlow(FrameworkElement icon, Color color, double radius, double blur, double strength)
    {
        var light = new Border { Width = icon.Width, Height = icon.Height, CornerRadius = new CornerRadius(radius), Background = Solid(color), Effect = new DropShadowEffect { BlurRadius = blur, ShadowDepth = 0, Color = color, Opacity = strength } };
        return new Grid { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { light, icon } };
    }

    /// <summary>The large picture of an item with its plus level at the corner.</summary>
    private static Grid LargeIcon(int itemId, double size, int enchant)
    {
        Grid icon = OnGlow(ItemIcon(itemId, size, 12, 1, GradeColor(itemId)), GradeColor(itemId), 12, 30, 0.4);
        if (enchant > 0)
        {
            TextBlock plus = HubLook.Number("+" + enchant, size > 70 ? 16 : 14);
            plus.Foreground = Ink("Brush.Accent");
            icon.Children.Add(new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 0, -7, -7), Background = Solid(Tone("Brush.Window")), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Child = plus });
        }

        return icon;
    }

    private static string RangeText(GearCalcData data, GearPoolEntry e)
    {
        if (GearWeights.IsSkill(e.Token))
        {
            return data.SkillLevels.TryGetValue(e.Token, out var skill) ? string.Format(Loc("GearCalc.SkillGoal"), skill.Level, skill.Goal) : Loc("GearCalc.Level1");
        }

        GearStatDef? def = data.Stats.GetValueOrDefault(e.Token);
        return GearScoring.FormatValue(def, e.Min) + " – " + GearScoring.FormatValue(def, e.Max);
    }

    /// <summary>How often a line comes: its weight among all the lines that can come.</summary>
    private static string ChanceText(double weight, double all) => all <= 0 ? "–" : (100 * weight / all).ToString("0.#", CultureInfo.CurrentCulture) + " %";

    /// <summary>A small bar and the number it stands for.</summary>
    private static StackPanel BarAndNumber(double value, double width, string? words = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Grid bar = HubLook.Bar(value / 100, "Brush.Accent", 6);
        bar.Width = width;
        bar.VerticalAlignment = VerticalAlignment.Center;
        TextBlock number = HubLook.Text(words ?? value.ToString("0", CultureInfo.CurrentCulture), "Brush.Text", 12.5, true);
        number.Margin = new Thickness(7, 0, 0, 0);
        row.Children.Add(bar);
        row.Children.Add(number);
        return row;
    }
}
