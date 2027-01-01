using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Combat;
using AionDPS.Combat.Sources;
using AionDPS.Data;
using AionDPS.History;
using AionDPS.Update;
using AionDPS.Upload;
using VelopackUpdateInfo = Velopack.UpdateInfo;

namespace AionDPS.Ui;

/// <summary>Moved out of the main window: Hub.</summary>
internal sealed class HubController
{
    private readonly AppCore _h;

    public HubController(AppCore host)
    {
        _h = host;
        OverlayDesigner.ToolSettings = BuildToolPageContent;
        OverlayDesigner.OpenSpeechSettings = () =>
        {
            ShowHub();
            if (_hubWindow is { } hub)
            {
                hub.GoTo("tools", "combat");
                hub.SelectToolSettingsForRender();
            }
        };
        OverlayDesigner.RefreshAll = () => ApplySettingsEverywhere(MeterSettings.Load());
    }

    internal DateTime _streamSettingsAt = DateTime.MinValue;

    /// <summary>Tracked so a second click on "App Settings" while one is already open focuses the
    /// existing window instead of opening a confusing second editor on the same settings file --
    /// see OnSettingsClicked. Cleared in the window's Closed handler.</summary>
    internal SettingsWindow? _settingsWindow;

    internal FeedbackWindow? _feedbackWindow;

    internal ToolsWindow? _toolsWindow;

    internal HubWindow? _hubWindow;

    /// <summary>What the gear calculator opens with when the profile sends the player on to it.</summary>
    private (string? Name, string? Slot) _gearAsked;

    internal bool _hubLanguageQueued;

    internal SessionInfo? _pendingCompare;

    /// <summary>A fight the best fights page asked for: the sessions page opens at it when it is built next.</summary>
    private Action<FightsPage>? _pendingFight;
    private FightsPage? _fightsPage;

    /// <summary>Goes to the page of the fights (the dashboard opens when it is not there) and shows a fight on it, when one is named.</summary>
    internal void OpenFights(Action<FightsPage>? show)
    {
        ShowHub();
        if (_fightsPage is { } open)
        {
            show?.Invoke(open);
            return;
        }

        _pendingFight = show;
        _hubWindow?.GoTo("combat", "sessions");
    }

    /// <summary>"Open fight" of the best fights page: the stay's file joins the sessions (unless it is there already) and the sessions page shows it, on the own character.</summary>
    internal void OpenSavedFight(string file, int zoneId, DateTime stayStart, string character)
    {
        OpenFights(page => ShowPendingFight(page, (file, zoneId, stayStart, character)));
    }

    private void ShowPendingFight(FightsPage page, (string File, int ZoneId, DateTime StayStart, string Character) wanted)
    {
        SessionInfo? stay = _h._sessions.Sessions.FirstOrDefault(s => s.ZoneId == wanted.ZoneId && Math.Abs((s.Start - wanted.StayStart).TotalSeconds) < 30);
        if (stay is null)
        {
            try
            {
                stay = _h._sessions.Import(SessionFile.Load(wanted.File));
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException or UnauthorizedAccessException)
            {
                return; // the file is gone or damaged: the sessions page just opens
            }
        }

        page.ShowStay(stay.Number, wanted.Character, FightMode.Damage);
    }

    internal bool _savedSessionsLoaded;

    /// <summary>The window mode is on (the "all overlays" hotkey): the app is up and no overlay stands over the game. The other state is the overlay mode: the app is away and the overlays stand.</summary>
    internal bool _overlayMode;

    internal void OnFeedbackClicked(object sender, RoutedEventArgs e)
    {
        // the form sends what is typed to the community server: only with the privacy policy accepted
        if (!PrivacyConsent.EnsureForUploadSwitch(_h.OwnerWindow))
        {
            return;
        }

        if (_feedbackWindow is not null)
        {
            _feedbackWindow.Activate();
            return;
        }

        // the form of the hub: the meter window is hidden then and cannot be its owner
        _feedbackWindow = new FeedbackWindow(MeterSettings.Load()) { Owner = _h.OwnerWindow };
        if (_h.OwnerWindow is null)
        {
            _feedbackWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        _feedbackWindow.Closed += (_, _) => _feedbackWindow = null;
        _feedbackWindow.Show();
    }

    /// <summary>
    /// Non-modal per the user's request ("Settings bitte als 2. Fenster öffnen") -- Show(), not
    /// ShowDialog(), so AppCore stays interactive while Settings is open. SettingsWindow no
    /// longer uses DialogResult for _h reason (see its Saved event remarks); applying the
    /// settings here happens from that event instead of a ShowDialog() return value.
    /// </summary>
    internal void OnSettingsClicked(object sender, RoutedEventArgs e)
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.ShowModule(null);
            _settingsWindow.Activate();
            return;
        }

        OpenSettings(null);
    }

    /// <summary>A tool of the Tools menu: all tools share one window, the tools in the order of the menu on the left, the page of the chosen one on the right.</summary>
    /// <summary>The overlay designer on or off (hotkey and menu): every overlay can be moved at once, see OverlayDesigner.</summary>
    internal void ToggleOverlayDesigner()
    {
        OverlayDesigner.Toggle(() => ApplySettingsEverywhere(MeterSettings.Load()));
    }

    /// <summary>The button "Overlay designer" of the hub: the game comes to the front so the overlays can be placed over it, and the "Done" button of the designer brings the hub back. Only _h click moves windows; the hotkey does not.</summary>
    internal void StartDesignerFromHub()
    {
        HubWindow? hub = _hubWindow;
        if (OverlayDesigner.Active || hub is null)
        {
            ToggleOverlayDesigner(); // already on: the click switches it off, nothing moves
            return;
        }

        bool wasOnTop = hub.Topmost;
        ToggleOverlayDesigner();
        OverlayDesigner.ReturnTo = activate =>
        {
            hub = _hubWindow ?? hub; // the interface may have been built again meanwhile (another language)
            hub.Topmost = wasOnTop;
            if (activate)
            {
                if (hub.WindowState == WindowState.Minimized)
                {
                    hub.WindowState = WindowState.Normal;
                }

                hub.Activate();
            }
        };
        if (wasOnTop)
        {
            hub.Topmost = false; // otherwise it would stay in front of the game
        }

        GameWindow.BringToFront();
    }

    /// <summary>The close button of the new interface: ask whether to end the program or to put it into the system tray (unless the answer was kept with "do not ask again").</summary>
    /// <summary>Brings the dashboard to the front (opens it when it is not there).</summary>
    internal void ShowHub()
    {
        if (_hubWindow is { } hub)
        {
            hub.Show();
            hub.WindowState = WindowState.Normal;
            hub.Activate();
        }
        else
        {
            OnOpenHubClicked(_h, new RoutedEventArgs());
        }
    }

    internal bool HubMayClose()
    {
        if (_h._hubForceClose || !_h._hubIsMain || AppCore.Headless || _hubWindow is not { } hub)
        {
            return true;
        }

        var settings = MeterSettings.Load();
        int action = settings.HubCloseAction;
        if (action == 0)
        {
            var loc = LocalizationManager.Instance;
            bool remember = false;
            var box = ThemedMessageBox.Build(hub, loc["Hub.Close.Text"], loc["Hub.Close.Title"], MessageBoxButton.YesNoCancel, MessageBoxImage.Question,
                loc["Hub.Close.Remember"], on => remember = on, out var answer, (loc["Hub.Close.Tray"], loc["Hub.Close.Exit"], loc["Config.Cancel"]));
            box.MinWidth = 0;
            box.ShowDialog();
            action = answer.Value switch { MessageBoxResult.Yes => 2, MessageBoxResult.No => 1, _ => 0 };
            if (action == 0)
            {
                return false;
            }

            if (remember)
            {
                var fresh = MeterSettings.Load();
                fresh.HubCloseAction = action;
                fresh.Save();
            }
        }

        if (action == 2 && _h._trayIcon is not null)
        {
            hub.Hide();
            return false;
        }

        return true;
    }

    /// <summary>
    /// The new interface is built again, in the same place and size, on the same tab and page. Its texts are read once when it is built, so a change of the language (in the settings or in the
    /// first-start wizard) builds it anew. Closing the old one must not end the program.
    /// </summary>
    internal void ReopenHub()
    {
        if (_hubWindow is not { } old)
        {
            return;
        }

        Rect bounds = old.WindowState == WindowState.Normal ? new Rect(old.Left, old.Top, old.Width, old.Height) : old.RestoreBounds;
        WindowState state = old.WindowState;
        string sectionId = old.SectionId;
        string? entryId = old.EntryId;
        bool main = _h._hubIsMain;
        _h._hubIsMain = false;
        old.Close();
        _hubWindow = null;
        OnOpenHubClicked(_h, new RoutedEventArgs());
        _h._hubIsMain = main;
        if (_hubWindow is { } hub)
        {
            // the widgets over the game and in windows of their own were made from the sources of the old window: they are made again (the overlays by the controller, the windows in their places)
            _h._widgetOverlays?.Dispose();
            _h._widgetOverlays = new WidgetOverlayController(() => _hubWindow?.OverlaySources());
            WidgetPopoutWindow.ReopenAll(hub.OverlaySources());

            hub.WindowStartupLocation = WindowStartupLocation.Manual;
            hub.Left = bounds.Left;
            hub.Top = bounds.Top;
            hub.Width = bounds.Width;
            hub.Height = bounds.Height;
            if (state == WindowState.Maximized)
            {
                hub.WindowState = WindowState.Maximized;
            }

            if (entryId is not null)
            {
                hub.SelectForRender(sectionId, entryId);
            }
        }
    }

    /// <summary>The language changed: when the open new interface was built in another one it is built again (a moment later, never inside the event that changed it, and not while the first-start wizard is open).</summary>
    internal void OnLanguageChangedForHub(bool afterSave = false)
    {
        if (_hubWindow is not { } hub || (hub.BuiltLanguage == LocalizationManager.Instance.Language && hub.BuiltTheme == ThemeManager.Version) || _hubLanguageQueued || _h._firstStartWizardOpen)
        {
            return;
        }

        // while the settings of the client are open the page stays as it is (what is typed there is not lost); it is built again when the settings are saved or another page is chosen
        if (!afterSave && hub.EntryId?.StartsWith("client.", StringComparison.Ordinal) == true)
        {
            return;
        }

        _hubLanguageQueued = true;
        _h.Dispatcher.BeginInvoke(new Action(() =>
        {
            _hubLanguageQueued = false;
            if (_hubWindow is { } open && (open.BuiltLanguage != LocalizationManager.Instance.Language || open.BuiltTheme != ThemeManager.Version))
            {
                ReopenHub();
            }
        }), DispatcherPriority.ApplicationIdle);
    }

    internal void OnOpenHubClicked(object sender, RoutedEventArgs e)
    {
        if (_hubWindow is { IsLoaded: true })
        {
            _hubWindow.Activate();
            return;
        }

        _hubWindow = new HubWindow(
            id => BuildToolPage(id),
            tool =>
            {
                if (tool == "analyzer")
                {
                    OpenFights(null);
                }
            },
            () =>
            {
                ShowHub();
            },
            () => OpenSettings(null),
            () =>
            {
                if (!_h.GameIsRunning())
                {
                    return new HubStatus(false, null, null, null);
                }

                var directory = _h._source?.Entities as Aion2.Aion2EntityDirectory;
                var own = directory?.LocalCharacter;
                string? className = own is null ? null : Aion2.Protocol.Aion2SkillNames.ClassFromCode(own.ClassCode);
                string? server = own is { ServerId: > 0 } ? Aion2.Protocol.Aion2Servers.ShortNameOf(own.ServerId, LocalizationManager.Instance.Language) : null;
                return new HubStatus(own is not null, own?.Name, className, server);
            });
        // before the dashboard is built again with the sources: a widget that finds no list of the meter then would show a dash for good
        _hubWindow.ConfirmClose = HubMayClose;
        _hubWindow.MeterView = () => BuildMeterView();
        _hubWindow.MeterSampleView = () => BuildMeterView(true); // the page of the meter in the hub: a sample while nothing is fought, the widget in front stays as it is
        _hubWindow.ToggleDesigner = StartDesignerFromHub;
        FarmMapLinks.OpenDesigner = StartDesignerFromHub;
        FarmMapLinks.ShowDashboard = () => _hubWindow?.GoTo("dashboard", "overview");
        _hubWindow.OpenFeedback = () => OnFeedbackClicked(_h, new RoutedEventArgs());
        _hubWindow.PageChanged = () => OnLanguageChangedForHub();
        _hubWindow.SetDashboardSources(() => _h._sessions.Sessions, AppVersion.Text);
        // once: the recordings of earlier runs become the first entries of the history (a child process, in the background)
        HistoryBuilder.Start(() => _h.Dispatcher.BeginInvoke(new Action(() => _hubWindow?.RefreshHistory())));
        _h.StartGameLog();
        _hubWindow.Closed += (_, _) =>
        {
            _hubWindow = null;
            if (_h._hubIsMain)
            {
                _h.Exit();
            }
        };
        _hubWindow.Show();
        // the overlay mode puts the window into the taskbar; bringing it back from there is the window mode
        _hubWindow.StateChanged += (_, _) =>
        {
            if (_overlayMode && _hubWindow is { WindowState: not WindowState.Minimized })
            {
                _h.Overlays.ToggleAllOverlays();
            }
        };
        WidgetKind.MeterMode = () => (int)_h._mode;
        WidgetKind.SetMeterMode = mode => _h.SetMode((AppCore.MeterMode)mode);
        WidgetKind.ApplyMeterSettings = () => _h.RefreshCharacterSettings(MeterSettings.Load());
        RegisterWidgetBodies();
        WidgetKind.MeterHasRows = () => _h._rows.Count > 0;
        LudraGuideView.Provider = () => _h._liveSource?.Entities is Aion2.Aion2EntityDirectory guideDirectory ? BossForecast.BuildGuide(guideDirectory, DateTime.Now) : Array.Empty<GuideEntry>();
        DebuffSelfView.Provider = () => _h._liveSource?.Entities is Aion2.Aion2EntityDirectory selfDirectory ? DebuffSelfView.Build(selfDirectory, DateTime.Now) : Array.Empty<DebuffSelfRow>();
        KilledByView.Provider = () => _h._liveSource?.Entities is Aion2.Aion2EntityDirectory killedDirectory ? KilledByView.Build(killedDirectory, _h._aggregator.Events, DateTime.Now) : null;
        DebuffSpreadView.Provider = () => _h._liveSource?.Entities is Aion2.Aion2EntityDirectory spreadDirectory ? DebuffSpreadView.Build(spreadDirectory, DateTime.Now) : Array.Empty<DebuffSpreadRow>();
        TargetPowerView.Provider = () => _h._liveSource?.Entities is Aion2.Aion2EntityDirectory directory ? TargetPowerView.Build(directory) : null;
        _h._widgetOverlays ??= new WidgetOverlayController(() => _hubWindow?.OverlaySources());
    }

    /// <summary>The meter's list as the compact overlay draws it (class icon, name, the bar in the class colour, DPS), for the widget of the live meter: the same rows, the same look.</summary>
    /// <summary>The list of the meter with five made-up players, shown on the meter's page while no fight is running (the real rows replace it as soon as there are any).</summary>
    internal static System.Collections.ObjectModel.ObservableCollection<PlayerRow> MeterSampleRows()
    {
        var rows = new System.Collections.ObjectModel.ObservableCollection<PlayerRow>();
        (string Name, string Cls, long Dmg, double Dps)[] sample =
        {
            ("Jinwoo", "Gladiator", 2_514_236, 8300), ("Goku", "Ranger", 2_168_400, 7100), ("Ichigo", "Sorcerer", 1_904_100, 6800), ("Naruto", "Cleric", 934_200, 3900), ("Tsubasa", "Spiritmaster", 540_800, 2100),
        };
        long total = sample.Sum(x => x.Dmg);
        int rank = 0;
        foreach (var x in sample)
        {
            rows.Add(new PlayerRow(++rank) { Name = x.Name, ClassName = x.Cls, Damage = x.Dmg, Dps = x.Dps, SharePercent = 100.0 * x.Dmg / total, FillPercent = 100.0 * x.Dmg / sample[0].Dmg, Rank = rank,
                Faction = "Elyos", ShowCombatPower = true, CombatPower = 212_145 - rank * 9_300 });
        }

        return rows;
    }

    /// <summary>The widgets of the tools: the body of a tool's overlay (or its page) without a window, built once per widget.</summary>
    internal void RegisterWidgetBodies()
    {
        var bodies = HubDashboard.ExtraBodies;
        bodies["bosshp"] = () => _h._combat?.CreateView("Settings.Combat.CardBossHp").DetachBody();
        bodies["bosscast"] = () => _h._combat?.CreateView("Settings.Combat.CardBossCast").DetachBody();
        bodies["targetoftarget"] = () => _h._combat?.CreateView("Combat.Element.TargetOfTarget").DetachBody();
        bodies["network"] = () => _h._network?.CreateView(true).DetachBody();
        bodies["petmap"] = () => PetMapControllerNow().CreateMapView().DetachBody();
        bodies["petlist"] = () => PetMapControllerNow().CreateListView().DetachBody();
        bodies["loot"] = () => _h._loot?.CreateView().DetachBody();
        bodies["craft"] = () => _h._craft?.CreateView().DetachBody();
        bodies["assist"] = () => _h._assist?.CreateView().DetachBody();
        bodies["dummy"] = () => _h._dummy?.CreateView().DetachBody();
    }

    private PetMapController PetMapControllerNow() => _h._petMapController ??= new PetMapController(() => _h._source?.Entities as Aion2EntityDirectory);

    internal UIElement BuildMeterView(bool sampleWhenEmpty = false)
    {
        // whose rows this view shows (the overlay and the widget each have their own choice): a view of its own on the shared list, so the two never filter each other
        bool forOverlay = HubDashboard.MeterForOverlay;
        string scopeNow = ScopeOfView();
        string ScopeOfView()
        {
            var current = MeterSettings.Load();
            return forOverlay ? current.MeterScopeOverlay : current.MeterScopeWidget;
        }

        bool InScope(object item)
        {
            // with no live source (a stored fight) nobody can be told apart: everything shows
            if (item is not PlayerRow row || scopeNow is not ("Self" or "Group") || _h._liveSource?.Entities is not { } entities)
            {
                return true;
            }

            return entities.IsLocalPlayer(row.ObjectId) || (scopeNow == "Group" && _h._groupNames.Contains(row.Name));
        }


        // the little tag in the header of the compact look: the whose-damage choice, a click goes on to the next (you, your group, everybody)
        var scopeText = new TextBlock { FontSize = 10, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        scopeText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.OverlayText");
        string ScopeName(string scope) => LocalizationManager.Instance[scope == "Self" ? "Main.FilterSelf" : scope == "Group" ? "Main.FilterGroup" : "Main.Scope.All"];
        scopeText.Text = ScopeName(scopeNow);
        var scopeTag = new Border
        {
            CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(6, 0, 0, 0), Cursor = Cursors.Hand, Background = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            Child = scopeText, ToolTip = LocalizationManager.Instance["Designer.MeterScope"],
        };
        scopeTag.MouseLeftButtonUp += (_, e) =>
        {
            var current = MeterSettings.Load();
            string now = forOverlay ? current.MeterScopeOverlay : current.MeterScopeWidget;
            string next = now == "All" ? "Self" : now == "Self" ? "Group" : "All";
            if (forOverlay)
            {
                current.MeterScopeOverlay = next;
            }
            else
            {
                current.MeterScopeWidget = next;
            }

            current.Save();
            WidgetKind.RaiseMeterScopeChanged();
            e.Handled = true;
        };
        // the header of the meter overlay as it was: what is fought, how long it ran, the mode; below it the legend of the three numbers (the texts are the overlay's own, kept up to date by UpdateCompactOverlay)
        TextBlock Bound(TextBlock source, double size, string brush, FontWeight? weight = null, HorizontalAlignment align = HorizontalAlignment.Left)
        {
            var text = new TextBlock { FontSize = size, HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            if (weight is { } w)
            {
                text.FontWeight = w;
            }

            text.SetResourceReference(TextBlock.ForegroundProperty, brush);
            text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = source });
            return text;
        }

        UIElement Head(bool withInstance = false)
        {
            var header = new DockPanel { Margin = new Thickness(4, 0, 4, 4) };
            TextBlock mode = Bound(_h.MeterRows.MeterHeader.Mode, 10, "Brush.OverlayText", FontWeights.Bold);
            var modeTag = new Border { CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(6, 0, 0, 0), Background = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), Child = mode };
            DockPanel.SetDock(modeTag, Dock.Right);
            header.Children.Add(modeTag);
            if (withInstance)
            {
                // the compact look carries the whose-damage tag (the chips show their rows only)
                if (!forOverlay)
                {
                    scopeText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
                    scopeTag.Background = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80));
                }

                DockPanel.SetDock(scopeTag, Dock.Right);
                header.Children.Add(scopeTag);
            }

            TextBlock time = Bound(_h.MeterRows.MeterHeader.Time, 12, "Brush.Accent");
            DockPanel.SetDock(time, Dock.Right);
            header.Children.Add(time);
            TextBlock target = Bound(_h.MeterRows.MeterHeader.Target, 13, "Brush.OverlayText", FontWeights.Bold);
            header.Children.Add(target);
            if (!withInstance)
            {
                return header;
            }

            // the widget (not the overlay over the game) names the instance the character is in, on top of everything: instance and target stand on a band in the theme's accent
            // colour (a see-through layer and a stripe, so it reads in every theme), the texts in the theme's text colour
            TextBlock instance = Bound(_h.MeterRows.MeterHeader.Instance, 11, "Brush.Text", FontWeights.SemiBold);
            instance.Margin = new Thickness(0, 0, 0, 2);
            instance.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = _h.MeterRows.MeterHeader.Instance, Converter = new InstanceVisibility() });
            // the mode tag too: in the theme's text colour on a faint layer of it (white text on a white layer is lost in the light themes)
            mode.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            var tagLayer = new Border { CornerRadius = new CornerRadius(3), Opacity = 0.18 };
            tagLayer.SetResourceReference(Border.BackgroundProperty, "Brush.Text");
            modeTag.Background = Brushes.Transparent;
            var tagHost = new Grid { Margin = modeTag.Margin };
            modeTag.Margin = new Thickness(0);
            header.Children.Remove(modeTag);
            tagHost.Children.Add(tagLayer);
            tagHost.Children.Add(modeTag);
            DockPanel.SetDock(tagHost, Dock.Right);
            header.Children.Insert(0, tagHost);
            target.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            time.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            header.Margin = new Thickness(0);
            var content = new StackPanel { Margin = new Thickness(11, 4, 8, 5) };
            content.Children.Add(instance);
            content.Children.Add(header);
            return AccentBand(content);
        }

        var legend = new Grid { Margin = new Thickness(4, 0, 4, 1) };
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        var player = new TextBlock { Text = LocalizationManager.Instance["Main.Overlay.ColPlayer"], FontSize = 9 };
        player.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextSubtle");
        Grid.SetColumn(player, 1);
        legend.Children.Add(player);
        TextBlock rate = Bound(_h.MeterRows.MeterHeader.Rate, 9, "Brush.TextSubtle");
        rate.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(rate, 2);
        legend.Children.Add(rate);
        TextBlock share = Bound(_h.MeterRows.MeterHeader.Share, 9, "Brush.TextSubtle", align: HorizontalAlignment.Right);
        Grid.SetColumn(share, 3);
        legend.Children.Add(share);
        TextBlock total = Bound(_h.MeterRows.MeterHeader.Total, 9, "Brush.TextSubtle", align: HorizontalAlignment.Right);
        Grid.SetColumn(total, 4);
        legend.Children.Add(total);

        System.Collections.ObjectModel.ObservableCollection<PlayerRow>? sampleRows = sampleWhenEmpty ? MeterSampleRows() : null;
        var realView = new System.Windows.Data.CollectionViewSource { Source = _h._rows }.View;
        realView.Filter = InScope;
        // a view of its own has no order: it takes the order of the shared view (damage, or what the look "Own" sorts by), live
        void SyncSort()
        {
            var shared = _h._playersView;
            if (shared is null || shared.SortDescriptions.Count == 0)
            {
                return;
            }

            string property = shared.SortDescriptions[0].PropertyName;
            if (realView.SortDescriptions.Count == 1 && realView.SortDescriptions[0].PropertyName == property)
            {
                return;
            }

            using (realView.DeferRefresh())
            {
                realView.SortDescriptions.Clear();
                realView.SortDescriptions.Add(new System.ComponentModel.SortDescription(property, System.ComponentModel.ListSortDirection.Descending));
                if (realView is System.ComponentModel.ICollectionViewLiveShaping live && live.CanChangeLiveSorting)
                {
                    live.IsLiveSorting = true;
                    live.LiveSortingProperties.Clear();
                    live.LiveSortingProperties.Add(property);
                }
            }
        }

        SyncSort();
        var list = new QuietItemsControl { ItemsSource = realView, ItemTemplate = MeterRowTemplates.Compact };
        Grid.SetIsSharedSizeScope(list, true);
        // a double click on a player goes to the fight on the page of the fights
        var openAnalyzer = new MouseButtonEventHandler((sender, e) =>
        {
            object? context = (e.OriginalSource as FrameworkElement)?.DataContext ?? (e.OriginalSource as FrameworkContentElement)?.DataContext;
            if (e.ClickCount == 2 && context is PlayerRow row)
            {
                _h.SessionData.OpenFightsAt(row.Name);
            }
        });
        list.AddHandler(UIElement.MouseLeftButtonDownEvent, openAnalyzer, true);
        var compact = new StackPanel();
        UIElement liveHead = Head(true);
        compact.Children.Add(liveHead);
        compact.Children.Add(legend);
        compact.Children.Add(list);
        // the other look of the DPS overlay: one chip per player
        var chipList = new QuietItemsControl { ItemsSource = realView, ItemTemplate = MeterRowTemplates.Chip };
        chipList.AddHandler(UIElement.MouseLeftButtonDownEvent, openAnalyzer, true); // the looks Chips and Own too
        // the same rows in the look of the main window: what the look "Chips" shows in the widget there
        var cardList = new QuietItemsControl { ItemsSource = realView, ItemTemplate = MeterRowTemplates.Card };
        Grid.SetIsSharedSizeScope(cardList, true);
        cardList.AddHandler(UIElement.MouseLeftButtonDownEvent, openAnalyzer, true);
        var sampleNote = new TextBlock { Text = LocalizationManager.Instance["Hub.Meter.SampleNote"], FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 8, 4, 0), Visibility = Visibility.Collapsed };
        sampleNote.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
        // nothing fought since the last map change or the start of the program: the last boss fight stands in, under a heading of its own, until the first hit. Not over the game: there an empty list stays away
        var lastHead = new ContentControl { Focusable = false, Visibility = Visibility.Collapsed };
        (BossSnapshot Boss, string Scope, IReadOnlyList<PlayerRow> Rows)? last = null;
        void ChooseRows()
        {
            // with no real rows the sample stands in (only on the page of the meter, not on the widget over the game)
            bool useSample = sampleRows is not null && _h._rows.Count == 0;
            bool empty = !useSample && !forOverlay && !_h._historyMode && _h._rows.Count == 0;
            if (!empty || _h._lastInstance.Bosses.FirstOrDefault() is not { } boss)
            {
                last = null;
            }
            else if (last?.Boss != boss || last?.Scope != scopeNow)
            {
                last = (boss, scopeNow, boss.RowsOf(scopeNow));
                lastHead.Content = LastFightHead(boss, _h._lastInstance.Title);
            }

            bool useLast = last is { Rows.Count: > 0 };
            lastHead.Visibility = useLast ? Visibility.Visible : Visibility.Collapsed;
            liveHead.Visibility = useLast ? Visibility.Collapsed : Visibility.Visible;
            legend.Visibility = useLast && _h._mode != AppCore.MeterMode.Damage ? Visibility.Collapsed : Visibility.Visible; // the kept fight holds the damage, the legend names what the mode in use shows
            System.Collections.IEnumerable source = useSample ? sampleRows! : useLast ? last!.Value.Rows : realView;
            list.ItemsSource = source;
            chipList.ItemsSource = source;
            cardList.ItemsSource = source;
            sampleNote.Text = LocalizationManager.Instance[useSample ? "Hub.Meter.SampleNote" : "Hub.Meter.Waiting"];
            sampleNote.Visibility = useSample || (empty && !useLast) ? Visibility.Visible : Visibility.Collapsed;
        }

        void ApplyScope()
        {
            string wanted = ScopeOfView();
            if (wanted != scopeNow)
            {
                scopeNow = wanted;
                scopeText.Text = ScopeName(wanted);
                realView.Refresh();
                ChooseRows();
            }
        }

        System.Collections.Specialized.NotifyCollectionChangedEventHandler rowsChanged = (_, _) =>
        {
            realView.Refresh(); // a new party member may have come in
            ChooseRows();
        };
        ChooseRows();
        // the header of the chips: what is fought, how long, the mode, and the legend over the columns the chips share (rank and symbol, name, DPS, total)
        var chipLegend = new Grid { Margin = new Thickness(8, 0, 8, 1) };
        chipLegend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        chipLegend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        chipLegend.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "ChipDamage" });
        var chipPlayer = new TextBlock { Text = LocalizationManager.Instance["Main.Overlay.ColPlayer"], FontSize = 9 };
        chipPlayer.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextSubtle");
        Grid.SetColumn(chipPlayer, 1);
        chipLegend.Children.Add(chipPlayer);
        // the damage and, directly under it, the DPS: both labels stand in the one right column of the chips
        TextBlock chipTotal = Bound(_h.MeterRows.MeterHeader.Total, 9, "Brush.TextSubtle", align: HorizontalAlignment.Right);
        TextBlock chipRate = Bound(_h.MeterRows.MeterHeader.Rate, 9, "Brush.TextSubtle", align: HorizontalAlignment.Right);
        var chipNumbers = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        chipNumbers.Children.Add(chipTotal);
        chipNumbers.Children.Add(chipRate);
        Grid.SetColumn(chipNumbers, 2);
        chipLegend.Children.Add(chipNumbers);
        var chips = new StackPanel();
        Grid.SetIsSharedSizeScope(chips, true); // the legend and the chips share their column widths
        // the chips over the game show their rows only; the header and the legend are for placing the overlay in the designer
        var chipHeader = new StackPanel { Visibility = OverlayDesigner.Active ? Visibility.Visible : Visibility.Collapsed };
        chipHeader.Children.Add(Head());
        chipHeader.Children.Add(chipLegend);
        chips.Children.Add(chipHeader);
        FrameworkElement chipInfo = ChipInfo(() => sampleRows is not null && _h._rows.Count == 0, out Action updateInfo);
        chips.Children.Add(chipInfo);
        chips.Children.Add(chipList);

        var body = new ContentControl();
        string? shown = null;
        void ApplyStyle()
        {
            var styleSettings = MeterSettings.Load();
            string style = forOverlay ? styleSettings.OverlayStyle : styleSettings.WidgetStyleNow;
            if (style == shown)
            {
                return;
            }

            shown = style;
            chipInfo.Visibility = style == "Chips" ? Visibility.Visible : Visibility.Collapsed; // the look "Own" is built by the player alone
            bool ownStyle = string.Equals(style, "Own", StringComparison.OrdinalIgnoreCase);
            chipList.ItemTemplate = ownStyle ? OwnRowView.RowTemplate : _h.MeterRows._chipTemplate ?? MeterRowTemplates.Chip;
            body.Content = style == "Chips" && !forOverlay ? cardList : style == "Chips" || ownStyle ? chips : compact;
        }

        ApplyStyle();
        // paused: nothing is counted and the list stands still, which looks like a frozen program - so it says so, large, in the middle of the numbers in every look
        FrameworkElement pauseBand = PauseBand(body, out Action updatePause);
        var middle = new Grid();
        if (forOverlay)
        {
            middle.Children.Add(body);
        }
        else
        {
            var page = new StackPanel();
            page.Children.Add(lastHead);
            page.Children.Add(body);
            middle.Children.Add(new QuietScroll(page));
        }

        middle.Children.Add(pauseBand);
        var styleTimer = new SharedTimer { Interval = TimeSpan.FromSeconds(1) };
        styleTimer.Tick += (_, _) =>
        {
            ApplyStyle();
            ApplyScope();
            SyncSort();
            updateInfo();
            if (_h._paused)
            {
                updatePause(); // the colour or the opacity of the overlay was changed
            }
        };

        // the mode and the look are chosen here, in the overlay designer, directly on the widget - not while the game is played
        var choice = new StackPanel();
        choice.Children.Add(OpacityPanel.ModeRow(LocalizationManager.Instance, () => (int)_h._mode, m => _h.SetMode((AppCore.MeterMode)m)));
        choice.Children.Add(OpacityPanel.StyleRow(LocalizationManager.Instance, !forOverlay));
        choice.Children.Add(OpacityPanel.ScopeRow(LocalizationManager.Instance, !forOverlay));
        var modeHost = new Border { Child = choice, Margin = new Thickness(4, 10, 4, 4), Visibility = OverlayDesigner.Active ? Visibility.Visible : Visibility.Collapsed };
        Action showMode = () =>
        {
            modeHost.Visibility = OverlayDesigner.Active ? Visibility.Visible : Visibility.Collapsed;
            chipHeader.Visibility = modeHost.Visibility;
        };
        Action follow = () =>
        {
            ApplyStyle();
            ChooseRows();
        };
        Panel stack = forOverlay ? new StackPanel() : new DockPanel();
        stack.Loaded += (_, _) =>
        {
            _h.PausedChanged += updatePause;
            updatePause();
            OverlayDesigner.ActiveChanged += showMode;
            WidgetKind.MeterModeChanged += follow;
            WidgetKind.MeterScopeChanged += ApplyScope;
            _h._rows.CollectionChanged += rowsChanged;
            _h._lastInstance.Changed += ChooseRows;
            ChooseRows();
            showMode();
            ApplyStyle();
            updateInfo();
            styleTimer.Start();
        };
        stack.Unloaded += (_, _) =>
        {
            _h.PausedChanged -= updatePause;
            OverlayDesigner.ActiveChanged -= showMode;
            WidgetKind.MeterModeChanged -= follow;
            WidgetKind.MeterScopeChanged -= ApplyScope;
            _h._rows.CollectionChanged -= rowsChanged;
            _h._lastInstance.Changed -= ChooseRows;
            styleTimer.Stop();
        };
        // the part of a row that is not the damage bar is see-through: the widget's own background (the design editor's colour) shows, not the dark overlay colour that suits the game
        stack.Resources["Brush.OverlayBg"] = Brushes.Transparent;
        // and the white of the overlay text is lost on a light theme's card: the rows write in the theme's own text colour
        stack.Resources["Brush.OverlayText"] = ThemeManager.Resolve("Brush.Text", Colors.White);

        if (forOverlay)
        {
            stack.Children.Add(middle);
            stack.Children.Add(sampleNote);
            stack.Children.Add(modeHost); // below the list, so the data always begins at the same place, with the designer on or off
            return stack;
        }

        // in the main window the list has a fixed place: more players than fit are reached with the scroll bar
        DockPanel.SetDock(modeHost, Dock.Bottom);
        DockPanel.SetDock(sampleNote, Dock.Bottom);
        stack.Children.Add(modeHost);
        stack.Children.Add(sampleNote);
        stack.Children.Add(middle);
        return stack;
    }

    /// <summary>The band above the last boss fight while nothing is fought: what it is and when, then the boss, how it ended and how long it took. The same band as the one of the running fight.</summary>
    private static UIElement LastFightHead(BossSnapshot boss, string place)
    {
        var loc = LocalizationManager.Instance;
        static TextBlock Part(string text, double size, FontWeight weight, string brush = "Brush.Text")
        {
            var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            block.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return block;
        }

        static DockPanel Line(TextBlock left, TextBlock right)
        {
            right.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(right, Dock.Right);
            var line = new DockPanel();
            line.Children.Add(right);
            line.Children.Add(left);
            return line;
        }

        int seconds = (int)Math.Round(boss.Seconds);
        string state = loc[boss.Killed ? "Hub.Live.Killed" : boss.Wiped ? "Hub.Live.Wipe" : "Hub.Live.NotKilled"];
        var content = new StackPanel { Margin = new Thickness(11, 4, 8, 5) };
        content.Children.Add(Line(Part(loc["Hub.Dash.Last"] + (place.Length > 0 ? " · " + place : ""), 11, FontWeights.SemiBold), Part(TimeText.DayAndTime(boss.End), 11, FontWeights.Normal, "Brush.TextMuted")));
        DockPanel second = Line(Part(boss.Name, 13, FontWeights.Bold), Part($"{state} · {seconds / 60}:{seconds % 60:00}", 12, FontWeights.Normal, boss.Killed ? "Brush.Heal" : "Brush.Danger"));
        second.Margin = new Thickness(0, 2, 0, 0);
        content.Children.Add(second);
        return AccentBand(content);
    }

    /// <summary>A see-through layer and a stripe in the theme's accent colour behind the lines above a list.</summary>
    private static Grid AccentBand(UIElement content)
    {
        var tint = new Border { CornerRadius = new CornerRadius(4), Opacity = 0.2 };
        tint.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");
        var stripe = new Border { Width = 3, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(4, 0, 0, 4) };
        stripe.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");
        var band = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        band.Children.Add(tint);
        band.Children.Add(stripe);
        band.Children.Add(content);
        return band;
    }

    /// <summary>With no target chosen: the boss that was hit last, as long as the list still holds that fight (a map change empties the list, and the boss goes with it).</summary>
    private int? LastBossHit()
    {
        if (_h._historyMode || _h._aggregator.Events.Count == 0)
        {
            return null;
        }

        DateTime since = _h._aggregator.Events[0].Timestamp;
        var fought = _h.TargetPicker._bossActivity.Where(b => b.Value.Last >= since).ToList();
        return fought.Count > 0 ? fought.MaxBy(b => b.Value.Last).Key : null;
    }

    /// <summary>What stands above the chips over the game: "instance – boss" and under it the Odyle energy as "125 (+1.800) (+900)" (now, charged, in items), each part with its own switch in the settings. A part that is
    /// not known (no boss chosen, no instance, the energy not read yet) takes no room. With the sample rows it shows a sample.</summary>
    private FrameworkElement ChipInfo(Func<bool> sample, out Action update)
    {
        var names = new TextBlock { FontSize = 13, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
        names.SetResourceReference(TextBlock.ForegroundProperty, "Brush.OverlayText");
        var icon = new Image { Width = 18, Height = 18, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center, Source = OverlayPictures.Load(AssetStore.Path("aion2", "items", "icons", "Icon_Item_Odenergy_A_001.png")) };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        var energy = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        var energyLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        energyLine.Children.Add(icon);
        energyLine.Children.Add(energy);
        var info = new StackPanel { Margin = new Thickness(8, 1, 8, 4) };
        info.Children.Add(names);
        info.Children.Add(energyLine);
        (int Count, int Bonus, int? Items)? drawn = null;
        update = () =>
        {
            var s = MeterSettings.Load();
            string language = LocalizationManager.Instance.Language;
            string instance = "", boss = "";
            (int Count, int Bonus, int? Items)? now;
            if (sample())
            {
                var known = Aion2.Protocol.Aion2Zones.InstanceChoices(language).FirstOrDefault(i => i.Key == "Draupnir");
                (instance, boss, now) = (known.Text ?? "", known.Boss ?? "", (125, 1800, 900));
            }
            else
            {
                // a stored fight is not from where the character stands now
                int zone = _h._lastZoneSeen;
                instance = !_h._historyMode && Aion2.Protocol.Aion2Zones.IsInstance(zone) ? Aion2.Protocol.Aion2Zones.NameOf(zone, language) ?? "" : "";
                boss = (_h._selectedTargetId ?? LastBossHit()) is int target
                    ? (_h.Uploads.BossNpcIdOf(target) is int npc ? Aion2.Protocol.Aion2Npcs.NameOf(npc, language) : null) ?? ShownNames.Of(_h.MeterRows.ResolveDisplayName(target)) : "";
                now = s.ChipsShowOdyle ? HubDashboard.OdyleNow() : null;
            }

            names.Text = string.Join(" – ", new[] { s.ChipsShowInstance ? instance : "", s.ChipsShowBoss ? boss : "" }.Where(t => t.Length > 0));
            names.Visibility = names.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            now = s.ChipsShowOdyle ? now : null;
            if (now is { } value && drawn != now)
            {
                energy.Content = HubDashboard.OdyleSummary(value.Count, value.Bonus, value.Items, 13);
            }

            drawn = now;
            energyLine.Visibility = now is null ? Visibility.Collapsed : Visibility.Visible;
            info.Margin = names.Text.Length > 0 || now is not null ? new Thickness(8, 1, 8, 4) : new Thickness(0);
        };
        update();
        return info;
    }

    /// <summary>"PAUSE" and the hotkey that goes on, in the middle of the damage list on a layer of the list's own background, its opacity counted twice: set to 60 %, the layer has 60 % of the 60 %, 36 % (the list is dimmed behind it); collapsed while the meter counts.
    /// Clicks go through to the rows. The letters keep their size and only get smaller where the list is too narrow for them.</summary>
    private FrameworkElement PauseBand(UIElement list, out Action update)
    {
        // the texts in the colour of the list's own texts, with a rim in the colour behind the list: no colour of their own, readable on every row
        Color behind = ThemeManager.Resolve(HubDashboard.MeterForOverlay ? "Brush.OverlayBg" : "Brush.Panel", Colors.Black) is SolidColorBrush found ? Color.FromRgb(found.Color.R, found.Color.G, found.Color.B) : Colors.Black;
        TextBlock Line(double size, FontWeight weight) => new()
        {
            FontSize = size, FontWeight = weight, HorizontalAlignment = HorizontalAlignment.Center, Foreground = ThemeManager.Resolve("Brush.Text", Colors.White),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = behind, BlurRadius = 6, ShadowDepth = 0, Opacity = 1 },
        };

        TextBlock word = Line(46, FontWeights.Black), hotkey = Line(22, FontWeights.Bold);
        word.Text = LocalizationManager.Instance["Main.Paused"];
        var texts = new StackPanel { Margin = new Thickness(18, 4, 18, 10) };
        texts.Children.Add(word);
        texts.Children.Add(hotkey);
        var layer = new Border { CornerRadius = new CornerRadius(8), Child = texts };
        var band = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = layer, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        update = () =>
        {
            string keys = HotkeyBinding.Parse(MeterSettings.Load().HotkeyPause).ToString().ToUpperInvariant();
            hotkey.Text = LocalizationManager.Instance.Language == "de" ? keys.Replace("CTRL", "STRG", StringComparison.Ordinal) : keys;
            // the background as it is set: the first coloured one around the list; none (0 %) means no layer either
            Color ground = Colors.Transparent;
            for (DependencyObject? at = VisualTreeHelper.GetParent(list); at is not null; at = VisualTreeHelper.GetParent(at))
            {
                if (at is Border { Background: SolidColorBrush { Color.A: > 0 } set })
                {
                    ground = set.Color;
                    break;
                }
            }

            var shade = Color.FromArgb((byte)Math.Round(ground.A * ground.A / 255.0), ground.R, ground.G, ground.B);
            if ((layer.Background as SolidColorBrush)?.Color != shade)
            {
                layer.Background = new SolidColorBrush(shade);
            }

            hotkey.Visibility = keys.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            band.Visibility = _h._paused ? Visibility.Visible : Visibility.Collapsed;
            list.Opacity = _h._paused ? 0.3 : 1;
        };
        update();
        Action now = update;
        band.SizeChanged += (_, _) => now(); // in its place in the overlay the background is known
        return band;
    }

    internal void OpenTool(string id)
    {
        if (PrivacyConsent.Restricted && !PrivacyConsent.RestrictedTools.Contains(id))
        {
            return;
        }

        if (_toolsWindow is null)
        {
            var loc = LocalizationManager.Instance;
            var groups = ToolsWindow.Groups();
            if (PrivacyConsent.Restricted)
            {
                groups = groups.Select(g => g.Where(t => PrivacyConsent.RestrictedTools.Contains(t.Id)).ToArray()).Where(g => g.Length > 0).ToArray();
            }

            _toolsWindow = new ToolsWindow(groups, id => BuildToolPage(id), tool =>
            {
                if (tool == "analyzer")
                {
                    OpenFights(null);
                }
            }) { Owner = _h.OwnerWindow };
            _toolsWindow.Closed += (_, _) => _toolsWindow = null;
            _toolsWindow.Show();
            WindowPlacement.AskIfNeeded(_h.OwnerWindow);
        }

        _toolsWindow.Select(id);
        _toolsWindow.Activate();
    }

    internal void OpenSettingsPage(string module)
    {
        // from a page of the new interface the settings are its own tab, not a window
        if (_hubWindow is { IsLoaded: true } hub)
        {
            hub.GoTo("tools", module.Length == 0 ? "client.hotkeys" : "client.general");
            return;
        }

        if (_settingsWindow is null)
        {
            OpenSettings(null);
        }

        if (module.Length == 0)
        {
            _settingsWindow?.ShowHotkeysPage();
        }
        else
        {
            _settingsWindow?.ShowModule(module);
        }

        _settingsWindow?.Activate();
    }

    /// <summary>The page of one tool for the tools window; null when the tool is not available (headless, no capture yet). A page with an overlay switch also gets the pop-out button.</summary>
    /// <summary>A panel of the settings window (never shown) as a page of a tool; every change is written a moment later. Null when the panel is not there.</summary>
    internal UIElement? SettingsPanelTab(string panelName, Action<MeterSettings> applied, out Action cleanup)
    {
        cleanup = () => { };
        var window = new SettingsWindow(MeterSettings.Load());
        if (window.TakePanel(panelName) is not { } panel)
        {
            window.Close();
            return null;
        }

        var body = new StackPanel { MinWidth = 560 };
        body.Resources.MergedDictionaries.Add(window.Resources);
        body.Children.Add(panel);
        var save = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        void Save()
        {
            save.Stop();
            var s = MeterSettings.Load();
            window.ReadPanel(panelName, s);
            s.Save();
            applied(s);
        }

        save.Tick += (_, _) => Save();
        void Changed(object sender, RoutedEventArgs e)
        {
            // ValueChanged also comes from the bars and scroll bars of a page (the live rows of the DPS meter page change theirs with every hit): only a slider is a setting
            if (e.RoutedEvent == System.Windows.Controls.Primitives.RangeBase.ValueChangedEvent && e.OriginalSource is not Slider)
            {
                return;
            }

            save.Stop();
            save.Start();
        }

        foreach (var routed in new[] { System.Windows.Controls.Primitives.ButtonBase.ClickEvent, System.Windows.Controls.Primitives.ToggleButton.CheckedEvent,
            System.Windows.Controls.Primitives.ToggleButton.UncheckedEvent, System.Windows.Controls.Primitives.RangeBase.ValueChangedEvent,
            System.Windows.Controls.Primitives.Selector.SelectionChangedEvent })
        {
            panel.AddHandler(routed, new RoutedEventHandler(Changed));
        }

        cleanup = () =>
        {
            if (save.IsEnabled)
            {
                Save();
            }

            window.Close();
        };
        return body;
    }

    /// <summary>The sessions that were saved to files (by hand, or the automatic saving) join the list once, newest 40, so old sessions can be looked at again. Read on a worker thread, one after the other.</summary>
    internal async void LoadSavedSessions()
    {
        if (_savedSessionsLoaded)
        {
            return;
        }

        _savedSessionsLoaded = true;
        string own = MeterSettings.Load().SessionAutoSaveFolder;
        List<string> files = await Task.Run(() =>
        {
            try
            {
                return new[] { SessionFile.DefaultDirectory, SessionFile.DefaultAutoFolder, own }
                    .Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)).Distinct()
                    .SelectMany(d => Directory.EnumerateFiles(d, "*" + SessionFile.Extension, SearchOption.TopDirectoryOnly))
                    .OrderByDescending(File.GetLastWriteTime).Take(40).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new List<string>(); // no saved sessions
            }
        });
        foreach (string file in files)
        {
            try
            {
                SessionFile.LoadedSession loaded = await Task.Run(() => SessionFile.Load(file));
                bool there = loaded.Stay is { } stay && _h._sessions.Sessions.Any(s => s.ZoneId == stay.ZoneId && Math.Abs((s.Start - stay.Start).TotalSeconds) < 2);
                if (!there)
                {
                    _h._sessions.Import(loaded);
                }
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException or UnauthorizedAccessException)
            {
                // a file that cannot be read stays out
            }
        }
    }

    /// <summary>The content of a window that is never shown, as a page: the styles the window defined for its own controls go with it, the buttons keep the shared look (also when disabled).</summary>
    internal static ToolPage TakeWithStyles(Window window)
    {
        UIElement? body = ThemedChrome.TakeContent(window);
        if (body is FrameworkElement element)
        {
            element.Resources.MergedDictionaries.Add(window.Resources);
            if (ControlStyles.Of(typeof(Button)) is Style shared)
            {
                var buttons = new Style(typeof(Button), shared);
                buttons.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 4, 10, 4)));
                buttons.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(4, 0, 0, 0)));
                element.Resources[typeof(Button)] = buttons;
            }
        }

        return new ToolPage { Content = body ?? new Grid(), Cleanup = window.Close };
    }

    internal ToolPage? BuildToolPage(string module, bool inPopOut = false)
    {
        ToolPage? page = BuildToolPageContent(module);
        if (!inPopOut && page?.Content is ModulePage modulePage)
        {
            modulePage.PopOut = () => OpenPopOut(module);
        }

        return page;
    }

    internal void OpenPopOut(string module, bool restore = false)
    {
        string title = ToolsWindow.Groups().SelectMany(g => g).FirstOrDefault(t => t.Id == module)?.Title ?? module;
        PopOutWindow.Open(module, title, id => BuildToolPage(id, inPopOut: true), restore);
    }

    /// <summary>The tools that were popped out when the meter closed come back where they were (without taking the focus from the game); a place on a monitor that is gone asks what to do with the saved places.</summary>
    internal void RestorePopOuts()
    {
        foreach (string id in MeterSettings.Load().PopOuts.Where(p => p.Value.Open).Select(p => p.Key).ToList())
        {
            if (!PrivacyConsent.Restricted || PrivacyConsent.RestrictedTools.Contains(id))
            {
                OpenPopOut(id, restore: true);
            }
        }
    }

    internal ToolPage? BuildToolPageContent(string module)
    {
        var loc = LocalizationManager.Instance;
        Action<MeterSettings> applied = ApplySettingsEverywhere;
        Action hotkeys = () => OpenSettingsPage("");
        Action settingsPage = () => OpenSettingsPage(module);
        // a tool that is a window of its own is shown by its content: the window is never shown and closed when the page goes away
        ToolPage Hosted(Window window) => new() { Content = ThemedChrome.TakeContent(window) ?? new Grid(), Cleanup = window.Close };
        if (module == "hub.sessions")
        {
            var page = new FightsPage(_h._sessions, new FightServices(_h.SessionData.ExtrasForSession, _h.SessionData.DeathsForSession, picked =>
            {
                _pendingCompare = picked;
                _hubWindow?.GoTo("combat", "compare");
            }, _h.SessionData.BuildFightReplay, () => (_h._liveSource?.Entities as Aion2EntityDirectory)?.LocalCharacter?.Name, LoadSavedSessions,
                async (name, server) => AppCore.Headless || PrivacyConsent.Restricted ? null : (await Upload.RemoteCharacterClient.GetAsync(name, WhoCard.FingerprintOf(server))).Character));
            Action<FightsPage>? wanted = _pendingFight;
            (_pendingFight, _fightsPage) = (null, page);
            wanted?.Invoke(page);
            return new ToolPage
            {
                Content = page,
                Cleanup = () =>
                {
                    page.Stop();
                    if (ReferenceEquals(_fightsPage, page))
                    {
                        _fightsPage = null;
                    }
                },
            };
        }

        if (module == "hub.compare")
        {
            SessionInfo? first = _pendingCompare;
            _pendingCompare = null;
            var compare = new CompareWindow(_h._sessions, session => session.Extras ?? _h.SessionData.ExtrasForSession(session), _h._sessions.Import,
                first is { Data.Events.Count: > 0 } ? new[] { first } : null);
            return TakeWithStyles(compare);
        }

        if (module == "hub.live")
        {
            return LiveMeterPage.Build(_h._rows, () =>
            {
                ShowHub();
            }, () => (int)_h._mode, mode => _h.SetMode((AppCore.MeterMode)mode), () => (_h._source?.Entities as Aion2.Aion2EntityDirectory)?.LocalCharacter is not null, row => _h.Copying.ShowPlayerDetails(row), _h._lastInstance, _h.CopyBossOfLastInstance);
        }

        if (module.StartsWith("hub.cfg.", StringComparison.Ordinal))
        {
            string tool = module["hub.cfg.".Length..];
            var cleanups = new List<Action>();
            UIElement? Panel(string name)
            {
                UIElement? body = SettingsPanelTab(name, applied, out Action cleanup);
                cleanups.Add(cleanup);
                return body;
            }

            if (tool is "petmap.pets" or "petmap.gather")
            {
                return ToolSettingsPage.PanelTab(Panel(tool == "petmap.pets" ? "PanelPets" : "PanelGather"), () =>
                {
                    foreach (Action cleanup in cleanups)
                    {
                        cleanup();
                    }
                });
            }

            CraftConfigWindow? craft = null;
            UIElement? CraftBody()
            {
                craft = new CraftConfigWindow(() => _h._liveSource?.Entities as Aion2EntityDirectory);
                return craft.TakeEmbedded();
            }

            return ToolSettingsPage.Build(tool, applied, Panel, CraftBody, () =>
            {
                foreach (Action cleanup in cleanups)
                {
                    cleanup();
                }

                craft?.CloseEmbedded();
            });
        }

        if (module == "hub.client.NavHotkeys")
        {
            return new ToolPage { Content = ClientHotkeysPage.Build(applied) };
        }

        if (module == "hub.settings" || module.StartsWith("hub.client.", StringComparison.Ordinal))
        {
            // the settings inside the new interface: the content of the settings window (never shown); Save applies, as in the window
            var settings = MeterSettings.Load();
            string openedTheme = settings.Theme;
            var window = new SettingsWindow(settings, null);
            window.Saved += () =>
            {
                var onDisk = MeterSettings.Load();
                if (settings.Theme == openedTheme)
                {
                    settings.Theme = onDisk.Theme;
                }

                settings.Save();
                ApplySettingsEverywhere(settings);
                OnLanguageChangedForHub(afterSave: true);
            };
            window.ResetRequested += () =>
            {
                MeterSettings.ResetToDefaults();
                ApplySettingsEverywhere(MeterSettings.Load());
                ReopenSettings(DateTime.UtcNow.AddSeconds(30));
            };
            window.UndoRequested += () =>
            {
                if (MeterSettings.UndoReset())
                {
                    ApplySettingsEverywhere(MeterSettings.Load());
                }

                ReopenSettings(null);
            };
            window.OpenToolRequested += OpenTool;
            window.CopyStreamLinkRequested += _h.Stream.CopyStreamLink;
            window.NewStreamKeyRequested += () =>
            {
                var current = MeterSettings.Load();
                current.StreamOverlayKey = Streaming.StreamOverlayServer.NewKey();
                current.Save();
                _streamSettingsAt = DateTime.MinValue;
                _h.Stream.StreamTick();
                _h.Stream.CopyStreamLink();
            };
            return new ToolPage { Content = (module == "hub.settings" ? window.TakeEmbedded() : window.TakeEmbeddedPage(module["hub.client.".Length..])) ?? new Grid(), Cleanup = window.Close };
        }

        if (module.StartsWith("hub.char.", StringComparison.Ordinal))
        {
            if (_h._source?.Entities is not Aion2.Aion2EntityDirectory characterDirectory)
            {
                return null;
            }

            var characterPage = new CharacterPage(characterDirectory, (name, slot) =>
            {
                _gearAsked = (name, slot);
                _hubWindow?.GoTo("character", "gearcalc");
            });
            characterPage.ShowTab(module["hub.char.".Length..]);
            return new ToolPage { Content = characterPage, Cleanup = characterPage.Stop };
        }

        switch (module)
        {
            case "checklist":
                return Hosted(new ChecklistWindow());
            case "weekpoints":
            {
                var weekPage = new WeekPointsPage();
                return new ToolPage { Content = weekPage, Cleanup = weekPage.Stop };
            }

            case "attributes":
            {
                var attributesPage = new AttributesPage(() => _h._liveSource?.Entities as Aion2EntityDirectory);
                var attributesTool = new ToolPage { Content = attributesPage, Cleanup = attributesPage.Stop, CurrentTab = () => attributesPage.Tab };
                attributesPage.TabChanged += attributesTool.RaiseTabChanged;
                return attributesTool;
            }

            case "wallet":
            {
                var walletPage = new WalletPage(() => _h._liveSource?.Entities as Aion2EntityDirectory);
                return new ToolPage { Content = walletPage, Cleanup = walletPage.Stop };
            }

            case "bestfights":
            {
                var bestPage = new BestFightsPage(() => _h._liveSource?.Entities as Aion2EntityDirectory, OpenSavedFight);
                return new ToolPage { Content = bestPage, Cleanup = bestPage.Stop };
            }

            case "gearcalc":
            {
                var gearPage = new GearCalcPage(() => _h._liveSource?.Entities as Aion2EntityDirectory);
                gearPage.Choose(_gearAsked.Name, _gearAsked.Slot);
                _gearAsked = default;
                return new ToolPage { Content = gearPage, Cleanup = gearPage.Stop };
            }

            case "statcalc":
            {
                var calcPage = new StatCalcPage(() => _h._liveSource?.Entities as Aion2EntityDirectory, () => _h._aggregator.Events);
                return new ToolPage { Content = calcPage, Cleanup = calcPage.Stop };
            }

            case "loot":
            {
                var lootPage = new LootPage(sampleWhenEmpty: true);
                var page = new ModulePage(loc["Main.MenuTools.Loot"], lootPage, s => s.ShowLootOverlay, (s, v) => s.ShowLootOverlay = v, settingsPage, applied);
                return new ToolPage { Content = page, Cleanup = () => { page.Stop(); lootPage.Stop(); } };
            }

            case "craft":
            {
                var craftPage = new CraftPage(() => _h._liveSource?.Entities as Aion2EntityDirectory);
                var craftModule = new ModulePage("", craftPage, s => s.ShowCraftOverlay, (s, v) => s.ShowCraftOverlay = v, null, applied, null, craftPage.ModeBar);
                return new ToolPage { Content = craftModule, Cleanup = () => { craftModule.Stop(); craftPage.Stop(); } };
            }

            case "assist":
                return Hosted(new AssistWindow(() => _h._liveSource?.Entities as Aion2EntityDirectory));
            case "cfg.assist": // the gear of the assist overlay: its own settings, without the preview
                return Hosted(new AssistWindow(() => _h._liveSource?.Entities as Aion2EntityDirectory, compact: true));
            case "dummy" when _h._dummy is not null:
            {
                var dummyWindow = new DummyTestWindow(_h._dummy, _h.Overlays.ToggleAllOverlays);
                var dummyTool = new ToolPage { Content = ThemedChrome.TakeContent(dummyWindow) ?? new Grid(), Cleanup = dummyWindow.Close, CurrentTab = () => dummyWindow.Tab };
                dummyWindow.TabChanged += dummyTool.RaiseTabChanged;
                return dummyTool;
            }

            case "theme":
            {
                var editor = new ThemeEditorWindow(MeterSettings.Load());
                editor.Saved += settings =>
                {
                    var current = MeterSettings.Load();
                    current.Theme = settings.Theme;
                    current.Save();
                    ApplySettingsEverywhere(current);
                };
                return TakeWithStyles(editor); // with the window's styles: the buttons, choices and switches of the editor wear the theme
            }

            case "network" when _h._network is not null:
            {
                var view = _h._network.CreateView();
                var networkBody = new StackPanel();
                networkBody.Children.Add(view.DetachBody()!);
                networkBody.Children.Add(new NetworkReportPanel());
                var page = new ModulePage(loc["Settings.Nav.Network"], networkBody, s => s.ShowNetworkOverlay, (s, v) => s.ShowNetworkOverlay = v, settingsPage, applied);
                return new ToolPage { Content = page, Cleanup = () => { page.Stop(); _h._network?.RemoveView(view); } };
            }

            case "boss" when _h._worldBoss is not null:
            {
                var view = _h._worldBoss.CreateView();
                var page = new ModulePage(loc["Settings.Nav.Boss"], view.DetachBody()!, s => s.ShowBossOverlay, (s, v) => s.ShowBossOverlay = v, settingsPage, applied);
                return new ToolPage { Content = page, Cleanup = () => { page.Stop(); _h._worldBoss?.RemoveView(view); } };
            }

            case "timetable":
            {
                var view = new TimetableWindow();
                UIElement body = view.DetachView();
                view.Refresh();
                var page = new ModulePage(loc["Settings.Nav.Timetable"], body, s => s.ShowTimetable, (s, v) => s.ShowTimetable = v, settingsPage, applied, view.Refresh);
                return new ToolPage { Content = page, Cleanup = () => { page.Stop(); view.Close(); } };
            }

            case "combat" when _h._combat is not null:
            {
                var views = _h._combat.CreateViews();
                var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
                stack.Children.Add(ModulePage.Hint(loc["Combat.Page.SampleHint"]));
                foreach (var (titleKey, view) in views)
                {
                    // the elements are drawn as they look; showing, hiding and placing them is the overlay designer's job
                    stack.Children.Add(ModulePage.Caption(loc[titleKey]));
                    stack.Children.Add(view.DetachBody()!);
                }

                var page = new ModulePage(loc["Settings.Nav.Combat"], stack, s => s.CombatOverlayAny, (s, v) => s.ShowBossHp = s.CombatShowBossCast = s.CombatShowTargetOfTarget = v, settingsPage, applied);
                return new ToolPage { Content = page, Cleanup = () => { page.Stop(); _h._combat?.RemoveViews(views.Select(v => v.View)); } };
            }

            case "petmap":
            {
                _h._petMapController ??= new PetMapController(() => _h._source?.Entities as Aion2EntityDirectory);
                var (map, list) = _h._petMapController.CreateViews();
                var stack = new StackPanel();
                stack.Children.Add(ModulePage.Caption(loc["Settings.PetMap.CardMap"]));
                stack.Children.Add(map.DetachBody()!);
                stack.Children.Add(ModulePage.Caption(loc["Settings.PetMap.CardList"]));
                stack.Children.Add(list.DetachBody()!);
                var page = new ModulePage(loc["Settings.Nav.PetMap"], stack, s => s.ShowPetMap, (s, v) => s.PetMapShowMap = s.PetMapShowList = v, null, applied);
                return new ToolPage
                {
                    Content = page,
                    Cleanup = () =>
                    {
                        page.Stop();
                        _h._petMapController?.RemoveViews(map, list);
                        if (MeterSettings.Load() is { ShowPetMap: false, ShowShopPets: false } && _h._petMapController is { HasViews: false, CubeMapOverride: false })
                        {
                            _h._petMapController.Dispose();
                            _h._petMapController = null;
                        }
                    },
                };
            }

            case "petmap.pets":
            case "petmap.gather":
            {
                // the settings of the map's pets / collectibles: the panel of the settings window (never shown) as a page here; every change is kept a moment later
                UIElement? panelBody = SettingsPanelTab(module == "petmap.pets" ? "PanelPets" : "PanelGather", applied, out Action panelCleanup);
                if (panelBody is null)
                {
                    return null;
                }

                var page = new ModulePage(module == "petmap.pets" ? loc["Settings.Nav.Pets"] : loc["Settings.Nav.Gather"], panelBody, s => s.ShowPetMap, (s, v) => s.ShowPetMap = v, null, applied);
                return new ToolPage { Content = page, Cleanup = () => { page.Stop(); panelCleanup(); } };
            }

            case "stream":
            {
                var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
                status.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
                var copy = new Button { Content = loc["Settings.Stream.Copy"], HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 2, 10, 2) };
                copy.Click += (_, _) => _h.Stream.CopyStreamLink();
                var stack = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                stack.Children.Add(status);
                stack.Children.Add(copy);
                void Show()
                {
                    status.Text = _h._streamServer is { Running: true } server
                        ? server.Url + "\n" + string.Format(loc["Stream.Clients"], server.ClientCount)
                        : loc["Stream.NotRunning"];
                    copy.IsEnabled = _h._streamServer is { Running: true };
                }

                Show();
                var page = new ModulePage(loc["Settings.Nav.Stream"], stack, s => s.StreamOverlayOn, (s, v) => s.StreamOverlayOn = v, settingsPage, applied, Show);
                return new ToolPage { Content = page, Cleanup = page.Stop };
            }
        }

        return null;
    }

    /// <summary>Opens the settings window; <paramref name="undoUntil"/> adds "Undo reset" to it (after a reset).</summary>
    internal void OpenSettings(DateTime? undoUntil)
    {
        var settings = MeterSettings.Load();
        string openedTheme = settings.Theme;
        _settingsWindow = new SettingsWindow(settings, undoUntil) { Owner = _h.OwnerWindow };
        _settingsWindow.Saved += () =>
        {
            // the theme editor may have chosen a theme since _h window opened
            var onDisk = MeterSettings.Load();
            if (settings.Theme == openedTheme)
            {
                settings.Theme = onDisk.Theme; // not changed in _h window: keep what the theme editor saved meanwhile
            }

            settings.Save();
            ApplySettingsEverywhere(settings);
        };
        _settingsWindow.ResetRequested += () =>
        {
            MeterSettings.ResetToDefaults();
            ApplySettingsEverywhere(MeterSettings.Load());
            ReopenSettings(DateTime.UtcNow.AddSeconds(30));
        };
        _settingsWindow.UndoRequested += () =>
        {
            if (MeterSettings.UndoReset())
            {
                ApplySettingsEverywhere(MeterSettings.Load());
            }
            ReopenSettings(null);
        };
        _settingsWindow.OpenToolRequested += OpenTool;
        _settingsWindow.CopyStreamLinkRequested += _h.Stream.CopyStreamLink;
        _settingsWindow.NewStreamKeyRequested += () =>
        {
            var current = MeterSettings.Load();
            current.StreamOverlayKey = Streaming.StreamOverlayServer.NewKey();
            current.Save();
            _streamSettingsAt = DateTime.MinValue; // the server restarts with the new key at the next look
            _h.Stream.StreamTick();
            _h.Stream.CopyStreamLink();
        };
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    internal void ReopenSettings(DateTime? undoUntil)
    {
        _settingsWindow?.Close();
        OpenSettings(undoUntil);
    }

    /// <summary>What has to follow when the settings change: the look, the hotkeys, the overlays and the capture.</summary>
    internal void ApplySettingsEverywhere(MeterSettings settings)
    {
        if (settings.Language.Length > 0)
        {
            LocalizationManager.Instance.Language = settings.Language;
        }
        else
        {
            LocalizationManager.Instance.UseSystemLanguage();
        }

        Aion2.Capture.DebugRecording.Enabled = settings.RecordsNetworkTraffic;
        Aion2.Capture.LoginCapture.Enabled = settings.SharesLogin;
        ThemeManager.Apply(Application.Current, settings); // repaints every open window
        OnLanguageChangedForHub(afterSave: true); // the shell of the new interface paints itself once: built again when the look changed
        foreach (PlayerRow row in _h._rows)
        {
            row.RefreshClassBrush(); // the own bar colour may have changed
        }
        ToolSwitch.Enforce(settings);
        _h.Overlays.ApplyHotkeys(settings); // possibly changed keys
        _h.Overlays.ApplyTimetable(settings);
        _h.Overlays.ApplyPetFarm(settings);
        _h.Overlays.ApplyHotkeyOverlay(settings);
        _h._widgetOverlays?.Tick();
        _h.SessionData.ExitHistoryMode(); // a viewed past fight must not survive a source change underneath it
        if (settings.CaptureAdapterId != _h._captureAdapterInUse)
        {
            _h.StartCapture(settings); // only a new network adapter needs a new capture: a restart forgets the map, the position and the pets of the running game
        }
        _h.RefreshCharacterSettings(settings); // possibly a new/changed character list or active one
        _h.RefreshRows();
    }

    /// <summary>The hotkey and the tray entry that hid the old meter window: they hide the interface (the hub window) or bring it back.</summary>
    internal void ToggleHubVisible()
    {
        if (_hubWindow is { IsVisible: true } hub)
        {
            hub.Hide();
        }
        else
        {
            _h.TrayUpdates.ShowFromTray();
        }
    }
}

/// <summary>Shows the instance line of the live meter widget only while it has a text.</summary>
internal sealed class InstanceVisibility : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}
