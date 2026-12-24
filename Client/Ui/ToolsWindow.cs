using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;

namespace AionDPS.Ui;

/// <summary>One tool of the tools window: its entry in the list on the left.</summary>
public sealed record ToolEntry(string Id, string Title, bool OwnWindow = false, bool Sub = false);

/// <summary>What the tools window shows for a tool: the page, and what has to happen when the page goes away (stop timers, close the hosted window).</summary>
public sealed class ToolPage
{
    public required UIElement Content { get; init; }

    public Action? Cleanup { get; init; }

    /// <summary>The tab a tool with tabs shows now (null for a tool without tabs); the window keeps a size per tab.</summary>
    public Func<string>? CurrentTab { get; init; }

    /// <summary>What the page puts into the header of the main window, beside its round buttons (the dashboards to choose from); null for most pages.</summary>
    public UIElement? HeaderTools { get; init; }

    /// <summary>The one thing to do on this page, as the filled button at the bottom of the menu (the dashboard: put a widget on it); the click hands over the button, for a sheet beside it.</summary>
    public (string Label, string Tip, Action<FrameworkElement> Click)? MainAction { get; init; }

    /// <summary>Raised by the page when the player chooses another tab.</summary>
    public event Action? TabChanged;

    public void RaiseTabChanged() => TabChanged?.Invoke();
}

/// <summary>
/// The window of all tools: on the left the tools in the order of the Tools menu (a line between the groups of the menu), on the right the page of the chosen tool.
/// A tool that is a large window of its own (the combat analyzer) is marked and opens that window instead.
/// </summary>
public sealed class ToolsWindow : Window
{
    private readonly Func<string, ToolPage?> _build;
    private readonly Action<string> _openOwn;
    private readonly Dictionary<string, RadioButton> _buttons = new();
    private readonly Dictionary<string, ToolEntry> _entries = new();
    private readonly Border _host = new();
    private ToolPage? _page;
    private string? _current;
    private bool _selecting;
    private bool _applyingWidth;
    private readonly DispatcherTimer _saveWidth = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private Border _navBorder = null!;
    private StackPanel _navList = null!;
    private Button _navToggle = null!;
    private string _sizeKey = "";

    /// <summary>The width a tool's page starts with when the player has not sized it yet: a checklist is narrow, the design editor wide.</summary>
    internal static double DefaultWidth(string id) => id switch
    {
        "checklist" => 660,
        "weekpoints" => 1100,
        "attributes" => 1060,
        "statcalc" => 1180,
        "craft" => 980,
        "assist" => 640,
        "timetable" => 720,
        "stream" => 760,
        "dummy" => 1300,
        "theme" => 1700,
        _ => 860,
    };

    /// <summary>The tools of the list on the left, in the order of the Tools menu (a line between the groups): the window of the running meter and the pictures of the website show the same list.</summary>
    public static ToolEntry[][] Groups()
    {
        var loc = LocalizationManager.Instance;
        var groups = new[]
        {
            new[] { new ToolEntry("checklist", loc["Main.MenuTools.Checklist"]), new ToolEntry("weekpoints", loc["Main.MenuTools.WeekPoints"]), new ToolEntry("attributes", loc["Main.MenuTools.Attributes"]), new ToolEntry("statcalc", loc["Main.MenuTools.StatCalc"]) },
            new[] { new ToolEntry("loot", loc["Main.MenuTools.Loot"]), new ToolEntry("craft", loc["Main.MenuTools.Craft"]), new ToolEntry("petmap", loc["Settings.Nav.PetMap"]), new ToolEntry("petmap.pets", loc["Settings.Nav.Pets"], Sub: true), new ToolEntry("petmap.gather", loc["Settings.Nav.Gather"], Sub: true) },
            new[] { new ToolEntry("combat", loc["Settings.Nav.Combat"]), new ToolEntry("assist", loc["Main.MenuTools.Assist"]) },
            new[] { new ToolEntry("dummy", loc["Main.MenuTools.DummyTest"]), new ToolEntry("analyzer", loc["Main.MenuTools.Analyzer"], OwnWindow: true) },
            new[] { new ToolEntry("timetable", loc["Settings.Nav.Timetable"]), new ToolEntry("boss", loc["Settings.Nav.Boss"]) },
            new[] { new ToolEntry("theme", loc["Main.MenuTools.ThemeEditor"]), new ToolEntry("stream", loc["Main.MenuTools.Stream"]), new ToolEntry("network", loc["Settings.Nav.Network"]) },
        };
        var settings = MeterSettings.Load();
        return groups.Select(g => g.Where(t => ToolSwitch.IsOn(settings, t.Id)).ToArray()).Where(g => g.Length > 0).ToArray();
    }

    public ToolsWindow(IReadOnlyList<IReadOnlyList<ToolEntry>> groups, Func<string, ToolPage?> build, Action<string> openOwn)
    {
        _build = build;
        _openOwn = openOwn;
        Title = LocalizationManager.Instance["Main.MenuTools"];
        Width = 1320;
        Height = 840;
        MinWidth = 300;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        // where the window was left and how high it was
        MeterSettings saved = MeterSettings.Load();
        if (saved.ToolsWindowHeight is > 0)
        {
            Height = Math.Clamp(saved.ToolsWindowHeight.Value, MinHeight, WindowPlacement.Primary().Height);
        }

        if (saved.ToolsWindowLeft is { } left && saved.ToolsWindowTop is { } top)
        {
            // where it was left, on whichever monitor; one that is not connected any more puts it in the middle of the meter again (the first monitor)
            WindowPlacement.Resolve(new Rect(left, top, Width, Height), out bool moved);
            if (!moved)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = left;
                Top = top;
            }
        }

        var nav = new StackPanel { Margin = new Thickness(6) };
        var template = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='RadioButton'>" +
            "<Border x:Name='Bd' Background='Transparent' CornerRadius='7' Padding='12,8'><ContentPresenter/></Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#1a2b38'/></Trigger>" +
            "<Trigger Property='IsChecked' Value='True'><Setter TargetName='Bd' Property='Background' Value='#26405a'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>");
        bool first = true;
        foreach (var group in groups)
        {
            if (!first)
            {
                nav.Children.Add(new Border { Height = 1, Margin = new Thickness(6, 5, 6, 5), Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString("#294557")! });
            }

            first = false;
            foreach (ToolEntry entry in group)
            {
                var button = new RadioButton
                {
                    GroupName = "Tools", Template = template, Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(entry.Sub ? 22 : 0, 0, 0, 2),
                    Foreground = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString("#9db3c2")!,
                    Content = new TextBlock { Text = entry.OwnWindow ? entry.Title + "  ↗" : entry.Title, FontSize = entry.Sub ? 12 : 13, TextTrimming = TextTrimming.CharacterEllipsis },
                };
                button.Checked += (_, _) =>
                {
                    button.Foreground = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString("#ffba42")!;
                    if (!_selecting)
                    {
                        Select(entry.Id);
                    }
                };
                button.Unchecked += (_, _) => button.Foreground = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString("#9db3c2")!;
                _entries[entry.Id] = entry;
                _buttons[entry.Id] = button;
                nav.Children.Add(button);
            }
        }

        _navList = nav;
        _navToggle = new Button { Content = "«", Width = 28, Height = 26, Padding = new Thickness(0), Margin = new Thickness(6, 6, 6, 0), HorizontalAlignment = HorizontalAlignment.Right, ToolTip = LocalizationManager.Instance["Tools.NavFold"] };
        _navToggle.Click += (_, _) =>
        {
            MeterSettings s = MeterSettings.Load();
            s.ToolsNavCollapsed = !s.ToolsNavCollapsed;
            s.Save();
            ApplyNav(s.ToolsNavCollapsed);
        };
        var navBody = new DockPanel();
        DockPanel.SetDock(_navToggle, Dock.Top);
        navBody.Children.Add(_navToggle);
        navBody.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = nav });
        var navBorder = new Border { Width = 220, Child = navBody, BorderThickness = new Thickness(0, 0, 1, 0) };
        _navBorder = navBorder;
        navBorder.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString("#11202b")!;
        navBorder.BorderBrush = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString("#294557")!;
        var root = new DockPanel();
        DockPanel.SetDock(navBorder, Dock.Left);
        root.Children.Add(navBorder);
        root.Children.Add(_host);
        Content = root;
        ThemedChrome.Apply(this);
        ApplyNav(MeterSettings.Load().ToolsNavCollapsed);
        _saveWidth.Tick += (_, _) =>
        {
            _saveWidth.Stop();
            SaveSize();
        };
        // the player sizes the window for the tool that is shown: the width is kept for that tool
        SizeChanged += (_, e) =>
        {
            if (!_applyingWidth && _page is not null)
            {
                _saveWidth.Stop();
                _saveWidth.Start();
            }
        };
        LocationChanged += (_, _) =>
        {
            if (_page is not null)
            {
                _saveWidth.Stop();
                _saveWidth.Start();
            }
        };
        Closing += (_, _) =>
        {
            // what the last drag left, kept even when the window is closed before the pause ran out
            SaveSize();
        };
        Closed += (_, _) =>
        {
            _saveWidth.Stop();
            DisposePage();
        };
    }

    /// <summary>Shows the page of a tool (or opens its own window).</summary>
    public void Select(string id)
    {
        if (!_buttons.TryGetValue(id, out RadioButton? button))
        {
            return;
        }

        if (_entries[id].OwnWindow)
        {
            // opens its own window and keeps the page that is shown: a click, not a choice
            _openOwn(id);
            if (_current is not null && _buttons.TryGetValue(_current, out RadioButton? shown))
            {
                _selecting = true;
                shown.IsChecked = true;
                _selecting = false;
            }
            else
            {
                button.IsChecked = false;
            }

            return;
        }

        if (_current == id && _page is not null)
        {
            return;
        }

        // what the last drag left belongs to the tool that is leaving
        _saveWidth.Stop();
        SaveSize();
        DisposePage();
        _current = id;
        _selecting = true;
        button.IsChecked = true;
        _selecting = false;

        _page = _build(id);
        if (_page is not null)
        {
            _page.TabChanged += OnTabChanged;
        }

        _sizeKey = KeyFor(id);
        ApplySize(id);
        if (_page is not null)
        {
            _host.Child = _page.Content;
        }
        else
        {
            var none = new TextBlock { Text = "–", Margin = new Thickness(20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            none.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            _host.Child = none;
        }
    }

    private void ApplyNav(bool collapsed)
    {
        _navList.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        _navBorder.Width = collapsed ? 40 : 220;
        _navToggle.Content = collapsed ? "»" : "«";
        _navToggle.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        _navToggle.Margin = collapsed ? new Thickness(0, 6, 0, 0) : new Thickness(6, 6, 6, 0);
    }

    /// <summary>The key a size is kept under: the tool, and for a tool with tabs the tab ("dummy/analyse").</summary>
    private string KeyFor(string id) => _page?.CurrentTab?.Invoke() is { Length: > 0 } tab ? id + "/" + tab : id;

    /// <summary>The player chose another tab: the size of the one that was shown is kept, the window takes the size of the new one.</summary>
    private void OnTabChanged()
    {
        if (_current is null)
        {
            return;
        }

        _saveWidth.Stop();
        SaveSize();
        _sizeKey = KeyFor(_current);
        ApplySize(_current);
    }

    /// <summary>Keeps width, height and place of the window for what is shown (the tool, or its tab).</summary>
    private void SaveSize()
    {
        if (_sizeKey.Length == 0 || WindowState != WindowState.Normal)
        {
            return;
        }

        MeterSettings s = MeterSettings.Load();
        s.ToolWidths[_sizeKey] = Math.Round(ActualWidth);
        s.ToolHeights[_sizeKey] = Math.Round(ActualHeight);
        if (WindowPlacement.CanSave)
        {
            s.ToolsWindowLeft = Left;
            s.ToolsWindowTop = Top;
        }

        s.ToolsWindowHeight = Math.Round(ActualHeight);
        s.Save();
    }

    /// <summary>The window takes the size this tool (or its tab) has: kept from the last time, else what the tool had without tabs, else its start width and the last height, within the screen.</summary>
    private void ApplySize(string id)
    {
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        MeterSettings s = MeterSettings.Load();
        double width = s.ToolWidths.TryGetValue(_sizeKey, out double w) ? w : s.ToolWidths.TryGetValue(id, out double w0) ? w0 : DefaultWidth(id);
        double height = s.ToolHeights.TryGetValue(_sizeKey, out double h) ? h : s.ToolHeights.TryGetValue(id, out double h0) ? h0 : s.ToolsWindowHeight ?? Height;
        // the screen the window is on, not the first one: on a second monitor the window stays where it is when another tool is chosen
        Rect area = double.IsNaN(Left) || double.IsNaN(Top) ? WindowPlacement.Primary() : WindowPlacement.WorkAreaOf(new Rect(Left, Top, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height));
        width = Math.Clamp(width, MinWidth, area.Width);
        height = Math.Clamp(height, MinHeight, area.Height);
        _applyingWidth = true;
        Width = width;
        Height = height;
        if (Left + width > area.Right)
        {
            Left = Math.Max(area.Left, area.Right - width);
        }

        if (Top + height > area.Bottom)
        {
            Top = Math.Max(area.Top, area.Bottom - height);
        }

        _applyingWidth = false;
    }

    private void DisposePage()
    {
        _host.Child = null;
        _page?.Cleanup?.Invoke();
        _page = null;
    }
}
