namespace ChurchPresenter.Data;

/// <summary>
/// An item a list can select apart from keyboard focus. Selected draws the accent overlay that the slide cards use;
/// it never cues the item.
/// </summary>
public interface ISelectable
{
    bool IsSelected { get; set; }
}

/// <summary>One delete that can be undone: what it was, where it came from, and how to put it back.</summary>
public sealed class Deleted
{
    /// <summary>The list it came from, such as "messages" or "timers". A list's menu offers only its own deletes.</summary>
    public required string Scope { get; init; }
    public required string Name { get; init; }
    public required Action Restore { get; init; }
    /// <summary>The content item that was deleted, if it is one item.</summary>
    public Guid Item { get; init; }
    public DateTime Time { get; } = DateTime.Now;
}

/// <summary>
/// The undo stack for deletes across the app. Ctrl+Z and each list's "Undo delete" item restore from here.
/// Ensures: a restore puts back the same object, so its settings, triggers and shortcut come back with it.
/// </summary>
public static class Trash
{
    const int Limit = 30;
    static readonly List<Deleted> _items = [];

    public static event Action? Changed;

    /// <summary>When the last delete came, also when it came back since.</summary>
    public static DateTime LastTime { get; private set; }

    public static Deleted? Latest => _items.Count > 0 ? _items[^1] : null;

    public static Deleted? LatestIn(string scope) => _items.LastOrDefault(d => d.Scope == scope);

    public static void Push(string scope, string name, Action restore, Guid item = default)
    {
        _items.Add(new Deleted { Scope = scope, Name = name, Restore = restore, Item = item });
        LastTime = _items[^1].Time;
        if (_items.Count > Limit) _items.RemoveAt(0);
        Changed?.Invoke();
        LiveState.Current.Announce($"Deleted {name}. Press Ctrl+Z to undo.");
    }

    /// <summary>
    /// Restores the newest delete of this scope, or the newest of all when scope is null. Returns what came back; null when
    /// there is nothing, or when the disk refuses it, and then it can be tried again. What came back has the present names.
    /// </summary>
    public static Deleted? Undo(string? scope = null)
    {
        var d = scope is null ? Latest : LatestIn(scope);
        if (d is null) return null;
        try { d.Restore(); }
        catch (Exception e) when (AppLibrary.IsDiskError(e))
        {
            LiveState.Current.Announce($"{d.Name} did not come back: {(e.InnerException ?? e).Message}");
            return null;
        }
        _items.Remove(d);
        ContentNames.Refresh();
        Changed?.Invoke();
        LiveState.Current.Announce($"Restored {d.Name}");
        return d;
    }

    /// <summary>Restores one deleted item in its place. Returns false when its delete is not in this list any more.</summary>
    public static bool Restore(Guid item)
    {
        if (_items.FindLast(d => d.Item == item) is not { } d) return false;
        d.Restore();
        _items.Remove(d);
        ContentNames.Refresh();
        Changed?.Invoke();
        LiveState.Current.Announce($"Restored {d.Name}");
        return true;
    }

    /// <summary>Drops the undo of an item that came back in another way.</summary>
    public static void Forget(Guid item) { if (_items.RemoveAll(d => d.Item == item) > 0) Changed?.Invoke(); }

    /// <summary>A scenario load replaces the lists, so old deletes would restore into lists that no longer show.</summary>
    public static void Clear() { _items.Clear(); Changed?.Invoke(); }

    /// <summary>Clamps an old index into a list that may have changed since the delete.</summary>
    public static int At(int index, int count) => Math.Clamp(index, 0, count);
}
