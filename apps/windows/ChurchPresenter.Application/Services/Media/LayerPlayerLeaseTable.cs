#nullable enable

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.HostAdapter;

namespace ChurchPresenter.Services.Media;

/// <summary>
/// Keys one retained media player per (layer id, take id) of a live media layer take (a custom media layer and the built-in media layer are two layers),
/// shared by every screen that shows that take (I159). A new take on a layer gets a new player, so the old player can finish its outgoing transition and
/// a late end of the old player names the old take (I159, C737).
/// A screen joins a take with <see cref="Acquire"/> and leaves with <see cref="Release"/>; the player
/// is created once and handed back for disposal only when the last screen has left.
/// Requires: the caller serializes calls (the host registry holds its own gate).
/// Ensures: the player count equals the number of live layer takes and never grows with the number of screens.
/// </summary>
public sealed class LayerPlayerLeaseTable<T> where T : class
{
    /// <summary>Screen id used in the shared slot id that keys a layer's players.</summary>
    public const string SharedScreenId = "*";

    private readonly Dictionary<LeaseKey, Entry> _entries = new();

    private readonly record struct LeaseKey(LayerId Layer, long Take, string Member);

    /// <summary>Gets the number of live players (one per layer take).</summary>
    public int PlayerCount => _entries.Count;

    /// <summary>Gets all live players.</summary>
    public IReadOnlyCollection<T> Players => _entries.Values.Select(static entry => entry.Player).ToArray();

    /// <summary>Maps a per-screen slot id to the layer-only slot id the shared player carries.</summary>
    public static LayerSlotId Shared(LayerSlotId slotId) => LayerSlotId.For(SharedScreenId, slotId.Layer);

    private static LeaseKey KeyOf(LayerSlotId slotId, long take, string member) => new(slotId.Layer, take, member);

    /// <summary>Gets the number of screens holding the player of <paramref name="slotId"/>'s layer take.</summary>
    public int HolderCount(LayerSlotId slotId, long take, string member = "") =>
        _entries.TryGetValue(KeyOf(slotId, take, member), out Entry? entry) ? entry.Screens.Count : 0;

    /// <summary>Joins the screen to the layer take's player, creating the player when the take has none.</summary>
    public T Acquire(LayerSlotId slotId, long take, Func<LayerSlotId, T> create, string member = "")
    {
        LeaseKey key = KeyOf(slotId, take, member);
        if (!_entries.TryGetValue(key, out Entry? entry))
        {
            entry = new Entry(create(Shared(slotId)));
            _entries[key] = entry;
        }

        entry.Screens.Add(slotId.ScreenId);
        return entry.Player;
    }

    /// <summary>
    /// Joins the screen to the layer take with an existing (prepared) player. Returns the player this call replaced, or null.
    /// Requires: the caller disposes a returned player; the table no longer holds it.
    /// </summary>
    public T? Adopt(LayerSlotId slotId, long take, T player, string member = "")
    {
        LeaseKey key = KeyOf(slotId, take, member);
        T? replaced = null;
        if (_entries.TryGetValue(key, out Entry? entry))
        {
            if (!ReferenceEquals(entry.Player, player))
            {
                replaced = entry.Player;
                entry = new Entry(player, entry.Screens);
                _entries[key] = entry;
            }
        }
        else
        {
            entry = new Entry(player);
            _entries[key] = entry;
        }

        entry.Screens.Add(slotId.ScreenId);
        return replaced;
    }

    /// <summary>Gets the layer take's player when present.</summary>
    public T? TryGet(LayerSlotId slotId, long take, string member = "") =>
        _entries.TryGetValue(KeyOf(slotId, take, member), out Entry? entry) ? entry.Player : null;

    /// <summary>Removes the screen from one take. Returns the player to dispose when this was the last screen, otherwise null.</summary>
    public T? Release(LayerSlotId slotId, long take, string member = "")
    {
        LeaseKey key = KeyOf(slotId, take, member);
        if (!_entries.TryGetValue(key, out Entry? entry))
            return null;

        entry.Screens.Remove(slotId.ScreenId);
        if (entry.Screens.Count > 0)
            return null;

        _entries.Remove(key);
        return entry.Player;
    }

    /// <summary>
    /// Removes the screen from every take of the layer whose id is below <paramref name="keepTake"/> (<c>long.MaxValue</c> removes all takes).
    /// Returns the players to dispose, which are the ones this screen was the last holder of. The host calls it after the outgoing transition of a retake.
    /// </summary>
    public IReadOnlyList<T> ReleaseBefore(LayerSlotId slotId, long keepTake)
    {
        List<T> dispose = [];
        foreach (LeaseKey key in _entries.Keys.Where(key => key.Layer == slotId.Layer && key.Take < keepTake).ToArray())
        {
            if (Release(slotId, key.Take, key.Member) is { } player)
                dispose.Add(player);
        }

        return dispose;
    }

    /// <summary>
    /// Removes the screen from every take of every layer (the screen left the topology). Returns the players this screen was the last holder of.
    /// </summary>
    public IReadOnlyList<T> ReleaseScreen(string screenId)
    {
        List<T> dispose = [];
        foreach ((LeaseKey key, Entry entry) in _entries.ToArray())
        {
            if (!entry.Screens.Remove(screenId) || entry.Screens.Count > 0)
                continue;

            _entries.Remove(key);
            dispose.Add(entry.Player);
        }

        return dispose;
    }

    /// <summary>Removes every player and returns them for disposal.</summary>
    public T[] Clear()
    {
        T[] players = _entries.Values.Select(static entry => entry.Player).ToArray();
        _entries.Clear();
        return players;
    }

    private sealed class Entry(T player, HashSet<string>? screens = null)
    {
        public T Player { get; } = player;

        public HashSet<string> Screens { get; } = screens ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }
}
