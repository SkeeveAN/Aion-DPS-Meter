namespace AionDPS.Aion2;

/// <summary>
/// The stacks the player owns, by place. Every stack and every piece of gear has a number of its own that stays with it wherever it goes, and the game only ever names the new place: a sort lists the
/// places with a new content (28.12.2026: 17 of 58), putting something into a storage names its place there. A number that turns up at another place therefore frees the one it had.
/// Checked on 2026-12-28 against 29 logins of our recordings: inventory, character storage and account storage were right to the piece every time.
/// </summary>
internal sealed class StackBook
{
    internal readonly record struct Stack(int Item, long Quantity, long Expires, int Container, int Slot);

    private readonly Dictionary<ulong, Stack> _stacks = new();
    private readonly Dictionary<(int Container, int Slot), ulong> _at = new();

    public void Clear()
    {
        _stacks.Clear();
        _at.Clear();
    }

    /// <summary>Takes a record of the game over; returns how many pieces the stack had before, null for one that was not known.</summary>
    public long? Note(Aion2Stock.Record r)
    {
        long? before = null;
        if (_stacks.Remove(r.Id, out Stack old))
        {
            before = old.Quantity;
            // another stack may lie there by now (a sort names them one after the other)
            if (_at.TryGetValue((old.Container, old.Slot), out ulong there) && there == r.Id)
            {
                _at.Remove((old.Container, old.Slot));
            }
        }

        if (!r.Gone)
        {
            _stacks[r.Id] = new Stack(r.Item, r.Quantity, r.Expires, r.Container, r.Slot);
            _at[(r.Container, r.Slot)] = r.Id;
        }

        return before;
    }

    /// <summary>The stacks of a container (in no order).</summary>
    public IEnumerable<Stack> In(int container) => _at.Where(p => p.Key.Container == container).Select(p => _stacks[p.Value]);
}
