using ChurchPresenter.Services.Output.Displays;

namespace ChurchPresenter.Adapters.Display;

/// <summary>
/// Coalesces a burst of display-area events into one <see cref="DisplayTopologyChange"/>.
/// Requires: used from one thread (the UI thread).
/// Ensures: add then remove of one id cancels out; remove then add of one id becomes a change; an id appears in one list only.
/// </summary>
internal sealed class DisplayChangeAccumulator
{
    private readonly HashSet<string> _added = [];
    private readonly HashSet<string> _removed = [];
    private readonly HashSet<string> _changed = [];

    internal bool HasPending => _added.Count + _removed.Count + _changed.Count > 0;

    internal void NoteAdded(string id)
    {
        if (_removed.Remove(id))
            _changed.Add(id);
        else
            _added.Add(id);
    }

    internal void NoteRemoved(string id)
    {
        _changed.Remove(id);
        if (!_added.Remove(id))
            _removed.Add(id);
    }

    internal void NoteUpdated(string id)
    {
        if (!_added.Contains(id))
            _changed.Add(id);
    }

    /// <summary>Returns the pending change and clears the state; null when nothing is pending.</summary>
    internal DisplayTopologyChange? Take()
    {
        if (!HasPending)
            return null;

        var change = new DisplayTopologyChange([.. _added], [.. _removed], [.. _changed]);
        _added.Clear();
        _removed.Clear();
        _changed.Clear();
        return change;
    }
}
