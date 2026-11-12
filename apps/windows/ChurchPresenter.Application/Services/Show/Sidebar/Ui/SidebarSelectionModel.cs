namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>
/// Pure selection state for the items pane (LIB-067): single, Ctrl, Shift, range, anchor, select all, and clear.
/// It works on ordered row ids, so it needs no UI types. The list view reports its own selection into it and
/// keyboard commands read it back.
/// </summary>
public sealed class SidebarSelectionModel
{
    private readonly HashSet<string> _selected = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _order = Array.Empty<string>();

    /// <summary>The row a Shift range starts from. Null when nothing was clicked yet.</summary>
    public string? Anchor { get; private set; }

    /// <summary>The row the next Up or Down key moves from. Null when nothing was clicked yet.</summary>
    public string? Focus { get; private set; }

    /// <summary>Selected ids in list order.</summary>
    public IReadOnlyList<string> SelectedIds => _order.Where(_selected.Contains).ToList();

    public int Count => _selected.Count;

    public bool IsSelected(string id) => _selected.Contains(id);

    /// <summary>Sets the ordered ids after a refresh. Ids that vanished leave the selection (LIB-075).</summary>
    public void SetOrder(IReadOnlyList<string> order)
    {
        _order = order ?? throw new ArgumentNullException(nameof(order));
        var present = new HashSet<string>(order, StringComparer.Ordinal);
        _selected.RemoveWhere(id => !present.Contains(id));
        if (Anchor != null && !present.Contains(Anchor))
            Anchor = _selected.FirstOrDefault();
        if (Focus != null && !present.Contains(Focus))
            Focus = Anchor;
    }

    /// <summary>Plain click: selects only this row.</summary>
    public void Click(string id)
    {
        _selected.Clear();
        _selected.Add(id);
        Anchor = id;
        Focus = id;
    }

    /// <summary>Ctrl+click: toggles this row and keeps the rest.</summary>
    public void CtrlClick(string id)
    {
        if (!_selected.Remove(id))
            _selected.Add(id);

        Anchor = id;
        Focus = id;
    }

    /// <summary>Shift+click: selects the range from the anchor to this row. Without an anchor it acts like a click.</summary>
    public void ShiftClick(string id)
    {
        var anchorIndex = Anchor == null ? -1 : IndexOf(Anchor);
        var targetIndex = IndexOf(id);
        if (anchorIndex < 0 || targetIndex < 0)
        {
            Click(id);
            return;
        }

        _selected.Clear();
        for (var i = Math.Min(anchorIndex, targetIndex); i <= Math.Max(anchorIndex, targetIndex); i++)
            _selected.Add(_order[i]);

        Focus = id;
    }

    /// <summary>Ctrl+A.</summary>
    public void SelectAll()
    {
        _selected.Clear();
        foreach (var id in _order)
            _selected.Add(id);

        Anchor ??= _order.FirstOrDefault();
        Focus ??= Anchor;
    }

    /// <summary>Escape.</summary>
    public void Clear()
    {
        _selected.Clear();
        Anchor = null;
        Focus = null;
    }

    /// <summary>Replaces the selection, for example when the list view reports its own change.</summary>
    public void ReplaceWith(IEnumerable<string> ids)
    {
        _selected.Clear();
        foreach (var id in ids)
            _selected.Add(id);

        if (_selected.Count == 0)
        {
            Anchor = null;
            Focus = null;
            return;
        }

        if (Anchor == null || !_selected.Contains(Anchor))
            Anchor = SelectedIds[0];
        if (Focus == null || !_selected.Contains(Focus))
            Focus = Anchor;
    }

    /// <summary>Up or Down: selects the neighbor of the focus row. Extend keeps the anchor and grows the range.</summary>
    public void Move(int delta, bool extend)
    {
        if (_order.Count == 0)
            return;

        var from = Focus == null ? -1 : IndexOf(Focus);
        var start = delta > 0 ? 0 : _order.Count - 1;
        var next = Math.Clamp(from < 0 ? start : from + delta, 0, _order.Count - 1);
        if (extend)
            ShiftClick(_order[next]);
        else
            Click(_order[next]);
    }

    private int IndexOf(string id)
    {
        for (var i = 0; i < _order.Count; i++)
        {
            if (_order[i] == id)
                return i;
        }

        return -1;
    }
}
