#nullable enable

using ChurchPresenter.Backend.Pipeline.HostAdapter;
using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Services.Media;
using ChurchPresenter.Services.Pipeline;

using Microsoft.UI.Composition;

namespace ChurchPresenter.Adapters.Media.Pipeline;

/// <summary>
/// Tracks active WinUI media slot bindings: one player per layer, shared by every screen that shows it (I159, <see cref="LayerPlayerLeaseTable{T}"/>).
/// </summary>
public sealed class WinUiMediaSlotRegistry
{
    // I159: guards short dictionary updates only; no awaits inside the gate.
    private readonly object _gate = new();
    private readonly LayerPlayerLeaseTable<WinUiMediaSlotAdapter> _active = new();
    private readonly Dictionary<string, WinUiMediaSlotAdapter> _preparedBindings = new(StringComparer.OrdinalIgnoreCase);
    // In-slide players: one per (layer, take id, slide media element), shared by every screen that shows the slide, like the layer players (I159).
    private readonly LayerPlayerLeaseTable<WinUiMediaSlotAdapter> _inSlide = new();
    private readonly Dictionary<string, InSlideLiveInputBinding> _inSlideLiveInputs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or creates one in-slide live-input renderer keyed by source id so duplicate fills share one
    /// capture session (REQ-OBJ-043).
    /// </summary>
    internal InSlideLiveInputBinding GetOrCreateInSlideLiveInput(string sourceId, Compositor compositor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentNullException.ThrowIfNull(compositor);
        string normalized = sourceId.Trim();
        lock (_gate)
        {
            if (_inSlideLiveInputs.TryGetValue(normalized, out InSlideLiveInputBinding? existing))
                return existing;

            var created = new InSlideLiveInputBinding(compositor);
            _inSlideLiveInputs[normalized] = created;
            return created;
        }
    }

    /// <summary>
    /// Gets or creates the in-slide live surface player of one slide media element in one layer take, and joins <paramref name="slotId"/>'s screen to it (I159).
    /// Every screen that shows the take gets the same player. A new take gets a new player; <see cref="ReleaseBeforeAsync"/> gives the older ones back.
    /// The element is keyed by node key, source path, and loop flag, so two slides of one take never share a player for different media.
    /// </summary>
    public WinUiMediaSlotAdapter GetOrCreateInSlide(
        LayerSlotId slotId,
        long takeId,
        string nodeKey,
        string playerId,
        string? sourcePath = null,
        bool? loop = null)
    {
        string member = BuildInSlideMember(nodeKey, sourcePath, loop);
        lock (_gate)
            return _inSlide.Acquire(slotId, takeId, shared => new WinUiMediaSlotAdapter(shared, playerId), member);
    }

    /// <summary>
    /// Gets or creates the media player of one layer take and joins <paramref name="slotId"/>'s screen to it (I159).
    /// A new take id on the same layer gives a new player; the player of the older take stays until the host releases it (I159).
    /// </summary>
    public WinUiMediaSlotAdapter GetOrCreate(
        LayerSlotId slotId,
        long takeId,
        string playerId,
        string? sourcePath = null,
        bool? loop = null)
    {
        WinUiMediaSlotAdapter? replaced = null;
        WinUiMediaSlotAdapter result;
        lock (_gate)
        {
            WinUiMediaSlotAdapter? prepared = FindPreparedLocked(slotId, takeId, sourcePath, loop);
            if (prepared is not null)
            {
                // A warm-up player becomes the player of this take and leaves the prepared map, so no later take can adopt it too.
                prepared.TakeId = takeId;
                replaced = _active.Adopt(slotId, takeId, prepared);
                ForgetPrepared(prepared);
                result = prepared;
            }
            else
            {
                result = _active.Acquire(slotId, takeId, shared => new WinUiMediaSlotAdapter(shared, playerId) { TakeId = takeId });
            }
        }

        // The adapter this call replaced would otherwise leak and keep playing audio. Dispose it outside the gate.
        if (replaced is not null && !ReferenceEquals(replaced, result))
            DisposeDetached(replaced);

        return result;
    }

    // Caller holds _gate. A take that already has a player joins it. Else a warm-up player for the same source and loop flag is used.
    private WinUiMediaSlotAdapter? FindPreparedLocked(LayerSlotId slotId, long takeId, string? sourcePath, bool? loop)
    {
        if (_active.TryGet(slotId, takeId) is not null || string.IsNullOrWhiteSpace(sourcePath) || !loop.HasValue)
            return null;

        return _preparedBindings.TryGetValue(BuildPreparedKey(slotId, sourcePath, loop.Value), out WinUiMediaSlotAdapter? prepared)
            ? prepared
            : null;
    }

    // I159: caller holds _gate. An adopted adapter must not stay reachable through the prepared map.
    private void ForgetPrepared(WinUiMediaSlotAdapter? adapter)
    {
        if (adapter is null)
            return;

        foreach (string key in _preparedBindings.Where(pair => ReferenceEquals(pair.Value, adapter)).Select(pair => pair.Key).ToArray())
            _preparedBindings.Remove(key);
    }
    private static void DisposeDetached(WinUiMediaSlotAdapter adapter) =>
        _ = DisposeObservedAsync(adapter);

    private static async Task DisposeObservedAsync(WinUiMediaSlotAdapter adapter)
    {
        var batch = new DisposalBatch();
        await batch.DisposeAsync(adapter).ConfigureAwait(false);
        // A failed disposal of a replaced adapter has no caller to report to; the batch keeps it from becoming unobserved.
        _ = batch.ErrorCount;
    }

    /// <summary>Gets or creates a retained binding for startup preloading without making it active.</summary>
    public WinUiMediaSlotAdapter GetOrCreatePrepared(
        LayerSlotId slotId,
        string playerId,
        string sourcePath,
        bool loop)
    {
        lock (_gate)
        {
            string key = BuildPreparedKey(slotId, sourcePath, loop);
            if (_preparedBindings.TryGetValue(key, out WinUiMediaSlotAdapter? existing))
            {
                return existing;
            }

            WinUiMediaSlotAdapter created = new(LayerPlayerLeaseTable<WinUiMediaSlotAdapter>.Shared(slotId), playerId);
            _preparedBindings[key] = created;
            return created;
        }
    }

    /// <summary>Gets the player of one layer take when present.</summary>
    public WinUiMediaSlotAdapter? TryGet(LayerSlotId slotId, long takeId)
    {
        lock (_gate)
            return _active.TryGet(slotId, takeId);
    }

    /// <summary>
    /// Releases one screen's hold on the player of one layer take. The player is disposed only when the last screen
    /// has released it (I159); until then every other screen keeps the same warm player (I19).
    /// </summary>
    public async Task RemoveAsync(LayerSlotId slotId, long takeId)
    {
        WinUiMediaSlotAdapter? binding;
        lock (_gate)
            binding = _active.Release(slotId, takeId);

        await DisposeAllAsync(binding is null ? [] : [binding]).ConfigureAwait(false);
    }

    /// <summary>
    /// Releases this screen's hold on every take of the layer older than <paramref name="keepTake"/>. A value of <c>long.MaxValue</c> releases all takes.
    /// The host calls it after the outgoing transition of a retake, after a clear, and after an exit (I159).
    /// </summary>
    public async Task ReleaseBeforeAsync(LayerSlotId slotId, long keepTake, long? keepInSlideTake = null)
    {
        IReadOnlyList<WinUiMediaSlotAdapter> players;
        lock (_gate)
        {
            players = [.. _active.ReleaseBefore(slotId, keepTake), .. _inSlide.ReleaseBefore(slotId, keepInSlideTake ?? keepTake)];
        }

        await DisposeAllAsync(players).ConfigureAwait(false);
    }

    /// <summary>
    /// Releases one screen's hold on every player of every layer (the screen left the topology). A player is disposed only when its last screen left (I159).
    /// </summary>
    public async Task ReleaseScreenAsync(string screenId)
    {
        IReadOnlyList<WinUiMediaSlotAdapter> players;
        lock (_gate)
            players = [.. _active.ReleaseScreen(screenId), .. _inSlide.ReleaseScreen(screenId)];

        await DisposeAllAsync(players).ConfigureAwait(false);
    }

    private static async Task DisposeAllAsync(IReadOnlyList<WinUiMediaSlotAdapter> players)
    {
        var batch = new DisposalBatch();
        foreach (WinUiMediaSlotAdapter player in players)
            await batch.DisposeAsync(player).ConfigureAwait(false);

        batch.ThrowIfAny();
    }
    /// <summary>Disposes all active bindings.</summary>
    public async Task ClearAsync()
    {
        WinUiMediaSlotAdapter[] bindings;
        InSlideLiveInputBinding[] liveInputs;
        lock (_gate)
        {
            bindings = _active.Players
                .Concat(_preparedBindings.Values)
                .Concat(_inSlide.Players)
                .Distinct()
                .ToArray();
            liveInputs = _inSlideLiveInputs.Values.ToArray();
            _active.Clear();
            _preparedBindings.Clear();
            _inSlide.Clear();
            _inSlideLiveInputs.Clear();
        }

        var batch = new DisposalBatch();
        foreach (WinUiMediaSlotAdapter binding in bindings)
            await batch.DisposeAsync(binding).ConfigureAwait(false);

        foreach (InSlideLiveInputBinding liveInput in liveInputs)
            batch.Dispose(liveInput);

        batch.ThrowIfAny();
    }

    private static string BuildInSlideMember(string nodeKey, string? sourcePath, bool? loop) =>
        string.Concat(nodeKey, "|", sourcePath?.Trim().Replace('\\', '/') ?? string.Empty, "|", loop?.ToString() ?? string.Empty);

    private static string BuildPreparedKey(LayerSlotId slotId, string sourcePath, bool loop)
    {
        string normalizedPath;
        try
        {
            normalizedPath = ChurchPresenter.Adapters.Media.MediaSourceFactory.IsStreamUrl(sourcePath)
                ? sourcePath.Trim()
                : Path.GetFullPath(sourcePath).Replace('\\', '/');
        }
        catch
        {
            normalizedPath = sourcePath.Trim().Replace('\\', '/');
        }

        return string.Concat(LayerPlayerLeaseTable<WinUiMediaSlotAdapter>.Shared(slotId).ToString(), "|", normalizedPath, "|", loop);
    }
}
