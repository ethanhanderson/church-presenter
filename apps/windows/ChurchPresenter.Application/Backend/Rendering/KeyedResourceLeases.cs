#nullable enable

namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Shares one resource for each key and counts its holders (I159). The host keys one GPU device and one surface table by compositor,
/// so every screen on a compositor shares them; the last holder to leave gets the resource back to close.
/// Requires: the caller serializes calls (the UI thread).
/// Ensures: <c>create</c> runs once for each live key; <see cref="Release"/> returns the resource only when the last holder left, and then forgets the key.
/// </summary>
public sealed class KeyedResourceLeases<TKey, TResource>(IEqualityComparer<TKey>? comparer = null)
    where TKey : notnull
    where TResource : class
{
    private readonly Dictionary<TKey, Entry> _entries = new(comparer);

    /// <summary>Gets the number of live resources.</summary>
    public int Count => _entries.Count;

    /// <summary>Gets the number of holders of <paramref name="key"/>.</summary>
    public int HolderCount(TKey key) => _entries.TryGetValue(key, out Entry? entry) ? entry.Holders : 0;

    /// <summary>Joins the key, creating the resource for the first holder.</summary>
    public TResource Acquire(TKey key, Func<TKey, TResource> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        if (!_entries.TryGetValue(key, out Entry? entry))
        {
            entry = new Entry(create(key));
            _entries[key] = entry;
        }

        entry.Holders++;
        return entry.Resource;
    }

    /// <summary>Leaves the key. Returns the resource when this was the last holder; otherwise null (also for an unknown key).</summary>
    public TResource? Release(TKey key)
    {
        if (!_entries.TryGetValue(key, out Entry? entry))
            return null;

        entry.Holders--;
        if (entry.Holders > 0)
            return null;

        _entries.Remove(key);
        return entry.Resource;
    }

    private sealed class Entry(TResource resource)
    {
        public TResource Resource { get; } = resource;

        public int Holders { get; set; }
    }
}
