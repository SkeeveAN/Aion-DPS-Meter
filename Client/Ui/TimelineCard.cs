using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AionDPS.History;

namespace AionDPS.Ui;

/// <summary>
/// The card with the time line of the statistics: gear score or combat power, the last 7 or 30 days or everything. The page draws itself anew every second; this card stays (what is under the
/// pointer too) and is only drawn again when there is something else to show.
/// </summary>
internal sealed class TimelineCard
{
    /// <summary>A character below this share of the highest one is only named, its line would lie on the ground.</summary>
    private const double Beginner = 0.01;

    // the variables: for the pictures
    private static bool _power = Environment.GetEnvironmentVariable("AIONDPS_STAT_POWER") == "1";
    private static int _days = int.TryParse(Environment.GetEnvironmentVariable("AIONDPS_STAT_DAYS"), out int days) ? days : 0;
    private static readonly double Pointer = double.TryParse(Environment.GetEnvironmentVariable("AIONDPS_STAT_POINTER"), CultureInfo.InvariantCulture, out double at) ? at : -1;

    private readonly StackPanel _body = new();
    private IReadOnlyList<TimelineChart.Series> _characters = Array.Empty<TimelineChart.Series>();
    private bool _mock;
    private string _key = "";

    public TimelineCard() => View = HubLook.Card(_body);

    public Border View { get; }

    /// <summary>Takes over the characters to show; does nothing while their logs, the day and the design are the same as before.</summary>
    public void Show(IReadOnlyList<TimelineChart.Series> characters, bool mock)
    {
        string key = DateTime.Today.Ticks + "#" + HubLook.Tone("Brush.Panel") + HubLook.Tone("Brush.Text") + "#" + mock + "#" + string.Join("|", characters.Select(c => c.Name + ":" + c.Points.Count + ":" + c.Points[^1].At.Ticks));
        if (key == _key)
        {
            return;
        }

        (_key, _characters, _mock) = (key, characters, mock);
        Fill();
    }

    private void Fill()
    {
        LocalizationManager loc = LocalizationManager.Instance;
        _body.Children.Clear();
        bool power = _power && _characters.Any(c => c.Points.Any(p => p.CombatPower > 0));
        int highest = _characters.Max(c => c.Points[^1].ItemLevel);
        var shown = _characters.Where(c => _characters.Count == 1 || c.Points[^1].ItemLevel >= highest * Beginner).ToList();
        var chart = new TimelineChart(shown, power, _days) { PointerAt = Pointer };

        // the head: what is shown and its value now, on the right the period; the left part wraps in a narrow window
        var periods = HubLook.Switch(new[] { 7, 30, 0 }.Select(days => (days == 0 ? loc["Wallet.PeriodAll"] : string.Format(loc["Wallet.Days"], days), days == _days, (Action)(() => Set(_power, days)), (string?)null)), 13);
        periods.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(periods, Dock.Right);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        head.Children.Add(periods);
        var left = new WrapPanel();
        void Add(FrameworkElement element, double gap)
        {
            element.Margin = new Thickness(0, 0, gap, 0);
            element.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(element);
        }

        Add(HubLook.Text(loc["Hub.Stats.Timeline"], "Brush.Text", 15, true), 16);
        Add(HubLook.Switch(new[] { false, true }.Select(p => (loc[p ? "Hub.Stats.CombatPower" : "Hub.Stats.GearScore"], p == power, (Action)(() => Set(p, _days)), (string?)null)), 13), 16);
        if (chart.Sum is { } sum)
        {
            Add(HubLook.Number(sum.Value.ToString("N0", CultureInfo.CurrentCulture), 28, "Brush.Text"), 10);
            if (sum.Gain != 0)
            {
                Add(HubLook.Number(TimelineChart.Signed(sum.Gain), 17, TimelineChart.GainTone(sum.Gain)), 10);
            }

            Add(HubLook.Text(string.Format(loc["Hub.Stats.Since"], sum.Since.ToString("M", CultureInfo.GetCultureInfo(loc.Language))), "Brush.TextMuted", 13), 0);
        }

        head.Children.Add(left);
        if (_mock)
        {
            _body.Children.Add(HubDashboard.MockTag());
        }

        _body.Children.Add(head);
        _body.Children.Add(chart);
        if (shown.Count < _characters.Count)
        {
            TextBlock starters = HubLook.Text(string.Format(loc["Hub.Stats.JustStarted"], string.Join(", ", _characters.Except(shown).Select(c => c.Name))), "Brush.TextMuted", 13);
            starters.Margin = new Thickness(0, 6, 0, 0);
            _body.Children.Add(starters);
        }
    }

    private void Set(bool power, int days)
    {
        (_power, _days) = (power, days);
        Fill();
    }
}
