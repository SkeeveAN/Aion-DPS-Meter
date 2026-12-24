using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.History;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>
/// The best fights of a character, from the fight history on this PC (<see cref="BestFights"/>): purely personal, no comparison with other players and no server. On top the best of all; under it every
/// boss with its picture, the record against it and how the last fight was, beside them the boss clicked on with its last fights (a Nightmare boss with its steps). The history is read on a worker thread,
/// when the page is opened and when a fight was added (no timer).
/// </summary>
public sealed class BestFightsPage : Grid
{
    private sealed record Loaded(List<string> Characters, string Character, List<BossGroup> Groups, HashSet<StoredFight> Openable)
    {
        public List<BossTile> Tiles { get; } = Groups.SelectMany(g => g.Tiles).ToList();
    }

    /// <summary>A line of the list beside the bosses; without a fight a step that is still to come.</summary>
    private sealed record Line(string Name, string More, StoredFight? Fight);

    /// <summary>The kinds of content in the order they have on equal numbers.</summary>
    private static readonly string[] Categories = { "nightmare", "expedition", "transcendence", "worldboss", "ascension", "sanctuary", "hideout", "event" };

    private static readonly Color Steel = Color.FromRgb(0x4B, 0x92, 0xC4);

    private const string OnlyNew = "new";
    private const int NewDays = 7, MostFights = 12;
    private const double TileGap = 8, GroupGap = 22, RowGap = 14, GroupHead = 25, TileHeight = 146, PictureHeight = 98, LineGap = 5, ListHeadHeight = 44;

    private readonly Func<Aion2EntityDirectory?>? _directory;
    private readonly Action<string, int, DateTime, string>? _open;
    private readonly TextBlock _title = Text("", "Brush.Text", 20, true);
    private readonly WrapPanel _names = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _switch = new() { VerticalAlignment = VerticalAlignment.Center }, _head = new(), _pills = new(), _side = new();
    private readonly QuietScroll _wall = new(null, CardGap);
    private readonly Grid _body = Columns(-996, CardGap, -424);
    private readonly Dictionary<string, Border> _frames = new();
    private readonly List<(Border Place, double Top, Func<UIElement> Draw)> _rows = new();
    private readonly Dictionary<string, double> _tops = new(); // where the line of a boss begins
    private int _drawn;
    private Border _detail = new();
    private List<BossTile> _shown = new();
    private (bool Wide, bool Roomy, int Columns, bool Beside) _form;
    private double _pillsNeed;
    private Loaded? _data;
    private bool _loading, _again;

    // what is looked at: the character ("": the one in the game), what a record is measured by, a kind of content or only the new records ("": all), the boss clicked on (null: the one fought last)
    private string _character = "", _only = "";
    private BestMeasure _by = BestMeasure.Idps;
    private string? _picked;

    public BestFightsPage(Func<Aion2EntityDirectory?>? directory = null, Action<string, int, DateTime, string>? open = null)
    {
        _directory = directory;
        _open = open;
        Margin = new Thickness(16, CardGap, 16, 8);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        Grid top = Columns(0, -1, 0);
        top.RowDefinitions.Add(new RowDefinition { MinHeight = 34 });
        top.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Put(top, _title, 0);
        Put(top, _names, 1);
        Put(top, _switch, 2);
        Children.Add(top);
        SetRow(_head, 1);
        Children.Add(_head);

        // the bosses, beside them the one clicked on; in a narrow window everything one below the other
        _body.ColumnDefinitions[2].MaxWidth = 560;
        _body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _body.RowDefinitions.Add(new RowDefinition());
        _body.Margin = new Thickness(0, CardGap, 0, 0);
        SetRow(_wall, 1);
        SetRowSpan(_side, 2);
        Put(_body, _pills, 0);
        Put(_body, _wall, 0);
        Put(_body, _side, 2);
        SetRow(_body, 2);
        Children.Add(_body);

        _wall.SizeChanged += (_, _) =>
        {
            if (_form == Form())
            {
                ShowPicked();
            }
            else
            {
                Render();
            }
        };
        _wall.ScrollChanged += (_, _) => DrawRows();
        FightHistory.Changed += OnHistoryChanged;
        WhoCard.PortraitCame += Render;
        LocalizationManager.Instance.PropertyChanged += OnLanguage;
        Render();
        _ = Reload();
    }

    public void Stop()
    {
        FightHistory.Changed -= OnHistoryChanged;
        WhoCard.PortraitCame -= Render;
        LocalizationManager.Instance.PropertyChanged -= OnLanguage;
    }

    private void OnHistoryChanged() => Dispatcher.BeginInvoke(() => _ = Reload());

    private void OnLanguage(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(Render);

    /// <summary>Room for the bosses and the one clicked on beside each other.</summary>
    private bool Wide => ActualWidth >= 1150 && ActualHeight >= 580;

    /// <summary>Room for the big pictures and numbers on top.</summary>
    private bool Roomy => ActualWidth >= 1390;

    /// <summary>The width the bosses have.</summary>
    private double Room => Wide ? _body.ColumnDefinitions[0].ActualWidth : ActualWidth;

    /// <summary>What the drawing depends on besides the data: while that stays the same, another size of the window only changes the card of the chosen boss. Most instances have three bosses, with a
    /// multiple of three beside each other the rows get full (a boss is about 160 wide).</summary>
    private (bool Wide, bool Roomy, int Columns, bool Beside) Form() => (Wide, Roomy, new[] { 3, 6, 9, 12, 15 }.MinBy(n => Math.Abs(Math.Log((Room + TileGap) / n / 168))), _pillsNeed <= Room);

    private static string Loc(string key) => LocalizationManager.Instance[key];

    private static string Say(string key, params object[] parts) => string.Format(CultureInfo.CurrentCulture, Loc(key), parts);

    /// <summary>Words like "yesterday" and the names of the months are written in the language of the page.</summary>
    private static CultureInfo Words => CultureInfo.GetCultureInfo(LocalizationManager.Instance.Language);

    private static string Num(double n) => Math.Round(n).ToString("N0", CultureInfo.CurrentCulture);

    // ---------------------------------------------------------------- the data (worker thread)

    private async Task Reload()
    {
        if (_loading)
        {
            _again = true; // a fight came in or another character was chosen while reading: read once more afterwards
            return;
        }

        _loading = true;
        try
        {
            do
            {
                _again = false;
                string wanted = _character;
                string? inGame = _directory?.Invoke()?.LocalCharacter?.Name;
                List<string> saved = Aion2CharacterStore.Saved().Where(c => Aion2SkillNames.ClassFromCode(c.ClassCode) is not null).Select(c => c.Name).ToList();
                Loaded loaded = await Task.Run(() => Load(wanted, inGame, saved));
                if (!_again)
                {
                    _data = loaded;
                    _character = loaded.Character;
                    Render();
                }
            }
            while (_again);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CrashLog.Skipped("best fights page", ex);
        }
        finally
        {
            _loading = false;
        }
    }

    private static Loaded Load(string wanted, string? inGame, List<string> saved)
    {
        List<string> names = BestFights.Characters().Union(saved).ToList(); // a character without fights yet can be chosen too
        string character = names.Contains(wanted) ? wanted : inGame is not null && names.Contains(inGame) ? inGame : names.FirstOrDefault() ?? "";
        List<StoredFight> fights = character.Length == 0 ? new() : BestFights.Load(character);
        return new Loaded(names, character, BestModel.Groups(fights, f => BossStages.Of(f.Fight.Npc, f.Fight.Level)), fights.Where(f => File.Exists(f.File)).ToHashSet());
    }

    // ---------------------------------------------------------------- the page

    /// <summary>Something else is looked at: the bosses from the top, the one fought last chosen.</summary>
    private void Show(Action change)
    {
        change();
        _picked = null;
        _wall.ScrollToTop();
        Render();
    }

    private void Render()
    {
        _title.Text = Loc("Hub.Best");
        if (_data is not { } d || ActualWidth == 0)
        {
            return;
        }

        _names.Children.Clear();
        foreach (string name in d.Characters)
        {
            _names.Children.Add(NameChip(name, name == d.Character, () =>
            {
                (_character, _only, _picked) = (name, "", null);
                _wall.ScrollToTop();
                _ = Reload();
            }));
        }

        // in a narrow window the names get a line of their own
        SetRow(_names, Wide ? 0 : 1);
        SetColumn(_names, Wide ? 1 : 0);
        SetColumnSpan(_names, Wide ? 1 : 3);
        _names.Margin = Wide ? new Thickness(14, 0, 14, 0) : new Thickness(0, 6, 0, 0);
        _switch.Child = _head.Child = _pills.Child = _side.Child = null;
        SetColumnSpan(_wall, Wide && d.Tiles.Count > 0 ? 1 : 3);
        if (d.Tiles.Count == 0)
        {
            TextBlock none = Text(Loc(d.Characters.Count == 0 ? "Best.NoData" : "Best.NoFights"), "Brush.TextSubtle");
            none.TextWrapping = TextWrapping.Wrap;
            Border empty = Card(none);
            empty.VerticalAlignment = VerticalAlignment.Top;
            _wall.Content = empty;
            return;
        }

        Border measure = Switch(new[] { (BestMeasure.Idps, "iDPS"), (BestMeasure.Damage, Loc("Main.ModeDamage")) }.Select(m => (m.Item2, m.Item1 == _by, (Action)(() =>
        {
            _by = m.Item1;
            Render();
        }), (string?)null)), 13);
        measure.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        _switch.Child = measure;

        List<BossGroup> shown = Shown(d);
        if (shown.Count == 0)
        {
            _only = ""; // the last boss of what the page was narrowed to is gone
            shown = d.Groups;
        }

        FrameworkElement head = Head(d), pills = Pills(d);
        _form = Form();
        _detail = new Border();
        StackPanel wall = Wall(shown);
        if (Wide)
        {
            head.Margin = new Thickness(0, CardGap, 0, 0);
            _head.Child = head;
            _pills.Child = pills;
            _side.Child = _detail;
            _wall.Content = wall;
        }
        else
        {
            _wall.Content = Below(-1, head, _detail, pills, wall);
        }

        _shown = shown.SelectMany(g => g.Tiles).ToList();
        ShowPicked();
        DrawRows();
    }

    /// <summary>The bosses the page is narrowed to.</summary>
    private List<BossGroup> Shown(Loaded d) => _only switch
    {
        "" => d.Groups,
        OnlyNew => d.Groups.Select(g => g with { Tiles = g.Tiles.Where(IsNew).ToList() }).Where(g => g.Tiles.Count > 0).ToList(),
        _ => d.Groups.Where(g => g.Category == _only).ToList(),
    };

    private bool IsNew(BossTile t) => t.NewSince(DateTime.Now.AddDays(-NewDays), _by);

    /// <summary>What a boss on the page is found again by; a Nightmare boss is one with all of its steps.</summary>
    private static string IdOf(BossTile t) => t.Top > 0 ? (t.Kind with { Mode = "" }).Key : t.Kind.Key;

    /// <summary>A click on a boss: only its frame and the card beside the bosses change, the bosses stay where they are.</summary>
    private void Pick(BossTile t, bool fromHead)
    {
        _picked = IdOf(t);
        if (_shown.Any(x => IdOf(x) == _picked))
        {
            ShowPicked();
        }
        else
        {
            _only = "";
            Render();
            UpdateLayout(); // before that nothing on the redrawn page can be scrolled to
        }

        if (!Wide)
        {
            _detail.BringIntoView();
        }
        else if (fromHead && _tops[_picked] is var top && (top < _wall.VerticalOffset || top + GroupHead + TileHeight > _wall.VerticalOffset + _wall.ActualHeight))
        {
            _wall.ScrollToVerticalOffset(top);
        }
    }

    /// <summary>The boss clicked on, else the one fought last.</summary>
    private BossTile Chosen => _shown.Find(t => IdOf(t) == _picked) ?? _shown.MaxBy(t => t.Last)!;

    private void ShowPicked()
    {
        if (_data is not { } d || _shown.Count == 0)
        {
            return;
        }

        foreach ((string id, Border frame) in _frames)
        {
            Mark(frame, id == IdOf(Chosen));
        }

        _detail.Child = Wide ? Detail(d, Chosen, _body.ColumnDefinitions[2].ActualWidth, Math.Floor(_body.ActualHeight)) : DetailWide(d, Chosen);
    }

    private static void Mark(Border frame, bool on)
    {
        frame.BorderThickness = new Thickness(on ? 2 : 1);
        frame.BorderBrush = on ? Ink("Brush.Accent") : Alpha(Tone("Brush.Text"), 0x14);
    }

    // ---------------------------------------------------------------- the best of all

    private FrameworkElement Head(Loaded d)
    {
        (BossTile Tile, BossRecord Step, StoredFight Fight) Best(BestMeasure by)
        {
            BossTile tile = d.Tiles.MaxBy(t => t.BestStep(by).Best(by).Value(by))!;
            return (tile, tile.BestStep(by), tile.BestStep(by).Best(by));
        }

        var idps = Best(BestMeasure.Idps);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Roomy ? 13 : 9, 0, 0, 0), MaxWidth = Roomy ? 190 : 150 };
        words.Children.Add(new Fitted(Text(Loc("Best.YourBest"), "Brush.TextSubtle", 13, true)));
        words.Children.Add(new Fitted(Number(Num(idps.Fight.Fight.Idps), Roomy ? 31 : 27)));
        words.Children.Add(new Fitted(Text(FullName(idps.Step), "Brush.TextSubtle", 12.5)));
        Grid best = Columns(0, 0);
        best.Background = Brushes.Transparent;
        Put(best, Round(Painted(idps.Step.Kind), null, Roomy ? 58 : 46), 0);
        Put(best, words, 1);
        var right = new PlainButton(best, $"{Loc("Best.YourBest")}: {Num(idps.Fight.Fight.Idps)}", () => Pick(idps.Tile, true)) { ToolTip = Tip(idps.Tile), Margin = new Thickness(0, 0, Roomy ? 22 : 14, 0), VerticalAlignment = VerticalAlignment.Center };
        FrameworkElement card = WhoCard.Build(d.Character, right);

        var damage = Best(BestMeasure.Damage);
        int fresh = d.Tiles.Count(IsNew), fights = d.Tiles.Sum(t => t.Steps.Sum(s => s.Fights.Count));
        DateTime first = d.Tiles.Min(t => t.Steps.Min(s => s.Fights[0].Fight.Start));
        FrameworkElement[] tiles =
        {
            HeadTile(Round(Painted(damage.Step.Kind), null, Roomy ? 52 : 42), Loc("Best.BestDamage"), Damage(damage.Fight.Fight.Own), "Brush.Text", FullName(damage.Step), false, Tip(damage.Tile), () => Pick(damage.Tile, true)),
            HeadTile(Round(null, Icon("crown", 27, fresh > 0 ? "Brush.Heal" : "Brush.TextMuted"), Roomy ? 52 : 42), Loc("Best.New"), Num(fresh), fresh > 0 ? "Brush.Heal" : "Brush.Text", Say("Best.NewDays", NewDays), _only == OnlyNew, null,
                fresh > 0 ? () => Show(() => _only = _only == OnlyNew ? "" : OnlyNew) : null),
            HeadTile(Round(null, Icon("swords", 27, "Brush.Text"), Roomy ? 52 : 42), Loc("Best.Fought"), Num(fights), "Brush.Text", Say("Wallet.Since", first.Year == DateTime.Today.Year ? first.ToString("M", Words) : first.ToString("d", CultureInfo.CurrentCulture)), false, null, null),
        };
        return Wide ? Beside(new[] { 547.0, 283, 283, 283 }, tiles.Prepend(card).ToArray()) : Below(-1, card, Beside(new[] { 1.0, 1, 1 }, tiles));
    }

    /// <summary>A number on top; one that can be clicked has a small arrow (a cross while the page is narrowed down by it).</summary>
    private FrameworkElement HeadTile(FrameworkElement symbol, string title, string number, string brush, string small, bool on, string? tip, Action? click)
    {
        double pad = Roomy ? 16 : 12;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Roomy ? 13 : 9, 0, 0, 0) };
        words.Children.Add(new Fitted(Text(title, "Brush.TextSubtle", 13, true)) { Margin = new Thickness(0, 0, click is null ? 0 : 14, 0) });
        words.Children.Add(new Fitted(Number(number, 25, brush)));
        words.Children.Add(new Fitted(Text(small, "Brush.TextSubtle", 12.5)));
        Grid row = Columns(0, -1);
        Put(row, symbol, 0);
        Put(row, words, 1);
        var all = new Grid { Children = { row } };
        if (click is not null)
        {
            System.Windows.Shapes.Path arrow = Icon(on ? "close" : "next", 14, on ? "Brush.Accent" : "Brush.TextMuted", 2);
            arrow.HorizontalAlignment = HorizontalAlignment.Right;
            arrow.VerticalAlignment = VerticalAlignment.Top;
            arrow.Margin = new Thickness(0, 11, on ? -4.5 : -3, 0);
            all.Children.Add(arrow);
        }

        Border card = Card(all, new Thickness(on ? pad - 1.5 : pad, 0, on ? pad - 1.5 : pad, 0));
        card.Height = WhoCard.Height;
        if (on)
        {
            card.BorderBrush = Ink("Brush.Accent");
            card.BorderThickness = new Thickness(1.5);
        }

        if (click is null)
        {
            return card;
        }

        var button = new PlainButton(card, $"{title}: {number}", click) { ToolTip = tip };
        button.MouseEnter += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        button.MouseLeave += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        return button;
    }

    /// <summary>A round picture of a boss, or a symbol on a dark ground.</summary>
    private static Border Round(Brush? picture, UIElement? symbol, double size)
    {
        var round = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = picture ?? Solid(Tone("Brush.Inset")), Child = symbol, VerticalAlignment = VerticalAlignment.Center };
        if (picture is not null)
        {
            round.BorderThickness = new Thickness(2);
            round.BorderBrush = Alpha(Tone("Brush.Text"), 0x24);
            RenderOptions.SetBitmapScalingMode(round, BitmapScalingMode.HighQuality);
        }

        return round;
    }

    // ---------------------------------------------------------------- the bosses

    /// <summary>The kinds of content that have at least one boss, the most numerous first, and what the number and the bar of a boss are.</summary>
    private Grid Pills(Loaded d)
    {
        var pills = new WrapPanel();
        pills.Children.Add(NameChip(Loc("Best.All"), _only.Length == 0, () => Show(() => _only = ""), Num(d.Tiles.Count)));
        foreach ((string category, int count) in Categories.Select(c => (c, d.Tiles.Count(t => t.Kind.Category == c))).Where(x => x.Item2 > 0).OrderByDescending(x => x.Item2))
        {
            pills.Children.Add(NameChip(Loc("Best.Cat." + category), _only == category, () => Show(() => _only = category), Num(count)));
        }

        var legend = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        legend.Children.Add(Text(Loc("Best.LegendRecord"), "Brush.TextSubtle", 12));
        Grid sample = Bar(0.62, "Brush.Accent", 4, Alpha(Tone("Brush.Text"), 0x30));
        sample.Width = 26;
        sample.VerticalAlignment = VerticalAlignment.Center;
        sample.Margin = new Thickness(15, 1, 7, 0);
        legend.Children.Add(sample);
        legend.Children.Add(Text(Loc("Best.LegendLast"), "Brush.TextSubtle", 12));

        // without room beside the kinds it stands under them
        pills.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        legend.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _pillsNeed = pills.DesiredSize.Width + legend.DesiredSize.Width + 10;
        bool beside = _pillsNeed <= Room;
        Grid row = Columns(-1, 0);
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.Margin = new Thickness(0, 0, 0, 8);
        SetColumnSpan(pills, beside ? 1 : 2);
        SetRow(legend, beside ? 0 : 1);
        SetColumnSpan(legend, beside ? 1 : 2);
        legend.Margin = new Thickness(0, beside ? 0 : 6, 0, 0);
        Put(row, pills, 0);
        Put(row, legend, beside ? 1 : 0);
        return row;
    }

    /// <summary>The bosses in rows; a row is only a free place of the right height until it comes near the part that is seen, so a long list stays light.</summary>
    private StackPanel Wall(List<BossGroup> groups)
    {
        _frames.Clear();
        _rows.Clear();
        _tops.Clear();
        _drawn = 0;
        var wall = new StackPanel { UseLayoutRounding = true };
        int columns = _form.Columns;
        double top = 0;
        foreach (List<BossGroup> row in BestModel.Rows(groups, columns))
        {
            // every boss of a row is equally wide; room that is left stays free like bosses of one more group
            List<int> across = row.Select(g => Math.Min(columns, g.Tiles.Count)).ToList();
            if (columns - across.Sum() is > 0 and var free)
            {
                across.Add(free);
            }

            double tile = (Room - (across.Count - 1) * GroupGap - (columns - across.Count) * TileGap) / columns;
            double[] wide = across.Select(n => n * tile + (n - 1) * TileGap).ToArray();
            int lines = row.Max(g => (g.Tiles.Count + columns - 1) / columns);
            var place = new Border { Height = GroupHead + lines * (TileHeight + TileGap) - TileGap, Margin = new Thickness(0, 0, 0, RowGap) };
            wall.Children.Add(place);
            foreach (BossGroup g in row)
            {
                for (int i = 0; i < g.Tiles.Count; i++)
                {
                    _tops[IdOf(g.Tiles[i])] = top + i / columns * (TileHeight + TileGap);
                }
            }

            _rows.Add((place, top, () =>
            {
                Grid line = Columns(wide.SelectMany((w, i) => new[] { i == 0 ? 0 : GroupGap, -w }).ToArray());
                for (int i = 0; i < row.Count; i++)
                {
                    Put(line, Group(row[i], across[i], wide[i] - 10), 2 * i + 1);
                }

                return line;
            }));
            top += place.Height + RowGap;
        }

        return wall;
    }

    /// <summary>Draws the rows down to a little below the part that is seen.</summary>
    private void DrawRows()
    {
        while (_drawn < _rows.Count && _rows[_drawn].Top < _wall.VerticalOffset + _wall.ActualHeight + 300)
        {
            DrawRow();
        }
    }

    private void DrawRow()
    {
        (Border place, _, Func<UIElement> draw) = _rows[_drawn++];
        place.Child = draw();
    }

    private StackPanel Group(BossGroup g, int across, double width)
    {
        (string name, string more) = g.Category == BestModel.Nightmare ? (Loc("Best.Cat.nightmare"), "") : InstanceParts(g.Instance, LocalizationManager.Instance.Language);
        more = Join(", ", more, StepText(g.Mode));
        string last = Say("Best.LastDay", Day(g.Last));
        var words = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left };
        TextBlock step = Text(more, "Brush.Accent", 12.5, true);
        step.Foreground = Ink("Brush.Accent");
        step.Margin = new Thickness(more.Length > 0 ? 8 : 0, 2, 0, 0);
        DockPanel.SetDock(step, Dock.Right);
        words.Children.Add(step);
        words.Children.Add(Text(name, "Brush.Text", 13.5, true));

        Grid head = Columns(-1, 0);
        head.Height = GroupHead;
        head.Background = Brushes.Transparent;
        head.ToolTip = Join("\n", Join(" · ", name, more), last);
        Put(head, words, 0);
        TextBlock when = Text(last, "Brush.TextMuted", 11.5);
        when.Margin = new Thickness(10, 1, 0, 0);
        words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        when.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (g.Tiles.Count > 1 && words.DesiredSize.Width + when.DesiredSize.Width <= width)
        {
            Put(head, when, 1);
        }

        Grid tiles = Columns(Enumerable.Range(0, across * 2 - 1).Select(i => i % 2 == 0 ? -1 : TileGap).ToArray());
        for (int i = 0; i < g.Tiles.Count; i++)
        {
            if (i % across == 0)
            {
                tiles.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            PlainButton tile = Tile(g.Tiles[i]);
            tile.Margin = new Thickness(0, i < across ? 0 : TileGap, 0, 0);
            SetRow(tile, i / across);
            Put(tiles, tile, i % across * 2);
        }

        return new StackPanel { Children = { head, tiles } };
    }

    /// <summary>A boss: its picture, the record and how the last fight was against it; a Nightmare boss with how many of its steps are done.</summary>
    private PlainButton Tile(BossTile t)
    {
        StoredFight best = t.BestStep(_by).Best(_by), last = t.Steps.Select(s => s.Last).MaxBy(f => f.Fight.Start)!;
        TextBlock name = Text(NameOf(t.Steps[^1]), "Brush.Text", 12.5, true);
        (name.TextWrapping, name.LineHeight, name.LineStackingStrategy, name.MaxHeight) = (TextWrapping.WrapWithOverflow, 14.5, LineStackingStrategy.BlockLineHeight, 29);
        bool tight = Room / _form.Columns < 130;
        TextBlock number;
        FrameworkElement low;
        TextBlock? small = null;
        if (t.Top > 0)
        {
            int all = Math.Max(t.Top, BossStages.Steps(t.Kind));
            string tone = t.Top == all ? "Brush.Heal" : "Brush.Accent";
            number = Number(StepText(t.Kind.Mode), tight ? 16 : 21, tone);
            number.Inlines.Add(new Run(" " + Say("Best.OfSteps", all)) { FontFamily = TextElement.GetFontFamily(this), FontSize = 12, FontWeight = FontWeights.Normal, Foreground = Solid(Tone("Brush.TextSubtle")) });
            Grid pips = Columns(Enumerable.Range(0, all * 2 - 1).Select(i => i % 2 == 0 ? -1.0 : 2).ToArray());
            for (int i = 0; i < all; i++)
            {
                Put(pips, new Border { Height = 6, CornerRadius = new CornerRadius(2), Background = i < t.Top ? Solid(Tone(tone)) : Alpha(Tone("Brush.Text"), 0x26) }, i * 2);
            }

            pips.Margin = new Thickness(0, 6, 0, 3);
            low = pips;
        }
        else
        {
            bool once = t.Steps[0].Fights.Count == 1, record = !once && last == best;
            number = Number(Write(best.Value(_by), _by), tight ? 18 : 21);
            low = once ? new Border { Height = 4 } : Bar(last.Value(_by) / best.Value(_by), record ? "Brush.Heal" : "Brush.Accent", 4, Alpha(Tone("Brush.Text"), 0x26));
            low.Margin = new Thickness(0, 3, 0, 0);
            small = Text(once ? Loc("Best.Once") : record ? Loc("Best.LastIsRecord") : Say("Best.Last", Write(last.Value(_by), _by)), "Brush.TextSubtle", 11.5);
            small.Margin = new Thickness(0, 3, 0, 0);
            if (record)
            {
                small.Foreground = Ink("Brush.Heal");
            }
        }

        // the picture fades out behind the writing, wherever that begins
        Color ground = ThemeManager.Mix(Tone("Brush.Panel"), Tone("Brush.Inset"), 0.5);
        var words = new StackPanel { Children = { name, new Fitted(number) { Margin = new Thickness(0, 2, 0, 0) }, low } };
        if (small is not null)
        {
            words.Children.Add(new Fitted(small));
        }

        var box = new Grid { Children = { new Border { Height = PictureHeight, VerticalAlignment = VerticalAlignment.Top, Background = Painted(t.Kind) }, new Border { VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(10, 24, 10, 9), Background = Fade(ground, 40), Child = words } } };
        RenderOptions.SetBitmapScalingMode(box, BitmapScalingMode.HighQuality);
        if (IsNew(t))
        {
            Color green = Tone("Brush.Heal");
            TextBlock mark = Text(Loc("Best.NewMark"), "Brush.Text", 11);
            mark.FontWeight = FontWeights.Bold;
            mark.Foreground = Solid(ThemeManager.IsDark(green) ? Colors.White : Color.FromRgb(0x08, 0x21, 0x0F));
            box.Children.Add(new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(0, 7, 7, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Background = Solid(green), Child = mark });
        }

        var frame = new Border { CornerRadius = new CornerRadius(10), IsHitTestVisible = false };
        Mark(frame, t == Chosen);
        _frames[IdOf(t)] = frame;
        var all2 = new Grid { Height = TileHeight, Children = { new RoundedBox { CornerRadius = new CornerRadius(10), Background = Solid(ground), Child = box }, frame } };
        var button = new PlainButton(all2, $"{NameOf(t.Steps[^1])}: {number.Text}", () => Pick(t, false)) { ToolTip = Tip(t) };
        button.MouseEnter += (_, _) => frame.Background = Alpha(Tone("Brush.Text"), 0x12);
        button.MouseLeave += (_, _) => frame.Background = null;
        return button;
    }

    /// <summary>The picture of a boss as a ground, cut to its place; a boss without one gets a plain ground.</summary>
    private static Brush Painted(BossKind kind) => OverlayPictures.Load(Aion2Artwork.BossCardPath(kind.Name)) is { } picture
        ? Fixed(new ImageBrush(picture) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top }) : Solid(ThemeManager.Mix(Tone("Brush.Inset"), Steel, 0.3));

    /// <summary>From nothing to the colour over so many pixels from the top.</summary>
    private static Brush Fade(Color ground, double height)
    {
        Color At(byte a) => Color.FromArgb(a, ground.R, ground.G, ground.B);
        byte half = (byte)(ThemeManager.IsDark(ground) ? 0xA0 : 0xC8); // the pictures are dark: dark writing needs more of a light ground
        return Fixed(new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, height), GradientStops = { new GradientStop(At(0), 0), new GradientStop(At(half), 0.55), new GradientStop(At(0xFF), 1) } });
    }

    // ---------------------------------------------------------------- the boss clicked on

    /// <summary>The card beside the bosses: a low window gets a lower picture and fewer or lower lines, and has the explanation as a tooltip.</summary>
    private RoundedBox Detail(Loaded d, BossTile t, double width, double room)
    {
        FrameworkElement facts = Facts(d, t), foot = Foot();
        facts.Margin = new Thickness(16, 8, 16, 14);
        foot.Margin = new Thickness(16, 12, 16, 14);
        if (room < 700)
        {
            foot = new Border { Height = 10 };
            facts.ToolTip = Loc("Best.Foot");
        }

        facts.Measure(new Size(width, double.PositiveInfinity));
        foot.Measure(new Size(width, double.PositiveInfinity));
        (List<Line> lines, string count) = Lines(t, MostFights);
        double least = t.Top > 0 ? 27 : 33, left = room - facts.DesiredSize.Height - foot.DesiredSize.Height - ListHeadHeight - 2;
        double picture = Math.Clamp(left - lines.Count * 38, t.Top > 0 ? Math.Clamp(left - lines.Count * least, 100, 150) : 150, 206);
        left -= picture;
        if (t.Top == 0 && lines.Count * least > left)
        {
            (lines, count) = Lines(t, Math.Max(3, (int)(left / least)));
        }

        FrameworkElement list = List(d, t, lines, Math.Clamp(Math.Floor(left / lines.Count), least, 38));
        list.Margin = new Thickness(16, 0, 16, 0);
        var all = new Grid();
        foreach (FrameworkElement part in new[] { Banner(t, picture), facts, ListHead(t, count), new QuietScroll(list), foot })
        {
            all.RowDefinitions.Add(new RowDefinition { Height = part is QuietScroll ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            SetRow(part, all.RowDefinitions.Count - 1);
            all.Children.Add(part);
        }

        return Framed(all);
    }

    /// <summary>The same in a narrow window: picture and records on the left, the list on the right.</summary>
    private RoundedBox DetailWide(Loaded d, BossTile t)
    {
        (List<Line> lines, string count) = Lines(t, 7);
        FrameworkElement facts = Facts(d, t), foot = Foot(), list = List(d, t, lines, t.Top > 0 ? 29 : 35);
        facts.Margin = new Thickness(16, 8, 16, 10);
        foot.Margin = new Thickness(16, 0, 16, 14);
        Grid left = new() { RowDefinitions = { new RowDefinition { MinHeight = 110 }, new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } } };
        FrameworkElement banner = Banner(t, double.NaN);
        SetRow(facts, 1);
        SetRow(foot, 2);
        left.Children.Add(banner);
        left.Children.Add(facts);
        left.Children.Add(foot);
        FrameworkElement title = ListHead(t, count);
        list.Margin = new Thickness(16, 0, 16, 14);
        Grid all = Columns(-1, -1.1);
        Put(all, left, 0);
        Put(all, new StackPanel { Children = { title, list } }, 1);
        return Framed(all);
    }

    private static RoundedBox Framed(UIElement child)
    {
        var card = new RoundedBox { CornerRadius = new CornerRadius(CardRadius), Child = child };
        card.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Brush.CardEdge");
        card.SetResourceReference(Border.BorderThicknessProperty, "Thickness.CardEdge");
        return card;
    }

    private static Grid Banner(BossTile t, double height)
    {
        TextBlock name = Text(NameOf(t.Steps[^1]), "Brush.Text", 23);
        name.FontWeight = FontWeights.Bold;
        string language = LocalizationManager.Instance.Language;
        var words = new StackPanel { Children = { new Fitted(name), new Fitted(Text(Join(" · ", InstanceText(t.Kind.Instance, language), t.Top > 0 ? "" : StepText(t.Kind.Mode)), "Brush.TextSubtle", 13)) { Margin = new Thickness(0, 2, 0, 0) } } };
        var banner = new Grid
        {
            Height = height, Background = Painted(t.Kind), ClipToBounds = true,
            Children = { new Border { VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(16, height < 110 ? 36 : 46, 16, 8), Background = Fade(Tone("Brush.Panel"), 88), Child = words } },
        };
        RenderOptions.SetBitmapScalingMode(banner, BitmapScalingMode.HighQuality);
        return banner;
    }

    /// <summary>The two records of the boss; the crown stands at what the page measures by.</summary>
    private Grid Facts(Loaded d, BossTile t)
    {
        FrameworkElement Fact(BestMeasure by)
        {
            BossRecord step = t.BestStep(by);
            StoredFight best = step.Best(by);
            bool same = by == BestMeasure.Damage && best == t.BestStep(BestMeasure.Idps).Best(BestMeasure.Idps);
            Grid title = Columns(0, -1);
            if (by == _by)
            {
                FrameworkElement crown = Icon("crown", 17, "Brush.Accent", 2);
                crown.Margin = new Thickness(0, 0, 6, 0);
                Put(title, crown, 0);
            }

            Put(title, new Fitted(Text(Loc(by == BestMeasure.Idps ? "Best.BestIdps" : "Best.BestDamage"), "Brush.TextSubtle", 13, true)), 1);
            var stack = new StackPanel { Children = { title, new Fitted(Number(Write(best.Value(by), by), 29, by == _by ? "Brush.Accent" : "Brush.Text")), new Fitted(Text(same ? Loc("Best.SameFight") : About(t, step, best), "Brush.TextMuted", 12)) } };
            if (!same && d.Openable.Contains(best))
            {
                TextBlock open = Link(Loc("Best.Open"), () => Open(best));
                open.FontSize = 12.5;
                open.Margin = new Thickness(0, 3, 0, 0);
                stack.Children.Add(open);
            }

            return stack;
        }

        return Beside(new[] { 1.0, 1 }, Fact(BestMeasure.Idps), Fact(BestMeasure.Damage));
    }

    private static Grid ListHead(BossTile t, string count)
    {
        Grid head = Columns(-1, 0);
        head.Height = ListHeadHeight;
        Border line = RowLine();
        SetColumnSpan(line, 2);
        head.Children.Add(line);
        TextBlock title = Text(Loc(t.Top > 0 ? "Best.YourSteps" : "Best.YourFights"), "Brush.Text", 14.5, true);
        title.Margin = new Thickness(16, 2, 0, 0);
        Put(head, title, 0);
        TextBlock right = Text(count, "Brush.TextMuted", 12);
        right.Margin = new Thickness(10, 3, 16, 0);
        Put(head, right, 1);
        return head;
    }

    /// <summary>The last fights, or every step of a Nightmare boss with the best fight on it, the highest first.</summary>
    private (List<Line> Lines, string Count) Lines(BossTile t, int most)
    {
        if (t.Top > 0)
        {
            var lines = new List<Line>();
            for (int step = Math.Max(t.Top, BossStages.Steps(t.Kind)); step > 0; step--)
            {
                StoredFight? best = t.Steps.Find(s => BestModel.Step(s.Kind) == step)?.Best(_by);
                lines.Add(new Line(Say("Best.Stage", step), best is not null ? $"{Day(best.Fight.Start)} · {Minutes(best)}" : step == t.Top + 1 ? Loc("Best.NextStep") : "", best));
            }

            return (lines, Loc("Best.PerStep"));
        }

        List<StoredFight> all = t.Steps[0].Fights, last = Enumerable.Reverse(all).Take(most).ToList();
        int usual = last.GroupBy(f => f.Fight.Group).MaxBy(g => g.Count())!.Key; // how many took part is said where it is unusual
        return (last.Select(f => new Line($"{Day(f.Fight.Start)} {f.Fight.Start.ToString("HH:mm", CultureInfo.InvariantCulture)}", Join(" · ", Minutes(f), f.Fight.Group == usual ? "" : Players(f)), f)).ToList(),
            all.Count > last.Count ? Say("Best.Of", Num(last.Count), Num(all.Count)) : "");
    }

    private StackPanel List(Loaded d, BossTile t, List<Line> lines, double pitch)
    {
        StoredFight best = t.BestStep(_by).Best(_by);
        var list = new StackPanel();
        foreach (Line line in lines)
        {
            list.Children.Add(BarRow(line, line.Fight is { } f ? f.Value(_by) / best.Value(_by) : 0, line.Fight == best, pitch - LineGap, line.Fight is { } file && d.Openable.Contains(file)));
        }

        return list;
    }

    /// <summary>A fight as a bar as long as its share of the record; one whose recording is still there opens with a click.</summary>
    private FrameworkElement BarRow(Line line, double share, bool best, double height, bool opens)
    {
        Color track = Tone("Brush.Inset"), tone = best ? Tone("Brush.Accent") : Steel;
        Grid ground = Columns(-share, -(1 - share));
        if (share > 0)
        {
            ground.ColumnDefinitions[0].MinWidth = 3;
            ground.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = Fixed(new LinearGradientBrush(ThemeManager.Mix(track, tone, 0.3), ThemeManager.Mix(track, tone, 0.55), 0)) });
        }

        TextBlock name = Text(line.Name, line.Fight is null ? "Brush.TextMuted" : "Brush.Text", 13.5, line.Fight is not null), more = Text(line.More, "Brush.TextSubtle", 12);
        more.Foreground = line.Fight is null ? Ink("Brush.Accent") : Solid(ThemeManager.Mix(Tone("Brush.TextSubtle"), Tone("Brush.Text"), 0.45)); // it can stand on the filled part
        more.Margin = new Thickness(9, 1, 0, 0);
        var words = new StackPanel { Orientation = Orientation.Horizontal, Children = { name, more } };
        Grid row = Columns(-1, 0, 0);
        row.Margin = new Thickness(12, 0, 12, 0);
        Put(row, words, 0);
        if (line.Fight is { } fight)
        {
            Brush ink = best ? Solid(ThemeManager.Mix(Tone("Brush.Accent"), Tone("Brush.Text"), 0.45)) : Solid(Tone("Brush.Text"));
            if (best)
            {
                System.Windows.Shapes.Path crown = Icon("crown", 17, null, 2);
                crown.Stroke = ink;
                crown.Margin = new Thickness(0, 0, 9, 0);
                Put(row, crown, 1);
            }

            TextBlock number = Number(Write(fight.Value(_by), _by), 15.5);
            number.Foreground = ink;
            number.Margin = new Thickness(0, 3, 0, 0); // the number font sits higher in its line than the words beside it
            Put(row, number, 2);
        }

        var box = new RoundedBox { CornerRadius = new CornerRadius(8), Background = Solid(track), Child = new Grid { Children = { ground, row } } };
        var veil = new Border { CornerRadius = new CornerRadius(8), IsHitTestVisible = false };
        var all = new Grid { Height = height, Margin = new Thickness(0, 0, 0, LineGap), Children = { box, veil } };
        if (!opens)
        {
            return all;
        }

        var button = new PlainButton(all, $"{line.Name}: {Loc("Best.Open")}", () => Open(line.Fight!)) { ToolTip = Loc("Best.Open") };
        button.MouseEnter += (_, _) => veil.Background = Alpha(Tone("Brush.Text"), 0x12);
        button.MouseLeave += (_, _) => veil.Background = null;
        return button;
    }

    private static TextBlock Foot()
    {
        TextBlock foot = Text(Loc("Best.Foot"), "Brush.TextMuted", 12);
        foot.TextWrapping = TextWrapping.Wrap;
        return foot;
    }

    private void Open(StoredFight f) => _open?.Invoke(f.File ?? "", f.ZoneId, f.StayStart, _character);

    // ---------------------------------------------------------------- words

    private static string Join(string between, params string[] parts) => string.Join(between, parts.Where(p => p.Length > 0));

    private static string Write(double value, BestMeasure by) => by == BestMeasure.Idps ? Num(value) : Damage((long)value);

    private static string Damage(long n) => n >= 1_000_000 ? (n / 1e6).ToString("0.00", CultureInfo.CurrentCulture) + " " + Loc("Best.Million") : Num(n);

    private static string Minutes(StoredFight f)
    {
        int s = (int)Math.Round(f.Fight.Seconds);
        return Say("Best.Time", $"{s / 60}:{s % 60:00}");
    }

    private static string Players(StoredFight f) => f.Fight.Group <= 1 ? Loc("Best.Alone") : Say("Best.Players", f.Fight.Group);

    /// <summary>"today", "yesterday", else the day; one that is long ago with its year.</summary>
    private static string Day(DateTime at) => (DateTime.Today - at.Date).Days switch
    {
        0 => Loc("Sessions.Today").ToLower(Words),
        1 => Loc("Sessions.Yesterday").ToLower(Words),
        > 300 => at.ToString("d", CultureInfo.CurrentCulture),
        _ => BestModel.ShortDay(at, CultureInfo.CurrentCulture),
    };

    /// <summary>When a fight was, with how many players (for a Nightmare boss: on which step) and how long it took.</summary>
    private static string About(BossTile t, BossRecord step, StoredFight f) => Join(" · ", Day(f.Fight.Start), t.Top > 0 ? StepText(step.Kind.Mode) : Players(f), Minutes(f));

    private static string NameOf(BossRecord r) => Aion2Npcs.NameOf(r.Last.Fight.Npc, LocalizationManager.Instance.Language) ?? r.Kind.Name;

    private static string FullName(BossRecord r) => Join(" · ", NameOf(r), StepText(r.Kind.Mode));

    private static string Tip(BossTile t)
    {
        string Fact(string label, BestMeasure by) => $"{Loc(label)}{Marks.Colon}{Write(t.BestStep(by).Best(by).Value(by), by)} · {About(t, t.BestStep(by), t.BestStep(by).Best(by))}";
        return string.Join("\n", FullName(t.Steps[^1]), InstanceText(t.Kind.Instance, LocalizationManager.Instance.Language), Fact("Best.BestIdps", BestMeasure.Idps), Fact("Best.BestDamage", BestMeasure.Damage),
            Say("Best.Fights", Num(t.Steps.Sum(s => s.Fights.Count))), Say("Best.LastDay", $"{Day(t.Last)} {t.Last.ToString("HH:mm", CultureInfo.InvariantCulture)}"));
    }

    /// <summary>The difficulty step as a word: "Stage 4" for a number, "Hard" for a named step, nothing for a boss that has none.</summary>
    private static string StepText(string mode) =>
        int.TryParse(mode, out int n) ? Say("Best.Stage", n)
        : mode switch { "easy" => Loc("Best.Easy"), "medium" => Loc("Best.Medium"), "hard" => Loc("Best.Hard"), "extreme" => Loc("Best.Extreme"), _ => "" };

    /// <summary>The instance's name as the client spells it in the language, and the addition in brackets ("Conquest, Hard") in words of the interface.</summary>
    private static (string Name, string Addition) InstanceParts(string english, string language)
    {
        int open = english.LastIndexOf(" (", StringComparison.Ordinal);
        if (open < 0 || !english.EndsWith(')'))
        {
            return (Aion2Zones.LocalName(english, language) ?? english, "");
        }

        string name = english[..open];
        return (Aion2Zones.LocalName(name, language) ?? name, string.Join(", ", english[(open + 2)..^1].Split(", ").Select(p => p switch { "Conquest" => Loc("Best.Conquest"), "Hard" => Loc("Best.HardSub"), "Easy" => Loc("Best.Easy"), _ => p })));
    }

    internal static string InstanceText(string english, string language) => InstanceParts(english, language) is var (name, addition) && addition.Length > 0 ? $"{name} ({addition})" : name;

    // ---------------------------------------------------------------- pictures

    /// <summary>For the pictures: a character by name, "damage" as the measure, a kind of content or "new", a boss by its English name, and the portrait no saved file has.</summary>
    internal async Task ChooseForRender(string? name, string? by, string? only, string? pick, string? portrait)
    {
        _character = name ?? "";
        _by = by == "damage" ? BestMeasure.Damage : BestMeasure.Idps;
        _only = only ?? "";
        await Reload();
        while (_loading)
        {
            await Task.Delay(20);
        }

        _picked = _data?.Tiles.Find(t => t.Kind.Name == pick) is { } boss ? IdOf(boss) : null;
        if (portrait is { Length: > 0 })
        {
            WhoCard.SetPortrait(_character, portrait);
        }

        Render();
    }
}
