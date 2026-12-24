using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AionDPS.Aion2;
using AionDPS.Data;

namespace AionDPS.Ui;

/// <summary>
/// The general checklist: what all characters of the account have left, side by side. On top the sums of what they own (Kinah, Enhance Stones, Hidden Cube keys, Odyle
/// energy) with a bar that shows each character's share, below one line per character with a chip for each content (entered, still open, locked). One body for the
/// window (the entry above the characters), the dashboard widget and the overlay.
/// </summary>
internal static class ChecklistOverview
{
    /// <summary>The key of the entry above the characters in the checklist window.</summary>
    internal const string AllKey = "*all*";

    private sealed record Column(string Heading, Func<TicketCharacter, IReadOnlyList<ChecklistRow>, Cell> Cell, double Width);

    /// <summary>What one content of one character says: the words, their colour ("locked": not open to it yet), the extra tickets of a done one, and for a number of missions how many of how many are done.</summary>
    private sealed record Cell(string Text, string Brush, int Extra = 0, (int Done, int All)? Part = null)
    {
        public const string LockedBrush = "locked";

        public bool Locked => Brush == LockedBrush;

        public bool Done => Brush == "Brush.Heal";
    }

    /// <summary>The checklist of all characters: dense for the overlay over the game (<paramref name="compact"/>), else in the look of the main window - as a widget, or as a page of its own
    /// (<paramref name="page"/>: on a card, with the Kinah of every character).</summary>
    internal static UIElement Build(bool compact, bool page = false)
    {
        LocalizationManager loc = LocalizationManager.Instance;
        string language = loc.Language;
        double size = compact ? 11 : 12.5;
        List<TicketCharacter> characters = CharacterOrder.Sort(Aion2Tickets.Snapshot()).Where(c => c.Tickets.Count > 0 && c.Level >= 0).ToList();
        var root = new StackPanel();
        if (characters.Count == 0)
        {
            root.Children.Add(Text(loc["Checklist.Empty"], "Brush.TextMuted", size));
            return root;
        }

        DateTime now = DateTime.Now;
        var rows = new Dictionary<string, List<ChecklistRow>>();
        foreach (TicketCharacter c in characters)
        {
            bool premium = Aion2Tickets.HasPremium(c, DateTime.UtcNow) != false;
            // what the character cannot enter yet (level, item level: the Abyss corridors need 1000) is not a task for it: the same rule as on its own page
            rows[c.Name] = ChecklistRows.Build(c, c.SavedAt.ToLocalTime(), now, premium, language)
                .Where(r => ChecklistWindow.Requirement(r.Key) is not { } need
                    || ((c.Level <= 0 || c.Level >= need.Level) && (c.ItemLevel <= 0 || c.ItemLevel >= need.ItemLevel)))
                .ToList();
        }

        if (compact)
        {
            root.Children.Add(Tiles(characters, language));
            root.Children.Add(Table(characters, rows, loc));
            return root;
        }

        var table = new FitRows { Head = 2 };
        table.Children.Add(SumTiles(characters, language));
        foreach (UIElement line in RowsOf(characters, rows, loc, page))
        {
            table.Children.Add(line);
        }

        return page ? HubLook.Card(table) : new QuietScroll(table);
    }

    // ───────────────────────────── the sums ─────────────────────────────

    private sealed record Sum(string Title, Dictionary<string, long> Values, long Shared)
    {
        public long Total => Values.Values.Sum() + Shared;
    }

    private static Sum[] Sums(List<TicketCharacter> characters, string language)
    {
        // the account storage is one for all characters: counted once (the newest reading of any of them)
        long kinahAccount = Aion2Kinah.AccountStorage() is { } ka ? ka.Bound + ka.Unbound : 0;
        long stonesAccount = Aion2Stones.AccountStorage() ?? 0;
        long keysAccount = characters.Select(c => Aion2CubeKeys.Get(c.Name)?.Account ?? 0).DefaultIfEmpty(0).Max();
        return new Sum[]
        {
            new(Aion2.Protocol.Aion2ItemNames.NameOf(Aion2Kinah.UnboundId, language) ?? "Kinah", Own(characters, c => Aion2Kinah.Get(c.Name) is { } k ? k.Inventory.Bound + k.Inventory.Unbound + k.CharacterStorage.Bound + k.CharacterStorage.Unbound : 0), kinahAccount),
            new(Aion2.Protocol.Aion2ItemNames.NameOf(Aion2Stones.ItemId, language) ?? "Enhance Stone", Own(characters, c => Aion2Stones.Get(c.Name) is { } s ? s.Inventory + s.CharacterStorage : 0), stonesAccount),
            new(CubeName(LocalizationManager.Instance), Own(characters, c => Aion2CubeKeys.Get(c.Name) is { } k ? k.Valid + k.Storage : 0), keysAccount),
            new(Aion2Tickets.Find(Aion2Tickets.OdyleId)?.ShortIn(language) ?? "Odyle", Own(characters, c => c.Tickets.TryGetValue(Aion2Tickets.OdyleId, out TicketValue v) ? v.Count : 0), 0),
        };
    }

    /// <summary>Who owns how much of a sum, the most first.</summary>
    private static string Shares(List<TicketCharacter> characters, Sum sum) => string.Join("\n", characters.Where(c => sum.Values[c.Name] > 0).OrderByDescending(c => sum.Values[c.Name]).Select(c => c.Name + ": " + Digits(sum.Values[c.Name]))
        .Concat(sum.Shared > 0 ? new[] { LocalizationManager.Instance["Checklist.StonesAccount"] + ": " + Digits(sum.Shared) } : Array.Empty<string>()));

    private static string Digits(long value) => value.ToString("N0", CultureInfo.CurrentCulture);

    private static UIElement Tiles(List<TicketCharacter> characters, string language)
    {
        Sum[] sums = Sums(characters, language);
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        for (int i = 0; i < sums.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var stack = new StackPanel();
            stack.Children.Add(Text(sums[i].Title, "Brush.TextMuted", 10.5));
            stack.Children.Add(Text(Digits(sums[i].Total), "Brush.Accent", 17, bold: true));
            stack.Children.Add(ShareBar(characters, sums[i]));
            Border tile = Card(stack);
            tile.Margin = new Thickness(i == 0 ? 0 : 3, 0, i == sums.Length - 1 ? 0 : 3, 0);
            tile.ToolTip = Shares(characters, sums[i]);
            Grid.SetColumn(tile, i);
            grid.Children.Add(tile);
        }

        return grid;
    }

    private static UIElement SumTiles(List<TicketCharacter> characters, string language)
    {
        var tiles = new TileGrid { MinTile = 160, MaxTile = 0 };
        foreach (Sum sum in Sums(characters, language))
        {
            var bar = new RoundedBox { Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 6, 0, 0), Child = Parts(characters, sum, 2) };
            bar.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
            Border tile = HubLook.Tile(sum.Title, HubLook.Number(Digits(sum.Total), 26), bar);
            tile.ToolTip = Shares(characters, sum);
            tiles.Children.Add(tile);
        }

        return tiles;
    }

    /// <summary>The name of the key without its "Key:" in front ("Hidden Cube"): short enough for a column.</summary>
    private static string CubeName(LocalizationManager loc)
    {
        string name = loc["Checklist.CubeKeys"];
        int colon = name.LastIndexOf(':');
        return colon >= 0 ? name[(colon + 1)..].Trim() : name;
    }

    private static Dictionary<string, long> Own(List<TicketCharacter> characters, Func<TicketCharacter, long> value) => characters.ToDictionary(c => c.Name, value);

    /// <summary>One bar split by the characters' shares, in their class colours (the account storage as a grey part).</summary>
    private static UIElement ShareBar(List<TicketCharacter> characters, Sum sum)
    {
        Grid bar = Parts(characters, sum, 0);
        bar.Height = 6;
        bar.ClipToBounds = true;
        var holder = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = bar };
        bar.Margin = new Thickness(0, 5, 0, 0);
        holder.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        return holder;
    }

    private static Grid Parts(List<TicketCharacter> characters, Sum sum, double gap)
    {
        var bar = new Grid();
        void Part(double weight, Brush brush)
        {
            var piece = new Border { Background = brush, Margin = new Thickness(bar.ColumnDefinitions.Count == 0 ? 0 : gap, 0, 0, 0) };
            Grid.SetColumn(piece, bar.ColumnDefinitions.Count);
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
            bar.Children.Add(piece);
        }

        foreach (TicketCharacter c in characters.OrderByDescending(c => sum.Values[c.Name]).Where(c => sum.Values[c.Name] > 0))
        {
            Part(sum.Values[c.Name], ClassOf(c) is { } className ? ClassBrushes.Solid(className) : Brushes.Gray);
        }

        if (sum.Shared > 0)
        {
            Part(sum.Shared, Brushes.SlateGray);
        }

        return bar;
    }

    private static string? ClassOf(TicketCharacter c) => c.ClassCode > 0 ? Aion2.Protocol.Aion2SkillNames.ClassFromCode(c.ClassCode) : null;

    // ───────────────────────────── one line per character, in the look of the main window ─────────────────────────────

    /// <summary>A row of the table: the character, then the contents evenly over the rest of the width (every row and the head share out the same width in the same way, so the columns stand under each other).</summary>
    private static Grid RowGrid(int contents)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star), MinWidth = 110, MaxWidth = 196 });
        for (int i = 0; i < contents; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        return grid;
    }

    /// <summary>The line of headings, then a row per character.</summary>
    private static IEnumerable<UIElement> RowsOf(List<TicketCharacter> characters, Dictionary<string, List<ChecklistRow>> rows, LocalizationManager loc, bool page)
    {
        List<Column> columns = Columns(rows, loc, withKinah: page, always: true);
        Grid heads = RowGrid(columns.Count);
        heads.Margin = new Thickness(0, 10, 0, 0);
        TextBlock first = HubLook.Text(loc["Checklist.Character"], "Brush.TextMuted", 12, true);
        first.Margin = new Thickness(10, 0, 4, 7);
        first.VerticalAlignment = VerticalAlignment.Bottom;
        heads.Children.Add(first);
        for (int i = 0; i < columns.Count; i++)
        {
            TextBlock head = HubLook.Text(columns[i].Heading, "Brush.TextMuted", 12, true);
            head.TextWrapping = TextWrapping.Wrap;
            head.TextAlignment = TextAlignment.Center;
            head.MaxWidth = columns[i].Heading.Split(' ').Any(w => w.Length > 15) ? 140 : 100; // two short lines rather than one long one, and no word in two parts
            head.LineHeight = 16;
            // in a narrow table the heading shrinks with its column
            var place = new Viewbox { Child = head, StretchDirection = StretchDirection.DownOnly, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(2, 0, 2, 7), ToolTip = columns[i].Heading };
            Grid.SetColumn(place, i + 1);
            heads.Children.Add(place);
        }

        yield return heads;
        string? current = characters.FirstOrDefault(c => string.Equals(c.Name, Aion2Tickets.CurrentName, StringComparison.OrdinalIgnoreCase))?.Name ?? characters.MaxBy(c => c.SavedAt)?.Name;
        foreach (TicketCharacter c in characters)
        {
            string? className = ClassOf(c);
            Grid row = RowGrid(columns.Count);
            if (c.Name == current)
            {
                // the character that is played (else the last one): a faint light of its class colour from the left
                Color tone = className is not null && ClassBrushes.Solid(className) is SolidColorBrush solid ? solid.Color : Colors.Gray;
                row.Background = new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb(0x24, tone.R, tone.G, tone.B), 0), new(Color.FromArgb(0, tone.R, tone.G, tone.B), 0.5) }, 0);
            }

            Border line = HubLook.RowLine();
            Grid.SetColumnSpan(line, columns.Count + 1);
            row.Children.Add(line);
            var who = new DockPanel { Margin = new Thickness(10, 0, 4, 0) };
            if (className is not null && new ClassIconConverter().Convert(className, typeof(ImageSource), null, CultureInfo.CurrentCulture) is ImageSource icon)
            {
                var emblem = new Image { Source = icon, Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(emblem, BitmapScalingMode.HighQuality);
                who.Children.Add(emblem);
            }

            TextBlock name = HubLook.Text(c.Name, "Brush.Text", 13.5);
            name.FontWeight = FontWeights.Bold;
            name.LineHeight = 16;
            name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            if (className is not null)
            {
                name.Foreground = ClassBrushes.Name(className);
            }

            TextBlock about = HubLook.Text((className is not null ? ClassCatalog.DisplayName(className, loc.Language) + " · " : "") + c.Level.ToString(CultureInfo.CurrentCulture), "Brush.TextMuted", 11);
            about.LineHeight = 13;
            about.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(name);
            names.Children.Add(about);
            who.Children.Add(names);
            row.Children.Add(who);
            for (int i = 0; i < columns.Count; i++)
            {
                // in a narrow table a pill shrinks with its column instead of being cut off
                var cell = new Viewbox { Child = Look(columns[i].Cell(c, rows[c.Name])), StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(2, 1, 2, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(cell, i + 1);
                row.Children.Add(cell);
            }

            yield return row;
        }
    }

    /// <summary>A cell in the look of the main window: a lock, a green tick (with the extra tickets), a pill with what is left, a number over a bar, or a plain number.</summary>
    private static FrameworkElement Look(Cell cell)
    {
        FrameworkElement look;
        if (cell.Locked)
        {
            look = new Border { Background = Brushes.Transparent, Padding = new Thickness(8, 4, 8, 4), Child = HubLook.Icon("lock", 14, "Brush.IconDim", 1.7) };
        }
        else if (cell.Part is { } part)
        {
            var number = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12.5, FontWeight = FontWeights.Bold };
            number.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            number.Inlines.Add(new System.Windows.Documents.Run(part.Done.ToString(CultureInfo.CurrentCulture)));
            var of = new System.Windows.Documents.Run("/" + part.All) { FontSize = 11, FontWeight = FontWeights.Normal };
            of.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Brush.TextMuted");
            number.Inlines.Add(of);
            Grid bar = HubLook.Bar((double)part.Done / Math.Max(1, part.All), cell.Done ? "Brush.Heal" : "Brush.Accent", 4);
            bar.Margin = new Thickness(0, 2, 0, 0);
            var stack = new StackPanel { Width = 64 };
            stack.Children.Add(number);
            stack.Children.Add(bar);
            look = stack;
        }
        else if (cell.Done)
        {
            look = HubLook.Pill(cell.Extra > 0 ? "+" + cell.Extra : "", "Brush.Heal", "check", minWidth: 76);
        }
        else if (cell.Brush is "Brush.Accent" or "Brush.Danger")
        {
            look = HubLook.Pill(cell.Text, cell.Brush, minWidth: 76);
        }
        else
        {
            look = HubLook.Number(cell.Text, cell.Text.Length > 8 ? 14 : 17, cell.Brush);
        }

        if (cell.Locked || cell.Done)
        {
            look.ToolTip = cell.Text; // the word for the symbol
        }

        return look;
    }

    // ───────────────────────────── one line per character ─────────────────────────────

    /// <summary>The contents a character has something to do in, as columns. The event missions stand there only while the game lists them for a character (in the overlay also only when they are switched on).</summary>
    private static List<Column> Columns(Dictionary<string, List<ChecklistRow>> rows, LocalizationManager loc, bool withKinah, bool always)
    {
        string language = loc.Language;
        TicketDef? Def(int id) => Aion2Tickets.Find(id);
        string Short(int id, string fallback) => Def(id)?.ShortIn(language) ?? fallback;
        var columns = new List<Column>
        {
            new(loc["Checklist.AllCorridors"], (_, r) => Corridors(r.Where(x => x.Key.StartsWith("corridor:", StringComparison.Ordinal)).ToList(), loc), 84),
            new(Short(101, "Daily Dungeon"), (_, r) => Ticket(r, "ticket:101", loc), 84),
            new(Short(80000001, "Ascension"), (_, r) => Ticket(r, "ticket:80000001", loc), 84),
            new(Short(4, "Nightmare"), (_, r) => Ticket(r, "ticket:4", loc), 84),
            new(Short(1, "Shugofesta"), (_, r) => Ticket(r, "ticket:1", loc), 84),
            new(Short(8, "Dimensional Invasion"), (_, r) => Ticket(r, "ticket:8", loc), 84),
            new(loc["Checklist.EventAll"], (_, r) => EventMissions(r, loc), 96),
            new(CubeName(loc), (c, _) => Aion2CubeKeys.Get(c.Name) is not { } k ? new("–", "Brush.TextDisabled") : new(Digits(k.Valid + k.Storage), k.Valid + k.Storage == 0 ? "Brush.TextDisabled" : "Brush.Text"), 70),
        };
        if (withKinah)
        {
            columns.Add(new(Aion2.Protocol.Aion2ItemNames.NameOf(Aion2Kinah.UnboundId, language) ?? "Kinah", (c, _) => new(Aion2Kinah.Get(c.Name) is { } k ? Digits(k.Inventory.Bound + k.Inventory.Unbound + k.CharacterStorage.Bound + k.CharacterStorage.Unbound) : "–", "Brush.Text"), 110));
        }

        if (!rows.Values.Any(r => r.Any(x => x.Key.StartsWith("weekly:event", StringComparison.Ordinal))) || (!always && !ChecklistRows.IsPicked(ChecklistRows.EventPickKey)))
        {
            columns.RemoveAll(c => c.Heading == loc["Checklist.EventAll"]);
        }

        return columns;
    }

    private static UIElement Table(List<TicketCharacter> characters, Dictionary<string, List<ChecklistRow>> rows, LocalizationManager loc)
    {
        const double size = 11;
        List<Column> columns = Columns(rows, loc, withKinah: true, always: false);
        // no empty column: a content none of the characters has (an older client's list)
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
        foreach (Column column in columns)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(column.Width * 0.86) });
        }

        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < columns.Count; i++)
        {
            TextBlock head = Text(columns[i].Heading, "Brush.TextMuted", 10, bold: true);
            head.Margin = new Thickness(0, 0, 6, 6);
            head.VerticalAlignment = VerticalAlignment.Bottom;
            head.TextWrapping = TextWrapping.Wrap;
            head.ToolTip = columns[i].Heading;
            Grid.SetColumn(head, i + 1);
            grid.Children.Add(head);
        }

        int firstPlain = columns.FindIndex(c => c.Heading == CubeName(loc)); // from the Hidden Cube keys on the columns are plain numbers
        int row = 1;
        foreach (TicketCharacter c in characters)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            string? className = ClassOf(c);
            var who = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 6, 3) };
            if (className is not null && new ClassIconConverter().Convert(className, typeof(ImageSource), null, CultureInfo.CurrentCulture) is ImageSource icon)
            {
                who.Children.Add(new Image { Source = icon, Width = 15, Height = 15, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            }

            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock name = Text(c.Name, "Brush.Text", size + 0.5, bold: true);
            if (className is not null)
            {
                name.Foreground = ClassBrushes.Solid(className);
            }

            names.Children.Add(name);
            who.Children.Add(names);
            Grid.SetRow(who, row);
            grid.Children.Add(who);
            for (int i = 0; i < columns.Count; i++)
            {
                Cell content = columns[i].Cell(c, rows[c.Name]);
                UIElement cell = i >= firstPlain ? Text(content.Text, content.Text == "0" ? "Brush.Danger" : "Brush.Text", size, bold: true) : Chip(content.Text + (content.Extra > 0 ? " +" + content.Extra : ""), content.Brush);
                if (cell is FrameworkElement fe)
                {
                    fe.VerticalAlignment = VerticalAlignment.Center;
                    fe.HorizontalAlignment = HorizontalAlignment.Left;
                    fe.Margin = new Thickness(0, 3, 4, 3);
                }

                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, i + 1);
                grid.Children.Add(cell);
            }

            if (row < characters.Count)
            {
                var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0.6 };
                line.SetResourceReference(Border.BackgroundProperty, "Brush.Border");
                Grid.SetRow(line, row);
                Grid.SetColumnSpan(line, columns.Count + 1);
                grid.Children.Add(line);
            }

            row++;
        }

        return Card(grid);
    }

    private static Cell Corridors(List<ChecklistRow> corridors, LocalizationManager loc)
    {
        List<ChecklistRow> counted = corridors.Where(r => r.Cap > 0).ToList();
        if (counted.Count == 0)
        {
            return new(loc["Checklist.AllLocked"], Cell.LockedBrush);
        }

        int done = counted.Sum(r => r.Used);
        int all = counted.Sum(r => r.Cap);
        return new(done >= all ? loc["Checklist.AllDone"] : done + " / " + all, done >= all ? "Brush.Heal" : done > 0 ? "Brush.Accent" : "Brush.Danger");
    }

    /// <summary>The event missions of the week: how many of the ten are done.</summary>
    private static Cell EventMissions(IReadOnlyList<ChecklistRow> rows, LocalizationManager loc)
    {
        List<ChecklistRow> events = rows.Where(r => r.Key.StartsWith("weekly:event", StringComparison.Ordinal)).ToList();
        if (events.Count == 0)
        {
            return new(loc["Checklist.AllLocked"], Cell.LockedBrush);
        }

        int done = events.Count(r => r.Used >= r.Cap);
        return new(done + " / " + events.Count, done >= events.Count ? "Brush.Heal" : done > 0 ? "Brush.Accent" : "Brush.Danger", Part: (done, events.Count));
    }

    private static Cell Ticket(IReadOnlyList<ChecklistRow> rows, string key, LocalizationManager loc)
    {
        ChecklistRow? row = rows.FirstOrDefault(r => r.Key == key);
        if (row is null || row.State == ChecklistState.Locked)
        {
            return new(loc["Checklist.AllLocked"], Cell.LockedBrush);
        }

        return row.State switch
        {
            ChecklistState.Open => new(string.Format(CultureInfo.CurrentCulture, loc["Checklist.AllOpen"], row.FreeLeft), row.Used == 0 ? "Brush.Danger" : "Brush.Accent"),
            ChecklistState.ExtraOnly => new(loc["Checklist.AllDone"], "Brush.Heal", row.Extra),
            _ => new(loc["Checklist.AllDone"], "Brush.Heal"),
        };
    }

    // ───────────────────────────── small parts ─────────────────────────────

    private static UIElement Chip(string text, string brush)
    {
        if (brush == Cell.LockedBrush)
        {
            return Text(text, "Brush.TextSubtle", 10.5);
        }

        var chip = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(6, 1, 6, 2), Child = Text(text, brush, 10.5, bold: true) };
        chip.SetResourceReference(Border.BorderBrushProperty, brush);
        return chip;
    }

    private static Border Card(UIElement child)
    {
        var border = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 6), Child = child };
        border.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        border.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        return border;
    }

    private static TextBlock Text(string text, string brush, double size, bool bold = false)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }
}
