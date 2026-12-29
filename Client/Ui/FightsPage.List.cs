using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AionDPS.Combat;
using AionDPS.History;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The fight list over the whole width: a day at a time, the visits of an instance under each other with a column per boss.</summary>
internal sealed partial class FightsPage
{
    private const double RowHigh = 54, PlainHigh = 44, RowGap = 4, GroupHigh = 36, DayHigh = 40, TileHigh = 44, Between = 9;
    private const double WhenWide = 74, GroupWide = 184, DeathsWide = 52, ResultWide = 38, ActsWide = 58;

    private readonly Border _headPlace = new() { Height = 42, Margin = new Thickness(0, 0, 0, 10) }, _barPlace = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly QuietScroll _list = new(null, Edge);
    private readonly FightStrip _strip = new(46);
    private LazyRows _lines = null!;
    private TextBox? _searchBox;
    private DateTime _day = DateTime.Today, _from;
    private string _search = "";
    private (double, string) _headFor;

    // ---------------------------------------------------------------- which stays are seen

    private bool Fits(SessionInfo stay) =>
        (_last.Kind switch { 1 => stay.Kind == SessionKind.Instance, 2 => stay.Kind == SessionKind.Map, 3 => stay.IsSaved, _ => true })
        && (_search.Length == 0 || Has(SessionLabels.NameOf(stay)) || stay.Names.Values.Any(n => Has(n) || Has(ShownNames.Of(n))));

    private bool Has(string name) => name.Contains(_search, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>The next day before or after the one that is seen with something to show.</summary>
    private DateTime? NextDay(int direction)
    {
        List<DateTime> days = _recorder.Sessions.Where(Fits).Select(s => s.Start.Date).Where(d => direction < 0 ? d < _day : d > _day).ToList();
        return days.Count == 0 ? null : direction < 0 ? days.Max() : days.Min();
    }

    /// <summary>Shows a day; the strip stands at its last fights, or at the stay that is given.</summary>
    private void GoToDay(DateTime day, SessionInfo? at = null)
    {
        _day = day.Date;
        double hours = _last.Hours;
        if (hours >= 24)
        {
            _from = _day;
        }
        else if (at is not null)
        {
            _from = at.Start.AddHours(((at.End ?? DateTime.Now) - at.Start).TotalHours / 2 - hours / 2);
        }
        else
        {
            DateTime end = _recorder.Sessions.Where(s => s.Start.Date == _day).Select(s => s.End ?? DateTime.Now).DefaultIfEmpty(_day.AddHours(24)).Max();
            _from = end.AddHours(-0.96 * hours);
        }

        _from = _from < _day ? _day : _from;
    }

    private void OnStripMoved(DateTime from, double hours)
    {
        (_last.Hours, _from) = (hours, from);
        DateTime middle = from.AddHours(hours / 2);
        if (middle.Date != _day)
        {
            _day = middle.Date;
            _list.ScrollToTop();
        }

        RenderAll();
    }

    private void SetHours(double hours) => OnStripMoved(hours >= 24 ? _day : _from.AddHours((_last.Hours - hours) / 2), hours);

    private void JumpToNow()
    {
        _day = DateTime.Today;
        _from = _last.Hours >= 24 ? _day : DateTime.Now.AddHours(-0.96 * _last.Hours);
        RenderAll();
    }

    // ---------------------------------------------------------------- the frame

    /// <summary>What stays while the list is drawn again (the search box keeps what is typed and the focus).</summary>
    private void BuildList()
    {
        if (_wide.Children.Count == 0)
        {
            _wide.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _wide.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _wide.RowDefinitions.Add(new RowDefinition());
            SetRow(_barPlace, 1);
            SetRow(_list, 2);
            _wide.Children.Add(_headPlace);
            _wide.Children.Add(_barPlace);
            _wide.Children.Add(_list);
            _lines = new LazyRows(_list);
            foreach (FightStrip strip in new[] { _strip, _sideStrip })
            {
                strip.Picked += stay => Open(stay, null, true);
                strip.Moved += OnStripMoved;
            }

            GoToDay(_day, _stay);
        }

        _headFor = default;
    }

    /// <summary>The box for the search: a symbol and what is typed, on the ground of a card.</summary>
    private Border SearchField(double width, double height)
    {
        TextBlock hint = Text(Loc("Fights.Search"), "Brush.TextMuted", 13.5);
        hint.IsHitTestVisible = false;
        hint.Margin = new Thickness(2, 0, 0, 1);
        var box = new TextBox { Text = _search, FontSize = 13.5, Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = Loc("Fights.Search.Tip") };
        box.Template = BareText;
        box.SetResourceReference(ForegroundPropertyOf, "Brush.Text");
        box.SetResourceReference(TextBox.CaretBrushProperty, "Brush.Text");
        hint.Visibility = _search.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) =>
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _search = box.Text.Trim();
            _list.ScrollToTop();
            RenderLists();
        };
        _searchBox = box;
        Grid row = Columns(26, -1);
        System.Windows.Shapes.Path sign = Icon("search", 16, "Brush.TextMuted");
        sign.HorizontalAlignment = HorizontalAlignment.Left;
        Put(row, sign, 0);
        Put(row, hint, 1);
        Put(row, box, 1);
        var frame = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 0, 8, 0), Child = row, Cursor = Cursors.IBeam, VerticalAlignment = VerticalAlignment.Center };
        frame.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        frame.MouseLeftButtonDown += (_, _) => box.Focus();
        return frame;
    }

    private static readonly DependencyProperty ForegroundPropertyOf = Control.ForegroundProperty;

    private static readonly ControlTemplate BareText = MakeBareText();

    private static ControlTemplate MakeBareText()
    {
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        host.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        return new ControlTemplate(typeof(TextBox)) { VisualTree = host };
    }

    /// <summary>A text without the dots at its end: they announce a dialog in a menu, a button here has none.</summary>
    private static string NoDots(string key) => Loc(key).TrimEnd(' ', '.', '…');

    private Grid Head(bool words)
    {
        Grid head = Columns(0, -1, 0);
        Put(head, Text(Loc("Fights.Title"), "Brush.Text", 27, true), 0);
        TextBlock hint = Text(Loc("Fights.Hint"), "Brush.TextSubtle", 15);
        hint.Margin = new Thickness(14, 5, 12, 0);
        Put(head, new WholeOrNot { Child = hint }, 1);

        MeterSettings settings = MeterSettings.Load();
        PlainButton load = Button("load", words ? NoDots("Sessions.Load") : null, NoDots("Sessions.Load"), LoadFile), all = Button("down", words ? NoDots("Sessions.SaveAll") : null, NoDots("Sessions.SaveAll"), SaveAll);
        (load.ToolTip, all.ToolTip) = (words ? null : NoDots("Sessions.Load"), Loc("Sessions.SaveAll.Tip"));
        PlainButton folder = null!;
        folder = Button("folder", null, NoDots("Sessions.AutoSave.Folder"), () => Menu(folder, FolderLines()));
        folder.ToolTip = Say("Sessions.AutoSave.Folder.Tip", AutoFolder(settings));
        PlainButton auto = OnOff(Loc("Fights.AutoSave"), settings.SessionAutoSave, SetAutoSave, Loc("Sessions.AutoSave.Tip"));
        auto.Margin = new Thickness(6, 0, 0, 0);
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (FrameworkElement part in new FrameworkElement[] { SearchField(210, 34), load, all, folder, auto })
        {
            part.Margin = new Thickness(part.Margin.Left + 8, 0, 0, 0);
            right.Children.Add(part);
        }

        Put(head, right, 2);
        return head;
    }

    private void RenderHead()
    {
        (double, string) wanted = (Room, LocalizationManager.Instance.Language);
        if (_headFor == wanted)
        {
            return;
        }

        _headFor = wanted;
        Grid head = Head(true);
        head.Measure(new Size(double.PositiveInfinity, 42));
        double hint = ((WholeOrNot)head.Children[1]).DesiredSize.Width;
        _headPlace.Child = head.DesiredSize.Width - hint > Room - 16 ? Head(false) : head;
    }

    private Border KindChoice(double height, double size, bool fill, double pad)
    {
        (string? Icon, string Words)[] kinds = { (null, Loc("Fights.All")), (null, Loc("Sessions.FilterInstances")), (null, Loc("Sessions.FilterMaps")), ("star", Loc("Sessions.FilterSaved")) };
        return Choice(kinds.Select((k, i) => (k.Icon, k.Words, _last.Kind == i, (Action)(() =>
        {
            _last.Kind = i;
            if (!_recorder.Sessions.Any(s => s.Start.Date == _day && Fits(s)) && (NextDay(-1) ?? NextDay(1)) is { } day)
            {
                GoToDay(day);
            }

            _list.ScrollToTop();
            RenderAll();
        }))), height, size, fill, pad);
    }

    private StackPanel DayRow(double size, double least, bool full = true)
    {
        PlainButton Arrow(string icon, string tip, int direction)
        {
            PlainButton arrow = Sign(icon, 17, Loc(tip), () =>
            {
                if (NextDay(direction) is { } day)
                {
                    GoToDay(day);
                    _list.ScrollToTop();
                    RenderAll();
                }
            }, "Brush.TextSubtle", 2, 4);
            arrow.IsEnabled = NextDay(direction) is not null;
            return arrow;
        }

        TextBlock name = Text(full ? DayWords(_day) : DayBrief(_day), "Brush.Text", size, true);
        (name.MinWidth, name.TextAlignment, name.Margin) = (least, TextAlignment.Center, new Thickness(4, 0, 4, 1));
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { Arrow("back", "Fights.EarlierDay", -1), name, Arrow("next", "Fights.LaterDay", 1) } };
    }

    private void RenderBar()
    {
        Border kinds = KindChoice(29, 13, false, 13);
        StackPanel day = DayRow(14, 176);
        Border hours = Choice(FightStrip.Spans.Select(h => ((string?)null, TimeText.Hours(h), _last.Hours == h, (Action)(() => SetHours(h)))), 29, 13, false, 11);
        PlainButton now = Button(null, Loc("Sessions.JumpNow"), Loc("Sessions.JumpNow"), JumpToNow);
        double used = 0;
        foreach (FrameworkElement part in new FrameworkElement[] { kinds, day, hours, now })
        {
            part.Measure(new Size(double.PositiveInfinity, 62));
            used += part.DesiredSize.Width;
        }

        (_strip.Parent as Panel)?.Children.Remove(_strip);
        _strip.Width = Math.Clamp(Room - 28 - used - 8 - 3 * 14, 160, 560);
        _strip.Margin = new Thickness(0, 4, 0, 0);
        Grid row = Columns(0, -1, 0, -1, 0, -1, 0, 8, 0);
        Put(row, kinds, 0);
        Put(row, day, 2);
        Put(row, _strip, 4);
        Put(row, hours, 6);
        Put(row, now, 8);
        Border card = Card(row, new Thickness(14, 0, 14, 0));
        card.Height = 62;
        _barPlace.Child = card;
        _strip.Show(_recorder.Sessions.Where(Fits).ToList(), _stay?.Number, _from, _last.Hours);
    }

    private void RenderLists()
    {
        if (_view == Seen.List || _stay is null)
        {
            _strip.Show(_recorder.Sessions.Where(Fits).ToList(), null, _from, _last.Hours);
            _lines.Set(WideLines());
        }
        else
        {
            RenderSideRows();
        }
    }

    private void RenderWide()
    {
        RenderHead();
        RenderBar();
        _lines.Set(WideLines());
    }

    /// <summary>The days with their groups: the one that is chosen, or with a search every day something was found on.</summary>
    private List<(DateTime Day, List<FightGroup> Groups)> SeenDays() => _recorder.Sessions.Where(s => Fits(s) && (_search.Length > 0 || s.Start.Date == _day))
        .GroupBy(s => s.Start.Date).OrderByDescending(d => d.Key).Select(d => (d.Key, FightGroup.Of(d.Select(RowOf), _records))).ToList();

    private IEnumerable<LazyRows.Line> WideLines()
    {
        double width = Room;
        var lines = new List<LazyRows.Line>();
        foreach ((DateTime day, List<FightGroup> groups) in SeenDays())
        {
            if (_search.Length > 0)
            {
                lines.Add(new(DayHigh, null, () => DayHead(day)));
            }

            foreach (FightGroup group in groups)
            {
                if (group.HasBosses)
                {
                    lines.Add(new(GroupHigh, null, () => GroupHead(group)));
                }

                foreach (FightRow row in group.Rows)
                {
                    lines.Add(group.HasBosses ? new(RowHighOf(row, group, width) + RowGap, row.Stay.Number, () => WideRow(RowOf(row.Stay), group, width)) : new(PlainHigh + RowGap, row.Stay.Number, () => PlainRow(RowOf(row.Stay))));
                }
            }
        }

        if (lines.Count == 0)
        {
            lines.Add(new(260, null, Nothing));
        }

        return lines;
    }

    private UIElement Nothing()
    {
        TextBlock words = Text(Loc(_recorder.Sessions.Count == 0 ? "Fights.Nothing" : _search.Length > 0 ? "Fights.NotFound" : "Fights.DayEmpty"), "Brush.TextSubtle", 15);
        (words.TextWrapping, words.TextAlignment, words.MaxWidth, words.Margin) = (TextWrapping.Wrap, TextAlignment.Center, 460, new Thickness(0, 14, 0, 0));
        return new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Children = { Icon("swords", 40, "Brush.IconDim", 1.4), words } };
    }

    // ---------------------------------------------------------------- the lines

    private static UIElement DayHead(DateTime day)
    {
        TextBlock name = Text(DayWords(day), "Brush.TextSubtle", 15, true);
        name.Margin = new Thickness(2, 12, 0, 0);
        return name;
    }

    private static UIElement GroupHead(FightGroup group)
    {
        Grid head = Columns(-1, Between, GroupWide, Between, DeathsWide, Between, ResultWide, Between, ActsWide);
        head.Margin = new Thickness(2, 0, 12, 6);
        var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Children = { Text(SessionLabels.NameOf(group.Rows[0].Stay), "Brush.Text", 17, true) } };
        if (SessionLabels.DifficultyOf(group.Rows[0].Stay) is { Length: > 0 } hard)
        {
            TextBlock how = Text(hard, "Brush.TextSubtle", 13.5, true);
            how.Margin = new Thickness(9, 3, 0, 0);
            name.Children.Add(how);
        }

        if (group.Rows[0].Stay.Kind == SessionKind.Instance)
        {
            TextBlock runs = Text(Say("Fights.Runs", group.Rows.Count), "Brush.TextMuted", 13.5);
            runs.Margin = new Thickness(10, 3, 0, 0);
            name.Children.Add(runs);
        }

        Put(head, name, 0);
        void Caption(string key, int column, Thickness margin, bool right = false)
        {
            TextBlock words = Text(Loc(key), "Brush.TextMuted", 13);
            (words.Margin, words.VerticalAlignment, words.HorizontalAlignment) = (margin, VerticalAlignment.Bottom, right ? HorizontalAlignment.Right : HorizontalAlignment.Left);
            Put(head, words, column);
        }

        Caption("Fights.Group", 2, new Thickness(6, 0, 0, 0));
        Caption("Compare.Deaths", 4, new Thickness(0, 0, -20, 0));
        Caption("Fights.Bosses", 6, new Thickness(-30, 0, 0, 0), true);
        return head;
    }

    /// <summary>How many lines of tiles a row needs whose bosses have no columns of their own.</summary>
    private static double RowHighOf(FightRow row, FightGroup group, double width) =>
        group.Columns.Count > 0 ? RowHigh : RowHigh + (Math.Ceiling(row.Fights.Count / (double)FightGroup.MostColumns) - 1) * (TileHigh + 5);

    private FrameworkElement WideRow(FightRow row, FightGroup group, double width)
    {
        SessionInfo stay = row.Stay;
        int bosses = group.BossesOf(row);
        bool whole = row.Beaten >= bosses;
        double room = width - 30 - WhenWide - GroupWide - DeathsWide - ResultWide - ActsWide - 5 * Between;
        Grid line = Columns(WhenWide, Between, -1, Between, GroupWide, Between, DeathsWide, Between, ResultWide, Between, ActsWide);
        Put(line, When(row, 21, 12.5), 0);
        Put(line, group.Columns.Count > 0 ? ColumnsOf(row, group.Columns, room) : TilesOf(row, room), 2);

        var people = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        int shown = row.Group.Count <= 6 ? row.Group.Count : 5;
        (double size, double gap) = row.Group.Count > 5 ? (25, 3) : (27, 4);
        foreach (FightGuest guest in row.Group.Take(shown))
        {
            FrameworkElement emblem = Emblem(guest.ClassName, size, guest.IsYou);
            (emblem.Margin, emblem.Opacity, emblem.ToolTip) = (new Thickness(0, 0, gap, 0), guest.IsYou ? 1 : 0.9, $"{ShownNames.Player(guest.Name)}\n{ClassWord(guest.ClassName)}");
            people.Children.Add(emblem);
        }

        if (row.Group.Count > shown)
        {
            TextBlock more = Text($"+{row.Group.Count - shown}", "Brush.TextMuted", 13, true);
            more.ToolTip = string.Join("\n", row.Group.Skip(shown).Select(g => ShownNames.Player(g.Name)));
            people.Children.Add(more);
        }

        Put(line, people, 4);
        Put(line, Deaths(row, 17, 16), 6);
        TextBlock result = Number($"{row.Beaten}/{bosses}", 17, "Brush.Text");
        (result.Foreground, result.HorizontalAlignment, result.VerticalAlignment) = (Solid(whole ? Good : Bad), HorizontalAlignment.Right, VerticalAlignment.Center);
        Put(line, result, 8);
        Put(line, Acts(stay), 10);
        return RowFrame(stay, line, RowHighOf(row, group, width), Solid(whole ? Good : Bad));
    }

    /// <summary>A stay without a boss fight: its time, its name and what it was.</summary>
    private FrameworkElement PlainRow(FightRow row)
    {
        SessionInfo stay = row.Stay;
        bool map = stay.Kind == SessionKind.Map;
        Grid line = Columns(WhenWide, Between, -1, Between, ActsWide);
        Put(line, When(row, 18, 12.5), 0);
        System.Windows.Shapes.Path sign = Icon(map ? "flag" : "swords", 18, "Brush.TextSubtle");
        TextBlock name = Text(SessionLabels.NameOf(stay), "Brush.Text", 15, true), what = Text(map ? Loc(stay.Away > TimeSpan.Zero || _recorder.Sessions.Any(o => o.Kind == SessionKind.Instance && o.Start > stay.Start && o.Start < (stay.End ?? DateTime.Now)) ? "Fights.MapBetween" : "Sessions.KindMap") : Loc("Fights.NoBoss"), "Brush.TextSubtle", 13);
        name.Margin = what.Margin = new Thickness(10, 0, 0, 0);
        Put(line, new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { sign, name, what } }, 2);
        Put(line, Acts(stay), 4);
        return RowFrame(stay, line, PlainHigh, Solid(Tone("Brush.ScrollThumb")));
    }

    /// <summary>The ground of a row: a click on it shows the whole stay, unless a tile or a sign on it was meant.</summary>
    private FrameworkElement RowFrame(SessionInfo stay, Grid line, double height, Brush edge)
    {
        line.Margin = new Thickness(18, 0, 12, 0);
        var body = new Grid { Background = Brushes.Transparent, Children = { new Border { Width = 4, HorizontalAlignment = HorizontalAlignment.Left, Background = edge }, line } };
        var box = new RoundedBox { Height = height, CornerRadius = new CornerRadius(11), Child = body, ClipToBounds = true };
        box.SetResourceReference(Border.BackgroundProperty, "Brush.RowAlt");
        var button = new PlainButton(box, $"{Time(stay.Start)} {SessionLabels.NameOf(stay)}", () => Open(stay, null)) { VerticalAlignment = VerticalAlignment.Top };
        bool over = false;
        void Hover(bool on)
        {
            if (on != over)
            {
                over = on;
                box.SetResourceReference(Border.BackgroundProperty, on ? "Brush.Control" : "Brush.RowAlt");
            }
        }

        button.MouseMove += (_, e) => Hover(!OnInnerButton(e.OriginalSource as DependencyObject, button));
        button.MouseLeave += (_, _) => Hover(false);
        return button;
    }

    private static bool OnInnerButton(DependencyObject? at, PlainButton outer)
    {
        while (at is not null && !ReferenceEquals(at, outer))
        {
            if (at is PlainButton)
            {
                return true;
            }

            at = VisualTreeHelper.GetParent(at);
        }

        return false;
    }

    /// <summary>When it began and how long it was, with a crown for the fastest run; a map says until when.</summary>
    private FrameworkElement When(FightRow row, double size, double small)
    {
        SessionInfo stay = row.Stay;
        bool best = IsBestRun(row);
        string words = stay.IsOpen ? Loc("Sessions.Running") : stay.Kind == SessionKind.Map ? Say("Fights.Until", Time(stay.End!.Value)) : TimeText.HoursMinutes(stay.Duration(DateTime.Now));
        TextBlock length = Text(words, best || stay.IsOpen ? "Brush.Accent" : "Brush.TextMuted", small, best || stay.IsOpen);
        var second = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        if (best)
        {
            System.Windows.Shapes.Path crown = Icon("crown", 13, "Brush.Accent", 2.2);
            crown.Margin = new Thickness(0, 0, 4, 0);
            second.Children.Add(crown);
            second.ToolTip = Loc("Fights.BestRun");
        }

        second.Children.Add(length);
        TextBlock at = Number(Time(stay.Start), size, "Brush.Text");
        at.HorizontalAlignment = HorizontalAlignment.Left;
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { at, new Fitted2(second) { HorizontalAlignment = HorizontalAlignment.Left } } };
    }

    private bool IsBestRun(FightRow row) => row.Stay.Kind == SessionKind.Instance && !row.Stay.IsOpen && _records.RunsOf(row.Stay.ZoneId) > 1 && _records.OfRun(row.Stay.ZoneId) is { } best && Near(best.RunStart, row.Stay.Start);

    private bool IsBest(SessionInfo stay, BossAttempt fight)
    {
        long hp = FightRecords.HitPointsOf(fight);
        return fight.Killed && _records.CountOf(stay.ZoneId, fight.Name, hp) > 1 && _records.OfBoss(stay.ZoneId, fight.Name, hp) is { } best && Near(best.At, fight.Start) && Math.Abs((best.Time - fight.Duration).TotalSeconds) < 1;
    }

    private static bool Near(DateTime a, DateTime b) => Math.Abs((a - b).TotalSeconds) < 2;

    private static FrameworkElement Deaths(FightRow row, double icon, double size)
    {
        TextBlock count = Number(row.Deaths?.ToString() ?? "–", size, "Brush.TextMuted");
        (count.Margin, count.VerticalAlignment) = (new Thickness(6, 0, 0, 0), VerticalAlignment.Center);
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { Icon("skull", icon, "Brush.TextMuted"), count } };
    }

    private StackPanel Acts(SessionInfo stay)
    {
        PlainButton dots = null!;
        dots = Sign("dots", 17, Loc("Fights.More"), () => Menu(dots, StayLines(stay)), "Brush.IconDim", 3);
        return new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, -5, 0), Children = { Star(stay), dots } };
    }

    /// <summary>One click keeps a stay as a file; a kept one has a golden star.</summary>
    private PlainButton Star(SessionInfo stay)
    {
        PlainButton star = Sign("star", 17, Loc(stay.IsSaved ? "Sessions.FilterSaved" : "Fights.Save.Tip"), () => Keep(stay), stay.IsSaved ? "Brush.Accent" : "Brush.IconDim");
        if (stay.IsSaved)
        {
            ((System.Windows.Shapes.Path)((Border)star.Content).Child).SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Brush.Accent");
        }

        star.IsEnabled = !stay.IsOpen;
        return star;
    }

    // ---------------------------------------------------------------- the bosses

    private const double TryGap = 6, LeastTry = 96, MoreWide = 34;

    private FrameworkElement ColumnsOf(FightRow row, IReadOnlyList<string> bosses, double room)
    {
        double width = (room - Between * (bosses.Count - 1)) / bosses.Count;
        Grid columns = Columns(bosses.SelectMany((_, i) => i == 0 ? new[] { width } : new[] { Between, width }).ToArray());
        for (int i = 0; i < bosses.Count; i++)
        {
            List<BossAttempt> tries = row.Fights.Where(f => f.Name == bosses[i]).ToList();
            if (tries.Count == 0)
            {
                continue;
            }

            // more tries than fit beside each other: the last ones, and how many there were before
            int most = tries.Count, left = 0;
            if (tries.Count > 1 && (width - TryGap * (tries.Count - 1)) / tries.Count < LeastTry)
            {
                most = Math.Max(1, (int)((width - MoreWide) / (LeastTry + TryGap)));
                left = tries.Count - most;
            }

            double each = (width - (left > 0 ? MoreWide + TryGap : 0) - TryGap * (most - 1)) / most;
            var place = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (left > 0)
            {
                TextBlock more = Text($"+{left}", "Brush.TextSubtle", 13.5, true);
                more.HorizontalAlignment = HorizontalAlignment.Center;
                place.Children.Add(new Border { Width = MoreWide, Height = TileHigh, CornerRadius = new CornerRadius(9), Background = Solid(Lost), Child = more, Margin = new Thickness(0, 0, TryGap, 0), ToolTip = Say("Fights.Tries", tries.Count) });
            }

            foreach (BossAttempt fight in tries.TakeLast(most))
            {
                PlainButton tile = Tile(row.Stay, fight, each, tries.Count > 1);
                tile.Margin = new Thickness(0, 0, ReferenceEquals(fight, tries[^1]) ? 0 : TryGap, 0);
                place.Children.Add(tile);
            }

            Put(columns, place, 2 * i);
        }

        return columns;
    }

    /// <summary>The fights of a visit one after the other, for a content with a different boss each time.</summary>
    private FrameworkElement TilesOf(FightRow row, double room)
    {
        const int most = FightGroup.MostColumns;
        double each = Math.Floor((room - Between * (most - 1)) / most);
        var wrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, -Between, -5) };
        foreach (BossAttempt fight in row.Fights)
        {
            PlainButton tile = Tile(row.Stay, fight, each, false);
            tile.Margin = new Thickness(0, 0, Between, 5);
            wrap.Children.Add(tile);
        }

        return wrap;
    }

    /// <summary>A boss fight in the list: his picture, how long it took and whether he was beaten. Under the mouse it lights up and says what a click does.</summary>
    private PlainButton Tile(SessionInfo stay, BossAttempt fight, double width, bool half)
    {
        bool best = IsBest(stay, fight), won = fight.Killed;
        double picture = half ? 50 : width >= 280 ? 120 : width >= 200 ? 78 : 62, share = picture >= 120 ? 0.52 : picture * 0.52 / 120, from = half ? 0.55 : 0.45;
        Color ground = won ? Tone("Brush.Control") : Lost;
        Grid still = BossStrip(fight.Name, picture, TileHigh, share, ground, !won, from);
        Grid line = Columns(picture, -1, 0, 0);
        Put(line, still, 0);
        if (!half)
        {
            Put(line, new Fitted(Text(ShownNames.BossShort(fight.Name), "Brush.Text", 14.5, true)) { Margin = new Thickness(-16, 0, 6, 1), VerticalAlignment = VerticalAlignment.Center }, 1);
        }

        var time = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        System.Windows.Shapes.Path? crown = null;
        if (best)
        {
            crown = Icon("crown", 16, "Brush.Accent", 2);
            crown.Margin = new Thickness(0, 0, 6, 0);
            time.Children.Add(crown);
        }

        time.Children.Add(Number(Clock(fight.Duration.TotalSeconds), 18, best ? "Brush.Accent" : "Brush.Text"));
        SetColumn(time, half ? 1 : 2);
        line.Children.Add(time);
        var signs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 8, 0), Children = { InkIcon(won ? "check" : "close", 15, won ? Good : Bad, 3) } };
        if (width >= 130)
        {
            System.Windows.Shapes.Path arrow = Icon("next", 14, "Brush.TextMuted", 2.4);
            arrow.Margin = new Thickness(5, 0, 0, 0);
            signs.Children.Add(arrow);
        }

        Put(line, signs, 3);
        var box = new RoundedBox { Width = width, Height = TileHigh, CornerRadius = new CornerRadius(9), Background = Solid(ground), Child = line };
        var frame = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(2), BorderBrush = Solid(Gold), Visibility = Visibility.Hidden, IsHitTestVisible = false };
        var tile = new PlainButton(new Grid { Children = { box, frame } }, $"{ShownNames.Boss(fight.Name)} {Clock(fight.Duration.TotalSeconds)}", () => Open(stay, fight.Start))
        {
            ToolTip = $"{ShownNames.Boss(fight.Name)}\n{Time(fight.Start)} – {Time(fight.End)}{(best ? "\n" + Loc("Fights.BestBoss") : "")}",
        };

        // what is only seen under the mouse is made when it comes for the first time
        Grid? lit = null;
        Border? view = null;
        bool words = !half && width >= 200;
        void Light(bool on)
        {
            box.Background = Solid(on ? Chosen : ground);
            frame.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            if (on && lit is null)
            {
                lit = BossStrip(fight.Name, picture, TileHigh, share, Chosen, false, from);
                lit.RenderTransform = new TranslateTransform();
                Put(line, lit, 0);
                if (words)
                {
                    TextBlock look = Text(Loc("Fights.View"), "Brush.OnAccent", 13, true);
                    System.Windows.Shapes.Path arrow = Icon("next", 13, "Brush.OnAccent", 2.6);
                    (look.Margin, arrow.Margin) = (new Thickness(0, 0, 3, 1), default);
                    view = new Border { Height = 27, CornerRadius = new CornerRadius(7), Background = Solid(Gold), Padding = new Thickness(11, 0, 7, 0), Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { look, arrow } } };
                    Put(line, view, 3);
                }
            }

            still.Visibility = on ? Visibility.Hidden : Visibility.Visible;
            lit!.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            if (view is not null)
            {
                view.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                signs.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
                if (crown is not null)
                {
                    crown.Visibility = signs.Visibility;
                }

                ((TranslateTransform)lit.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(on ? -26 : 0, TimeSpan.FromSeconds(0.15)));
            }
        }

        tile.MouseEnter += (_, _) => Light(true);
        tile.MouseLeave += (_, _) =>
        {
            if (lit is not null)
            {
                Light(false);
            }
        };
        if (ReferenceEquals(stay, _litStay) && fight.Start == _litFight)
        {
            Light(true); // for the pictures: as under the mouse
        }

        return tile;
    }

    private SessionInfo? _litStay;
    private DateTime? _litFight;

    /// <summary>The stay that is still going on has grown.</summary>
    private void RefreshRunning(SessionInfo running)
    {
        FightRow? before = _rows.GetValueOrDefault(running.Number);
        FightRow now = RowOf(running);
        bool same = before is not null && before.Fights.Count == now.Fights.Count && before.Bosses.SequenceEqual(now.Bosses);
        if (_view == Seen.List)
        {
            if (!same || !_lines.Redraw(running.Number))
            {
                _lines.Set(WideLines());
            }

            _strip.InvalidateVisual();
        }
        else if (!same || !_sideLines.Redraw(running.Number))
        {
            RenderSideRows();
        }
    }
}
