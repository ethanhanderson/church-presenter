using ChurchPresenter.Backend.Output;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.Services.Output.Screens;

/// <summary>
/// Implements <see cref="IScreenConfigurationService"/> over <see cref="ISharedConfigService"/> (portable screens),
/// <see cref="IMachineStateService"/> (slot assignments), and <see cref="ILocalDisplayCatalogService"/> (connected displays).
/// Mirror screens keep their assignments dense: a cleared or moved slot shifts the later ones down.
/// </summary>
public sealed class ScreenConfigurationService(
    ISharedConfigService sharedConfig,
    IMachineStateService machineState,
    ILocalDisplayCatalogService displays) : IScreenConfigurationService
{
    private const int DefaultCellWidth = 1920;
    private const int DefaultCellHeight = 1080;

    private readonly ISharedConfigService _sharedConfig = sharedConfig ?? throw new ArgumentNullException(nameof(sharedConfig));
    private readonly IMachineStateService _machineState = machineState ?? throw new ArgumentNullException(nameof(machineState));
    private readonly ILocalDisplayCatalogService _displays = displays ?? throw new ArgumentNullException(nameof(displays));
    private readonly Lock _gate = new();
    private bool _pendingSave;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public IReadOnlyList<ConfiguredScreen> Screens
    {
        get
        {
            lock (_gate)
            {
                SeedIfEmpty();
                return BuildScreens();
            }
        }
    }

    /// <inheritdoc />
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        bool save;
        lock (_gate)
        {
            SeedIfEmpty();
            save = _pendingSave;
            _pendingSave = false;
        }

        if (!save)
            return;

        await SaveBothAsync(cancellationToken).ConfigureAwait(false);
        RaiseChanged();
    }

    /// <inheritdoc />
    public async Task<ConfiguredScreen> CreateScreenAsync(OutputScreenKind kind, string? name, CancellationToken cancellationToken = default)
    {
        string id;
        lock (_gate)
        {
            SeedIfEmpty();
            List<LogicalScreenDefinition> definitions = Definitions();
            id = NewScreenId(definitions);
            definitions.Add(new LogicalScreenDefinition
            {
                Id = id,
                Name = string.IsNullOrWhiteSpace(name) ? NextDefaultName(definitions, kind) : name.Trim(),
                Kind = LogicalScreenMapper.WriteKind(kind),
                Width = DefaultCellWidth,
                Height = DefaultCellHeight,
            });
        }

        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        RaiseChanged();
        return Screens.Single(screen => screen.Id == id);
    }

    /// <inheritdoc />
    public async Task RenameScreenAsync(string screenId, string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (_gate)
        {
            SeedIfEmpty();
            Find(screenId).Name = name.Trim();
        }

        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        RaiseChanged();
    }

    /// <inheritdoc />
    public async Task DeleteScreenAsync(string screenId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            SeedIfEmpty();
            LogicalScreenDefinition target = Find(screenId);
            RequireNotLastAudience(target);
            Definitions().Remove(target);
            _sharedConfig.UpdateOutput(output => PruneLookRoutes(output, target.Id));
            List<ScreenDisplayBinding> remaining = [.. Bindings().Where(item => !SameId(item.ScreenId, target.Id))];
            _machineState.UpdateOutputBinding(binding => binding.ScreenDisplays = remaining);
        }

        await SaveBothAsync(cancellationToken).ConfigureAwait(false);
        RaiseChanged();
    }

    /// <inheritdoc />
    public async Task SetArrangementAsync(string screenId, ScreenArrangement arrangement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        lock (_gate)
        {
            SeedIfEmpty();
            LogicalScreenDefinition target = Find(screenId);
            LogicalScreenMapper.TryReadKind(target, out OutputScreenKind kind);
            string? error = arrangement.Validate(kind, Math.Max(1, target.Width));
            if (error is not null)
                throw new ArgumentException(error, nameof(arrangement));

            LogicalScreenMapper.WriteArrangement(target, arrangement);
            int slotCount = arrangement.SlotCount;
            List<ScreenDisplayBinding> kept = [.. Bindings().Where(item => !SameId(item.ScreenId, target.Id) || item.Slot < slotCount)];
            _machineState.UpdateOutputBinding(binding => binding.ScreenDisplays = kept);
        }

        await SaveBothAsync(cancellationToken).ConfigureAwait(false);
        RaiseChanged();
    }

    /// <inheritdoc />
    public async Task<OutputCommandResult> AssignDisplayAsync(string screenId, int slot, string? displayKey, CancellationToken cancellationToken = default)
    {
        bool adoptedCellSize;
        lock (_gate)
        {
            SeedIfEmpty();
            LogicalScreenDefinition target = Find(screenId);
            LogicalScreenMapper.TryReadKind(target, out OutputScreenKind kind);
            int slotCount = LogicalScreenMapper.ReadArrangement(target, kind).SlotCount;
            ArgumentOutOfRangeException.ThrowIfNegative(slot);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, slotCount);

            List<ScreenDisplayBinding> next = Reassign(target.Id, slot, string.IsNullOrWhiteSpace(displayKey) ? null : displayKey.Trim());
            if (next.Select(item => item.DisplayKey).Distinct(StringComparer.OrdinalIgnoreCase).Count() > OutputCapacity.MaxUniqueOutputs)
                return new OutputCommandResult(OutputCommandError.OutputCapacityExceeded, "At most 8 different displays can be assigned.");

            _machineState.UpdateOutputBinding(binding => binding.ScreenDisplays = next);
            adoptedCellSize = slot == 0 && AdoptCellSize(target, displayKey);
        }

        await _machineState.SaveAsync(cancellationToken).ConfigureAwait(false);
        if (adoptedCellSize)
            await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        RaiseChanged();
        return new OutputCommandResult(OutputCommandError.None);
    }

    /// <summary>Sets the cell size of a screen to the size of the display in its first slot, so the canvas is not 1920x1080 on a 4K display.</summary>
    private bool AdoptCellSize(LogicalScreenDefinition target, string? displayKey)
    {
        MonitorInfoDto? monitor = displayKey is null ? null : ConnectedDisplays().FirstOrDefault(item => SameId(item.StableKey, displayKey.Trim()));
        if (monitor is null || (target.Width == monitor.Width && target.Height == monitor.Height))
            return false;

        target.Width = Math.Max(1, monitor.Width);
        target.Height = Math.Max(1, monitor.Height);
        return true;
    }

    private List<ScreenDisplayBinding> Reassign(string screenId, int slot, string? displayKey)
    {
        ScreenDisplayBinding? replaced = Bindings().FirstOrDefault(item => SameId(item.ScreenId, screenId) && item.Slot == slot);
        ScreenDisplayBinding? previous = displayKey is null ? null : Bindings().FirstOrDefault(item => SameId(item.DisplayKey, displayKey));
        List<ScreenDisplayBinding> next = Bindings()
            .Where(item => item != replaced && (displayKey is null || !SameId(item.DisplayKey, displayKey)))
            .Select(Copy)
            .ToList();

        if (displayKey is not null)
        {
            next.Add(new ScreenDisplayBinding
            {
                ScreenId = screenId,
                Slot = slot,
                DisplayKey = displayKey,
                LastKnownName = ConnectedName(displayKey) ?? previous?.LastKnownName,
            });
        }

        CompactMirrors(next);
        return next;
    }

    private void CompactMirrors(List<ScreenDisplayBinding> bindings)
    {
        foreach (LogicalScreenDefinition definition in Definitions())
        {
            if (!LogicalScreenMapper.TryReadKind(definition, out OutputScreenKind kind)
                || LogicalScreenMapper.ReadArrangement(definition, kind).Type != ScreenArrangementType.Mirror)
            {
                continue;
            }

            List<ScreenDisplayBinding> own = bindings.Where(item => SameId(item.ScreenId, definition.Id)).OrderBy(item => item.Slot).ToList();
            for (int index = 0; index < own.Count; index++)
                own[index].Slot = index;
        }
    }

    private void SeedIfEmpty()
    {
        List<LogicalScreenDefinition> definitions = Definitions();
        if (definitions.Count > 0)
            return;

        IReadOnlyList<MonitorInfoDto> connected = ConnectedDisplays();
        OutputBinding binding = _machineState.OutputBinding;
        string? audienceKey = SeedKey(binding.AudienceMonitorIds, connected, taken: null);
        string? stageKey = SeedKey(binding.StageMonitorIds, connected, audienceKey);

        definitions.Add(SeedDefinition(OutputScreenIds.Main, "Main", OutputScreenKind.Audience, audienceKey, connected));
        definitions.Add(SeedDefinition(OutputScreenIds.Stage, "Stage", OutputScreenKind.Stage, stageKey, connected));

        List<ScreenDisplayBinding> bindings = Bindings();
        AddSeedBinding(bindings, OutputScreenIds.Main, audienceKey, connected);
        AddSeedBinding(bindings, OutputScreenIds.Stage, stageKey, connected);
        _pendingSave = true;
    }

    private static string? SeedKey(IEnumerable<string>? legacyIds, IReadOnlyList<MonitorInfoDto> connected, string? taken)
    {
        int? index = (legacyIds ?? [])
            .Select(id => int.TryParse(id, out int value) ? value : -1)
            .Where(value => value >= 0)
            .Order()
            .Select(value => (int?)value)
            .FirstOrDefault();
        if (index is null)
            return null;

        string key = connected.FirstOrDefault(monitor => monitor.Index == index)?.StableKey ?? $"index:{index}";
        return SameId(key, taken) ? null : key;
    }

    private static LogicalScreenDefinition SeedDefinition(string id, string name, OutputScreenKind kind, string? key, IReadOnlyList<MonitorInfoDto> connected)
    {
        MonitorInfoDto? monitor = key is null ? null : connected.FirstOrDefault(item => SameId(item.StableKey, key));
        return new LogicalScreenDefinition
        {
            Id = id,
            Name = name,
            Kind = LogicalScreenMapper.WriteKind(kind),
            Width = monitor is null ? DefaultCellWidth : Math.Max(1, monitor.Width),
            Height = monitor is null ? DefaultCellHeight : Math.Max(1, monitor.Height),
        };
    }

    private static void AddSeedBinding(List<ScreenDisplayBinding> bindings, string screenId, string? key, IReadOnlyList<MonitorInfoDto> connected)
    {
        if (key is null || bindings.Any(item => SameId(item.ScreenId, screenId) || SameId(item.DisplayKey, key)))
            return;

        MonitorInfoDto? monitor = connected.FirstOrDefault(item => SameId(item.StableKey, key));
        bindings.Add(new ScreenDisplayBinding
        {
            ScreenId = screenId,
            Slot = 0,
            DisplayKey = key,
            LastKnownName = monitor?.Name,
        });
    }

    private List<ConfiguredScreen> BuildScreens()
    {
        IReadOnlyList<MonitorInfoDto> connected = ConnectedDisplays();
        List<ScreenDisplayBinding> bindings = Bindings();
        List<ConfiguredScreen> screens = [];
        foreach (LogicalScreenDefinition definition in Definitions())
        {
            if (LogicalScreenMapper.TryReadKind(definition, out OutputScreenKind kind))
                screens.Add(BuildScreen(definition, kind, bindings, connected));
        }

        return [.. screens.Where(screen => screen.Kind == OutputScreenKind.Audience), .. screens.Where(screen => screen.Kind == OutputScreenKind.Stage)];
    }

    private static ConfiguredScreen BuildScreen(
        LogicalScreenDefinition definition,
        OutputScreenKind kind,
        List<ScreenDisplayBinding> bindings,
        IReadOnlyList<MonitorInfoDto> connected)
    {
        ScreenArrangement arrangement = LogicalScreenMapper.ReadArrangement(definition, kind);
        List<ScreenDisplayBinding> own = bindings.Where(item => SameId(item.ScreenId, definition.Id)).ToList();
        int slotCount = arrangement.Type == ScreenArrangementType.Mirror
            ? Math.Min(ScreenArrangement.MaxMirrorSlots, (own.Count == 0 ? 0 : own.Max(item => item.Slot) + 1) + 1)
            : arrangement.SlotCount;

        ScreenSlotAssignment[] slots = Enumerable.Range(0, slotCount)
            .Select(slot => BuildSlot(slot, own.FirstOrDefault(item => item.Slot == slot), connected))
            .ToArray();
        return new ConfiguredScreen(definition.Id, definition.Name, kind, arrangement, Math.Max(1, definition.Width), Math.Max(1, definition.Height), slots);
    }

    private static ScreenSlotAssignment BuildSlot(int slot, ScreenDisplayBinding? binding, IReadOnlyList<MonitorInfoDto> connected)
    {
        if (binding is null)
            return new ScreenSlotAssignment(slot, null, string.Empty, false);

        MonitorInfoDto? monitor = connected.FirstOrDefault(item => SameId(item.StableKey, binding.DisplayKey));
        return new ScreenSlotAssignment(slot, binding.DisplayKey, monitor?.Name ?? binding.LastKnownName ?? string.Empty, monitor is not null);
    }

    private static void PruneLookRoutes(OutputConfig output, string feedId)
    {
        foreach (OutputLookDefinition look in output.Looks ?? [])
            look.Routes?.RemoveAll(route => SameId(route.FeedId, feedId));
    }

    private void RequireNotLastAudience(LogicalScreenDefinition target)
    {
        if (!LogicalScreenMapper.TryReadKind(target, out OutputScreenKind kind) || kind != OutputScreenKind.Audience)
            return;

        int audienceCount = Definitions().Count(item =>
            LogicalScreenMapper.TryReadKind(item, out OutputScreenKind itemKind) && itemKind == OutputScreenKind.Audience);
        if (audienceCount <= 1)
            throw new InvalidOperationException("The last audience screen cannot be deleted.");
    }

    private LogicalScreenDefinition Find(string screenId) =>
        Definitions().FirstOrDefault(item => SameId(item.Id, screenId))
        ?? throw new InvalidOperationException($"Screen '{screenId}' does not exist.");

    private string? ConnectedName(string displayKey) =>
        ConnectedDisplays().FirstOrDefault(item => SameId(item.StableKey, displayKey))?.Name;

    private IReadOnlyList<MonitorInfoDto> ConnectedDisplays()
    {
        try
        {
            return _displays.GetDisplays();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return [];
        }
    }

    private async Task SaveBothAsync(CancellationToken cancellationToken)
    {
        await _sharedConfig.SaveAsync(cancellationToken).ConfigureAwait(false);
        await _machineState.SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    private List<LogicalScreenDefinition> Definitions() => _sharedConfig.Output.LogicalScreens ??= [];

    private List<ScreenDisplayBinding> Bindings() => _machineState.OutputBinding.ScreenDisplays ??= [];

    private static ScreenDisplayBinding Copy(ScreenDisplayBinding item) => new()
    {
        ScreenId = item.ScreenId,
        Slot = item.Slot,
        DisplayKey = item.DisplayKey,
        LastKnownName = item.LastKnownName,
    };

    private static string NewScreenId(List<LogicalScreenDefinition> definitions)
    {
        string id;
        do
        {
            id = "screen-" + Guid.NewGuid().ToString("N")[..8];
        }
        while (definitions.Any(item => SameId(item.Id, id)));

        return id;
    }

    private static string NextDefaultName(List<LogicalScreenDefinition> definitions, OutputScreenKind kind)
    {
        string label = kind == OutputScreenKind.Stage ? "Stage" : "Audience";
        string wireKind = LogicalScreenMapper.WriteKind(kind);
        int number = definitions.Count(item => SameId(item.Kind, wireKind)) + 1;
        while (definitions.Any(item => SameId(item.Name, $"{label} {number}")))
            number++;

        return $"{label} {number}";
    }

    private static bool SameId(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
