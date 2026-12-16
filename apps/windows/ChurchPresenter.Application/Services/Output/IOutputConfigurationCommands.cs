using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Services.Output;

/// <summary>
/// Screen Configuration commands: create, rename, delete screens; map and enable endpoints (skeleton stub, REQ-OUT-005, REQ-OUT-095).
/// Not registered in DI.
/// Relation to <c>IScreenConfigurationService</c>: operator screens (create, rename, delete, arrangement, display slots) belong to that service.
/// This interface keeps endpoint enable, alpha, and NDI or SDI mapping; its screen members are superseded for local displays.
/// Ensures (all members): portable screen records and machine-local endpoint bindings are stored separately;
/// no member changes a live slot, the Look, or selection (I18); screen ids never come from a monitor (I20).
/// </summary>
public interface IOutputConfigurationCommands
{
    /// <summary>Creates or updates a logical screen.</summary>
    /// <remarks>
    /// Requires: <c>screen.Id</c> is not empty.
    /// Ensures: Grouped and EdgeBlend records save and survive reload; until rendered they return
    /// <see cref="OutputCommandError.ScreenTypeNotImplemented"/> as a diagnostic, and the screen still has one Look column.
    /// </remarks>
    Task<OutputCommandResult> SaveScreenAsync(OutputScreen screen, CancellationToken cancellationToken = default);

    /// <summary>Deletes a logical screen and its endpoint mappings.</summary>
    /// <remarks>Ensures: Look cells for the screen are removed; live slots are unchanged.</remarks>
    Task<OutputCommandResult> DeleteScreenAsync(string screenId, CancellationToken cancellationToken = default);

    /// <summary>Maps an endpoint to a screen.</summary>
    /// <remarks>Ensures: a screen may map zero, one, or many endpoints; an unmapped screen stays in the topology.</remarks>
    Task<OutputCommandResult> MapEndpointAsync(string screenId, string endpointId, CancellationToken cancellationToken = default);

    /// <summary>Enables an endpoint.</summary>
    /// <remarks>
    /// Ensures: returns <see cref="OutputCommandError.OutputCapacityExceeded"/> and changes nothing when the count would
    /// exceed <see cref="OutputCapacity.MaxUniqueOutputs"/> (I21).
    /// </remarks>
    Task<OutputCommandResult> EnableEndpointAsync(string endpointId, CancellationToken cancellationToken = default);

    /// <summary>Disables an endpoint.</summary>
    /// <remarks>Ensures: the system-display toggle disables local-display endpoints only; NDI and SDI stay enabled.</remarks>
    Task<OutputCommandResult> DisableEndpointAsync(string endpointId, CancellationToken cancellationToken = default);

    /// <summary>Sets the output alpha mode of an endpoint.</summary>
    /// <remarks>
    /// Ensures: returns <see cref="OutputCommandError.AlphaNotSupported"/> and changes nothing when the endpoint lacks
    /// <see cref="EndpointCapability.Transparency"/> or <see cref="EndpointCapability.KeyFill"/>.
    /// </remarks>
    Task<OutputCommandResult> SetEndpointAlphaAsync(string endpointId, RenderAlphaMode alphaMode, CancellationToken cancellationToken = default);
}
