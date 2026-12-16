namespace ChurchPresenter.Services.Show.Deck;

/// <summary>
/// The memory policy of the slide deck image cache (I179): which images the cache keeps and which it lets go.
/// Each key has a byte cost (the size of the image the cache holds). Pinned keys (the cards the deck shows now) are never
/// evicted. The other keys stay within a byte budget, and the least recently used key goes first.
/// Not thread safe: the owner calls it under its own lock or on one thread.
/// </summary>
public sealed class DeckThumbnailResidency
{
    /// <summary>The default budget for images that the deck does not show now: 256 MB.</summary>
    public const long DefaultUnpinnedBudgetBytes = 256L * 1024 * 1024;

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _recency = new();
    private HashSet<string> _pinned = new(StringComparer.Ordinal);

    /// <summary>Requires: <paramref name="unpinnedBudgetBytes"/> &gt; 0.</summary>
    public DeckThumbnailResidency(long unpinnedBudgetBytes = DefaultUnpinnedBudgetBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(unpinnedBudgetBytes);
        UnpinnedBudgetBytes = unpinnedBudgetBytes;
    }

    public long UnpinnedBudgetBytes { get; }

    /// <summary>The sum of the byte costs of every key held, pinned or not.</summary>
    public long ResidentBytes { get; private set; }

    /// <summary>The sum of the byte costs of the held keys that are not pinned. Ensures: never above the budget after a call returns.</summary>
    public long UnpinnedBytes { get; private set; }

    public int Count => _entries.Count;

    public bool Contains(string key) => _entries.ContainsKey(key);

    /// <summary>
    /// Requires: <paramref name="bytes"/> &gt;= 0.
    /// Ensures: <paramref name="key"/> is held with this cost as the most recently used key (an existing key takes the new cost).
    /// Ensures: returns the keys evicted to keep unpinned bytes within the budget, least recently used first. The result never
    /// holds <paramref name="key"/> or a pinned key; a new unpinned key larger than the whole budget is held alone.
    /// </summary>
    public IReadOnlyList<string> Add(string key, long bytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);

        Remove(key);
        LinkedListNode<string> node = _recency.AddFirst(key);
        _entries[key] = new Entry(bytes, node);
        ResidentBytes += bytes;
        if (!_pinned.Contains(key))
            UnpinnedBytes += bytes;

        return EvictOverBudget(protectedKey: key);
    }

    /// <summary>Ensures: a held key becomes the most recently used key; an unknown key changes nothing.</summary>
    public void Touch(string key)
    {
        if (!_entries.TryGetValue(key, out Entry? entry))
            return;

        _recency.Remove(entry.Node);
        _recency.AddFirst(entry.Node);
    }

    /// <summary>Ensures: the key is no longer held; returns false when it was not held.</summary>
    public bool Remove(string key)
    {
        if (!_entries.Remove(key, out Entry? entry))
            return false;

        _recency.Remove(entry.Node);
        ResidentBytes -= entry.Bytes;
        if (!_pinned.Contains(key))
            UnpinnedBytes -= entry.Bytes;

        return true;
    }

    /// <summary>Ensures: no held key starts with <paramref name="prefix"/>; returns the keys removed.</summary>
    public IReadOnlyList<string> RemovePrefix(string prefix)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        string[] removed = _entries.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        foreach (string key in removed)
            Remove(key);

        return removed;
    }

    /// <summary>Ensures: nothing is held and nothing is pinned.</summary>
    public void Clear()
    {
        _entries.Clear();
        _recency.Clear();
        _pinned = new HashSet<string>(StringComparer.Ordinal);
        ResidentBytes = 0;
        UnpinnedBytes = 0;
    }

    /// <summary>
    /// Ensures: <paramref name="keys"/> replaces the pinned set (a key that is not held yet is pinned when it is added).
    /// Ensures: returns the keys evicted because keys that are no longer pinned put the unpinned bytes over the budget.
    /// </summary>
    public IReadOnlyList<string> Pin(IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        _pinned = new HashSet<string>(keys, StringComparer.Ordinal);
        UnpinnedBytes = _entries.Where(pair => !_pinned.Contains(pair.Key)).Sum(static pair => pair.Value.Bytes);
        return EvictOverBudget(protectedKey: null);
    }

    private List<string> EvictOverBudget(string? protectedKey)
    {
        var evicted = new List<string>();
        LinkedListNode<string>? node = _recency.Last;
        while (UnpinnedBytes > UnpinnedBudgetBytes && node is not null)
        {
            LinkedListNode<string>? previous = node.Previous;
            string key = node.Value;
            if (!_pinned.Contains(key) && !string.Equals(key, protectedKey, StringComparison.Ordinal))
            {
                Remove(key);
                evicted.Add(key);
            }

            node = previous;
        }

        return evicted;
    }

    private sealed record Entry(long Bytes, LinkedListNode<string> Node);
}
