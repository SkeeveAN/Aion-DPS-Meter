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

    private sealed record Column(string Heading, Func<TicketCharacter, IReadOnlyList<ChecklistRow>, (string Text, string Brush)> Cell, double Width);

    internal static UIElement Build(bool compact)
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

        root.Children.Add(Tiles(characters, language, compact));
        root.Children.Add(Table(characters, rows, loc, compact));
        return root;
    }

    // ───────────────────────────── the sums ─────────────────────────────

    private static UIElement Tiles(List<TicketCharacter> characters, string language, bool compact)
    {
        LocalizationManager loc = LocalizationManager.Instance;
        // the account storage is one for all characters: counted once (the newest reading of any of them)
        long kinahAccount = Aion2Kinah.AccountStorage() is { } ka ? ka.Bound + ka.Unbound : 0;
        long stonesAccount = Aion2Stones.AccountStorage() ?? 0;
        long keysAccount = characters.Select(c => Aion2CubeKeys.Get(c.Name)?.Account ?? 0).DefaultIfEmpty(0).Max();
        var tiles = new (string Title, Dictionary<string, long> Values, long Shared)[]
        {
            (Aion2.Protocol.Aion2ItemNames.NameOf(Aion2Kinah.UnboundId, language) ?? "Kinah", Own(characters, c => Aion2Kinah.Get(c.Name) is { } k ? k.Inventory.Bound + k.Inventory.Unbound + k.CharacterStorage.Bound + k.CharacterStorage.Unbound : 0), kinahAccount),
            (Aion2.Protocol.Aion2ItemNames.NameOf(Aion2Stones.ItemId, language) ?? "Enhance Stone", Own(characters, c => Aion2Stones.Get(c.Name) is { } s ? s.Inventory + s.CharacterStorage : 0), stonesAccount),
            (CubeName(loc), Own(characters, c => Aion2CubeKeys.Get(c.Name) is { } k ? k.Valid + k.Storage : 0), keysAccount),
            (Aion2Tickets.Find(Aion2Tickets.OdyleId)?.ShortIn(language) ?? "Odyle", Own(characters, c => c.Tickets.TryGetValue(Aion2Tickets.OdyleId, out TicketValue v) ? v.Count : 0), 0),
        };

        var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        for (int i = 0; i < tiles.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (int i = 0; i < tiles.Length; i++)
        {
            (string title, Dictionary<string, long> values, long shared) = tiles[i];
            long total = values.Values.Sum() + shared;
            var stack = new StackPanel();
            stack.Children.Add(Text(title, "Brush.TextMuted", compact ? 10.5 : 12));
            TextBlock sum = Text(total.ToString("N0", CultureInfo.CurrentCulture), "Brush.Accent", compact ? 17 : 23, bold: true);
            stack.Children.Add(sum);
            stack.Children.Add(ShareBar(characters, values, shared, total, compact));
            Border tile = Card(stack, compact);
            tile.Margin = new Thickness(i == 0 ? 0 : 3, 0, i == tiles.Length - 1 ? 0 : 3, 0);
            tile.ToolTip = string.Join("\n", characters.Where(c => values[c.Name] > 0).OrderByDescending(c => values[c.Name]).Select(c => c.Name + ": " + values[c.Name].ToString("N0", CultureInfo.CurrentCulture))
                .Concat(shared > 0 ? new[] { loc["Checklist.StonesAccount"] + ": " + shared.ToString("N0", CultureInfo.CurrentCulture) } : Array.Empty<string>()));
            Grid.SetColumn(tile, i);
            grid.Children.Add(tile);
        }

        return grid;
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
    private static UIElement ShareBar(List<TicketCharacter> characters, Dictionary<string, long> values, long shared, long total, bool compact)
    {
        var bar = new Grid { Height = compact ? 6 : 8, Margin = new Thickness(0, 5, 0, 0), ClipToBounds = true };
        var holder = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = bar };
        holder.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        int column = 0;
        void Part(double weight, Brush brush)
        {
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
            var piece = new Border { Background = brush };
            Grid.SetColumn(piece, column++);
            bar.Children.Add(piece);
        }

        if (total > 0)
        {
            foreach (TicketCharacter c in characters.OrderByDescending(c => values[c.Name]))
            {
                if (values[c.Name] > 0)
                {
                    string? className = c.ClassCode > 0 ? Aion2.Protocol.Aion2SkillNames.ClassFromCode(c.ClassCode) : null;
                    Part(values[c.Name], className is not null ? ClassBrushes.Solid(className) : Brushes.Gray);
                }
            }

            if (shared > 0)
            {
                Part(shared, Brushes.SlateGray);
            }
        }

        return holder;
    }

    // ───────────────────────────── one line per character ─────────────────────────────

    private static UIElement Table(List<TicketCharacter> characters, Dictionary<string, List<ChecklistRow>> rows, LocalizationManager loc, bool compact)
    {
        string language = loc.Language;
        double size = compact ? 11 : 12.5;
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
            new(CubeName(loc), (c, _) => (Aion2CubeKeys.Get(c.Name) is { } k ? (k.Valid + k.Storage).ToString("N0", CultureInfo.CurrentCulture) : "–", Aion2CubeKeys.Get(c.Name) is { } k2 && k2.Valid + k2.Storage == 0 ? "Brush.Danger" : "Brush.Text"), 70),
            new(Aion2.Protocol.Aion2ItemNames.NameOf(Aion2Kinah.UnboundId, language) ?? "Kinah", (c, _) => (Aion2Kinah.Get(c.Name) is { } k ? (k.Inventory.Bound + k.Inventory.Unbound + k.CharacterStorage.Bound + k.CharacterStorage.Unbound).ToString("N0", CultureInfo.CurrentCulture) : "–", "Brush.Text"), 110),
        };
        // the event missions only while the game lists them for a character; the widget shows the column only when it is switched on
        if (!rows.Values.Any(r => r.Any(x => x.Key.StartsWith("weekly:event", StringComparison.Ordinal))) || (compact && !ChecklistRows.IsPicked(ChecklistRows.EventPickKey)))
        {
            columns.RemoveAll(c => c.Heading == loc["Checklist.EventAll"]);
        }

        // no empty column: a content none of the characters has (an older client's list)
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
        foreach (Column column in columns)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(column.Width * (compact ? 0.86 : 1)) });
        }

        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < columns.Count; i++)
        {
            TextBlock head = Text(columns[i].Heading, "Brush.TextMuted", compact ? 10 : 11, bold: true);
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
            string? className = c.ClassCode > 0 ? Aion2.Protocol.Aion2SkillNames.ClassFromCode(c.ClassCode) : null;
            var who = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 6, 3) };
            if (className is not null && new ClassIconConverter().Convert(className, typeof(ImageSource), null, CultureInfo.CurrentCulture) is ImageSource icon)
            {
                who.Children.Add(new Image { Source = icon, Width = compact ? 15 : 19, Height = compact ? 15 : 19, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            }

            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock name = Text(c.Name, "Brush.Text", size + 0.5, bold: true);
            if (className is not null)
            {
                name.Foreground = ClassBrushes.Solid(className);
            }

            names.Children.Add(name);
            if (!compact)
            {
                string info = (className is not null ? ClassCatalog.DisplayName(className, language) + " · " : "") + string.Format(CultureInfo.CurrentCulture, loc["Checklist.Level"], c.Level);
                names.Children.Add(Text(info, "Brush.TextSubtle", 10));
            }

            who.Children.Add(names);
            Grid.SetRow(who, row);
            grid.Children.Add(who);
            for (int i = 0; i < columns.Count; i++)
            {
                (string text, string brush) = columns[i].Cell(c, rows[c.Name]);
                UIElement cell = brush is "Brush.Text" or "Brush.Danger" && i >= firstPlain ? Text(text, brush, size, bold: true) : Chip(text, brush, compact);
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

        return Card(grid, compact);
    }

    private static (string, string) Corridors(List<ChecklistRow> corridors, LocalizationManager loc)
    {
        List<ChecklistRow> counted = corridors.Where(r => r.Cap > 0).ToList();
        if (counted.Count == 0)
        {
            return (loc["Checklist.AllLocked"], "locked");
        }

        int done = counted.Sum(r => r.Used);
        int all = counted.Sum(r => r.Cap);
        return (done >= all ? loc["Checklist.AllDone"] : done + " / " + all, done >= all ? "Brush.Heal" : done > 0 ? "Brush.Accent" : "Brush.Danger");
    }

    /// <summary>The event missions of the week: how many of the ten are done.</summary>
    private static (string, string) EventMissions(IReadOnlyList<ChecklistRow> rows, LocalizationManager loc)
    {
        List<ChecklistRow> events = rows.Where(r => r.Key.StartsWith("weekly:event", StringComparison.Ordinal)).ToList();
        if (events.Count == 0)
        {
            return (loc["Checklist.AllLocked"], "locked");
        }

        int done = events.Count(r => r.Used >= r.Cap);
        return (done + " / " + events.Count, done >= events.Count ? "Brush.Heal" : done > 0 ? "Brush.Accent" : "Brush.Danger");
    }

    private static (string, string) Ticket(IReadOnlyList<ChecklistRow> rows, string key, LocalizationManager loc)
    {
        ChecklistRow? row = rows.FirstOrDefault(r => r.Key == key);
        if (row is null || row.State == ChecklistState.Locked)
        {
            return (loc["Checklist.AllLocked"], "locked");
        }

        return row.State switch
        {
            ChecklistState.Open => (string.Format(CultureInfo.CurrentCulture, loc["Checklist.AllOpen"], row.FreeLeft), row.Used == 0 ? "Brush.Danger" : "Brush.Accent"),
            ChecklistState.ExtraOnly => (loc["Checklist.AllDone"] + " +" + row.Extra, "Brush.Heal"),
            _ => (loc["Checklist.AllDone"], "Brush.Heal"),
        };
    }

    // ───────────────────────────── small parts ─────────────────────────────

    private static UIElement Chip(string text, string brush, bool compact)
    {
        if (brush == "locked")
        {
            return Text(text, "Brush.TextSubtle", compact ? 10.5 : 11.5);
        }

        var chip = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(compact ? 6 : 8, 1, compact ? 6 : 8, 2), Child = Text(text, brush, compact ? 10.5 : 11.5, bold: true) };
        chip.SetResourceReference(Border.BorderBrushProperty, brush);
        return chip;
    }

    private static Border Card(UIElement child, bool compact)
    {
        var border = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = compact ? new Thickness(8, 5, 8, 5) : new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 0, 6), Child = child };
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
