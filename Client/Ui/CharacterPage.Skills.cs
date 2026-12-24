using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The skills page of the profile: the action bar with its rows of priority, the macro, and the active, passive and stigma skills with their stones. A switch chooses the skill preset.</summary>
public sealed partial class CharacterPage
{
    /// <summary>The slots in the order the game draws them.</summary>
    private static readonly int[] BarSlots = { 2, 3, 4, 5, 20, 21, 22, 23, 6, 7, 0, 1 };

    private const int BarRows = 4;

    /// <summary>The effects of a stigma come with these levels.</summary>
    private static readonly int[] StigmaLevels = { 5, 10, 15, 20 };

    /// <summary>The skill preset that is shown; 0 is the one active in the game.</summary>
    private int _preset;

    private FrameworkElement SkillsPage(Shown v)
    {
        IReadOnlyList<Aion2SkillEntry> all = PresetSkills(v, _preset);
        Aion2PresetInfo? preset = PresetOf(v);
        var state = new TextBlock();
        if (v.Presets.Count > 1 && preset is not null)
        {
            state = Text(preset.Active ? Loc("Profile.Preset.Active") : Say("Profile.Preset.Seen", preset.SeenAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)), "Brush.TextMuted", 12.5);
            state.Margin = new Thickness(12, 0, 0, 0);
        }

        Grid head = PageHead(Loc("Profile.Skills"), PresetSwitch(v), state);
        if (all.Count == 0)
        {
            return Below(-1, head, Message(Loc("Profile.Unknown")));
        }

        (List<Aion2SkillEntry> active, List<Aion2SkillEntry> passive, List<Aion2SkillEntry> stigma, List<Aion2SkillEntry> idle) = Kinds(all);
        var lists = new List<FrameworkElement>();
        void List(string title, List<Aion2SkillEntry> skills, List<Aion2SkillEntry>? quiet = null)
        {
            if (skills.Count > 0 || quiet is { Count: > 0 })
            {
                lists.Add(SkillList(v, all, title, skills, quiet));
            }
        }

        List("Profile.Active", active);
        List("Profile.Passive", passive);
        List("Profile.Stigma", stigma, idle);
        if (v.Remote)
        {
            return Below(-1, lists.Prepend(head).ToArray()); // the server's answer has no action bar
        }

        // the bar is as wide as its twelve slots; the lists take the rest
        double slot = RoomNow == Room.Medium ? 42 : 46;
        IReadOnlyList<Aion2ActionSlot>? slots = v.Bars?.Pages.GetValueOrDefault(preset?.Index ?? 1);
        Border bar = BarCard(v, all, slots, slot), macro = MacroCard(v, all, slots, v.Macros?.GetValueOrDefault(preset?.Index ?? 1), slot);
        if (RoomNow == Room.Small)
        {
            return Below(-1, new FrameworkElement[] { head, bar, macro }.Concat(lists).ToArray());
        }

        Grid two = Columns(0, CardGap, -1);
        Put(two, Below(-1, bar, macro), 0);
        Put(two, Below(-1, lists.ToArray()), 2);
        two.VerticalAlignment = VerticalAlignment.Top;
        return Below(-1, head, two);
    }

    /// <summary>The line on top of a page behind a tile: the way back, its name and what belongs to all of it.</summary>
    private Grid PageHead(string title, params FrameworkElement?[] more)
    {
        Grid head = Columns(0, 0, -1);
        head.MinHeight = 30;
        TextBlock back = MoreLink("", () => ShowTab(Overview));
        back.Text = "‹ " + Loc("Hub.Overview");
        back.FontSize = 13;
        Put(head, back, 0);
        TextBlock name = Text(title, "Brush.Text", 17, true);
        name.Margin = new Thickness(16, 0, 14, 0);
        Put(head, name, 1);
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (FrameworkElement part in more.OfType<FrameworkElement>())
        {
            row.Children.Add(part);
        }

        Put(head, row, 2);
        return head;
    }

    // ---------------------------------------------------------------- the presets and the groups of skills

    private Aion2PresetInfo? PresetOf(Shown v) => (_preset == 0 ? null : v.Presets.FirstOrDefault(p => p.Index == _preset)) ?? v.Presets.FirstOrDefault(p => p.Active);

    /// <summary>The skills of a preset; 0 is the active one.</summary>
    private static IReadOnlyList<Aion2SkillEntry> PresetSkills(Shown v, int index) => index != 0 && v.Presets.FirstOrDefault(p => p.Index == index && !p.Active) is { } preset ? Trained(preset.Skills) : v.Skills;

    /// <summary>The switch between the skill presets, when the character has more than one.</summary>
    private Border? PresetSwitch(Shown v)
    {
        if (v.Presets.Count < 2)
        {
            return null;
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (Aion2PresetInfo preset in v.Presets.OrderBy(p => p.Index))
        {
            bool on = preset == PresetOf(v);
            string name = Say("Profile.Preset", preset.Index);
            var pill = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 3, 10, 3), Background = Brushes.Transparent, Child = Text(name, on ? "Brush.OnAccent" : "Brush.TextSubtle", 12, on) };
            if (on)
            {
                pill.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");
            }

            row.Children.Add(new PlainButton(pill, name, () =>
            {
                _preset = preset.Active ? 0 : preset.Index;
                Render();
            }) { ToolTip = preset.Active ? Loc("Profile.Preset.Active") : Say("Profile.Preset.Seen", preset.SeenAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)) });
        }

        var ground = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(2), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Child = row };
        ground.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
        return ground;
    }

    /// <summary>The skills in the groups of the game's window, each by level: active, passive, the stigmas in use and the ones that are not.</summary>
    private static (List<Aion2SkillEntry> Active, List<Aion2SkillEntry> Passive, List<Aion2SkillEntry> Stigma, List<Aion2SkillEntry> Idle) Kinds(IReadOnlyList<Aion2SkillEntry> skills)
    {
        // level 0: the game's list carries it, the player has not learned it
        List<Aion2SkillEntry> learned = skills.Where(s => s.Level > 0).OrderByDescending(s => s.Level).ThenBy(s => Aion2SkillNames.DisplayOf(s.SkillId), StringComparer.CurrentCultureIgnoreCase).ToList();
        List<Aion2SkillEntry> stigma = learned.Where(CharacterProfile.IsStigma).ToList(), rest = learned.Except(stigma).ToList();
        bool used = stigma.Any(s => s.Equipped);
        return (rest.Where(s => !Aion2Artwork.IsPassive(s.SkillId)).ToList(), rest.Where(s => Aion2Artwork.IsPassive(s.SkillId)).ToList(), stigma.Where(s => !used || s.Equipped).ToList(), stigma.Where(s => used && !s.Equipped).ToList());
    }

    private static SkillParts Parts(Shown v, Aion2SkillEntry skill, IReadOnlyList<Aion2SkillEntry> all) => CharacterProfile.PartsOf(CharacterProfile.FirstOfChain(skill, all), v.FromBoards, v.FromArcana, v.FromGear);

    // ---------------------------------------------------------------- the action bar and the macro

    /// <summary>The action bar like the game's window: twelve slots; the game casts the skill of row 0, and while that one is not ready the next one above it.</summary>
    private static Border BarCard(Shown v, IReadOnlyList<Aion2SkillEntry> all, IReadOnlyList<Aion2ActionSlot>? slots, double size)
    {
        string hint = Loc("Profile.Bar.Hint");
        FrameworkElement body;
        if (slots is not { Count: > 0 })
        {
            body = Wrapped(Loc("Profile.Unknown"), "Brush.TextMuted", 12.5);
            body.MaxWidth = BarSlots.Length * (size + 4);
            body.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            Grid grid = Columns(BarSlots.Select(_ => size + 4).Append(16).ToArray());
            grid.HorizontalAlignment = HorizontalAlignment.Left;
            for (int line = 0; line < BarRows; line++)
            {
                int row = BarRows - 1 - line; // row 0 is the lowest one
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(size + 6) });
                for (int i = 0; i < BarSlots.Length; i++)
                {
                    Aion2ActionSlot? slot = slots.FirstOrDefault(s => s.Slot == BarSlots[i]);
                    int skill = slot is null ? 0 : row == 0 ? slot.SkillId : slot.Fallbacks.ElementAtOrDefault(row - 1);
                    if (skill == 0 && row > 0)
                    {
                        continue;
                    }

                    FrameworkElement place = skill == 0 ? EmptyPlace(size, 7) : SkillOnBar(v, all, skill, size);
                    place.HorizontalAlignment = HorizontalAlignment.Left;
                    SetRow(place, line);
                    Put(grid, place, i);
                }

                TextBlock number = Text(row.ToString(CultureInfo.CurrentCulture), "Brush.TextMuted", 12, true);
                number.HorizontalAlignment = HorizontalAlignment.Right;
                number.ToolTip = hint;
                SetRow(number, line);
                Put(grid, number, BarSlots.Length);
            }

            body = grid;
        }

        // the game's own words: how the rows are read, in the second paragraph
        Border card = Section(Loc("Profile.Bar"), hint.Split("\n\n")[^1], null, body, new Thickness(16, 12, 14, 10));
        ((Grid)card.Child).Children[0].SetValue(ToolTipProperty, hint);
        return card;
    }

    /// <summary>The macro of the preset: the slots it presses one after the other and how long it waits after each.</summary>
    private static Border MacroCard(Shown v, IReadOnlyList<Aion2SkillEntry> all, IReadOnlyList<Aion2ActionSlot>? slots, IReadOnlyList<Aion2MacroStep>? steps, double size)
    {
        var body = new StackPanel();
        if (steps is not { Count: > 0 } || slots is not { Count: > 0 })
        {
            body.Children.Add(Wrapped(Loc("Profile.Macro.None"), "Brush.TextMuted", 12.5));
        }
        else
        {
            var row = new WrapPanel();
            for (int i = 0; i < steps.Count; i++)
            {
                TextBlock number = Text((i + 1).ToString(CultureInfo.CurrentCulture), "Brush.TextMuted", 14, true);
                number.VerticalAlignment = VerticalAlignment.Top;
                number.Margin = new Thickness(0, size / 2 - 10, 8, 0);
                TextBlock wait = Text(steps[i].DelayMs.ToString(CultureInfo.CurrentCulture) + " ms", "Brush.TextMuted", 11);
                wait.HorizontalAlignment = HorizontalAlignment.Center;
                wait.Margin = new Thickness(0, 3, 0, 0);
                FrameworkElement icon = slots.FirstOrDefault(s => s.Slot == steps[i].Slot) is { } slot ? SkillOnBar(v, all, slot.SkillId, size) : EmptyPlace(size, 7);
                row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 6), Children = { number, new StackPanel { Children = { icon, wait } } } });
            }

            body.Children.Add(row);
            TextBlock hint = Wrapped(Loc("Profile.Macro.Hint"), "Brush.TextMuted", 12, 16);
            hint.MaxWidth = BarSlots.Length * (size + 4);
            hint.HorizontalAlignment = HorizontalAlignment.Left;
            hint.Margin = new Thickness(0, 4, 0, 0);
            body.Children.Add(hint);
        }

        return Section(Loc("Profile.Macro"), null, null, body, new Thickness(16, 12, 14, 12));
    }

    /// <summary>A skill as it stands on the bar: its picture with the level on it and the stones over it.</summary>
    private static Grid SkillOnBar(Shown v, IReadOnlyList<Aion2SkillEntry> all, int skillId, double size)
    {
        Aion2SkillEntry? skill = all.FirstOrDefault(s => s.SkillId == skillId);
        var place = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Children = { SkillPicture(skillId, size, 7) } };
        if (skill is null)
        {
            place.ToolTip = Aion2SkillNames.DisplayOf(skillId);
            return place;
        }

        place.Children.Add(LevelStrip(skill.Level));
        if (!CharacterProfile.IsStigma(skill) && skill.Stones is not null)
        {
            StackPanel stones = StoneRow(v, skill, 13);
            stones.VerticalAlignment = VerticalAlignment.Top;
            var ground = new Border { Background = Alpha(Colors.Black, 0x73), CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Child = stones };
            place.Children.Add(ground);
        }

        place.ToolTip = SkillTooltip(v, skill, all);
        return place;
    }

    /// <summary>The level at the lower edge of a skill's picture. The picture is dark in every theme, so the strip has its own colours.</summary>
    private static Border LevelStrip(int level)
    {
        TextBlock words = Text(Say("Profile.LevelShort", level), "Brush.Text", 10.5, true);
        words.Foreground = Solid(Color.FromRgb(0xF0, 0xC0, 0x40));
        words.HorizontalAlignment = HorizontalAlignment.Center;
        return new Border { Background = Alpha(Colors.Black, 0x99), CornerRadius = new CornerRadius(0, 0, 7, 7), Height = 14, VerticalAlignment = VerticalAlignment.Bottom, Child = words };
    }

    // ---------------------------------------------------------------- the lists

    /// <summary>One group of skills: picture with level, name, and the stones of an active skill; four to a row. <paramref name="quiet"/> are the ones that are not in use.</summary>
    private static Border SkillList(Shown v, IReadOnlyList<Aion2SkillEntry> all, string title, List<Aion2SkillEntry> skills, List<Aion2SkillEntry>? quiet)
    {
        const int PerRow = 4;
        var body = new StackPanel();
        void Rows(List<Aion2SkillEntry> group, double opacity)
        {
            for (int at = 0; at < group.Count; at += PerRow)
            {
                Grid row = Columns(-1, -1, -1, -1);
                row.Margin = new Thickness(0, at == 0 ? 0 : 7, 0, 0);
                row.Opacity = opacity;
                for (int i = 0; i < PerRow && at + i < group.Count; i++)
                {
                    Aion2SkillEntry skill = group[at + i];
                    Grid cell = Columns(46, -1);
                    cell.Background = Brushes.Transparent;
                    cell.Margin = new Thickness(0, 0, i < PerRow - 1 ? 10 : 0, 0);
                    var picture = new Grid { Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Left, Children = { SkillPicture(skill.SkillId, 44, 7), LevelStrip(skill.Level) } };
                    Put(cell, picture, 0);
                    var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
                    TextBlock name = Wrapped(Aion2SkillNames.DisplayOf(skill.SkillId), "Brush.Text", 12, 14.5);
                    name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                    name.MaxHeight = 30; // two lines
                    words.Children.Add(name);
                    if (skill.Stones is not null && !CharacterProfile.IsStigma(skill) && !Aion2Artwork.IsPassive(skill.SkillId))
                    {
                        StackPanel stones = StoneRow(v, skill, 14);
                        stones.HorizontalAlignment = HorizontalAlignment.Left;
                        words.Children.Add(stones);
                    }

                    Put(cell, words, 1);
                    cell.ToolTip = SkillTooltip(v, skill, all);
                    Put(row, cell, i);
                }

                body.Children.Add(row);
            }
        }

        Rows(skills, 1);
        if (quiet is { Count: > 0 })
        {
            TextBlock label = Text(Loc("Profile.NotActive"), "Brush.TextMuted", 12, true);
            label.Margin = new Thickness(0, 9, 0, 6);
            body.Children.Add(label);
            Rows(quiet, 0.45);
        }

        return Section(Loc(title), skills.Count.ToString(CultureInfo.CurrentCulture), null, body, new Thickness(16, 12, 16, 14));
    }

    // ---------------------------------------------------------------- stones and what they do

    /// <summary>The three places for stones: the stone, a dashed circle where one could stand, a lock where the place is still shut.</summary>
    private static StackPanel StoneRow(Shown v, Aion2SkillEntry skill, double size)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = size, Margin = new Thickness(0, 2, 0, 0) };
        int open = CharacterProfile.OpenPlaces(skill);
        for (int i = 0; skill.Stones is { } stones && i < CharacterProfile.StoneLevels.Length; i++)
        {
            int stone = stones.ElementAtOrDefault(i);
            row.Children.Add(new Grid
            {
                Width = size, Height = size,
                Children =
                {
                    stone > 0 ? new Image { Source = StoneImage(v.ClassName, stone) }
                    : i < open ? new Ellipse { Width = size - 3, Height = size - 3, Stroke = Ink("Brush.Accent"), StrokeThickness = 1.6, StrokeDashArray = new DoubleCollection { 1.6, 1.3 } }
                    : Icon("lock", size - 3, "Brush.TextMuted", 2.4),
                },
            });
        }

        return row;
    }

    private static ImageSource? StoneImage(string className, int number) =>
        OverlayPictures.Load(AssetStore.Path("aion2", "stones", className.ToLowerInvariant(), $"stone{number}.png")) ?? OverlayPictures.Load(AssetStore.Path("aion2", "stones", $"stone{number}.png"));

    private static Dictionary<string, string[]>? _specTexts;
    private static string? _specLanguage;

    /// <summary>What the stones of a skill do (the five of an active one, the four effects of a stigma), in the game's words.</summary>
    private static string[]? SpecTexts(int skillId)
    {
        string language = Aion2SkillNames.Language;
        if (_specTexts is null || _specLanguage != language)
        {
            _specLanguage = language;
            _specTexts = new();
            foreach (string file in new[] { language, "en" }.Select(l => AssetStore.Path("aion2", "skills", "spec", l + ".json")).Where(File.Exists))
            {
                try
                {
                    _specTexts = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(file)) ?? new();
                    break;
                }
                catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
                {
                    // the next language
                }
            }
        }

        return _specTexts.GetValueOrDefault(skillId.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>What a skill is: its level and what it is made of, in the colours of the overview, then what its stones do - the chosen ones lit, the others dim.</summary>
    private static StackPanel SkillTooltip(Shown v, Aion2SkillEntry skill, IReadOnlyList<Aion2SkillEntry> all)
    {
        var tip = new StackPanel { MaxWidth = 340 };
        TextBlock name = Wrapped(Aion2SkillNames.DisplayOf(skill.SkillId), "Brush.Text", 13.5);
        name.FontWeight = FontWeights.SemiBold;
        tip.Children.Add(name);
        tip.Children.Add(Text(Say("PetFarm.Level", skill.Level), "Brush.TextSubtle", 12.5));
        SkillParts p = Parts(v, skill, all);
        foreach ((int levels, string from, int color) in new[] { (p.Learned, "Profile.Learned", 0), (p.Daevanion, "Profile.Daevanion", 1), (p.Arcana, "Hub.Arcana", 2), (p.Gear, "Profile.Gear", 3), (p.Other, "Profile.Other", 4) })
        {
            if (levels > 0)
            {
                Grid line = Columns(16, 110, 0);
                line.HorizontalAlignment = HorizontalAlignment.Left;
                line.Margin = new Thickness(0, 2, 0, 0);
                Put(line, new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Background = Solid(PartColors[color]), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }, 0);
                Put(line, Text(Loc(from), "Brush.TextSubtle", 12.5), 1);
                Put(line, Text((color == 0 ? "" : "+") + levels.ToString(CultureInfo.CurrentCulture), "Brush.Text", 12.5, true), 2);
                tip.Children.Add(line);
            }
        }

        string[]? texts = SpecTexts(skill.SkillId);
        void Effect(UIElement mark, string text, bool on)
        {
            Grid line = Columns(22, -1);
            line.Margin = new Thickness(0, 3, 0, 0);
            line.Opacity = on ? 1 : 0.5;
            Put(line, mark, 0);
            TextBlock words = Wrapped(text, "Brush.Text", 12.5);
            words.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            Put(line, words, 1);
            tip.Children.Add(line);
        }

        if (texts is null)
        {
            return tip;
        }

        tip.Children.Add(new Border { Height = 6 });
        if (CharacterProfile.IsStigma(skill))
        {
            for (int i = 0; i < Math.Min(StigmaLevels.Length, texts.Length); i++)
            {
                bool on = skill.Level >= StigmaLevels[i];
                Effect(on ? Icon("check", 13, "Brush.Heal", 3) : new Border(), on ? texts[i] : $"{Say("Profile.FromLevel", StigmaLevels[i])}{Marks.Colon}{texts[i]}", on);
            }
        }
        else if (skill.Stones is { } stones && !Aion2Artwork.IsPassive(skill.SkillId))
        {
            for (int n = 1; n <= Math.Min(5, texts.Length); n++)
            {
                Effect(new Image { Source = StoneImage(v.ClassName, n), Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left }, texts[n - 1], stones.Contains(n));
            }

            int open = CharacterProfile.OpenPlaces(skill), free = open - stones.Count(s => s > 0);
            string places = free > 0 ? Count("Profile.Stones.Free", free) : open < CharacterProfile.StoneLevels.Length ? $"{Count("Profile.Stones.Shut", CharacterProfile.StoneLevels.Length - open)} ({Say("Profile.FromLevel", CharacterProfile.StoneLevels[open])})" : "";
            if (places.Length > 0)
            {
                TextBlock note = Wrapped(places, free > 0 ? "Brush.Accent" : "Brush.TextMuted", 12.5);
                note.Margin = new Thickness(0, 6, 0, 0);
                tip.Children.Add(note);
            }
        }

        return tip;
    }
}
