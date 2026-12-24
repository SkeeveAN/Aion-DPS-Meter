using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;

namespace AionDPS.Ui;

/// <summary>One piece a character wears, as the gear calculator reads it.</summary>
public sealed record GearPiece(int SlotIndex, int ItemId, int Enchant, IReadOnlyList<Aion2Stone>? Stones, IReadOnlyList<Aion2RolledStat>? Stats, IReadOnlyList<Aion2SkillBonus>? Skills);

/// <summary>A character the gear calculator can look at: the one in the game and the ones the client has saved. <paramref name="Stats"/>: the values behind its stat window.</summary>
public sealed record GearChar(string Name, string ClassKey, string ClassName, int Level, string Race, IReadOnlyList<GearPiece> Pieces, IReadOnlyDictionary<int, int>? Stats = null);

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

    private const double CardGap = 12;

    /// <summary>A slot of the character: the piece it wears there, the best one and what the calculator says about it.</summary>
    private sealed record SlotView(GearSlotDef Slot, int Index, GearPiece? Piece, int Level, GearItem? Own, int BestId, GearItem? Best, GearRating? Rating, GearPlanPiece? Goal)
    {
        public string Key => Slot.Key + ":" + Index;

        public bool Jewelry => Slot.Group == "jewelry";

        /// <summary>The piece is as good as the best item: a crafted piece when the best one is crafted, else at least its level.</summary>
        public bool Reached => Own is not null && Best is not null && Own.Level >= Best.Level && (Best.Kind != "craft" || Own.Kind == "craft");
    }

    private sealed record Sheet(GearCalcData Data, GearChar Char, IReadOnlyList<SlotView> Slots, GearPlan Plan);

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
    private readonly TextBlock _who = HubLook.Text("", "Brush.TextSubtle", 13);
    private readonly TextBlock _message = HubLook.Text("", "Brush.TextSubtle", 14);
    private readonly Grid _body = new();
    private readonly StackPanel _list = new();
    private readonly StackPanel _foot = new() { Margin = new Thickness(4, 10, 4, 0), Background = Brushes.Transparent };
    private readonly StackPanel _print = new() { Margin = new Thickness(0, 3, 0, 0) };
    private readonly Grid _left = new();
    private readonly QuietScroll _listScroll;
    private readonly Border _detail = new();
    private readonly QuietScroll _detailScroll;
    private readonly Dictionary<string, (PlainButton Button, Action<bool> Mark)> _entries = new();
    private readonly Dictionary<string, BitmapImage?> _images = new();
    private List<GearChar> _chars = new();
    private int _charIndex;
    private string _selected = PlanKey;
    private string _signature = "";
    private Sheet? _sheet;
    private double _width = 786;

    /// <summary>The margin of the page at the sides.</summary>
    private const double Edge = 16;

    public GearCalcPage(Func<Aion2EntityDirectory?> directory, IReadOnlyList<GearChar>? fixture = null)
    {
        _directory = directory;
        _fixture = fixture;
        _data = GearCalcData.Load();
        Margin = new Thickness(Edge, 14, Edge, 14);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        Grid head = Columns(0, -1, 0);
        head.MinHeight = 34;
        head.Margin = new Thickness(0, 0, 0, 10);
        Put(head, _title, 0);
        Put(head, _chips, 1);
        Put(head, _who, 2);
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
            _detail.MinHeight = Math.Floor(e.NewSize.Height);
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

    /// <summary>Another character and entry for the picture mode; "ring" is the first ring.</summary>
    internal void ChooseForRender(string? character, string? key)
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
                result.Add(MakeChar(me.Name, me.ClassCode, cls, me.Level, worn, live.LocalStats));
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
                    saved.Equipment.Select(e => new GearPiece(e.Slot, e.ItemId, e.Enchant, e.Stones, e.Stats, e.SkillBonuses)).ToList(), saved.Stats));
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

    private static GearChar MakeChar(string name, int classCode, string? className, int level, IReadOnlyList<GearPiece> pieces, IReadOnlyDictionary<int, int>? stats)
    {
        string cls = className ?? "?";
        string key = cls.ToLowerInvariant() switch { "spiritmaster" => "elementalist", var other => other };
        string race = Aion2SkillNames.FactionOfCode(classCode) == "Asmodian" ? "dark" : "light";
        return new GearChar(name, key, cls, level, race, pieces, stats);
    }

    private void Show(int character)
    {
        _charIndex = character;
        _selected = PlanKey;
        Render();
        _detailScroll.ScrollToTop();
    }

    // ---------------------------------------------------------------- the page

    private void Render()
    {
        GearCalcData.AttributeSuffix = Loc("GearCalc.AttributeSuffix");
        _title.Text = Loc("Hub.GearCalc");
        _chips.Children.Clear();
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
            _chips.Children.Add(CharacterChip(_chars[i].Name, i == _charIndex, () => Show(index)));
        }

        _who.Text = c is null ? "" : $"{Data.ClassCatalog.DisplayName(c.ClassName, UiLanguage)} · {Loc(c.Race == "dark" ? "Settings.FarmMap.Asmodians" : "Settings.FarmMap.Elyos")} · {c.Level}";
        string? problem = _data is null ? "GearCalc.NoData" : c is null ? "GearCalc.NoCharacter" : _data.Classes.ContainsKey(c.ClassKey) ? null : "GearCalc.NoClass";
        _message.Text = problem is null ? "" : Loc(problem);
        _body.Visibility = problem is null ? Visibility.Visible : Visibility.Collapsed;
        if (problem is not null)
        {
            return;
        }

        _sheet = Read(_data!, c!);
        if (_sheet.Slots.All(s => s.Key != _selected))
        {
            _selected = PlanKey;
        }

        FillList(_sheet);
        FillFoot(_sheet.Data);
        FitFoot();
        _entries[_selected].Mark(true);
        ShowDetail();
    }

    /// <summary>Everything the page says about a character: each slot with its notes, and the plan over all of them.</summary>
    private static Sheet Read(GearCalcData data, GearChar c)
    {
        GearClassDef cls = data.Classes[c.ClassKey];
        var rows = data.Slots.Where(slot => slot.Key != "offhand" || cls.Offhand.Length > 0).SelectMany(slot => slot.Indexes.Select(index => (Slot: slot, Index: index, Piece: c.Pieces.FirstOrDefault(p => p.SlotIndex == index))))
            .Select(r => (r.Slot, r.Index, r.Piece, Rating: r.Piece is null ? null : GearScoring.Rate(data, r.Slot.Key, c.ClassKey, r.Piece.ItemId, r.Piece.Stats, r.Piece.Skills, UiLanguage))).ToList();
        GearPlan plan = GearPlan.Make(data, c.Race, c.ClassKey, rows.Where(r => r.Piece is not null).Select(r => (r.Slot.Key, r.Index, r.Piece!.ItemId, r.Rating)));
        Dictionary<string, int>? best = data.Best.GetValueOrDefault(c.Race)?.GetValueOrDefault(c.ClassKey);
        return new Sheet(data, c, rows.Select(r =>
        {
            GearItem? own = r.Piece is null ? null : data.Items.GetValueOrDefault(r.Piece.ItemId);
            int bestId = best?.GetValueOrDefault(r.Slot.Key) ?? 0;
            int level = own?.Level ?? (r.Piece is null ? 0 : Aion2ItemCatalog.Find(r.Piece.ItemId)?.ItemLevel ?? 0);
            return new SlotView(r.Slot, r.Index, r.Piece, level, own, bestId, data.Items.GetValueOrDefault(bestId), r.Rating, plan.Pieces.FirstOrDefault(p => p.Index == r.Index));
        }).ToList(), plan);
    }

    private void ShowDetail()
    {
        if (_sheet is { } sheet)
        {
            _detail.Child = sheet.Slots.FirstOrDefault(s => s.Key == _selected) is { } slot ? SlotPage(sheet, slot) : PlanPage(sheet);
        }
    }

    private static PlainButton CharacterChip(string name, bool on, Action click)
    {
        var frame = new Border { Height = 30, CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 0, 13, 1), Background = on ? Solid(Tone("Brush.Accent")) : Brushes.Transparent, Child = HubLook.Text(name, on ? "Brush.OnAccent" : "Brush.TextSubtle", 13.5, true) };
        var chip = new PlainButton(frame, name, click) { Margin = new Thickness(0, 0, 4, 0) };
        if (!on)
        {
            chip.MouseEnter += (_, _) => frame.Background = Solid(Tone("Brush.Control"));
            chip.MouseLeave += (_, _) => frame.Background = Brushes.Transparent;
        }

        return chip;
    }

    // ---------------------------------------------------------------- the list

    private void FillList(Sheet v)
    {
        // what to change first
        Grid first = Columns(26, -1);
        Put(first, HubLook.Icon("up", 18, "Brush.Heal", 1.9), 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        words.Children.Add(Words(Loc("GearCalc.Plan.Title"), Ink("Brush.Heal"), 12.5, true));
        words.Children.Add(HubLook.Text(PlanLine(v.Plan), "Brush.TextSubtle", 11.5));
        Put(first, words, 1);
        AddEntry(PlanKey, first, Loc("GearCalc.Plan.Title"), 42, Alpha(Tone("Brush.Heal"), 0x14));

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
                    TextBlock item = HubLook.Text(Loc("GearCalc.Item"), "Brush.TextMuted", 11), goal = HubLook.Text(Loc("GearCalc.Goal"), "Brush.TextMuted", 11);
                    item.HorizontalAlignment = HorizontalAlignment.Center;
                    item.Margin = new Thickness(-8, 0, -8, 0); // the word may be wider than the notes under it
                    goal.HorizontalAlignment = HorizontalAlignment.Right;
                    Put(head, item, 1);
                    Put(head, goal, 2);
                }

                group = s.Slot.Group;
                _list.Children.Add(head);
            }

            AddEntry(s.Key, ListRow(s), NameOf(s.Piece?.ItemId ?? s.BestId), 38, Brushes.Transparent);
        }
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

    private Grid ListRow(SlotView s)
    {
        int shown = s.Piece?.ItemId ?? s.BestId;
        Grid row = Columns(36, -1, 38, 46);
        Put(row, ItemIcon(shown, 34, 7, s.Piece is null ? 0.45 : 1), 0);

        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };
        TextBlock name = HubLook.Text(NameOf(shown), s.Piece is null ? "Brush.TextMuted" : "Brush.Text", 12.5, true);
        name.ToolTip = name.Text;
        TextBlock line = HubLook.Text("", "Brush.TextMuted", 11.5);
        names.Children.Add(name);
        names.Children.Add(line);
        Put(row, names, 1);
        if (s.Piece is null)
        {
            line.Text = Loc("GearCalc.NotRead.Title");
        }
        else
        {
            if (s.Piece.Enchant > 0)
            {
                line.Inlines.Add(new Run("+" + s.Piece.Enchant) { FontFamily = HubLook.Numbers, FontWeight = FontWeights.Bold, Foreground = Ink("Brush.Accent") });
                line.Inlines.Add(new Run("  "));
            }

            if (s.Reached)
            {
                line.Inlines.Add(new Run(Loc("GearCalc.BestOption")) { Foreground = Ink("Brush.Heal") });
            }
            else if (s.Best is not null && s.Level > 0)
            {
                // "Level 98 → 126": where it goes is the brighter half
                string change = string.Format(Loc("GearCalc.LevelChange"), s.Level, s.Best.Level);
                int arrow = Math.Max(0, change.IndexOf('→'));
                line.Inlines.Add(new Run(change[..arrow]));
                line.Inlines.Add(new Run(change[arrow..]) { Foreground = Solid(Tone("Brush.TextSubtle")) });
            }

            line.Inlines.Add(new Run((s.Reached || s.Best is not null && s.Level > 0 ? " · " : "") + (s.Rating is { Total: > 0 } r ? string.Format(Loc("GearCalc.InGuideShort"), r.InGuide, r.Total) : Loc("GearCalc.NoLines"))));
            line.ToolTip = string.Concat(line.Inlines.OfType<Run>().Select(run => run.Text));
        }

        if (s.Rating is { } rating)
        {
            FrameworkElement badge = TierBadge(rating.ItemTier);
            badge.HorizontalAlignment = HorizontalAlignment.Center;
            Put(row, badge, 2);
        }

        if (s.Goal is { } goal)
        {
            string tone = GoalTone(goal.Now);
            var reached = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 38, HorizontalAlignment = HorizontalAlignment.Right, ToolTip = Loc("GearCalc.Tip.Goal") };
            TextBlock number = HubLook.Number(Percent(goal.Now), 12.5);
            number.Foreground = Ink(tone);
            number.HorizontalAlignment = HorizontalAlignment.Right;
            Grid bar = HubLook.Bar(goal.Now / 100, tone, 4);
            bar.Margin = new Thickness(0, 3, 0, 0);
            reached.Children.Add(number);
            reached.Children.Add(bar);
            Put(row, reached, 3);
        }
        else
        {
            TextBlock none = HubLook.Text("–", "Brush.TextMuted", 13);
            none.HorizontalAlignment = HorizontalAlignment.Center;
            none.ToolTip = Loc(s.Piece is null ? "GearCalc.Tip.NotRead" : s.Own is null ? "GearCalc.Tip.NoData" : GearPlan.IsQuestBracelet(s.Slot.Key, s.Own) ? "GearCalc.Tip.Quest" : "GearCalc.NoLinesRead");
            Put(row, none, 3);
        }

        return row;
    }

    private void FillFoot(GearCalcData data)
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

        string rolls = Loc("GearCalc.RollsRules"), source = string.Format(Loc("GearCalc.Source"), data.GuideDate);
        _print.Children.Clear();
        _print.Children.Add(Note(rolls));
        _print.Children.Add(Note(source));
        _foot.ToolTip = rolls + "\n" + source;
        _foot.Children.Add(notes);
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

    private static Color Tone(string key) => ((SolidColorBrush)ThemeManager.Resolve(key, Colors.Gray)).Color;

    private static Brush Solid(Color c) => Fixed(new SolidColorBrush(c));

    private static Brush Alpha(Color c, byte a) => Solid(Color.FromArgb(a, c.R, c.G, c.B));

    private static Brush Across(Color left, Color right) => Fixed(new LinearGradientBrush(left, right, 0));

    private static Brush Fixed(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    /// <summary>A colour of the theme as writing on a card: light or dark enough to be read there.</summary>
    private static Brush Ink(string key) => Solid(ThemeManager.Readable(Tone(key)));

    /// <summary>A deep ground in a colour of the theme (the ends of the large card on top).</summary>
    private static Color Deep(string key) => ThemeManager.IsDark(Tone("Brush.Panel")) ? ThemeManager.Mix(Tone(key), Colors.Black, 0.8) : ThemeManager.Mix(Tone("Brush.Panel"), Tone(key), 0.22);

    /// <summary>The colour of "how good": green, yellow or red.</summary>
    private static string GoalTone(double percent, double middle = 45) => percent >= 80 ? "Brush.Heal" : percent >= middle ? "Brush.Warning" : "Brush.Danger";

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

    private static double? Total(Sheet v, string token) => CharacterWindow.StatTotal(v.Data.StatName(token, "en"), v.Char.Stats);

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

    /// <summary>A grid with these columns: a width, 0 for as wide as needed, a negative number for a share of the room that is left.</summary>
    private static Grid Columns(params double[] widths)
    {
        var grid = new Grid();
        foreach (double width in widths)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width > 0 ? new GridLength(width) : width < 0 ? new GridLength(-width, GridUnitType.Star) : GridLength.Auto });
        }

        return grid;
    }

    private static void Put(Grid grid, UIElement element, int column)
    {
        SetColumn(element, column);
        grid.Children.Add(element);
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
    private static Color GradeColor(int itemId) => CharacterWindow.GradeColors.GetValueOrDefault(Aion2ItemNames.GradeOf(itemId), CharacterWindow.GradeColors[1]);

    /// <summary>The picture of an item on a ground in the colour of its grade; <paramref name="ring"/> marks it.</summary>
    private RoundedBox ItemIcon(int itemId, double size, double radius, double opacity = 1, Color? ring = null)
    {
        Color grade = GradeColor(itemId);
        var ground = new RadialGradientBrush { GradientOrigin = new Point(0.3, 0.25), Center = new Point(0.3, 0.25), RadiusX = 1, RadiusY = 1 };
        ground.GradientStops.Add(new GradientStop(ThemeManager.Mix(Color.FromRgb(0x20, 0x17, 0x0A), grade, 0.55), 0));
        ground.GradientStops.Add(new GradientStop(ThemeManager.Mix(Color.FromRgb(0x0C, 0x0A, 0x08), grade, 0.22), 1));
        var box = new RoundedBox
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(radius), Background = Fixed(ground), BorderBrush = ring is { } mark ? Solid(mark) : Alpha(grade, 0xA6), BorderThickness = new Thickness(ring is null ? 1 : 2),
            Opacity = opacity, VerticalAlignment = VerticalAlignment.Center,
        };
        if (Picture(Aion2Artwork.ItemIconPath(itemId)) is { } image)
        {
            var picture = new Image { Source = image };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            box.Child = picture;
        }

        return box;
    }

    /// <summary>A soft light in a colour around what stands on it.</summary>
    private static Grid OnGlow(FrameworkElement icon, Color color, double radius, double blur, double strength)
    {
        var light = new Border { Width = icon.Width, Height = icon.Height, CornerRadius = new CornerRadius(radius), Background = Solid(color), Effect = new DropShadowEffect { BlurRadius = blur, ShadowDepth = 0, Color = color, Opacity = strength } };
        return new Grid { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { light, icon } };
    }

    /// <summary>The large picture of an item with its plus level at the corner.</summary>
    private Grid LargeIcon(int itemId, double size, int enchant)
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
        GearStatDef? def = data.Stats.GetValueOrDefault(e.Token);
        return GearScoring.FormatValue(def, e.Min) + " – " + GearScoring.FormatValue(def, e.Max);
    }

    /// <summary>How often a line comes: its weight among all the lines that can come.</summary>
    private static string ChanceText(double weight, double all) => all <= 0 ? "–" : (100 * weight / all).ToString("0.#", CultureInfo.CurrentCulture) + " %";

    /// <summary>A small bar and the number it stands for.</summary>
    private static StackPanel BarAndNumber(double value, double width)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Grid bar = HubLook.Bar(value / 100, "Brush.Accent", 6);
        bar.Width = width;
        bar.VerticalAlignment = VerticalAlignment.Center;
        TextBlock number = HubLook.Text(value.ToString("0", CultureInfo.CurrentCulture), "Brush.Text", 12.5, true);
        number.Margin = new Thickness(7, 0, 0, 0);
        row.Children.Add(bar);
        row.Children.Add(number);
        return row;
    }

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
