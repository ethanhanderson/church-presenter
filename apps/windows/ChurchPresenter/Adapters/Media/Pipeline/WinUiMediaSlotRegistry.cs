#nullable enable

using ChurchPresenter.Backend.Pipeline.HostAdapter;
using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Services.Media;
using ChurchPresenter.Services.Pipeline;

using Microsoft.UI.Composition;

namespace ChurchPresenter.Adapters.Media.Pipeline;

/// <summary>
/// Tracks active WinUI media slot bindings by layer slot id.
/// </summary>
public sealed class WinUiMediaSlotRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<LayerSlotId, WinUiMediaSlotAdapter> _activeBindings = new();
    private readonly Dictionary<string, WinUiMediaSlotAdapter> _preparedBindings = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WinUiMediaSlotAdapter> _inSlideBindings = new(StringComparer.OrdinalIgnoreCase);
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

    /// <summary>Gets or creates one in-slide live surface player distinct from the Media output layer.</summary>
    public WinUiMediaSlotAdapter GetOrCreateInSlide(
        LayerSlotId slotId,
        string nodeKey,
        string playerId,
        string? sourcePath = null,
        bool? loop = null)
    {
        string key = BuildInSlideKey(slotId, nodeKey);
        lock (_gate)
        {
            if (_inSlideBindings.TryGetValue(key, out WinUiMediaSlotAdapter? existing))
                return existing;

            WinUiMediaSlotAdapter created = new(slotId, playerId);
            _inSlideBindings[key] = created;
            _ = sourcePath;
            _ = loop;
            return created;
        }
    }

    /// <summary>Gets or creates one media slot binding.</summary>
    public WinUiMediaSlotAdapter GetOrCreate(
        LayerSlotId slotId,
        string playerId,
        string? sourcePath = null,
        bool? loop = null)
    {
        lock (_gate)
        {
            if (!string.IsNullOrWhiteSpace(sourcePath) && loop.HasValue)
            {
                string preparedKey = BuildPreparedKey(slotId, sourcePath, loop.Value);
                if (_preparedBindings.TryGetValue(preparedKey, out WinUiMediaSlotAdapter? prepared))
                {
                    _activeBindings[slotId] = prepared;
                    return prepared;
                }
            }

            if (_activeBindings.TryGetValue(slotId, out WinUiMediaSlotAdapter? existing))
                return existing;

            WinUiMediaSlotAdapter created = new(slotId, playerId);
            _activeBindings[slotId] = created;
            if (!string.IsNullOrWhiteSpace(sourcePath) && loop.HasValue)
                _preparedBindings[BuildPreparedKey(slotId, sourcePath, loop.Value)] = created;

            return created;
        }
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

            WinUiMediaSlotAdapter created = new(slotId, playerId);
            _preparedBindings[key] = created;
            return created;
        }
    }

    /// <summary>Gets an existing binding when present.</summary>
    public WinUiMediaSlotAdapter? TryGet(LayerSlotId slotId)
    {
        lock (_gate)
            return _activeBindings.TryGetValue(slotId, out WinUiMediaSlotAdapter? binding) ? binding : null;
    }

    /// <summary>Removes and disposes one binding.</summary>
    public async Task RemoveAsync(LayerSlotId slotId)
    {
        WinUiMediaSlotAdapter? binding;
        WinUiMediaSlotAdapter[] preparedBindings;
        lock (_gate)
        {
            _activeBindings.Remove(slotId, out binding);
            string[] keys = _preparedBindings.Keys
                .Where(key => key.StartsWith(slotId.ToString(), StringComparison.OrdinalIgnoreCase))
                .ToArray();
            preparedBindings = keys.Select(key => _preparedBindings[key]).Distinct().ToArray();
            foreach (string key in keys)
                _preparedBindings.Remove(key);
        }

        if (binding != null)
            await binding.DisposeAsync().ConfigureAwait(false);

        foreach (WinUiMediaSlotAdapter prepared in preparedBindings)
        {
            if (!ReferenceEquals(prepared, binding))
                await prepared.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Disposes all active bindings.</summary>
    public async Task ClearAsync()
    {
        WinUiMediaSlotAdapter[] bindings;
        InSlideLiveInputBinding[] liveInputs;
        lock (_gate)
        {
            bindings = _activeBindings.Values
                .Concat(_preparedBindings.Values)
                .Concat(_inSlideBindings.Values)
                .Distinct()
                .ToArray();
            liveInputs = _inSlideLiveInputs.Values.ToArray();
            _activeBindings.Clear();
            _preparedBindings.Clear();
            _inSlideBindings.Clear();
            _inSlideLiveInputs.Clear();
        }

        foreach (WinUiMediaSlotAdapter binding in bindings)
            await binding.DisposeAsync().ConfigureAwait(false);

        foreach (InSlideLiveInputBinding liveInput in liveInputs)
            liveInput.Dispose();
    }

    private static string BuildInSlideKey(LayerSlotId slotId, string nodeKey) =>
        string.Concat(slotId.ToString(), ":in-slide:", nodeKey);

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

        return string.Concat(slotId.ToString(), "|", normalizedPath, "|", loop);
    }
}
