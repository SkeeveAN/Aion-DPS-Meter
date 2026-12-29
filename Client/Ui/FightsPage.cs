using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Combat;
using AionDPS.History;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>What the page of the fights needs from the running program: the extra data and the deaths of a stay, the names of the own characters, the comparison, where a fight's replay asks for the ways other clients sent, and what aiondps.com holds of a player (name, server).</summary>
internal sealed record FightServices(
    Func<SessionInfo, FightExtras?> Extras,
    Func<SessionInfo, IReadOnlyList<DeathRecord>?> Deaths,
    Action<SessionInfo?> Compare,
    Func<SessionInfo, BossAttempt?, FightExtras, ReplayData?> Replay,
    Func<string?> InGame,
    Action? LoadSaved = null,
    Func<string, int, Task<Upload.RemoteCharacter?>>? Remote = null);

/// <summary>
/// Every fight the program has recorded, on one page in three states: the list over the whole width; a fight (or a whole run) with the list beside it; the replay of the fight in the same place. The head of
/// the fight and its two doors stay where they are, only what is under them changes. Another fight chosen in the list keeps the state, the tab and the player. The parts are in the other files of this class.
/// </summary>
internal sealed partial class FightsPage : Grid
{
    private enum Seen { List, Report, Replay }

    /// <summary>What the page is made for: the list beside a fight that is never narrower than <see cref="FightWidth"/>. In a narrower window the list gets slim instead.</summary>
    private const double SideWide = 344, SideSlim = 152, SideGap = 14, FightWidth = 1074, FightHeight = 1014, Edge = 16;

    /// <summary>What was looked at last, for the next time the page is opened.</summary>
    private sealed class Memory
    {
        public Seen View { get; set; } = Seen.List;

        public int Kind { get; set; }

        public double Hours { get; set; } = 6;

        public string Tab { get; set; } = "skills";

        /// <summary>The player looked at; empty: the own character.</summary>
        public string Who { get; set; } = "";

        public FightMode Mode { get; set; } = FightMode.Damage;

        public int? Stay { get; set; }

        public DateTime? Fight { get; set; }

        /// <summary>The newest stay at that time: with a newer one the page opens with the list again.</summary>
        public int Newest { get; set; }
    }

    private static Memory _last = new();

    private readonly SessionRecorder _recorder;
    private readonly FightServices _services;
    private readonly SharedTimer _tick = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<int, FightRow> _rows = new();
    private readonly Grid _wide = new(), _side = new();
    private readonly QuietScroll _right = new(null, Edge) { Focusable = false };
    private FightRecords _records = FightRecords.Empty;
    private HashSet<string> _own = new(StringComparer.Ordinal);
    private bool _reading, _readAgain, _stopped;

    private Seen _view = Seen.List;
    private SessionInfo? _stay;
    private DateTime? _fightAt; // the start of the boss fight that is shown; null: the whole stay

    public FightsPage(SessionRecorder recorder, FightServices services)
    {
        (_recorder, _services) = (recorder, services);
        Margin = new Thickness(Edge);
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition());
        SetColumnSpan(_wide, 2);
        SetColumn(_right, 1);
        _right.Margin = new Thickness(SideGap, 0, -Edge, 0);
        Children.Add(_wide);
        Children.Add(_side);
        Children.Add(_right);

        if (_recorder.Sessions.Count > 0)
        {
            SessionInfo newest = _recorder.Sessions.MaxBy(s => s.Start)!;
            _day = newest.Start.Date;
            if (_last.Newest == newest.Number && _last.View != Seen.List && _recorder.Sessions.FirstOrDefault(s => s.Number == _last.Stay) is { } kept)
            {
                (_view, _stay, _fightAt, _day) = (_last.View, kept, _last.Fight, kept.Start.Date);
            }
        }

        BuildList();
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged || _view != Seen.List)
            {
                RenderAll();
            }
        };
        _recorder.Changed += OnRecorderChanged;
        FightHistory.Changed += OnHistoryChanged;
        LocalizationManager.Instance.PropertyChanged += OnLanguage;
        WhoCard.PortraitCame += RedrawPlayer;
        _tick.Tick += OnTick;
        _tick.Start();
        _services.LoadSaved?.Invoke();
        _ = ReadHistory();
    }

    /// <summary>The page goes away: nothing calls it any more, and what was looked at is kept for the next time.</summary>
    public void Stop()
    {
        _stopped = true;
        _tick.Stop();
        _recorder.Changed -= OnRecorderChanged;
        FightHistory.Changed -= OnHistoryChanged;
        LocalizationManager.Instance.PropertyChanged -= OnLanguage;
        WhoCard.PortraitCame -= RedrawPlayer;
        StopFight();
        (_last.View, _last.Stay, _last.Fight) = (_view, _stay?.Number, _fightAt);
        _last.Newest = _recorder.Sessions.Count > 0 ? _recorder.Sessions.MaxBy(s => s.Start)!.Number : 0;
    }

    /// <summary>Forgets what was looked at (for the pictures and tests).</summary>
    internal static void Forget() => _last = new Memory();

    // ---------------------------------------------------------------- data

    /// <summary>The best times and the names of the own characters, read on a worker thread.</summary>
    private async Task ReadHistory()
    {
        if (_reading)
        {
            _readAgain = true;
            return;
        }

        _reading = true;
        try
        {
            do
            {
                _readAgain = false;
                List<SessionInfo> live = _recorder.Sessions.Where(s => !s.IsOpen).ToList();
                (FightRecords records, HashSet<string> own) = await Task.Run(() =>
                {
                    List<StayRecord> all = FightHistory.All(live);
                    return (new FightRecords(all), all.Select(s => s.Character).Where(c => c.Length > 0).ToHashSet(StringComparer.Ordinal));
                });
                if (_stopped)
                {
                    return;
                }

                bool names = !own.SetEquals(_own);
                (_records, _own) = (records, own);
                if (names)
                {
                    _rows.Clear();
                }

                RenderAll();
            }
            while (_readAgain);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CrashLog.Skipped("fights page", ex);
        }
        finally
        {
            _reading = false;
        }
    }

    private void OnHistoryChanged() => Dispatcher.BeginInvoke(() => _ = ReadHistory());

    private void OnLanguage(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        BuildList();
        RenderAll();
    });

    private void OnRecorderChanged() => Dispatcher.BeginInvoke(() =>
    {
        if (_stopped)
        {
            return;
        }

        if (_stay is not null && !_recorder.Sessions.Contains(_stay))
        {
            Close();
        }

        RenderAll();
    });

    private int? OwnIdOf(SessionInfo stay)
    {
        IReadOnlyCollection<string> own = _own;
        if (_services.InGame() is { Length: > 0 } name && !_own.Contains(name))
        {
            own = _own.Append(name).ToHashSet(StringComparer.Ordinal);
        }

        return FightRow.OwnIdOf(stay, own);
    }

    private FightRow RowOf(SessionInfo stay)
    {
        if (!_rows.TryGetValue(stay.Number, out FightRow? row) || !row.IsCurrent || !ReferenceEquals(row.Stay, stay))
        {
            if (stay.IsOpen)
            {
                _recorder.CaptureHp(stay);
            }

            _rows[stay.Number] = row = FightRow.Of(stay, _services.Deaths(stay), OwnIdOf(stay));
        }

        return row;
    }

    /// <summary>A running stay grows: its line in the list and, when it is the one looked at, its fight are drawn again, but not under a tooltip that is being read.</summary>
    private void OnTick(object? sender, EventArgs e)
    {
        if (!IsVisible || _recorder.Current is not { } running || _rows.TryGetValue(running.Number, out FightRow? row) && row.IsCurrent || TooltipOpen())
        {
            return;
        }

        RefreshRunning(running);
        if (ReferenceEquals(running, _stay) && Mouse.LeftButton == MouseButtonState.Released)
        {
            RefreshFight();
        }
    }

    // ---------------------------------------------------------------- from one state to the other

    /// <summary>The width of the page without its edges.</summary>
    private double Room => ActualWidth > 0 ? ActualWidth : FixedPage.PageWidth - 2 * Edge;

    private bool Slim => Room < SideWide + SideGap + FightWidth - 14; // a few pixels less cost nothing

    /// <summary>The width of the part with the fight.</summary>
    private double FightRoom => Room - SideGap - (Slim ? SideSlim : SideWide) - (ActualHeight > 0 && ActualHeight < FightHeight - 1 ? 4 : 0); // where it scrolls the bar takes a little more than the edge of the page

    private void RenderAll()
    {
        if (_stopped || ActualWidth == 0)
        {
            return;
        }

        bool list = _view == Seen.List || _stay is null;
        _wide.Visibility = list ? Visibility.Visible : Visibility.Collapsed;
        _side.Visibility = _right.Visibility = list ? Visibility.Collapsed : Visibility.Visible;
        if (list)
        {
            RenderWide();
        }
        else
        {
            RenderSide();
            RenderFight();
        }
    }

    /// <summary>Shows a stay: one boss fight of it, or the whole of it. The replay stays the replay, the tab and the player stay too.</summary>
    private void Open(SessionInfo stay, DateTime? fight, bool reveal = false)
    {
        (_stay, _fightAt) = (stay, fight);
        if (_view == Seen.List || fight is null)
        {
            _view = Seen.Report;
        }

        if (stay.Start.Date != _day)
        {
            GoToDay(stay.Start.Date, stay);
        }

        _revealSide = reveal || _side.Visibility != Visibility.Visible;
        _right.ScrollToTop();
        RenderAll();
    }

    /// <summary>Back to the list over the whole width.</summary>
    private void Close()
    {
        StopFight();
        (_view, _stay, _fightAt) = (Seen.List, null, null);
        _right.Content = null;
        RenderAll();
    }

    private void Look(Seen view)
    {
        if (_view != view)
        {
            _view = view;
            RenderFight();
        }
    }

    /// <summary>
    /// Goes to a player of a stay (a double click in the meter, "open fight" of the best fights): the last boss fight that player was in, or the whole stay without one.
    /// </summary>
    public void ShowStay(int number, string player, FightMode mode, DateTime? fight = null)
    {
        if (_recorder.Sessions.FirstOrDefault(s => s.Number == number) is not { } stay)
        {
            return;
        }

        (_last.Kind, _search) = (0, "");
        if (_searchBox is not null)
        {
            _searchBox.Text = "";
        }

        (_last.Who, _last.Mode, _last.Tab) = (player, mode, "skills");
        FightRow row = RowOf(stay);
        BossAttempt? wanted = fight is { } at ? row.Fights.MinBy(f => Math.Abs((f.Start - at).TotalSeconds)) : row.Fights.LastOrDefault();
        _view = Seen.List;
        Open(stay, wanted?.Start, true);
    }

    /// <summary>
    /// A state for a picture: "list", "list:3:1" (the mouse on the second fight of the third stay by time), "fight:3:1:skills:Name" (a tab and a player), "run:3", "replay:3:1", "search:word".
    /// </summary>
    internal void ChooseForRender(string state)
    {
        string[] parts = state.Split(':');
        List<SessionInfo> stays = _recorder.Sessions.OrderBy(s => s.Start).ToList();
        SessionInfo? stay = parts.Length > 1 && int.TryParse(parts[1], out int number) ? stays[number] : null;
        BossAttempt? fight = stay is not null && parts.Length > 2 && int.TryParse(parts[2], out int which) ? RowOf(stay).Fights[which] : null;
        switch (parts[0])
        {
            case "search":
                _search = parts[1];
                _headFor = default;
                RenderAll();
                break;
            case "list":
                (_litStay, _litFight) = (stay, fight?.Start);
                RenderAll();
                break;
            default:
                (_last.Tab, _last.Who) = (parts.Length > 3 ? parts[3] : "skills", parts.Length > 4 ? parts[4] : "");
                _last.Mode = parts.Length > 5 ? Enum.Parse<FightMode>(parts[5]) : FightMode.Damage;
                string more = parts.Length > 6 ? parts[6] : ""; // what is open on the sheet: "debuffs", "boss", "passives", "use12"
                (_sheet, _passives, _showUse) = (more is "debuffs" or "boss" ? more : "buffs", more == "passives", more.StartsWith("use", StringComparison.Ordinal) ? int.Parse(more[3..]) : -1);
                Open(stay!, fight?.Start, true);
                if (parts[0] == "replay")
                {
                    Look(Seen.Replay);
                }

                if (more == "menu")
                {
                    Border sheet = MenuSheet(StayLines(stay!), () => { });
                    (sheet.HorizontalAlignment, sheet.VerticalAlignment, sheet.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 176, 16, 0));
                    SetColumnSpan(sheet, 9);
                    Children.Add(sheet);
                }

                break;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && !e.Handled && _view != Seen.List)
        {
            e.Handled = true;
            Close();
        }
        else if (!e.Handled && FilmKey(e.Key))
        {
            e.Handled = true;
        }
    }
}
