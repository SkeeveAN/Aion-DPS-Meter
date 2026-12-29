using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AionDPS.Combat;
using AionDPS.History;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The same list beside a fight: narrow, with the chosen stay opened; in a small window only a rail with the times and the pictures.</summary>
internal sealed partial class FightsPage
{
    private const double SideRow = 48, SideGapRow = 5, ChildHigh = 40, ChildGap = 4;

    private readonly QuietScroll _sideList = new(null, 10);
    private readonly FightStrip _sideStrip = new(42);
    private readonly Border _sideTop = new();
    private LazyRows _sideLines = null!;
    private bool _revealSide, _sideSearch;
    private (bool, string)? _sideFor;

    private void RenderSide()
    {
        bool slim = Slim;
        if (_side.Children.Count == 0)
        {
            var inside = new Grid();
            inside.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            inside.RowDefinitions.Add(new RowDefinition());
            SetRow(_sideList, 1);
            inside.Children.Add(_sideTop);
            inside.Children.Add(_sideList);
            _sideLines = new LazyRows(_sideList);
            _side.Children.Add(Card(inside, new Thickness(16, 14, 16, 0)));
        }

        ((Border)_side.Children[0]).Padding = slim ? new Thickness(8, 10, 8, 0) : new Thickness(16, 14, 16, 0);
        _side.Width = slim ? SideSlim : SideWide;
        RenderSideTop(slim);
        RenderSideRows();
    }

    private void RenderSideTop(bool slim)
    {
        var stack = new StackPanel();
        (_sideStrip.Parent as Panel)?.Children.Remove(_sideStrip);
        if (slim)
        {
            StackPanel brief = DayRow(12.5, 76, false);
            brief.HorizontalAlignment = HorizontalAlignment.Center;
            brief.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(brief);
            _sideTop.Child = stack;
            return;
        }

        Grid head = Columns(-1, 0);
        Put(head, new Fitted(Text(Loc("Fights.Title"), "Brush.Text", 18, true)) { VerticalAlignment = VerticalAlignment.Center }, 0);
        Put(head, Button("search", null, Loc("Fights.Search"), () =>
        {
            _sideSearch = !_sideSearch;
            _sideFor = null;
            if (!_sideSearch)
            {
                _search = "";
                _headFor = default;
            }

            RenderSide();
            if (_sideSearch)
            {
                _searchBox?.Focus();
            }
        }), 1);
        head.Margin = new Thickness(0, 0, 0, 6);
        stack.Children.Add(head);
        if (_sideSearch || _search.Length > 0)
        {
            _sideSearch = true;
            Border field = SearchField(double.NaN, 34);
            field.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
            field.Margin = new Thickness(0, 0, 0, 6);
            stack.Children.Add(field);
        }

        Grid day = Columns(0, -1, 0);
        day.Height = 28;
        day.Margin = new Thickness(-4, 0, 0, 4);
        Put(day, new Fitted2(DayRow(14, 0)) { MaxWidth = 250, HorizontalAlignment = HorizontalAlignment.Left }, 0);
        PlainButton zoom = null!;
        var words = new StackPanel { Orientation = Orientation.Horizontal, Children = { Text(TimeText.Hours(_last.Hours), "Brush.TextSubtle", 13, true), Icon("chevron", 15, "Brush.TextSubtle", 2) } };
        zoom = new PlainButton(new Border { Background = Brushes.Transparent, Padding = new Thickness(6, 3, 0, 3), Child = words }, TimeText.Hours(_last.Hours), () => Menu(zoom, FightStrip.Spans.Select(h => ((string?)null, TimeText.Hours(h), h == _last.Hours, (Action?)(() => SetHours(h)))).Append((null, "", false, null)).Append((null, Loc("Sessions.JumpNow"), false, JumpToNow))));
        Put(day, zoom, 2);
        stack.Children.Add(day);
        stack.Children.Add(_sideStrip);
        _sideStrip.Show(_recorder.Sessions.Where(Fits).ToList(), _stay?.Number, _from, _last.Hours);
        Border kinds = KindChoice(29, 12.5, true, 4);
        kinds.Margin = new Thickness(0, 8, 0, 10);
        stack.Children.Add(kinds);
        _sideTop.Child = stack;
    }

    private void RenderSideRows()
    {
        bool slim = Slim;
        var lines = new List<LazyRows.Line>();
        foreach ((DateTime day, List<FightGroup> groups) in SeenDays())
        {
            if (_search.Length > 0 && !slim)
            {
                lines.Add(new(34, null, () => DayHead(day)));
            }

            foreach (FightGroup group in groups)
            {
                if (group.HasBosses && !slim)
                {
                    lines.Add(new(30, null, () => SideHead(group)));
                }

                foreach (FightRow row in group.Rows)
                {
                    bool open = ReferenceEquals(row.Stay, _stay) && row.Fights.Count > 0;
                    lines.Add(new((group.HasBosses ? SideRow : ChildHigh) + (open ? (row.Fights.Count + 1) * (ChildHigh + ChildGap) + 8 : 0) + SideGapRow, row.Stay.Number, () => SideLine(RowOf(row.Stay), group, slim)));
                }
            }
        }

        if (lines.Count == 0)
        {
            lines.Add(new(120, null, () =>
            {
                TextBlock none = Text(Loc(_search.Length > 0 ? "Fights.NotFound" : "Fights.DayEmpty"), "Brush.TextMuted", 13.5);
                (none.TextWrapping, none.TextAlignment, none.VerticalAlignment) = (TextWrapping.Wrap, TextAlignment.Center, VerticalAlignment.Center);
                return none;
            }));
        }

        _sideLines.Set(lines);
        if (_revealSide && _stay is not null)
        {
            _revealSide = false;
            Dispatcher.BeginInvoke(() => _sideLines.Reveal(_stay?.Number ?? 0), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private static UIElement SideHead(FightGroup group)
    {
        Grid head = Columns(-1, 0);
        head.Margin = new Thickness(2, 4, 2, 6);
        TextBlock title = Text(SessionLabels.NameOf(group.Rows[0].Stay), "Brush.Text", 14, true);
        if (SessionLabels.DifficultyOf(group.Rows[0].Stay) is { Length: > 0 } hard)
        {
            var how = new System.Windows.Documents.Run($"  {hard}") { FontSize = 12.5 };
            how.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Brush.TextSubtle");
            title.Inlines.Add(how);
        }

        Put(head, new Fitted(title) { VerticalAlignment = VerticalAlignment.Bottom }, 0);
        if (group.Rows[0].Stay.Kind == SessionKind.Instance)
        {
            TextBlock runs = Text(Say("Fights.Runs", group.Rows.Count), "Brush.TextMuted", 13);
            (runs.Margin, runs.VerticalAlignment) = (new Thickness(10, 0, 0, 0), VerticalAlignment.Bottom);
            Put(head, runs, 1);
        }

        return head;
    }

    private FrameworkElement SideLine(FightRow row, FightGroup group, bool slim)
    {
        SessionInfo stay = row.Stay;
        bool picked = ReferenceEquals(stay, _stay), open = picked && row.Fights.Count > 0, bosses = group.HasBosses;
        int all = group.BossesOf(row);
        Color edge = !bosses ? Tone("Brush.ScrollThumb") : row.Beaten >= all ? Good : Bad;
        string rest = open ? "Brush.ControlRaised" : "Brush.RowAlt";
        Color ground = Tone(rest);

        Grid head = slim || !bosses ? Columns(slim ? 0 : 60, -1, 0) : Columns(60, -1, 46, 0);
        head.Height = bosses ? SideRow : ChildHigh;
        head.Margin = new Thickness(slim ? 12 : 15, 0, slim ? 8 : 12, 0);
        if (slim || !bosses)
        {
            TextBlock at = Number(Time(stay.Start), slim ? 15 : 16, "Brush.Text");
            (at.HorizontalAlignment, at.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Center);
            Put(head, at, 0);
        }
        else
        {
            Put(head, When(row, 17, 12), 0);
        }

        if (!bosses)
        {
            var name = new Fitted(Text(SessionLabels.NameOf(stay), "Brush.TextSubtle", slim ? 11.5 : 13.5, true)) { Margin = new Thickness(slim ? 7 : 0, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Put(head, name, 1);
        }
        else
        {
            if (!slim)
            {
                Put(head, Medals(row, group, ground), 1);
                Put(head, Deaths(row, 15, 14), 2);
            }

            TextBlock result = Number($"{row.Beaten}/{all}", 15, "Brush.Text");
            (result.Foreground, result.VerticalAlignment, result.HorizontalAlignment) = (Solid(edge), VerticalAlignment.Center, HorizontalAlignment.Right);
            Put(head, result, slim ? 2 : 3);
        }

        var stack = new StackPanel { Children = { head } };
        if (open)
        {
            stack.Children.Add(Child(stay, null, null, slim));
            foreach (BossAttempt fight in row.Fights)
            {
                List<BossAttempt> tries = row.Fights.Where(f => f.Name == fight.Name).ToList();
                stack.Children.Add(Child(stay, fight, tries.Count > 1 ? tries.IndexOf(fight) + 1 : null, slim));
            }
        }

        var body = new Grid { Background = Brushes.Transparent, Children = { new Border { Width = 4, HorizontalAlignment = HorizontalAlignment.Left, Background = Solid(edge) }, stack } };
        var box = new RoundedBox { CornerRadius = new CornerRadius(10), Child = body, Margin = new Thickness(0, 0, 0, SideGapRow) };
        if (picked && !open)
        {
            box.Background = Solid(Chosen);
        }
        else
        {
            box.SetResourceReference(Border.BackgroundProperty, rest);
        }

        var line = new PlainButton(box, $"{Time(stay.Start)} {SessionLabels.NameOf(stay)}", () => Open(stay, null));
        if (slim)
        {
            line.ToolTip = $"{SessionLabels.NameOf(stay)}\n{SessionLabels.TimeSpanOf(stay)}";
        }

        if (!picked)
        {
            line.MouseEnter += (_, _) => box.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
            line.MouseLeave += (_, _) => box.SetResourceReference(Border.BackgroundProperty, rest);
        }

        return line;
    }

    /// <summary>The bosses of a visit as round pictures: as many as there is room for, then a number.</summary>
    private static FrameworkElement Medals(FightRow row, FightGroup group, Color ground)
    {
        List<string> bosses = (group.Columns.Count > 0 ? group.Columns.Where(row.Bosses.Contains) : row.Bosses).ToList();
        double size = bosses.Count > 3 ? 26 : 34;
        int most = bosses.Count > 4 ? 3 : 4;
        var medals = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (string boss in bosses.Take(most))
        {
            List<BossAttempt> tries = row.Fights.Where(f => f.Name == boss).ToList();
            bool won = tries.Any(t => t.Killed);
            Grid medal = Medal(boss, size, won, won && tries.Any(t => !t.Killed), ground);
            medal.Margin = new Thickness(0, 0, 2, 0);
            medal.ToolTip = ShownNames.Boss(boss);
            medals.Children.Add(medal);
        }

        if (bosses.Count > most)
        {
            medals.Children.Add(Text($"+{bosses.Count - most}", "Brush.TextMuted", 12.5, true));
        }

        return medals;
    }

    /// <summary>A line of the opened stay: the whole of it, or one of its fights.</summary>
    private PlainButton Child(SessionInfo stay, BossAttempt? fight, int? number, bool slim)
    {
        bool chosen = fight is null ? _fightAt is null : _fightAt == fight.Start, won = fight?.Killed ?? true;
        Color rest = won ? Tone("Brush.RowAlt") : Lost, ground = chosen ? Chosen : rest;
        double picture = slim ? 56 : 78;
        Grid line = Columns(slim && fight is null ? 30 : slim ? picture : fight is null ? 60 : picture, -1, 0, slim ? 8 : 34);
        if (fight is null)
        {
            Put(line, Icon("grid", slim ? 16 : 19, chosen ? "Brush.Accent" : "Brush.TextSubtle"), 0);
        }
        else
        {
            Put(line, BossStrip(fight.Name, picture, ChildHigh, picture * 0.52 / 120, ground, !won && !chosen, 0.5), 0);
            Put(line, InkIcon(won ? "check" : "close", 14, won ? Good : Bad, 3), slim ? 1 : 3);
        }

        string name = fight is null ? Loc(stay.Kind == SessionKind.Instance ? "Fights.WholeRun" : "Compare.WholeStay") : ShownNames.BossShort(fight.Name);
        if (!slim || fight is null)
        {
            var words = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { Text(name, "Brush.Text", slim ? 12.5 : 14, true) } };
            if (number is { } n)
            {
                TextBlock small = Text(Say("Fights.Try", n), "Brush.TextSubtle", 13);
                small.Margin = new Thickness(8, 1, 0, 0);
                words.Children.Add(small);
            }

            Put(line, new Fitted2(words) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 8, 0) }, 1);
        }

        if (!slim || fight is not null)
        {
            TextBlock time = Number(Clock((fight?.Duration ?? stay.Duration(DateTime.Now)).TotalSeconds), slim ? 14 : 16, "Brush.Text");
            time.VerticalAlignment = VerticalAlignment.Center;
            Put(line, time, 2);
        }

        var box = new RoundedBox { Height = ChildHigh, CornerRadius = new CornerRadius(9), Background = Solid(ground), Child = line };
        var whole = new Grid { Margin = new Thickness(slim ? 8 : 12, ChildGap, slim ? 4 : 8, 0), Children = { box } };
        if (chosen)
        {
            whole.Children.Add(new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(2), BorderBrush = Solid(Gold), IsHitTestVisible = false });
        }

        var button = new PlainButton(whole, name, () => Open(stay, fight?.Start));
        if (fight is not null)
        {
            button.ToolTip = $"{ShownNames.Boss(fight.Name)}\n{Time(fight.Start)} – {Time(fight.End)}";
        }

        if (!chosen)
        {
            button.MouseEnter += (_, _) => box.Background = Solid(ThemeManager.Mix(rest, Gold, 0.12));
            button.MouseLeave += (_, _) => box.Background = Solid(rest);
        }

        return button;
    }
}
