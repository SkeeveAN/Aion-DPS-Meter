using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AionDPS.Aion2.Protocol;
using AionDPS.History;

namespace AionDPS.Ui;

/// <summary>
/// The list under the time line of the statistics: what was changed on which day (pieces, enchantments, Daevanion boards) and what the day brought in gear score and combat power.
/// The page draws itself anew every second; this card stays and is only filled again when there is something else to show.
/// </summary>
internal sealed class StepsCard
{
    private const int FirstRows = 20, MoreRows = 40;

    private readonly StackPanel _body = new();
    private List<CharacterStep> _steps = new();
    private Dictionary<(DateTime Day, string Character), CharacterDay> _days = new();
    private StepKind? _kind;
    private int _rows = FirstRows;
    private bool _single, _mock;
    private string _key = "";

    public StepsCard(double width) => View = HubDashboard.Card(LocalizationManager.Instance["Hub.Stats.Changes"], _body, width);

    public Border View { get; }

    public string Language { get; } = LocalizationManager.Instance.Language;

    /// <summary>Takes over the characters to show; does nothing while their logs are the same as before.</summary>
    public void Show(IReadOnlyList<TimelineChart.Series> characters, bool mock)
    {
        string who = string.Join("|", characters.Select(c => c.Name));
        string key = who + "#" + mock + "#" + string.Join("|", characters.Select(c => c.Points.Count + ":" + c.Points[^1].At.Ticks));
        if (key == _key)
        {
            return;
        }

        if (!_key.StartsWith(who + "#", StringComparison.Ordinal))
        {
            _rows = FirstRows; // other characters: from the top again
        }

        _key = key;
        _mock = mock;
        _single = characters.Count == 1;
        _steps = characters.SelectMany(c => CharacterSteps.Of(c.Name, c.Points)).OrderByDescending(s => s.At).ToList();
        _days = characters.SelectMany(c => CharacterSteps.Days(c.Name, c.Points)).ToDictionary(d => (d.Day, d.Character));
        Fill();
    }

    private void Fill()
    {
        LocalizationManager loc = LocalizationManager.Instance;
        _body.Children.Clear();
        if (_mock)
        {
            _body.Children.Add(HubDashboard.MockTag());
        }

        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        foreach (StepKind? kind in new StepKind?[] { null, StepKind.Gear, StepKind.Enchant, StepKind.Board })
        {
            StepKind? chosen = kind;
            int count = _steps.Count(s => kind is null || s.Kind == kind);
            chips.Children.Add(HubLook.NameChip($"{KindName(kind, loc)}  {count}", kind == _kind, () =>
            {
                _kind = chosen;
                _rows = FirstRows;
                Fill();
            }));
        }

        _body.Children.Add(chips);

        List<CharacterStep> all = _steps.Where(s => _kind is null || s.Kind == _kind).ToList();
        if (all.Count == 0)
        {
            _body.Children.Add(HubDashboard.Text(loc["Hub.Stats.NoChanges"], false, "Brush.TextMuted"));
            return;
        }

        foreach (var day in all.Take(_rows).GroupBy(s => (s.At.Date, Character: _single ? "" : s.Character)))
        {
            _body.Children.Add(DayHead(day.Key.Date, day.First().Character, loc));
            foreach (CharacterStep step in day)
            {
                _body.Children.Add(Row(step, loc));
            }
        }

        if (all.Count > _rows)
        {
            TextBlock more = HubLook.Link(string.Format(loc["Hub.Stats.Older"], all.Count - _rows), () =>
            {
                _rows += MoreRows;
                Fill();
            });
            more.Margin = new Thickness(0, 12, 0, 0);
            _body.Children.Add(more);
        }
    }

    private static string KindName(StepKind? kind, LocalizationManager loc) => kind switch
    {
        StepKind.Gear => loc["Profile.Gear"],
        StepKind.Enchant => loc["Hub.Stats.Enchanted"],
        StepKind.Board => loc["Profile.Daevanion"],
        _ => loc["Main.Scope.All"],
    };

    private UIElement DayHead(DateTime day, string character, LocalizationManager loc)
    {
        var culture = CultureInfo.CurrentCulture;
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(HubLook.Text(day.ToString("ddd, d. MMMM yyyy", culture), "Brush.TextSubtle", 13, true));
        if (!_single)
        {
            TextBlock name = HubLook.Text(character, "Brush.Accent", 13, true);
            name.Margin = new Thickness(12, 0, 0, 0);
            left.Children.Add(name);
        }

        var right = new StackPanel { Orientation = Orientation.Horizontal };
        if (_days.TryGetValue((day, character), out CharacterDay? brought))
        {
            Add(loc["Hub.Stats.GearScore"], brought.OldGear, brought.NewGear);
            Add(loc["Hub.Stats.CombatPower"], brought.OldPower, brought.NewPower);
        }

        Grid row = HubLook.Row(left, right, 4, false);
        row.Margin = new Thickness(0, 12, 0, 0);
        return row;

        void Add(string what, int before, int now)
        {
            if (before == now || before == 0 || now == 0)
            {
                return;
            }

            TextBlock name = HubLook.Text(what, "Brush.TextMuted", 12.5);
            name.Margin = new Thickness(22, 0, 7, 0);
            TextBlock change = HubLook.Text($"{(now > before ? "+" : "−")}{Math.Abs(now - before).ToString("N0", culture)}", now > before ? "Brush.Heal" : "Brush.Danger", 13, true);
            change.ToolTip = $"{before.ToString("N0", culture)} → {now.ToString("N0", culture)}";
            right.Children.Add(name);
            right.Children.Add(change);
        }
    }

    /// <summary>What a step was, in a line: "Ring +15", "Ring  +15 → +16", "Nezekan  5 → 20".</summary>
    internal static string TitleOf(CharacterStep step)
    {
        if (step.Kind == StepKind.Board)
        {
            return $"{CharacterPage.BoardTitle(step.Place)}  {step.OldValue} → {step.NewValue}";
        }

        string name = NameOf(step.NewItem, LocalizationManager.Instance);
        return step.Kind == StepKind.Enchant ? $"{name}  +{step.OldValue} → +{step.NewValue}" : step.NewValue > 0 ? $"{name}  +{step.NewValue}" : name;
    }

    /// <summary>The piece on the colour of its grade, or the first letter of the board.</summary>
    internal static FrameworkElement PictureOf(CharacterStep step, double size, double radius)
    {
        if (step.Kind != StepKind.Board)
        {
            return HubLook.ItemPicture(step.NewItem, CharacterPage.GradeColors.GetValueOrDefault(Aion2ItemNames.GradeOf(step.NewItem), CharacterPage.GradeColors[1]), size, radius);
        }

        var letter = HubLook.Text(CharacterPage.BoardTitle(step.Place)[..1], "Brush.Accent", 17, true);
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        var box = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(1), Child = letter };
        box.SetResourceReference(Border.BackgroundProperty, "Brush.Inset");
        box.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        return box;
    }

    private static UIElement Row(CharacterStep step, LocalizationManager loc)
    {
        FrameworkElement picture = PictureOf(step, 38, 8);
        string title = TitleOf(step), below = KindName(step.Kind, loc);
        if (step.Kind != StepKind.Board)
        {
            string slot = SlotName(step.Place, step.NewItem, loc);
            below += (slot.Length > 0 ? " · " + slot : "");
            if (step.Kind == StepKind.Gear)
            {
                below += " · " + (step.OldItem == 0 ? loc["Hub.Stats.New"] : string.Format(loc["Hub.Stats.Before"], NameOf(step.OldItem, loc) + (step.OldValue > 0 ? $" +{step.OldValue}" : "")));
            }
        }

        var words = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(HubLook.Text(title, "Brush.Text", 14, true));
        words.Children.Add(HubLook.Text(below, "Brush.TextMuted", 12.5));
        var left = new DockPanel();
        DockPanel.SetDock(picture, Dock.Left);
        left.Children.Add(picture);
        left.Children.Add(words);
        TextBlock time = HubLook.Text(step.At.ToString("t", CultureInfo.CurrentCulture), "Brush.TextMuted", 12.5);
        time.VerticalAlignment = VerticalAlignment.Center;
        return HubLook.Row(left, time, 6);
    }

    private static string NameOf(int item, LocalizationManager loc) => Aion2ItemNames.NameOf(item, loc.Language) ?? "#" + item;

    private static string SlotName(int slot, int item, LocalizationManager loc) => slot is >= 41 and <= 46 ? loc["Details.Seen.Cat.Arcana"]
        : slot == 1 ? loc["Details.Seen.Slot1"] : CharacterPage.SlotName(CharacterPage.SlotKinds.GetValueOrDefault(slot), "");
}
