using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AionDPS.Aion2;
using static AionDPS.Ui.HubLook;

namespace AionDPS.Ui;

/// <summary>The choice of the guide on the page of the gear calculator: a button with its name, under it the list of all guides for PvE or for PvP, each with what it is based on and its date.</summary>
public sealed partial class GearCalcPage
{
    /// <summary>What a guide is called: its own name, or ours for those that have none a player would know.</summary>
    internal static string GuideName(GearGuide guide) => guide.Key is "own" or "abyss" or "top" ? Loc("GearCalc.Guide.Name." + guide.Key) : guide.Name;

    private string GuideWords(GearGuide guide)
    {
        string Class(string name) => Data.ClassCatalog.DisplayName(name, UiLanguage);
        return string.Format(Loc("GearCalc.Guide." + guide.Key + (guide is { Key: "raidrelay", Pvp: true } ? ".Pvp" : "")), Class("Templar"), Class("Cleric"), Class("Chanter"), guide.Players.GetValueOrDefault(_classKey));
    }

    private static string GuideDay(GearGuide guide) => DateTime.TryParseExact(guide.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime day) ? day.ToString("d", CultureInfo.CurrentCulture) : guide.Date;

    private PlainButton? _guideButton;
    private string _classKey = "";

    /// <summary>Where the list opens on the page (picture mode).</summary>
    internal Point GuidePlace() => _guideButton!.TranslatePoint(new Point(Margin.Left, Margin.Top + _guideButton.ActualHeight), this);

    private StackPanel GuideButton(GearGuide now)
    {
        TextBlock ask = Text(Loc("GearCalc.Guide"), "Brush.TextSubtle", 13), name = Text(GuideName(now), "Brush.Text", 13, true);
        ask.Margin = new Thickness(4, 0, 9, 0);
        _asks.Add(ask);
        var arrow = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L4,4 L8,0"), StrokeThickness = 1.6, Margin = new Thickness(9, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        arrow.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Brush.TextSubtle");
        var pill = new Border
        {
            Height = 28, CornerRadius = new CornerRadius(8), Padding = new Thickness(11, 0, 11, 1), VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { name, arrow } },
        };
        pill.SetResourceReference(Border.BackgroundProperty, "Brush.Control");
        _guideButton = new PlainButton(pill, Loc("GearCalc.Guide") + ": " + GuideName(now), () =>
        {
            var popup = new Popup { PlacementTarget = _guideButton, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4, PopupAnimation = PopupAnimation.Fade };
            popup.Child = GuideSheet(() => popup.IsOpen = false);
            popup.IsOpen = true;
        }) { ToolTip = GuideWords(now) + "\n" + string.Format(Loc("GearCalc.Guide.Date"), GuideDay(now)) };
        return new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0), Children = { ask, _guideButton } };
    }

    /// <summary>The list of the guides (its own method for the picture mode: a popup is a window of its own).</summary>
    internal Border GuideSheet(Action close)
    {
        GearGuide now = _data!.GuideOf(_pvp, _pvp ? _guidePvp : _guide)!;
        var stack = new StackPanel { Width = 440 };
        foreach (GearGuide guide in _data.Guides.Where(g => g.Pvp == _pvp))
        {
            bool on = guide == now;
            TextBlock name = Text(GuideName(guide), on ? "Brush.Accent" : "Brush.Text", 13.5, true), day = Text(string.Format(Loc("GearCalc.Guide.Date"), GuideDay(guide)), "Brush.TextMuted", 11.5), words = Text(GuideWords(guide), "Brush.TextSubtle", 12);
            words.TextWrapping = TextWrapping.Wrap;
            words.TextTrimming = TextTrimming.None;
            words.Margin = new Thickness(0, 2, 0, 0);
            day.Margin = new Thickness(10, 1, 0, 0);
            Grid row = Columns(-1, 0);
            row.RowDefinitions.Add(new RowDefinition());
            row.RowDefinitions.Add(new RowDefinition());
            Put(row, name, 0);
            Put(row, day, 1);
            SetRow(words, 1);
            SetColumnSpan(words, 2);
            row.Children.Add(words);
            var ground = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(11, 7, 11, 8), Background = on ? Alpha(Tone("Brush.Accent"), 0x1C) : Brushes.Transparent, Child = row };
            var choice = new PlainButton(ground, GuideName(guide), () =>
            {
                close();
                SetGuide(guide.Key);
            }) { HorizontalContentAlignment = HorizontalAlignment.Stretch };
            if (!on)
            {
                choice.MouseEnter += (_, _) => ground.Background = Solid(Tone("Brush.Control"));
                choice.MouseLeave += (_, _) => ground.Background = Brushes.Transparent;
            }

            if (guide.Url.Length == 0)
            {
                choice.Margin = new Thickness(0, 0, 34, 0); // as wide as those with a link
                stack.Children.Add(choice);
                continue;
            }

            Border arrow = new() { Width = 30, Height = 30, CornerRadius = new CornerRadius(7), Background = Brushes.Transparent, Child = Icon("link", 15, "Brush.TextSubtle", 1.7) };
            var open = new PlainButton(arrow, Loc("GearCalc.Guide.Open"), () => OpenPage(guide.Url)) { ToolTip = Loc("GearCalc.Guide.Open") + "\n" + guide.Url, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            open.MouseEnter += (_, _) => arrow.Background = Solid(Tone("Brush.Control"));
            open.MouseLeave += (_, _) => arrow.Background = Brushes.Transparent;
            Grid line = Columns(-1, 0);
            Put(line, choice, 0);
            Put(line, open, 1);
            stack.Children.Add(line);
        }

        var sheet = new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(6), BorderThickness = new Thickness(1), Child = stack, Margin = new Thickness(0, 0, 12, 12),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = 0.5 },
        };
        System.Windows.Documents.TextElement.SetFontFamily(sheet, new FontFamily("Segoe UI"));
        sheet.SetResourceReference(Border.BackgroundProperty, "Brush.Panel");
        sheet.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        return sheet;
    }

    private static void OpenPage(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // no browser: nothing to open
        }
    }
}
