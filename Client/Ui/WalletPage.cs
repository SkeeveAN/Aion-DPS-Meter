using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.History;

namespace AionDPS.Ui;

/// <summary>
/// Kinah and Abyss Points (Character tab, between the profile and the gear calculator): the balance of the chosen character over time, the sums per source (what came in green, what went out
/// red, "unknown" as a group of its own and never spread over the others), and the list of the single changes with filters. The data is the ledger (<see cref="WalletLog"/>), kept only on this PC.
/// The database is read on a worker thread; the page itself only draws.
/// </summary>
public sealed class WalletPage : Grid
{
    private sealed record Choice(string Text, object Value)
    {
        public override string ToString() => Text;
    }

    private sealed record Loaded(List<WalletCharacter> Characters, List<WalletEntry> Entries, WalletStorageReading? CharacterStorage, WalletStorageReading? AccountStorage, Dictionary<string, (string Class, string Race, int Level)> Classes, int CharId);

    private static readonly Color Gold = Color.FromRgb(0xFF, 0xC9, 0x48), Blue = Color.FromRgb(0x4B, 0x92, 0xC4), Green = Color.FromRgb(0x5F, 0xD3, 0x9A),
        Good = Color.FromRgb(0x6F, 0xCF, 0x8E), Bad = Color.FromRgb(0xE8, 0x80, 0x6F), Warn = Color.FromRgb(0xFF, 0x93, 0x3B);

    private const int PageRows = 25;

    private readonly Func<Aion2EntityDirectory?>? _directory;
    private readonly SharedTimer _refresh = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly StackPanel _body = new();
    private readonly WrapPanel _chips = new();
    private Loaded? _data;
    private bool _loading;
    private string _signature = "";
    private int _charId;
    private int _days = 14;
    private string _source = "";
    private int _currency = -1;
    private long _min;
    private int _eventPage; // page of the event list, 0 = the newest
    private Canvas? _chart;
    private Action? _drawChart;

    public WalletPage(Func<Aion2EntityDirectory?>? directory = null)
    {
        _directory = directory;
        Margin = new Thickness(14, 10, 14, 0);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _body };
        Children.Add(scroll);
        _refresh.Tick += (_, _) => _ = Reload();
        _refresh.Start();
        LocalizationManager.Instance.PropertyChanged += OnLanguage;
        _ = Reload();
    }

    public void Stop()
    {
        _refresh.Stop();
        LocalizationManager.Instance.PropertyChanged -= OnLanguage;
    }

    private void OnLanguage(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(() => Render());

    private static string Loc(string key) => LocalizationManager.Instance[key];

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private static Brush Solid(Color c) => new SolidColorBrush(c);

    private static string Num(long n) => n.ToString("N0", CultureInfo.CurrentCulture);

    private static string Signed(long n) => n == 0 ? "–" : (n > 0 ? "+" : "−") + Num(Math.Abs(n));

    // ---------------------------------------------------------------- loading (worker thread)

    private async Task Reload()
    {
        if (_loading)
        {
            return;
        }

        _loading = true;
        try
        {
            int wanted = _charId;
            Func<Aion2EntityDirectory?>? directory = _directory;
            string? liveName = directory?.Invoke()?.LocalCharacter?.Name;
            Loaded loaded = await Task.Run(() => Load(wanted, liveName));
            string signature = $"{loaded.Characters.Count}|{loaded.Characters.FirstOrDefault()?.LastMs}|{loaded.Entries.Count}|{loaded.Entries.LastOrDefault()?.TsMs}|{string.Join(",", loaded.Characters.Select(c => c.Name))}";
            if (signature != _signature || _data is null)
            {
                _signature = signature;
                _data = loaded;
                Render();
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CrashLog.Skipped("wallet page", ex);
        }
        finally
        {
            _loading = false;
        }
    }

    private Loaded Load(int wantedChar, string? liveName)
    {
        List<WalletCharacter> chars = WalletLog.Characters();
        // rows of the time before the login named its character (id 0) are no character of their own: no chip for them while there are real ones
        if (chars.Any(c => c.CharId != 0))
        {
            chars = chars.Where(c => c.CharId != 0).ToList();
        }

        int id = chars.Any(c => c.CharId == wantedChar) ? wantedChar : chars.FirstOrDefault()?.CharId ?? 0;
        if (wantedChar == 0 && liveName is not null && chars.FirstOrDefault(c => c.Name == liveName) is { } live)
        {
            id = live.CharId; // the character in the game first
        }

        List<WalletEntry> entries = id == 0 ? new() : WalletLog.Query(id);
        var classes = new Dictionary<string, (string, string, int)>();
        try
        {
            foreach (Aion2SavedCharacter saved in Aion2CharacterStore.LoadAll(Aion2CharacterStore.DefaultPath))
            {
                if (Aion2SkillNames.ClassFromCode(saved.ClassCode) is { } cls)
                {
                    classes[saved.Name] = (cls, Aion2SkillNames.FactionOfCode(saved.ClassCode) ?? "Elyos", saved.Level);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // no class capsule
        }

        return new Loaded(chars, entries, id == 0 ? null : WalletLog.Storage(id, Aion2Stock.CharacterStorageContainer), id == 0 ? null : WalletLog.Storage(id, Aion2Stock.AccountStorageContainer), classes, id);
    }

    // ---------------------------------------------------------------- the page

    private void Render()
    {
        _body.Children.Clear();
        _chips.Children.Clear();
        _chart = null;
        _drawChart = null;
        Loaded? data = _data;
        if (data is null)
        {
            return;
        }

        if (data.Characters.Count == 0)
        {
            _body.Children.Add(Card(Muted(Loc("Wallet.NoData"), 13)));
            return;
        }

        WalletCharacter current = data.Characters.FirstOrDefault(c => c.CharId == data.CharId) ?? data.Characters.First();
        _charId = current.CharId;

        // the characters as chips, the class capsule behind them (as in the gear calculator)
        var head = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (WalletCharacter c in data.Characters)
        {
            WalletCharacter chosen = c;
            Button chip = Chip(NameOf(c), c.CharId == _charId);
            chip.Click += (_, _) =>
            {
                _charId = chosen.CharId;
                _eventPage = 0;
                _data = null;
                _signature = "";
                _ = Reload();
            };
            head.Children.Add(chip);
        }

        _body.Children.Add(head);
        var title = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        title.Children.Add(new TextBlock { Text = Loc("Hub.Wallet"), FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Res("Brush.Text"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) });
        if (data.Classes.TryGetValue(current.Name, out var info))
        {
            title.Children.Add(ClassCapsule(info.Class, info.Race, info.Level));
        }

        _body.Children.Add(title);

        DateTime now = DateTime.Now;
        DateTime from = _days == 0 ? DateTime.MinValue : now.AddDays(-_days);
        long fromMs = _days == 0 ? 0 : new DateTimeOffset(from).ToUnixTimeMilliseconds();
        List<WalletEntry> period = data.Entries.Where(e => e.TsMs >= fromMs).ToList();
        List<WalletRow> rows = WalletModel.Rows(period);
        long Last(WalletCurrency c) => data.Entries.LastOrDefault(e => e.Currency == c)?.Balance ?? 0;
        bool has(WalletCurrency c) => data.Entries.Any(e => e.Currency == c);

        // the four tiles
        List<WalletSum> kinahSums = WalletModel.Sums(rows, c => c != WalletCurrency.AbyssPoints);
        long income = kinahSums.Sum(s => s.Income), expense = kinahSums.Sum(s => s.Expense);
        var tiles = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 8) };
        tiles.Children.Add(Tile(Loc("Wallet.Bound"), has(WalletCurrency.KinahBound) ? Num(Last(WalletCurrency.KinahBound)) : "–", Gold, StorageLine(data)));
        tiles.Children.Add(Tile(Loc("Wallet.Free"), has(WalletCurrency.KinahFree) ? Num(Last(WalletCurrency.KinahFree)) : "–", Blue, ""));
        tiles.Children.Add(Tile(Loc("Wallet.Ap"), has(WalletCurrency.AbyssPoints) ? Num(Last(WalletCurrency.AbyssPoints)) : "–", Green, string.Format(Loc("Wallet.ApReset"), ResetText(now))));
        tiles.Children.Add(Tile(string.Format(Loc("Wallet.Net"), PeriodName()), Signed(income + expense), Gold, string.Format(Loc("Wallet.NetFoot"), Signed(income), Signed(expense))));
        _body.Children.Add(tiles);

        _body.Children.Add(ChartCard(data.Entries, fromMs, from, now));
        _body.Children.Add(SumsCard(rows));
        _body.Children.Add(EventsCard(rows));
    }

    private string NameOf(WalletCharacter c) => c.Name.Length > 0 ? c.Name : "#" + c.CharId;

    private string PeriodName() => _days == 0 ? Loc("Wallet.PeriodAll").ToLowerInvariant() : string.Format(Loc("Wallet.Days"), _days);

    private static string ResetText(DateTime now)
    {
        List<DateTime> next = WalletModel.WeeklyResets(now, now.AddDays(8));
        return next.Count == 0 ? "" : next[0].ToString("ddd HH:mm", CultureInfo.CurrentCulture);
    }

    private string StorageLine(Loaded data)
    {
        if (data.CharacterStorage is null && data.AccountStorage is null)
        {
            return "";
        }

        long Sum(WalletStorageReading? r) => r is null ? 0 : r.Bound + r.Free;
        return string.Format(Loc("Wallet.Storage"), Num(Sum(data.CharacterStorage)), Num(Sum(data.AccountStorage)));
    }

    private static Border Card(UIElement content) => new()
    {
        Background = Res("Brush.Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 8), Child = content,
    };

    private static TextBlock Muted(string text, double size) => new() { Text = text, FontSize = size, Foreground = Res("Brush.TextSubtle"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Text(string text, double size, Brush brush, bool bold = false) => new() { Text = text, FontSize = size, Foreground = brush, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };

    private static Border Tile(string label, string value, Color color, string foot)
    {
        var stack = new StackPanel();
        stack.Children.Add(Text(label, 12, Res("Brush.TextSubtle")));
        var big = Text(value, 24, Solid(color), bold: true);
        big.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(big);
        if (foot.Length > 0)
        {
            var f = Text(foot, 11, Res("Brush.TextSubtle"));
            f.Margin = new Thickness(0, 4, 0, 0);
            f.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(f);
        }

        Border card = Card(stack);
        card.Margin = new Thickness(0, 0, 8, 0);
        return card;
    }

    private static Button Chip(string text, bool on) => new()
    {
        Content = text, Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(0, 0, 6, 4), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand,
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

        row.Children.Add(Text(className, 12, Res("Brush.Text"), bold: true));
        var rest = Text($"  · {(race == "Asmodian" ? "Asmodian" : "Elyos")} · {level}", 12, Res("Brush.TextSubtle"));
        row.Children.Add(rest);
        return new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(8, 3, 12, 3), Background = Res("Brush.Control"), BorderBrush = Res("Brush.Border"), BorderThickness = new Thickness(1), Child = row, HorizontalAlignment = HorizontalAlignment.Left };
    }

    // ---------------------------------------------------------------- the chart

    private UIElement ChartCard(List<WalletEntry> all, long fromMs, DateTime from, DateTime now)
    {
        var stack = new StackPanel();
        stack.Children.Add(Text(Loc("Wallet.Chart"), 14, Res("Brush.Text"), bold: true));
        var legend = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
        foreach ((string key, Color color) in new[] { ("Wallet.LegBound", Gold), ("Wallet.LegFree", Blue), ("Wallet.LegAp", Green), ("Wallet.LegReset", Warn) })
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0) };
            item.Children.Add(new Border { Width = 16, Height = 3, Background = Solid(color), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            item.Children.Add(Text(Loc(key), 11, Res("Brush.TextSubtle")));
            legend.Children.Add(item);
        }

        stack.Children.Add(legend);
        var canvas = new Canvas { Height = 190, ClipToBounds = true };
        _chart = canvas;
        stack.Children.Add(canvas);
        List<WalletEntry> shown = all.Where(e => e.TsMs >= fromMs).ToList();
        _drawChart = () => DrawChart(canvas, all, shown, fromMs, now);
        canvas.SizeChanged += (_, _) => _drawChart?.Invoke();
        return Card(stack);
    }

    private void DrawChart(Canvas canvas, List<WalletEntry> all, List<WalletEntry> shown, long fromMs, DateTime now)
    {
        canvas.Children.Clear();
        double width = canvas.ActualWidth, height = canvas.ActualHeight;
        const double left = 62, right = 70, top = 8, bottom = 22;
        if (width < 200 || shown.Count == 0)
        {
            return;
        }

        long t0 = fromMs == 0 ? shown[0].TsMs : fromMs, t1 = Math.Max(shown[^1].TsMs, new DateTimeOffset(now).ToUnixTimeMilliseconds());
        if (t1 <= t0)
        {
            return;
        }

        double X(long t) => left + (double)(t - t0) / (t1 - t0) * (width - left - right);

        // one series per currency: the balance before the period as its start, then every change
        List<(long T, long V)> Series(WalletCurrency c)
        {
            var list = new List<(long, long)>();
            WalletEntry? before = all.LastOrDefault(e => e.Currency == c && e.TsMs < t0);
            if (before is not null)
            {
                list.Add((t0, before.Balance));
            }

            list.AddRange(shown.Where(e => e.Currency == c).Select(e => (e.TsMs, e.Balance)));
            if (list.Count > 0)
            {
                list.Add((t1, list[^1].Item2));
            }

            return list;
        }

        var bound = Series(WalletCurrency.KinahBound);
        var free = Series(WalletCurrency.KinahFree);
        var ap = Series(WalletCurrency.AbyssPoints);
        long maxKinah = Math.Max(1, bound.Concat(free).DefaultIfEmpty().Max(p => p.V)), maxAp = Math.Max(1, ap.DefaultIfEmpty().Max(p => p.V));
        double Y(long v, long max) => height - bottom - (double)v / max * (height - top - bottom);

        for (int i = 0; i <= 4; i++)
        {
            double y = height - bottom - i * (height - top - bottom) / 4;
            canvas.Children.Add(new Line { X1 = left, X2 = width - right, Y1 = y, Y2 = y, Stroke = Res("Brush.Border"), StrokeThickness = 1, Opacity = 0.6 });
            AddLabel(canvas, Short(maxKinah * i / 4), 2, y - 8, Res("Brush.TextSubtle"), 10);
            AddLabel(canvas, Short(maxAp * i / 4), width - right + 6, y - 8, Res("Brush.TextSubtle"), 10);
        }

        // the weekly reset of the Abyss Points (Wednesday 16:00 Korean time)
        DateTime fromTime = DateTimeOffset.FromUnixTimeMilliseconds(t0).LocalDateTime, toTime = DateTimeOffset.FromUnixTimeMilliseconds(t1).LocalDateTime;
        foreach (DateTime reset in WalletModel.WeeklyResets(fromTime, toTime))
        {
            double x = X(new DateTimeOffset(reset).ToUnixTimeMilliseconds());
            canvas.Children.Add(new Line { X1 = x, X2 = x, Y1 = top, Y2 = height - bottom, Stroke = Solid(Warn), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 4 } });
            AddLabel(canvas, string.Format(Loc("Wallet.ResetMark"), reset.ToString("ddd HH:mm", CultureInfo.CurrentCulture)), x - 100, top, Solid(Warn), 10, width: 96, right: true);
        }

        // the days along the bottom
        double span = (toTime - fromTime).TotalDays;
        int step = span > 60 ? 14 : span > 20 ? 4 : span > 8 ? 2 : 1;
        for (DateTime day = fromTime.Date.AddDays(1); day < toTime; day = day.AddDays(step))
        {
            AddLabel(canvas, day.ToString("dd.MM.", CultureInfo.CurrentCulture), X(new DateTimeOffset(day).ToUnixTimeMilliseconds()) - 18, height - 16, Res("Brush.TextSubtle"), 10);
        }

        void Line2(List<(long T, long V)> s, long max, Color color, double thickness)
        {
            if (s.Count < 2)
            {
                return;
            }

            // at most one point per pixel column keeps a long period light
            var pts = new PointCollection();
            double lastX = double.NegativeInfinity;
            foreach ((long t, long v) in s)
            {
                double x = X(t);
                if (x - lastX < 1 && pts.Count > 0)
                {
                    pts[^1] = new Point(x, Y(v, max));
                    continue;
                }

                pts.Add(new Point(x, Y(v, max)));
                lastX = x;
            }

            canvas.Children.Add(new Polyline { Points = pts, Stroke = Solid(color), StrokeThickness = thickness, StrokeLineJoin = PenLineJoin.Round });
        }

        Line2(bound, maxKinah, Gold, 1.6);
        Line2(free, maxKinah, Blue, 1.6);
        Line2(ap, maxAp, Green, 1.4);
    }

    private static string Short(long v) => v >= 1_000_000 ? (v / 1_000_000.0).ToString("0.#", CultureInfo.CurrentCulture) + " " + Loc("Wallet.Million") : v >= 10_000 ? (v / 1000) + "k" : v.ToString(CultureInfo.CurrentCulture);

    private static void AddLabel(Canvas canvas, string text, double x, double y, Brush brush, double size, double width = 0, bool right = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, Foreground = brush };
        if (width > 0)
        {
            t.Width = width;
            t.TextAlignment = right ? TextAlignment.Right : TextAlignment.Left;
        }

        Canvas.SetLeft(t, x);
        Canvas.SetTop(t, y);
        canvas.Children.Add(t);
    }

    // ---------------------------------------------------------------- the sums per source

    private string SourceName(string key) => Loc("Wallet.Src." + key);

    private UIElement SumsCard(List<WalletRow> rows)
    {
        bool ap = _currency == (int)WalletCurrency.AbyssPoints;
        List<WalletSum> sums = WalletModel.Sums(rows, c => _currency < 0 ? c != WalletCurrency.AbyssPoints : (int)c == _currency);
        var stack = new StackPanel();
        var head = new WrapPanel();
        head.Children.Add(Text(Loc("Wallet.Sums"), 14, Res("Brush.Text"), bold: true));
        var sub = Text("  · " + string.Format(Loc("Wallet.SumsSub"), ap ? Loc("Wallet.Ap") : _currency < 0 ? Loc("Wallet.KinahBoth") : _currency == 0 ? Loc("Wallet.Bound") : Loc("Wallet.Free"), PeriodName()), 11, Res("Brush.TextSubtle"));
        head.Children.Add(sub);
        stack.Children.Add(head);
        long maxBar = Math.Max(1, sums.Select(s => Math.Max(s.Income, -s.Expense)).DefaultIfEmpty(1).Max());
        if (sums.Count == 0)
        {
            stack.Children.Add(Muted(Loc("Wallet.NoRows"), 12));
        }

        foreach (WalletSum s in sums)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 0) };
            foreach (GridLength w in new[] { new GridLength(210), new GridLength(1, GridUnitType.Star), new GridLength(120), new GridLength(120), new GridLength(54) })
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            }

            bool unknown = s.SourceKey == WalletModel.UnknownKey;
            grid.Children.Add(Text(SourceName(s.SourceKey) + (s.Star ? "*" : ""), 12.5, unknown ? Solid(Warn) : Res("Brush.Text")));
            var bars = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) };
            double scale = 1.0 / maxBar;
            foreach ((long value, Color color) in new[] { (s.Income, Green), (-s.Expense, Bad) })
            {
                if (value > 0)
                {
                    bars.Children.Add(new Border { Height = 5, CornerRadius = new CornerRadius(3), Background = Solid(color), HorizontalAlignment = HorizontalAlignment.Left, Width = 1, Tag = value * scale, Margin = new Thickness(0, 1, 0, 1) });
                }
            }

            // the bar width follows the free width of the column (a bar is a share of it)
            bars.SizeChanged += (_, _) =>
            {
                foreach (Border b in bars.Children.OfType<Border>())
                {
                    b.Width = Math.Max(2, (double)b.Tag * Math.Max(0, bars.ActualWidth));
                }
            };
            Grid.SetColumn(bars, 1);
            grid.Children.Add(bars);
            TextBlock inc = Text(s.Income == 0 ? "–" : Signed(s.Income), 12, Solid(s.Income == 0 ? Bad : Good), bold: true);
            inc.Foreground = s.Income == 0 ? Res("Brush.TextSubtle") : Solid(Good);
            inc.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(inc, 2);
            grid.Children.Add(inc);
            TextBlock exp = Text(s.Expense == 0 ? "–" : Signed(s.Expense), 12, s.Expense == 0 ? Res("Brush.TextSubtle") : Solid(Bad), bold: true);
            exp.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(exp, 3);
            grid.Children.Add(exp);
            TextBlock count = Text(s.Count.ToString("N0", CultureInfo.CurrentCulture) + "×", 11, Res("Brush.TextSubtle"));
            count.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(count, 4);
            grid.Children.Add(count);
            stack.Children.Add(Row(grid));
        }

        TextBlock note = Muted(Loc("Wallet.SumsNote"), 10.5);
        note.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(note);
        return Card(stack);
    }

    private static Border Row(UIElement row) => new() { BorderBrush = Res("Brush.Border"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 5, 0, 5), Child = row };

    // ---------------------------------------------------------------- the event list

    private UIElement EventsCard(List<WalletRow> rows)
    {
        var stack = new StackPanel();
        stack.Children.Add(Text(Loc("Wallet.Events"), 14, Res("Brush.Text"), bold: true));

        // the filters (the period also sets the chart, the tiles and the sums above)
        var filters = new WrapPanel { Margin = new Thickness(0, 6, 0, 8) };
        filters.Children.Add(Filter("Wallet.Period", new[]
        {
            new Choice(string.Format(Loc("Wallet.Last"), 7), 7), new Choice(string.Format(Loc("Wallet.Last"), 14), 14), new Choice(string.Format(Loc("Wallet.Last"), 30), 30),
            new Choice(string.Format(Loc("Wallet.Last"), 90), 90), new Choice(Loc("Wallet.PeriodAll"), 0),
        }, _days, v => _days = (int)v));
        var sources = new List<Choice> { new(Loc("Wallet.All"), "") };
        sources.AddRange(rows.Select(r => r.SourceKey == WalletModel.GapKey ? WalletModel.UnknownKey : r.SourceKey).Where(k => k != WalletModel.StartKey).Distinct().OrderBy(k => SourceName(k), StringComparer.CurrentCultureIgnoreCase).Select(k => new Choice(SourceName(k), k)));
        filters.Children.Add(Filter("Wallet.Source", sources, _source, v => _source = (string)v));
        filters.Children.Add(Filter("Wallet.Currency", new[]
        {
            new Choice(Loc("Wallet.All"), -1), new Choice(Loc("Wallet.Bound"), 0), new Choice(Loc("Wallet.Free"), 1), new Choice(Loc("Wallet.Ap"), 2),
        }, _currency, v => _currency = (int)v));
        filters.Children.Add(Filter("Wallet.Min", new[]
        {
            new Choice("0", 0L), new Choice("1.000", 1_000L), new Choice("10.000", 10_000L), new Choice("100.000", 100_000L), new Choice("1.000.000", 1_000_000L), new Choice("10.000.000", 10_000_000L),
        }, _min, v => _min = (long)v));
        stack.Children.Add(filters);

        List<WalletRow> shown = rows.Where(r =>
            (_currency < 0 || (int)r.Currency == _currency)
            && (_source.Length == 0 || r.SourceKey == _source || (_source == WalletModel.UnknownKey && r.SourceKey == WalletModel.GapKey))
            && (_min == 0 || (Math.Abs(r.Delta) >= _min && r.SourceKey != WalletModel.StartKey))).OrderByDescending(r => r.Time).ToList();

        var header = new Grid();
        AddColumns(header);
        foreach ((string key, int col) in new[] { ("Wallet.Col.Time", 0), ("Wallet.Col.Currency", 1), ("Wallet.Col.Change", 2), ("Wallet.Col.Balance", 3), ("Wallet.Col.Source", 4) })
        {
            TextBlock h = Text(Loc(key).ToUpperInvariant(), 10.5, Res("Brush.TextSubtle"));
            if (col is 2 or 3)
            {
                h.HorizontalAlignment = HorizontalAlignment.Right;
            }

            Put(header, h, col);
        }

        stack.Children.Add(header);
        if (shown.Count == 0)
        {
            stack.Children.Add(Muted(Loc("Wallet.NoRows"), 12));
            return Card(stack);
        }

        var list = new StackPanel();
        stack.Children.Add(list);
        int pages = (shown.Count + PageRows - 1) / PageRows;
        TextBlock range = Muted("", 11), number = Text("", 12, Res("Brush.Text"), bold: true);
        number.MinWidth = 70;
        number.TextAlignment = TextAlignment.Center;
        Button first = Chip("«", false), previous = Chip("‹", false), next = Chip("›", false), last = Chip("»", false);

        // only the rows change with the page, the rest of the window stays as it is
        void ShowPage(int page)
        {
            _eventPage = Math.Clamp(page, 0, pages - 1);
            list.Children.Clear();
            foreach (WalletRow r in shown.Skip(_eventPage * PageRows).Take(PageRows))
            {
                var grid = new Grid();
                AddColumns(grid);
                bool unknown = r.SourceKey is WalletModel.UnknownKey or WalletModel.GapKey;
                Put(grid, Text(r.Time.ToString("dd.MM. HH:mm:ss", CultureInfo.CurrentCulture), 12, Res("Brush.TextSubtle")), 0);
                Put(grid, Text(CurrencyName(r.Currency), 12, Res("Brush.Text")), 1);
                TextBlock delta = Text(r.SourceKey == WalletModel.StartKey ? "–" : Signed(r.Delta), 12, r.Delta >= 0 ? Solid(Good) : Solid(Bad), bold: true);
                delta.HorizontalAlignment = HorizontalAlignment.Right;
                Put(grid, delta, 2);
                TextBlock balance = Text(Num(r.Balance), 12, Res("Brush.TextSubtle"));
                balance.HorizontalAlignment = HorizontalAlignment.Right;
                Put(grid, balance, 3);
                var source = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                source.Children.Add(Text(SourceName(r.SourceKey) + (r.Star ? "*" : ""), 12, unknown ? Solid(Warn) : Res("Brush.Text")));
                string extra = (r.Count > 1 ? $"  ×{r.Count}" : "") + (r.Detail.Length > 0 ? "  " + r.Detail : "");
                if (extra.Length > 0)
                {
                    source.Children.Add(Text(extra, 11, Res("Brush.TextSubtle")));
                }

                Put(grid, source, 4);
                list.Children.Add(Row(grid));
            }

            range.Text = string.Format(Loc("Wallet.PageRange"), Num(_eventPage * PageRows + 1), Num(Math.Min(shown.Count, (_eventPage + 1) * PageRows)), Num(shown.Count));
            number.Text = $"{Num(_eventPage + 1)} / {Num(pages)}";
            foreach ((Button button, bool on) in new[] { (first, _eventPage > 0), (previous, _eventPage > 0), (next, _eventPage < pages - 1), (last, _eventPage < pages - 1) })
            {
                button.IsEnabled = on;
            }
        }

        foreach (Button button in new[] { first, previous, next, last })
        {
            button.FontSize = 16;
            button.Padding = new Thickness(12, 0, 12, 3);
            button.Margin = new Thickness(3, 0, 3, 0);
        }

        first.Click += (_, _) => ShowPage(0);
        previous.Click += (_, _) => ShowPage(_eventPage - 1);
        next.Click += (_, _) => ShowPage(_eventPage + 1);
        last.Click += (_, _) => ShowPage(pages - 1);
        ShowPage(_eventPage);

        var pager = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        if (pages > 1)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (UIElement part in new UIElement[] { first, previous, number, next, last })
            {
                buttons.Children.Add(part);
            }

            DockPanel.SetDock(buttons, Dock.Right);
            pager.Children.Add(buttons);
        }

        pager.Children.Add(range);
        stack.Children.Add(pager);
        return Card(stack);
    }

    private static void AddColumns(Grid grid)
    {
        foreach (GridLength w in new[] { new GridLength(130), new GridLength(130), new GridLength(120), new GridLength(120), new GridLength(1, GridUnitType.Star) })
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        }
    }

    private static void Put(Grid grid, UIElement element, int column)
    {
        if (element is FrameworkElement f && column is 2 or 3)
        {
            f.Margin = new Thickness(0, 0, 14, 0);
        }

        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private string CurrencyName(WalletCurrency c) => Loc(c switch { WalletCurrency.KinahBound => "Wallet.Bound", WalletCurrency.KinahFree => "Wallet.Free", _ => "Wallet.Ap" });

    private UIElement Filter(string labelKey, IEnumerable<Choice> choices, object selected, Action<object> set)
    {
        var box = new ComboBox { MinWidth = 120, Margin = new Thickness(0, 0, 8, 4), FontSize = 11.5 };
        if (ControlStyles.Of(typeof(ComboBox)) is { } style)
        {
            box.Style = style;
        }

        foreach (Choice c in choices)
        {
            box.Items.Add(c);
            if (Equals(c.Value, selected))
            {
                box.SelectedItem = c;
            }
        }

        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is Choice c && !Equals(c.Value, selected))
            {
                set(c.Value);
                _eventPage = 0;
                Dispatcher.BeginInvoke(() => Render());
            }
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 4, 0) };
        var label = Text(Loc(labelKey), 11.5, Res("Brush.TextSubtle"));
        label.Margin = new Thickness(0, 0, 6, 4);
        row.Children.Add(label);
        row.Children.Add(box);
        return row;
    }
}
