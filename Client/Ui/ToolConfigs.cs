using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Schedule;

namespace AionDPS.Ui;

/// <summary>
/// The "Configuration" tab of the tool pages of the new interface: what used to sit in the settings window, next to the tool it belongs to. Every control writes the
/// settings at once (see <see cref="ConfigControls"/>).
/// </summary>
public static class ToolConfigs
{
    private static UIElement Page(params UIElement[] cards)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        foreach (UIElement card in cards)
        {
            stack.Children.Add(card);
        }

        return stack;
    }

    private static TextBlock Muted(string text, double size = 11)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
        return block;
    }

    private static CheckBox Box(bool on, Action<bool> set)
    {
        CheckBox box = ConfigControls.SwitchBox(on);
        box.Margin = new Thickness(0, 0, 12, 0);
        box.Click += (_, _) => set(box.IsChecked == true);
        return box;
    }

    // ───────────────────────────── timetable ─────────────────────────────

    /// <summary>Notification, lead time and one row per event: on the overlay, sound, volume, a button to try it.</summary>
    /// <summary>The timetable page; <paramref name="events"/> only: just the list of events with their switches (the gear of the timetable overlay).</summary>
    public static UIElement Timetable(Action<MeterSettings> applied, bool events = false)
    {
        var loc = LocalizationManager.Instance;
        var c = new ConfigControls(applied);
        MeterSettings now = MeterSettings.Load();
        string language = loc.Language;

        var top = ConfigControls.Card(loc["Settings.Nav.Timetable"],
            c.Slider(loc["Settings.Timetable.Lookahead"].TrimEnd(':'), null, 0, 60, 5, s => s.TimetableLookaheadMinutes, (s, v) => s.TimetableLookaheadMinutes = v, v => string.Format(loc["Settings.Timetable.LookaheadValue"], v)),
            c.Switch(loc["Settings.Timetable.Notify"], null, s => s.TimetableNotify, (s, v) => s.TimetableNotify = v),
            c.Slider(loc["Settings.Timetable.SoundMinutes"], null, 0, 60, 1, s => s.TimetableSoundMinutes, (s, v) => s.TimetableSoundMinutes = v, v => string.Format(loc["Settings.Timetable.LookaheadValue"], v)));

        var rows = new StackPanel();
        rows.Children.Add(ConfigControls.Note(loc["Settings.Timetable.Events.Hint"], 0));
        // the two switches in front of every event: what each one is
        var heads = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (string key in new[] { "Settings.Timetable.ColShow", "Settings.Timetable.ColSpeak" })
        {
            var head = new TextBlock { Text = loc[key], Width = 62, FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis };
            head.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            heads.Children.Add(head);
        }

        rows.Children.Add(ConfigControls.ListRow(heads, new TextBlock()));
        foreach (ScheduledEvent scheduled in EventSchedule.Events.OrderBy(e => e.Always))
        {
            string id = scheduled.Id;
            TimetableEventSetting state = now.TimetableEvents.GetValueOrDefault(id) ?? new TimetableEventSetting();
            var show = Box(state.Show, on => c.Change(s => Event(s, id).Show = on));
            show.ToolTip = loc["Settings.Timetable.ShowEvent"];
            var speak = Box(state.Speak, on => c.Change(s => Event(s, id).Speak = on));
            speak.ToolTip = loc["Settings.Timetable.SpeakEvent"];
            var both = new StackPanel { Orientation = Orientation.Horizontal };
            both.Children.Add(show);
            both.Children.Add(speak);
            var name = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, MinWidth = 150, Margin = new Thickness(0, 0, 8, 0) };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            name.Inlines.Add(new System.Windows.Documents.Run(scheduled.NameIn(language)));
            if (scheduled.Players is { Length: > 0 } players)
            {
                name.Inlines.Add(new System.Windows.Documents.LineBreak());
                var count = new System.Windows.Documents.Run(players) { FontSize = 11 };
                count.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Brush.TextMuted");
                name.Inlines.Add(count);
            }

            if (scheduled.Always)
            {
                // no start time: nothing to remind of
                var why = Muted(loc["Settings.Timetable.AlwaysTip"]);
                why.Margin = new Thickness(0, 0, 0, 0);
                rows.Children.Add(ConfigControls.ListRow(both, name, (why, 200)));
                continue;
            }

            var (sound, volume, test) = c.SoundControls(state.Sound, state.Volume, v => c.Change(s => Event(s, id).Sound = v), v => c.Change(s => Event(s, id).Volume = v));
            rows.Children.Add(ConfigControls.ListRow(both, name, (sound, 150), (volume, 100), (test, 0)));
        }

        var eventCard = ConfigControls.Card(loc["Settings.Timetable.Events"], rows);
        return events ? Page(eventCard) : Page(top, eventCard);
    }

    private static TimetableEventSetting Event(MeterSettings s, string id)
    {
        if (!s.TimetableEvents.TryGetValue(id, out var state))
        {
            s.TimetableEvents[id] = state = new TimetableEventSetting();
        }

        return state;
    }

    // ───────────────────────────── world boss ─────────────────────────────

    /// <summary>The master switch of the sounds and, per map, one row per boss: on the overlay with its sound, volume and a button to try it.</summary>
    public static UIElement Boss(Action<MeterSettings> applied)
    {
        var loc = LocalizationManager.Instance;
        var c = new ConfigControls(applied);
        MeterSettings now = MeterSettings.Load();
        string language = loc.Language;
        var top = ConfigControls.Card(loc["Settings.Nav.Boss"],
            c.Switch(loc["Settings.Boss.Notify"], null, s => s.BossNotify, (s, v) => s.BossNotify = v),
            c.Slider(loc["Settings.Boss.Lead"], null, 0, 15, 1, s => Math.Clamp(s.BossLeadMinutes, 0, 15), (s, v) => s.BossLeadMinutes = v, v => v == 0 ? loc["Settings.Boss.LeadNone"] : string.Format(loc["Settings.Timetable.LookaheadValue"], v)),
            ConfigControls.Note(loc["Settings.Boss.Hint"]));

        var cards = new List<UIElement> { top };
        foreach (var map in Aion2FieldBosses.Maps)
        {
            var body = new StackPanel();
            var count = Muted("");
            Action showCount = () =>
            {
                MeterSettings s = MeterSettings.Load();
                count.Text = string.Format(loc["Settings.Boss.Count"], map.Bosses.Count(b => s.BossAlerts.TryGetValue(b.Npc.ToString(), out var a) && a.Enabled), map.Bosses.Count);
            };
            foreach (var boss in map.Bosses)
            {
                string key = boss.Npc.ToString();
                BossAlertSetting alert = now.BossAlerts.GetValueOrDefault(key) ?? new BossAlertSetting();
                var on = Box(alert.Enabled, v => { c.Change(s => Alert(s, key).Enabled = v); showCount(); });
                var name = new TextBlock { Text = Aion2FieldBosses.DisplayName(map, boss, language), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
                var (sound, volume, test) = c.SoundControls(alert.Sound, alert.Volume, v => c.Change(s => Alert(s, key).Sound = v), v => c.Change(s => Alert(s, key).Volume = v));
                body.Children.Add(ConfigControls.ListRow(on, name, (sound, 150), (volume, 100), (test, 0)));
            }

            showCount();
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(count, Dock.Right);
            header.Children.Add(count);
            header.Children.Add(new TextBlock { Text = map.NameIn(language), FontWeight = FontWeights.SemiBold });
            cards.Add(ConfigControls.Card("", header, body));
        }

        return Page(cards.ToArray());
    }

    private static BossAlertSetting Alert(MeterSettings s, string key)
    {
        if (!s.BossAlerts.TryGetValue(key, out var alert))
        {
            s.BossAlerts[key] = alert = new BossAlertSetting();
        }

        return alert;
    }

    // ───────────────────────────── boss fight ─────────────────────────────

    /// <summary>Boss cast (which casts, how many, other monsters), the target of the target, and the speech output.</summary>
    /// <summary>The combat page; <paramref name="part"/> "cast" is the boss cast bar's part (its cards and the voice), "target" the target of the target's; null is all of it.</summary>
    public static UIElement Combat(Action<MeterSettings> applied, string? part = null)
    {
        var loc = LocalizationManager.Instance;
        var c = new ConfigControls(applied);
        var cast = ConfigControls.Card(loc["Settings.Combat.CardBossCast"],
            c.Choice(loc["Settings.Combat.CastFilter"], null, new[] { ("all", loc["Settings.Combat.Filter.All"]), ("area", loc["Settings.Combat.Filter.Area"]), ("you", loc["Settings.Combat.Filter.You"]) }, s => s.CombatCastFilter, (s, v) => s.CombatCastFilter = v, 260),
            c.Choice(loc["Settings.Combat.MaxCasts"], null, new[] { ("1", "1"), ("2", "2"), ("3", "3") }, s => s.CombatMaxCasts.ToString(), (s, v) => s.CombatMaxCasts = int.Parse(v), 80),
            c.Switch(loc["Settings.Combat.AllMonsters"], null, s => s.CombatCastsOfAllMonsters, (s, v) => s.CombatCastsOfAllMonsters = v),
            ConfigControls.Note(loc["Settings.Combat.CastHint"]),
            c.Switch(loc["Settings.Combat.LudraGuide"], null, s => s.CombatLudraGuide, (s, v) => s.CombatLudraGuide = v),
            ConfigControls.Note(loc["Settings.Combat.LudraGuideHint"]));
        var target = ConfigControls.Card(loc["Settings.Combat.Elements"],
            ConfigControls.Note(loc["Settings.Combat.TargetAlways"], 0),
            c.Switch(loc["Settings.Combat.TargetHpBar"], null, s => s.CombatHealerHpBar, (s, v) => s.CombatHealerHpBar = v),
            c.Switch(loc["Settings.Combat.TargetEffects"], null, s => s.CombatHealerEffects, (s, v) => s.CombatHealerEffects = v),
            ConfigControls.Note(loc["Settings.Combat.TargetHint2"]));
        var own = ConfigControls.Card(loc["Settings.OwnBars"], OwnBarRows(c));
        if (part == "own")
        {
            return Page(own);
        }

        if (part == "target")
        {
            return Page(target);
        }

        if (part == "cast")
        {
            return Page(cast); // the voice has its own place in the general settings (the overlay's window only points there)
        }

        var sel = new PlaceSelection();
        var places = (FrameworkElement)SpeechPlaces(c, sel);
        places.Margin = new Thickness(0, 0, 0, 12);
        var speech = Speech(c, sel);
        // the divider between the two blocks can be dragged; where it stands is kept in the settings
        double split = Math.Clamp(MeterSettings.Load().SpeechSplit, 0.2, 0.7);
        var both = new Grid();
        var leftColumn = new ColumnDefinition { Width = new GridLength(split, GridUnitType.Star), MinWidth = 230 };
        var rightColumn = new ColumnDefinition { Width = new GridLength(1 - split, GridUnitType.Star), MinWidth = 420 };
        both.ColumnDefinitions.Add(leftColumn);
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        both.ColumnDefinitions.Add(rightColumn);
        var grip = new FrameworkElementFactory(typeof(Border));
        grip.SetValue(Border.WidthProperty, 3.0);
        grip.SetValue(Border.CornerRadiusProperty, new CornerRadius(1.5));
        grip.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        grip.SetValue(Border.MarginProperty, new Thickness(0, 8, 0, 20));
        grip.SetResourceReference(Border.BackgroundProperty, "Brush.Border");
        var splitter = new System.Windows.Controls.GridSplitter
        {
            Width = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            Cursor = System.Windows.Input.Cursors.SizeWE,
            Background = Brushes.Transparent,
            ToolTip = loc["Settings.Speech.SplitTip"],
            Template = new ControlTemplate(typeof(System.Windows.Controls.GridSplitter)) { VisualTree = grip },
        };
        splitter.DragCompleted += (_, _) =>
        {
            double total = leftColumn.ActualWidth + rightColumn.ActualWidth;
            if (total > 0)
            {
                double share = Math.Clamp(leftColumn.ActualWidth / total, 0.2, 0.7);
                c.Change(s => s.SpeechSplit = share);
            }
        };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(speech, 2);
        both.Children.Add(places);
        both.Children.Add(splitter);
        both.Children.Add(speech);
        return Page(cast, target, own, both);
    }

    /// <summary>The own bars in the order the overlay shows them, each with two arrows that move it and its switch.</summary>
    private static StackPanel OwnBarRows(ConfigControls c)
    {
        var loc = LocalizationManager.Instance;
        var rows = new StackPanel();
        void Fill()
        {
            rows.Children.Clear();
            MeterSettings now = MeterSettings.Load();
            List<string> order = OwnBarsView.OrderOf(now);
            for (int i = 0; i < order.Count; i++)
            {
                string id = order[i];
                Button Arrow(string sign, string tip, int by, bool possible)
                {
                    var button = new Button
                    {
                        Content = new TextBlock { Text = sign, FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 10 }, Width = 28, Height = 24, Padding = new Thickness(0),
                        Margin = new Thickness(0, 0, 4, 0), ToolTip = loc[tip], IsEnabled = possible, Opacity = possible ? 1 : 0.35, VerticalAlignment = VerticalAlignment.Center,
                    };
                    button.Click += (_, _) =>
                    {
                        c.Change(s => OwnBarsView.Move(s, id, by));
                        Fill();
                    };
                    return button;
                }

                CheckBox box = ConfigControls.SwitchBox(id switch { "hp" => now.OwnBarsHp, "mp" => now.OwnBarsMp, _ => now.OwnBarsStamina });
                box.Margin = new Thickness(10, 0, 0, 0);
                box.Click += (_, _) => c.Change(s =>
                {
                    bool on = box.IsChecked == true;
                    switch (id)
                    {
                        case "hp": s.OwnBarsHp = on; break;
                        case "mp": s.OwnBarsMp = on; break;
                        default: s.OwnBarsStamina = on; break;
                    }
                });
                var controls = new StackPanel { Orientation = Orientation.Horizontal };
                controls.Children.Add(Arrow("\u25B2", "Settings.OwnBars.Up", -1, i > 0));
                controls.Children.Add(Arrow("\u25BC", "Settings.OwnBars.Down", 1, i < order.Count - 1));
                controls.Children.Add(box);
                rows.Children.Add(ConfigControls.Line(loc[id switch { "hp" => "Settings.OwnBars.Hp", "mp" => "Settings.OwnBars.Mp", _ => "Settings.OwnBars.Stamina" }], null, controls));
            }
        }

        Fill();
        return rows;
    }

    /// <summary>The enemy alert (Abyss): when an enemy comes near or targets you, the volume, and a button for each sound.</summary>
    public static UIElement PvpAlerts(Action<MeterSettings> applied)
    {
        var c = new ConfigControls(applied);
        var loc = LocalizationManager.Instance;
        var near = new Button { Content = "\u25B6 1", Width = 40, Height = 26, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 0) };
        near.Click += (_, _) => NotifySounds.PlayPvpNear(MeterSettings.Load().PvpAlertVolume);
        var targeted = new Button { Content = "\u25B6 2", Width = 40, Height = 26, Padding = new Thickness(0) };
        targeted.Click += (_, _) => NotifySounds.PlayPvpTargeted(MeterSettings.Load().PvpAlertVolume);
        var tests = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        tests.Children.Add(near);
        tests.Children.Add(targeted);
        return Page(ConfigControls.Card(loc["Settings.PvpAlerts.Title"],
            c.Switch(loc["Settings.PvpAlertNear"], null, s => s.PvpAlertNear, (s, v) => s.PvpAlertNear = v),
            c.Switch(loc["Settings.PvpAlertTargeted"], null, s => s.PvpAlertTargeted, (s, v) => s.PvpAlertTargeted = v),
            c.Slider(loc["Settings.PvpAlertVolume"].TrimEnd(':'), null, 0, 100, 5, s => Math.Clamp(s.PvpAlertVolume, 0, 100), (s, v) => s.PvpAlertVolume = v, v => v + " %"),
            tests,
            ConfigControls.Note(loc["Settings.PvpAlerts.Hint"])));
    }

    private static readonly CastSpeech SampleSpeech = new();

    /// <summary>The play button of a volume row: a sample announcement of that kind at the slider's volume as it stands now (the kind's own switch does not matter, the volume is what is tried).</summary>
    private static void PlaySpeechSample(string kind, double volume)
    {
        var loc = LocalizationManager.Instance;
        MeterSettings s = MeterSettings.Load();
        s.SpeechOnYou = s.SpeechOnAll = s.SpeechLethalYou = s.SpeechLethalAll = true;
        bool lethal = kind.Contains("Lethal");
        bool atYou = kind.EndsWith("You");
        string skill = loc[lethal ? "Speech.SampleDeath" : "Speech.SampleIce"];
        string? say = CastSpeech.Sentence(s, skill, atYou, !atYou, lethal, CastSpeech.WordsLanguage(s));
        if (say is not null)
        {
            SampleSpeech.Speak(say, s.SpeechVoiceId, volume, AudioOutput.DeviceId);
        }
    }

    /// <summary>The place whose announcements the voice block shows and changes: "" = the general settings, else an instance key.</summary>
    private sealed class PlaceSelection
    {
        public string Key = "";
        public event Action? Changed;
        public event Action? Edited;
        public void Select(string key)
        {
            Key = key;
            Changed?.Invoke();
        }

        public void NoteEdited() => Edited?.Invoke();
    }

    /// <summary>The left block: the places to pick, "all places" (the general settings) first, then the instances that are played; one that has announcements of its own shows it in gold.</summary>
    private static UIElement SpeechPlaces(ConfigControls c, PlaceSelection sel)
    {
        var loc = LocalizationManager.Instance;
        var places = new List<(string Key, string Text, string Boss)> { ("", loc["Settings.Speech.Everywhere"], "") };
        places.AddRange(Aion2.Protocol.Aion2Zones.InstanceChoices(loc.Language));

        var list = new StackPanel();
        var rows = new Dictionary<string, (Border Row, TextBlock State)>();
        void Refresh()
        {
            var own = MeterSettings.Load().SpeechPlaces;
            foreach (var (k, (row, state)) in rows)
            {
                row.SetResourceReference(Border.BackgroundProperty, k == sel.Key ? "Brush.ControlHoverStrong" : "Brush.Panel");
                state.Text = k.Length > 0 && own.ContainsKey(k) ? loc["Settings.Speech.OwnMark"] : "";
            }
        }

        foreach (var (key, text, boss) in places)
        {
            var name = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontWeight = key.Length == 0 ? FontWeights.SemiBold : FontWeights.Normal };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            UIElement nameBlock = name;
            if (boss.Length > 0)
            {
                // the boss the instance is known for, under its name
                var star = new TextBlock { Text = boss, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
                star.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
                var two = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                two.Children.Add(name);
                two.Children.Add(star);
                nameBlock = two;
            }

            var state = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            state.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
            var line = new DockPanel();
            DockPanel.SetDock(state, Dock.Right);
            line.Children.Add(state);
            line.Children.Add(nameBlock);
            var row = new Border { Child = line, Padding = new Thickness(10, 5, 10, 5), CornerRadius = new CornerRadius(4), Cursor = System.Windows.Input.Cursors.Hand };
            string k = key;
            row.MouseLeftButtonDown += (_, _) => sel.Select(k);
            rows[key] = (row, state);
            list.Children.Add(row);
        }

        sel.Changed += Refresh;
        sel.Edited += Refresh;
        Refresh();

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Height = 390 };
        var box = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(4), Child = scroll, Margin = new Thickness(0, 6, 0, 0) };
        box.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        return ConfigControls.Card(loc["Settings.Speech.PerPlaceTitle"], ConfigControls.Note(loc["Settings.Speech.PerPlaceHint"], 0), box);
    }

    private static UIElement Speech(ConfigControls c, PlaceSelection sel)
    {
        var loc = LocalizationManager.Instance;
        MeterSettings now = MeterSettings.Load();
        var voices = CastSpeech.Voices();
        var rows = new List<UIElement>
        {
            c.Switch(loc["Settings.Speech.Title"], loc["Settings.Speech.Hint"], s => s.SpeechOn, (s, v) => s.SpeechOn = v),
        };
        if (voices.Count == 0)
        {
            rows.Add(ConfigControls.Note(loc["Settings.Speech.NoVoices"]));
        }
        else
        {
            var languages = voices.Select(v => v.Language).Distinct().Select(l => (l, CastSpeech.LanguageName(l))).ToList();
            string own = loc.Language;
            string chosen = languages.Any(l => l.l == now.SpeechLanguage) ? now.SpeechLanguage : languages.FirstOrDefault(l => CastSpeech.TableLanguage(l.l) == own).l ?? languages[0].l;
            rows.Add(c.Choice(loc["Settings.Speech.Language"], null, languages.Select(l => (l.l, l.Item2)).ToList(), s => chosen, (s, v) => { s.SpeechLanguage = v; s.SpeechVoiceId = ""; }, 240));
            rows.Add(c.Choice(loc["Settings.Speech.Voice"], null, voices.Where(v => v.Language == chosen).Select(v => (v.Id, v.Name + " – " + loc[v.Female ? "Settings.Speech.Female" : "Settings.Speech.Male"])).ToList(), s => s.SpeechVoiceId, (s, v) => s.SpeechVoiceId = v, 300));
        }

        var content = new TextBlock { Text = loc["Settings.Speech.Content"], FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) };
        content.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        rows.Add(content);
        rows.Add(c.Switch(loc["Settings.Speech.SkillName"], null, s => s.SpeechSkillName, (s, v) => s.SpeechSkillName = v));
        (string Key, Func<PlaceSpeech, bool> On, Action<PlaceSpeech, bool> SetOn, Func<PlaceSpeech, int> Vol, Action<PlaceSpeech, int> SetVol)[] kinds =
        {
            ("Settings.Speech.OnYou", p => p.OnYou, (p, v) => p.OnYou = v, p => p.VolumeOnYou, (p, v) => p.VolumeOnYou = v),
            ("Settings.Speech.OnAll", p => p.OnAll, (p, v) => p.OnAll = v, p => p.VolumeOnAll, (p, v) => p.VolumeOnAll = v),
            ("Settings.Speech.LethalYou", p => p.LethalYou, (p, v) => p.LethalYou = v, p => p.VolumeLethalYou, (p, v) => p.VolumeLethalYou = v),
            ("Settings.Speech.LethalAll", p => p.LethalAll, (p, v) => p.LethalAll = v, p => p.VolumeLethalAll, (p, v) => p.VolumeLethalAll = v),
        };

        // the four kinds belong to the place picked on the left: they show and change its announcements (the general ones for "all places")
        PlaceSpeech Shown() => sel.Key.Length > 0 && MeterSettings.Load().SpeechPlaces.GetValueOrDefault(sel.Key) is { } own ? own : PlaceSpeech.Of(MeterSettings.Load());
        void Edit(Action<PlaceSpeech> change)
        {
            string key = sel.Key;
            c.Change(s =>
            {
                if (key.Length == 0)
                {
                    PlaceSpeech general = PlaceSpeech.Of(s);
                    change(general);
                    general.ApplyTo(s);
                }
                else
                {
                    if (!s.SpeechPlaces.TryGetValue(key, out PlaceSpeech? own))
                    {
                        s.SpeechPlaces[key] = own = PlaceSpeech.Of(s);
                    }

                    change(own);
                }
            });
            sel.NoteEdited();
        }

        var appliesTo = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) };
        appliesTo.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
        var kindRows = new StackPanel();
        var reset = new Button { Content = loc["Settings.Speech.ResetPlace"], Height = 28, Padding = new Thickness(14, 0, 14, 0), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        reset.Click += (_, _) =>
        {
            string key = sel.Key;
            c.Change(s => s.SpeechPlaces.Remove(key));
            sel.NoteEdited();
            sel.Select(key);
        };
        void BuildKinds()
        {
            kindRows.Children.Clear();
            string title = sel.Key.Length == 0 ? loc["Settings.Speech.Everywhere"] : Aion2.Protocol.Aion2Zones.InstanceChoices(loc.Language).FirstOrDefault(p => p.Key == sel.Key).Text ?? sel.Key;
            appliesTo.Text = string.Format(loc["Settings.Speech.AppliesTo"], title);
            reset.Visibility = sel.Key.Length > 0 && MeterSettings.Load().SpeechPlaces.ContainsKey(sel.Key) ? Visibility.Visible : Visibility.Collapsed;
            PlaceSpeech shown = Shown();
            foreach (var k in kinds)
            {
                var on = Box(k.On(shown), v => Edit(p => k.SetOn(p, v)));
                var name = new TextBlock { Text = loc[k.Key], TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
                var vol = c.SliderControl(0, 100, 5, k.Vol(shown), v => Edit(p => k.SetVol(p, v)), v => v + " %", 100);
                var slider = (Slider)vol.Children[0];
                var play = new Button { Content = "▶", Width = 28, Height = 26, Padding = new Thickness(0), Margin = new Thickness(8, 0, 0, 0), ToolTip = loc["Settings.Speech.PlayVolume"], IsEnabled = voices.Count > 0 };
                play.Click += (_, _) => PlaySpeechSample(k.Key, slider.Value / 100.0);
                kindRows.Children.Add(ConfigControls.ListRow(on, name, (vol, 205), (play, 0)));
            }
        }

        sel.Changed += BuildKinds;
        BuildKinds();
        rows.Add(appliesTo);
        rows.Add(kindRows);
        rows.Add(reset);

        rows.Add(ConfigControls.Note(loc["Settings.Speech.Note"]));
        return ConfigControls.Card(loc["Settings.Speech.Title"], rows.ToArray());
    }

    // ───────────────────────────── loot, network, stream ─────────────────────────────

    /// <summary>The stream overlay: what it shows and the port of its page.</summary>
    public static UIElement Stream(Action<MeterSettings> applied)
    {
        var loc = LocalizationManager.Instance;
        var c = new ConfigControls(applied);
        var port = new TextBox { Width = 80, Height = 26, MaxLength = 5, Text = MeterSettings.Load().StreamOverlayPort.ToString(), VerticalContentAlignment = VerticalAlignment.Center };
        port.LostFocus += (_, _) =>
        {
            int value = int.TryParse(port.Text, out int p) && p is >= 1024 and <= 65000 ? p : Streaming.StreamOverlayServer.DefaultPort;
            port.Text = value.ToString();
            c.Change(s => s.StreamOverlayPort = value);
        };
        var portRow = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
        var label = new TextBlock { Text = loc["Settings.Stream.Port"], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        portRow.Children.Add(label);
        portRow.Children.Add(port);
        portRow.Children.Add(new Border());
        return Page(ConfigControls.Card(loc["Settings.Nav.Stream"],
            c.Switch(loc["Settings.Stream.On"], null, s => s.StreamOverlayOn, (s, v) => s.StreamOverlayOn = v),
            c.Switch(loc["Settings.Stream.Network"], null, s => s.StreamOverlayNetwork, (s, v) => s.StreamOverlayNetwork = v),
            c.Switch(loc["Settings.Stream.Names"], null, s => s.StreamShowNames, (s, v) => s.StreamShowNames = v),
            portRow,
            ConfigControls.Note(loc["Settings.Stream.Hint"])));
    }

    // ───────────────────────────── pet map ─────────────────────────────

    /// <summary>The options of the pet map: radius, the guards, the width of the region list, the fallback of the pet farm.</summary>
    public static UIElement PetMap(Action<MeterSettings> applied)
    {
        var loc = LocalizationManager.Instance;
        var c = new ConfigControls(applied);
        return Page(ConfigControls.Card(loc["Settings.PetMap.CardMap"],
            c.Slider(loc["Settings.PetMap.Radius"], null, 50, 500, 10, s => s.PetMapRadius, (s, v) => s.PetMapRadius = v, v => string.Format(loc["Settings.PetMap.RadiusValue"], v)),
            c.Switch(loc["Settings.PetMap.Roads"], loc["Settings.PetMap.Roads.Tip"], s => s.PetMapRoads, (s, v) => s.PetMapRoads = v),
            c.Switch(loc["Settings.Gather.Guards"], loc["Settings.Gather.Guards.Tip"], s => s.ShowGuards, (s, v) => s.ShowGuards = v),
            c.Switch(loc["Settings.PetMap.ShopPets"], loc["Settings.PetMap.ShopPets.Tip"], s => s.ShowShopPets, (s, v) => s.ShowShopPets = v)));
    }
}
