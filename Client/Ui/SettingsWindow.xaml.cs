using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Schedule;

namespace AionDPS.Ui;

public partial class SettingsWindow : Window
{
    private readonly MeterSettings _settings;

    public SettingsWindow(MeterSettings settings, DateTime? undoUntil = null)
    {
        InitializeComponent();
        _settings = settings;
        foreach (RadioButton nav in new[] { NavGeneral, NavMeter, NavInstall, NavHotkeys, NavUpdates })
        {
            nav.Checked += OnNavChecked;
        }

        InitNav(settings);
        OwnEditorHost.Content = new OwnLookEditor();
        OverlayStyleBox.SelectionChanged += (_, _) => UpdateLookCards();
        OwnLookOnBox.Click += OnOwnLookSwitched;
        AddContentOpacityFields(settings);
        HideDesignerControls();
        ApplyView();
        ShowUndo(undoUntil);

        // Same saved-size pattern as AppCore's own RestoreWindowGeometry/SaveWindowGeometry.
        // Position stays CenterOwner (see the XAML), not restored here.
        if (settings.SettingsWindowWidth is double width && settings.SettingsWindowHeight is double height)
        {
            Width = width;
            Height = height;
        }

        // Same GDI decode as AppCore's own AppIconImage - see its remarks on why a plain
        // pack://siteoforigin Source doesn't render this specific .ico at all.
        try
        {
            using var appIcon = new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory, "assets", "app", "aiondps.ico"));
            AppIconImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                appIcon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
        }

        CheckForUpdatesBox.IsChecked = settings.CheckForUpdates;
        BuildCloseAction(settings.HubCloseAction);
        AutoUploadProfileBox.IsChecked = settings.AutoUploadProfile;
        AutoUploadBossBox.IsChecked = settings.AutoUploadBoss;
        DebugRecordingBox.IsChecked = settings.DebugRecording;
        UploadOtherProfilesBox.IsChecked = settings.UploadOtherPlayersProfiles;
        ShowPrivacyStatus();
        // switching an upload on needs the privacy policy to be accepted: it is asked again when it was declined (set after the values above, so loading does not ask)
        foreach (CheckBox uploadSwitch in new[] { AutoUploadProfileBox, AutoUploadBossBox, UploadOtherProfilesBox })
        {
            uploadSwitch.Checked += OnUploadSwitchChecked;
        }
        // Only members of Akatsuki on Kaisinel see these switches; for anybody else they do nothing, also when they were on before.
        LoginShareCard.Visibility = LegionShare.IsMember(settings) ? Visibility.Visible : Visibility.Collapsed;
        ShareLoginBox.IsChecked = settings.ShareLoginWithLegion;
        ShareNetworkLogBox.IsChecked = settings.ShareNetworkLog;
        ShareLoginBox.Checked += OnUploadSwitchChecked;
        ShareNetworkLogBox.Checked += OnUploadSwitchChecked;
        SetHotkeyBox(HotkeyPauseBox, HotkeyBinding.Parse(settings.HotkeyPause).ToString());
        SetHotkeyBox(HotkeyCopyDamageBox, HotkeyBinding.Parse(settings.HotkeyCopyDamage).ToString());
        SetHotkeyBox(HotkeyClearBox, HotkeyBinding.Parse(settings.HotkeyClear).ToString());
        SetHotkeyBox(HotkeyUploadBossBox, HotkeyBinding.Parse(settings.HotkeyUploadBoss).ToString());
        ShowBossHpBox.IsChecked = settings.ShowBossHp;
        BossHpOpacity.Fraction = settings.BossHpOpacity;
        CombatCastOpacity.Fraction = settings.CombatCastOpacity;
        ShowTimetableBox.IsChecked = settings.ShowTimetable;
        ShowPetFarmBox.IsChecked = settings.ShowPetFarm;
        PetFarmLockedBox.IsChecked = !settings.PetFarmLocked;
        NetworkOpacity.Fraction = settings.OverlayOpacities.GetValueOrDefault(OverlayPlaces.Network, 0.6);
        LootOpacity.Fraction = settings.OverlayOpacities.GetValueOrDefault(OverlayPlaces.Loot, 0.6);
        BossOpacity.Fraction = settings.OverlayOpacities.GetValueOrDefault(OverlayPlaces.WorldBoss, 0.6);
        HotkeyOpacity.Fraction = settings.OverlayOpacities.GetValueOrDefault(OverlayPlaces.Hotkeys, 0.6);
        HotkeyOverlayLockedBox.IsChecked = !(settings.HotkeyOverlayLocked ?? settings.PetFarmLocked);
        PetListLockedBox.IsChecked = !(settings.PetListLocked ?? settings.PetFarmLocked);
        PetMapShowMapBox.IsChecked = settings.PetMapShowMap;
        PetMapShowListBox.IsChecked = settings.PetMapShowList;
        PetListOpacity.Fraction = settings.OverlayOpacities.GetValueOrDefault(OverlayPlaces.PetList, 0.6);
        PetInfoOpacity.Fraction = settings.OverlayOpacities.GetValueOrDefault(OverlayPlaces.PetInfo, settings.OverlayOpacity);
        PetInfoLockedBox.IsChecked = !settings.PetInfoLocked;
        TimetableLockedBox.IsChecked = !settings.TimetableLocked;
        InitPetMap(settings);
        InitBossPage(settings);
        SetHotkeyBox(HotkeyAllOverlaysBox, HotkeyBinding.Parse(settings.HotkeyAllOverlays).ToString());
        SetHotkeyBox(HotkeyDesignerBox, HotkeyBinding.Parse(settings.HotkeyDesigner).ToString());
        ShowLootOverlayBox.IsChecked = settings.ShowLootOverlay;
        LootOverlayLockedBox.IsChecked = !settings.LootOverlayLocked;
        LootWholeSessionBox.IsChecked = settings.LootOverlayWholeSession;
        LootHideCommonBox.IsChecked = settings.LootOverlayHideCommon;
        int[] lootLineChoices = { 3, 5, 8, 10, 15, 20, 30 };
        int lootLines = lootLineChoices.Contains(settings.LootOverlayLines) ? settings.LootOverlayLines : 8;
        foreach (int lines in lootLineChoices)
        {
            LootLinesBox.Items.Add(new ComboBoxItem { Content = lines.ToString(), Tag = lines, IsSelected = lines == lootLines });
        }

        InitCombatPage(settings);
        ShowNetworkOverlayBox.IsChecked = settings.ShowNetworkOverlay;
        NetworkOverlayLockedBox.IsChecked = !settings.NetworkOverlayLocked;
        foreach (var box in NetworkRowBoxes())
        {
            box.IsChecked = !settings.NetworkOverlayHidden.Contains((string)box.Tag);
        }
        ShowHotkeyOverlayBox.IsChecked = settings.ShowHotkeyOverlay;
        foreach (var box in HotkeyOverlayRowBoxes())
        {
            box.IsChecked = !settings.HotkeyOverlayHidden.Contains((string)box.Tag);
        }        PopulateThemes(settings.Theme);
        SelectComboItem(FontSizeBox, settings.FontSize);
        SelectComboItem(OverlayStyleBox, settings.OverlayStyle);
        OwnShareBarsBox.IsChecked = settings.OwnShareBars;
        OwnClickThroughBox.IsChecked = settings.OwnClickThrough;
        UpdateLookCards();
        // The nearest of the offered steps (a hand-edited file may hold any number).
        var nearest = OverlayOpacityBox.Items.OfType<ComboBoxItem>()
            .OrderBy(i => Math.Abs(double.Parse((string)i.Tag, System.Globalization.CultureInfo.InvariantCulture) - settings.OverlayOpacity)).First();
        OverlayOpacityBox.SelectedItem = nearest;
        OverlayGridSnapBox.IsChecked = settings.OverlayGridSnap;
        OverlayDockingBox.IsChecked = settings.OverlayDocking;
        SelectComboItem(OverlayGridSizeBox, settings.OverlayGridSize.ToString());
        double timetableOpacity = settings.TimetableOpacity ?? settings.OverlayOpacity;
        TimetableOpacityField.Fraction = timetableOpacity;
        TimetableLookaheadSlider.Value = Math.Clamp(settings.TimetableLookaheadMinutes, 0, 60);
        InitTimetableEvents(settings);
        ShowTimetableLookahead(); // the handler does not fire when the value equals the slider's default
        AlwaysOnTopBox.IsChecked = settings.AlwaysOnTopOnStartup;
        // Reflects the REAL registry state, not the last value this dialog wrote - see
        // OnStartWithWindowsChanged's own remarks.
        StartWithWindowsBox.IsChecked = StartupRegistration.IsEnabled();
        ShowShareBarsBox.IsChecked = settings.ShowShareBars;
        ShowDamageTakenBox.IsChecked = settings.ShowDamageTaken;
        ShowCombatPowerBox.IsChecked = settings.ShowCombatPower;
        ShowDummyStrangersBox.IsChecked = settings.ShowDummyStrangers;
        ChipsShowInstanceBox.IsChecked = settings.ChipsShowInstance;
        ChipsShowBossBox.IsChecked = settings.ChipsShowBoss;
        ChipsShowOdyleBox.IsChecked = settings.ChipsShowOdyle;
        AutoBossViewBox.IsChecked = settings.AutoBossView;
        AutoBossSecondsBox.Text = Math.Clamp(settings.AutoBossSeconds, 0, 600).ToString();
        CompactClickThroughBox.IsChecked = settings.CompactClickThrough;
        HideDuringMenusBox.IsChecked = settings.HideDuringMenus;
        OverlaysReactToAltBox.IsChecked = settings.OverlaysReactToAlt;
        IntroWindowBehindBox.IsChecked = settings.IntroWindowBehind;
        StreamOverlayOnBox.IsChecked = settings.StreamOverlayOn;
        StreamShowNamesBox.IsChecked = settings.StreamShowNames;
        StreamNetworkBox.IsChecked = settings.StreamOverlayNetwork;
        StreamPortBox.Text = settings.StreamOverlayPort.ToString();
        ShowMenuControlStatus(settings.MenuControlMode);
        var unlocked = MenuWatcher.UnlockedOverlays(settings);
        MenuPausedStatus.Visibility = settings.HideDuringMenus && unlocked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        MenuPausedStatus.Text = string.Format(LocalizationManager.Instance["Settings.Menu.Paused"], string.Join(", ", unlocked.Select(k => LocalizationManager.Instance[k])));
        PopulateCaptureAdapters(settings.CaptureAdapterId);

        // Built from LocalizationManager.SupportedLanguages rather than hardcoded in XAML. Each item's
        // Content is the language's OWN native name - a real language picker never translates its
        // own entries.
        foreach (var (code, nativeName) in LocalizationManager.SupportedLanguages)
        {
            LanguageBox.Items.Add(new ComboBoxItem { Content = nativeName, Tag = code });
        }

        SelectComboItem(LanguageBox, LocalizationManager.Instance.Language);
    }

    /// <summary>The built-in designs and every theme file saved from the editor.</summary>
    private void PopulateThemes(string selected)
    {
        foreach (string builtIn in ThemeManager.Offered)
        {
            ThemeBox.Items.Add(new ComboBoxItem { Content = LocalizationManager.Instance["Settings.Theme" + builtIn], Tag = builtIn });
        }

        foreach (string name in ThemeFile.List())
        {
            ThemeBox.Items.Add(new ComboBoxItem { Content = name, Tag = ThemeFile.SelectionFor(name) });
        }

        SelectComboItem(ThemeBox, selected);
        if (ThemeBox.SelectedItem is null)
        {
            SelectComboItem(ThemeBox, ThemeManager.DefaultTheme); // a theme file that is gone
        }
    }

    /// <summary>Automatic (the adapter Windows routes internet traffic through), all adapters, then
    /// every live adapter with the recommended one starred - a gaming VPN shows up as its own entry.</summary>
    private void PopulateCaptureAdapters(string? saved)
    {
        var adapters = AionDPS.Aion2.Capture.CaptureAdapters.List();
        LocalizationManager loc = LocalizationManager.Instance;
        string auto = loc["Settings.CaptureAdapter.Auto"] + (AppCore.Headless ? " (Ethernet, 192.168.1.20)" // the pictures of the render modes show a made-up address, not the PC's own
            : AionDPS.Aion2.Capture.CaptureAdapters.Recommended(adapters) is { } rec ? $" ({rec.Name}, {rec.Ipv4})" : "");
        CaptureAdapterBox.Items.Add(new ComboBoxItem { Content = auto, Tag = "" });
        CaptureAdapterBox.Items.Add(new ComboBoxItem { Content = loc["Settings.CaptureAdapter.All"], Tag = AionDPS.Aion2.Capture.CaptureAdapters.AllAdapters });
        foreach (var adapter in adapters)
        {
            CaptureAdapterBox.Items.Add(new ComboBoxItem { Content = adapter.LabelWith(loc["Settings.CaptureAdapter.Virtual"]), Tag = adapter.Id, ToolTip = adapter.Description });
        }

        CaptureAdapterBox.SelectedItem = CaptureAdapterBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (i.Tag as string) == (saved ?? "")) ?? CaptureAdapterBox.Items[0];
    }

    /// <summary>Matches by Tag, not Content: Content is now a {local:Loc ...} binding (so it reads
    /// as "Dunkel"/"Ciemny"/... depending on the current GUI language), while Tag stays the fixed,
    /// language-independent value ("Dark") that MeterSettings actually stores -- see
    /// ThemeBox's/FontSizeBox's XAML.</summary>
    private void OnDigitsOnly(object sender, System.Windows.Input.TextCompositionEventArgs e) =>
        e.Handled = !e.Text.All(char.IsDigit);

    private static void SelectComboItem(ComboBox box, string tag)
    {
        foreach (var item in box.Items)
        {
            if (item is ComboBoxItem cbi && string.Equals(cbi.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedItem = cbi;
                return;
            }
        }

        box.SelectedIndex = 0;
    }

    /// <summary>Live preview, not just a save-time value: picking a language repaints every open
    /// window's {local:Loc ...} bindings immediately (see LocalizationManager.Language's remarks),
    /// so the effect of the choice is visible before Save/Cancel is even clicked -- unlike
    /// Theme/FontSize just below, which only apply once Save is pressed. Persisted to
    /// MeterSettings only in OnSaveClicked; clicking Cancel after changing the language leaves
    /// LocalizationManager changed for the rest of this run (nothing reverts it), but does not
    /// write a new default for the next launch.</summary>
    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageBox.SelectedItem is ComboBoxItem { Tag: string code })
        {
            LocalizationManager.Instance.Language = code;
            RefreshPetRareForLanguage();
        }
    }

    /// <summary>Not deferred to Save, unlike every checkbox around it -- writes the HKCU Run-key
    /// entry right away (StartupRegistration.cs), so the effect matches what the checkbox shows
    /// even if the user then clicks Cancel. Checked/Unchecked fires AFTER IsChecked has already
    /// flipped, so this reads the new state directly.</summary>
    private void OnStartWithWindowsChanged(object sender, RoutedEventArgs e)
    {
        bool enable = StartWithWindowsBox.IsChecked == true;
        try
        {
            StartupRegistration.SetEnabled(enable);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            StartWithWindowsBox.IsChecked = !enable;
            ThemedMessageBox.Show(this, $"{LocalizationManager.Instance["Settings.StartWithWindows.Failed"]}\n\n{ex.Message}",
                LocalizationManager.Instance["Settings.StartWithWindows"], MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // Clicking into a hotkey field puts it into capture mode: a small popup under the field asks for
    // the combination, and the next one pressed becomes the hotkey and is shown in the field. Esc
    // cancels, as does leaving the field. The field's Tag holds the stored text ("Ctrl+Alt+P").
    private TextBox? _capturingBox;
    private System.Windows.Controls.Primitives.Popup? _hotkeyPopup;
    private TextBlock? _hotkeyPopupText;

    private TextBox HotkeyBoxOf(object sender) => (TextBox)FindName((string)((FrameworkElement)sender).Tag);

    private static void SetHotkeyBox(TextBox box, string value)
    {
        box.Tag = value;
        box.Text = value;
    }

    private void ShowHotkeyPopup(TextBox box, string message)
    {
        if (_hotkeyPopup is null)
        {
            _hotkeyPopupText = new TextBlock { Margin = new Thickness(10, 5, 10, 5) };
            _hotkeyPopupText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            var border = new Border { BorderThickness = new Thickness(1), Child = _hotkeyPopupText };
            border.SetResourceReference(Border.BackgroundProperty, "Brush.TitleBar");
            border.SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");
            _hotkeyPopup = new System.Windows.Controls.Primitives.Popup
            {
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
                StaysOpen = true,
                AllowsTransparency = true,
                Focusable = false,
                IsHitTestVisible = false,
                Child = border,
            };
        }

        _hotkeyPopupText!.Text = message;
        _hotkeyPopup.PlacementTarget = box;
        _hotkeyPopup.IsOpen = true;
    }

    private void StopCapture(bool restore)
    {
        if (_hotkeyPopup is not null)
        {
            _hotkeyPopup.IsOpen = false;
        }

        if (_capturingBox is { } box && restore)
        {
            box.Text = (string?)box.Tag ?? "";
        }

        _capturingBox = null;
    }

    private void ShowPrivacyStatus()
    {
        MeterSettings now = MeterSettings.Load();
        string key = PrivacyConsent.IsAccepted(now) ? "Settings.Privacy.Accepted" : now.PrivacyDecision == PrivacyConsent.Declined ? "Settings.Privacy.Declined" : "Settings.Privacy.Open";
        PrivacyStatusText.Text = LocalizationManager.Instance[key];
    }

    /// <summary>Shows the policy again to read; the answer replaces the earlier one. A "declined" switches the uploads off, so the boxes follow.</summary>
    private void OnShowPrivacyClicked(object sender, RoutedEventArgs e)
    {
        PrivacyConsent.Ask(this);
        MeterSettings now = MeterSettings.Load();
        _settings.PrivacyDecision = now.PrivacyDecision;
        _settings.PrivacyVersion = now.PrivacyVersion;
        if (now.PrivacyDecision == PrivacyConsent.Declined)
        {
            AutoUploadProfileBox.IsChecked = false;
            AutoUploadBossBox.IsChecked = false;
            UploadOtherProfilesBox.IsChecked = false;
            ShareLoginBox.IsChecked = false;
        }

        ShowPrivacyStatus();
    }

    private void OnUploadSwitchChecked(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox box && !PrivacyConsent.EnsureForUploadSwitch(this))
        {
            box.IsChecked = false;
        }

        // the answer was written to the file by the question: this window's own copy of the settings must not write the old one back when it is saved
        MeterSettings now = MeterSettings.Load();
        _settings.PrivacyDecision = now.PrivacyDecision;
        _settings.PrivacyVersion = now.PrivacyVersion;
    }

    private void OnHotkeyBoxGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        StopCapture(restore: true);
        _capturingBox = (TextBox)sender;
        ShowHotkeyPopup(_capturingBox, LocalizationManager.Instance["Settings.Hotkey.Press"]);
    }

    private void OnHotkeyBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (ReferenceEquals(_capturingBox, sender))
        {
            StopCapture(restore: true);
        }
    }

    /// <summary>Shows the lookahead slider's value with the language's minute unit.</summary>
    private Dictionary<string, TimetableEventSetting> _timetableEvents = new();

    private void OnTimetableSoundMinutesChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => ShowTimetableSoundMinutes();

    private readonly List<(ComboBox Sound, Slider Volume, Button Test, Func<bool> HasSound)> _soundControls = new();

    /// <summary>The master switch is off: the minutes, the sound choices, the volumes and the play buttons are greyed out (the choices stay).</summary>
    private void OnTimetableNotifyChanged(object? sender, RoutedEventArgs? e)
    {
        if (TimetableMinutesRow is null)
        {
            return;
        }

        bool on = TimetableNotifyBox.IsChecked == true;
        TimetableMinutesRow.IsEnabled = on;
        TimetableMinutesRow.Opacity = on ? 1.0 : 0.4;
        foreach (var (sound, volume, test, hasSound) in _soundControls)
        {
            foreach (UIElement control in new UIElement[] { sound, volume })
            {
                control.IsEnabled = on;
                control.Opacity = on ? 1.0 : 0.4;
            }

            test.IsEnabled = on && hasSound();
            test.Opacity = test.IsEnabled ? 1.0 : 0.4;
        }
    }

    private void ShowTimetableSoundMinutes()
    {
        if (TimetableSoundValue is not null)
        {
            TimetableSoundValue.Text = string.Format(LocalizationManager.Instance["Settings.Timetable.LookaheadValue"], (int)TimetableSoundSlider.Value);
        }
    }

    /// <summary>
    /// The list of the timetable's events (one row per kind of event, not per time): a switch for the overlay, the name, the reminder sound with its
    /// volume, and a button to try both. Events that can be joined at any time (the arenas) have no start, so no sound.
    /// </summary>
    private void InitTimetableEvents(MeterSettings settings)
    {
        TimetableSoundSlider.Value = Math.Clamp(settings.TimetableSoundMinutes, 0, 60);
        ShowTimetableSoundMinutes();
        TimetableNotifyBox.IsChecked = settings.TimetableNotify;
        _timetableEvents = settings.TimetableEvents.ToDictionary(kv => kv.Key, kv => new TimetableEventSetting { Show = kv.Value.Show, Sound = kv.Value.Sound, Volume = kv.Value.Volume, Speak = kv.Value.Speak });
        var loc = LocalizationManager.Instance;
        TimetableEventRows.Children.Clear();
        _soundControls.Clear();
        foreach (var scheduled in EventSchedule.Events.OrderBy(e => e.Always)) // events without a start (the arenas) go last
        {
            string id = scheduled.Id;
            if (!_timetableEvents.TryGetValue(id, out var state))
            {
                _timetableEvents[id] = state = new TimetableEventSetting();
            }

            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var show = new CheckBox { IsChecked = state.Show, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), ToolTip = loc["Settings.Timetable.ShowEvent"] };
            show.Checked += (_, _) => state.Show = true;
            show.Unchecked += (_, _) => state.Show = false;
            var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MinWidth = 110, Margin = new Thickness(0, 0, 8, 0) };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            name.Inlines.Add(new Run(scheduled.NameIn(loc.Language)));
            if (scheduled.Players is { Length: > 0 } players)
            {
                name.Inlines.Add(new LineBreak());
                var count = new Run(players) { FontSize = 11 };
                count.SetResourceReference(TextElement.ForegroundProperty, "Brush.TextMuted");
                name.Inlines.Add(count);
            }
            Grid.SetColumn(name, 1);

            var sound = new ComboBox { Margin = new Thickness(0, 0, 8, 0), Height = 26, VerticalContentAlignment = VerticalAlignment.Center };
            sound.Items.Add(new ComboBoxItem { Content = loc["Settings.Timetable.NoSound"], Tag = "" });
            foreach (string id2 in NotifySounds.All)
            {
                sound.Items.Add(new ComboBoxItem { Content = loc["Sound." + id2], Tag = id2 });
            }

            sound.SelectedItem = sound.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == state.Sound) ?? sound.Items[0];
            Grid.SetColumn(sound, 2);

            var volume = new Slider { Minimum = 0, Maximum = 100, Value = Math.Clamp(state.Volume, 0, 100), TickFrequency = 5, IsSnapToTickEnabled = true, SmallChange = 5, LargeChange = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = loc["Settings.Timetable.Volume"] };
            volume.SetResourceReference(FrameworkElement.StyleProperty, "ThemedSlider");
            Grid.SetColumn(volume, 3);

            var test = new Button { Content = "▶", Width = 28, Height = 26, Padding = new Thickness(0), ToolTip = loc["Settings.Timetable.Test"] };
            Grid.SetColumn(test, 4);

            // with "no sound" there is nothing to try: the play button is greyed out
            void ShowTestState()
            {
                test.IsEnabled = state.Sound.Length > 0 && TimetableNotifyBox.IsChecked == true;
                test.Opacity = test.IsEnabled ? 1.0 : 0.4;
            }

            sound.SelectionChanged += (_, _) =>
            {
                state.Sound = (sound.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
                ShowTestState();
            };
            volume.ValueChanged += (_, _) => state.Volume = (int)volume.Value;
            test.Click += (_, _) => NotifySounds.Play(state.Sound, state.Volume);
            ShowTestState();

            row.Children.Add(show);
            row.Children.Add(name);
            if (scheduled.Always)
            {
                // no start time: nothing to remind of, so no sound, volume or play button, just the reason
                var why = new TextBlock { Text = loc["Settings.Timetable.AlwaysTip"], FontSize = 11, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                why.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
                Grid.SetColumn(why, 2);
                Grid.SetColumnSpan(why, 2); // the width of the sound and volume columns, the text wraps inside it
                row.Children.Add(why);
            }
            else
            {
                row.Children.Add(sound);
                row.Children.Add(volume);
                row.Children.Add(test);
                _soundControls.Add((sound, volume, test, () => state.Sound.Length > 0));
            }

            TimetableEventRows.Children.Add(row);
        }

        OnTimetableNotifyChanged(null, null);
    }

    private void OnTimetableLookaheadChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => ShowTimetableLookahead();

    private void ShowTimetableLookahead()
    {
        // The slider raises ValueChanged while the XAML is still being read, before the value label exists.
        if (TimetableLookaheadValue is null)
        {
            return;
        }

        TimetableLookaheadValue.Text = string.Format(LocalizationManager.Instance["Settings.Timetable.LookaheadValue"], (int)TimetableLookaheadSlider.Value);
    }

    /// <summary>The switches in front of the hotkey names: shown in the hotkey overlay or not (Tag = the hotkey's id).</summary>
    private IEnumerable<CheckBox> HotkeyOverlayRowBoxes() =>
        new[] { OvDesignerBox, OvAllOverlaysBox, OvPauseBox, OvCopyDamageBox, OvClearBox, OvUploadBossBox };

    /// <summary>The switches of the lines the network overlay shows (Tag = the line's id).</summary>
    private IEnumerable<CheckBox> NetworkRowBoxes() =>
        new[] { NetRowServerBox, NetRowPingBox, NetRowJitterBox, NetRowTrafficBox, NetRowLossBox, NetRowStallsBox, NetRowGatewayBox, NetRowInternetBox, NetRowConnectionBox, NetRowLoadBox };

    private void OnOpenDebugFolderClicked(object sender, RoutedEventArgs e)
    {
        string dir = Aion2.Capture.DebugRecording.FolderPath;
        Directory.CreateDirectory(dir);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dir) { UseShellExecute = true });
    }

    private void OnHotkeyClearClicked(object sender, RoutedEventArgs e)
    {
        StopCapture(restore: true);
        SetHotkeyBox(HotkeyBoxOf(sender), "");
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (_capturingBox is not { } box)
        {
            base.OnPreviewKeyDown(e);
            return;
        }

        e.Handled = true;
        Key key = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key };
        if (key == Key.Escape)
        {
            StopCapture(restore: true);
            Focus();
            return;
        }

        // A bare modifier is only half a combination: keep waiting for the key itself.
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.None or Key.DeadCharProcessed)
        {
            return;
        }

        ModifierKeys mods = Keyboard.Modifiers;
        var binding = new HotkeyBinding(mods.HasFlag(ModifierKeys.Control), mods.HasFlag(ModifierKeys.Alt),
            mods.HasFlag(ModifierKeys.Shift), mods.HasFlag(ModifierKeys.Windows), key);
        if (!(binding.Ctrl || binding.Alt || binding.Shift || binding.Win))
        {
            // A global hotkey without Ctrl, Alt, Shift or Win would swallow that key in every program.
            ShowHotkeyPopup(box, LocalizationManager.Instance["Settings.Hotkey.NeedsModifier"]);
            return;
        }

        SetHotkeyBox(box, binding.ToString());
        StopCapture(restore: false);
        Focus();
    }

    /// <summary>
    /// Hands one panel (Pets, Gathering) to the tools window, which shows it as a page of its own; this window is never shown then. The panel keeps working
    /// on this window's controls, <see cref="ReadPanel"/> reads them back.
    /// </summary>
    /// <summary>The whole settings page as the Settings tab of the new interface: the window's content without its own title bar and without the Cancel button (the window is never shown).</summary>
    public UIElement? TakeEmbeddedPage(string nav)
    {
        // one page of the program settings (the tabs along the top are the menu of the new interface now)
        _view = SettingsView.Program;
        _page = nav;
        if (FindName(nav) is RadioButton radio)
        {
            radio.IsChecked = true;
        }

        _singlePage = true;
        NavBar.Visibility = Visibility.Collapsed;
        ApplyView();
        return TakeEmbedded();
    }

    public UIElement? TakeEmbedded()
    {
        if (Content is not Border { Child: DockPanel dock } border)
        {
            return null;
        }

        // the title bar (first child, docked top) and Cancel (last child of the bottom row)
        if (dock.Children.Count > 0)
        {
            dock.Children[0].Visibility = Visibility.Collapsed;
        }

        foreach (UIElement child in dock.Children)
        {
            if (child is StackPanel { Orientation: Orientation.Horizontal } row && DockPanel.GetDock(child) == Dock.Bottom && row.Children.Count > 0)
            {
                // no Save and no Cancel in the new interface: every change is saved by itself (the undo of a reset stays)
                foreach (UIElement button in row.Children)
                {
                    if (button is Button { Name: not "UndoButton" })
                    {
                        button.Visibility = Visibility.Collapsed;
                    }
                }

                row.Margin = new Thickness(0, 6, 22, 8);
            }
        }

        border.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Brush.Text");
        // inside the new interface the tools' settings stand under Settings > Tools of its own menu: only the program's pages remain here
        if (SideNav.Parent is FrameworkElement navScroll)
        {
            DependencyObject? column = navScroll;
            while (column is not null && column is not Border { BorderThickness.Right: > 0 })
            {
                column = LogicalTreeHelper.GetParent(column);
            }

            if (column is FrameworkElement navColumn)
            {
                navColumn.Visibility = Visibility.Collapsed;
                if (navColumn.Parent is Grid navGrid && navGrid.ColumnDefinitions.Count > 0)
                {
                    navGrid.ColumnDefinitions[0].Width = new GridLength(0);
                }
            }
        }

        // check boxes took the plain Windows text colour (near black on the dark page): they wear the theme's
        var boxes = new Style(typeof(CheckBox), Resources[typeof(CheckBox)] as Style);
        boxes.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Brush.Text")));
        border.Resources[typeof(CheckBox)] = boxes;
        AutoSave(border);
        Content = null;
        return border;
    }

    /// <summary>Every change on the page is saved by itself a moment after the last one (the same as Save did): switches, choices, texts and sliders.</summary>
    private void AutoSave(UIElement root)
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            OnSaveClicked(this, new RoutedEventArgs());
        };
        bool armed = false;
        Dispatcher.BeginInvoke(() => armed = true, System.Windows.Threading.DispatcherPriority.ApplicationIdle); // what the page sets while it is built is not a change
        void Changed()
        {
            if (armed)
            {
                timer.Stop();
                timer.Start();
            }
        }

        root.AddHandler(System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, new RoutedEventHandler((_, _) => Changed()));
        root.AddHandler(System.Windows.Controls.Primitives.ToggleButton.UncheckedEvent, new RoutedEventHandler((_, _) => Changed()));
        root.AddHandler(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, _) => Changed()));
        root.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => Changed()));
        root.AddHandler(System.Windows.Controls.Primitives.RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>((_, e) =>
        {
            if (e.OriginalSource is Slider) // not the bars and scroll bars of a page, they move without anyone changing a setting
            {
                Changed();
            }
        }));
    }

    public UIElement? TakePanel(string name)
    {
        if (FindName(name) is StackPanel panel && panel.Parent is Panel parent)
        {
            parent.Children.Remove(panel);
            panel.Visibility = Visibility.Visible;
            return panel;
        }

        return null;
    }

    /// <summary>Writes only what the Pets or the Gathering panel holds into the settings (the rest of this window's copy may be older than the disk).</summary>
    public void ReadPanel(string name, MeterSettings s)
    {
        if (name == "PanelPets")
        {
            s.ShowPetFarm = ShowPetFarmBox.IsChecked ?? false;
            s.PetInfoLocked = !(PetInfoLockedBox.IsChecked ?? false);
            s.OverlayOpacities[OverlayPlaces.PetInfo] = PetInfoOpacity.Fraction;
            s.ShowPetArrows = ShowPetArrowsBox.IsChecked ?? true;
            ReadFarmMap(s);
            s.PetMapPets = _petPicked.OrderBy(i => i).ToList();
            s.PetRegionListWidth = PetRegionLeftColumn.Width.Value;
            s.PetRareMax = (int)PetRareMaxSlider.Value;
            s.PetRareInstanceMin = (int)PetRareInstanceSlider.Value;
        }
        else
        {
            s.ShowGatherArrows = ShowGatherArrowsBox.IsChecked ?? true;
            s.CubeSoundEnabled = CubeSoundBox.IsChecked ?? false;
            s.CubeSoundOnlyWithKeys = CubeSoundOnlyWithKeysBox.IsChecked ?? true;
            s.CubeSound = (CubeSoundCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "ping";
            s.CubeSoundVolume = (int)CubeVolumeSlider.Value;
            s.PvpAlertNear = PvpAlertNearBox.IsChecked ?? true;
            s.PvpAlertTargeted = PvpAlertTargetedBox.IsChecked ?? true;
            s.PvpAlertVolume = (int)PvpAlertVolumeSlider.Value;
            s.ShowMapOnCube = ShowMapOnCubeBox.IsChecked ?? false;
            s.PetMapGatherItems = _gatherPicked.OrderBy(k => k).ToList();
        }
    }

    /// <summary>The cards of the looks: the one of the look in use is on, the others are greyed out (the look "Own" takes the place of both, it has its own bars and click-through).</summary>
    private void UpdateLookCards()
    {
        bool own = (OverlayStyleBox.SelectedItem as ComboBoxItem)?.Tag as string == "Own";
        foreach (Border card in new[] { DisplayChipsCard, DisplayCompactCard })
        {
            card.IsEnabled = !own;
            card.Opacity = own ? 0.4 : 1;
        }

        // the card of the look "Own" is always there with its switch; its settings are folded away while the look is not in use
        OwnLookOnBox.IsChecked = own;
        OwnContent.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
        if (!own && OverlayStyleBox.SelectedItem is ComboBoxItem { Tag: string standard })
        {
            _lastStandardStyle = standard;
        }
    }

    private string _lastStandardStyle = "Chips";

    /// <summary>The switch of the look "Own": on takes the look, off goes back to the look that was in use before (Chips when there was none).</summary>
    private void OnOwnLookSwitched(object sender, RoutedEventArgs e)
    {
        SelectComboItem(OverlayStyleBox, OwnLookOnBox.IsChecked == true ? "Own" : _lastStandardStyle);
    }

    private void OnSaveClicked(object sender, RoutedEventArgs e)
    {
        CollectControls();
        _baseline = Snapshot();
    }

    /// <summary>What the controls say, written into the working copy (nothing is saved or applied yet).</summary>
    private void CollectControls()
    {
        // The overlays save where they were put straight to disk while this window is open; this working copy is older and
        // would write the old places back.
        MeterSettings onDisk = MeterSettings.Load();
        _settings.OwnModes = onDisk.OwnModes; // the modes of the look "Own" are saved by their own page, straight to the file
        _settings.OwnModeId = onDisk.OwnModeId;
        _settings.PetFarmLeft = onDisk.PetFarmLeft;
        _settings.PetFarmTop = onDisk.PetFarmTop;
        _settings.PetFarmScale = onDisk.PetFarmScale;
        _settings.PetFarmWidth = onDisk.PetFarmWidth;
        _settings.PetFarmHeight = onDisk.PetFarmHeight;
        _settings.PetMapWidth = onDisk.PetMapWidth;
        _settings.PetMapHeight = onDisk.PetMapHeight;
        _settings.PetListWidth = onDisk.PetListWidth;
        _settings.PetListHeight = onDisk.PetListHeight;
        _settings.PetMapLeft = onDisk.PetMapLeft;
        _settings.PetMapTop = onDisk.PetMapTop;
        _settings.PetMapScale = onDisk.PetMapScale;
        _settings.PetListLeft = onDisk.PetListLeft;
        _settings.PetListTop = onDisk.PetListTop;
        _settings.PetListScale = onDisk.PetListScale;
        _settings.ShowAssistOverlay = onDisk.ShowAssistOverlay;
        _settings.AssistOverlayLocked = onDisk.AssistOverlayLocked;
        _settings.AssistOverlayLeft = onDisk.AssistOverlayLeft;
        _settings.AssistOverlayTop = onDisk.AssistOverlayTop;
        _settings.AssistOverlayScale = onDisk.AssistOverlayScale;
        _settings.AssistOverlayWidth = onDisk.AssistOverlayWidth;
        _settings.AssistOverlayHeight = onDisk.AssistOverlayHeight;
        _settings.BossOverlayLeft = onDisk.BossOverlayLeft;
        _settings.BossOverlayTop = onDisk.BossOverlayTop;
        _settings.BossOverlayScale = onDisk.BossOverlayScale;
        _settings.BossOverlayWidth = onDisk.BossOverlayWidth;
        _settings.BossOverlayHeight = onDisk.BossOverlayHeight;
        _settings.ShowDummyOverlay = onDisk.ShowDummyOverlay;
        _settings.DummyOverlayLocked = onDisk.DummyOverlayLocked;
        _settings.DummyOverlayLeft = onDisk.DummyOverlayLeft;
        _settings.DummyOverlayTop = onDisk.DummyOverlayTop;
        _settings.DummyOverlayScale = onDisk.DummyOverlayScale;
        _settings.DummyOverlayWidth = onDisk.DummyOverlayWidth;
        _settings.DummyOverlayHeight = onDisk.DummyOverlayHeight;
        _settings.DummyTestSeconds = onDisk.DummyTestSeconds;
        _settings.ShowCraftOverlay = onDisk.ShowCraftOverlay;
        _settings.CraftOverlayLocked = onDisk.CraftOverlayLocked;
        _settings.CraftOverlayLeft = onDisk.CraftOverlayLeft;
        _settings.CraftOverlayTop = onDisk.CraftOverlayTop;
        _settings.CraftOverlayScale = onDisk.CraftOverlayScale;
        _settings.CraftOverlayWidth = onDisk.CraftOverlayWidth;
        _settings.CraftOverlayHeight = onDisk.CraftOverlayHeight;
        _settings.CraftOverlayLines = onDisk.CraftOverlayLines;
        _settings.CraftResolve = onDisk.CraftResolve;
        _settings.CraftCountInventory = onDisk.CraftCountInventory;
        _settings.CraftCountStorage = onDisk.CraftCountStorage;
        _settings.CraftCountAccountStorage = onDisk.CraftCountAccountStorage;
        _settings.OverlayOpacities[OverlayPlaces.Craft] = onDisk.OverlayOpacities.GetValueOrDefault(OverlayPlaces.Craft, 0.6);
        _settings.LootOverlayLeft = onDisk.LootOverlayLeft;
        _settings.LootOverlayTop = onDisk.LootOverlayTop;
        _settings.LootOverlayScale = onDisk.LootOverlayScale;
        _settings.LootOverlayWidth = onDisk.LootOverlayWidth;
        _settings.LootOverlayHeight = onDisk.LootOverlayHeight;
        _settings.NetworkOverlayLeft = onDisk.NetworkOverlayLeft;
        _settings.NetworkOverlayTop = onDisk.NetworkOverlayTop;
        _settings.NetworkOverlayScale = onDisk.NetworkOverlayScale;
        _settings.NetworkOverlayWidth = onDisk.NetworkOverlayWidth;
        _settings.NetworkOverlayHeight = onDisk.NetworkOverlayHeight;
        _settings.CombatOverlayLeft = onDisk.CombatOverlayLeft;
        _settings.CombatOverlayTop = onDisk.CombatOverlayTop;
        _settings.CombatOverlayScale = onDisk.CombatOverlayScale;
        _settings.CombatOverlayWidth = onDisk.CombatOverlayWidth;
        _settings.CombatOverlayHeight = onDisk.CombatOverlayHeight;
        _settings.CombatCastOverlayLeft = onDisk.CombatCastOverlayLeft;
        _settings.CombatCastOverlayTop = onDisk.CombatCastOverlayTop;
        _settings.CombatCastOverlayScale = onDisk.CombatCastOverlayScale;
        _settings.CombatCastOverlayWidth = onDisk.CombatCastOverlayWidth;
        _settings.CombatCastOverlayHeight = onDisk.CombatCastOverlayHeight;
        _settings.CombatHpOverlayLeft = onDisk.CombatHpOverlayLeft;
        _settings.CombatHpOverlayTop = onDisk.CombatHpOverlayTop;
        _settings.CombatHpOverlayScale = onDisk.CombatHpOverlayScale;
        _settings.CombatHpOverlayWidth = onDisk.CombatHpOverlayWidth;
        _settings.CombatHpOverlayHeight = onDisk.CombatHpOverlayHeight;
        _settings.ShowOwnBars = onDisk.ShowOwnBars;
        _settings.OwnBarsHp = onDisk.OwnBarsHp;
        _settings.OwnBarsMp = onDisk.OwnBarsMp;
        _settings.OwnBarsStamina = onDisk.OwnBarsStamina;
        _settings.OwnBarsOrder = onDisk.OwnBarsOrder;
        _settings.OwnBarsOverlayLeft = onDisk.OwnBarsOverlayLeft;
        _settings.OwnBarsOverlayTop = onDisk.OwnBarsOverlayTop;
        _settings.OwnBarsOverlayScale = onDisk.OwnBarsOverlayScale;
        _settings.OwnBarsOverlayWidth = onDisk.OwnBarsOverlayWidth;
        _settings.OwnBarsOverlayHeight = onDisk.OwnBarsOverlayHeight;
        _settings.OverlayOpacities[OverlayPlaces.OwnBars] = onDisk.OverlayOpacities.GetValueOrDefault(OverlayPlaces.OwnBars, 0.6);
        _settings.HotkeyOverlayLeft = onDisk.HotkeyOverlayLeft;
        _settings.HotkeyOverlayTop = onDisk.HotkeyOverlayTop;
        _settings.HotkeyOverlayScale = onDisk.HotkeyOverlayScale;
        _settings.HotkeyOverlayWidth = onDisk.HotkeyOverlayWidth;
        _settings.HotkeyOverlayHeight = onDisk.HotkeyOverlayHeight;
        _settings.CombatElements = onDisk.CombatElements;
        _settings.OverlayShifts = onDisk.OverlayShifts;
        _settings.OverlayDocks = onDisk.OverlayDocks;
        _settings.ToolWidths = onDisk.ToolWidths;
        _settings.ToolsNavCollapsed = onDisk.ToolsNavCollapsed;
        _settings.ToolsWindowLeft = onDisk.ToolsWindowLeft;
        _settings.ToolsWindowTop = onDisk.ToolsWindowTop;
        _settings.ToolsWindowHeight = onDisk.ToolsWindowHeight;
        _settings.HubWindowLeft = onDisk.HubWindowLeft;
        _settings.HubWindowTop = onDisk.HubWindowTop;
        _settings.HubWindowWidth = onDisk.HubWindowWidth;
        _settings.HubWindowHeight = onDisk.HubWindowHeight;
        _settings.HubWindowMaximized = onDisk.HubWindowMaximized;
        _settings.PopOuts = onDisk.PopOuts;
        _settings.TimetableLeft = onDisk.TimetableLeft;
        _settings.TimetableTop = onDisk.TimetableTop;
        _settings.TimetableScale = onDisk.TimetableScale;
        _settings.TimetableWidth = onDisk.TimetableWidth;

        _settings.CheckForUpdates = CheckForUpdatesBox.IsChecked ?? true;
        _settings.HubCloseAction = _closeAction;
        _settings.AutoUploadProfile = AutoUploadProfileBox.IsChecked ?? false;
        _settings.UploadOtherPlayersProfiles = UploadOtherProfilesBox.IsChecked ?? false;
        _settings.ShareLoginWithLegion = ShareLoginBox.IsChecked ?? false;
        _settings.ShareNetworkLog = ShareNetworkLogBox.IsChecked ?? false;
        _settings.LoginShareEligible = onDisk.LoginShareEligible;
        _settings.HotkeyNetworkLog = onDisk.HotkeyNetworkLog; // set on the hotkeys page of the new interface
        _settings.HotkeyPause = (string?)HotkeyPauseBox.Tag ?? "";
        _settings.HotkeyCopyDamage = (string?)HotkeyCopyDamageBox.Tag ?? "";
        _settings.HotkeyClear = (string?)HotkeyClearBox.Tag ?? "";
        _settings.HotkeyUploadBoss = (string?)HotkeyUploadBossBox.Tag ?? "";
        _settings.ShowBossHp = ShowBossHpBox.IsChecked ?? false;
        _settings.BossHpOpacity = BossHpOpacity.Fraction;
        _settings.CombatCastOpacity = CombatCastOpacity.Fraction;
        _settings.ShowTimetable = ShowTimetableBox.IsChecked ?? true;
        _settings.ShowPetFarm = ShowPetFarmBox.IsChecked ?? false;
        _settings.PetFarmLocked = !(PetFarmLockedBox.IsChecked ?? false);
        _settings.OverlayOpacities[OverlayPlaces.Network] = NetworkOpacity.Fraction;
        _settings.OverlayOpacities[OverlayPlaces.Loot] = LootOpacity.Fraction;
        _settings.OverlayOpacities[OverlayPlaces.WorldBoss] = BossOpacity.Fraction;
        _settings.OverlayOpacities[OverlayPlaces.Hotkeys] = HotkeyOpacity.Fraction;
        _settings.HotkeyOverlayLocked = !(HotkeyOverlayLockedBox.IsChecked ?? false);
        _settings.PetListLocked = !(PetListLockedBox.IsChecked ?? false);
        _settings.PetMapShowMap = PetMapShowMapBox.IsChecked ?? true;
        _settings.PetMapShowList = PetMapShowListBox.IsChecked ?? true;
        _settings.OverlayOpacities[OverlayPlaces.PetList] = PetListOpacity.Fraction;
        _settings.OverlayOpacities[OverlayPlaces.PetInfo] = PetInfoOpacity.Fraction;
        _settings.PetInfoLocked = !(PetInfoLockedBox.IsChecked ?? false);
        _settings.TimetableLocked = !(TimetableLockedBox.IsChecked ?? false);
        _settings.ShowPetMap = ShowPetMapBox.IsChecked ?? false;
        _settings.PetMapRadius = (int)PetMapRadiusSlider.Value;
        _settings.PetMapOpacity = PetMapOpacity.Fraction;
        _settings.PetMapPets = _petPicked.OrderBy(i => i).ToList();
        _settings.PetRegionListWidth = PetRegionLeftColumn.Width.Value;
        _settings.PetRareMax = (int)PetRareMaxSlider.Value;
        _settings.PetRareInstanceMin = (int)PetRareInstanceSlider.Value;
        _settings.PetMapGatherItems = _gatherPicked.OrderBy(k => k).ToList();
        _settings.HotkeyAllOverlays = (string?)HotkeyAllOverlaysBox.Tag ?? "";
        _settings.HotkeyDesigner = (string?)HotkeyDesignerBox.Tag ?? "";
        ReadCombatPage(_settings);
        if (AudioDeviceCombo.IsEnabled) // the list still being read: the saved device stays as it is
        {
            _settings.AudioDeviceId = Chosen(AudioDeviceCombo, "");
        }
        _settings.ShowNetworkOverlay = ShowNetworkOverlayBox.IsChecked ?? false;
        _settings.ShowLootOverlay = ShowLootOverlayBox.IsChecked ?? false;
        _settings.LootOverlayLocked = !(LootOverlayLockedBox.IsChecked ?? false);
        _settings.LootOverlayWholeSession = LootWholeSessionBox.IsChecked ?? false;
        _settings.LootOverlayHideCommon = LootHideCommonBox.IsChecked ?? false;
        if (LootLinesBox.SelectedItem is ComboBoxItem { Tag: int lootLines })
        {
            _settings.LootOverlayLines = lootLines;
        }

        _settings.NetworkOverlayLocked = !(NetworkOverlayLockedBox.IsChecked ?? false);
        _settings.NetworkOverlayHidden = NetworkRowBoxes().Where(b => b.IsChecked != true).Select(b => (string)b.Tag).ToList();
        _settings.ShowPetArrows = ShowPetArrowsBox.IsChecked ?? true;
        ReadFarmMap(_settings);
        _settings.ShowGatherArrows = ShowGatherArrowsBox.IsChecked ?? true;
        _settings.CubeSoundEnabled = CubeSoundBox.IsChecked ?? false;
        _settings.CubeSoundOnlyWithKeys = CubeSoundOnlyWithKeysBox.IsChecked ?? true;
        _settings.CubeSound = (CubeSoundCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "ping";
        _settings.CubeSoundVolume = (int)CubeVolumeSlider.Value;
        _settings.PvpAlertNear = PvpAlertNearBox.IsChecked ?? true;
        _settings.PvpAlertTargeted = PvpAlertTargetedBox.IsChecked ?? true;
        _settings.PvpAlertVolume = (int)PvpAlertVolumeSlider.Value;
        _settings.ShowMapOnCube = ShowMapOnCubeBox.IsChecked ?? false;
        _settings.ShowGuards = ShowGuardsBox.IsChecked ?? true;
        _settings.ShowHotkeyOverlay = ShowHotkeyOverlayBox.IsChecked ?? false;
        _settings.HotkeyOverlayHidden = HotkeyOverlayRowBoxes().Where(b => b.IsChecked != true).Select(b => (string)b.Tag).ToList();        _settings.AutoUploadBoss = AutoUploadBossBox.IsChecked ?? false;
        _settings.DebugRecording = DebugRecordingBox.IsChecked ?? false;
        _settings.Theme = (ThemeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? _settings.Theme;
        _settings.FontSize = (FontSizeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? _settings.FontSize;
        _settings.OverlayStyle = (OverlayStyleBox.SelectedItem as ComboBoxItem)?.Tag as string ?? _settings.OverlayStyle;
        _settings.OverlayOpacity = double.Parse((string)((ComboBoxItem)OverlayOpacityBox.SelectedItem).Tag, System.Globalization.CultureInfo.InvariantCulture);
        _settings.OverlayGridSnap = OverlayGridSnapBox.IsChecked ?? false;
        _settings.OverlayDocking = OverlayDockingBox.IsChecked ?? false;
        _settings.OverlayGridSize = int.TryParse((OverlayGridSizeBox.SelectedItem as ComboBoxItem)?.Tag as string, out int cell) ? cell : _settings.OverlayGridSize;
        _settings.TimetableOpacity = TimetableOpacityField.Fraction;
        _settings.TimetableLookaheadMinutes = (int)TimetableLookaheadSlider.Value;
        _settings.TimetableNotify = TimetableNotifyBox.IsChecked ?? false;
        _settings.ShowBossOverlay = ShowBossOverlayBox.IsChecked ?? false;
        _settings.BossOverlayLocked = !(BossOverlayLockedBox.IsChecked ?? false);
        _settings.BossNotify = BossNotifyBox.IsChecked ?? false;
        _settings.BossAlerts = _bossAlerts.ToDictionary(kv => kv.Key, kv => kv.Value);
        _settings.TimetableSoundMinutes = (int)TimetableSoundSlider.Value;
        _settings.TimetableEvents = _timetableEvents.ToDictionary(kv => kv.Key, kv => kv.Value);
        _settings.Language = LocalizationManager.Instance.Language;
        _settings.AlwaysOnTopOnStartup = AlwaysOnTopBox.IsChecked ?? false;
        _settings.ShowShareBars = ShowShareBarsBox.IsChecked ?? true;
        _settings.ShowDamageTaken = ShowDamageTakenBox.IsChecked ?? false;
        _settings.ShowCombatPower = ShowCombatPowerBox.IsChecked ?? true;
        _settings.ShowDummyStrangers = ShowDummyStrangersBox.IsChecked ?? false;
        _settings.ChipsShowInstance = ChipsShowInstanceBox.IsChecked ?? true;
        _settings.ChipsShowBoss = ChipsShowBossBox.IsChecked ?? true;
        _settings.ChipsShowOdyle = ChipsShowOdyleBox.IsChecked ?? true;
        _settings.AutoBossView = AutoBossViewBox.IsChecked ?? false;
        _settings.AutoBossSeconds = int.TryParse(AutoBossSecondsBox.Text, out int bossSeconds) ? Math.Clamp(bossSeconds, 0, 600) : 10;
        _settings.CompactClickThrough = CompactClickThroughBox.IsChecked ?? false;
        _settings.OwnShareBars = OwnShareBarsBox.IsChecked ?? true;
        _settings.OwnClickThrough = OwnClickThroughBox.IsChecked ?? true;
        _settings.HideDuringMenus = HideDuringMenusBox.IsChecked ?? false;
        _settings.OverlaysReactToAlt = OverlaysReactToAltBox.IsChecked ?? false;
        _settings.IntroWindowBehind = IntroWindowBehindBox.IsChecked ?? false;
        _settings.StreamOverlayOn = StreamOverlayOnBox.IsChecked ?? false;
        _settings.StreamShowNames = StreamShowNamesBox.IsChecked ?? false;
        _settings.StreamOverlayNetwork = StreamNetworkBox.IsChecked ?? true;
        _settings.StreamOverlayPort = int.TryParse(StreamPortBox.Text, out int streamPort) && streamPort is >= 1024 and <= 65000 ? streamPort : Streaming.StreamOverlayServer.DefaultPort;
        _settings.StreamOverlayKey = MeterSettings.Load().StreamOverlayKey; // made and renewed by AppCore, never by this copy
        _settings.CaptureAdapterId = (CaptureAdapterBox.SelectedItem as ComboBoxItem)?.Tag as string is { Length: > 0 } adapterTag ? adapterTag : null;

        foreach (var (title, field) in _contentFields)
        {
            _settings.OverlayForegrounds[title] = field.Fraction;
        }

        _settings.DisabledTools = _disabled.ToList();
        ToolSwitch.Enforce(_settings);
        Saved?.Invoke(); // the window stays open: Save applies, the ✕ / Cancel button closes
    }

    /// <summary>
    /// Fired on Save (the window stays open) -- replaces the old ShowDialog()/DialogResult flow, per
    /// the user's request that Settings open as an independent second window instead of a modal
    /// blocking AppCore (Show(), not ShowDialog(), from AppCore.OnSettingsClicked). Setting
    /// DialogResult only works for a window actually shown via ShowDialog() -- doing it here would
    /// throw at runtime the moment Show() is used instead, hence this event instead.
    /// </summary>
    public event Action? Saved;

    private void OnCancelClicked(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnTitleBarMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnMinimizeClicked(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    /// <summary>Saves size regardless of Save/Cancel/titlebar-✕/Alt-F4 - all of them end up here,
    /// same reasoning as AppCore's own OnClosing/SaveWindowGeometry. Deliberately a FRESH
    /// MeterSettings.Load() rather than writing through _settings (this dialog's own working copy,
    /// which Cancel must NOT persist to disk) - only the size field changes, exactly like
    /// AppCore's own geometry save stays decoupled from whatever else might be in flight.
    /// RestoreBounds (not Width/Height directly) so closing while minimized/maximized doesn't
    /// persist that transient state as if it were the normal size - CanResizeWithGrip allows
    /// maximizing too, same as AppCore's own.</summary>
    private string? _baseline;
    private bool _allowClose;

    /// <summary>The settings the controls stand for, as text, without the places of the overlays (they are saved to the file by the overlays themselves while this window is open).</summary>
    private string Snapshot()
    {
        CollectControls();
        var options = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver
            {
                Modifiers =
                {
                    typeInfo =>
                    {
                        for (int i = typeInfo.Properties.Count - 1; i >= 0; i--)
                        {
                            string name = typeInfo.Properties[i].Name;
                            if (System.Text.RegularExpressions.Regex.IsMatch(name, "(Left|Top|Scale|Width|Height)$") || name is "ToolsNavCollapsed")
                            {
                                typeInfo.Properties.RemoveAt(i);
                            }
                        }
                    },
                },
            },
        };
        return System.Text.Json.JsonSerializer.Serialize(_settings, options);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        _baseline ??= Snapshot();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Closing with changes that were not saved asks first: Save / Discard / Cancel
        if (!_allowClose && _baseline is not null && IsVisible && Snapshot() != _baseline)
        {
            MessageBoxResult answer = ThemedMessageBox.AskUnsaved(this, Title);
            if (answer == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
                return;
            }

            if (answer == MessageBoxResult.Yes)
            {
                CollectControls();
                Saved?.Invoke();
            }
        }

        Rect bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        MeterSettings onDisk = MeterSettings.Load();
        onDisk.SettingsWindowWidth = bounds.Width;
        onDisk.SettingsWindowHeight = bounds.Height;
        onDisk.Save();
        base.OnClosing(e);
    }

    // ---- World boss page: every field boss, grouped by map (a group folds in and out), with its time and what to play when it is back ----
    private Dictionary<string, BossAlertSetting> _bossAlerts = new();
    private readonly HashSet<string> _bossOpen = new();
    private readonly List<(FieldBossMap Map, FieldBoss Boss, TextBlock Text)> _bossTexts = new();
    private readonly List<(ComboBox Sound, Slider Volume, Button Test, Func<bool> HasSound)> _bossSoundControls = new();
    private readonly SharedTimer _bossTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    private void InitBossPage(MeterSettings settings)
    {
        _bossAlerts = settings.BossAlerts.ToDictionary(kv => kv.Key, kv => new BossAlertSetting { Enabled = kv.Value.Enabled, Sound = kv.Value.Sound, Volume = kv.Value.Volume });
        ShowBossOverlayBox.IsChecked = settings.ShowBossOverlay;
        BossOverlayLockedBox.IsChecked = !settings.BossOverlayLocked;
        BossNotifyBox.IsChecked = settings.BossNotify;
        BuildBossPage();
        _bossTimer.Tick += (_, _) => RefreshBossTimes();
        _bossTimer.Start();
        Closed += (_, _) =>
        {
            _bossTimer.Stop();
            AudioOutput.DeviceId = MeterSettings.Load().AudioDeviceId; // an unsaved device choice does not stay
        };
        OnBossNotifyChanged(null, null);
    }

    /// <summary>The master switch is off: the sounds, volumes and play buttons are greyed out (the choices stay; the switch before a boss still works).</summary>
    private void OnBossNotifyChanged(object? sender, RoutedEventArgs? e)
    {
        bool on = BossNotifyBox.IsChecked == true;
        foreach (var (sound, volume, test, hasSound) in _bossSoundControls)
        {
            foreach (UIElement control in new UIElement[] { sound, volume })
            {
                control.IsEnabled = on;
                control.Opacity = on ? 1.0 : 0.4;
            }

            test.IsEnabled = on && hasSound();
            test.Opacity = test.IsEnabled ? 1.0 : 0.4;
        }
    }

    private void RefreshBossTimes(bool force = false)
    {
        if (!force && PanelBoss.Visibility != Visibility.Visible)
        {
            return;
        }

        DateTime now = DateTime.Now;
        foreach (var (_, boss, text) in _bossTexts)
        {
            var status = Aion2FieldBosses.StatusOf(boss, now);
            text.Text = WorldBossText.Of(status, now);
            bool there = status.Phase == BossPhase.Now;
            text.SetResourceReference(TextBlock.ForegroundProperty, there ? "Brush.Heal" : "Brush.TextMuted");
            text.FontWeight = there ? FontWeights.SemiBold : FontWeights.Normal;
            text.ToolTip = status.SeenAt is { } seen ? string.Format(LocalizationManager.Instance["Boss.Seen"], seen.ToString("g")) : null;
        }
    }

    private void BuildBossPage()
    {
        BossGroups.Children.Clear();
        _bossTexts.Clear();
        _bossSoundControls.Clear();
        var loc = LocalizationManager.Instance;
        string language = loc.Language;
        DateTime now = DateTime.Now;
        if (_bossOpen.Count == 0 && Aion2FieldBosses.Maps.Count > 0)
        {
            // the map the player was last seen on (the freshest list) starts open
            var freshest = Aion2FieldBosses.Maps
                .OrderByDescending(m => m.Bosses.Select(b => Aion2FieldBosses.StatusOf(b, now).SeenAt ?? DateTime.MinValue).DefaultIfEmpty(DateTime.MinValue).Max())
                .First();
            _bossOpen.Add(freshest.Key);
        }

        foreach (var map in Aion2FieldBosses.Maps)
        {
            var card = new Border { Padding = new Thickness(8, 2, 8, 2) };
            card.SetResourceReference(FrameworkElement.StyleProperty, "SettingsCard");
            var stack = new StackPanel();
            var body = new StackPanel { Visibility = _bossOpen.Contains(map.Key) ? Visibility.Visible : Visibility.Collapsed };

            var arrow = new TextBlock { Text = body.Visibility == Visibility.Visible ? "▾" : "▸", Width = 16, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            arrow.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            var title = new TextBlock { Text = map.NameIn(language), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            var count = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            count.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextSubtle");
            var header = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 6, 0, 6) };
            DockPanel.SetDock(arrow, Dock.Left);
            DockPanel.SetDock(count, Dock.Right);
            header.Children.Add(arrow);
            header.Children.Add(count);
            header.Children.Add(title);
            header.MouseLeftButtonUp += (_, _) =>
            {
                bool open = body.Visibility != Visibility.Visible;
                body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                arrow.Text = open ? "▾" : "▸";
                if (open) { _bossOpen.Add(map.Key); } else { _bossOpen.Remove(map.Key); }
            };

            void ShowCount() => count.Text = string.Format(loc["Settings.Boss.Count"], map.Bosses.Count(b => _bossAlerts.TryGetValue(b.Npc.ToString(), out var a) && a.Enabled), map.Bosses.Count);
            foreach (var boss in map.Bosses)
            {
                body.Children.Add(BuildBossRow(map, boss, language, ShowCount));
            }

            ShowCount();
            stack.Children.Add(header);
            stack.Children.Add(body);
            card.Child = stack;
            BossGroups.Children.Add(card);
        }

        RefreshBossTimes(force: true);
    }

    private UIElement BuildBossRow(FieldBossMap map, FieldBoss boss, string language, Action showCount)
    {
        var loc = LocalizationManager.Instance;
        string key = boss.Npc.ToString();
        var alert = _bossAlerts.GetValueOrDefault(key) ?? new BossAlertSetting();
        void Touch() => _bossAlerts[key] = alert;

        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var on = new CheckBox { IsChecked = alert.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        on.Checked += (_, _) => { alert.Enabled = true; Touch(); showCount(); };
        on.Unchecked += (_, _) => { alert.Enabled = false; Touch(); showCount(); };

        var name = new TextBlock { Text = Aion2FieldBosses.DisplayName(map, boss, language), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        var status = new TextBlock { FontSize = 10.5, TextWrapping = TextWrapping.Wrap };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        texts.Children.Add(name);
        texts.Children.Add(status);
        Grid.SetColumn(texts, 1);
        _bossTexts.Add((map, boss, status));

        var sound = new ComboBox { Margin = new Thickness(0, 0, 8, 0), Height = 26, VerticalContentAlignment = VerticalAlignment.Center };
        sound.Items.Add(new ComboBoxItem { Content = loc["Settings.Timetable.NoSound"], Tag = "" });
        foreach (string id in NotifySounds.All)
        {
            sound.Items.Add(new ComboBoxItem { Content = loc["Sound." + id], Tag = id });
        }

        sound.SelectedItem = sound.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == alert.Sound) ?? sound.Items[0];
        Grid.SetColumn(sound, 2);

        var volume = new Slider { Minimum = 0, Maximum = 100, Value = Math.Clamp(alert.Volume, 0, 100), TickFrequency = 5, IsSnapToTickEnabled = true, SmallChange = 5, LargeChange = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = loc["Settings.Timetable.Volume"] };
        volume.SetResourceReference(FrameworkElement.StyleProperty, "ThemedSlider");
        Grid.SetColumn(volume, 3);

        var test = new Button { Content = "▶", Width = 28, Height = 26, Padding = new Thickness(0), ToolTip = loc["Settings.Timetable.Test"] };
        Grid.SetColumn(test, 4);

        void ShowTestState()
        {
            test.IsEnabled = alert.Sound.Length > 0 && BossNotifyBox.IsChecked == true;
            test.Opacity = test.IsEnabled ? 1.0 : 0.4;
        }

        sound.SelectionChanged += (_, _) =>
        {
            alert.Sound = (sound.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            Touch();
            ShowTestState();
        };
        volume.ValueChanged += (_, _) => { alert.Volume = (int)volume.Value; Touch(); };
        test.Click += (_, _) => NotifySounds.Play(alert.Sound, alert.Volume);
        ShowTestState();

        row.Children.Add(on);
        row.Children.Add(texts);
        row.Children.Add(sound);
        row.Children.Add(volume);
        row.Children.Add(test);
        _bossSoundControls.Add((sound, volume, test, () => alert.Sound.Length > 0));
        return row;
    }

    // ---- Pet-Karte page: which pets the map shows (species list on the left, the pets of the chosen species with switches on the right) ----
    private string _petSpecies = Aion2Pets.Species[0];
    private HashSet<int> _petPicked = new();
    private Dictionary<int, int> _petLevels = new();
    private Dictionary<int, int> _petProgress = new();

    private void InitPetMap(MeterSettings settings)
    {
        _petPicked = settings.PetMapPets.ToHashSet();
        _gatherPicked = settings.PetMapGatherItems.ToHashSet();
        BuildGatherPage();
        // the levels of the own pets (login frame, kept in the character file): pets at the top level need no farming and are greyed out
        var savedPets = Aion2CharacterStore.Load(Aion2CharacterStore.DefaultPath)?.Pets ?? new();
        _petLevels = savedPets.ToDictionary(p => p.Id, p => p.Level);
        _petProgress = savedPets.ToDictionary(p => p.Id, p => p.Progress);
        PetRegionLeftColumn.Width = new GridLength(Math.Clamp(settings.PetRegionListWidth, 120, 600));
        ShowPetMapBox.IsChecked = settings.ShowPetMap;
        ShowPetArrowsBox.IsChecked = settings.ShowPetArrows;
        ShowFarmMap(settings);
        ShowGatherArrowsBox.IsChecked = settings.ShowGatherArrows;
        ShowGuardsBox.IsChecked = settings.ShowGuards;
        LoadCubeSound(settings);
        PetMapRadiusSlider.Value = Math.Clamp(settings.PetMapRadius, 50, 500);
        PetMapOpacity.Fraction = settings.PetMapOpacity;
        ShowPetMapSliderValues();
        BuildPetSpecies();
        BuildPetRows();
        BuildPetRegionTree();
        BuildPetRegionRows();
        InitPetRare(settings);
    }

    public event Action? CopyStreamLinkRequested;

    public event Action? NewStreamKeyRequested;

    private void OnCopyStreamLinkClicked(object sender, RoutedEventArgs e) => CopyStreamLinkRequested?.Invoke();

    private void OnNewStreamKeyClicked(object sender, RoutedEventArgs e) => NewStreamKeyRequested?.Invoke();

    /// <summary>Raised by the button next to the count of boss fights that were not uploaded; AppCore opens the history with only those.</summary>


    /// <summary>Raised when the player confirmed "reset to defaults"; AppCore does it and opens this window again, with the undo.</summary>
    public event Action? ResetRequested;

    /// <summary>Raised by "Undo reset"; AppCore puts the settings back and opens this window again.</summary>
    public event Action? UndoRequested;

    private System.Windows.Threading.DispatcherTimer? _resetTimer;
    private System.Windows.Threading.DispatcherTimer? _undoTimer;
    private DateTime _undoUntil;

    /// <summary>"Reset all settings": the first click asks again, the second does it. The question lapses after a few seconds.</summary>
    private int _closeAction;

    /// <summary>The three-way switch for the close button of the new interface: exit (1), ask (0, in the middle), system tray (2).</summary>
    private void BuildCloseAction(int action)
    {
        _closeAction = action;
        var loc = LocalizationManager.Instance;
        (int Value, string Text, CornerRadius Corner)[] parts =
        {
            (1, loc["Hub.Close.Exit"], new CornerRadius(4, 0, 0, 4)),
            (0, loc["Settings.CloseAction.Ask"], new CornerRadius(0)),
            (2, loc["Hub.Close.Tray"], new CornerRadius(0, 4, 4, 0)),
        };
        var segments = new List<(int Value, Border Box, TextBlock Label)>();
        void Paint()
        {
            foreach (var (value, box, label) in segments)
            {
                bool on = value == _closeAction;
                box.SetResourceReference(Border.BackgroundProperty, on ? "Brush.Accent" : "Brush.Control");
                label.SetResourceReference(TextBlock.ForegroundProperty, on ? "Brush.Window" : "Brush.Text");
                label.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
            }
        }

        CloseActionHost.Children.Clear();
        foreach (var (value, text, corner) in parts)
        {
            var label = new TextBlock { Text = text, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
            var box = new Border { Child = label, CornerRadius = corner, Padding = new Thickness(14, 4, 14, 4), MinWidth = 90, BorderThickness = new Thickness(1, 1, value == 2 ? 1 : 0, 1), Cursor = Cursors.Hand };
            box.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
            int chosen = value;
            box.MouseLeftButtonUp += (_, _) =>
            {
                _closeAction = chosen;
                Paint();
            };
            segments.Add((value, box, label));
            CloseActionHost.Children.Add(box);
        }

        Paint();
    }

    private void OnResetSettingsClicked(object sender, RoutedEventArgs e)
    {
        var loc = LocalizationManager.Instance;
        if (_resetTimer is { IsEnabled: true })
        {
            _resetTimer.Stop();
            _allowClose = true; // the window is closed and opened again with the defaults: nothing to ask
            ResetRequested?.Invoke();
            return;
        }

        ResetSettingsButton.Content = loc["Settings.Reset.Confirm"];
        _resetTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _resetTimer.Tick += (_, _) =>
        {
            _resetTimer.Stop();
            ResetSettingsButton.Content = loc["Settings.Reset.Button"];
        };
        _resetTimer.Start();
    }

    private void OnUndoResetClicked(object sender, RoutedEventArgs e)
    {
        _undoTimer?.Stop();
        _allowClose = true;
        UndoRequested?.Invoke();
    }

    /// <summary>For 30 seconds after a reset the window offers to take it back.</summary>
    private void ShowUndo(DateTime? until)
    {
        if (until is not DateTime end || end <= DateTime.UtcNow)
        {
            return;
        }

        _undoUntil = end;
        UndoText.Visibility = UndoButton.Visibility = Visibility.Visible;
        void Update()
        {
            int left = (int)Math.Ceiling((_undoUntil - DateTime.UtcNow).TotalSeconds);
            if (left <= 0)
            {
                _undoTimer?.Stop();
                UndoText.Visibility = UndoButton.Visibility = Visibility.Collapsed;
                return;
            }

            UndoText.Text = string.Format(LocalizationManager.Instance["Settings.Reset.Undo"], left);
        }

        _undoTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _undoTimer.Tick += (_, _) => Update();
        _undoTimer.Start();
        Update();
    }

    /// <summary>Says which control mode the meter has seen: the feature works only where the game hides the cursor while playing.</summary>
    private void ShowMenuControlStatus(string mode)
    {
        var loc = LocalizationManager.Instance;
        MenuControlStatus.Text = Enum.TryParse(mode, true, out ControlMode parsed) && parsed != ControlMode.Unknown
            ? loc["Settings.Menu.Status." + parsed]
            : loc["Settings.Menu.Status.Unknown"];
    }

    /// <summary>The combat overlay's page: the two switches, the elements and their options.</summary>
    private void InitCombatPage(MeterSettings settings)
    {
        var loc = LocalizationManager.Instance;
        ShowCombatOverlayBox.IsChecked = settings.ShowCombatOverlay;
        CombatOverlayLockedBox.IsChecked = !settings.CombatOverlayLocked;
        CombatShowBossCastBox.IsChecked = settings.CombatShowBossCast;
        CombatShowTargetBox.IsChecked = settings.CombatShowTargetOfTarget;
        CombatHpLockedBox.IsChecked = !(settings.CombatHpOverlayLocked ?? settings.CombatOverlayLocked);
        CombatCastLockedBox.IsChecked = !(settings.CombatCastOverlayLocked ?? settings.CombatOverlayLocked);
        CombatTargetOpacity.Fraction = settings.CombatTargetOpacity;
        CombatHealerHpBox.IsChecked = settings.CombatHealerHpBar;
        CombatHealerEffectsBox.IsChecked = settings.CombatHealerEffects;
        CombatAllMonstersBox.IsChecked = settings.CombatCastsOfAllMonsters;
        FillChoice(CombatCastFilterCombo, new[] { ("all", loc["Settings.Combat.Filter.All"]), ("area", loc["Settings.Combat.Filter.Area"]), ("you", loc["Settings.Combat.Filter.You"]) }, settings.CombatCastFilter);
        FillChoice(CombatMaxCastsCombo, new[] { ("1", "1"), ("2", "2"), ("3", "3") }, Math.Clamp(settings.CombatMaxCasts, 1, 3).ToString());
        InitSpeech(settings);
        _ = CrashLog.GuardAsync("InitAudioDevices", () => InitAudioDevices(settings));
    }

    /// <summary>The audio output choice: the Windows default first, then the devices the system has; a saved device that is not connected now stays listed.</summary>
    private async Task InitAudioDevices(MeterSettings settings)
    {
        var loc = LocalizationManager.Instance;
        // until Windows has answered the box shows only the default and is not usable (the window never waits for the list)
        FillChoice(AudioDeviceCombo, new[] { ("", loc["Settings.Audio.DeviceDefault"]) }, "");
        AudioDeviceCombo.IsEnabled = false;
        var devices = (await AudioOutput.DevicesAsync()).Select(d => (d.Id, d.Name)).ToList();
        if (settings.AudioDeviceId.Length > 0 && devices.All(d => d.Id != settings.AudioDeviceId))
        {
            devices.Add((settings.AudioDeviceId, loc["Settings.Audio.DeviceMissing"]));
        }

        devices.Insert(0, ("", loc["Settings.Audio.DeviceDefault"]));
        FillChoice(AudioDeviceCombo, devices, settings.AudioDeviceId);
        AudioDeviceCombo.IsEnabled = true;
        // the sample buttons of the voice pages (ToolConfigs) read AudioOutput.DeviceId: follow the choice at once, not only after saving
        if (!_audioChoiceHooked)
        {
            _audioChoiceHooked = true;
            AudioDeviceCombo.SelectionChanged += (_, _) =>
            {
                if (AudioDeviceCombo.IsEnabled) // not while the list is being read anew
                {
                    AudioOutput.DeviceId = Chosen(AudioDeviceCombo, "");
                }
            };
        }
    }

    private bool _audioChoiceHooked;

    /// <summary>"Restart audio": all players stop and are dropped, the device list is read anew (a headset plugged in later, the Windows default changed) and the
    /// device chosen stays if it is there, else the Windows default; a short chime on the result shows where it plays now.</summary>
    private async void OnAudioResetClicked(object sender, RoutedEventArgs e) => await CrashLog.GuardAsync("OnAudioResetClicked", () => OnAudioResetClickedCore());

    private async Task OnAudioResetClickedCore()
    {
        string wanted = Chosen(AudioDeviceCombo, "");
        AudioOutput.Reset();
        await InitAudioDevices(new MeterSettings { AudioDeviceId = wanted });
        AudioOutput.DeviceId = Chosen(AudioDeviceCombo, "");
        var loc = LocalizationManager.Instance;
        AudioResetButton.Content = loc["Settings.Audio.ResetDone"];
        var back = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        back.Tick += (_, _) =>
        {
            back.Stop();
            AudioResetButton.Content = loc["Settings.Audio.Reset"];
        };
        back.Start();
        NotifySounds.Play("chime", 40);
    }

    private readonly CastSpeech _speech = new();
    private IReadOnlyList<SpeechVoice> _voices = Array.Empty<SpeechVoice>();
    private bool _speechLoading;

    /// <summary>The voice output's block: its switch, the voices the system has, what is announced, and the examples.</summary>
    private void InitSpeech(MeterSettings settings)
    {
        _speechLoading = true;
        _voices = CastSpeech.Voices();
        SpeechOnBox.IsChecked = settings.SpeechOn;
        SpeechSkillNameBox.IsChecked = settings.SpeechSkillName;
        SpeechOnYouBox.IsChecked = settings.SpeechOnYou;
        SpeechOnAllBox.IsChecked = settings.SpeechOnAll;
        SpeechLethalYouBox.IsChecked = settings.SpeechLethalYou;
        SpeechLethalAllBox.IsChecked = settings.SpeechLethalAll;
        SpeechVolumeOnYouSlider.Value = Math.Clamp(settings.SpeechVolumeOnYou, 0, 100);
        SpeechVolumeOnAllSlider.Value = Math.Clamp(settings.SpeechVolumeOnAll, 0, 100);
        SpeechVolumeLethalYouSlider.Value = Math.Clamp(settings.SpeechVolumeLethalYou, 0, 100);
        SpeechVolumeLethalAllSlider.Value = Math.Clamp(settings.SpeechVolumeLethalAll, 0, 100);
        ShowSpeechVolumes();
        SpeechNoVoices.Visibility = _voices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        // the languages the voices come in; what is shown as chosen is the voice that is heard
        var languages = _voices.Select(v => v.Language).Distinct().Select(l => (l, CastSpeech.LanguageName(l))).ToList();
        SpeechVoice? speaking = CastSpeech.VoiceOf(settings);
        FillChoice(SpeechLanguageCombo, languages.Select(l => (l.l, l.Item2)), speaking?.Language ?? "");
        FillSpeechVoices(speaking?.Id ?? "");
        SpeechPanel.Visibility = settings.SpeechOn ? Visibility.Visible : Visibility.Collapsed;
        _speechLoading = false;
        RefreshSpeechExamples();
    }

    private void FillSpeechVoices(string selected)
    {
        var loc = LocalizationManager.Instance;
        string language = Chosen(SpeechLanguageCombo, "");
        FillChoice(SpeechVoiceCombo, _voices.Where(v => v.Language == language)
            .Select(v => (v.Id, v.Name + " – " + loc[v.Female ? "Settings.Speech.Female" : "Settings.Speech.Male"])), selected);
        if (SpeechVoiceCombo.Items.Count == 0)
        {
            SpeechVoiceCombo.SelectedIndex = -1;
        }
    }

    private void OnSpeechSwitched(object sender, RoutedEventArgs e)
    {
        if (SpeechPanel is null)
        {
            return;
        }

        SpeechPanel.Visibility = SpeechOnBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSpeechLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_speechLoading || SpeechVoiceCombo is null)
        {
            return;
        }

        FillSpeechVoices("");
        RefreshSpeechExamples();
    }

    private void ShowSpeechVolumes()
    {
        SpeechVolumeOnYouValue.Text = (int)SpeechVolumeOnYouSlider.Value + " %";
        SpeechVolumeOnAllValue.Text = (int)SpeechVolumeOnAllSlider.Value + " %";
        SpeechVolumeLethalYouValue.Text = (int)SpeechVolumeLethalYouSlider.Value + " %";
        SpeechVolumeLethalAllValue.Text = (int)SpeechVolumeLethalAllSlider.Value + " %";
    }

    private void OnSpeechVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SpeechVolumeLethalAllValue is not null) // sliders fire while the window is still being built
        {
            ShowSpeechVolumes();
        }
    }

    /// <summary>The play button of a volume row: a sample announcement of that kind, spoken at the slider's volume as it stands now (the row's own switch does not matter, the volume is what is tried).</summary>
    private void OnSpeechVolumePlay(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string kind } || SpeechVoiceCombo.SelectedItem is null)
        {
            return;
        }

        var loc = LocalizationManager.Instance;
        MeterSettings s = SpeechPreviewSettings();
        s.SpeechOnYou = s.SpeechOnAll = s.SpeechLethalYou = s.SpeechLethalAll = true;
        (bool atYou, bool all, bool lethal, Slider slider) = kind switch
        {
            "you" => (true, false, false, SpeechVolumeOnYouSlider),
            "all" => (false, true, false, SpeechVolumeOnAllSlider),
            "lethalyou" => (true, false, true, SpeechVolumeLethalYouSlider),
            _ => (false, true, true, SpeechVolumeLethalAllSlider),
        };
        string words = CastSpeech.WordsLanguage(s);
        string skill = loc.In(lethal ? "Speech.SampleDeath" : "Speech.SampleIce", words);
        string? say = CastSpeech.Sentence(s, skill, atYou, all, lethal, words);
        if (say is not null)
        {
            _speech.Speak(say, s, slider.Value / 100.0, Chosen(AudioDeviceCombo, ""));
        }
    }

    private void OnSpeechOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!_speechLoading && SpeechExamples is not null)
        {
            RefreshSpeechExamples();
        }
    }

    /// <summary>The settings as they stand in the window now (not yet saved), for the examples.</summary>
    private MeterSettings SpeechPreviewSettings()
    {
        var s = new MeterSettings();
        ReadSpeech(s);
        return s;
    }

    /// <summary>Three sample casts with what the voice would say for each under the current switches, each with a play button.</summary>
    private void RefreshSpeechExamples()
    {
        var loc = LocalizationManager.Instance;
        MeterSettings s = SpeechPreviewSettings();
        string words = CastSpeech.WordsLanguage(s);
        var samples = new[]
        {
            (loc["Settings.Speech.SampleYou"], loc.In("Speech.SampleIce", words), true, false, false),
            (loc["Settings.Speech.SampleArea"], loc.In("Speech.SampleIce", words), false, true, false),
            (loc["Settings.Speech.SampleLethal"], loc.In("Speech.SampleDeath", words), false, true, true),
        };
        SpeechExamples.Children.Clear();
        for (int i = 0; i < samples.Length; i++)
        {
            var (what, skill, atYou, all, lethal) = samples[i];
            string? say = CastSpeech.Sentence(s, skill, atYou, all, lethal, words);
            var row = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var desc = new TextBlock { Text = what, VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0) };
            desc.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            var text = new TextBlock { Text = say is null ? loc["Settings.Speech.NotSaid"] : "„" + say + "“", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, FontStyle = say is null ? FontStyles.Normal : FontStyles.Italic };
            if (say is null)
            {
                text.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            }

            var play = new Button { Content = "▶", Padding = new Thickness(12, 3, 12, 3), IsEnabled = say is not null && SpeechVoiceCombo.SelectedItem is not null, VerticalAlignment = VerticalAlignment.Center };
            string spoken = say ?? "";
            double volume = CastSpeech.Volume(s, atYou, all, lethal);
            play.Click += (_, _) => _speech.Speak(spoken, s, volume, Chosen(AudioDeviceCombo, ""));
            Grid.SetColumn(text, 1);
            Grid.SetColumn(play, 2);
            row.Children.Add(desc);
            row.Children.Add(text);
            row.Children.Add(play);
            if (i > 0)
            {
                SpeechExamples.Children.Add(DividerLine());
            }

            SpeechExamples.Children.Add(row);
        }
    }

    private static System.Windows.Shapes.Rectangle DividerLine()
    {
        var line = new System.Windows.Shapes.Rectangle { Height = 1 };
        line.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Brush.Border");
        return line;
    }

    private void ReadSpeech(MeterSettings settings)
    {
        settings.SpeechOn = SpeechOnBox.IsChecked ?? false;
        settings.SpeechLanguage = Chosen(SpeechLanguageCombo, "");
        settings.SpeechVoiceId = Chosen(SpeechVoiceCombo, "");
        settings.SpeechSkillName = SpeechSkillNameBox.IsChecked ?? true;
        settings.SpeechOnYou = SpeechOnYouBox.IsChecked ?? false;
        settings.SpeechOnAll = SpeechOnAllBox.IsChecked ?? false;
        settings.SpeechLethalYou = SpeechLethalYouBox.IsChecked ?? false;
        settings.SpeechLethalAll = SpeechLethalAllBox.IsChecked ?? false;
        settings.SpeechVolumeOnYou = (int)SpeechVolumeOnYouSlider.Value;
        settings.SpeechVolumeOnAll = (int)SpeechVolumeOnAllSlider.Value;
        settings.SpeechVolumeLethalYou = (int)SpeechVolumeLethalYouSlider.Value;
        settings.SpeechVolumeLethalAll = (int)SpeechVolumeLethalAllSlider.Value;
    }

    private static void FillChoice(ComboBox box, IEnumerable<(string Value, string Text)> choices, string selected)
    {
        box.Items.Clear();
        foreach (var (value, text) in choices)
        {
            box.Items.Add(new ComboBoxItem { Content = text, Tag = value });
        }

        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == selected) ?? box.Items[0];
    }

    private static string Chosen(ComboBox box, string fallback) => (box.SelectedItem as ComboBoxItem)?.Tag as string ?? fallback;

    private void ReadCombatPage(MeterSettings settings)
    {
        settings.ShowCombatOverlay = ShowCombatOverlayBox.IsChecked ?? false;
        settings.CombatOverlayLocked = !(CombatOverlayLockedBox.IsChecked ?? false);
        settings.CombatShowBossCast = CombatShowBossCastBox.IsChecked ?? true;
        settings.CombatShowTargetOfTarget = CombatShowTargetBox.IsChecked ?? false;
        settings.CombatHpOverlayLocked = !(CombatHpLockedBox.IsChecked ?? false);
        settings.CombatCastOverlayLocked = !(CombatCastLockedBox.IsChecked ?? false);
        settings.CombatTargetOpacity = CombatTargetOpacity.Fraction;
        settings.CombatHealerHpBar = CombatHealerHpBox.IsChecked ?? false;
        settings.CombatHealerEffects = CombatHealerEffectsBox.IsChecked ?? false;
        settings.CombatCastsOfAllMonsters = CombatAllMonstersBox.IsChecked ?? false;
        settings.CombatCastFilter = Chosen(CombatCastFilterCombo, "all");
        settings.CombatMaxCasts = int.TryParse(Chosen(CombatMaxCastsCombo, "2"), out int most) ? most : 2;
        ReadSpeech(settings);
    }

    /// <summary>"Reset size and position" of the overlay named in the button's tag (its window title).</summary>
    private void OnResetOverlayPlaceClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string title })
        {
            OverlayPlaces.Reset(title);
            MeterSettings onDisk = MeterSettings.Load();
            _settings.CombatElements = onDisk.CombatElements;
        }
    }

    /// <summary>A hotkey flipped the pet map or the timetable while this window is open: the switches follow.</summary>
    public void SyncOverlaySwitches(MeterSettings s)
    {
        ShowPetMapBox.IsChecked = s.ShowPetMap;
        ShowTimetableBox.IsChecked = s.ShowTimetable;
        ShowHotkeyOverlayBox.IsChecked = s.ShowHotkeyOverlay;
        ShowPetFarmBox.IsChecked = s.ShowPetFarm;
        ShowBossOverlayBox.IsChecked = s.ShowBossOverlay;
        ShowNetworkOverlayBox.IsChecked = s.ShowNetworkOverlay;
        ShowLootOverlayBox.IsChecked = s.ShowLootOverlay;
        ShowCombatOverlayBox.IsChecked = s.ShowCombatOverlay;
        ShowPetArrowsBox.IsChecked = s.ShowPetArrows;
        ShowFarmMap(s);
        ShowGatherArrowsBox.IsChecked = s.ShowGatherArrows;
    }

    private void OnPetMapSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => ShowPetMapSliderValues();

    private void ShowPetMapSliderValues()
    {
        if (PetMapRadiusValue is null)
        {
            return;
        }

        PetMapRadiusValue.Text = string.Format(LocalizationManager.Instance["Settings.PetMap.RadiusValue"], (int)PetMapRadiusSlider.Value);
    }

    private HashSet<string> _gatherPicked = new();

    /// <summary>The sound for a Hidden Cube that comes into range: switch, sound, volume and a test button.</summary>
    private void LoadCubeSound(MeterSettings settings)
    {
        var loc = LocalizationManager.Instance;
        CubeSoundBox.IsChecked = settings.CubeSoundEnabled;
        CubeSoundOnlyWithKeysBox.IsChecked = settings.CubeSoundOnlyWithKeys;
        CubeSoundCombo.Items.Clear();
        foreach (string id in NotifySounds.All)
        {
            CubeSoundCombo.Items.Add(new ComboBoxItem { Content = loc["Sound." + id], Tag = id });
        }

        CubeSoundCombo.SelectedItem = CubeSoundCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == settings.CubeSound) ?? CubeSoundCombo.Items[0];
        CubeVolumeSlider.Value = Math.Clamp(settings.CubeSoundVolume, 0, 100);
        CubeSoundTest.Click -= TestCubeSound;
        CubeSoundTest.Click += TestCubeSound;
        CubeArrivalTest.Click -= TestCubeArrival;
        CubeArrivalTest.Click += TestCubeArrival;
        CubeLeftTest.Click -= TestCubeLeft;
        CubeLeftTest.Click += TestCubeLeft;
        ShowMapOnCubeBox.IsChecked = settings.ShowMapOnCube;
        PvpAlertNearBox.IsChecked = settings.PvpAlertNear;
        PvpAlertTargetedBox.IsChecked = settings.PvpAlertTargeted;
        PvpAlertVolumeSlider.Value = Math.Clamp(settings.PvpAlertVolume, 0, 100);
        PvpAlertNearTest.Click -= TestPvpNear;
        PvpAlertNearTest.Click += TestPvpNear;
        PvpAlertTargetedTest.Click -= TestPvpTargeted;
        PvpAlertTargetedTest.Click += TestPvpTargeted;
    }

    private void TestPvpNear(object sender, RoutedEventArgs e) => NotifySounds.PlayPvpNear((int)PvpAlertVolumeSlider.Value);

    private void TestPvpTargeted(object sender, RoutedEventArgs e) => NotifySounds.PlayPvpTargeted((int)PvpAlertVolumeSlider.Value);

    private void TestCubeArrival(object sender, RoutedEventArgs e) => NotifySounds.PlayCubeArrival((int)CubeVolumeSlider.Value);

    private void TestCubeLeft(object sender, RoutedEventArgs e) => NotifySounds.PlayCubeLeft((int)CubeVolumeSlider.Value);

    private void TestCubeSound(object sender, RoutedEventArgs e) =>
        NotifySounds.Play((CubeSoundCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "ping", (int)CubeVolumeSlider.Value);

    /// <summary>
    /// The Sammeln page: one line per kind (its name and "all / none" on the left), the collectibles as switchable pills on the right. Only what the
    /// player's own faction can use is listed, and only what the world maps hold a place for.
    /// </summary>
    /// <summary>The text of a pill with the icon the game shows for the item in front of it (just the text where the client has no icon).</summary>
    private static object GatherPillContent(Aion2GatherItem item, string language)
    {
        string name = item.NameIn(language);
        if (Aion2Gather.Icon(item.Key) is not { } icon)
        {
            return name;
        }

        var image = new Image { Source = icon, Width = 20, Height = 20, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(image);
        row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private void BuildGatherPage()
    {
        GatherCards.Children.Clear();
        var loc = LocalizationManager.Instance;
        string? faction = Aion2Gather.OwnFaction();
        GatherFactionNote.Text = faction is null ? loc["Settings.Gather.FactionUnknown"] : "";
        GatherFactionNote.Visibility = faction is null ? Visibility.Visible : Visibility.Collapsed;
        var card = new Border { Padding = new Thickness(12, 4, 12, 4) };
        card.SetResourceReference(FrameworkElement.StyleProperty, "SettingsCard");
        var lines = new StackPanel();
        foreach (string kind in Aion2Gather.Kinds)
        {
            var items = Aion2Gather.Items().Where(i => i.Kind == kind && i.Count > 0 && i.IsFor(faction)).ToList();
            if (items.Count == 0)
            {
                continue;
            }

            var line = new Grid { Margin = new Thickness(0, 8, 0, 8) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var title = new StackPanel { Orientation = Orientation.Horizontal };
            if (Aion2Gather.IconOfKind(kind) is { } kindIcon)
            {
                var kindImage = new Image { Source = kindIcon, Width = 22, Height = 22, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(kindImage, BitmapScalingMode.HighQuality);
                title.Children.Add(kindImage);
            }
            else
            {
                title.Children.Add(new System.Windows.Shapes.Polygon
                {
                    Points = new PointCollection { new Point(6, 0), new Point(12, 7), new Point(6, 14), new Point(0, 7) },
                    Fill = new SolidColorBrush(PetMapPalette.OfGather(kind)), Stroke = Brushes.Black, StrokeThickness = 1,
                    Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center, Width = 12, Height = 14,
                });
            }

            var heading = new TextBlock { Text = loc["Settings.PetMap.Gather." + kind], FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 92 };
            title.Children.Add(heading);
            var count = new TextBlock { FontSize = 11, Margin = new Thickness(0, 0, 0, 0) };
            count.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextSubtle");
            var all = new Button { Padding = new Thickness(0), Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, FontSize = 11, Cursor = Cursors.Hand };
            all.SetResourceReference(FrameworkElement.StyleProperty, "GatherLink");
            var left = new StackPanel();
            left.Children.Add(title);
            left.Children.Add(count);
            left.Children.Add(all);

            var wrap = new WrapPanel();
            Grid.SetColumn(wrap, 1);
            var pills = new List<(System.Windows.Controls.Primitives.ToggleButton Pill, string Key)>();
            void Refresh()
            {
                int on = pills.Count(p => _gatherPicked.Contains(p.Key));
                count.Text = $"{on} / {pills.Count}";
                all.Content = on < pills.Count ? loc["Settings.PetMap.AllOn"] : loc["Settings.PetMap.AllOff"];
            }

            foreach (var item in items)
            {
                string key = item.Key;
                var pill = new System.Windows.Controls.Primitives.ToggleButton
                {
                    Content = GatherPillContent(item, loc.Language), IsChecked = _gatherPicked.Contains(key),
                    ToolTip = string.Format(loc["Settings.Gather.Places"], faction == "Elyos" ? item.Elyos : faction == "Asmodian" ? item.Asmodian : item.Count),
                };
                pill.SetResourceReference(FrameworkElement.StyleProperty, "GatherPill");
                pill.Checked += (_, _) => { _gatherPicked.Add(key); Refresh(); };
                pill.Unchecked += (_, _) => { _gatherPicked.Remove(key); Refresh(); };
                pills.Add((pill, key));
                wrap.Children.Add(pill);
            }

            all.Click += (_, _) =>
            {
                bool turnOn = pills.Any(p => !_gatherPicked.Contains(p.Key));
                foreach (var (pill, _) in pills)
                {
                    pill.IsChecked = turnOn; // fires Checked/Unchecked, which keeps the set and the counter
                }
            };
            Refresh();

            line.Children.Add(left);
            line.Children.Add(wrap);
            if (lines.Children.Count > 0)
            {
                var rule = new Border { Height = 1, BorderThickness = new Thickness(0, 1, 0, 0) };
                rule.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
                lines.Children.Add(rule);
            }

            lines.Children.Add(line);
        }

        card.Child = lines;
        GatherCards.Children.Add(card);
    }

    private IEnumerable<(int PetId, string Name)> PetsOfSpecies(string species) => Aion2Pets.MapPetsOf(species, LocalizationManager.Instance.Language);

    private bool IsMax(int petId) => _petLevels.TryGetValue(petId, out int level) && level >= Aion2Pets.TopLevel;

    /// <summary>Counts the pets that are on: those at the top level do not count; pets without a monster on a map are always on (the shop shows them).</summary>
    private (int On, int All) PetCounts(string? species)
    {
        var pets = (species is null ? Aion2Pets.Species.SelectMany(PetsOfSpecies) : PetsOfSpecies(species)).ToList();
        return (pets.Count(p => (_petPicked.Contains(p.PetId) || !Aion2Pets.HasSpawn(p.PetId)) && !IsMax(p.PetId)), pets.Count);
    }

    private void BuildPetSpecies()
    {
        PetSpeciesList.Children.Clear();
        foreach (string species in Aion2Pets.Species.Where(sp => PetsOfSpecies(sp).Any()))
        {
            var (on, all) = PetCounts(species);
            bool selected = species == _petSpecies;
            var name = new TextBlock { Text = species, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            name.SetResourceReference(TextBlock.ForegroundProperty, selected ? "Brush.Accent" : "Brush.Text");
            // three numbers: pets on / pets in the species / pets at the top level (blue, "Max")
            int maxCount = PetsOfSpecies(species).Count(p => IsMax(p.PetId));
            var counts = new TextBlock { FontSize = 11 };
            var onRun = new Run(on.ToString());
            onRun.SetResourceReference(TextElement.ForegroundProperty, on > 0 ? "Brush.Accent" : "Brush.TextSubtle");
            var allRun = new Run("/" + all);
            allRun.SetResourceReference(TextElement.ForegroundProperty, "Brush.TextSubtle");
            var maxRun = new Run("/" + maxCount) { Foreground = new SolidColorBrush(Color.FromRgb(0x4D, 0x9B, 0xFF)) };
            counts.Inlines.Add(onRun);
            counts.Inlines.Add(allRun);
            counts.Inlines.Add(maxRun);
            var badge = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(7, 1, 7, 1), VerticalAlignment = VerticalAlignment.Center,
                Child = counts, ToolTip = string.Format(LocalizationManager.Instance["Settings.PetMap.BadgeTip"], on, all, maxCount) };
            badge.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
            var row = new DockPanel { LastChildFill = false };
            DockPanel.SetDock(badge, Dock.Right);
            row.Children.Add(badge);
            row.Children.Add(name);
            var item = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 7, 8, 7), Margin = new Thickness(0, 0, 0, 3), Cursor = Cursors.Hand, Child = row,
                BorderThickness = new Thickness(1), Background = Brushes.Transparent };
            if (selected)
            {
                item.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
                item.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
            }
            else
            {
                item.BorderBrush = Brushes.Transparent;
            }

            string chosen = species;
            item.MouseLeftButtonDown += (_, _) =>
            {
                _petSpecies = chosen;
                BuildPetSpecies();
                BuildPetRows();
            };
            PetSpeciesList.Children.Add(item);
        }

        var total = PetCounts(null);
        PetTotalText.Text = string.Format(LocalizationManager.Instance["Settings.PetMap.Total"], total.On, total.All);
    }

    private List<(int PetId, string Name)>? _petRowsTest;

    /// <summary>For layout checks (render-settings): lists the pets with the longest names of every species instead of the chosen species.</summary>
    internal void ShowLongestPetNames(int count)
    {
        _petRowsTest = Aion2Pets.Species.SelectMany(PetsOfSpecies).OrderByDescending(p => p.Name.Length).Take(count).ToList();
        foreach (var (id, _) in _petRowsTest.Where((_, i) => i % 2 == 0))
        {
            _petPicked.Add(id);
        }

        BuildPetRows();
    }

    private void BuildPetRows()
    {
        PetRows.Children.Clear();
        string filter = PetSearchBox.Text.Trim();
        // a search looks through every species, otherwise the chosen one is shown
        var pets = (_petRowsTest ?? (filter.Length > 0 ? Aion2Pets.Species.SelectMany(PetsOfSpecies) : PetsOfSpecies(_petSpecies)))
            .Where(p => filter.Length == 0 || p.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
        foreach ((int petId, string petName) in pets)
        {
            bool max = IsMax(petId);
            bool noMonster = !Aion2Pets.HasSpawn(petId); // only the shop has these pets: no switch
            var row = new Grid { Margin = new Thickness(0, 2, 18, 2), Opacity = max ? 0.45 : 1.0 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = new TextBlock { Text = petName, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) }; // a long name wraps onto a second line instead of being cut off
            name.SetResourceReference(TextBlock.ForegroundProperty, !max && (noMonster || _petPicked.Contains(petId)) ? "Brush.Text" : "Brush.TextSubtle");
            var maxText = new TextBlock { Text = max ? LocalizationManager.Instance["Settings.PetMap.Max"] : noMonster ? LocalizationManager.Instance["Settings.PetMap.NoMonster"] : "", Margin = new Thickness(0, 0, 8, 0), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            maxText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            var toggle = new CheckBox { IsChecked = !max && !noMonster && _petPicked.Contains(petId), IsEnabled = !max, VerticalAlignment = VerticalAlignment.Center, Visibility = noMonster ? Visibility.Hidden : Visibility.Visible };
            int id = petId;
            toggle.Click += (_, _) =>
            {
                if (toggle.IsChecked == true)
                {
                    _petPicked.Add(id);
                }
                else
                {
                    _petPicked.Remove(id);
                }

                name.SetResourceReference(TextBlock.ForegroundProperty, toggle.IsChecked == true ? "Brush.Text" : "Brush.TextSubtle");
                BuildPetSpecies();
            };
            Grid.SetColumn(maxText, 1);
            Grid.SetColumn(toggle, 2);
            row.Children.Add(name);
            row.Children.Add(maxText);
            row.Children.Add(toggle);
            PetRows.Children.Add(row);
        }
    }

    private void OnPetSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (PetRows is not null)
        {
            BuildPetRows();
        }
    }

    private void OnPetAllOn(object sender, RoutedEventArgs e) => SetVisiblePets(true);

    private void OnPetAllOff(object sender, RoutedEventArgs e) => SetVisiblePets(false);

    /// <summary>"All on / all off" works on the pets in the list: the chosen species, or the search result. Pets at the top level are left alone.</summary>
    private void SetVisiblePets(bool on)
    {
        string filter = PetSearchBox.Text.Trim();
        var pets = (filter.Length > 0 ? Aion2Pets.Species.SelectMany(PetsOfSpecies) : PetsOfSpecies(_petSpecies))
            .Where(p => filter.Length == 0 || p.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase));
        foreach ((int petId, _) in pets.Where(p => !IsMax(p.PetId) && Aion2Pets.HasSpawn(p.PetId)))
        {
            if (on)
            {
                _petPicked.Add(petId);
            }
            else
            {
                _petPicked.Remove(petId);
            }
        }

        BuildPetSpecies();
        BuildPetRows();
    }

    // ---- Region tab of "Shown pets": information only (which pets live where, and how far the player's own pets are); nothing is switched here ----
    private string? _petRegionKey;
    private readonly HashSet<string> _petRegionClosed = new();

    private void OnPetTabClick(object sender, RoutedEventArgs e)
    {
        bool region = sender == PetTabRegion, rare = sender == PetTabRare;
        PetTabType.IsChecked = !region && !rare;
        PetTabRegion.IsChecked = region;
        PetTabRare.IsChecked = rare;
        PetTypePanel.Visibility = region || rare ? Visibility.Collapsed : Visibility.Visible;
        PetRegionPanel.Visibility = region ? Visibility.Visible : Visibility.Collapsed;
        PetRarePanel.Visibility = rare ? Visibility.Visible : Visibility.Collapsed;
        if (rare)
        {
            ShowPetRare();
        }
    }

    /// <summary>For layout checks (render-settings): opens the Region tab.</summary>
    internal void ShowPetRegionTab(string? onlyGroup = null)
    {
        OnPetTabClick(PetTabRegion, new RoutedEventArgs());
        if (onlyGroup is { Length: > 0 } && onlyGroup != "1")
        {
            // only that group open (e.g. "instances"), the others folded
            foreach (var g in Aion2PetRegions.Groups.Where(g => g.Id != onlyGroup))
            {
                _petRegionClosed.Add(g.Id);
            }

            BuildPetRegionTree();
            PetRegionPanel.Height = 7000; // layout check: the whole list without scrolling
        }
    }

    /// <summary>For layout checks (render-settings): opens the Rare tab, with the first line whose key starts with <paramref name="pick"/> chosen.</summary>
    internal void ShowPetRareTab(string? pick = null)
    {
        OnPetTabClick(PetTabRare, new RoutedEventArgs());
        PickPetRare(pick);
    }

    /// <summary>The name of a map group: the interface text of the three maps that have one, else the map's own name from maps.json (a map the server added needs no text).</summary>
    private static string RegionGroupName(string id)
    {
        var loc = LocalizationManager.Instance;
        if (id == "instances")
        {
            return loc["Settings.PetRare.Group.instances"];
        }

        string key = "Settings.PetRegion.Group." + id;
        string text = loc[key];
        return text != key ? text : Aion2Maps.All.FirstOrDefault(m => m.Key == id)?.NameIn(loc.Language) ?? id;
    }

    /// <summary>Alphabetical order of the region names by the rules of the interface language (ä, é or ё sort differently per language).</summary>
    private static StringComparer RegionNameComparer(string language)
    {
        try
        {
            return StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo(language), ignoreCase: true);
        }
        catch (System.Globalization.CultureNotFoundException)
        {
            return StringComparer.CurrentCultureIgnoreCase;
        }
    }

    private void BuildPetRegionTree()
    {
        PetRegionTree.Children.Clear();
        var loc = LocalizationManager.Instance;
        var groups = Aion2PetRegions.Groups;
        // a region is told apart by its group too: "Events" (and the unnamed rest) exist once per map, with the same key
        _petRegionKey ??= groups.Where(g => g.Regions.Count > 0).Select(g => g.Id + "/" + g.Regions[0].Key).FirstOrDefault();
        foreach (var group in groups)
        {
            bool closed = _petRegionClosed.Contains(group.Id);
            var arrow = new TextBlock { Text = closed ? "\u25B8" : "\u25BE", FontSize = 10, Width = 14, VerticalAlignment = VerticalAlignment.Center };
            arrow.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextSubtle");
            var title = new TextBlock { Text = RegionGroupName(group.Id), FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            title.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 7, 0, 5), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            head.Children.Add(arrow);
            head.Children.Add(title);
            string groupId = group.Id;
            head.MouseLeftButtonDown += (_, _) =>
            {
                if (!_petRegionClosed.Remove(groupId))
                {
                    _petRegionClosed.Add(groupId);
                }

                BuildPetRegionTree();
            };
            PetRegionTree.Children.Add(head);
            if (closed)
            {
                continue;
            }

            foreach (var region in group.Regions.OrderBy(r => r.NameIn(loc.Language), RegionNameComparer(loc.Language)))
            {
                bool selected = group.Id + "/" + region.Key == _petRegionKey;
                int maxCount = region.Pets.Count(IsMax);
                var name = new TextBlock { Text = region.NameIn(loc.Language), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal };
                name.SetResourceReference(TextBlock.ForegroundProperty, selected ? "Brush.Accent" : "Brush.Text");
                // pets in the region / of them at the top level (blue), the same two numbers as the badges of the Type tab
                var counts = new TextBlock { FontSize = 11 };
                var all = new Run(region.Pets.Count.ToString());
                all.SetResourceReference(TextElement.ForegroundProperty, "Brush.TextSubtle");
                var max = new Run("/" + maxCount) { Foreground = new SolidColorBrush(Color.FromRgb(0x4D, 0x9B, 0xFF)) };
                counts.Inlines.Add(all);
                counts.Inlines.Add(max);
                var badge = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(7, 1, 7, 1), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                    Child = counts, ToolTip = string.Format(loc["Settings.PetRegion.BadgeTip"], region.Pets.Count, maxCount) };
                badge.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
                var row = new DockPanel { LastChildFill = true };
                DockPanel.SetDock(badge, Dock.Right);
                row.Children.Add(badge);
                row.Children.Add(name);
                var item = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(14, 0, 0, 2), Cursor = Cursors.Hand, Child = row,
                    BorderThickness = new Thickness(1), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent };
                if (selected)
                {
                    item.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
                    item.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
                }

                string key = group.Id + "/" + region.Key;
                item.MouseLeftButtonDown += (_, _) =>
                {
                    _petRegionKey = key;
                    PetRegionSearchBox.Text = "";
                    BuildPetRegionTree();
                    BuildPetRegionRows();
                };
                PetRegionTree.Children.Add(item);
            }
        }
    }

    /// <summary>"Level 2 (26 / 75)", "Level 3 (max)", or a dash for a pet the player does not have.</summary>
    private string PetLevelText(int petId)
    {
        var loc = LocalizationManager.Instance;
        if (!_petLevels.TryGetValue(petId, out int level))
        {
            return "\u2013";
        }

        return level >= Aion2Pets.TopLevel
            ? string.Format(loc["Settings.PetRegion.LevelMax"], level)
            : string.Format(loc["Settings.PetRegion.Level"], level, _petProgress.GetValueOrDefault(petId), Aion2Pets.ProgressNeeded(level));
    }

    private void BuildPetRegionRows()
    {
        if (PetRegionRows is null)
        {
            return;
        }

        PetRegionRows.Children.Clear();
        var loc = LocalizationManager.Instance;
        string filter = PetRegionSearchBox.Text.Trim();
        // a search looks through every region, otherwise the chosen one is shown
        var regions = Aion2PetRegions.Groups.SelectMany(g => g.Regions.Select(r => (Key: g.Id + "/" + r.Key, Region: r)));
        var ids = (filter.Length > 0 ? regions : regions.Where(r => r.Key == _petRegionKey)).SelectMany(r => r.Region.Pets).Distinct();
        var pets = ids.Select(id => (Id: id, Name: Aion2Pets.PetName(id, loc.Language) ?? $"#{id}"))
            .Where(p => filter.Length == 0 || p.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase);
        foreach (var (id, petName) in pets)
        {
            bool max = IsMax(id);
            var row = new Grid { Margin = new Thickness(0, 2, 18, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = new TextBlock { Text = petName, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            var level = new TextBlock { Text = PetLevelText(id), VerticalAlignment = VerticalAlignment.Center };
            if (max)
            {
                level.Foreground = new SolidColorBrush(Color.FromRgb(0x4D, 0x9B, 0xFF));
            }
            else
            {
                level.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextSubtle");
            }

            Grid.SetColumn(level, 1);
            row.Children.Add(name);
            row.Children.Add(level);
            PetRegionRows.Children.Add(row);
        }
    }

    private void OnPetRegionSearchChanged(object sender, TextChangedEventArgs e) => BuildPetRegionRows();
}
