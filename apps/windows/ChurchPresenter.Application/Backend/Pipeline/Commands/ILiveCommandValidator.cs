using ChurchPresenter.Backend.Commands;

namespace ChurchPresenter.Backend.Pipeline.Commands;

/// <summary>
/// Validate-only / preview path for live commands (skeleton stub, SEC-RT-002, AC-RT-012, GUD-AUT-002).
/// Target: folds into <see cref="ICueDispatcher"/> as <c>ValidateAsync</c> (see CAVEATS C108). Not registered in DI.
/// </summary>
public interface ILiveCommandValidator
{
    /// <summary>Validates and expands a command without applying it.</summary>
    /// <remarks>
    /// Requires: <paramref name="command"/> is not null.
    /// Ensures: returns the dry-run batch and diagnostics; the runtime snapshot is reference-equal before and after;
    /// nothing is written to host adapters; the command log records the call as validate-only.
    /// </remarks>
    Task<ActionResult> ValidateAsync(LiveCommand command, CancellationToken cancellationToken = default);
}
