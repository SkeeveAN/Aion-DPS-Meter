using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AionDPS.Aion2;
using AionDPS.Aion2.Protocol;
using AionDPS.History;
using AionDPS.Upload;
using static AionDPS.Ui.FightLook;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The tab "player": who somebody is and what they wore in the fight. The game tells the big pieces of others; the rest comes from aiondps.com, where the character is known there.</summary>
internal sealed partial class FightsPage
{
    private const double WhoWide = 286, PortraitHigh = 236, PieceHigh = 50;

    /// <summary>The power every character has in the 10 against 10 arena.</summary>
    private const int EvenedPower = 397228;

    private static readonly (string Title, int[] Slots)[] PieceColumns =
    {
        ("Fights.Player.Gear", new[] { 1, 2, 3, 4, 5, 6, 7, 19, 8 }), ("GearCalc.Group.jewelry", new[] { 10, 11, 12, 13, 14, 15, 16, 17, 22 }), ("Fights.Player.Runes", new[] { 23, 24, 41, 42, 43, 44, 45, 46 }),
    };

    /// <summary>The places of the "player appeared" frame in the numbers of the own equipment list.</summary>
    private static readonly Dictionary<int, int> SlotOfPlace = new() { [1] = 1, [2] = 3, [3] = 4, [4] = 5, [5] = 6, [6] = 7, [7] = 8, [8] = 19, [9] = 10, [10] = 11, [11] = 12 };

    /// <summary>What aiondps.com holds of a player: asked once per page and player; null while the answer is on its way or when nothing is known there.</summary>
    private readonly Dictionary<(string Name, int Server), RemoteCharacter?> _remote = new();

    private RemoteCharacter? RemoteOf(FightPlayer p, int server)
    {
        if (server <= 0 || _services.Remote is not { } ask)
        {
            return null;
        }

        if (_remote.TryGetValue((p.Name, server), out RemoteCharacter? known))
        {
            return known;
        }

        _remote[(p.Name, server)] = null;
        Task<RemoteCharacter?> answer = ask(p.Name, server);
        if (answer.IsCompletedSuccessfully)
        {
            return _remote[(p.Name, server)] = answer.Result;
        }

        _ = Wait();
        return null;

        async Task Wait()
        {
            if (await answer is { } found && !_stopped)
            {
                _remote[(p.Name, server)] = found;
                RedrawPlayer();
            }
        }
    }

    private void RedrawPlayer()
    {
        if (!_stopped && _view == Seen.Report && _last.Tab == "player" && _model is { } m)
        {
            RenderTab(m);
        }
    }

    private static int PowerOf(FightModel m, FightPlayer p) => (m.Stay.SeenProfiles.GetValueOrDefault(p.Id)?.CombatPower ?? m.Stay.Players.GetValueOrDefault(p.Id)?.CombatPower) is > 0 and not EvenedPower and var power ? power : 0;

    private FrameworkElement PlayerTab(FightModel m, FightPlayer p, double height)
    {
        Aion2SeenProfile? seen = m.Stay.SeenProfiles.GetValueOrDefault(p.Id);
        int server = m.Stay.Players.GetValueOrDefault(p.Id)?.ServerId ?? 0;
        bool evened = (seen?.CombatPower ?? m.Stay.Players.GetValueOrDefault(p.Id)?.CombatPower) == EvenedPower;
        bool own = seen?.Gear.Count > 0;
        RemoteCharacter? remote = RemoteOf(p, server);

        var worn = new Dictionary<int, (int Item, int Plus, int Level)>();
        foreach (Aion2EquippedItem piece in own ? seen!.Gear : remote?.Gear ?? Array.Empty<Aion2EquippedItem>())
        {
            worn[piece.SlotIndex] = (piece.ItemId, piece.Enchant, piece.ItemLevel);
        }

        bool fromSite = !own && worn.Count > 0;
        foreach (Aion2WornItem piece in seen?.Worn ?? Array.Empty<Aion2WornItem>())
        {
            if (!own && SlotOfPlace.TryGetValue(piece.SlotIndex, out int slot))
            {
                worn[slot] = (piece.ItemId, piece.EnchantTotal, 0);
            }
        }

        FrameworkElement? note = null;
        if (evened)
        {
            TextBlock chip = Text(Loc("Details.Seen.Chip10v10"), "Brush.Accent", 12.5, true), why = Text(Loc("Details.Seen.EvenedNote"));
            (why.TextWrapping, why.MaxWidth) = (TextWrapping.Wrap, 420);
            chip.ToolTip = why;
            note = chip;
        }
        else if (fromSite)
        {
            string day = DateTime.TryParse(remote!.UpdatedAt, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime at) ? BestModel.ShortDay(at.ToLocalTime(), CultureInfo.CurrentCulture) : "–";
            TextBlock words = Text(Say("Fights.Player.FromSite", day), "Brush.TextMuted", 12.5), why = Text(Loc("Fights.Player.FromSite.Tip"));
            (why.TextWrapping, why.MaxWidth) = (TextWrapping.Wrap, 420);
            words.ToolTip = why;
            note = words;
        }

        Grid head = TabHead(m, p, note);
        Grid body = Columns(WhoWide, 18, -1);
        Put(body, WhoPanel(m, p, seen, server, remote, evened), 0);
        if (worn.Count == 0)
        {
            Put(body, Empty("shield", Loc("Fights.Player.NotSeen"), Loc("Fights.Player.NotSeenWhy")), 2);
        }
        else
        {
            Grid columns = Columns(-1, 12, -1, 12, -1);
            for (int i = 0; i < PieceColumns.Length; i++)
            {
                TextBlock title = Text(Loc(PieceColumns[i].Title), "Brush.TextMuted", 12.5, true);
                (title.Height, title.Margin) = (21, new Thickness(2, 0, 0, 0));
                var column = new StackPanel { Children = { title } };
                foreach (int slot in PieceColumns[i].Slots.Where(worn.ContainsKey))
                {
                    column.Children.Add(Piece(slot, worn[slot], p.ClassName));
                }

                Put(columns, column, 2 * i);
            }

            Put(body, new QuietScroll(columns, 10), 2);
        }

        body.Margin = new Thickness(-18, 0, 0, 0);
        var parts = new Grid();
        parts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        parts.RowDefinitions.Add(new RowDefinition());
        parts.Children.Add(head);
        SetRow(body, 1);
        parts.Children.Add(body);
        return parts;
    }

    private static FrameworkElement Piece(int slot, (int Item, int Plus, int Level) piece, string className)
    {
        Color grade = CharacterPage.GradeColors.GetValueOrDefault(Aion2ItemNames.GradeOf(piece.Item), CharacterPage.GradeColors[1]);
        Aion2ItemInfo? info = Aion2ItemCatalog.Find(piece.Item);
        string words = Aion2ItemNames.NameOf(piece.Item, LocalizationManager.Instance.Language) ?? info?.Name ?? $"#{piece.Item}";
        TextBlock name = Text(words, "Brush.Text", 13, true);
        (name.TextWrapping, name.TextTrimming, name.LineHeight, name.LineStackingStrategy, name.MaxHeight) = (TextWrapping.Wrap, TextTrimming.CharacterEllipsis, 16, LineStackingStrategy.BlockLineHeight, 32);
        var below = new StackPanel { Orientation = Orientation.Horizontal, Height = 16 };
        if (piece.Plus > 0)
        {
            TextBlock plus = Number($"+{piece.Plus}", 14.5);
            plus.Margin = new Thickness(0, 0, 7, 0);
            below.Children.Add(plus);
        }

        if (info is { ItemLevel: > 0 })
        {
            TextBlock level = Text(Say("PetFarm.Level", info.ItemLevel) + (piece.Level > info.ItemLevel ? $" (+{piece.Level - info.ItemLevel})" : ""), "Brush.TextSubtle", 12.5);
            level.Margin = new Thickness(0, -1.5, 0, 0);
            below.Children.Add(level);
        }

        Grid line = Columns(42, 9, -1);
        Put(line, ItemPicture(piece.Item, grade, 42, 7), 0);
        Put(line, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, below } }, 2);
        string kind = CharacterPage.SlotName(info?.Slot ?? CharacterPage.SlotKinds.GetValueOrDefault(slot) ?? "Arcana", className);
        var frame = new Border { Height = PieceHigh, Margin = new Thickness(0, 0, 0, 4), CornerRadius = new CornerRadius(9), Padding = new Thickness(4, 0, 6, 0), Child = line, ToolTip = $"{kind}{Marks.Colon}{words}" };
        frame.SetResourceReference(Border.BackgroundProperty, "Brush.RowAlt");
        return frame;
    }

    /// <summary>The left part: portrait, name, class, server and legion, combat power, and where that stands in the group.</summary>
    private FrameworkElement WhoPanel(FightModel m, FightPlayer p, Aion2SeenProfile? seen, int server, RemoteCharacter? remote, bool evened)
    {
        Color tone = OfClass(p.ClassName), panel = Tone("Brush.Panel"), deep = ThemeManager.Mix(panel, Tone("Brush.Window"), 0.25);
        bool hidden = ShownNames.Player(p.Name) != p.Name; // names switched off: nothing else that tells who it is
        var all = new Grid();
        BitmapImage? portrait = _services.Remote is null || hidden ? null : WhoCard.PortraitOf(p.Name, server);
        FrameworkElement picture;
        if (portrait is not null)
        {
            var image = new Image { Source = portrait, Width = WhoWide, Height = WhoWide, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            picture = new Canvas { Height = PortraitHigh, ClipToBounds = true, Children = { image }, OpacityMask = Gradient(new Point(0, 0), new Point(0, 1), (Colors.Black, 0.62), (Color.FromArgb(0, 0, 0, 0), 0.97)) };
        }
        else
        {
            FrameworkElement emblem = Emblem(p.ClassName, 132);
            (emblem.Margin, emblem.Opacity) = (new Thickness(0, 26, 0, 0), 0.9);
            emblem.VerticalAlignment = VerticalAlignment.Top;
            picture = new Grid { Height = PortraitHigh, Children = { emblem } };
        }

        picture.VerticalAlignment = VerticalAlignment.Top;
        all.Children.Add(picture);

        TextBlock name = Text(ShownNames.Player(p.Name), "Brush.Text", 25, true);
        var words = new StackPanel { Margin = new Thickness(18, PortraitHigh - 64, 18, 0), Children = { new Fitted(name) } };
        void Line(FrameworkElement? sign, params string?[] says)
        {
            string text = string.Join(" · ", says.Where(s => !string.IsNullOrEmpty(s)));
            if (text.Length == 0)
            {
                return;
            }

            Grid line = Columns(0, -1);
            line.Margin = new Thickness(0, 3, 0, 0);
            if (sign is not null)
            {
                sign.Margin = new Thickness(0, 0, 7, 0);
                Put(line, sign, 0);
            }

            Put(line, new Fitted(Text(text, "Brush.TextSubtle", 14)), 1);
            words.Children.Add(line);
        }

        int level = seen?.Level ?? remote?.Level ?? 0;
        string? legion = remote?.Guild is { Length: > 0 } guild && guild != "0" ? guild : p.IsYou ? Aion2Tickets.Snapshot().FirstOrDefault(c => c.Name == p.Name)?.Legion : null;
        Line(Emblem(p.ClassName, 22), ClassWord(p.ClassName), level > 0 ? Say("PetFarm.Level", level) : null);
        Line(null, server > 0 ? Aion2Servers.ShortNameOf(server, LocalizationManager.Instance.Language) : null, hidden ? null : legion);

        Grid numbers = Columns(-1, 10, -1);
        numbers.Margin = new Thickness(0, 9, 0, 6);
        void Big(int column, string value, string what, string brush)
        {
            var part = new StackPanel { Children = { new Fitted(Number(value, 26, brush)), new Fitted(Text(what, "Brush.TextSubtle", 12.5)) } };
            Put(numbers, part, column);
        }

        int power = PowerOf(m, p);
        Big(0, evened ? Loc("Details.Seen.Evened") : power > 0 ? Num(power) : "–", Loc("Details.Seen.CombatPower"), "Brush.Accent");
        Big(2, seen?.ItemLevel is > 0 and int gear ? Num(gear) : "–", Loc("Details.Seen.ItemLevel"), "Brush.Text");
        words.Children.Add(numbers);

        List<(FightPlayer Player, int Power)> group = m.Players.Select(q => (q, PowerOf(m, q))).Where(q => q.Item2 > 0).OrderByDescending(q => q.Item2).ToList();
        var rows = new StackPanel();
        foreach ((FightPlayer q, int value) in group)
        {
            Grid line = Columns(24, 9, -1, 0);
            line.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            line.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            FrameworkElement emblem = Emblem(q.ClassName, 24);
            SetRowSpan(emblem, 2);
            Put(line, emblem, 0);
            TextBlock who = Text(ShownNames.Player(q.Name), "Brush.Text", 13), number = Number(Num(value), 13.5, "Brush.Text");
            who.TextTrimming = TextTrimming.CharacterEllipsis;
            Put(line, who, 2);
            Put(line, number, 3);
            Grid bar = Bar((double)value / group[0].Power, "Brush.Accent", 5);
            ((Border)((Grid)bar.Children[1]).Children[0]).Background = Solid(OfClass(q.ClassName));
            SetRow(bar, 1);
            SetColumnSpan(bar, 2);
            Put(line, bar, 2);
            line.VerticalAlignment = VerticalAlignment.Center;
            bool chosen = ReferenceEquals(q, p);
            var frame = new Border { Height = 32, CornerRadius = new CornerRadius(7), Padding = new Thickness(6.5, 0, 6.5, 0), BorderThickness = new Thickness(1.5), Child = line, Background = chosen ? Solid(Chosen) : Brushes.Transparent, BorderBrush = chosen ? Solid(Gold) : Brushes.Transparent };
            var button = new PlainButton(frame, q.Name, () => ShowPlayer(q));
            if (!chosen)
            {
                button.MouseEnter += (_, _) => frame.Background = Solid(Clear(Tone("Brush.Text"), 0.08));
                button.MouseLeave += (_, _) => frame.Background = Brushes.Transparent;
            }

            rows.Children.Add(button);
        }

        var stack = new Grid { Children = { words } };
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.RowDefinitions.Add(new RowDefinition());
        if (group.Count > 1)
        {
            words.Children.Add(Text(Loc("Fights.Player.Power"), "Brush.TextMuted", 12.5, true));
            var list = new QuietScroll(rows) { Margin = new Thickness(10, 3, 10, 8) };
            SetRow(list, 1);
            stack.Children.Add(list);
        }

        all.Children.Add(stack);
        return new RoundedBox { CornerRadius = new CornerRadius(0, 12, 0, 12), Child = all, Background = Gradient(new Point(0, 0), new Point(0, 1), (ThemeManager.Mix(panel, tone, 0.34), 0), (deep, 0.58)) };
    }
}
