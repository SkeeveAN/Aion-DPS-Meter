using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.Update;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The overview of the profile: the gear around the ring of the game, the levels of the skills and their sources, the stats, the boards, species knowledge and arcana in small.</summary>
public sealed partial class CharacterPage
{
    private const double RingSize = 440, PixelsPerLevel = 2.2;

    /// <summary>A piece on the overview that lights up while the pointer is on a value of the ring it adds to. <paramref name="Usual"/> stands where the number appears then.</summary>
    private sealed record Source(Aion2EquippedItem Item, FrameworkElement Frame, Border Rim, FrameworkElement Adds, TextBlock Number, FrameworkElement? Usual, bool KeepUsual);

    private readonly List<Source> _sources = new();

    /// <summary>What a slot of the character is for (the words are the ones of the game's item lists).</summary>
    internal static readonly Dictionary<int, string> SlotKinds = new()
    {
        [1] = "MainHand", [2] = "SubHand", [3] = "Helmet", [4] = "Shoulder", [5] = "Torso", [6] = "Pants", [7] = "Gloves", [8] = "Boots", [10] = "Necklace", [11] = "Earring", [12] = "Earring",
        [13] = "Ring", [14] = "Ring", [15] = "Bracelet", [16] = "Bracelet", [17] = "Belt", [19] = "Cape", [22] = "Amulet", [23] = "Rune", [24] = "Rune",
    };

    private static readonly (string Title, int[] Slots)[] LeftSlots = { ("GearCalc.Group.weapons", new[] { 1, 2 }), ("GearCalc.Group.armor", new[] { 3, 4, 5, 6, 7, 19, 8, 17 }) };
    private static readonly (string Title, int[] Slots)[] RightSlots = { ("GearCalc.Group.jewelry", new[] { 11, 12, 10, 13, 14, 15, 16, 22 }), ("Profile.Runes", new[] { 23, 24 }) };

    private FrameworkElement OverviewPage(Shown v)
    {
        FrameworkElement gear = GearCard(v), skills = SkillCard(v), stats = StatsCard(v), boards = BoardsCard(v), small = Beside(new[] { 1.0, 1 }, SpeciesCard(v), ArcanaCard(v)), foot = Foot(v);
        return RoomNow == Room.Small
            ? Below(-1, gear, skills, stats, boards, small, foot)
            : Below(0, Beside(new[] { 900.0, 520 }, Below(1, gear, skills), Below(2, stats, boards, small)), foot);
    }

    // ---------------------------------------------------------------- the gear around the ring

    private Border GearCard(Shown v)
    {
        double size = RoomNow == Room.Wide ? RingSize : 360, beside = RoomNow switch { Room.Wide => 20, Room.Medium => 14, _ => 11 };
        var goalWords = new List<TextBlock>();
        StackPanel Side((string Title, int[] Slots)[] groups, bool mirrored)
        {
            var side = new StackPanel();
            foreach ((string title, int[] slots) in groups)
            {
                var head = new Grid { Height = 20 };
                TextBlock name = Text(Loc(title), "Brush.TextMuted", 12, true);
                name.VerticalAlignment = VerticalAlignment.Bottom;
                name.Margin = new Thickness(0, 0, 0, 3);
                name.HorizontalAlignment = mirrored ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                head.Children.Add(name);
                if (side.Children.Count == 0 && v.Plan is { Pieces.Count: > 0 })
                {
                    TextBlock goal = Text(Loc("Profile.GuideGoal"), "Brush.TextMuted", 11);
                    goal.VerticalAlignment = VerticalAlignment.Bottom;
                    goal.Margin = new Thickness(0, 0, 0, 3);
                    goal.HorizontalAlignment = mirrored ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                    goal.ToolTip = Loc("GearCalc.Tip.Goal");
                    goalWords.Add(goal);
                    head.Children.Add(goal);
                }

                side.Children.Add(head);
                foreach (int slot in slots)
                {
                    side.Children.Add(GearLine(v, slot, mirrored));
                }
            }

            return side;
        }

        bool under = _width < 770; // no room for the names beside the ring: the lists stand under it
        StackPanel left = Side(LeftSlots, false), right = Side(RightSlots, !under);
        foreach (GearRow other in v.Gear.Where(g => !SlotKinds.ContainsKey(g.Item.SlotIndex)))
        {
            right.Children.Add(GearLine(v, other.Item.SlotIndex, !under)); // a slot of a later patch
        }

        var middle = new StackPanel { Margin = new Thickness(beside, 0, beside, 0), Width = size };
        if (v.Attributes is { } values)
        {
            TextBlock caption = Text("", "Brush.TextSubtle", 12);
            caption.TextWrapping = TextWrapping.Wrap;
            caption.TextAlignment = TextAlignment.Center;
            caption.LineHeight = 15.6;
            caption.MinHeight = 32;
            caption.Margin = new Thickness(-14, 5, -14, 0);
            void Point(AttributeNode? node)
            {
                (string head, string text) = node is null ? (Loc("Profile.Ring.Title"), Loc("Profile.Ring.Hint")) : Light(node, values.GetValueOrDefault(node.Id));
                goalWords.ForEach(word => word.Visibility = node is null ? Visibility.Visible : Visibility.Hidden);
                caption.Inlines.Clear();
                caption.Inlines.Add(new Run(head) { FontWeight = FontWeights.SemiBold, Foreground = Solid(Tone("Brush.Text")) });
                caption.Inlines.Add(new LineBreak());
                caption.Inlines.Add(new Run(text));
            }

            Canvas ring = BuildRing(values, null, Point);
            middle.Children.Add(size < RingSize ? new Viewbox { Width = size, Height = size, Child = ring } : ring);
            middle.Children.Add(caption);
            Point(null);
            ring.Children.OfType<Grid>().FirstOrDefault(symbol => symbol.Tag is string key && key == _pointed)?.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = MouseEnterEvent });
        }
        else
        {
            TextBlock unknown = Wrapped(Loc("Profile.Unknown"), "Brush.TextMuted", 13);
            unknown.TextAlignment = TextAlignment.Center;
            unknown.Margin = new Thickness(40, 180, 40, 0);
            middle.Children.Add(unknown);
        }

        if (under)
        {
            right.Margin = new Thickness(20, 0, 0, 0);
            return Card(Below(-1, middle, Beside(new[] { 1.0, 1 }, left, right)), new Thickness(16, 10, 16, 10));
        }

        Grid doll = Columns(-1, 0, -1);
        Put(doll, left, 0);
        Put(doll, middle, 1);
        Put(doll, right, 2);
        return Card(doll, new Thickness(16, 10, 16, 10));
    }

    /// <summary>The pointer is on a value of the ring: the pieces it comes from light up. Returns what is said under the ring.</summary>
    private (string Head, string Text) Light(AttributeNode? node, int own)
    {
        int sum = 0;
        foreach (Source s in _sources)
        {
            int gives = node is null ? 0 : CharacterProfile.Gives(s.Item, node.Id);
            sum += gives;
            s.Frame.Opacity = node is null || gives != 0 ? 1 : 0.3;
            s.Rim.Visibility = s.Adds.Visibility = gives != 0 ? Visibility.Visible : Visibility.Hidden;
            s.Number.Text = gives.ToString("+0;-0", CultureInfo.CurrentCulture);
            if (s.Usual is { } usual)
            {
                usual.Visibility = node is null || s.KeepUsual && gives == 0 ? Visibility.Visible : Visibility.Hidden;
            }
        }

        if (node is null)
        {
            return ("", "");
        }

        string name = Loc("Character.Attr." + node.Key) + (node.Lord ? $" ({Loc("Character.Lord." + node.Key)})" : "");
        string effects = node.Effects.Select(e => $"{(e.Lowers ? "−" : "+")}{OneDigit(Aion2AttributeTable.Percent(own))} {Aion2AttributeTable.Text("stat." + (e.Stat ?? e.Name), UiLanguage)}").Aggregate((a, b) => Say("Profile.And", a, b));
        return (Say("Profile.Ring.Gives", $"{name} {own}", effects), sum == 0 ? Loc("Profile.Ring.NoPieces") : Say("Profile.Ring.FromPieces", sum));
    }

    private FrameworkElement GearLine(Shown v, int slot, bool mirrored)
    {
        GearRow? g = v.Gear.FirstOrDefault(r => r.Item.SlotIndex == slot);
        double? goal = v.Plan?.Pieces.FirstOrDefault(p => p.Index == slot)?.Now;
        HorizontalAlignment side = mirrored ? HorizontalAlignment.Right : HorizontalAlignment.Left, other = mirrored ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Grid row = mirrored ? Columns(40, -1, 38) : Columns(38, -1, 40);
        row.Height = 44;
        row.Background = Brushes.Transparent;

        FrameworkElement icon = g is null ? EmptyPlace(38, 8) : ItemPicture(g.Item.ItemId, GradeColor(g.Info?.Grade ?? 1), 38, 8);
        (FrameworkElement framed, Border rim) = Rimmed(icon, 8);
        Put(row, framed, mirrored ? 2 : 0);

        double gap = RoomNow == Room.Wide ? 10 : 5;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = mirrored ? new Thickness(gap, 0, 10, 0) : new Thickness(10, 0, gap, 0) };
        TextBlock name = Text(SlotName(g?.Info?.Slot ?? SlotKinds.GetValueOrDefault(slot), v.ClassName), g is null ? "Brush.TextMuted" : "Brush.Text", 13, true);
        name.HorizontalAlignment = side;
        TextBlock line = Text(g is null ? Loc("Profile.Item.Empty") : "", "Brush.TextMuted", 11.5);
        line.HorizontalAlignment = side;
        if (g is not null)
        {
            if (g.Item.Enchant > 0)
            {
                line.Inlines.Add(new Run($"+{g.Item.Enchant}  ") { FontWeight = FontWeights.SemiBold, Foreground = Ink("Brush.Accent") });
            }

            line.Inlines.Add(new Run(g.Info is { ItemLevel: > 0 } info ? Say("PetFarm.Level", info.ItemLevel) : ""));
            row.ToolTip = ItemTooltip(g);
        }

        words.Children.Add(new Fitted(name));
        words.Children.Add(new Fitted(line));
        Put(row, words, 1);

        FrameworkElement? reached = null;
        if (goal is { } percent)
        {
            string tone = GoalTone(percent);
            TextBlock number = Number(Math.Round(percent).ToString("0", CultureInfo.CurrentCulture) + " %", 13.5);
            number.Foreground = Ink(tone);
            number.HorizontalAlignment = other;
            Grid bar = Bar(percent / 100, tone, 4);
            bar.Margin = new Thickness(0, 3, 0, 0);
            reached = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { number, bar } };
            Put(row, reached, mirrored ? 0 : 2);
        }

        TextBlock adds = Number("", 18);
        adds.Foreground = Ink("Brush.Accent");
        adds.HorizontalAlignment = other;
        adds.Visibility = Visibility.Hidden;
        Put(row, adds, mirrored ? 0 : 2);
        if (g is not null)
        {
            _sources.Add(new Source(g.Item, row, rim, adds, adds, reached, false));
        }

        return row;
    }

    /// <summary>What a piece is, in one word: the weapon of the class, "Helm", "Ring".</summary>
    internal static string SlotName(string? slot, string className) => slot switch
    {
        null or "" => "",
        "MainHand" => Loc("Profile.Weapon." + className.ToLowerInvariant()),
        "SubHand" => Loc("Profile.Weapon.guard"),
        _ => Loc("Details.Seen.Cat." + slot),
    };

    private static Color GradeColor(int grade) => GradeColors.GetValueOrDefault(grade, GradeColors[1]);

    /// <summary>A picture with a rim in the accent colour around it, hidden until it is needed.</summary>
    private static (FrameworkElement Framed, Border Rim) Rimmed(FrameworkElement icon, double radius)
    {
        var rim = new Border { BorderBrush = Ink("Brush.Accent"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(radius + 2), Margin = new Thickness(-2), Visibility = Visibility.Hidden };
        var framed = new Grid { Width = icon.Width, Height = icon.Height, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        framed.Children.Add(icon);
        framed.Children.Add(rim);
        return (framed, rim);
    }

    private static Border EmptyPlace(double size, double radius)
    {
        var place = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(1) };
        place.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
        place.SetResourceReference(Border.BorderBrushProperty, "Brush.RowLine");
        return place;
    }

    /// <summary>A symbol of the ring: the picture's shape filled with one colour (light grey, or the theme's text colour on light themes).</summary>
    private static UIElement RingIcon(AttributeNode node, double size, Brush fill)
    {
        string file = (node.Lord ? "lords_" : "") + (node.Key == "con" ? "constitution" : node.Key) + ".png";
        var rect = new Rectangle { Width = size, Height = size, Fill = fill };
        if (OverlayPictures.Load(AssetStore.Path("aion2", "stats", file)) is { } image)
        {
            rect.OpacityMask = new ImageBrush(image) { Stretch = Stretch.Uniform };
        }

        return rect;
    }

    /// <summary>The ring like the website's and the game's: ten Lords on a double circle (the first half a step left of the top,
    /// the value at the lower right of the symbol), the six main attributes as a hexagon inside it (Might on top) with big
    /// symbols, spokes and a star in the middle. Positioned on a canvas from the website's proportions (Lord radius 228,
    /// hexagon radius 112 of 600); the colours follow the theme. It is the game's own picture and stays as it is; only a rim
    /// in the accent colour appears around the symbol the pointer is on.</summary>
    /// <param name="tip">The tooltip of a value, where the page says nothing under the ring.</param>
    /// <param name="point">Called with the value the pointer comes to, and with null when it leaves it.</param>
    private static Canvas BuildRing(IReadOnlyDictionary<int, int> values, Func<AttributeNode, string>? tip, Action<AttributeNode?>? point)
    {
        const double Scale = RingSize / 600;
        double centre = RingSize / 2;
        bool light = !ThemeManager.IsDark(Tone("Brush.Panel"));
        Brush line = Solid(light ? Color.FromRgb(0x6D, 0x7F, 0x90) : Color.FromRgb(0x81, 0x96, 0xAA));
        Brush lineSoft = Solid(light ? Color.FromRgb(0x8D, 0x9C, 0xAB) : Color.FromRgb(0x55, 0x6B, 0x80));
        Brush panel = Solid(Tone("Brush.Panel")), text = Solid(Tone("Brush.Text")), iconFill = light ? text : Solid(Color.FromRgb(0xB4, 0xBF, 0xCB));
        var canvas = new Canvas { Width = RingSize, Height = RingSize };

        // Soft glow in the middle.
        canvas.Children.Add(new Ellipse
        {
            Width = RingSize, Height = RingSize,
            Fill = new RadialGradientBrush(light ? Color.FromRgb(0xE8, 0xED, 0xF2) : Color.FromRgb(0x2E, 0x45, 0x59), Colors.Transparent) { RadiusX = 0.62, RadiusY = 0.62 },
        });

        void Circle(double radius, Brush stroke, double thickness, DoubleCollection? dash = null)
        {
            var circle = new Ellipse { Width = 2 * radius * Scale, Height = 2 * radius * Scale, Stroke = stroke, StrokeThickness = thickness, StrokeDashArray = dash };
            Canvas.SetLeft(circle, centre - radius * Scale);
            Canvas.SetTop(circle, centre - radius * Scale);
            canvas.Children.Add(circle);
        }

        Circle(235, line, 2);
        Circle(220, line, 1.5);
        Circle(160, lineSoft, 1, new DoubleCollection { 3, 5 });

        // Spokes from the middle to the six main attributes.
        for (int i = 0; i < 6; i++)
        {
            double angle = -Math.PI / 2 + i * Math.PI / 3;
            canvas.Children.Add(new Line
            {
                X1 = centre + Math.Cos(angle) * 30 * Scale, Y1 = centre + Math.Sin(angle) * 30 * Scale,
                X2 = centre + Math.Cos(angle) * 160 * Scale, Y2 = centre + Math.Sin(angle) * 160 * Scale,
                Stroke = lineSoft, StrokeThickness = 1, Opacity = 0.7,
            });
        }

        // The star in the middle.
        double core = 27 * Scale;
        var star = new Ellipse
        {
            Width = core, Height = core,
            Fill = new RadialGradientBrush { GradientStops = { new GradientStop(Colors.White, 0.18), new GradientStop(Color.FromRgb(0x6F, 0x9B, 0xD0), 0.2) } },
            Effect = new DropShadowEffect { Color = Color.FromRgb(0x6F, 0x9B, 0xD0), BlurRadius = 14, ShadowDepth = 0, Opacity = 0.8 },
        };
        Canvas.SetLeft(star, centre - core / 2);
        Canvas.SetTop(star, centre - core / 2);
        canvas.Children.Add(star);

        // A symbol on a dark disc, its number in a badge at the lower right, the name below; the middle of the symbol sits on the circle.
        void Node(AttributeNode node, double size, double height, double index, int count, double radius)
        {
            string name = Loc("Character.Attr." + node.Key);
            var stack = new Grid { Width = 84, Height = height, Background = Brushes.Transparent };
            stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(size) });
            stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var icon = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Top };
            var rim = new Ellipse { Margin = new Thickness(-2.25), Stroke = Ink("Brush.Accent"), StrokeThickness = 2.5, Visibility = Visibility.Hidden };
            icon.Children.Add(new Ellipse { Fill = panel });
            icon.Children.Add(RingIcon(node, size, iconFill));
            icon.Children.Add(rim);
            icon.Children.Add(new Border
            {
                Background = panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(3, 0, 3, 0), Margin = new Thickness(0, 0, -20, 4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = values.GetValueOrDefault(node.Id).ToString(CultureInfo.CurrentCulture), FontSize = 15, FontWeight = FontWeights.Bold, Foreground = text },
            });
            stack.Children.Add(icon);
            var label = new TextBlock { Text = name, FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = text, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(-6, 0, -6, 0) }; // "Справедливость" is a little wider than the symbol's place
            SetRow(label, 1);
            stack.Children.Add(label);
            if (tip is not null)
            {
                stack.ToolTip = name + (node.Lord ? $" [{Loc("Character.Lord." + node.Key)}]" : "") + "\n" + tip(node);
            }

            stack.MouseEnter += (_, _) =>
            {
                rim.Visibility = Visibility.Visible;
                point?.Invoke(node);
            };
            stack.MouseLeave += (_, _) =>
            {
                rim.Visibility = Visibility.Hidden;
                point?.Invoke(null);
            };
            double angle = -Math.PI / 2 + index * 2 * Math.PI / count;
            Canvas.SetLeft(stack, centre + Math.Cos(angle) * radius * Scale - 42);
            Canvas.SetTop(stack, centre + Math.Sin(angle) * radius * Scale - size / 2);
            stack.Tag = node.Key;
            canvas.Children.Add(stack);
        }

        List<AttributeNode> lords = Aion2AttributeTable.Nodes.Where(n => n.Lord).ToList(), main = Aion2AttributeTable.Nodes.Where(n => !n.Lord).ToList();
        for (int i = 0; i < lords.Count; i++)
        {
            Node(lords[i], 54, 76, i - 0.5, lords.Count, 228);
        }

        for (int i = 0; i < main.Count; i++)
        {
            Node(main[i], 50, 72, i, main.Count, 112);
        }

        return canvas;
    }

    // ---------------------------------------------------------------- the skills

    private static readonly Color[] PartColors = { Color.FromRgb(0x5D, 0x7B, 0x90), Color.FromRgb(0xFF, 0xBA, 0x42), Color.FromRgb(0xB4, 0x8C, 0xFF), Color.FromRgb(0x5C, 0xB8, 0xFF), Color.FromRgb(0x4F, 0xC9, 0x77) };

    private Border SkillCard(Shown v)
    {
        IReadOnlyList<Aion2SkillEntry> all = PresetSkills(v, _preset);
        if (all.Count == 0)
        {
            return Section(Loc("Profile.Skills"), null, null, Wrapped(Loc("Profile.Unknown"), "Brush.TextMuted", 12.5), new Thickness(16, 12, 16, 12));
        }

        (List<Aion2SkillEntry> active, List<Aion2SkillEntry> passive, List<Aion2SkillEntry> stigma, List<Aion2SkillEntry> idle) = Kinds(all);
        List<SkillParts> parts = all.Select(s => Parts(v, s, all)).ToList();
        string[] names = { Loc("Profile.Learned"), Loc("Profile.Daevanion"), Loc("Hub.Arcana"), Loc("Profile.Gear"), Loc("Profile.Other") };
        bool[] there = { true, parts.Any(p => p.Daevanion > 0), parts.Any(p => p.Arcana > 0), parts.Any(p => p.Gear > 0), parts.Any(p => p.Other > 0) };
        var legend = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < names.Length; i++)
        {
            if (there[i])
            {
                TextBlock name = Text(names[i], "Brush.TextSubtle", 12);
                name.Margin = new Thickness(5, 0, 0, 0);
                legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0), Children = { new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Background = Solid(PartColors[i]) }, name } });
            }
        }

        // title, presets, legend: they take a second line where one is too short
        Grid head = Columns(0, 0, -1);
        Put(head, Heading(Loc("Profile.Skills"), RoomNow == Room.Wide ? Loc("Profile.Skills.Sub") : null), 0);
        if (PresetSwitch(v) is { } presets)
        {
            presets.Margin = new Thickness(10, 0, 0, 0);
            Put(head, presets, 1);
        }

        legend.HorizontalAlignment = HorizontalAlignment.Right;
        Put(head, legend, 2);
        head.Margin = new Thickness(0, 0, 0, 8);

        var chart = new Grid();
        chart.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        chart.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        chart.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        chart.Children.Add(head);
        Grid first = SkillRow(v, all, (Loc("Profile.Active"), active, true, 1)), second = SkillRow(v, all, (Loc("Profile.Passive"), passive, false, 1), (Loc("Profile.Stigma"), stigma, false, 1), (Loc("Profile.NotActive"), idle, false, 0.45));
        SetRow(first, 1);
        SetRow(second, 2);
        second.Margin = new Thickness(0, 16, 0, 0); // as high as the stones of the first row: the bars of both rows have the same room and a level the same height
        chart.Children.Add(first);
        chart.Children.Add(second);
        return Card(chart, new Thickness(16, 12, 16, 12));
    }

    /// <summary>Groups of skills side by side, every skill a bar as high as its level, in the colours of what the level comes from.</summary>
    private Grid SkillRow(Shown v, IReadOnlyList<Aion2SkillEntry> all, params (string Label, List<Aion2SkillEntry> Skills, bool Stones, double Opacity)[] groups)
    {
        groups = groups.Where(g => g.Skills.Count > 0).ToArray();
        Grid row = Columns(groups.SelectMany(g => new[] { 0.0 }.Concat(g.Skills.Select(_ => -1.0))).ToArray());
        int column = 0;
        foreach ((string label, List<Aion2SkillEntry> skills, bool stones, double opacity) in groups)
        {
            TextBlock name = Text(label, "Brush.TextSubtle", 12, true);
            name.TextWrapping = label.Contains(' ') ? TextWrapping.Wrap : TextWrapping.NoWrap;
            name.MinWidth = 50;
            name.MaxWidth = label.Contains(' ') ? 66 : 84;
            name.VerticalAlignment = VerticalAlignment.Bottom;
            name.Padding = new Thickness(column == 0 ? 0 : 8, 0, 4, stones ? 26 : 10);
            Put(row, name, column++);
            foreach (Aion2SkillEntry skill in skills)
            {
                Put(row, SkillBar(v, all, skill, stones, opacity), column++);
            }
        }

        return row;
    }

    private FrameworkElement SkillBar(Shown v, IReadOnlyList<Aion2SkillEntry> all, Aion2SkillEntry skill, bool stones, double opacity)
    {
        SkillParts p = Parts(v, skill, all);
        // the levels share the height there is: in a tall window the bars grow
        static void Row(Grid grid, int levels, FrameworkElement? part)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(levels, levels == 0 ? GridUnitType.Auto : GridUnitType.Star), MinHeight = levels * PixelsPerLevel });
            if (part is not null)
            {
                SetRow(part, grid.RowDefinitions.Count - 1);
                grid.Children.Add(part);
            }
        }

        var bar = new Grid { Width = 22 };
        int[] levels = { p.Learned, p.Daevanion, p.Arcana, p.Gear, p.Other };
        for (int i = levels.Length - 1; i >= 0; i--)
        {
            if (levels[i] > 0)
            {
                Row(bar, levels[i], new Border { Background = Solid(PartColors[i]), Margin = new Thickness(0, bar.Children.Count == 0 ? 0 : 1, 0, 0) });
            }
        }

        TextBlock level = Number(skill.Level.ToString(CultureInfo.CurrentCulture), 14, "Brush.Text");
        level.HorizontalAlignment = HorizontalAlignment.Center;
        level.Margin = new Thickness(0, 0, 0, 2);
        FrameworkElement picture = SkillPicture(skill.SkillId, 34, 8);
        picture.Margin = new Thickness(0, 4, 0, 0);
        var stack = new Grid { Background = Brushes.Transparent, Opacity = opacity, ToolTip = SkillTooltip(v, skill, all) };
        Row(stack, all.Max(s => s.Level) - skill.Level, null);
        Row(stack, 0, level);
        Row(stack, skill.Level, new RoundedBox { Width = 22, CornerRadius = new CornerRadius(4), Child = bar });
        Row(stack, 0, picture);
        if (stones)
        {
            Row(stack, 0, StoneRow(v, skill, 14));
        }

        return stack;
    }

    // ---------------------------------------------------------------- the stats

    private static readonly string[] HeadStats = { "Attack", "Defense", "HP", "Combat Speed", "Move Speed" };
    private static readonly string[] AttackStats = { "Critical Hit", "Accuracy", "Damage Boost", "Critical Damage Boost", "Weapon Damage Boost", "Perfect Chance", "Double Chance", "Multi-Hit Chance", "Penetration" };
    private static readonly string[] GuardStats = { "Damage Tolerance", "Critical Hit Resist", "Evasion", "Block", "Endurance", "Restoration", "Status Effect Resist", "Perfect Resist", "Double Resist" };
    private static readonly string[] AgainstStats = { "Attack", "Defense", "Damage Boost", "Damage Tolerance" };

    private Border StatsCard(Shown v)
    {
        var padding = new Thickness(16, 12, 16, 12);
        if (v.Stats is not { Count: > 0 } stats)
        {
            return Section(Loc("Character.StatSheet"), null, v.Attributes is null ? null : MoreLink(Loc("Profile.AllStats"), () => ShowTab("stats")), Wrapped(Loc("Profile.Unknown"), "Brush.TextMuted", 12.5), padding);
        }

        var body = new StackPanel();
        Grid heads = new();
        for (int i = 0; i < HeadStats.Length; i++)
        {
            (string name, string value) = StatOf(HeadStats[i], stats);
            var figure = new StackPanel();
            figure.Children.Add(Number(value, RoomNow == Room.Medium ? 19 : 22, "Brush.Text"));
            TextBlock words = Text(name, "Brush.TextSubtle", 11.5);
            words.ToolTip = name;
            figure.Children.Add(words);
            // evenly spread: the first at the left edge, the last at the right one
            heads.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heads.ColumnDefinitions.Add(new ColumnDefinition { Width = i < HeadStats.Length - 1 ? new GridLength(1, GridUnitType.Star) : new GridLength(0) });
            Put(heads, figure, i * 2);
        }

        heads.Margin = new Thickness(0, 0, 0, 8);
        body.Children.Add(heads);

        // where the guide says it is enough for now: a small flag behind the name (the gear calculator says the same)
        GearCalcData? data = GearCalcData.Load();
        bool flagged = false;
        StackPanel List(string title, string[] rows)
        {
            var list = new StackPanel();
            TextBlock head = Text(title, "Brush.TextMuted", 12, true);
            head.Margin = new Thickness(0, 0, 0, 3);
            list.Children.Add(head);
            foreach (string row in rows)
            {
                bool cap = data is not null && data.Caps.Keys.Any(token => data.StatName(token, "en") == row && data.AtCap(token, t => StatTotal(data.StatName(t, "en"), stats)));
                flagged |= cap;
                (string name, string value) = StatOf(row, stats);
                list.Children.Add(StatLine(name, value, cap));
            }

            return list;
        }

        Grid two = Columns(-1, 22, -1);
        Put(two, List(Loc("Profile.Offense"), AttackStats), 0);
        Put(two, List(Loc("Profile.Guard"), GuardStats), 2);
        body.Children.Add(two);

        Grid Line(bool head, params string[] cells)
        {
            Grid line = Columns(-1, 74, 74, 82);
            line.Height = head ? 18 : 21;
            if (!head)
            {
                Border above = RowLine();
                SetColumnSpan(above, 4);
                line.Children.Add(above);
            }

            for (int i = 0; i < cells.Length; i++)
            {
                TextBlock cell = Text(cells[i], head ? "Brush.TextMuted" : i == 0 ? "Brush.TextSubtle" : "Brush.Text", head ? 12 : 12.5, head || i > 0);
                cell.HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                Put(line, cell, i);
            }

            return line;
        }

        Grid against = Line(true, Loc("Profile.Against"), Loc("Profile.Monsters"), Loc("Hub.Stats.Bosses"), Loc("History.ColumnPlayers"));
        against.Margin = new Thickness(0, 7, 0, 0);
        body.Children.Add(against);
        foreach (string row in AgainstStats)
        {
            body.Children.Add(Line(false, new[] { StatOf(row, stats).Name }.Concat(new[] { "PvE ", "Boss ", "PvP " }.Select(who => StatOf(who + row, stats).Value)).ToArray()));
        }

        if (flagged)
        {
            Grid note = Columns(0, -1);
            note.Margin = new Thickness(0, 5, 0, 0);
            Put(note, Flag(), 0);
            TextBlock words = Wrapped(Loc("Profile.CapNote"), "Brush.TextMuted", 11.5);
            words.Margin = new Thickness(5, 0, 0, 0);
            Put(note, words, 1);
            body.Children.Add(note);
        }

        return Section(Loc("Character.StatSheet"), null, MoreLink(Loc("Profile.AllStats"), () => ShowTab("stats")), body, padding);
    }

    private static Path Flag()
    {
        Path flag = Icon("flag", 12, null, 2);
        flag.Stroke = Ink("Brush.Accent");
        return flag;
    }

    private static Grid StatLine(string name, string value, bool flag)
    {
        Grid line = Columns(0, 0, -1);
        line.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        line.ColumnDefinitions[2].Width = GridLength.Auto;
        line.Height = 21;
        Border above = RowLine();
        SetColumnSpan(above, 3);
        line.Children.Add(above);
        var words = new Fitted(Text(name, "Brush.TextSubtle", 12.5)) { ToolTip = name };
        var label = new DockPanel { LastChildFill = false };
        if (flag)
        {
            Path mark = Flag();
            mark.Margin = new Thickness(5, 0, 0, 0);
            label.Children.Add(words);
            label.Children.Add(mark);
        }
        else
        {
            label.LastChildFill = true;
            label.Children.Add(words);
        }

        Put(line, label, 0);
        TextBlock number = Text(value, "Brush.Text", 12.5, true);
        number.Margin = new Thickness(6, 0, 0, 0);
        Put(line, number, 2);
        return line;
    }

    // ---------------------------------------------------------------- the boards

    private Border BoardsCard(Shown v)
    {
        var padding = new Thickness(16, 10, 16, 10);
        if (v.Boards.Count == 0)
        {
            return Section(Loc("Profile.Daevanion"), null, null, Wrapped(Loc(HasNoBoards(v) ? "Profile.Boards.None" : "Profile.Unknown"), "Brush.TextMuted", 12.5), padding);
        }

        return Section(Loc("Profile.Daevanion"), Loc("Profile.Boards.Sub"), MoreLink(Loc("Profile.AllBoards"), () => ShowTab("board")), BoardRow(v, -1), padding);
    }

    /// <summary>The Lord a board belongs to: the last digit of its id, whatever the class.</summary>
    internal static string BoardTitle(int boardId) => boardId % 10 is >= 1 and <= 8 ? Loc("Profile.Board." + boardId % 10) : Aion2DaevanionCatalog.BoardName(boardId);

    /// <summary>All boards in small with their points, to click; <paramref name="chosen"/> is marked.</summary>
    private Grid BoardRow(Shown v, int chosen)
    {
        Grid row = Columns(v.Boards.Select(_ => -1.0).ToArray());
        for (int i = 0; i < v.Boards.Count; i++)
        {
            Aion2DaevanionBoard board = v.Boards[i];
            int points = Aion2DaevanionCatalog.Summarize(board.BoardId, board.NodeIds).ActivePoints, all = Aion2DaevanionCatalog.TotalPoints(board.BoardId), index = i;
            var stack = new StackPanel();
            stack.Children.Add(new Viewbox { Child = new BoardPicture(board) { Width = 62, Height = 62 }, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(4, 0, 4, 4), HorizontalAlignment = HorizontalAlignment.Center });
            string title = BoardTitle(board.BoardId);
            TextBlock name = Text(title, "Brush.Text", 11.5, true);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            TextBlock count = Text("", "Brush.TextMuted", 11);
            count.HorizontalAlignment = HorizontalAlignment.Center;
            count.Inlines.Add(new Run(points.ToString(CultureInfo.CurrentCulture)) { FontWeight = FontWeights.SemiBold, Foreground = Ink(all > 0 && points < 0.3 * all ? "Brush.Danger" : "Brush.Heal") });
            count.Inlines.Add(new Run(" / " + all.ToString(CultureInfo.CurrentCulture)));
            stack.Children.Add(name);
            stack.Children.Add(count);
            var frame = new Border { CornerRadius = new CornerRadius(8), Padding = chosen < 0 ? default : new Thickness(0, 7, 0, 5), Background = Brushes.Transparent, Child = stack };
            if (i == chosen)
            {
                frame.SetResourceReference(Border.BackgroundProperty, "Brush.ControlRaised");
            }

            Put(row, new PlainButton(frame, $"{title} {points} / {all}", () =>
            {
                _board = index;
                ShowTab("board");
            }), i);
        }

        return row;
    }

    /// <summary>A board in small: every node a square in the colour of its rarity, dark while it is not set.</summary>
    private sealed class BoardPicture : FrameworkElement
    {
        private readonly List<(int Row, int Col, Brush Fill)> _nodes;

        private readonly int _side;

        public BoardPicture(Aion2DaevanionBoard board)
        {
            IReadOnlyList<Aion2DaevanionNode> nodes = Aion2DaevanionCatalog.NodesOfBoard(board.BoardId);
            var set = board.NodeIds.ToHashSet();
            Brush off = Solid(ThemeManager.Mix(Tone("Brush.Panel"), Tone("Brush.TextMuted"), 0.16));
            int row = nodes.Select(n => n.Row).DefaultIfEmpty().Min(), column = nodes.Select(n => n.Col).DefaultIfEmpty().Min();
            _side = nodes.Select(n => n.Row).DefaultIfEmpty().Max() - row + 1;
            _nodes = nodes.Select(n => (n.Row - row, n.Col - column, n.Type != "Start" && !set.Contains(n.Id) ? off : Solid(n.Type == "Start" ? Tone("Brush.Text") : n.Grade switch
            {
                "Rare" => Color.FromRgb(0x4F, 0xC9, 0x77), "Legend" => Color.FromRgb(0x4A, 0x9F, 0xF0), "Unique" => Color.FromRgb(0xFF, 0x9A, 0x3D), _ => Tone("Brush.TextSubtle"),
            }))).ToList();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double cell = Math.Min(ActualWidth, ActualHeight) / _side;
            foreach ((int row, int column, Brush fill) in _nodes)
            {
                dc.DrawRoundedRectangle(fill, null, new Rect((column + 0.08) * cell, (row + 0.08) * cell, 0.84 * cell, 0.84 * cell), 0.2 * cell, 0.2 * cell);
            }
        }
    }

    // ---------------------------------------------------------------- species knowledge and arcana

    /// <summary>The colours of the quality of an effect: white, green, blue, gold, orange, as in the game's pet window.</summary>
    private static Color QualityColor(int kind) => kind switch
    {
        2 => Color.FromRgb(0x5B, 0xD3, 0x6B), 3 => Color.FromRgb(0x4A, 0xA8, 0xFF), 4 => Color.FromRgb(0xFF, 0xC9, 0x4D), 5 => Color.FromRgb(0xFF, 0x8A, 0x3D), _ => Color.FromRgb(0xD9, 0xDD, 0xE0),
    };

    private static Border QualityMark(int kind) => new() { Width = 11, Height = 11, CornerRadius = new CornerRadius(3), Background = Solid(QualityColor(kind)), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The nine places the game shows of a species (a second page the game sends is not shown in the game).</summary>
    private static List<Aion2SpeciesEffect> Places(Aion2SpeciesKnowledge k) => k.Effects.Where(e => e.Page == 1).OrderBy(e => e.Slot).ToList();

    private Border SpeciesCard(Shown v)
    {
        var padding = new Thickness(14, 10, 14, 10);
        if (v.Species.Count == 0)
        {
            return Section(Loc("Hub.Species"), null, null, Wrapped(Loc("Profile.Unknown"), "Brush.TextMuted", 12), padding, 5);
        }

        var body = new StackPanel();
        List<TextBlock> names = v.Species.OrderBy(s => s.SpeciesId).Select(k => Text(Aion2Artwork.SpeciesName(k.SpeciesId, UiLanguage), "Brush.TextSubtle", 12.5)).ToList();
        double widest = names.Max(WidthOf);
        foreach ((Aion2SpeciesKnowledge k, TextBlock species) in v.Species.OrderBy(s => s.SpeciesId).Zip(names))
        {
            Grid line = Columns(Math.Max(56, widest + 8), -1, 0);
            line.Height = 19;
            Put(line, species, 0);
            var places = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (Aion2SpeciesEffect e in Places(k))
            {
                (string name, bool percent) = Aion2Artwork.SpeciesStat(e.StatId, UiLanguage);
                Border mark = QualityMark(e.Kind);
                mark.Margin = new Thickness(0, 0, 3, 0);
                mark.ToolTip = $"{name.TrimEnd(' ', '+')} {StatValueText(e.Value, percent)}" + (e.Kind is >= 1 and <= 5 ? " · " + Loc("Profile.Grade." + e.Kind) : "");
                places.Children.Add(mark);
            }

            Put(line, new Viewbox { Child = places, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 5, 0) }, 1);
            Put(line, WithNumber("PetFarm.Level", k.Level, 12.5), 2);
            body.Children.Add(line);
        }

        List<Aion2SpeciesEffect> all = v.Species.SelectMany(Places).ToList();
        int weak = all.Count(e => e.Kind < 3);
        TextBlock note = Wrapped(weak == 0 ? Loc("Profile.Species.Strong") : Say(weak == 1 ? "Profile.Species.WeakOne" : "Profile.Species.Weak", weak, all.Count), "Brush.TextMuted", 11.5, 15);
        note.Margin = new Thickness(0, 5, 0, 0);
        body.Children.Add(note);

        // what it all adds up to: the two largest percentages
        List<string> sums = all.Select(e => (Stat: Aion2Artwork.SpeciesStat(e.StatId, UiLanguage), e.Value)).Where(x => x.Stat.Percent).GroupBy(x => x.Stat.Name).Select(g => (Name: g.Key.TrimEnd(' ', '+'), Value: g.Sum(x => x.Value)))
            .OrderByDescending(x => x.Value).Take(2).Select(x => $"{OneDigit(x.Value / 100.0)} {x.Name}").ToList();
        if (sums.Count > 0)
        {
            TextBlock sum = Wrapped(Say("Profile.Species.Sum", sums.Aggregate((a, b) => Say("Profile.And", a, b))), "Brush.TextSubtle", 11.5, 15);
            sum.Margin = new Thickness(0, 4, 0, 0);
            body.Children.Add(sum);
        }

        return Section(Loc("Hub.Species"), null, null, body, padding, 5);
    }

    private Border ArcanaCard(Shown v)
    {
        var padding = new Thickness(14, 10, 14, 10);
        if (v.Arcana.Count == 0)
        {
            return Section(Loc("Hub.Arcana"), null, null, Wrapped(Loc(v.Gear.Count == 0 ? "Profile.Unknown" : "Profile.Arcana.None"), "Brush.TextMuted", 12), padding, 5);
        }

        Grid cards = Columns(Enumerable.Repeat(-1.0, ArcanaPlaces).ToArray());
        for (int i = 0; i < ArcanaPlaces; i++)
        {
            GearRow? g = v.Arcana.ElementAtOrDefault(i);
            if (g is null)
            {
                Put(cards, EmptyPlace(33, 8), i);
                continue;
            }

            (FrameworkElement framed, Border rim) = Rimmed(ItemPicture(g.Item.ItemId, GradeColor(g.Info?.Grade ?? 1), 33, 8), 8);
            (Border level, _) = CornerBadge("+" + g.Item.Enchant);
            (Border adds, TextBlock number) = CornerBadge("");
            adds.Visibility = Visibility.Hidden;
            var card = new Grid { HorizontalAlignment = HorizontalAlignment.Center, ToolTip = ItemTooltip(g), Children = { framed, level, adds } };
            _sources.Add(new Source(g.Item, card, rim, adds, number, level, true));
            Put(cards, card, i);
        }

        cards.Margin = new Thickness(-6, 0, -6, 8);
        var body = new StackPanel { Children = { cards } };
        if (v.Arcana.GroupBy(a => Aion2ArcanaCatalog.SetOf(a.Item.ItemId)).OrderByDescending(g => g.Count()).Select(g => (Set: Aion2ArcanaCatalog.SetFor(g.First().Item.ItemId), Count: g.Count())).FirstOrDefault(x => x.Set is not null) is { Set: { } set, Count: var count })
        {
            TextBlock name = Wrapped(Say("Profile.Arcana.Set", Aion2ArcanaCatalog.Pick(set.Name, UiLanguage), count, ArcanaPlaces), "Brush.Heal", 12.5, 16);
            name.FontWeight = FontWeights.SemiBold;
            name.Foreground = Ink("Brush.Heal");
            body.Children.Add(name);
            foreach (Aion2ArcanaSetEffect effect in set.Effects)
            {
                body.Children.Add(SetEffect(effect, count >= effect.Pieces, 11.5));
            }
        }

        return Section(Loc("Hub.Arcana"), null, null, body, padding, 5);
    }

    /// <summary>An effect of an arcana set: ticked once enough pieces are worn, else quiet.</summary>
    private static Grid SetEffect(Aion2ArcanaSetEffect effect, bool on, double size, bool needs = false)
    {
        Grid line = Columns(18, -1);
        line.Margin = new Thickness(0, 3, 0, 0);
        if (on)
        {
            Path tick = Icon("check", 13, null, 3);
            tick.Stroke = Ink("Brush.Heal");
            tick.VerticalAlignment = VerticalAlignment.Top;
            tick.HorizontalAlignment = HorizontalAlignment.Left;
            tick.Margin = new Thickness(0, 1, 0, 0);
            Put(line, tick, 0);
        }

        string pieces = Say("Profile.Arcana.With", effect.Pieces) + Marks.Colon, text = Aion2ArcanaCatalog.Pick(effect.Text, UiLanguage).Replace(" %", "\u00A0%").Replace("≥ ", "≥\u00A0");
        TextBlock words = Wrapped("", on ? "Brush.TextSubtle" : "Brush.TextMuted", size, size * 1.3);
        if (needs)
        {
            words.Inlines.Add(new Run(pieces) { FontWeight = FontWeights.SemiBold, Foreground = Solid(Tone(on ? "Brush.Text" : "Brush.TextSubtle")) });
        }

        words.Inlines.Add(new Run(text));
        words.ToolTip = pieces + text;
        Put(line, words, 1);
        return line;
    }

    /// <summary>The small number at the lower right corner of a picture.</summary>
    private static (Border Badge, TextBlock Number) CornerBadge(string text)
    {
        TextBlock number = Number(text, 11);
        number.Foreground = Solid(Tone("Brush.Accent"));
        number.LineHeight = 14;
        return (new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(0, 0, -5, -4), Background = Solid(ThemeManager.IsDark(Tone("Brush.Window")) ? Tone("Brush.Window") : Color.FromRgb(0x0A, 0x13, 0x1B)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Child = number }, number);
    }

    // ---------------------------------------------------------------- the strip at the bottom

    /// <summary>The colours of the grades of titles and wings, as on the website.</summary>
    private static Color GradeColor(string grade) => grade switch
    {
        "Rare" => Color.FromRgb(0x5B, 0xD3, 0x6B), "Epic" => Color.FromRgb(0xB4, 0x8C, 0xFF), "Legend" => Color.FromRgb(0x4A, 0xA8, 0xFF), "Unique" => Color.FromRgb(0xFF, 0xC9, 0x4D), "Special" => Color.FromRgb(0xFF, 0x5A, 0x4F),
        _ => Color.FromRgb(0x9D, 0xB3, 0xC2),
    };

    /// <summary>What the character carries for the looks and how much of it it has collected.</summary>
    private FrameworkElement Foot(Shown v)
    {
        var strip = new List<FrameworkElement>();
        string Own(string key, string name) => v.Owned.TryGetValue(key, out int count) ? $"{Loc(name)} · {Say("Profile.Collected", Whole(count))}" : Loc(name);
        void Part(string title, params FrameworkElement[] things)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Height = 18 };
            foreach (FrameworkElement thing in things)
            {
                thing.Margin = new Thickness(line.Children.Count == 0 ? 0 : 6, 0, 0, 0);
                line.Children.Add(thing);
            }

            strip.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(title, "Brush.TextMuted", 11.5), line } });
        }

        TextBlock Named(string name, string grade)
        {
            TextBlock words = Text(name, "Brush.Text", 12.5, true);
            words.Foreground = Solid(ThemeManager.Readable(GradeColor(grade)));
            return words;
        }

        TextBlock titles = Text("", "Brush.TextMuted", 12.5);
        foreach (Aion2TitleInfo title in v.Titles.OrderBy(t => t.Slot).Select(t => Aion2Titles.Find(t.TitleId, UiLanguage)).OfType<Aion2TitleInfo>())
        {
            if (titles.Inlines.Count > 0)
            {
                titles.Inlines.Add(new Run(" · "));
            }

            titles.Inlines.Add(new Run(title.Name) { FontWeight = FontWeights.SemiBold, Foreground = Solid(ThemeManager.Readable(GradeColor(title.Grade))) });
        }

        if (titles.Inlines.Count > 0 || v.Owned.ContainsKey("titles"))
        {
            Part(Own("titles", "Character.OwnedTitles"), titles);
        }

        FrameworkElement[] Wing(int id) => Aion2Wings.Find(id, UiLanguage) is not { } wing ? Array.Empty<FrameworkElement>()
            : OverlayPictures.Load(wing.IconPath) is { } picture ? new FrameworkElement[] { new Image { Source = picture, Width = 20, Height = 18 }, Named(wing.Name, wing.Grade) } : new FrameworkElement[] { Named(wing.Name, wing.Grade) };
        FrameworkElement[] worn = Wing(v.WingId), shown = v.WingSkinId > 0 ? Wing(v.WingSkinId) : Array.Empty<FrameworkElement>();
        if (worn.Length > 0 || v.Owned.ContainsKey("wings"))
        {
            Part(Own("wings", "Character.OwnedWings"), shown.Length == 0 ? worn : worn.Append(Text(Loc("Profile.Shown"), "Brush.TextMuted", 12.5)).Concat(shown).ToArray());
        }

        if (v.PetId > 0 && Aion2Pets.PetName(v.PetId, UiLanguage) is { } pet)
        {
            var what = new List<FrameworkElement> { Text(pet, "Brush.Text", 12.5, true) };
            if (v.PetLevel > 0)
            {
                what.Add(Text(Say("PetFarm.Level", v.PetLevel), "Brush.TextMuted", 12.5));
            }

            Part(v.PetCount > 0 ? $"{Loc("Profile.Pet")} · {Say("Profile.Collected", Whole(v.PetCount))}" : Loc("Profile.Pet"), what.ToArray());
        }

        if (v.Owned.TryGetValue("teleporters", out int teleporters))
        {
            Part(Loc("Character.OwnedTeleporters"), WithNumber("Profile.Collected", teleporters, 12.5));
        }

        if (strip.Count == 0)
        {
            return new Border();
        }

        if (RoomNow == Room.Small)
        {
            var wrap = new WrapPanel();
            strip.ForEach(part => part.Margin = new Thickness(0, 3, 26, 3));
            strip.ForEach(part => wrap.Children.Add(part));
            return Card(wrap, new Thickness(16, 5, 16, 5));
        }

        // the first at the left edge, the last at the right one, the others evenly between them
        Grid row = Columns(strip.SelectMany((_, i) => i == 0 ? new[] { 0.0 } : new[] { -1.0, 0 }).ToArray());
        for (int i = 0; i < strip.Count; i++)
        {
            Put(row, strip[i], i * 2);
        }

        Border card = Card(row, new Thickness(16, 0, 16, 0));
        card.Height = 42;
        return card;
    }
}
