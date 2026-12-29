using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AionDPS.Combat;

namespace AionDPS.Ui;

/// <summary>The strip under the map: the whole fight with its big attacks (amber), the hits on the group (red), deaths (x), staggers (shaded) and the boss's health as a line; click or
/// drag on it to go to that moment.</summary>
public sealed class ReplayTimeline : FrameworkElement
{
    private ReplayData? _data;
    private double _time;
    private bool _dragging;

    public event Action<double>? Seek;

    public ReplayTimeline()
    {
        Cursor = Cursors.Hand;
        Height = 54;
    }

    public void Show(ReplayData data)
    {
        _data = data;
        InvalidateVisual();
    }

    public double Time
    {
        set
        {
            _time = value;
            InvalidateVisual();
        }
    }

    private double X(double seconds) => 8 + seconds / Math.Max(1, _data?.DurationSeconds ?? 1) * Math.Max(1, ActualWidth - 16);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (_data is null)
        {
            return;
        }

        var border = (Brush)(TryFindResource("Brush.Border") ?? Brushes.DimGray);
        dc.DrawLine(new Pen(border, 1), new Point(8, h - 10), new Point(w - 8, h - 10));
        foreach (StaggerPhase s in _data.Staggers)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x40, 0xB0, 0x6B, 0xFF)), null, new Rect(X(s.Start), 2, Math.Max(2, X(s.End) - X(s.Start)), h - 12));
        }

        if (_data.Hp.FirstOrDefault() is { } hp)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0x5B, 0xD0, 0x7A)), 1.2);
            for (int i = 1; i < hp.Seconds.Length; i++)
            {
                dc.DrawLine(pen, new Point(X(hp.Seconds[i - 1]), h - 12 - (h - 24) * hp.Fraction[i - 1]), new Point(X(hp.Seconds[i]), h - 12 - (h - 24) * hp.Fraction[i]));
            }
        }

        var amber = new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xBA, 0x42)), 1);
        foreach (ReplayArea a in _data.Areas)
        {
            dc.DrawLine(amber, new Point(X(a.Start), 4), new Point(X(a.Start), 16));
        }

        var red = new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0x4D, 0x4D)), 1);
        foreach (ReplayHit hit in _data.Hits)
        {
            dc.DrawLine(red, new Point(X(hit.At), 18), new Point(X(hit.At), 26));
        }

        var cross = new Pen(Brushes.OrangeRed, 1.5);
        foreach (ReplayDeath d in _data.Deaths)
        {
            double x = X(d.At);
            dc.DrawLine(cross, new Point(x - 4, 30), new Point(x + 4, 38));
            dc.DrawLine(cross, new Point(x - 4, 38), new Point(x + 4, 30));
            // the time dead as a bar to the revive (to the end when there was none)
            double until = X(d.Until ?? _data.DurationSeconds);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0x45, 0x00)), 3), new Point(x, 41), new Point(Math.Max(x + 2, until), 41));
        }

        var accent = (Brush)(TryFindResource("Brush.Accent") ?? Brushes.Orange);
        dc.DrawLine(new Pen(accent, 2), new Point(X(_time), 0), new Point(X(_time), h - 4));
    }

    private void SeekTo(Point p)
    {
        if (_data is null)
        {
            return;
        }

        Seek?.Invoke(Math.Clamp((p.X - 8) / Math.Max(1, ActualWidth - 16), 0, 1) * _data.DurationSeconds);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _dragging = true;
        CaptureMouse();
        SeekTo(e.GetPosition(this));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            SeekTo(e.GetPosition(this));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _dragging = false;
        ReleaseMouseCapture();
    }
}
