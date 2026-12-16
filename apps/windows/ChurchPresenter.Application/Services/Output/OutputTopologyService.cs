using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Output.Displays;
using ChurchPresenter.Services.Output.Screens;

namespace ChurchPresenter.Services.Output;

/// <summary>
/// Provides the current machine's connected local displays as candidate output endpoints.
/// </summary>
public interface ILocalDisplayCatalogService
{
    /// <summary>Returns connected local displays in stable monitor order.</summary>
    IReadOnlyList<MonitorInfoDto> GetDisplays();
}

/// <summary>
/// Resolves the machine-local output topology that bridges settings, displays, and backend contracts.
/// </summary>
public interface IOutputTopologyService
{
    /// <summary>Raised after a display hot-plug or a screen configuration change. May be raised on any thread.</summary>
    /// <remarks>
    /// Ensures: raised once per debounced change from <c>IDisplayTopologyWatcher</c> or <c>IScreenConfigurationService.Changed</c>;
    /// a subscriber re-reads <see cref="GetSnapshot"/>; the change never alters a screen id or a live slot (I18, I20, I148).
    /// </remarks>
    event EventHandler? Changed;

    /// <summary>One feed per configured audience screen, in configured order.</summary>
    /// <remarks>
    /// Ensures: feed ids equal the ids from <c>IScreenConfigurationService.Screens</c>; Stage screens are not listed;
    /// the Looks columns equal this list (I18). Stream and Lobby are not built-in feeds.
    /// </remarks>
    IReadOnlyList<OutputFeedDefinition> AudienceScreens { get; }

    /// <summary>Builds the latest topology snapshot from connected displays and saved settings.</summary>
    /// <remarks>
    /// Ensures: screens come from <c>IScreenConfigurationService</c> with <c>ScreenType</c>, <c>Grid</c>, and <c>EdgeBlend</c> set from the
    /// arrangement and <c>RenderSize</c> equal to the arrangement canvas size (I150); each assigned display is the endpoint
    /// <c>local-display:{DisplayKey}</c>, and the mapping lists endpoints ordered by slot;
    /// the screen id set does not depend on which displays are connected (I20); an assigned but
    /// disconnected display stays as a <c>Missing</c> endpoint in its slot (I148); a topology read never changes a live slot (I18).
    /// </remarks>
    OutputTopologySnapshot GetSnapshot();
}

/// <summary>
/// Builds the output topology from the operator-configured screens (<see cref="IScreenConfigurationService"/>) and the connected displays.
/// </summary>
public sealed class OutputTopologyService : IOutputTopologyService
{
    private readonly IScreenConfigurationService _screens;
    private readonly ILocalDisplayCatalogService _displays;

    /// <summary>Creates the service and subscribes to screen and display changes.</summary>
    /// <param name="screens">Configured screens.</param>
    /// <param name="displays">Connected displays.</param>
    /// <param name="watcher">Display hot-plug source; null when the host has none.</param>
    public OutputTopologyService(
        IScreenConfigurationService screens,
        ILocalDisplayCatalogService displays,
        IDisplayTopologyWatcher? watcher = null)
    {
        _screens = screens ?? throw new ArgumentNullException(nameof(screens));
        _displays = displays ?? throw new ArgumentNullException(nameof(displays));
        _screens.Changed += (_, _) => RaiseChanged();
        if (watcher is not null)
            watcher.Changed += (_, _) => RaiseChanged();
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public IReadOnlyList<OutputFeedDefinition> AudienceScreens =>
        _screens.Screens
            .Where(static screen => screen.Kind == OutputScreenKind.Audience)
            .Select(static screen => new OutputFeedDefinition
            {
                Id = screen.Id,
                DisplayName = screen.Name,
                ScreenKind = "Audience",
                SupportsMirroring = true,
                SupportsGrouping = true,
                SupportsEdgeBlend = true,
            })
            .ToArray();

    /// <inheritdoc />
    public OutputTopologySnapshot GetSnapshot()
    {
        IReadOnlyList<MonitorInfoDto> connectedDisplays = _displays.GetDisplays();
        IReadOnlyList<ConfiguredScreen> configured = _screens.Screens;

        Dictionary<string, OutputEndpoint> endpoints = connectedDisplays.ToDictionary(
            display => GetLocalDisplayEndpointId(display.StableKey),
            CreateConnectedDisplayEndpoint,
            StringComparer.OrdinalIgnoreCase);
        foreach (ScreenSlotAssignment slot in configured.SelectMany(static screen => screen.Slots))
            AddMissingEndpoint(endpoints, slot);

        Dictionary<string, OutputScreen> screens = configured.ToDictionary(
            screen => screen.Id,
            screen => BuildScreen(screen),
            StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<ScreenMapping> mappings = configured.Select(CreateScreenMapping).ToArray();

        Dictionary<string, OutputScreenDiagnostics> diagnostics = screens.Values.ToDictionary(
            screen => screen.Id,
            screen => BuildDiagnostics(screen, mappings, endpoints),
            StringComparer.OrdinalIgnoreCase);

        return new OutputTopologySnapshot
        {
            ConnectedDisplays = connectedDisplays.ToDictionary(display => display.Index),
            Screens = screens,
            Endpoints = endpoints,
            ScreenMappings = mappings,
            ScreenDiagnostics = diagnostics,
        };
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private static OutputScreen BuildScreen(ConfiguredScreen screen)
    {
        ScreenArrangement arrangement = screen.Arrangement;
        return new OutputScreen
        {
            Id = screen.Id,
            Name = screen.Name,
            Kind = screen.Kind,
            RenderSize = arrangement.CanvasSize(screen.CellWidth, screen.CellHeight),
            AlphaMode = RenderAlphaMode.Opaque,
            ScreenType = arrangement.Type switch
            {
                ScreenArrangementType.Mirror => OutputScreenType.Mirror,
                ScreenArrangementType.Grouped => OutputScreenType.Grouped,
                ScreenArrangementType.EdgeBlend => OutputScreenType.EdgeBlend,
                _ => OutputScreenType.Single,
            },
            Grid = arrangement.Type == ScreenArrangementType.Grouped ? BuildGrid(screen) : null,
            EdgeBlend = arrangement.Type == ScreenArrangementType.EdgeBlend
                ? new EdgeBlendSpec(arrangement.OverlapPx, EdgeBlendMode.Linear, 1, 1, 0)
                {
                    Columns = arrangement.Columns,
                    CellWidth = screen.CellWidth,
                }
                : null,
        };
    }

    private static ScreenGridSpec BuildGrid(ConfiguredScreen screen)
    {
        int columns = Math.Max(1, screen.Arrangement.Columns);
        ScreenGridCell[] cells = screen.Slots
            .Where(static slot => slot.DisplayKey is not null)
            .Select(slot => new ScreenGridCell(GetLocalDisplayEndpointId(slot.DisplayKey!), slot.Slot / columns, slot.Slot % columns))
            .ToArray();
        return new ScreenGridSpec(Math.Max(1, screen.Arrangement.Rows), columns, 0, cells);
    }

    private static ScreenMapping CreateScreenMapping(ConfiguredScreen screen)
    {
        return new ScreenMapping
        {
            ScreenId = screen.Id,
            EndpointIds = screen.Slots
                .OrderBy(static slot => slot.Slot)
                .Where(static slot => slot.DisplayKey is not null)
                .Select(slot => GetLocalDisplayEndpointId(slot.DisplayKey!))
                .ToArray(),
        };
    }

    private static OutputEndpoint CreateConnectedDisplayEndpoint(MonitorInfoDto display)
    {
        EndpointCapability capabilities = EndpointCapability.LocalWindow | EndpointCapability.UserToggle;
        if (display.RefreshRate.HasValue)
            capabilities |= EndpointCapability.FixedRefresh;

        return new OutputEndpoint
        {
            Id = GetLocalDisplayEndpointId(display.StableKey),
            Name = display.Name,
            Kind = OutputEndpointKind.LocalDisplay,
            Capabilities = capabilities,
            Health = EndpointHealth.Connected,
            NativeId = display.Index.ToString(),
        };
    }

    private static void AddMissingEndpoint(IDictionary<string, OutputEndpoint> endpoints, ScreenSlotAssignment slot)
    {
        if (slot.DisplayKey is null)
            return;

        string endpointId = GetLocalDisplayEndpointId(slot.DisplayKey);
        if (endpoints.ContainsKey(endpointId))
            return;

        string name = string.IsNullOrWhiteSpace(slot.DisplayName) ? "Display" : slot.DisplayName;
        endpoints[endpointId] = new OutputEndpoint
        {
            Id = endpointId,
            Name = $"{name} (Missing)",
            Kind = OutputEndpointKind.LocalDisplay,
            Capabilities = EndpointCapability.LocalWindow | EndpointCapability.UserToggle,
            Health = EndpointHealth.Missing,
            NativeId = ParseIndexKey(slot.DisplayKey),
        };
    }

    private static string? ParseIndexKey(string displayKey) =>
        displayKey.StartsWith("index:", StringComparison.Ordinal) && int.TryParse(displayKey.AsSpan(6), out int index)
            ? index.ToString()
            : null;

    private static OutputScreenDiagnostics BuildDiagnostics(
        OutputScreen screen,
        IReadOnlyList<ScreenMapping> mappings,
        IReadOnlyDictionary<string, OutputEndpoint> endpoints)
    {
        ScreenMapping mapping = mappings.FirstOrDefault(candidate =>
                                  string.Equals(candidate.ScreenId, screen.Id, StringComparison.OrdinalIgnoreCase))
                              ?? new ScreenMapping { ScreenId = screen.Id };
        IReadOnlyList<OutputEndpoint> resolvedEndpoints = mapping.ResolveEndpoints(endpoints);

        if (resolvedEndpoints.Count == 0)
        {
            return new OutputScreenDiagnostics
            {
                ScreenId = screen.Id,
                ScreenName = screen.Name,
                Health = EndpointHealth.Hidden,
                Message = "No endpoints are mapped to this screen.",
            };
        }

        if (resolvedEndpoints.All(endpoint => endpoint.Health == EndpointHealth.Placeholder))
        {
            return new OutputScreenDiagnostics
            {
                ScreenId = screen.Id,
                ScreenName = screen.Name,
                Health = EndpointHealth.Placeholder,
                EndpointIds = resolvedEndpoints.Select(endpoint => endpoint.Id).ToArray(),
                Message = "This screen is currently backed by a placeholder endpoint.",
            };
        }

        if (resolvedEndpoints.Any(endpoint => endpoint.Health == EndpointHealth.Missing))
        {
            return new OutputScreenDiagnostics
            {
                ScreenId = screen.Id,
                ScreenName = screen.Name,
                Health = EndpointHealth.Missing,
                EndpointIds = resolvedEndpoints.Select(endpoint => endpoint.Id).ToArray(),
                Message = "One or more mapped local displays are missing. The screen will reconnect automatically when the endpoint returns.",
                CanReconnect = true,
            };
        }

        return new OutputScreenDiagnostics
        {
            ScreenId = screen.Id,
            ScreenName = screen.Name,
            Health = EndpointHealth.Connected,
            EndpointIds = resolvedEndpoints.Select(endpoint => endpoint.Id).ToArray(),
            Message = $"{resolvedEndpoints.Count} endpoint{(resolvedEndpoints.Count == 1 ? string.Empty : "s")} connected.",
        };
    }

    private static string GetLocalDisplayEndpointId(string displayKey) => $"local-display:{displayKey}";
}