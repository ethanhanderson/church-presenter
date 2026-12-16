using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Output;

/// <summary>
/// Resolves portable Looks with machine-local activation state for title-bar routing.
/// </summary>
public sealed class OutputRoutingService(
    IMachineStateService machineState,
    ISharedConfigService sharedConfig,
    IOutputTopologyService topology,
    ILogger<OutputRoutingService> logger) : IOutputRoutingService
{
    private readonly IMachineStateService _machineState = machineState ?? throw new ArgumentNullException(nameof(machineState));
    private readonly ISharedConfigService _sharedConfig = sharedConfig ?? throw new ArgumentNullException(nameof(sharedConfig));
    private readonly IOutputTopologyService _topology = topology ?? throw new ArgumentNullException(nameof(topology));
    private readonly ILogger<OutputRoutingService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public IReadOnlyList<OutputFeedDefinition> Feeds => _topology.AudienceScreens;

    /// <inheritdoc />
    public IReadOnlyList<OutputLookDefinition> Looks => BuildLooks();

    /// <inheritdoc />
    public string ActiveLookId => NormalizeActiveLookId(_machineState.OutputBinding.ActiveLookId, Looks);

    /// <inheritdoc />
    public OutputLookDefinition ActiveLook
    {
        get
        {
            // One snapshot, so the id and the Look come from the same list.
            IReadOnlyList<OutputLookDefinition> looks = Looks;
            string activeId = NormalizeActiveLookId(_machineState.OutputBinding.ActiveLookId, looks);
            return looks.First(look => SameId(look.Id, activeId)).Clone();
        }
    }

    /// <inheritdoc />
    public bool RoutesLayer(string feedId, OutputLayerKind layerKind)
    {
        if (string.IsNullOrWhiteSpace(feedId))
            return true;

        var route = ActiveLook.ResolveRouting(feedId);
        return route.Routes(layerKind);
    }

    /// <inheritdoc />
    public async Task SetActiveLookAsync(string lookId, CancellationToken cancellationToken = default)
    {
        var effectiveLookId = NormalizeActiveLookId(lookId, Looks);
        _machineState.UpdateOutputBinding(binding => binding.ActiveLookId = effectiveLookId);
        await _machineState.SaveAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Activated output look {LookId}.", effectiveLookId);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public async Task SetLayerRoutingAsync(string feedId, OutputLayerKind layerKind, bool enabled, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(feedId))
            return;

        _sharedConfig.UpdateOutput(output =>
        {
            OutputLookDefinition editableLook = BeginActiveLookEdit(output);
            var route = editableLook.Routes.FirstOrDefault(candidate =>
                string.Equals(candidate.FeedId, feedId, StringComparison.OrdinalIgnoreCase));

            if (route == null)
            {
                route = new OutputLookFeedRouting { FeedId = feedId, Slide = true, Media = true };
                OutputRoutingDefaults.EnsureLayerRoutes(route);
                editableLook.Routes.Add(route);
            }

            route.SetRoute(layerKind, enabled);

            UpsertLook(output, editableLook);
        });

        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Updated output routing for feed {FeedId} layer {LayerKind} -> {Enabled}.", feedId, layerKind, enabled);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public async Task SetRoutesAsync(IEnumerable<OutputLookFeedRouting> routes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(routes);

        string editedLookId = string.Empty;
        List<OutputLookFeedRouting> normalizedRoutes = NormalizeRoutes(routes, Feeds).ToList();

        _sharedConfig.UpdateOutput(output =>
        {
            OutputLookDefinition editableLook = BeginActiveLookEdit(output);
            editedLookId = editableLook.Id;
            editableLook.Routes = normalizedRoutes.Select(static route => route.Clone()).ToList();
            EnsureMaskDefinitions(output, normalizedRoutes);
            UpsertLook(output, editableLook);
        });

        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Updated {RouteCount} output routes for look {LookId}.", normalizedRoutes.Count, editedLookId);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public async Task SetClearGroupsAsync(IEnumerable<OutputLookClearGroupDefinition> clearGroups, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clearGroups);

        string editedLookId = string.Empty;
        List<string> dropped = [];
        List<OutputLookClearGroupDefinition> normalizedGroups = clearGroups
            .Select(group => NormalizeClearGroup(group, operatorSave: true, dropped))
            .Where(static group => !string.IsNullOrWhiteSpace(group.Id) && HasClearTarget(group))
            .ToList();
        if (dropped.Count > 0)
            _logger.LogInformation("Dropped {Count} clear group layer ids that are not layers or are Mask: {Ids}.", dropped.Count, string.Join(", ", dropped));

        _sharedConfig.UpdateOutput(output =>
        {
            OutputLookDefinition editableLook = BeginActiveLookEdit(output);
            editedLookId = editableLook.Id;
            editableLook.ClearGroups = normalizedGroups.Select(static group => group.Clone()).ToList();
            UpsertLook(output, editableLook);
        });

        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Updated {ClearGroupCount} clear groups for output look {LookId}.", normalizedGroups.Count, editedLookId);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public async Task<OutputLookDefinition> CreateLookAsync(string? name, string? copyFromLookId = null, CancellationToken cancellationToken = default)
    {
        OutputLookDefinition source = ResolveCopySource(copyFromLookId);
        OutputLookDefinition created = null!;

        _sharedConfig.UpdateOutput(output =>
        {
            StoreLooks(output);
            string uniqueName = MakeUniqueLookName(NormalizeLookName(name) ?? "New look", output.Looks, excludeLookId: null);
            created = source.Clone();
            created.Id = "look-" + Guid.NewGuid().ToString("N");
            created.Name = uniqueName;
            output.Looks.Add(created.Clone());
        });

        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Created output look {LookId} named {LookName}.", created.Id, created.Name);
        Changed?.Invoke(this, EventArgs.Empty);
        return created.Clone();
    }

    /// <inheritdoc />
    public async Task RenameLookAsync(string lookId, string name, CancellationToken cancellationToken = default)
    {
        RequireLook(lookId);
        string? trimmed = NormalizeLookName(name);
        if (trimmed == null)
            return;

        _sharedConfig.UpdateOutput(output =>
        {
            StoreLooks(output);
            string uniqueName = MakeUniqueLookName(trimmed, output.Looks, lookId);
            FindPortableLook(output, lookId).Name = uniqueName;
        });

        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Renamed output look {LookId}.", lookId);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public async Task DeleteLookAsync(string lookId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<OutputLookDefinition> looks = Looks;
        RequireLook(lookId);
        if (SameId(ActiveLookId, lookId))
            throw new InvalidOperationException("The active output look cannot be deleted.");
        if (looks.Count <= 1)
            throw new InvalidOperationException("The only output look cannot be deleted.");

        bool hadLegacyLooks = _machineState.OutputBinding.Looks is { Count: > 0 };

        _sharedConfig.UpdateOutput(output =>
        {
            StoreLooks(output);
            output.Looks.RemoveAll(look => SameId(look.Id, lookId));
        });

        // Portable Looks are authoritative now; clearing the legacy list stops BuildLooks from resurrecting it.
        if (hadLegacyLooks)
            _machineState.UpdateOutputBinding(binding => binding.Looks?.Clear());

        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        if (hadLegacyLooks)
            await _machineState.SaveAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogDebug("Deleted output look {LookId}.", lookId);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public async Task SetLookRoutesAsync(string lookId, IEnumerable<OutputLookFeedRouting> routes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(routes);
        RequireLook(lookId);
        List<OutputLookFeedRouting> normalizedRoutes = NormalizeRoutes(routes, Feeds).ToList();

        _sharedConfig.UpdateOutput(output =>
        {
            StoreLooks(output);
            FindPortableLook(output, lookId).Routes = normalizedRoutes.Select(static route => route.Clone()).ToList();
            EnsureMaskDefinitions(output, normalizedRoutes);
        });

        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Updated {RouteCount} output routes for look {LookId}.", normalizedRoutes.Count, lookId);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private OutputLookDefinition ResolveCopySource(string? copyFromLookId)
    {
        if (string.IsNullOrWhiteSpace(copyFromLookId))
            return OutputRoutingDefaults.CreateDefaultLook(Feeds);

        return Looks.FirstOrDefault(look => SameId(look.Id, copyFromLookId.Trim()))
            ?? throw new InvalidOperationException($"Output look '{copyFromLookId}' does not exist.");
    }

    private void RequireLook(string lookId)
    {
        if (!Looks.Any(candidate => SameId(candidate.Id, lookId)))
            throw new InvalidOperationException($"Output look '{lookId}' does not exist.");
    }

    // Writes need the stored list to hold every Look the reader showed, including the seed Look.
    private void StoreLooks(OutputConfig output)
    {
        output.Looks ??= new List<OutputLookDefinition>();
        if (output.Looks.Count == 0)
            output.Looks.AddRange(_machineState.OutputBinding.Looks.Select(static look => look.Clone()));

        if (NeedsSeedLook(output.Looks, _machineState.OutputBinding.ActiveLookId))
            output.Looks.Insert(0, OutputRoutingDefaults.CreateDefaultLook(Feeds));
    }

    private OutputLookDefinition BeginActiveLookEdit(OutputConfig output)
    {
        StoreLooks(output);
        string activeId = NormalizeActiveLookId(_machineState.OutputBinding.ActiveLookId, output.Looks);
        return NormalizeLook(FindPortableLook(output, activeId), Feeds);
    }

    // The seed fills an empty store, and an upgraded store whose active id still names the never-stored default.
    private static bool NeedsSeedLook(IReadOnlyList<OutputLookDefinition> stored, string? activeLookId) =>
        stored.Count == 0
        || (SameId(activeLookId?.Trim(), OutputLookIds.Default) && !stored.Any(look => SameId(look.Id, OutputLookIds.Default)));

    private static bool SameId(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static OutputLookDefinition FindPortableLook(OutputConfig output, string lookId) =>
        output.Looks.First(look => SameId(look.Id, lookId));

    private static string? NormalizeLookName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private static string MakeUniqueLookName(string baseName, IEnumerable<OutputLookDefinition> looks, string? excludeLookId)
    {
        HashSet<string> taken = looks
            .Where(look => excludeLookId == null || !SameId(look.Id, excludeLookId))
            .Select(static look => look.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        string candidate = baseName;
        for (int suffix = 2; taken.Contains(candidate); suffix++)
            candidate = $"{baseName} {suffix}";
        return candidate;
    }

    private IReadOnlyList<OutputLookDefinition> BuildLooks() => BuildLooks(_sharedConfig.Output, _machineState.OutputBinding);

    private IReadOnlyList<OutputLookDefinition> BuildLooks(OutputConfig output, OutputBinding binding)
    {
        IReadOnlyList<OutputFeedDefinition> feeds = Feeds;
        IReadOnlyList<OutputLookDefinition> stored = output.Looks is { Count: > 0 }
            ? output.Looks
            : binding.Looks ?? [];

        List<OutputLookDefinition> looks = stored.Select(look => NormalizeLook(look, feeds)).ToList();
        if (NeedsSeedLook(stored, binding.ActiveLookId))
            looks.Insert(0, OutputRoutingDefaults.CreateDefaultLook(feeds));

        return looks;
    }

    private static void UpsertLook(OutputConfig output, OutputLookDefinition look)
    {
        output.Looks ??= new List<OutputLookDefinition>();
        var existingIndex = output.Looks.FindIndex(candidate => SameId(candidate.Id, look.Id));

        if (existingIndex >= 0)
            output.Looks[existingIndex] = look.Clone();
        else
            output.Looks.Add(look.Clone());
    }

    private static string NormalizeActiveLookId(string? lookId, IReadOnlyList<OutputLookDefinition> looks)
    {
        // Looks is never empty, so an unknown or blank id falls back to the first Look.
        string requested = lookId?.Trim() ?? string.Empty;
        return (looks.FirstOrDefault(look => SameId(look.Id, requested)) ?? looks[0]).Id;
    }

    private static OutputLookDefinition NormalizeLook(
        OutputLookDefinition look,
        IReadOnlyList<OutputFeedDefinition> feeds)
    {
        ArgumentNullException.ThrowIfNull(look);
        ArgumentNullException.ThrowIfNull(feeds);

        OutputLookDefinition clone = look.Clone();
        clone.Routes = NormalizeRoutes(clone.Routes, feeds).ToList();

        clone.ClearGroups = clone.ClearGroups
            .Select(static group => NormalizeClearGroup(group, operatorSave: false))
            .ToList();

        return clone;
    }

    private static IEnumerable<OutputLookFeedRouting> NormalizeRoutes(
        IEnumerable<OutputLookFeedRouting> routes,
        IReadOnlyList<OutputFeedDefinition> feeds)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(feeds);

        OutputLookFeedRouting[] routeArray = routes.Select(static route => route.Clone()).ToArray();
        foreach (OutputFeedDefinition feed in feeds)
        {
            OutputLookFeedRouting route = routeArray.FirstOrDefault(candidate =>
                    string.Equals(candidate.FeedId, feed.Id, StringComparison.OrdinalIgnoreCase))
                ?? new OutputLookFeedRouting
                {
                    FeedId = feed.Id,
                    Slide = true,
                    Media = true,
                };

            route.FeedId = feed.Id;
            NormalizeLayerRouteValues(route);
            OutputRoutingDefaults.EnsureLayerRoutes(route);
            yield return route;
        }
    }

    private static void NormalizeLayerRouteValues(OutputLookFeedRouting route)
    {
        // Audio is not routable (I101, C740): an old file may hold an audio route, which is dropped so it is not written back.
        route.Layers.RemoveAll(static layer =>
            LayerId.TryNormalize(layer.Layer, out LayerId id) && id.Value == BuiltInLayerIds.Audio);

        foreach (OutputLayerRouteDefinition layer in route.Layers)
        {
            // One key per route (C740): a known id is stored in its canonical spelling; an unknown one is kept as it is.
            if (LayerId.TryNormalize(layer.Layer, out LayerId canonical))
                layer.Layer = canonical.Value;

            layer.ThemeVariantId = string.IsNullOrWhiteSpace(layer.ThemeVariantId) ? null : layer.ThemeVariantId.Trim();
            layer.MaskId = string.IsNullOrWhiteSpace(layer.MaskId) ? null : layer.MaskId.Trim();
        }
    }

    private static void EnsureMaskDefinitions(OutputConfig output, IEnumerable<OutputLookFeedRouting> routes)
    {
        output.Masks ??= new List<OutputMaskDefinition>();
        HashSet<string> knownIds = output.Masks
            .Select(static mask => mask.Id)
            .Where(static id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (string maskId in routes
                     .Select(route => route.ResolveLayerRoute(OutputLayerKind.Mask)?.MaskId)
                     .Where(static maskId => !string.IsNullOrWhiteSpace(maskId))
                     .Select(static maskId => maskId!.Trim())
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (knownIds.Contains(maskId))
                continue;

            output.Masks.Add(new OutputMaskDefinition
            {
                Id = maskId,
                Name = maskId,
            });
            knownIds.Add(maskId);
        }
    }

    /// <summary>
    /// Normalizes one clear group.
    /// Ensures (C736): on read (<paramref name="operatorSave"/> false) the group and every layer id it names are kept, an
    /// unknown id too, because <c>ClearGroupResolver</c> ignores ids the stack does not hold. On an operator save, an id that
    /// is not a layer id and the <c>mask</c> id are dropped and reported in <paramref name="dropped"/>. Scopes are not expanded
    /// into <c>Layers</c>.
    /// </summary>
    private static OutputLookClearGroupDefinition NormalizeClearGroup(
        OutputLookClearGroupDefinition clearGroup,
        bool operatorSave,
        List<string>? dropped = null)
    {
        ArgumentNullException.ThrowIfNull(clearGroup);

        OutputLookClearGroupDefinition clone = clearGroup.Clone();
        clone.Id = string.IsNullOrWhiteSpace(clone.Id)
            ? $"clear-{Guid.NewGuid():N}"
            : clone.Id.Trim();
        clone.Name = string.IsNullOrWhiteSpace(clone.Name)
            ? "Clear Group"
            : clone.Name.Trim();
        clone.Icon = string.IsNullOrWhiteSpace(clone.Icon)
            ? ""
            : clone.Icon.Trim();
        clone.TintColor = string.IsNullOrWhiteSpace(clone.TintColor)
            ? null
            : clone.TintColor.Trim();
        clone.Scopes = clone.Scopes.Distinct().ToList();
        clone.Layers = NormalizeClearLayers(clone.Layers ?? [], operatorSave, dropped);
        return clone;
    }

    private static List<string> NormalizeClearLayers(IEnumerable<string> layers, bool operatorSave, List<string>? dropped)
    {
        List<string> kept = [];
        foreach (string text in layers.Where(static text => !string.IsNullOrWhiteSpace(text)))
        {
            bool isLayerId = LayerId.TryNormalize(text, out LayerId id);
            string value = isLayerId ? id.Value : text.Trim();
            if (operatorSave && (!isLayerId || value == BuiltInLayerIds.Mask))
                dropped?.Add(value);
            else if (!kept.Contains(value, StringComparer.Ordinal))
                kept.Add(value);
        }

        return kept;
    }

    private static IReadOnlySet<OutputLayerKind> ResolveClearLayers(OutputLookClearGroupDefinition clearGroup) =>
        OutputRoutingDefaults.ResolveClearGroupLayers(clearGroup);

    // A group is kept on an operator save when a scope or a built-in layer resolves, or when it names a custom layer.
    private static bool HasClearTarget(OutputLookClearGroupDefinition group) =>
        ResolveClearLayers(group).Count > 0 || group.Layers.Any(LayerId.IsValidCustom);
}
