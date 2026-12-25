using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AionDPS.Ui;

/// <summary>
/// The overview of the dashboard as a board: every widget is a card that can be moved (by its title) and sized (by the corner), a ✕ takes it off and the button "Widget" at
/// the bottom of the menu puts one on it. The dashboards to choose from stand in the header of the window. Places are kept in the settings with the size of the board they were
/// made for: a layout of ours follows the size of the window, one somebody arranged keeps its size (see Factor); the contents are drawn again every second.
/// </summary>
public sealed class DashboardBoard : DockPanel
{
    private const double Cell = 10, MinW = 240, MinH = 110, Gap = HubLook.Gap, Pull = 9, Edge = 16, ScrollBarWidth = 17;

    /// <summary>The board the first layouts are drawn for (the window at 1500 x 1112).</summary>
    private const double StandardWidth = 1260, StandardHeight = 952;
    private readonly DashboardSources _src;
    private readonly Canvas _canvas = new();
    private readonly Dictionary<string, (Border Frame, Border Body, TextBlock Title)> _frames = new();
    private readonly SharedTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    // the bars are shown by PlaceFrames: with "Auto" the two keep each other alive on a board that fits exactly
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden };
    private readonly ChipRow _tabs = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Dictionary<string, UIElement> _cached = new();
    private readonly Dictionary<string, ToolPage> _pages = new();
    private List<DashboardSet> _sets;
    private int _active;
    private Dictionary<string, DashboardPlace> _places = new();

    /// <summary>A widget: a built-in one (see <see cref="HubDashboard.Widgets"/>) or a page of the app ("page:" and its id).</summary>
    private sealed record Spec(string Id, string Title, string? Opens, double W, double H, bool Cached);

    private Spec? SpecOf(string id)
    {
        if (id.StartsWith("page:", StringComparison.Ordinal))
        {
            HubPageInfo? page = _src.Pages().FirstOrDefault(p => "page:" + p.Id == id);
            return page is null ? null : new Spec(id, page.Title, null, 520, 400, true);
        }

        var w = HubDashboard.Widgets.FirstOrDefault(x => x.Id == id);
        return w is null ? null : new Spec(id, LocalizationManager.Instance[w.TitleKey], w.Opens, w.BoardW > 0 ? w.BoardW : w.W, w.BoardH > 0 ? w.BoardH : w.H, w.Static);
    }

    private static WeakReference<DashboardBoard>? _current;

    /// <summary>Whether a widget stands on any dashboard.</summary>
    public static bool Has(string id) => MeterSettings.Load().Dashboards.Any(d => d.Widgets.ContainsKey(id));

    /// <summary>Puts a widget on the dashboard that is shown (a free place; the board draws it at once when it is open, else it stands there when the dashboard is built).</summary>
    public static void AddToActive(string id)
    {
        if (_current is not null && _current.TryGetTarget(out DashboardBoard? board))
        {
            board.AddHere(id);
            return;
        }

        MeterSettings s = MeterSettings.Load();
        if (s.Dashboards.Count == 0)
        {
            return; // the board builds its sets at its first start; nothing to add to yet
        }

        DashboardSet set = s.Dashboards[Math.Clamp(s.DashboardActive, 0, s.Dashboards.Count - 1)];
        if (!set.Widgets.ContainsKey(id) && HubDashboard.Widgets.FirstOrDefault(w => w.Id == id) is { } w)
        {
            double bottom = set.Widgets.Values.Select(p => p.Y + p.H + Gap).DefaultIfEmpty(0).Max();
            set.Widgets[id] = new DashboardPlace { X = 0, Y = bottom, W = w.W, H = w.H };
            s.Save();
        }
    }

    private void AddHere(string id)
    {
        if (!_places.ContainsKey(id) && SpecOf(id) is { } spec)
        {
            Fix();
            _places[id] = Slot(spec.W, spec.H);
            Save();
            Build();
        }
    }

    public DashboardBoard(DashboardSources src)
    {
        _src = src;
        _current = new WeakReference<DashboardBoard>(this);
        MeterSettings settings = MeterSettings.Load();
        _sets = settings.Dashboards;
        if (_sets.Count == 0)
        {
            // the first start (or a layout of an earlier version): the standard dashboard
            bool first = settings.Dashboard.Count == 0;
            _sets.Add(first ? Standard(new DashboardSet()) : new DashboardSet { Widgets = settings.Dashboard });
            if (first)
            {
                settings.TargetPowerWidgetOffered = true; // it stands in the list of the button "Widget"
                settings.Save();
            }
        }

        _active = Math.Clamp(settings.DashboardActive, 0, _sets.Count - 1);
        // the first dashboard as the earlier versions made it and never changed: its widgets fill the window now
        if (_sets[0].BoardWidth == 0 && (SameLayout(_sets[0].Widgets, EarlierStandard()) || SameLayout(_sets[0].Widgets, StandardBefore215(true)) || SameLayout(_sets[0].Widgets, StandardBefore215(false))))
        {
            EarlierWidgets(_sets[0]);
        }

        // a dashboard somebody built with the widgets of the new standard in the same order: it gets the places of the standard, which end together at every edge
        foreach (DashboardSet set in _sets.Where(d => d.BoardWidth == 0 && Order(d.Widgets).SequenceEqual(Order(Standard(new DashboardSet()).Widgets))))
        {
            Standard(set);
        }

        _places = _sets[_active].Widgets;
        // the target power widget (new in 2.0.0-beta.34) is put once on the first dashboard of everybody, so they see it exists; a widget taken off again stays off
        if (!settings.TargetPowerWidgetOffered)
        {
            settings.TargetPowerWidgetOffered = true;
            if (!_sets[0].Widgets.ContainsKey("targetpower"))
            {
                var active = _places;
                _places = _sets[0].Widgets;
                _places["targetpower"] = Slot(330, 110);
                _places = active;
            }

            settings.Dashboards = _sets;
            settings.Save();
        }

        Save();
        _canvas.HorizontalAlignment = HorizontalAlignment.Left;
        _canvas.VerticalAlignment = VerticalAlignment.Top;
        _canvas.Margin = new Thickness(Edge);
        _scroll.Content = _canvas;
        Children.Add(_scroll);
        BuildTabs();
        Build();
        _scroll.SizeChanged += (_, _) => PlaceFrames();
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
    }

    /// <summary>The page of the board for the main window: the dashboards for its header, the button for its menu.</summary>
    internal ToolPage Page(bool withSheet)
    {
        var loc = LocalizationManager.Instance;
        return new ToolPage { Content = withSheet ? WithSheetOpen() : this, Cleanup = Stop, HeaderTools = _tabs, MainAction = (loc["Network.ColWidget"], loc["Hub.Dash.AddWidget"], ShowAddMenu) };
    }

    // ───────────────────────────── the size of the board ─────────────────────────────

    private DashboardSet Set => _sets[_active];

    private double ViewHeight => Math.Max(0, Math.Floor(_scroll.ActualHeight) - 2 * Edge);

    private double EndX => _places.Values.Select(p => p.X + p.W).DefaultIfEmpty(0).Max();

    private double EndY => _places.Values.Select(p => p.Y + p.H).DefaultIfEmpty(0).Max();

    /// <summary>How much larger the places are drawn than they say. A dashboard somebody arranged keeps its size in every window (then it scrolls). One that still stands as it was delivered
    /// follows the window: as much larger as the window is than its board (never past its edge), as much smaller (at least <paramref name="least"/>, then it scrolls).</summary>
    internal static double Factor(double view, double board, double end, double least, bool delivered)
    {
        if (!delivered || view <= 0 || board <= 0)
        {
            return 1;
        }

        double grown = (view + Gap) / (board + Gap);
        return grown >= 1 ? Math.Min(grown, Math.Max(1, (view + Gap) / (end + Gap))) : end > board + 0.5 ? 1 : Math.Max(least, grown);
    }

    /// <summary>Whether the places are still the ones of a layout of ours: moving, sizing, adding or taking off a widget gives the board the size of the window (<see cref="Fix"/>).</summary>
    private bool Delivered => Set.BoardWidth == StandardWidth && Set.BoardHeight == StandardHeight;

    private double FactorY => Factor(ViewHeight, Set.BoardHeight, EndY, 0.75, Delivered);

    /// <summary>Whether the board is longer than the window (then a scroll bar takes a little of the width).</summary>
    private bool Scrolls => ViewHeight > 0 && Math.Round((EndY + Gap) * FactorY) - Gap > ViewHeight + 0.5;

    private double ViewWidth => Math.Max(0, Math.Floor(_scroll.ActualWidth) - 2 * Edge - (Scrolls ? ScrollBarWidth : 0));

    private double FactorX => Factor(ViewWidth, Set.BoardWidth, EndX, 0.7, Delivered);

    /// <summary>Where a widget is drawn: its place, stretched to the size of the window. The gap between two widgets stays as it is.</summary>
    private static Rect Shown(DashboardPlace p, double fx, double fy)
    {
        double x = Math.Round(p.X * fx), y = Math.Round(p.Y * fy);
        double right = Math.Round((p.X + p.W + Gap) * fx) - Gap, bottom = Math.Round((p.Y + p.H + Gap) * fy) - Gap;
        return new Rect(x, y, Math.Max(40, right - x), Math.Max(40, bottom - y));
    }

    /// <summary>Takes a dashboard of a version before 2.15 over: its widgets stood 10 px apart and had a fixed size. One that filled the window fills it again, a small one keeps its size.</summary>
    private void TakeOver()
    {
        if (Set.BoardWidth > 0 || ViewWidth <= 0 || ViewHeight <= 0)
        {
            return;
        }

        if (_places.Count > 0)
        {
            foreach (DashboardPlace p in _places.Values)
            {
                p.X = Snap(p.X);
                p.Y = Snap(p.Y);
                p.W = Math.Max(MinW, Snap(p.W));
                p.H = Math.Max(MinH, Snap(p.H));
            }

            double left = _places.Values.Min(p => p.X), top = _places.Values.Min(p => p.Y);
            foreach (DashboardPlace p in _places.Values)
            {
                p.X -= left <= Cell ? left : 0;
                p.Y -= top <= Cell ? top : 0;
                p.W -= Gap - 10;
                p.H -= Gap - 10;
            }
        }

        Set.BoardWidth = EndX >= 900 ? EndX : ViewWidth;
        Set.BoardHeight = EndY >= 560 && (ViewHeight + Gap) / (EndY + Gap) >= 0.85 ? EndY : ViewHeight;
        Save();
    }

    /// <summary>Before a widget is moved, sized, added or taken off: the places become what is drawn now, so everything after it is in pixels of this window.</summary>
    private void Fix()
    {
        TakeOver();
        if (ViewWidth <= 0 || ViewHeight <= 0)
        {
            return;
        }

        double fx = FactorX, fy = FactorY, width = ViewWidth;
        foreach (DashboardPlace p in _places.Values)
        {
            Rect r = Shown(p, fx, fy);
            (p.X, p.Y, p.W, p.H) = (r.X, r.Y, r.Width, r.Height);
        }

        Set.BoardWidth = width;
        Set.BoardHeight = ViewHeight;
    }

    /// <summary>Puts the frames where they stand in the window as it is now.</summary>
    private void PlaceFrames()
    {
        TakeOver();
        double fx = FactorX, fy = FactorY, right = 0, bottom = 0;
        foreach (var (id, frame) in _frames)
        {
            Rect r = Shown(_places[id], fx, fy);
            Canvas.SetLeft(frame.Frame, r.X);
            Canvas.SetTop(frame.Frame, r.Y);
            frame.Frame.Width = r.Width;
            frame.Frame.Height = r.Height;
            right = Math.Max(right, r.Right);
            bottom = Math.Max(bottom, r.Bottom);
        }

        _canvas.Width = right;
        _canvas.Height = bottom;
        bool wide = ViewWidth > 0 && right > ViewWidth + 0.5;
        bool tall = Scrolls || (wide && bottom + ScrollBarWidth > ViewHeight + 0.5);
        _scroll.HorizontalScrollBarVisibility = wide ? ScrollBarVisibility.Visible : ScrollBarVisibility.Hidden;
        _scroll.VerticalScrollBarVisibility = tall ? ScrollBarVisibility.Visible : ScrollBarVisibility.Hidden;
    }

    private string NameOf(int index) => _sets[index].Name.Length > 0 ? _sets[index].Name : index == 0 ? LocalizationManager.Instance["Hub.Dash.DefaultName"] : string.Format(LocalizationManager.Instance["Hub.Dash.NewName"], index + 1);

    /// <summary>The row of dashboards in the header: one chip each (the shown one with a pencil at its edge), "…" for the ones that do not fit and a small plus for a new one.</summary>
    private void BuildTabs()
    {
        var loc = LocalizationManager.Instance;
        _tabs.Children.Clear();
        _tabs.Chosen = _active;
        for (int i = 0; i < _sets.Count; i++)
        {
            int index = i;
            bool on = i == _active;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            TextBlock label = HubLook.Text(NameOf(i), on ? "Brush.Accent" : "Brush.TextSubtle", 13, true);
            label.MaxWidth = 220;
            row.Children.Add(label);
            var chip = new Border { Height = 30, Padding = new Thickness(15, 0, 15, 0), CornerRadius = new CornerRadius(15), BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Child = row, Background = Brushes.Transparent };
            chip.SetResourceReference(Border.BorderBrushProperty, on ? "Brush.Accent" : "Brush.Border");
            chip.MouseEnter += (_, _) => chip.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
            chip.MouseLeave += (_, _) => chip.Background = Brushes.Transparent;
            chip.MouseLeftButtonUp += (_, _) => SwitchTo(index);
            if (on)
            {
                var pencil = new Border { Background = Brushes.Transparent, Padding = new Thickness(7, 4, 4, 4), Margin = new Thickness(0, 0, -6, 0), Cursor = Cursors.Hand, Child = HubLook.Icon("pencil", 13, "Brush.Accent", 2), ToolTip = loc["Hub.Dash.Rename"] };
                pencil.MouseLeftButtonUp += (_, e) =>
                {
                    ShowEditPopup(chip);
                    e.Handled = true;
                };
                row.Children.Add(pencil);
            }

            _tabs.Children.Add(chip);
        }

        _tabs.Children.Add(RoundButton("dots", string.Join(", ", Enumerable.Range(0, _sets.Count).Select(NameOf)), ShowListPopup));
        _tabs.Children.Add(RoundButton("plus", loc["Hub.Dash.AddDashboard"], ShowTemplatePopup));
    }

    private static Border RoundButton(string icon, string tip, Action<Border> click)
    {
        var button = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Child = HubLook.Icon(icon, 16, "Brush.Text", 2), ToolTip = tip, Background = Brushes.Transparent };
        button.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        button.MouseEnter += (_, _) => button.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        button.MouseLeave += (_, _) => button.Background = Brushes.Transparent;
        button.MouseLeftButtonUp += (_, _) => click(button);
        return button;
    }

    /// <summary>The frame of a small sheet that opens under a button of the header.</summary>
    private static Border PopupFrame(UIElement child)
    {
        var frame = new Border { Padding = new Thickness(12), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = child, Margin = new Thickness(0, 0, 12, 12), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = 0.5 } };
        frame.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        frame.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        return frame;
    }

    /// <summary>A line to click in a small sheet.</summary>
    private static Border PopupRow(string name, bool on, Action click)
    {
        var row = new Border { Child = HubLook.Text(name, on ? "Brush.Accent" : "Brush.Text", 13.5, on), Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(7), Cursor = Cursors.Hand, Background = Brushes.Transparent };
        row.MouseEnter += (_, _) => row.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.MouseLeftButtonUp += (_, _) => click();
        return row;
    }

    /// <summary>All dashboards under each other (the button "…" of the header, when they do not fit there).</summary>
    private void ShowListPopup(FrameworkElement anchor)
    {
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4 };
        var stack = new StackPanel { MinWidth = 200 };
        for (int i = 0; i < _sets.Count; i++)
        {
            int index = i;
            stack.Children.Add(PopupRow(NameOf(i), i == _active, () =>
            {
                popup.IsOpen = false;
                SwitchTo(index);
            }));
        }

        popup.Child = PopupFrame(stack);
        popup.IsOpen = true;
    }

    private void SwitchTo(int index)
    {
        if (index == _active && _canvas.Children.Count > 0)
        {
            return;
        }

        ReleasePages();
        _active = index;
        _places = _sets[_active].Widgets;
        Save();
        BuildTabs();
        Build();
    }

    /// <summary>The inline popup of the pencil: the name of the dashboard to change, and Delete (asks once more; the last dashboard cannot be deleted).</summary>
    private void ShowEditPopup(FrameworkElement anchor)
    {
        var loc = LocalizationManager.Instance;
        var box = new TextBox { Text = _sets[_active].Name.Length > 0 ? _sets[_active].Name : NameOf(_active), MinWidth = 200, Padding = new Thickness(6, 4, 6, 4) };
        var popup = new System.Windows.Controls.Primitives.Popup { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4 };
        void Apply()
        {
            string name = box.Text.Trim();
            _sets[_active].Name = name.Length == 0 || (_active == 0 && name == loc["Hub.Dash.DefaultName"]) ? "" : name;
            Save();
            BuildTabs();
            popup.IsOpen = false;
        }

        var ok = new Button { Content = loc["Hub.Dash.Rename"], Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => Apply();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Apply();
            }
            else if (e.Key == Key.Escape)
            {
                popup.IsOpen = false;
            }
        };
        var nameRow = new DockPanel();
        SetDock(ok, Dock.Right);
        nameRow.Children.Add(ok);
        nameRow.Children.Add(box);
        var stack = new StackPanel { Margin = new Thickness(0) };
        stack.Children.Add(nameRow);
        if (_sets.Count > 1)
        {
            var delete = new Button { Content = loc["Hub.Dash.Delete"], Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            delete.SetResourceReference(Control.ForegroundProperty, "Brush.Danger");
            bool asked = false;
            delete.Click += (_, _) =>
            {
                if (!asked)
                {
                    asked = true;
                    delete.Content = loc["Hub.Dash.DeleteSure"];
                    return;
                }

                popup.IsOpen = false;
                ReleasePages();
                _sets.RemoveAt(_active);
                _active = Math.Max(0, _active - 1);
                _places = _sets[_active].Widgets;
                Save();
                BuildTabs();
                Build();
            };
            stack.Children.Add(delete);
        }

        popup.Child = PopupFrame(stack);
        popup.IsOpen = true;
        box.Dispatcher.BeginInvoke(new Action(() => { box.Focus(); box.SelectAll(); }), System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Ends the pages that stand as widgets (their timers); a dashboard that is shown again builds them again.</summary>
    private void ReleasePages()
    {
        foreach (ToolPage page in _pages.Values)
        {
            page.Cleanup?.Invoke();
        }

        _pages.Clear();
        _cached.Clear();
    }

    public void Stop()
    {
        _timer.Stop();
        ReleasePages();
    }

    /// <summary>The standard dashboard: the checklist of all characters on top, the live meter, the last boss fight and the own checklist below.</summary>
    private static DashboardSet Standard(DashboardSet set) => Fill(set, new()
    {
        ["checkall"] = new DashboardPlace { X = 0, Y = 0, W = 1260, H = 466 },
        ["meter"] = new DashboardPlace { X = 0, Y = 480, W = 552, H = 472 },
        ["last"] = new DashboardPlace { X = 566, Y = 480, W = 340, H = 472 },
        ["todo"] = new DashboardPlace { X = 920, Y = 480, W = 340, H = 472 },
    });

    /// <summary>The five widgets of the standard of the versions before 2.15 over the whole board: a dashboard that was never changed keeps them.</summary>
    private static DashboardSet EarlierWidgets(DashboardSet set) => Fill(set, new()
    {
        ["meter"] = new DashboardPlace { X = 0, Y = 0, W = 480, H = 952 },
        ["todo"] = new DashboardPlace { X = 494, Y = 0, W = 376, H = 706 },
        ["last"] = new DashboardPlace { X = 884, Y = 0, W = 376, H = 706 },
        ["figures"] = new DashboardPlace { X = 494, Y = 720, W = 376, H = 232 },
        ["targetpower"] = new DashboardPlace { X = 884, Y = 720, W = 376, H = 232 },
    });

    /// <summary>The widgets of a layout in reading order (row by row, from the left).</summary>
    private static IEnumerable<string> Order(Dictionary<string, DashboardPlace> places) => places.OrderBy(p => Snap(p.Value.Y)).ThenBy(p => p.Value.X).Select(p => p.Key);

    private static DashboardSet Fill(DashboardSet set, Dictionary<string, DashboardPlace> places)
    {
        set.Widgets = places;
        set.BoardWidth = StandardWidth;
        set.BoardHeight = StandardHeight;
        return set;
    }

    /// <summary>The standard dashboard of 2.0 to 2.14 (without the target power widget before it was offered). Only used to find a dashboard that was never changed.</summary>
    private static Dictionary<string, DashboardPlace> StandardBefore215(bool withTargetPower)
    {
        var result = new Dictionary<string, DashboardPlace>
        {
            ["meter"] = new DashboardPlace { X = 10, Y = 10, W = 390, H = 250 },
            ["todo"] = new DashboardPlace { X = 410, Y = 10, W = 270, H = 250 },
            ["figures"] = new DashboardPlace { X = 10, Y = 270, W = 390, H = 170 },
            ["last"] = new DashboardPlace { X = 10, Y = 450, W = 390, H = 190 },
        };
        if (withTargetPower)
        {
            result["targetpower"] = new DashboardPlace { X = 410, Y = 450, W = 330, H = 110 };
        }

        return result;
    }

    /// <summary>The standard dashboard of the versions before: pairs side by side, both of a pair as high as the higher one. Only used to find a dashboard that was never changed.</summary>
    private static Dictionary<string, DashboardPlace> EarlierStandard()
    {
        var result = new Dictionary<string, DashboardPlace>();
        var shown = HubDashboard.Widgets.Where(w => !w.Static && w.Id != "targetpower" && w.Id != DebuffSpreadView.Id && w.Id != DebuffSelfView.Id && w.Id != KilledByView.Id && !ClockView.IsClock(w.Id)).ToList(); // the target power and the clocks came later: the earlier standard had none
        const double gap = 10;
        double y = gap;
        for (int i = 0; i < shown.Count; i += 2)
        {
            var pair = shown.Skip(i).Take(2).ToList();
            double height = pair.Max(w => w.H);
            for (int k = 0; k < pair.Count; k++)
            {
                result[pair[k].Id] = new DashboardPlace { X = gap + k * (520 + gap), Y = y, W = 520, H = height };
            }

            y += height + gap;
        }

        return result;
    }

    private static bool SameLayout(Dictionary<string, DashboardPlace> a, Dictionary<string, DashboardPlace> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out DashboardPlace? o) && p.Value.X == o.X && p.Value.Y == o.Y && p.Value.W == o.W && p.Value.H == o.H);

    private void Save()
    {
        var s = MeterSettings.Load();
        s.Dashboards = _sets;
        s.DashboardActive = _active;
        s.Save();
    }

    private void Build()
    {
        _canvas.Children.Clear();
        _frames.Clear();
        foreach (string id in _places.Keys.ToList())
        {
            if (SpecOf(id) is { } spec)
            {
                AddFrame(spec);
            }
            else
            {
                _places.Remove(id); // a page that is not there any more
            }
        }

        Refresh();
        PlaceFrames();
    }

    /// <summary>The settings of a widget in a small sheet under its gear (the live meter: what it shows, its look, whose damage, the reset and the boss view).</summary>
    private void ShowWidgetSettings(FrameworkElement gear, Spec widget)
    {
        var popup = new Popup { PlacementTarget = gear, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
        popup.Child = WidgetSettingsSheet(widget.Title, widget.Id);
        popup.IsOpen = true;
    }

    private static void Edit(Action<MeterSettings> change)
    {
        var s = MeterSettings.Load();
        change(s);
        s.Save();
    }

    private static CheckBox WidgetSwitch(string label, bool on, Action<bool> changed)
    {
        var box = new CheckBox { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, MaxWidth = 280 }, IsChecked = on, Foreground = OverlayDesigner.Text };
        if (Application.Current?.TryFindResource("SettingsSwitch") is Style switchStyle)
        {
            box.Style = switchStyle;
        }

        box.Click += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    private static UIElement WidgetChips(string label, string[] names, int selected, Action<int> picked)
    {
        var host = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
        host.Children.Add(new TextBlock { Text = label, Foreground = OverlayDesigner.Muted, FontSize = 11, Margin = new Thickness(0, 0, 0, 4) });
        var chips = new WrapPanel();
        var buttons = new List<Button>();
        void Mark(int on)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                buttons[i].Background = i == on ? OverlayDesigner.Orange : OverlayDesigner.Panel;
                buttons[i].Foreground = i == on ? OverlayDesigner.Ink : OverlayDesigner.Text;
            }
        }

        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            Button chip = OverlayDesigner.Chip(names[i]);
            chip.Margin = new Thickness(0, 0, 6, 6);
            chip.Click += (_, _) =>
            {
                picked(index);
                Mark(index);
            };
            buttons.Add(chip);
            chips.Children.Add(chip);
        }

        Mark(selected);
        host.Children.Add(chips);
        return host;
    }

    /// <summary>The sheet of the gear of the live meter widget (also drawn into a picture by the render tool).</summary>
    internal static Border WidgetSettingsSheet(string title, string id = "meter")
    {
        var loc = LocalizationManager.Instance;
        var stack = new StackPanel { MinWidth = 300 };
        stack.Children.Add(new TextBlock { Text = title, Foreground = OverlayDesigner.Text, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) });
        if (id == "network")
        {
            // the lines of the network analysis: one switch for the overlay, one for the widget (each with its own list)
            var settings = MeterSettings.Load();
            var muted = OverlayDesigner.Muted;
            Grid Columns() => new Grid
            {
                Margin = new Thickness(0, 2, 0, 2),
                ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(52) }, new ColumnDefinition { Width = new GridLength(52) }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            };
            var head = Columns();
            var colOverlay = new TextBlock { Text = loc["Settings.Card.Overlay"], FontSize = 10.5, Foreground = muted };
            var colWidget = new TextBlock { Text = loc["Network.ColWidget"], FontSize = 10.5, Foreground = muted };
            Grid.SetColumn(colWidget, 1);
            var legend = new TextBlock { Text = loc["Network.ShowIn"], FontSize = 11, Foreground = muted, VerticalAlignment = VerticalAlignment.Bottom };
            Grid.SetColumn(legend, 2);
            head.Children.Add(colOverlay);
            head.Children.Add(colWidget);
            head.Children.Add(legend);
            stack.Children.Add(head);
            CheckBox Pick(bool on, Func<MeterSettings, List<string>> list, string key)
            {
                var box = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
                if (Application.Current?.TryFindResource("CompactSwitch") is Style compact)
                {
                    box.Style = compact;
                }

                box.Click += (_, _) =>
                {
                    var s = MeterSettings.Load();
                    list(s).Remove(key);
                    if (box.IsChecked != true)
                    {
                        list(s).Add(key);
                    }

                    s.Save();
                };
                return box;
            }

            foreach (string line in NetworkOverlayRows.Ids)
            {
                var row = Columns();
                var overlaySwitch = Pick(!settings.NetworkOverlayHidden.Contains(line), m => m.NetworkOverlayHidden, line);
                var widgetSwitch = Pick(!settings.NetworkWidgetHidden.Contains(line), m => m.NetworkWidgetHidden, line);
                Grid.SetColumn(widgetSwitch, 1);
                var name = new TextBlock { Text = loc["Network.Row." + line], Foreground = OverlayDesigner.Text, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(name, 2);
                row.Children.Add(overlaySwitch);
                row.Children.Add(widgetSwitch);
                row.Children.Add(name);
                stack.Children.Add(row);
            }
        }
        else if (id == "assist")
        {
            var now = MeterSettings.Load();
            stack.Children.Add(WidgetChips(loc["Assist.Arrangement"], new[] { loc["Assist.Horizontal"], loc["Assist.Vertical"] }, (now.AssistWidgetVertical ?? now.AssistVertical) ? 1 : 0, i => Edit(s => s.AssistWidgetVertical = i == 1)));
            stack.Children.Add(WidgetSwitch(loc["Assist.SortByTime"], now.AssistWidgetSortByTime ?? now.AssistSortByTime, v => Edit(s => s.AssistWidgetSortByTime = v)));
        }
        else
        {
            stack.Children.Add(OpacityPanel.ModeRow(loc, () => WidgetKind.MeterMode?.Invoke() ?? 0, m => WidgetKind.SetMeterMode?.Invoke(m)));
            stack.Children.Add(OpacityPanel.StyleRow(loc, true));
            stack.Children.Add(OpacityPanel.ScopeRow(loc, true));
            stack.Children.Add(OpacityPanel.BossRow(loc));
        }

        return new Border
        {
            Child = stack, Background = OverlayDesigner.Navy, BorderBrush = OverlayDesigner.Orange, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14), Margin = new Thickness(8), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.5 },
        };
    }

    private void AddFrame(Spec widget)
    {
        var loc = LocalizationManager.Instance;
        DashboardPlace place = _places[widget.Id];
        var body = new Border { ClipToBounds = true };
        TextBlock title = HubLook.Text(widget.Title, "Brush.Text", 15, true);
        var head = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Margin = new Thickness(0, 0, -5, 10) };
        // at rest a card shows two symbols, the others (and the corner to pull) come with the mouse
        var onHover = new List<UIElement>();
        void Symbol(Border icon, bool always = false)
        {
            SetDock(icon, Dock.Right);
            head.Children.Add(icon);
            if (!always)
            {
                icon.Visibility = Visibility.Collapsed;
                onHover.Add(icon);
            }
        }

        Symbol(HubLook.HeadIcon("close", loc["Hub.Dash.RemoveWidget"], () =>
        {
            Fix();
            _places.Remove(widget.Id);
            Compact();
            Save();
            Build();
        }), true);
        // every widget can also stand over the game as an overlay, or in a small window of its own
        Symbol(HubLook.HeadIcon("pop", loc["Hub.Dash.Popout"], () => WidgetPopoutWindow.Show(widget.Id, _src)), true);
        if (HubDashboard.OverlayCapable.Contains(widget.Id))
        {
            bool On() => WidgetOverlayWindow.IsOn(MeterSettings.Load(), widget.Id);
            Border? asOverlay = null;
            asOverlay = HubLook.HeadIcon("overlay", loc[On() ? "Hub.Dash.OverlayOff" : "Hub.Dash.OverlayOn"], () =>
            {
                WidgetOverlayWindow.SetOn(widget.Id, !On());
                asOverlay!.ToolTip = loc[On() ? "Hub.Dash.OverlayOff" : "Hub.Dash.OverlayOn"];
                HubLook.SetOn(asOverlay, On());
            }, On());
            Symbol(asOverlay);
        }

        // the gear: the settings of this widget (its own, apart from the overlay's)
        if (widget.Id is "meter" or "network" or "assist")
        {
            Border? gear = null;
            gear = HubLook.HeadIcon("gear", loc["Hub.Dash.WidgetSettings"], () => ShowWidgetSettings(gear!, widget));
            Symbol(gear);
        }

        if (widget.Opens is { } opens)
        {
            Symbol(HubLook.HeadIcon("link", loc["Hub.Dash.OpenPage"], () => (opens == "sessions" ? _src.OpenSessions : (Action)(() => _src.OpenTool(opens)))()));
        }

        head.Children.Add(title);
        var inner = new DockPanel { Margin = new Thickness(18, 13, 18, 14) };
        SetDock(head, Dock.Top);
        inner.Children.Add(head);
        inner.Children.Add(body);
        // the corner to pull stands at the very edge of the card, not inside the content
        var gripLines = new System.Windows.Shapes.Path { Data = Geometry.Parse("M4,12 L12,4 M8.5,12 L12,8.5"), StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 3, 3) };
        gripLines.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Brush.IconDim");
        var grip = new Border { Width = 20, Height = 20, Cursor = Cursors.SizeNWSE, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Child = gripLines, Visibility = Visibility.Collapsed };
        onHover.Add(grip);
        var cell = new Grid();
        cell.Children.Add(inner);
        cell.Children.Add(grip);
        Border frame = HubLook.Card(cell, new Thickness(0));
        frame.Width = place.W;
        frame.Height = place.H;
        Canvas.SetLeft(frame, place.X);
        Canvas.SetTop(frame, place.Y);
        frame.MouseEnter += (_, _) => onHover.ForEach(e => e.Visibility = Visibility.Visible);
        frame.MouseLeave += (_, _) => onHover.ForEach(e => e.Visibility = Visibility.Collapsed);

        // move by the title
        Point start = default;
        double x0 = 0, y0 = 0;
        head.MouseLeftButtonDown += (_, e) =>
        {
            Fix();
            start = e.GetPosition(_canvas);
            x0 = Canvas.GetLeft(frame);
            y0 = Canvas.GetTop(frame);
            head.CaptureMouse();
            Panel.SetZIndex(frame, 10);
        };
        head.MouseMove += (_, e) =>
        {
            if (!head.IsMouseCaptured)
            {
                return;
            }

            Point now = e.GetPosition(_canvas);
            double nx = x0 + now.X - start.X, ny = y0 + now.Y - start.Y;
            var others = Others(frame).ToList();
            // left edge to another's left or right+gap or the left edge of the board; right edge to another's right or left-gap or the right edge of the window (the same for top and bottom)
            double left = Pull_(nx, others.SelectMany(o => new[] { L(o), L(o) + o.Width + Gap }).Append(0));
            double rightFit = Pull_(nx + frame.Width, others.SelectMany(o => new[] { L(o) + o.Width, L(o) - Gap }).Append(ViewWidth)) - frame.Width;
            double top = Pull_(ny, others.SelectMany(o => new[] { T(o), T(o) + o.Height + Gap }).Append(0));
            double bottomFit = Pull_(ny + frame.Height, others.SelectMany(o => new[] { T(o) + o.Height, T(o) - Gap }).Append(ViewHeight)) - frame.Height;
            Canvas.SetLeft(frame, Math.Max(0, Math.Abs(left - nx) <= Math.Abs(rightFit - nx) ? left : rightFit));
            Canvas.SetTop(frame, Math.Max(0, Math.Abs(top - ny) <= Math.Abs(bottomFit - ny) ? top : bottomFit));
        };
        head.MouseLeftButtonUp += (_, _) =>
        {
            if (!head.IsMouseCaptured)
            {
                return;
            }

            head.ReleaseMouseCapture();
            Panel.SetZIndex(frame, 0);
            place.X = Canvas.GetLeft(frame);
            place.Y = Canvas.GetTop(frame);
            Save();
            PlaceFrames();
        };

        // size by the corner
        Point s0 = default;
        double w0 = 0, h0 = 0;
        grip.MouseLeftButtonDown += (_, e) =>
        {
            Fix();
            s0 = e.GetPosition(_canvas);
            w0 = frame.Width;
            h0 = frame.Height;
            grip.CaptureMouse();
            e.Handled = true;
        };
        grip.MouseMove += (_, e) =>
        {
            if (!grip.IsMouseCaptured)
            {
                return;
            }

            Point now = e.GetPosition(_canvas);
            var others = Others(frame).ToList();
            double right = Pull_(L(frame) + w0 + now.X - s0.X, others.SelectMany(o => new[] { L(o) + o.Width, L(o) - Gap }).Append(ViewWidth));
            double bottom = Pull_(T(frame) + h0 + now.Y - s0.Y, others.SelectMany(o => new[] { T(o) + o.Height, T(o) - Gap }).Append(ViewHeight));
            frame.Width = Math.Max(MinW, right - L(frame));
            frame.Height = Math.Max(MinH, bottom - T(frame));
        };
        grip.MouseLeftButtonUp += (_, _) =>
        {
            if (!grip.IsMouseCaptured)
            {
                return;
            }

            grip.ReleaseMouseCapture();
            place.W = frame.Width;
            place.H = frame.Height;
            Save();
            PlaceFrames();
        };
        _canvas.Children.Add(frame);
        _frames[widget.Id] = (frame, body, title);
    }

    private static double Snap(double v) => Math.Round(v / Cell) * Cell;

    /// <summary>Whether a rectangle lies clear of every widget of the dashboard (with the gap between widgets).</summary>
    private bool Free(double x, double y, double w, double h, string? except = null)
    {
        foreach (var (id, o) in _places)
        {
            if (id != except && x < o.X + o.W + Gap && x + w + Gap > o.X && y < o.Y + o.H + Gap && y + h + Gap > o.Y)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The first free place for a new widget, from the top left, row by row, within the width of the window: beside or under the widgets that are there, before the board grows downwards.</summary>
    private DashboardPlace Slot(double w, double h)
    {
        double limit = ViewWidth > 0 ? ViewWidth : Set.BoardWidth > 0 ? Set.BoardWidth : StandardWidth;
        var xs = _places.Values.SelectMany(o => new[] { o.X, o.X + o.W + Gap }).Append(0).Where(x => x + w <= limit + 0.5).Distinct().OrderBy(x => x).ToList();
        foreach (double y in _places.Values.SelectMany(o => new[] { o.Y, o.Y + o.H + Gap }).Append(0).Distinct().OrderBy(y => y))
        {
            foreach (double x in xs)
            {
                if (Free(x, y, w, h))
                {
                    return new DashboardPlace { X = x, Y = y, W = w, H = h };
                }
            }
        }

        return new DashboardPlace { X = 0, Y = _places.Count == 0 ? 0 : EndY + Gap, W = w, H = h };
    }

    /// <summary>After a widget was taken off: the ones below move up into the free place, as far as nothing stands in the way.</summary>
    private void Compact()
    {
        foreach (var (id, p) in _places.OrderBy(p => p.Value.Y).ThenBy(p => p.Value.X).ToList())
        {
            double top = _places.Where(o => o.Key != id && o.Value.X < p.X + p.W + Gap && o.Value.X + o.Value.W + Gap > p.X && o.Value.Y + o.Value.H <= p.Y).Select(o => o.Value.Y + o.Value.H + Gap).DefaultIfEmpty(0).Max();
            p.Y = Math.Min(p.Y, top);
        }
    }

    /// <summary>The widgets of a layout for a new dashboard.</summary>
    private static string[] TemplateIds(string key) => key switch
    {
        "combat" => new[] { "meter", "last", "figures", "page:best", "bosses", "soon" },
        "character" => new[] { "todo", "page:profile", "page:attributes", "page:stats", "page:skills" },
        "stream" => new[] { "meter", "last", "figures", "drops", "page:stream" },
        _ => Array.Empty<string>(),
    };

    private void NewFromTemplate(string key)
    {
        var loc = LocalizationManager.Instance;
        var set = new DashboardSet { Name = Templates(loc).FirstOrDefault(t => t.Key == key && key != "empty").Name ?? "" };
        if (key == "standard")
        {
            Standard(set);
        }
        else if (key != "empty")
        {
            Columns(set, TemplateIds(key).Select(SpecOf).Where(s => s is not null).Select(s => s!).ToList());
        }

        _sets.Add(set);
        SwitchTo(_sets.Count - 1);
    }

    private static (string Key, string Name)[] Templates(LocalizationManager loc) => new[]
    {
        ("standard", loc["Hub.Dash.TplStandard"]), ("combat", loc["Hub.Dash.TplCombat"]), ("character", loc["Hub.Dash.TplCharacter"]), ("stream", loc["Hub.Dash.TplStream"]), ("empty", loc["Hub.Dash.TplEmpty"]),
    };

    /// <summary>Widgets in three columns over the whole board, each in the column that is shortest so far; the columns end together at the bottom.</summary>
    private static void Columns(DashboardSet set, List<Spec> widgets)
    {
        const int count = 3;
        double width = (StandardWidth - (count - 1) * Gap) / count;
        var columns = Enumerable.Range(0, count).Select(_ => new List<Spec>()).ToArray();
        foreach (Spec widget in widgets)
        {
            columns.MinBy(c => c.Sum(w => w.H + Gap))!.Add(widget);
        }

        var places = new Dictionary<string, DashboardPlace>();
        for (int i = 0; i < count; i++)
        {
            double wanted = columns[i].Sum(w => w.H), room = StandardHeight - Math.Max(0, columns[i].Count - 1) * Gap, y = 0;
            foreach (Spec widget in columns[i])
            {
                double height = Math.Round(widget.H * Math.Max(1, room / wanted));
                places[widget.Id] = new DashboardPlace { X = Math.Round(i * (width + Gap)), Y = y, W = Math.Round((i + 1) * (width + Gap)) - Gap - Math.Round(i * (width + Gap)), H = height };
                y += height + Gap;
            }
        }

        Fill(set, places);
    }

    /// <summary>The small plus of the row of dashboards: a new dashboard empty or from a layout.</summary>
    private void ShowTemplatePopup(FrameworkElement anchor)
    {
        var loc = LocalizationManager.Instance;
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4 };
        var stack = new StackPanel { MinWidth = 220 };
        TextBlock head = HubLook.Text(loc["Hub.Dash.AddDashboard"], "Brush.TextMuted", 12, true);
        head.Margin = new Thickness(10, 2, 0, 6);
        stack.Children.Add(head);
        foreach ((string key, string name) in Templates(loc))
        {
            stack.Children.Add(PopupRow(name, false, () =>
            {
                popup.IsOpen = false;
                NewFromTemplate(key);
            }));
        }

        popup.Child = PopupFrame(stack);
        popup.IsOpen = true;
    }

    /// <summary>Pulls a value to the nearest edge of another widget (or the gap beside it) when it is within a few pixels, else to the grid.</summary>
    private double Pull_(double v, IEnumerable<double> candidates)
    {
        double best = double.NaN, bestDistance = Pull + 0.01;
        foreach (double c in candidates)
        {
            double d = Math.Abs(v - c);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = c;
            }
        }

        return double.IsNaN(best) ? Snap(v) : best;
    }

    private IEnumerable<Border> Others(Border frame) => _frames.Values.Select(f => f.Frame).Where(f => !ReferenceEquals(f, frame));

    private static double L(Border f) => Canvas.GetLeft(f);
    private static double T(Border f) => Canvas.GetTop(f);

    private void Refresh()
    {
        DateTime now = DateTime.Now;
        foreach (var (id, (_, body, title)) in _frames)
        {
            ShowTitle(title, id);
            // the update and the news ask the network, a page of the app has its own life: they are built once
            if (SpecOf(id) is { Cached: true })
            {
                if (!_cached.TryGetValue(id, out UIElement? kept))
                {
                    if (id.StartsWith("page:", StringComparison.Ordinal))
                    {
                        ToolPage? page = _src.BuildPage(id["page:".Length..]);
                        if (page is not null)
                        {
                            _pages[id] = page;
                        }

                        kept = page?.Content ?? new TextBlock { Text = "–" };
                    }
                    else
                    {
                        kept = HubDashboard.WidgetBody(id, _src, now);
                    }

                    _cached[id] = kept;
                }

                if (!ReferenceEquals(body.Child, kept))
                {
                    if (kept is FrameworkElement element && element.Parent is Decorator oldHost)
                    {
                        oldHost.Child = null;
                    }

                    body.Child = kept;
                }

                continue;
            }

            QuietScroll.Put(body, HubDashboard.WidgetBody(id, _src, now));
        }
    }

    /// <summary>The title of a widget; the checklist says whose it is ("Checklist  Aahz").</summary>
    private void ShowTitle(TextBlock title, string id)
    {
        if (SpecOf(id) is not { } spec)
        {
            return;
        }

        string? sub = HubDashboard.SubtitleOf(id);
        string shown = spec.Title + "\n" + sub;
        if (title.Tag as string == shown)
        {
            return;
        }

        title.Tag = shown;
        title.Inlines.Clear();
        title.Inlines.Add(new System.Windows.Documents.Run(spec.Title));
        if (sub is not null)
        {
            var second = new System.Windows.Documents.Run("   " + sub) { FontSize = 12.5, FontWeight = FontWeights.Normal };
            second.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Brush.TextMuted");
            title.Inlines.Add(second);
        }
    }

    private const double SheetWidth = 500, ThumbWidth = 132, ThumbHeight = 80, Crop = 340;

    // the pictures of the panels in the sheet, taken once from the real panel (per language and accent)
    private static readonly Dictionary<string, ImageSource> Snapshots = new();

    /// <summary>The sheet of the button "Widget": every panel that can stand on the dashboard in groups, each with a picture of the real panel, a line about it and an add button (one that is on the board is dimmed with a green tick). It stands beside the button, on the board, and closes with the add, a click beside it or Esc.</summary>
    private void ShowAddMenu(FrameworkElement button)
    {
        var popup = new Popup
        {
            PlacementTarget = button, Placement = PlacementMode.Custom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade,
            CustomPopupPlacementCallback = (sheet, target, _) => new[] { new CustomPopupPlacement(new Point(target.Width + 6, target.Height - sheet.Height + 12), PopupPrimaryAxis.Vertical) },
        };
        popup.Child = BuildSheet(popup, false);
        popup.Opened += (_, _) => popup.Child.Focus();
        popup.IsOpen = true;
    }

    /// <summary>The sheet as a picture (render-tool with AIONDPS_DASHMOCK=1): the board with the open sheet over it, without a window of its own.</summary>
    private UIElement WithSheetOpen()
    {
        var grid = new Grid();
        grid.Children.Add(this);
        var sheet = BuildSheet(new Popup(), true);
        ((ScrollViewer)sheet.Child).MaxHeight = 760;
        sheet.HorizontalAlignment = HorizontalAlignment.Left;
        sheet.VerticalAlignment = VerticalAlignment.Bottom;
        sheet.Margin = new Thickness(6, 0, 0, 12);
        grid.Children.Add(sheet);
        return grid;
    }

    /// <summary>A picture of the real panel (its page for a page of the app) as it would stand on the board; null when there is none or it already stands somewhere.</summary>
    private ImageSource? Snapshot(Spec spec)
    {
        ToolPage? page = null;
        UIElement? content;
        if (spec.Id.StartsWith("page:", StringComparison.Ordinal))
        {
            page = _src.BuildPage(spec.Id["page:".Length..]);
            content = page?.Content;
        }
        else
        {
            content = HubDashboard.WidgetBody(spec.Id, _src, DateTime.Now);
        }

        try
        {
            if (content is null || (content is FrameworkElement { Parent: not null }))
            {
                return null;
            }

            // the upper left corner of the panel at its own size (so the writing stays readable in the small picture)
            double h = Math.Round(Crop * ThumbHeight / ThumbWidth);
            var element = (FrameworkElement)content;
            element.Width = spec.W;
            element.Height = spec.H;
            var host = new Canvas { Width = Crop, Height = h, ClipToBounds = true };
            host.SetResourceReference(Panel.BackgroundProperty, "Brush.Panel");
            var inset = new Border { Padding = new Thickness(14, 12, 14, 0), Width = spec.W, Height = spec.H, Child = element };
            host.Children.Add(inset);
            host.Measure(new Size(Crop, h));
            host.Arrange(new Rect(0, 0, Crop, h));
            inset.Measure(new Size(spec.W, spec.H));
            inset.Arrange(new Rect(0, 0, spec.W, spec.H));
            host.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Crop, (int)h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(host);
            bitmap.Freeze();
            inset.Child = null;
            return bitmap;
        }
        finally
        {
            page?.Cleanup?.Invoke();
        }
    }

    private Border BuildSheet(Popup popup, bool allAtOnce)
    {
        var loc = LocalizationManager.Instance;
        string cachePrefix = loc.In("Hub.Dash.Add", "en") + "|" + ThemeManager.Version + "|" + loc["Hub.Dash.Add"] + "|";
        var pending = new List<(Spec Spec, Image Image, UIElement Bars, string Key)>();

        TextBlock Label(string text, double size, string brush, FontWeight? weight = null)
        {
            var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        void Place(Spec spec)
        {
            Fix();
            _places[spec.Id] = Slot(spec.W, spec.H);
            popup.IsOpen = false;
            Save();
            Build();
        }

        // the picture of the real panel; until it is taken a few bars stand in; dimmed with a tick when the panel is already on the board
        UIElement Thumb(Spec spec, bool added)
        {
            int seed = spec.Id.Aggregate(7, (h, c) => h * 31 + c) & 0xffff;
            var grid = new Grid { Width = ThumbWidth, Height = ThumbHeight };
            var frame = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
            frame.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
            frame.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
            grid.Children.Add(frame);
            var bars = new StackPanel { Margin = new Thickness(10, 10, 10, 6) };
            for (int i = 0; i < 4; i++)
            {
                var bar = new System.Windows.Shapes.Rectangle { Height = 5, Width = i == 0 ? 40 : 22 + (seed >> (i * 3)) % 60, RadiusX = 2, RadiusY = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 5) };
                bar.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, i == 0 ? "Brush.Accent" : "Brush.TextMuted");
                bars.Children.Add(bar);
            }

            grid.Children.Add(bars);
            var image = new Image { Stretch = Stretch.Fill, Margin = new Thickness(1) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            grid.Children.Add(new Border { Child = image, CornerRadius = new CornerRadius(5), ClipToBounds = true });
            string key = cachePrefix + spec.Id;
            if (Snapshots.TryGetValue(key, out ImageSource? known))
            {
                image.Source = known;
                bars.Visibility = Visibility.Collapsed;
            }
            else
            {
                pending.Add((spec, image, bars, key));
            }

            if (added)
            {
                image.Opacity = 0.55;
                bars.Opacity = 0.25;
                grid.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x60, 0x07, 0x0d, 0x14)), CornerRadius = new CornerRadius(5) });
                grid.Children.Add(HubLook.Icon("check", 28, "Brush.Heal", 2.4));
            }

            return grid;
        }

        UIElement Entry(Spec spec)
        {
            bool added = _places.ContainsKey(spec.Id);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8), Opacity = added ? 0.7 : 1, Background = Brushes.Transparent, Cursor = added ? Cursors.Arrow : Cursors.Hand };
            var thumb = Thumb(spec, added);
            SetDock(thumb, Dock.Left);
            row.Children.Add(thumb);
            var button = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Padding = new Thickness(12, 4, 12, 4), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            if (added)
            {
                button.SetResourceReference(Border.BorderBrushProperty, "Brush.Heal");
                button.Child = Label(loc["Hub.Dash.OnBoard"], 11.5, "Brush.Heal");
            }
            else
            {
                button.SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");
                button.Child = Label(loc["Hub.Dash.Add"], 11.5, "Brush.Accent", FontWeights.SemiBold);
                row.MouseLeftButtonUp += (_, _) => Place(spec);
            }

            SetDock(button, Dock.Right);
            row.Children.Add(button);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            texts.Children.Add(Label(spec.Title, 14, "Brush.Text", FontWeights.SemiBold));
            string descKey = "Hub.Dash.Desc." + (spec.Id.StartsWith("page:", StringComparison.Ordinal) ? spec.Id["page:".Length..] : spec.Id);
            string desc = loc[descKey];
            if (desc != descKey)
            {
                var line = Label(desc, 12, "Brush.TextMuted");
                line.TextWrapping = TextWrapping.Wrap;
                line.TextTrimming = TextTrimming.None;
                line.Margin = new Thickness(0, 2, 0, 0);
                texts.Children.Add(line);
            }

            row.Children.Add(texts);
            return row;
        }

        var list = new StackPanel();
        var title = new DockPanel { Margin = new Thickness(0, 0, 14, 14) };
        var reset = Label(loc["Hub.Dash.Reset"], 12, "Brush.TextMuted");
        reset.Cursor = Cursors.Hand;
        bool sure = false;
        reset.MouseLeftButtonUp += (_, _) =>
        {
            if (!sure)
            {
                sure = true;
                reset.Text = loc["Hub.Dash.ResetSure"];
                reset.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
                return;
            }

            Standard(Set);
            _places = Set.Widgets;
            popup.IsOpen = false;
            Save();
            Build();
        };
        SetDock(reset, Dock.Right);
        title.Children.Add(reset);
        title.Children.Add(Label(loc["Hub.Dash.Extend"], 16, "Brush.Text", FontWeights.SemiBold));
        list.Children.Add(title);
        foreach (var widget in HubDashboard.Widgets)
        {
            list.Children.Add(Entry(SpecOf(widget.Id)!));
        }

        // only widgets are offered here (the pages of the app are not; a page that already stands on a dashboard stays)

        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(300, ActualHeight - 40) };
        var sheet = new Border { Child = scroll, Width = SheetWidth, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(18, 16, 10, 8), Margin = new Thickness(12), Focusable = true, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.6 } };
        sheet.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        sheet.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        sheet.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                popup.IsOpen = false;
                e.Handled = true;
            }
        };

        // the pictures are taken one after the other while the sheet is open, so it appears at once and fills
        void TakeNext()
        {
            while (pending.Count > 0)
            {
                if (!allAtOnce && !popup.IsOpen)
                {
                    return;
                }

                var (spec, image, bars, key) = pending[0];
                pending.RemoveAt(0);
                try
                {
                    if (Snapshot(spec) is { } picture)
                    {
                        Snapshots[key] = picture;
                        image.Source = picture;
                        bars.Visibility = Visibility.Collapsed;
                    }
                }
                catch (Exception)
                {
                    // a panel that cannot be drawn stays with its bars
                }

                if (!allAtOnce)
                {
                    sheet.Dispatcher.BeginInvoke(new Action(TakeNext), System.Windows.Threading.DispatcherPriority.Background);
                    return;
                }
            }
        }

        if (allAtOnce)
        {
            TakeNext();
        }
        else
        {
            popup.Opened += (_, _) => sheet.Dispatcher.BeginInvoke(new Action(TakeNext), System.Windows.Threading.DispatcherPriority.Background);
        }

        return sheet;
    }
}
