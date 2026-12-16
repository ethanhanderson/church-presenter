using ChurchPresenter.Backend.Output;

namespace ChurchPresenter.Services.Output.Screens;

/// <summary>
/// Owns the operator-configured audience and stage screens: portable definitions in <c>Configurations/Output.json</c>
/// (<c>LogicalScreenDefinition</c>) and machine-local slot assignments in <c>OutputBinding.ScreenDisplays</c> (I147).
/// Ensures (all members): screen ids never derive from a display (I20); no member changes a live slot, the Look, or selection (I18);
/// a display key fills at most one slot of one screen (I147); a missing display keeps its slot (I148).
/// </summary>
public interface IScreenConfigurationService
{
    /// <summary>Raised after any screen or assignment change. May be raised on any thread.</summary>
    event EventHandler? Changed;

    /// <summary>Current screens, audience first, in configured order.</summary>
    IReadOnlyList<ConfiguredScreen> Screens { get; }

    /// <summary>Loads stored screens.</summary>
    /// <remarks>
    /// Ensures: when none are stored, seeds exactly Main (id <c>audience</c>, Audience, Single) on the legacy
    /// <c>AudienceMonitorIds</c> monitor and Stage (id <c>stage</c>, Stage, Single) on <c>StageMonitorIds</c>; idempotent.
    /// </remarks>
    Task LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates a Single screen with a new stable id.</summary>
    /// <remarks>Ensures: the id is a fresh <c>screen-</c> id, unique, unrelated to any display; a null or blank name becomes "Audience N" or "Stage N", where N counts only the screens of that kind.</remarks>
    Task<ConfiguredScreen> CreateScreenAsync(OutputScreenKind kind, string? name, CancellationToken cancellationToken = default);

    /// <summary>Renames a screen.</summary>
    /// <remarks>Requires: the id exists and the name is not blank. Ensures: the id is unchanged.</remarks>
    Task RenameScreenAsync(string screenId, string name, CancellationToken cancellationToken = default);

    /// <summary>Deletes a screen and its assignments.</summary>
    /// <remarks>Requires: the screen is not the last Audience screen. Ensures: Looks normalize to the new feed list; live slots are unchanged (I18).</remarks>
    Task DeleteScreenAsync(string screenId, CancellationToken cancellationToken = default);

    /// <summary>Sets the arrangement of a screen.</summary>
    /// <remarks>
    /// Requires: <see cref="ScreenArrangement.Validate"/> returns null for the screen kind.
    /// Ensures: assignments outside the new slot range are dropped; others are kept.
    /// </remarks>
    Task SetArrangementAsync(string screenId, ScreenArrangement arrangement, CancellationToken cancellationToken = default);

    /// <summary>Assigns a display to a slot, or clears the slot.</summary>
    /// <remarks>
    /// Ensures: a null key clears the slot; a key already in another slot moves (it never fills two slots);
    /// when the change would raise the distinct assigned displays above <see cref="OutputCapacity.MaxUniqueOutputs"/>,
    /// returns <see cref="OutputCommandError.OutputCapacityExceeded"/> and changes nothing (I21).
    /// </remarks>
    Task<OutputCommandResult> AssignDisplayAsync(string screenId, int slot, string? displayKey, CancellationToken cancellationToken = default);
}
