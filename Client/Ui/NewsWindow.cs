using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AionDPS.Ui;

/// <summary>
/// A window of its own for the announcements of NC and the Twitch drops, with the content of the pages of aiondps.com drawn in the app (no browser): the lists come from the
/// site's own JSON (a plain GET without any identifier of the player, to the fixed host).
/// </summary>
public sealed class NewsWindow : Window
{
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };
    private static NewsWindow? _announcements, _drops;
    private readonly StackPanel _list = new() { Margin = new Thickness(18, 14, 18, 18) };
    private readonly ScrollViewer _scroll;

    private NewsWindow(string title)
    {
        Title = title;
        // wide enough to read a notice, and still inside a 1080p screen
        Width = Math.Min(980, SystemParameters.WorkArea.Width - 60);
        Height = Math.Min(840, SystemParameters.WorkArea.Height - 60);
        MinWidth = 520;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(Control.ForegroundProperty, "Brush.Text");
        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list };
        Content = _scroll;
        ThemedChrome.Apply(this);
    }

    public static void ShowAnnouncements()
    {
        if (_announcements is { IsLoaded: true })
        {
            _announcements.Activate();
            return;
        }

        var loc = LocalizationManager.Instance;
        _announcements = new NewsWindow(loc["Hub.Dash.Announcements"]);
        _announcements.Closed += (_, _) => _announcements = null;
        _announcements.Show();
        _ = _announcements.FillAnnouncements();
    }

    public static void ShowDrops()
    {
        if (_drops is { IsLoaded: true })
        {
            _drops.Activate();
            return;
        }

        var loc = LocalizationManager.Instance;
        _drops = new NewsWindow(loc["Hub.Dash.Drops"]);
        _drops.Closed += (_, _) => _drops = null;
        _drops.Show();
        _ = _drops.FillDrops();
    }

    private TextBlock Text(string text, double size = 13, bool bold = false, string brush = "Brush.Text", double top = 0)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    private Border Card(params UIElement[] rows)
    {
        var stack = new StackPanel();
        foreach (UIElement row in rows)
        {
            stack.Children.Add(row);
        }

        var card = new Border { Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 0, 0, 12), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = stack };
        card.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        return card;
    }

    private async Task<JsonDocument?> Get(string url)
    {
        try
        {
            using HttpResponseMessage response = await Http.GetAsync(url);
            return response.IsSuccessStatusCode ? JsonDocument.Parse(await response.Content.ReadAsStringAsync()) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    /// <summary>A selectable text (copy with the mouse); the mouse wheel goes on to the window's scroll.</summary>
    private TextBox Reader(string text, double size, string brush, double top, double lineHeight)
    {
        var box = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            FontSize = size,
            Margin = new Thickness(0, top, 0, 0),
            Cursor = System.Windows.Input.Cursors.IBeam,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsTabStop = false,
        };
        box.SetResourceReference(TextBox.ForegroundProperty, brush);
        System.Windows.Documents.Block.SetLineHeight(box, lineHeight);
        TextBlock.SetLineHeight(box, lineHeight);
        box.PreviewMouseWheel += (_, e) =>
        {
            _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset - e.Delta);
            e.Handled = true;
        };
        return box;
    }

    private TextBlock LinkText(string text, Action click)
    {
        var link = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 0, 18, 0) };
        link.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
        link.MouseEnter += (_, _) => link.TextDecorations = TextDecorations.Underline;
        link.MouseLeave += (_, _) => link.TextDecorations = null;
        link.MouseLeftButtonUp += (_, _) => click();
        return link;
    }

    /// <summary>A notice: title, time, the first lines (selectable) with "show more" to open the whole text, and "open in the browser" to NC's page.</summary>
    private Border AnnouncementCard(string title, string when, Announcements.AnnouncementTexts text, string url, LocalizationManager loc)
    {
        var rows = new List<UIElement> { Text(title, 15, true), Text(when, 11, false, "Brush.TextMuted", 2) };
        if (text.Full.Length > 0)
        {
            TextBox reader = Reader(text.Preview, 13, "Brush.Text", 8, 20);
            rows.Add(reader);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            if (text.IsLong)
            {
                bool open = false;
                TextBlock more = null!;
                more = LinkText(loc["News.ShowMore"], () =>
                {
                    open = !open;
                    reader.Text = open ? text.Full : text.Preview;
                    more.Text = open ? loc["News.ShowLess"] : loc["News.ShowMore"];
                });
                actions.Children.Add(more);
            }

            if (Announcements.AnnouncementText.IsBrowserUrl(url))
            {
                actions.Children.Add(LinkText(loc["News.OpenBrowser"], () =>
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                    {
                        // no browser: nothing to do
                    }
                }));
            }

            if (actions.Children.Count > 0)
            {
                rows.Add(actions);
            }
        }

        return Card(rows.ToArray());
    }

    private async Task FillAnnouncements()
    {
        var loc = LocalizationManager.Instance;
        _list.Children.Add(Text(loc["Hub.Dash.Checking"], 13, false, "Brush.TextMuted"));
        using JsonDocument? doc = await Get("https://aiondps.com/api/announcements?lang=" + Uri.EscapeDataString(loc.Language));
        _list.Children.Clear();
        if (doc is null || !doc.RootElement.TryGetProperty("items", out JsonElement items))
        {
            _list.Children.Add(Text(loc["Hub.Dash.CheckFailed"], 13, false, "Brush.TextMuted"));
            return;
        }

        foreach (JsonElement item in items.EnumerateArray())
        {
            string title = item.GetProperty("title").GetString() ?? "";
            string summary = item.TryGetProperty("summary", out JsonElement s) ? s.GetString() ?? "" : "";
            string when = DateTime.TryParse(item.GetProperty("postedAt").GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out DateTime at)
                ? at.ToLocalTime().ToString("dd.MM.yyyy HH:mm") : "";
            string body = item.TryGetProperty("body", out JsonElement b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
            string url = item.TryGetProperty("url", out JsonElement u) && u.ValueKind == JsonValueKind.String ? u.GetString() ?? "" : "";
            _list.Children.Add(AnnouncementCard(title, when, Announcements.AnnouncementText.Prepare(body, summary), url, loc));
        }

        if (_list.Children.Count == 0)
        {
            _list.Children.Add(Text(loc["Hub.Dash.NothingNew"], 13, false, "Brush.TextMuted"));
        }
    }

    /// <summary>The channels that stream AION 2 with drops on right now (the server asks Twitch): their names, viewers, language and title, and "open on Twitch".</summary>
    /// <summary>A text of the site's JSON; a text the server cut in the middle of a character (an emoji) cannot be read and counts as empty instead of emptying the whole window.</summary>
    private static string SafeString(JsonElement element)
    {
        try
        {
            return element.GetString() ?? "";
        }
        catch (InvalidOperationException)
        {
            return "";
        }
    }

    private void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // no browser: nothing to do
        }
    }

    private Border Pill(string text, string url, bool primary)
    {
        var label = new TextBlock { Text = text + " ↗", FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        var pill = new Border { Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand, Child = label };
        pill.BorderBrush = new SolidColorBrush(Color.FromRgb(0x91, 0x46, 0xFF));
        pill.Background = new SolidColorBrush(primary ? Color.FromArgb(0x70, 0x91, 0x46, 0xFF) : Color.FromArgb(0x30, 0x91, 0x46, 0xFF));
        pill.MouseLeftButtonUp += (_, _) => OpenUrl(url);
        return pill;
    }

    /// <summary>The channels that are live with drops, like the site: the headline, then the names in one running line with their viewers.</summary>
    private UIElement LiveBlock(JsonElement live, LocalizationManager loc)
    {
        int streams = live.GetProperty("streams").GetInt32();
        int viewers = live.TryGetProperty("viewers", out JsonElement v) ? v.GetInt32() : 0;
        var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 4) };
        stack.Children.Add(Text(string.Format(loc["News.DropsLive"], streams.ToString("N0"), viewers.ToString("N0")), 14, true));
        var wrap = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        if (live.TryGetProperty("channels", out JsonElement channels))
        {
            foreach (JsonElement ch in channels.EnumerateArray())
            {
                string name = ch.TryGetProperty("name", out JsonElement n) ? SafeString(n) : "";
                string login = ch.TryGetProperty("login", out JsonElement l) ? SafeString(l) : "";
                int count = ch.TryGetProperty("viewers", out JsonElement cv) ? cv.GetInt32() : 0;
                string title = ch.TryGetProperty("title", out JsonElement t) ? SafeString(t) : "";
                var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 4) };
                bool valid = System.Text.RegularExpressions.Regex.IsMatch(login, "^[A-Za-z0-9_]{1,25}$");
                TextBlock link = valid ? LinkText(name, () => OpenUrl("https://www.twitch.tv/" + login)) : Text(name, 13.5);
                link.FontSize = 13.5;
                if (title.Length > 0)
                {
                    link.ToolTip = title;
                }

                line.Children.Add(link);
                var number = Text(count.ToString("N0"), 10.5, false, "Brush.TextMuted");
                number.Margin = new Thickness(5, 3, 0, 0);
                line.Children.Add(number);
                wrap.Children.Add(line);
            }
        }

        stack.Children.Add(wrap);
        return stack;
    }

    /// <summary>The key of the site's item file: "Skin Chest x10 (Bound)" -> "skin chest x10" (the brackets go, except Unique and Heroic).</summary>
    private static string DropKey(string name) =>
        System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(name, @"\((?!Unique\)|Heroic\))[^)]*\)", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase), @"\s+", " ").Trim().ToLowerInvariant();

    private static string DropName(JsonElement? entry, string fallback)
    {
        string code = LocalizationManager.Instance.Language;
        if (entry is { ValueKind: JsonValueKind.Object } e && e.TryGetProperty("names", out JsonElement names))
        {
            if (names.TryGetProperty(code, out JsonElement own) && own.GetString() is { Length: > 0 } text)
            {
                return text;
            }

            if (names.TryGetProperty("en", out JsonElement en) && en.GetString() is { Length: > 0 } english)
            {
                return english;
            }
        }

        return fallback;
    }

    private readonly List<System.Windows.Media.Imaging.BitmapImage> _pictures = new();

    /// <summary>Draws the drops page with the live data into a picture (<c>render-drops &lt;png&gt;</c>); no window is shown.</summary>
    internal static void RenderDrops(string path)
    {
        var window = new NewsWindow(LocalizationManager.Instance["Hub.Dash.Drops"]);
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
        var frame = new System.Windows.Threading.DispatcherFrame();
        Task filling = window.FillDrops();
        _ = filling.ContinueWith(_ => frame.Continue = false, TaskScheduler.FromCurrentSynchronizationContext());
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        DateTime until = DateTime.UtcNow.AddSeconds(20);
        while (window._pictures.Any(i => i.IsDownloading) && DateTime.UtcNow < until)
        {
            var wait = new System.Windows.Threading.DispatcherFrame();
            _ = System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => { Thread.Sleep(100); wait.Continue = false; }), System.Windows.Threading.DispatcherPriority.Background);
            System.Windows.Threading.Dispatcher.PushFrame(wait);
        }

        double width = Math.Min(980, 980), height = 900;
        var content = (UIElement)window.Content;
        content.Measure(new Size(width, 20000));
        height = Math.Min(2400, Math.Ceiling(window._list.DesiredSize.Height + 40));
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        var back = new System.Windows.Shapes.Rectangle { Width = width, Height = height, Fill = (Brush)Application.Current.Resources["Brush.Window"] };
        back.Measure(new Size(width, height));
        back.Arrange(new Rect(0, 0, width, height));
        bitmap.Render(back);
        bitmap.Render(content);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var file = System.IO.File.Create(path);
        encoder.Save(file);
    }

    private Border RewardTile(JsonElement reward, JsonElement? items)
    {
        string raw = reward.GetProperty("name").GetString() ?? "";
        int qty = reward.GetProperty("qty").GetInt32();
        int minutes = reward.GetProperty("minutes").GetInt32();
        JsonElement? entry = items is { ValueKind: JsonValueKind.Object } all && all.TryGetProperty(DropKey(raw), out JsonElement found) ? found : null;
        string name = DropName(entry, System.Text.RegularExpressions.Regex.Replace(raw, @"\s*\(Bound\)\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        if (qty > 1)
        {
            name += " ×" + qty.ToString("N0");
        }

        string time = minutes >= 60 ? $"{minutes / 60} h" + (minutes % 60 > 0 ? $" {minutes % 60} min" : "") : $"{minutes} min";
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        if (entry is { } e && e.TryGetProperty("icon", out JsonElement icon) && icon.GetString() is { Length: > 0 } path)
        {
            try
            {
                var source = new System.Windows.Media.Imaging.BitmapImage(new Uri("https://aiondps.com/" + path));
                _pictures.Add(source);
                var image = new System.Windows.Controls.Image { Width = 48, Height = 48, Margin = new Thickness(0, 0, 0, 6), Source = source };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                stack.Children.Add(image);
            }
            catch (Exception ex) when (ex is UriFormatException or InvalidOperationException)
            {
                // a picture that cannot be loaded leaves the tile without one
            }
        }

        var nameText = Text(name, 11.5, false, "Brush.Text");
        nameText.TextAlignment = TextAlignment.Center;
        var timeText = Text(time, 10.5, false, "Brush.TextMuted", 3);
        timeText.TextAlignment = TextAlignment.Center;
        stack.Children.Add(nameText);
        stack.Children.Add(timeText);
        var tile = new Border { Width = 118, MinHeight = 120, Padding = new Thickness(8, 10, 8, 8), Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Child = stack };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        tile.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        if (entry is { } holder && holder.TryGetProperty("contains", out JsonElement contains) && contains.ValueKind == JsonValueKind.Array && contains.GetArrayLength() > 0)
        {
            var lines = new List<string>();
            foreach (JsonElement part in contains.EnumerateArray())
            {
                string key = part[0].GetString() ?? "";
                int count = part[1].GetInt32();
                JsonElement? inner = items is { ValueKind: JsonValueKind.Object } all2 && all2.TryGetProperty(key, out JsonElement innerFound) ? innerFound : null;
                lines.Add(DropName(inner, key) + (count > 1 ? " ×" + count.ToString("N0") : ""));
            }

            tile.ToolTip = string.Join(Environment.NewLine, lines);
        }

        return tile;
    }

    private async Task FillDrops()
    {
        var loc = LocalizationManager.Instance;
        _list.Children.Add(Text(loc["Hub.Dash.Checking"], 13, false, "Brush.TextMuted"));
        using JsonDocument? doc = await Get("https://aiondps.com/api/twitch-drops");
        using JsonDocument? items = await Get("https://aiondps.com/twitch-drops-items.json"); // names in the client languages, icons and chest contents (the site's own file)
        _list.Children.Clear();
        if (doc is null || !doc.RootElement.TryGetProperty("campaigns", out JsonElement campaigns))
        {
            _list.Children.Add(Text(loc["Hub.Dash.CheckFailed"], 13, false, "Brush.TextMuted"));
            return;
        }

        DateTime now = DateTime.UtcNow;
        _list.Children.Add(Text(loc["Hub.Dash.Drops"], 18, true));
        _list.Children.Add(Text(loc["News.DropsIntro"], 12, false, "Brush.TextMuted", 4));
        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 6) };
        buttons.Children.Add(Pill(loc["News.DropsWatch"], "https://www.twitch.tv/directory/category/aion-2", true));
        buttons.Children.Add(Pill(loc["News.DropsInventory"], "https://www.twitch.tv/drops/inventory", false));
        buttons.Children.Add(Pill(loc["News.DropsLink"], "https://id.plaync.com/account/connect/twitch?appGroupCode=aion2global", false));
        _list.Children.Add(buttons);
        if (doc.RootElement.TryGetProperty("live", out JsonElement live) && live.ValueKind == JsonValueKind.Object && live.TryGetProperty("streams", out JsonElement streams) && streams.GetInt32() > 0)
        {
            try
            {
                _list.Children.Add(LiveBlock(live, loc));
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException)
            {
                // a broken live list does not hide the campaigns below it
            }
        }

        if (doc.RootElement.TryGetProperty("claimBy", out JsonElement claim) && DateTime.TryParse(claim.GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out DateTime claimBy) && claimBy > now)
        {
            _list.Children.Add(Text(string.Format(loc["News.ClaimBy"], claimBy.ToLocalTime().ToString("dd.MM.yyyy HH:mm")), 12, true, "Brush.Heal", 0));
            _list.Children.Add(new Border { Height = 10 });
        }

        var shown = new List<(DateTime Start, UIElement Card, bool Ended)>();
        foreach (JsonElement c in campaigns.EnumerateArray())
        {
            if (!DateTime.TryParse(c.GetProperty("startAt").GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out DateTime start)
                || !DateTime.TryParse(c.GetProperty("endAt").GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out DateTime end))
            {
                continue;
            }

            bool running = now >= start && now <= end;
            string badge = now < start ? loc["News.DropsBadgeUpcoming"] : running ? loc["News.DropsBadgeLive"] : loc["News.DropsBadgeEnded"];
            string name = c.GetProperty("name").GetString() ?? "";
            if (c.TryGetProperty("part", out JsonElement part) && part.ValueKind == JsonValueKind.Number)
            {
                name += " · " + part.GetInt32();
            }

            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(Text(name, 15, true));
            var badgeText = new TextBlock { Text = badge, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
            title.Children.Add(new Border
            {
                Child = badgeText,
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(10, 2, 0, 0),
                CornerRadius = new CornerRadius(9),
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(running ? Color.FromRgb(0x2E, 0x9E, 0x4E) : now < start ? Color.FromRgb(0x9B, 0x7B, 0x1C) : Color.FromRgb(0x55, 0x5E, 0x6B)),
            });
            var rows = new List<UIElement>
            {
                title,
                Text($"{loc["News.DropsPeriod"]}: {start.ToLocalTime():dd.MM.yyyy, HH:mm} – {end.ToLocalTime():dd.MM.yyyy, HH:mm}", 12, false, "Brush.Text", 6),
            };
            if (now <= end)
            {
                TimeSpan until = (now < start ? start : end) - now;
                rows.Add(Text(string.Format(loc[now < start ? "News.DropsStartsIn" : "News.DropsEndsIn"], (int)until.TotalDays, until.Hours), 12.5, true, "Brush.Text", 3));
            }

            if (c.TryGetProperty("rewards", out JsonElement lastRewards) && lastRewards.GetArrayLength() > 0)
            {
                int totalMinutes = lastRewards[lastRewards.GetArrayLength() - 1].GetProperty("minutes").GetInt32();
                rows.Add(Text(string.Format(loc["News.DropsTotal"], (totalMinutes / 60.0).ToString("0.##")), 11, false, "Brush.TextMuted", 2));
            }

            if (c.TryGetProperty("rewards", out JsonElement rewards))
            {
                // a running or coming campaign shows its rewards at once; a finished one folds them away behind "show more"
                // like the site: one tile per reward with the picture, the name in the client's language, the amount and the time; a chest lists what it holds
                var rewardRows = new WrapPanel { Visibility = now > end ? Visibility.Collapsed : Visibility.Visible, Margin = new Thickness(0, 8, 0, 0) };
                foreach (JsonElement r in rewards.EnumerateArray())
                {
                    rewardRows.Children.Add(RewardTile(r, items?.RootElement));
                }

                if (now > end && rewardRows.Children.Count > 0)
                {
                    TextBlock more = null!;
                    more = LinkText(loc["News.ShowMore"], () =>
                    {
                        bool open = rewardRows.Visibility != Visibility.Visible;
                        rewardRows.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                        more.Text = open ? loc["News.ShowLess"] : loc["News.ShowMore"];
                    });
                    more.Margin = new Thickness(0, 8, 0, 0);
                    rows.Add(more);
                }

                rows.Add(rewardRows);
            }

            shown.Add((start, Card(rows.ToArray()), now > end));
        }

        // running and coming ones first (the newest start on top), then how it works, then the earlier campaigns
        foreach (var (_, card, _) in shown.Where(x => !x.Ended).OrderByDescending(x => x.Start))
        {
            _list.Children.Add(card);
        }

        var how = new List<UIElement> { Text(loc["News.DropsHowTitle"], 14, true) };
        for (int i = 1; i <= 3; i++)
        {
            how.Add(Text($"{i}. {loc["News.DropsHow" + i]}", 12, false, "Brush.Text", 5));
        }

        how.Add(Text(loc["News.DropsGlobalOnly"], 11, false, "Brush.TextMuted", 8));
        _list.Children.Add(Card(how.ToArray()));
        if (shown.Any(x => x.Ended))
        {
            _list.Children.Add(Text(loc["News.DropsPast"], 14, true, "Brush.Text", 6));
            _list.Children.Add(new Border { Height = 8 });
            foreach (var (_, card, _) in shown.Where(x => x.Ended).OrderByDescending(x => x.Start))
            {
                _list.Children.Add(card);
            }
        }
    }
}
