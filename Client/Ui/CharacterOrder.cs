using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AionDPS.Aion2;

namespace AionDPS.Ui;

/// <summary>The order of the characters the player chose by dragging them in a list of the checklist (kept in the settings): every list, the table of the overview, the widget and
/// the overlay follow it. A character that is not in the order yet (a new one) comes after the others, in the order the lists had before (last logged in first).</summary>
internal static class CharacterOrder
{
    private const string DragFormat = "aiondps.character";

    internal static List<TicketCharacter> Sort(IReadOnlyList<TicketCharacter> characters)
    {
        List<string> order = MeterSettings.Load().ChecklistOrder;
        if (order.Count == 0)
        {
            return characters.ToList();
        }

        int Position(TicketCharacter c)
        {
            int at = order.IndexOf(c.Name);
            return at < 0 ? int.MaxValue : at;
        }

        // a stable sort: those not in the order keep their place among themselves
        return characters.Select((c, i) => (c, i)).OrderBy(x => Position(x.c)).ThenBy(x => x.i).Select(x => x.c).ToList();
    }

    /// <summary>Puts the dragged character in the place of the target one and saves the order of the whole list.</summary>
    private static void Move(string dragged, string target)
    {
        List<string> names = Sort(Aion2Tickets.Snapshot()).Select(c => c.Name).ToList();
        int to = names.IndexOf(target);
        if (dragged == target || to < 0 || !names.Remove(dragged))
        {
            return;
        }

        names.Insert(to, dragged);
        MeterSettings settings = MeterSettings.Load();
        settings.ChecklistOrder = names;
        settings.Save();
    }

    /// <summary>Makes a card of a list draggable and a place to drop on; <paramref name="moved"/> runs after the order was changed (the list builds itself again).</summary>
    internal static void Enable(Border card, string name, Action moved)
    {
        Point? start = null;
        card.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(card);
        card.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || start is not Point from)
            {
                return;
            }

            Point now = e.GetPosition(card);
            if (Math.Abs(now.X - from.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(now.Y - from.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            start = null;
            DragDrop.DoDragDrop(card, new DataObject(DragFormat, name), DragDropEffects.Move);
        };
        card.AllowDrop = true;
        card.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DragFormat) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        };
        card.DragEnter += (_, e) =>
        {
            if (e.Data.GetDataPresent(DragFormat))
            {
                card.SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");
            }
        };
        card.DragLeave += (_, _) => card.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        card.Drop += (_, e) =>
        {
            if (e.Data.GetData(DragFormat) is string dragged)
            {
                Move(dragged, name);
                moved();
            }

            e.Handled = true;
        };
    }
}
