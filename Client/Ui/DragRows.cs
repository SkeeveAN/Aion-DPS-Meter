using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AionDPS.Ui;

/// <summary>
/// Rows that are put in order by dragging: each has a grip of six dots in front. The row held follows the mouse, the others make room at once, and the new order is
/// reported when the mouse button is let go.
/// </summary>
public sealed class DragRows : StackPanel
{
    private readonly Action<IReadOnlyList<string>> _moved;
    private Border? _held;
    private double _grabbedAt, _topAtGrab;
    private int _indexAtGrab;

    public DragRows(Action<IReadOnlyList<string>> moved)
    {
        _moved = moved;
        Background = Brushes.Transparent; // the mouse is followed between the rows too
    }

    public IReadOnlyList<string> Order => Children.Cast<Border>().Select(r => (string)r.Tag).ToList();

    public void Add(string id, UIElement content)
    {
        var grip = new TextBlock { Text = "⠿", FontSize = 17, Cursor = Cursors.SizeAll, ToolTip = LocalizationManager.Instance["Craft.DragTip"], VerticalAlignment = VerticalAlignment.Center };
        grip.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
        // the dots are thin: a wider transparent field around them takes the mouse
        var field = new Border { Child = grip, Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Padding = new Thickness(4, 2, 12, 2) };
        var dock = new DockPanel();
        DockPanel.SetDock(field, Dock.Left);
        dock.Children.Add(field);
        dock.Children.Add(content);
        var row = new Border { Tag = id, Child = dock, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, RenderTransform = new TranslateTransform() };
        field.MouseLeftButtonDown += (_, e) =>
        {
            Grab(row, e.GetPosition(this).Y);
            CaptureMouse(); // on the panel: the row itself is taken out and put in again on the way
            e.Handled = true;
        };
        Children.Add(row);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_held is not null)
        {
            DragTo(e.GetPosition(this).Y);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Drop();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        Drop();
    }

    internal void Grab(int index, double y) => Grab((Border)Children[index], y);

    private void Grab(Border row, double y)
    {
        Drop();
        _held = row;
        _indexAtGrab = Children.IndexOf(row);
        _grabbedAt = y;
        _topAtGrab = TopOf(_indexAtGrab);
        row.SetResourceReference(Border.BackgroundProperty, "Brush.Border");
        Panel.SetZIndex(row, 1);
    }

    /// <summary>The held row goes with the mouse, never out of the list; it takes the place of a row once it covers half of it.</summary>
    internal void DragTo(double y)
    {
        if (_held is not { } row)
        {
            return;
        }

        List<Border> others = Children.Cast<Border>().Where(r => !ReferenceEquals(r, row)).ToList();
        double room = others.Sum(r => r.ActualHeight), top = Math.Clamp(_topAtGrab + y - _grabbedAt, 0, room);
        int place = 0;
        double above = 0;
        while (place < others.Count && top >= above + others[place].ActualHeight / 2)
        {
            above += others[place++].ActualHeight;
        }

        if (Children.IndexOf(row) != place)
        {
            Children.Remove(row);
            Children.Insert(place, row);
        }

        ((TranslateTransform)row.RenderTransform).Y = top - above;
    }

    internal void Drop()
    {
        if (_held is not { } row)
        {
            return;
        }

        _held = null; // first: letting the mouse go calls this again
        ReleaseMouseCapture();
        ((TranslateTransform)row.RenderTransform).Y = 0;
        row.Background = Brushes.Transparent;
        Panel.SetZIndex(row, 0);
        if (Children.IndexOf(row) != _indexAtGrab)
        {
            _moved(Order);
        }
    }

    private double TopOf(int index) => Children.Cast<Border>().Take(index).Sum(r => r.ActualHeight);
}
