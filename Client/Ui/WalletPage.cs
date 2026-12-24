using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.History;
using AionDPS.Update;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>
/// Kinah and Abyss Points of a character. On top how much there is, a click on a currency shows only that one; under it how much there was, and as bars like in a list of damage what brought it and what
/// it went on. A click on a bar shows its bookings in the list of what happened last. The data is the ledger (<see cref="WalletLog"/>), kept only on this PC and read on a worker thread.
/// </summary>
public sealed class WalletPage : Grid
{
    private sealed record Loaded(List<WalletCharacter> Characters, int CharId, List<WalletEntry> Entries, WalletStorageReading? Own, WalletStorageReading? Account);

    /// <summary>What the list of events is narrowed to: a source, or with <see cref="Income"/> exactly the bookings behind one bar.</summary>
    private sealed record Pick(string Key, int Item = 0, bool? Income = null, bool Points = false);

    private sealed record Choice(string Text, object Value)
    {
        public override string ToString() => Text;
    }

    private const int EventsPerPage = 25;

    /// <summary>The height of a list without its bars (with the edge a design draws around its cards), and the least and the most a bar takes with the gap above it.</summary>
    private const double ListHead = 52, LeastBar = 31, MostBar = 36, BarGap = 5;

    /// <summary>The number font sits higher in its line than the words beside it.</summary>
    private static readonly Thickness NumberDrop = new(0, 3, 0, 0);

    // the game writes behind the names of almost everything its shops sell that it gets bound
    private static readonly Regex BoundMark = new(@"\s?\((Bound|Gebunden|lié\w*|vinculado|Vinculado|привяз\.|刻印|각인)\)$", RegexOptions.Compiled);

    private readonly Func<Aion2EntityDirectory?>? _directory;
    private readonly SharedTimer _refresh = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly TextBlock _title = Text("", "Brush.Text", 20, true);
    private readonly WrapPanel _names = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _periods = new() { VerticalAlignment = VerticalAlignment.Center }, _head = new(), _side = new();
    private readonly QuietScroll _main = new(null, CardGap);
    private readonly List<ComboBox> _filters = new();
    private QuietScroll? _list;
    private WalletChart? _chart;
    private Loaded? _data;
    private string _drawn = "";
    private bool _loading;

    // what is looked at: the character (0: the one in the game), the days (0: all), one currency only, the pair of lists shown in full (the Abyss Points' or not), the bar or source, the least amount
    private int _charId, _days = 14, _eventPage;
    private WalletCurrency? _only;
    private bool? _open;
    private Pick? _pick;
    private long _least;
    private double _pointed = -1;

    // the period and what happened in it
    private DateTime _from, _to;
    private string _period = "";
    private List<WalletEntry> _entries = new();
    private List<WalletRow> _rows = new();

    public WalletPage(Func<Aion2EntityDirectory?>? directory = null)
    {
        _directory = directory;
        Margin = new Thickness(16, CardGap, 16, 8);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        Grid top = Columns(0, -1, 0);
        top.RowDefinitions.Add(new RowDefinition { MinHeight = 34 });
        top.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Put(top, _title, 0);
        Put(top, _names, 1);
        Put(top, _periods, 2);
        Children.Add(top);
        SetRow(_head, 1);
        Children.Add(_head);

        // the chart and the lists, beside them the events; in a narrow window everything one below the other
        Grid body = Columns(-900, CardGap, -520);
        body.ColumnDefinitions[2].MaxWidth = 560;
        body.Margin = new Thickness(0, CardGap, 0, 0);
        Put(body, _main, 0);
        Put(body, _side, 2);
        SetRow(body, 2);
        Children.Add(body);

        _main.SizeChanged += (_, _) => Render();
        _refresh.Tick += (_, _) => _ = Reload();
        _refresh.Start();
        WhoCard.PortraitCame += Render;
        LocalizationManager.Instance.PropertyChanged += OnLanguage;
        Render();
        _ = Reload();
    }

    public void Stop()
    {
        _refresh.Stop();
        WhoCard.PortraitCame -= Render;
        LocalizationManager.Instance.PropertyChanged -= OnLanguage;
    }

    private void OnLanguage(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(Render);

    private bool Wide => ActualWidth >= 1150;

    /// <summary>Room for the big coins and numbers on top.</summary>
    private bool Roomy => ActualWidth >= 1390;

    private static string Loc(string key) => LocalizationManager.Instance[key];

    private static string Say(string key, params object[] parts) => string.Format(CultureInfo.CurrentCulture, Loc(key), parts);

    /// <summary>Days and months are written in the language of the page.</summary>
    private static CultureInfo Words => CultureInfo.GetCultureInfo(LocalizationManager.Instance.Language);

    private static string Num(long n) => n.ToString("N0", CultureInfo.CurrentCulture);

    private static string Signed(long n) => (n > 0 ? "+" : n < 0 ? "−" : "±") + Num(Math.Abs(n));

    private static string Big(long n) => WalletModel.Big(n, Loc("Wallet.Million"), CultureInfo.CurrentCulture);

    // ---------------------------------------------------------------- the data (worker thread)

    private async Task Reload()
    {
        if (_loading)
        {
            return;
        }

        _loading = true;
        try
        {
            int wanted;
            Loaded loaded;
            do
            {
                wanted = _charId;
                string? inGame = _directory?.Invoke()?.LocalCharacter?.Name;
                loaded = await Task.Run(() => Load(wanted, inGame));
            }
            while (wanted != _charId); // another character was chosen meanwhile

            // a booking can get its name later: the sources count too
            string signature = string.Join("|", loaded.CharId, loaded.Entries.Count, loaded.Entries.LastOrDefault()?.TsMs, loaded.Entries.Aggregate(0, (h, e) => h * 31 + (int)e.Source), loaded.Own, loaded.Account, DateTime.Today.Ticks,
                string.Join(",", loaded.Characters.Select(c => c.Name)));
            if (signature != _drawn && (_data is null || !TooltipOpen() && !_filters.Any(f => f.IsDropDownOpen)))
            {
                _drawn = signature;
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

    private static Loaded Load(int wanted, string? inGame)
    {
        List<WalletCharacter> chars = WalletLog.Characters();
        if (chars.Any(c => c.CharId != 0))
        {
            chars.RemoveAll(c => c.CharId == 0); // rows of the time before the login named its character are no character of their own
        }

        int id = (chars.Find(c => wanted != 0 ? c.CharId == wanted : c.Name == inGame) ?? chars.FirstOrDefault())?.CharId ?? 0;
        return new Loaded(chars, id, chars.Count == 0 ? new() : WalletLog.Query(id), WalletLog.Storage(id, Aion2Stock.CharacterStorageContainer), WalletLog.Storage(id, Aion2Stock.AccountStorageContainer));
    }

    // ---------------------------------------------------------------- the page

    /// <summary>Another character: its newest events, all of its sources.</summary>
    private void Choose(int id)
    {
        if (id == _data?.CharId)
        {
            return;
        }

        (_charId, _pick, _open, _eventPage, _list) = (id, null, null, 0, null);
        _main.ScrollToTop();
        _ = Reload();
    }

    /// <summary>Something else is looked at: the events start with the newest again.</summary>
    private void Show(Action change)
    {
        change();
        (_eventPage, _list) = (0, null);
        Render();
    }

    private void Render()
    {
        _title.Text = Loc("Hub.Wallet");
        if (_data is not { } d || ActualWidth == 0)
        {
            return;
        }

        _names.Children.Clear();
        foreach (WalletCharacter c in d.Characters)
        {
            _names.Children.Add(NameChip(NameOf(c), c.CharId == d.CharId, () => Choose(c.CharId)));
        }

        // in a narrow window the names get a line of their own
        SetRow(_names, Wide ? 0 : 1);
        SetColumn(_names, Wide ? 1 : 0);
        SetColumnSpan(_names, Wide ? 1 : 3);
        _names.Margin = Wide ? new Thickness(14, 0, 14, 0) : new Thickness(0, 6, 0, 0);
        _head.Child = _side.Child = null;
        SetColumnSpan(_main, Wide && d.Entries.Count > 0 ? 1 : 3);
        if (d.Entries.Count == 0)
        {
            TextBlock none = Text(Loc("Wallet.NoData"), "Brush.TextSubtle");
            none.TextWrapping = TextWrapping.Wrap;
            _main.Content = Card(none);
            return;
        }

        Border periods = Switch(new[] { 7, 14, 30, 90, 0 }.Select(days => (days == 0 ? Loc("Wallet.PeriodAll") : Say("Wallet.Days", days), days == _days, (Action)(() => Show(() => _days = days)), (string?)null)), 13);
        periods.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        _periods.Child = periods;

        // a period that starts before the first booking starts with it, and says so
        DateTime first = DateTimeOffset.FromUnixTimeMilliseconds(d.Entries[0].TsMs).LocalDateTime;
        _to = DateTime.Now;
        bool whole = _days > 0 && _to.AddDays(-_days) >= first;
        _from = whole ? _to.AddDays(-_days) : first < _to.AddHours(-1) ? first : _to.AddHours(-1);
        _period = whole ? Say("Wallet.InDays", _days) : Say("Wallet.Since", first.ToString("M", Words));
        long since = new DateTimeOffset(_from).ToUnixTimeMilliseconds();
        _entries = d.Entries;
        _rows = WalletModel.Rows(d.Entries.Where(e => e.TsMs >= since).ToList());

        FrameworkElement head = Head(d), events = Events();
        if (Wide)
        {
            head.Margin = new Thickness(0, CardGap, 0, 0);
            _head.Child = head;
            _side.Child = events;
            _main.Content = Lists(Math.Floor(_main.ActualHeight));
        }
        else
        {
            _main.Content = Below(-1, head, Lists(double.PositiveInfinity), events);
        }
    }

    private static string NameOf(WalletCharacter c) => c.Name.Length > 0 ? c.Name : c.CharId == 0 ? "?" : "#" + c.CharId;

    // ---------------------------------------------------------------- how much there is

    private FrameworkElement Head(Loaded d)
    {
        WalletCharacter who = d.Characters.First(c => c.CharId == d.CharId);
        long Balance(WalletCurrency c) => d.Entries.LastOrDefault(e => e.Currency == c)?.Balance ?? 0;
        long Change(WalletCurrency c) => _rows.Where(r => r.Currency == c && r.SourceKey != WalletModel.StartKey).Sum(r => r.Delta);

        var total = new StackPanel();
        total.Children.Add(Text(Loc("Wallet.Total"), "Brush.TextSubtle", 13, true));
        TextBlock sum = Number(Num(Balance(WalletCurrency.KinahBound) + Balance(WalletCurrency.KinahFree)), Roomy ? 31 : 27);
        sum.Foreground = Ink("Brush.Accent");
        total.Children.Add(sum);
        total.Children.Add(ChangeLine(Change(WalletCurrency.KinahBound) + Change(WalletCurrency.KinahFree), 13));
        Grid right = Columns(0, 0);
        right.VerticalAlignment = VerticalAlignment.Center;
        right.Margin = new Thickness(0, 0, Roomy ? 22 : 14, 0);
        Put(right, Coin("all", Roomy ? 58 : 44), 0);
        total.Margin = new Thickness(Roomy ? 12 : 9, 0, 0, 0);
        Put(right, total, 1);
        (string cls, int level, string? faction, int server, string? legion) = Identity(who.Name);
        FrameworkElement card = WhoCard.Build(NameOf(who), cls, level, faction, server, legion, right);

        FrameworkElement Kinah(WalletCurrency c, Func<WalletStorageReading, long> part)
        {
            long own = d.Own is { } o ? part(o) : 0, account = d.Account is { } a ? part(a) : 0;
            bool read = d.Own is not null || d.Account is not null;
            return Tile(c, Balance(c), Change(c), read ? Say("Wallet.InStorage", Num(own + account)) : "", read ? Say("Wallet.Storage", Num(own), Num(account)) : null);
        }

        DateTime reset = WalletModel.WeeklyResets(_to.AddDays(-8), _to)[^1];
        long resetMs = new DateTimeOffset(reset).ToUnixTimeMilliseconds();
        long week = d.Entries.Where(e => e.Currency == WalletCurrency.AbyssPoints && e.TsMs >= resetMs && e.Delta > 0 && (e.Flags & WalletFlags.StartUnknown) == 0).Sum(e => e.Delta);
        FrameworkElement[] tiles =
        {
            Kinah(WalletCurrency.KinahFree, s => s.Free), Kinah(WalletCurrency.KinahBound, s => s.Bound),
            Tile(WalletCurrency.AbyssPoints, Balance(WalletCurrency.AbyssPoints), Change(WalletCurrency.AbyssPoints), Say("Wallet.SinceReset", reset.ToString("ddd HH:mm", Words), Signed(week)), null),
        };
        return Wide ? Beside(new[] { 547.0, 283, 283, 283 }, tiles.Prepend(card).ToArray()) : Below(-1, card, Beside(new[] { 1.0, 1, 1 }, tiles));
    }

    /// <summary>Class, level, faction, server and legion of a character as the character list of the login has them, else its file on this computer.</summary>
    private static (string Class, int Level, string? Faction, int Server, string? Legion) Identity(string name)
    {
        TicketCharacter? listed = Aion2Tickets.Snapshot().FirstOrDefault(c => c.Name == name && c.ClassCode > 0);
        Aion2SavedCharacter? saved = listed is null ? Aion2CharacterStore.Saved().FirstOrDefault(c => c.Name == name) : null;
        int code = listed?.ClassCode ?? saved?.ClassCode ?? 0;
        return (Aion2SkillNames.ClassFromCode(code) ?? "?", listed?.Level ?? saved?.Level ?? 0, Aion2SkillNames.FactionOfCode(code), listed?.ServerId ?? saved?.ServerId ?? 0, listed?.Legion);
    }

    /// <summary>What a currency changed by in the period.</summary>
    private Fitted ChangeLine(long change, double size)
    {
        TextBlock line = Text("", "Brush.TextSubtle", size);
        line.Inlines.Add(new Run(Signed(change)) { FontWeight = FontWeights.Bold, Foreground = change == 0 ? Solid(Tone("Brush.TextSubtle")) : Ink(change > 0 ? "Brush.Heal" : "Brush.Danger") });
        line.Inlines.Add(new Run(" " + _period));
        return new Fitted(line);
    }

    /// <summary>A currency; a click shows only this one on the whole page, another click shows all again.</summary>
    private PlainButton Tile(WalletCurrency currency, long balance, long change, string small, string? tip)
    {
        string name = NameOf(currency);
        double pad = Roomy ? 16 : 12;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Roomy ? 13 : 9, 0, 0, 0) };
        words.Children.Add(new Fitted(Text(name, "Brush.TextSubtle", 13, true)));
        words.Children.Add(new Fitted(Number(Num(balance), 25, "Brush.Text")));
        words.Children.Add(ChangeLine(change, 12.5));
        if (small.Length > 0)
        {
            words.Children.Add(new Fitted(Text(small, "Brush.TextMuted", 11.5)) { Margin = new Thickness(0, 1, 0, 0) });
        }

        Grid row = Columns(0, -1);
        Put(row, Coin(currency, Roomy ? 50 : 40), 0);
        Put(row, words, 1);
        bool on = _only == currency;
        Border card = Card(row, new Thickness(on ? pad - 1.5 : pad, 0, on ? pad - 1.5 : pad, 0));
        card.Height = WhoCard.Height;
        if (on)
        {
            card.BorderBrush = Ink("Brush.Accent");
            card.BorderThickness = new Thickness(1.5);
        }

        var button = new PlainButton(card, $"{name}: {Num(balance)}", () => Show(() => (_only, _pick, _open) = (on ? null : currency, null, null))) { ToolTip = tip ?? small };
        button.MouseEnter += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        button.MouseLeave += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        return button;
    }

    // ---------------------------------------------------------------- how much there was, what brought it, what it went on

    /// <summary>The chart and under it the lists, with as many bars as there is room for; the rest of them is one bar that shows them all when clicked.</summary>
    private Grid Lists(double room)
    {
        var pairs = new List<(bool Points, List<WalletBar> In, List<WalletBar> Out)>();
        foreach (bool points in new[] { false, true })
        {
            bool Include(WalletCurrency c) => _only is null ? points == (c == WalletCurrency.AbyssPoints) : c == _only;
            if (_only is null || points == (_only == WalletCurrency.AbyssPoints))
            {
                pairs.Add((points, WalletModel.Bars(_rows, Include, true, WalletTables.Shipped), WalletModel.Bars(_rows, Include, false, WalletTables.Shipped)));
            }
        }

        bool endless = double.IsInfinity(room);
        int[] all = pairs.Select(p => Math.Max(1, Math.Max(p.In.Count, p.Out.Count))).ToArray();
        double heads = pairs.Count * (CardGap + ListHead), chart = endless ? 232 : Math.Clamp(room - heads - all.Sum() * MostBar, Math.Clamp(room * 0.27, 190, 276), 276), left = room - heads - chart;
        int rows = endless ? 14 : Math.Max(5 * pairs.Count, (int)(left / LeastBar));
        (int kinah, int ap) = WalletModel.Share(rows, all[0], all[^1]);
        int[] shown = pairs.Count == 1 ? new[] { Math.Min(rows, all[0]) } : new[] { kinah, ap };
        double pitch = endless ? MostBar - 1 : Math.Floor(Math.Clamp(left / shown.Sum(), LeastBar, MostBar));

        var cards = new List<FrameworkElement> { ChartCard(chart) };
        for (int i = 0; i < pairs.Count; i++)
        {
            (bool points, List<WalletBar> brought, List<WalletBar> spent) = pairs[i];
            bool open = _open == points;
            List<WalletBar> Fold(List<WalletBar> bars) => open ? bars : WalletModel.Fold(bars, shown[i]);
            List<WalletBar> up = Fold(brought), down = Fold(spent);
            double most = up.Concat(down).Select(b => b.Amount).DefaultIfEmpty(1).Max(); // one scale for what came and what went
            cards.Add(Beside(new[] { 1.0, 1 }, BarCard(brought, up, true, points, most, pitch, shown[i]), BarCard(spent, down, false, points, most, pitch, shown[i])));
        }

        Grid page = Below(cards.Count - 1, cards.ToArray());
        page.MinHeight = endless ? 0 : room;
        return page;
    }

    private Border ChartCard(double height)
    {
        var legend = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        foreach (WalletCurrency c in new[] { WalletCurrency.KinahFree, WalletCurrency.KinahBound, WalletCurrency.AbyssPoints }.Where(c => _only is null || c == _only))
        {
            Grid one = Columns(0, 0);
            one.Margin = new Thickness(16, 0, 0, 0);
            Put(one, Coin(c, 18), 0);
            TextBlock name = Text(NameOf(c), "Brush.TextSubtle", 12.5);
            name.Margin = new Thickness(6, 0, 0, 0);
            Put(one, name, 1);
            legend.Children.Add(one);
        }

        Grid head = Columns(0, -1);
        Put(head, Text(Loc("Wallet.Chart"), "Brush.Text", 15, true), 0);
        Put(head, legend, 1);
        double pointed = _chart is { IsMouseOver: true } old ? Mouse.GetPosition(old).X : _pointed;
        _chart = new WalletChart(_entries, _from, _to, _only, pointed) { Margin = new Thickness(0, 6, 0, 0) };
        Border card = Card(Below(1, head, _chart), new Thickness(16, 11, 16, 8));
        _chart.Margin = new Thickness(0, 6, 0, 0);
        card.Height = height;
        return card;
    }

    /// <param name="all">Every bar there is; <paramref name="shown"/> are the ones to draw, the small ones as one when there is no room for all.</param>
    private Border BarCard(List<WalletBar> all, List<WalletBar> shown, bool income, bool points, double most, double pitch, int room)
    {
        string title = Loc(points ? income ? "Wallet.ApIn" : "Wallet.ApOut" : income ? "Wallet.KinahIn" : "Wallet.KinahOut");
        Grid head = Columns(0, -1, 0);
        head.Height = 26;
        Put(head, _only is { } only ? Coin(only, 24) : Coin(points ? "ap" : "all", 24), 0);
        Put(head, new Fitted(Text(title, "Brush.Text", 14.5, true)) { Margin = new Thickness(8, 0, 10, 0) }, 1);
        TextBlock total = Number(Big(all.Sum(b => b.Amount)), 19);
        total.Foreground = all.Count == 0 ? Solid(Tone("Brush.TextMuted")) : Ink(income ? "Brush.Heal" : "Brush.Danger");
        Put(head, total, 2);
        var stack = new StackPanel();
        stack.Children.Add(head);
        if (all.Count == 0)
        {
            stack.Children.Add(Quiet(Loc("Wallet.NoRows")));
        }

        List<WalletBar> hidden = all.Except(shown).ToList();
        foreach (WalletBar bar in shown)
        {
            bool more = bar.SourceKey == WalletModel.MoreKey;
            bool? picked = _pick is null ? null : (more ? hidden : new List<WalletBar> { bar }).Any(b => IsPicked(b, income, points));
            string tip = more ? string.Join("\n", hidden.Select(b => $"{NameOf(b)}: {Num(b.Amount)}")) : string.Join("\n", new[]
            {
                NameOf(bar), $"{Num(bar.Amount)} {Loc(points ? "Wallet.Ap" : "Wallet.Free")} · {Num(bar.Count)}×", Certainty(bar.SourceKey, bar.Sure),
            }.Where(x => x.Length > 0));
            stack.Children.Add(BarRow(bar, bar.Amount / most, income, pitch - BarGap, picked, tip, more
                ? () => Show(() => _open = points)
                : () => Show(() => (_pick, _least) = (picked == true ? null : new Pick(bar.SourceKey, bar.Item, income, points), 0))));
        }

        if (_open == points && all.Count > room)
        {
            TextBlock less = Text(Loc("Wallet.Less"), "Brush.TextSubtle", 13, true);
            stack.Children.Add(new PlainButton(new Border { Height = pitch, Background = Brushes.Transparent, Child = less }, less.Text, () => Show(() => _open = null)));
        }

        return Card(stack, new Thickness(16, 12, 16, 12));
    }

    private bool IsPicked(WalletBar bar, bool income, bool points) => _pick is { } p && p.Key == bar.SourceKey && (p.Income is null || p.Income == income && p.Points == points && p.Item == bar.Item);

    /// <summary>A source as a bar as long as its share of the longest one, with its symbol, its name, how often and how much.</summary>
    private static PlainButton BarRow(WalletBar bar, double share, bool income, double height, bool? picked, string tip, Action click)
    {
        Color track = Tone("Brush.Inset"), tone = Tone(bar.SourceKey is WalletModel.UnknownKey or WalletModel.GapKey ? "Brush.TextSubtle" : income ? "Brush.Heal" : "Brush.Danger");
        Grid ground = Columns(-share, -(1 - share));
        ground.ColumnDefinitions[0].MinWidth = 3;
        // a hardly visible one is a thin line in the full colour
        ground.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = share < 0.012 ? Solid(tone) : Fixed(new LinearGradientBrush(ThemeManager.Mix(track, tone, 0.27), ThemeManager.Mix(track, tone, 0.47), 0)) });

        string name = NameOf(bar), amount = Big(bar.Amount);
        var words = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(9, 0, 12, 0) };
        if (bar.SourceKey != WalletModel.MoreKey)
        {
            TextBlock count = Text(Num(bar.Count) + "×", "Brush.TextSubtle", 12);
            count.Foreground = Solid(ThemeManager.Mix(Tone("Brush.TextSubtle"), Tone("Brush.Text"), 0.45)); // it can stand on the filled part
            count.Margin = new Thickness(9, 1, 0, 0);
            DockPanel.SetDock(count, Dock.Right);
            words.Children.Add(count);
        }

        words.Children.Add(new Fitted(Text(name, "Brush.Text", 14, true)));
        Grid line = Columns(0, -1, 0);
        line.Margin = new Thickness(6, 0, 12, 0);
        Put(line, Symbol(bar.SourceKey, bar.Item, 24), 0);
        Put(line, words, 1);
        TextBlock number = Number(amount, 15.5, "Brush.Text");
        number.Margin = NumberDrop;
        Put(line, number, 2);

        var box = new RoundedBox { CornerRadius = new CornerRadius(8), Background = Solid(track), Child = new Grid { Children = { ground, line } } };
        var veil = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2), BorderBrush = picked == true ? Ink("Brush.Accent") : Brushes.Transparent, IsHitTestVisible = false };
        var row = new Grid { Height = height, Margin = new Thickness(0, BarGap, 0, 0), Opacity = picked == false ? 0.3 : 1, Children = { box, veil } };
        var button = new PlainButton(row, $"{name}: {amount}", click) { ToolTip = tip };
        button.MouseEnter += (_, _) => veil.Background = Alpha(Tone("Brush.Text"), 0x12);
        button.MouseLeave += (_, _) => veil.Background = null;
        return button;
    }

    // ---------------------------------------------------------------- what happened last

    private Border Events()
    {
        _filters.Clear();
        Grid head = Columns(0, -1, 0);
        Put(head, Text(Loc("Wallet.Events"), "Brush.Text", 15, true), 0);
        IEnumerable<Choice> sources = _rows.Where(r => _only is null || r.Currency == _only).Select(r => r.SourceKey).Where(k => k != WalletModel.StartKey).Distinct().Select(k => new Choice(SourceName(k), k)).OrderBy(c => c.Text, StringComparer.CurrentCultureIgnoreCase);
        Put(head, Filter(sources.Prepend(new Choice(Loc("Wallet.AllSources"), "")), _pick?.Key ?? "", key => _pick = key is "" ? null : new Pick((string)key)), 1);
        Put(head, Filter(new[] { 1_000L, 10_000, 100_000, 1_000_000, 10_000_000 }.Select(n => new Choice(Say("Wallet.From", Num(n)), n)).Prepend(new Choice(Loc("Wallet.AllAmounts"), 0L)), _least, n => _least = (long)n), 2);

        WalletBar? bar = _pick is { Income: not null } p ? new WalletBar(p.Key, p.Item, 0, 0, true) : null;
        List<WalletRow> shown = Enumerable.Reverse(_rows).Where(r => (_only is null || r.Currency == _only)
            && (bar is null ? _pick is null || r.SourceKey == _pick.Key : (r.Currency == WalletCurrency.AbyssPoints) == _pick!.Points && WalletModel.Belongs(r, bar, _pick.Income!.Value, WalletTables.Shipped))
            && (_least == 0 || Math.Abs(r.Delta) >= _least && r.SourceKey != WalletModel.StartKey)).OrderByDescending(r => r.Time).ToList();

        var rows = new StackPanel();
        double at = _list?.VerticalOffset ?? 0;
        _list = new QuietScroll(rows, 16);
        _list.ScrollToVerticalOffset(at);
        int pages = Math.Max(1, (shown.Count + EventsPerPage - 1) / EventsPerPage);
        TextBlock range = Text("", "Brush.TextSubtle", 12.5);
        var turns = new StackPanel { Orientation = Orientation.Horizontal, Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed };
        var buttons = new List<(PlainButton Button, Func<int> Page)>();

        string Range(int page) => Say("Wallet.PageRange", Num(shown.Count == 0 ? 0 : page * EventsPerPage + 1), Num(Math.Min(shown.Count, (page + 1) * EventsPerPage)), Num(shown.Count));

        // only the rows change with the page, the rest stays as it is
        void Turn(int page)
        {
            _eventPage = Math.Clamp(page, 0, pages - 1);
            rows.Children.Clear();
            DateTime day = default;
            foreach (WalletRow r in shown.Skip(_eventPage * EventsPerPage).Take(EventsPerPage))
            {
                if (r.Time.Date != day)
                {
                    day = r.Time.Date;
                    string date = day.ToString("M", Words);
                    TextBlock name = Text(day == DateTime.Today ? $"{Loc("Sessions.Today")}, {date}" : day == DateTime.Today.AddDays(-1) ? $"{Loc("Sessions.Yesterday")}, {date}" : date, "Brush.TextMuted", 12, true);
                    name.Margin = new Thickness(0, rows.Children.Count == 0 ? 8 : 12, 0, 6);
                    rows.Children.Add(name);
                }

                rows.Children.Add(EventRow(r));
            }

            range.Text = Range(_eventPage);
            foreach ((PlainButton button, Func<int> to) in buttons)
            {
                int target = Math.Clamp(to(), 0, pages - 1);
                button.IsEnabled = target != _eventPage;
                button.Opacity = button.IsEnabled ? 1 : 0.4;
                button.ToolTip = Range(target);
                System.Windows.Automation.AutomationProperties.SetName(button, Range(target));
            }
        }

        foreach ((string icon, Func<int> to) in new (string, Func<int>)[] { ("first", () => 0), ("back", () => _eventPage - 1), ("next", () => _eventPage + 1), ("last", () => pages - 1) })
        {
            var frame = new Border { Width = 28, Height = 26, CornerRadius = new CornerRadius(7), Child = Icon(icon, 15, "Brush.Text", 2) };
            frame.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
            var button = new PlainButton(frame, "", () =>
            {
                Turn(to());
                _list?.ScrollToTop();
            }) { Margin = new Thickness(5, 0, 0, 0) };
            button.MouseEnter += (_, _) => frame.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
            button.MouseLeave += (_, _) => frame.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
            buttons.Add((button, to));
            turns.Children.Add(button);
        }

        Turn(_eventPage);
        if (shown.Count == 0)
        {
            rows.Children.Add(Quiet(Loc("Wallet.NoRows")));
        }

        Grid foot = Columns(-1, 0);
        foot.MinHeight = 26;
        Put(foot, range, 0);
        Put(foot, turns, 1);
        Grid all = Below(1, head, _list, foot);
        _list.Margin = new Thickness(0, 0, -16, 0);
        foot.Margin = new Thickness(0, 10, 0, 0);
        return Card(all, new Thickness(16, 11, 16, 12));
    }

    private Grid EventRow(WalletRow r)
    {
        bool start = r.SourceKey == WalletModel.StartKey;
        List<(int Item, long Quantity, long Price)> goods = WalletModel.Goods(r, WalletTables.Shipped);
        string Bought((int Item, long Quantity, long Price) g) => ItemName(g.Item) + (g.Quantity == 1 ? "" : $" {Num(g.Quantity)}×");
        string name = goods.Count == 0 ? SourceName(r.SourceKey) : goods.Count == 1 ? ItemName(goods[0].Item) : string.Join(", ", goods.Select(Bought));
        long count = goods.Count == 1 ? goods[0].Quantity : goods.Count == 0 ? r.Count : 1;
        bool quiet = start || r.SourceKey is WalletModel.UnknownKey or WalletModel.GapKey;

        Grid row = Columns(40, 32, -1, 0, 26);
        row.Height = 27;
        row.Background = Brushes.Transparent;
        Border above = RowLine();
        SetColumnSpan(above, 5);
        row.Children.Add(above);
        Put(row, Text(r.Time.ToString("HH:mm", CultureInfo.InvariantCulture), "Brush.TextMuted", 12.5), 0);
        FrameworkElement symbol = Symbol(r.SourceKey, goods.FirstOrDefault().Item, 23);
        symbol.HorizontalAlignment = HorizontalAlignment.Left;
        Put(row, symbol, 1);
        var words = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 10, 0) };
        if (count > 1)
        {
            TextBlock often = Text(Num(count) + "×", "Brush.TextMuted", 12);
            often.Margin = new Thickness(6, 1, 0, 0);
            DockPanel.SetDock(often, Dock.Right);
            words.Children.Add(often);
        }

        words.Children.Add(new Fitted(Text(name, quiet ? "Brush.TextMuted" : "Brush.Text", 13)));
        Put(row, words, 2);
        TextBlock amount = Number(start ? Num(r.Balance) : Signed(r.Delta), 13.5, "Brush.TextMuted");
        amount.Margin = NumberDrop;
        if (!start)
        {
            amount.Foreground = Ink(r.Delta > 0 ? "Brush.Heal" : "Brush.Danger");
        }

        Put(row, amount, 3);
        FrameworkElement coin = Coin(r.Currency, 18);
        coin.HorizontalAlignment = HorizontalAlignment.Right;
        Put(row, coin, 4);
        row.ToolTip = string.Join("\n", new[]
        {
            goods.Count == 0 ? name : string.Join("\n", goods.Select(Bought)), $"{r.Time.ToString("D", Words)}, {r.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}",
            start ? "" : $"{Say("Wallet.After", Num(r.Balance))} {NameOf(r.Currency)}", Certainty(r.SourceKey, !r.Star),
        }.Where(x => x.Length > 0));
        return row;
    }

    private ComboBox Filter(IEnumerable<Choice> choices, object selected, Action<object> set)
    {
        var words = new FrameworkElementFactory(typeof(TextBlock));
        words.SetBinding(TextBlock.TextProperty, new Binding(nameof(Choice.Text)));
        words.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        var box = new ComboBox
        {
            Style = ControlStyles.Of(typeof(ComboBox)), ItemTemplate = new DataTemplate { VisualTree = words }, MinWidth = 0, Margin = new Thickness(6, 0, 0, 0), FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
        };
        box.SetResourceReference(BackgroundProperty, "Brush.Inset");
        foreach (Choice c in choices)
        {
            box.Items.Add(c);
            if (Equals(c.Value, selected))
            {
                box.SelectedItem = c;
            }
        }

        if (box.SelectedIndex > 0)
        {
            box.BorderBrush = box.Foreground = Ink("Brush.Accent"); // the list is narrowed down
            box.ToolTip = box.SelectedItem.ToString();
        }

        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is Choice c)
            {
                Dispatcher.BeginInvoke(() => Show(() => set(c.Value)));
            }
        };
        _filters.Add(box);
        return box;
    }

    // ---------------------------------------------------------------- names and symbols

    private static string SourceName(string key) => Loc("Wallet.Src." + key);

    private static string NameOf(WalletBar bar) => bar.Item > 0 ? ItemName(bar.Item) : bar.SourceKey == WalletModel.MoreKey ? Say("Wallet.More", bar.Count) : SourceName(bar.SourceKey);

    private static string NameOf(WalletCurrency c) => Loc(c switch { WalletCurrency.KinahBound => "Wallet.Bound", WalletCurrency.KinahFree => "Wallet.Free", _ => "Wallet.Ap" });

    private static string ItemName(int item) => Aion2ItemNames.NameOf(item, LocalizationManager.Instance.Language) is { } name ? BoundMark.Replace(name, "") : "#" + item;

    /// <summary>How sure a source is; nothing where the name says it already.</summary>
    private static string Certainty(string key, bool sure) => key switch
    {
        WalletModel.UnknownKey => Loc("Wallet.NotKnown"),
        WalletModel.GapKey or WalletModel.StartKey or WalletModel.DayKey or WalletModel.TransferKey => "",
        _ => Loc(sure ? "Wallet.Sure" : "Wallet.Guessed"),
    };

    private static TextBlock Quiet(string text)
    {
        TextBlock block = Text(text, "Brush.TextMuted", 13);
        block.Margin = new Thickness(0, 10, 0, 0);
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    private static FrameworkElement Coin(WalletCurrency c, double size) => Coin(c switch { WalletCurrency.KinahBound => "bound", WalletCurrency.KinahFree => "free", _ => "ap" }, size);

    private static FrameworkElement Coin(string kind, double size) => (FrameworkElement?)Picture(AssetStore.Path("aion2", "wallet", $"coin_{kind}.png"), size) ?? new Border { Width = size };

    /// <summary>The game's symbol of a source, or the picture of the item bought.</summary>
    private static FrameworkElement Symbol(string key, int item, double size)
    {
        string file = key switch
        {
            "supplydaily" or "supplyweekly" or "quest" => "supply",
            "warehousedeposit" or "warehousewithdraw" => "warehouse",
            WalletModel.TransferKey => "coin_all",
            _ => key,
        };
        if ((Picture(Aion2Artwork.ItemIconPath(item), size) ?? Picture(AssetStore.Path("aion2", "wallet", file + ".png"), size)) is { } picture)
        {
            return picture;
        }

        TextBlock unknown = Text("?", "Brush.TextMuted", 15, true);
        unknown.HorizontalAlignment = HorizontalAlignment.Center;
        return new Border { Width = size, Child = key == WalletModel.UnknownKey ? unknown : key == WalletModel.MoreKey ? Icon("dots", 17, "Brush.TextSubtle", 3) : Icon("clock", 16, "Brush.TextMuted") };
    }

    private static Image? Picture(string? path, double size)
    {
        if (OverlayPictures.Load(path) is not { } source)
        {
            return null;
        }

        var image = new Image { Source = source, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    // ---------------------------------------------------------------- pictures

    /// <summary>For the pictures: a character by name, the days (0: all), one currency ("AbyssPoints"), a bar ("growth:in:ap", "shop:out:ap:503700152") or a source ("season"), the pair of lists shown in full
    /// ("ap", "kinah"), the pointer on the chart, and the portrait no saved file has.</summary>
    internal void ChooseForRender(string? name, string? days, string? only, string? pick, string? open, string? point, string? portrait)
    {
        _charId = WalletLog.Characters().Find(c => c.Name == name)?.CharId ?? 0;
        _days = int.TryParse(days, out int period) ? period : _days;
        _only = Enum.TryParse(only, out WalletCurrency currency) ? currency : null;
        _pick = pick?.Split(':') is { Length: > 0 } p && p[0].Length > 0 ? new Pick(p[0], p.Length > 3 ? int.Parse(p[3], CultureInfo.InvariantCulture) : 0, p.Length > 1 ? p[1] == "in" : null, p.Length > 2 && p[2] == "ap") : null;
        _open = open switch { "ap" => true, "kinah" => false, _ => null };
        _pointed = double.TryParse(point, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ? x : -1;
        if (portrait is { Length: > 0 } && name is { Length: > 0 })
        {
            WhoCard.SetPortrait(name, Identity(name).Server, portrait);
        }

        _ = Reload();
    }
}
