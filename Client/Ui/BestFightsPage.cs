using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Data;
using AionDPS.History;

namespace AionDPS.Ui;

/// <summary>
/// Best fights (Character tab, between the gear calculator and the statistics): for the chosen character the best fight per boss and difficulty step, from the fight history on this PC
/// (<see cref="BestFights"/>) - purely personal, no comparison with other players and no server. One card per boss and step: the fights fought, the best iDPS and the highest damage (each with
/// date, group size, duration and a link that opens the fight in the sessions), and a small line of the last fights. The database is read on a worker thread, the page only draws; it reads again
/// when it is opened and when a fight was added to the history (no timer). The cards are added as the page is scrolled, so a long list stays light.
/// </summary>
public sealed class BestFightsPage : Grid
{
    private sealed record Card(BossKind Kind, int Npc, int Count, StoredFight BestIdps, bool IdpsOpens, StoredFight BestDamage, bool DamageOpens, List<double> Trace, DateTime Last)
    {
        public bool SameFight => BestIdps.Fight.Start == BestDamage.Fight.Start && BestIdps.Fight.Npc == BestDamage.Fight.Npc;
    }

    private sealed record Loaded(List<string> Characters, string Character, List<Card> Cards, Dictionary<string, (string Class, string Race, int Level)> Classes);

    private static readonly Color Gold = Color.FromRgb(0xFF, 0xC9, 0x48), Blue = Color.FromRgb(0x4B, 0x92, 0xC4);

    /// <summary>The order of the kinds of content on equal numbers, and the website's words for them.</summary>
    private static readonly string[] Categories = { "nightmare", "expedition", "transcendence", "worldboss", "ascension", "sanctuary", "hideout", "event" };

    private const int FirstBatch = 16;
    private const int NextBatch = 16;
    private const int TraceLength = 12;

    private readonly Func<Aion2EntityDirectory?>? _directory;
    private readonly Action<string, int, DateTime, string>? _open;
    private readonly StackPanel _body = new();
    private readonly ScrollViewer _scroll;
    private Grid? _grid;
    private TextBlock? _footer;
    private List<Card> _shownCards = new();
    private int _shown;
    private Loaded? _data;
    private bool _loading;
    private bool _again;
    private string _character = "";
    private string _category = "";

    public BestFightsPage(Func<Aion2EntityDirectory?>? directory = null, Action<string, int, DateTime, string>? open = null)
    {
        _directory = directory;
        _open = open;
        Margin = new Thickness(14, 10, 14, 0);
        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _body };
        _scroll.ScrollChanged += (_, _) => FillToViewport();
        Children.Add(_scroll);
        FightHistory.Changed += OnHistoryChanged;
        LocalizationManager.Instance.PropertyChanged += OnLanguage;
        _ = Reload();
    }

    public void Stop()
    {
        FightHistory.Changed -= OnHistoryChanged;
        LocalizationManager.Instance.PropertyChanged -= OnLanguage;
    }

    private void OnHistoryChanged() => Dispatcher.BeginInvoke(new Action(() => _ = Reload()));

    private void OnLanguage(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(new Action(Render));

    private static string Loc(string key) => LocalizationManager.Instance[key];

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private static Brush Solid(Color c) => new SolidColorBrush(c);

    private static string Num(long n) => n.ToString("N0", CultureInfo.CurrentCulture);

    // ---------------------------------------------------------------- loading (worker thread)

    private async Task Reload()
    {
        if (_loading)
        {
            _again = true; // a fight came in while reading: read once more afterwards
            return;
        }

        _loading = true;
        try
        {
            do
            {
                _again = false;
                string wanted = _character;
                string? live = _directory?.Invoke()?.LocalCharacter?.Name;
                Loaded loaded = await Task.Run(() => Load(wanted, live));
                _data = loaded;
                _character = loaded.Character;
                Render();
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

    private static Loaded Load(string wanted, string? liveName)
    {
        List<string> names = BestFights.Characters();
        var classes = new Dictionary<string, (string, string, int)>();
        try
        {
            foreach (Aion2SavedCharacter saved in Aion2CharacterStore.LoadAll(Aion2CharacterStore.DefaultPath))
            {
                if (Aion2SkillNames.ClassFromCode(saved.ClassCode) is { } cls)
                {
                    classes[saved.Name] = (cls, Aion2SkillNames.FactionOfCode(saved.ClassCode) ?? "Elyos", saved.Level);
                    if (!names.Contains(saved.Name))
                    {
                        names.Add(saved.Name); // a character without fights yet is still a chip
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // no class capsule
        }

        string character = names.Contains(wanted) ? wanted : liveName is not null && names.Contains(liveName) ? liveName : names.FirstOrDefault() ?? "";
        return new Loaded(names, character, character.Length == 0 ? new List<Card>() : MakeCards(BestFights.Load(character)), classes);
    }

    /// <summary>The cards of a character's fights: grouped by boss and step, the most recently fought first.</summary>
    private static List<Card> MakeCards(List<StoredFight> fights)
    {
        var cards = new List<Card>();
        foreach (IGrouping<string, (StoredFight Stored, BossKind Kind)> group in fights
                     .Select(f => (Stored: f, Kind: BossStages.Of(f.Fight.Npc, f.Fight.Level)))
                     .Where(x => x.Kind is not null)
                     .Select(x => (x.Stored, Kind: x.Kind!))
                     .GroupBy(x => x.Kind.Key))
        {
            List<StoredFight> all = group.Select(x => x.Stored).OrderBy(f => f.Fight.Start).ToList(); // the query is ordered by start already
            StoredFight bestIdps = all.MaxBy(f => f.Fight.Idps)!;
            StoredFight bestDamage = all.MaxBy(f => f.Fight.Own)!;
            List<double> trace = all.TakeLast(TraceLength).Select(f => f.Fight.Idps).ToList();
            cards.Add(new Card(group.First().Kind, all[^1].Fight.Npc, all.Count, bestIdps, CanOpen(bestIdps), bestDamage, CanOpen(bestDamage), trace, all[^1].Fight.Start));
        }

        return cards.OrderByDescending(c => c.Last).ToList();
    }

    private static bool CanOpen(StoredFight f)
    {
        try
        {
            return f.File is { Length: > 0 } file && File.Exists(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    // ---------------------------------------------------------------- the page

    private void Render()
    {
        _body.Children.Clear();
        _grid = null;
        _footer = null;
        _shownCards = new List<Card>();
        _shown = 0;
        Loaded? data = _data;
        if (data is null)
        {
            return;
        }

        if (data.Characters.Count == 0)
        {
            _body.Children.Add(Plain(Muted(Loc("Best.NoData"), 13)));
            return;
        }

        var head = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (string name in data.Characters)
        {
            string chosen = name;
            Button chip = Chip(new TextBlock { Text = name }, name == _character);
            chip.Click += (_, _) =>
            {
                _character = chosen;
                _category = "";
                _ = Reload();
            };
            head.Children.Add(chip);
        }

        _body.Children.Add(head);
        var title = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        title.Children.Add(new TextBlock { Text = Loc("Hub.Best"), FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Res("Brush.Text"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) });
        if (data.Classes.TryGetValue(_character, out var info))
        {
            title.Children.Add(ClassCapsule(info.Class, info.Race, info.Level));
        }

        _body.Children.Add(title);
        var intro = Muted(Loc("Best.Intro"), 12);
        intro.Margin = new Thickness(0, 0, 0, 8);
        intro.HorizontalAlignment = HorizontalAlignment.Left;
        intro.MaxWidth = 900;
        _body.Children.Add(intro);

        if (data.Cards.Count == 0)
        {
            _body.Children.Add(Plain(Muted(Loc("Best.NoFights"), 13)));
            return;
        }

        // the kinds of content that have at least one boss, the most numerous first
        var counts = Categories.Select(c => (Category: c, Count: data.Cards.Count(card => card.Kind.Category == c))).Where(x => x.Count > 0).OrderByDescending(x => x.Count).ToList();
        if (_category.Length > 0 && counts.All(x => x.Category != _category))
        {
            _category = "";
        }

        var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        pills.Children.Add(Pill(Loc("Best.All"), data.Cards.Count, _category.Length == 0, ""));
        foreach ((string category, int count) in counts)
        {
            pills.Children.Add(Pill(Loc("Best.Cat." + category), count, _category == category, category));
        }

        _body.Children.Add(pills);

        _shownCards = _category.Length == 0 ? data.Cards : data.Cards.Where(c => c.Kind.Category == _category).ToList();
        _grid = new Grid();
        _grid.ColumnDefinitions.Add(new ColumnDefinition());
        _grid.ColumnDefinitions.Add(new ColumnDefinition());
        _body.Children.Add(_grid);
        _footer = new TextBlock { FontSize = 11, Foreground = Res("Brush.TextSubtle"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 16) };
        _body.Children.Add(_footer);
        AddCards(FirstBatch);
        _scroll.ScrollToTop();
        Dispatcher.BeginInvoke(new Action(FillToViewport), System.Windows.Threading.DispatcherPriority.Background);
    }

    private Button Pill(string text, int count, bool on, string category)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = text });
        content.Children.Add(new TextBlock { Text = count.ToString(CultureInfo.CurrentCulture), Margin = new Thickness(6, 0, 0, 0), Foreground = Res("Brush.TextSubtle"), FontWeight = FontWeights.Normal });
        Button pill = Chip(content, on);
        pill.Padding = new Thickness(12, 2, 12, 2);
        pill.FontSize = 12.5;
        pill.Click += (_, _) =>
        {
            _category = category;
            Render();
        };
        return pill;
    }

    /// <summary>Adds the next cards to the grid, two to a row.</summary>
    private void AddCards(int count)
    {
        if (_grid is null)
        {
            return;
        }

        int to = Math.Min(_shownCards.Count, _shown + count);
        for (; _shown < to; _shown++)
        {
            int row = _shown / 2;
            if (_grid.RowDefinitions.Count <= row)
            {
                _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            UIElement card = BuildCard(_shownCards[_shown], _shown % 2 == 0);
            Grid.SetRow(card, row);
            Grid.SetColumn(card, _shown % 2);
            _grid.Children.Add(card);
        }

        if (_footer is not null)
        {
            _footer.Text = _shown < _shownCards.Count
                ? string.Format(Loc("Best.Footer"), _shown, _shownCards.Count)
                : string.Format(Loc("Best.FooterAll"), _shownCards.Count);
        }
    }

    /// <summary>When the end of the list is near the bottom of the window, the next cards come (also when the first ones do not fill the window).</summary>
    private void FillToViewport()
    {
        if (_grid is null || _shown >= _shownCards.Count || _scroll.ViewportHeight <= 0)
        {
            return;
        }

        if (_scroll.VerticalOffset + _scroll.ViewportHeight >= _scroll.ExtentHeight - 300)
        {
            AddCards(NextBatch);
        }
    }

    // ---------------------------------------------------------------- one card

    private UIElement BuildCard(Card card, bool left)
    {
        string language = LocalizationManager.Instance.Language;
        var stack = new StackPanel();

        // name, step tag and the number of fights
        var head = new DockPanel();
        var fightsText = Muted(string.Format(Loc("Best.Fights"), card.Count), 11.5);
        fightsText.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(fightsText, Dock.Right);
        head.Children.Add(fightsText);
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
        nameRow.Children.Add(Text(Aion2Npcs.NameOf(card.Npc, language) ?? card.Kind.Name, 15, Res("Brush.Text"), bold: true));
        if (StepText(card.Kind) is { Length: > 0 } step)
        {
            nameRow.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), BorderBrush = Res("Brush.Border"), Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = Text(step, 10.5, Res("Brush.TextSubtle")),
            });
        }

        head.Children.Add(nameRow);
        stack.Children.Add(head);
        stack.Children.Add(Muted(InstanceText(card.Kind.Instance, language), 11.5));

        stack.Children.Add(FightRow(Loc("Best.BestIdps"), card.BestIdps.Fight, Num((long)Math.Round(card.BestIdps.Fight.Idps)), Solid(Gold), card.IdpsOpens ? card.BestIdps : null));
        if (card.SameFight)
        {
            var same = Muted(Loc("Best.SameFight"), 12);
            var row = LabelRow(Loc("Best.BestDamage"));
            Grid.SetColumn(same, 1);
            Grid.SetColumnSpan(same, 3);
            row.Children.Add(same);
            stack.Children.Add(Separated(row));
        }
        else
        {
            stack.Children.Add(FightRow(Loc("Best.BestDamage"), card.BestDamage.Fight, Damage(card.BestDamage.Fight.Own), Res("Brush.Text"), card.DamageOpens ? card.BestDamage : null));
        }

        // the last fights as a small line (none for a single fight)
        var trace = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        trace.Children.Add(Muted(Loc("Best.Recent"), 11.5));
        if (card.Trace.Count >= 2)
        {
            UIElement line = Spark(card.Trace);
            ((FrameworkElement)line).HorizontalAlignment = HorizontalAlignment.Right;
            trace.Children.Add(line);
        }

        stack.Children.Add(Separated(trace));
        return new Border
        {
            Background = Res("Brush.Panel"), BorderBrush = Res("Brush.Border"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 8, 12, 8), Margin = left ? new Thickness(0, 0, 4, 8) : new Thickness(4, 0, 0, 8), Child = stack,
        };
    }

    private static Border Separated(UIElement content) => new() { BorderBrush = Res("Brush.Border"), BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 4, 0, 0), Padding = new Thickness(0, 4, 0, 0), Child = content };

    private static Grid LabelRow(string label)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Muted(label, 12));
        return row;
    }

    /// <summary>One line: what it is, the figure, then date, group and duration, and the link that opens the fight.</summary>
    private UIElement FightRow(string label, PersonalFight fight, string figure, Brush brush, StoredFight? openable)
    {
        Grid row = LabelRow(label);
        var value = Text(figure, 17, brush, bold: true);
        value.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(value, 1);
        row.Children.Add(value);
        string detail = $"{fight.Start.ToString("d", CultureInfo.CurrentCulture)} · {string.Format(Loc("Best.Group"), fight.Group)} · {Minutes(fight.Seconds)}";
        var details = Muted(detail, 12);
        Grid.SetColumn(details, 2);
        row.Children.Add(details);
        if (openable is not null)
        {
            var link = new TextBlock { Text = Loc("Best.Open"), FontSize = 11.5, Foreground = Solid(Blue), TextDecorations = TextDecorations.Underline, Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            StoredFight target = openable;
            link.MouseLeftButtonUp += (_, _) => _open?.Invoke(target.File ?? "", target.ZoneId, target.StayStart, _character);
            Grid.SetColumn(link, 3);
            row.Children.Add(link);
        }

        return Separated(row);
    }

    private static string Damage(long n) => n >= 1_000_000 ? (n / 1e6).ToString("0.00", CultureInfo.CurrentCulture) + " " + Loc("Best.Million") : Num(n);

    private static string Minutes(double seconds)
    {
        int s = (int)Math.Round(seconds);
        return $"{s / 60}:{s % 60:00}";
    }

    /// <summary>The difficulty step as a word: "Stage 4" for a number, "Hard" for a named step, nothing for a boss that has none.</summary>
    private static string StepText(BossKind kind) =>
        kind.Mode.Length == 0 ? ""
        : int.TryParse(kind.Mode, out int n) ? string.Format(Loc("Best.Stage"), n)
        : kind.Mode switch { "easy" => Loc("Best.Easy"), "medium" => Loc("Best.Medium"), "hard" => Loc("Best.Hard"), "extreme" => Loc("Best.Extreme"), _ => "" };

    /// <summary>The instance's name as the client spells it in the language; the addition in brackets ("Conquest, Hard") in words of the interface.</summary>
    internal static string InstanceText(string english, string language)
    {
        int open = english.LastIndexOf(" (", StringComparison.Ordinal);
        if (open < 0 || !english.EndsWith(')'))
        {
            return Aion2Zones.LocalName(english, language) ?? english;
        }

        string name = english[..open];
        string[] parts = english[(open + 2)..^1].Split(", ");
        string suffix = string.Join(", ", parts.Select(p => p switch { "Conquest" => Loc("Best.Conquest"), "Hard" => Loc("Best.HardSub"), "Easy" => Loc("Best.Easy"), _ => p }));
        return $"{Aion2Zones.LocalName(name, language) ?? name} ({suffix})";
    }

    /// <summary>The line of the last fights: a gold point at the best of them, a white one at the last.</summary>
    private static UIElement Spark(List<double> values)
    {
        const double width = 150, height = 34;
        double min = values.Min(), max = values.Max();
        var points = new PointCollection();
        for (int i = 0; i < values.Count; i++)
        {
            double x = 4 + i * (width - 8) / (values.Count - 1);
            double y = height - 4 - (values[i] - min) / (max - min == 0 ? 1 : max - min) * (height - 8);
            points.Add(new Point(x, y));
        }

        var canvas = new Canvas { Width = width, Height = height };
        canvas.Children.Add(new Polyline { Points = points, Stroke = Solid(Blue), StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round });
        AddDot(canvas, points[values.IndexOf(max)], Solid(Gold));
        AddDot(canvas, points[^1], Brushes.White);
        return canvas;
    }

    private static void AddDot(Canvas canvas, Point at, Brush brush)
    {
        var dot = new Ellipse { Width = 6, Height = 6, Fill = brush };
        Canvas.SetLeft(dot, at.X - 3);
        Canvas.SetTop(dot, at.Y - 3);
        canvas.Children.Add(dot);
    }

    // ---------------------------------------------------------------- small parts

    private static Border Plain(UIElement content) => new()
    {
        Background = Res("Brush.Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 8), Child = content,
    };

    private static TextBlock Muted(string text, double size) => new() { Text = text, FontSize = size, Foreground = Res("Brush.TextSubtle"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Text(string text, double size, Brush brush, bool bold = false) => new() { Text = text, FontSize = size, Foreground = brush, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };

    private static Button Chip(object content, bool on) => new()
    {
        Content = content, Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(0, 0, 6, 4), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand,
        Foreground = on ? Solid(Gold) : Res("Brush.Text"), BorderBrush = on ? Solid(Gold) : Res("Brush.Border"), Background = Res("Brush.Control"), BorderThickness = new Thickness(1),
    };

    private static UIElement ClassCapsule(string className, string race, int level)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        string icon = System.IO.Path.Combine(AppContext.BaseDirectory, "assets", "classes", "icons", className + ".png");
        if (File.Exists(icon))
        {
            row.Children.Add(new Image { Source = new BitmapImage(new Uri(icon)), Width = 24, Height = 24, Margin = new Thickness(0, 0, 8, 0) });
        }

        row.Children.Add(Text(ClassCatalog.DisplayName(className, LocalizationManager.Instance.Language), 12, Res("Brush.Text"), bold: true));
        row.Children.Add(Text($"  · {(race == "Asmodian" ? "Asmodian" : "Elyos")} · {string.Format(Loc("Best.Level"), level)}", 12, Res("Brush.TextSubtle")));
        return new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(8, 3, 12, 3), Background = Res("Brush.Control"), BorderBrush = Res("Brush.Border"), BorderThickness = new Thickness(1), Child = row, HorizontalAlignment = HorizontalAlignment.Left };
    }
}
