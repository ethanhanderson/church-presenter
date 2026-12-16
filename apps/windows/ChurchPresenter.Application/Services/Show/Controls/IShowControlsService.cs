namespace ChurchPresenter.Services.Show.Controls;

/// <summary>
/// Application-layer service behind the live Show Controls panels.
/// Every live change goes through <c>ICueDispatcher</c> (See I118).
/// Gap: C612 (methods return <c>bool</c>; target returns <c>StageCommandResult</c> with <c>StageCommandError</c>).
/// Owns no macros: <see cref="ShowControlsSnapshot.Macros"/> and <see cref="ShowControlsSnapshot.MacroCollections"/> stay empty. The host lists, saves, and runs
/// macros through <c>IMacroLibraryService</c> and <c>IMacroAutomationService</c> (C800).
/// </summary>
public interface IShowControlsService
{
    Task<ShowControlsSnapshot> LoadAsync(CancellationToken cancellationToken = default);

    Task<ShowAudioPlaylistDefinition> SaveAudioPlaylistAsync(ShowAudioPlaylistDefinition playlist, CancellationToken cancellationToken = default);

    Task<bool> TriggerAudioCueAsync(string cueId, double fadeInSeconds = 0.5, CancellationToken cancellationToken = default);

    Task<ShowMessageDefinition> SaveMessageAsync(ShowMessageDefinition message, CancellationToken cancellationToken = default);

    /// <summary>
    /// Shows an audience message on the Messages layer through the active Look.
    /// Ensures: unknown id returns false and dispatches nothing; a token with no value renders empty and does not block;
    /// runtime token values override defaults. Gap: C618 (dismiss policy not enforced).
    /// </summary>
    Task<bool> ShowMessageAsync(string messageId, IEnumerable<ShowMessageRuntimeTokenValue>? tokens = null, CancellationToken cancellationToken = default);

    /// <summary>Hides an audience message through the same dispatcher. Ensures: unknown id returns false.</summary>
    Task<bool> HideMessageAsync(string messageId, CancellationToken cancellationToken = default);

    Task<ShowPropDefinition> SavePropAsync(ShowPropDefinition prop, CancellationToken cancellationToken = default);

    /// <summary>
    /// Toggles a prop. Active state is runtime state and persists across slide advance.
    /// Ensures: unknown id returns false and dispatches nothing; a stage-only advance never toggles a prop. Gap: C627.
    /// Ensures: cancels the pending macro auto-clear <c>prop:{propId}</c> in <c>IMacroDeferredEffects</c> (an operator toggle replaces a scheduled hide).
    /// </summary>
    Task<bool> TogglePropAsync(string propId, double dissolveSeconds = 0.3, CancellationToken cancellationToken = default);

    /// <summary>
    /// Assigns a layout to a stage screen with a <c>SetStageLayout</c> command.
    /// Ensures: blank ids return false; audience output does not change.
    /// </summary>
    Task<bool> SetStageLayoutAsync(string screenId, string layoutId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Shows or hides the stage message.
    /// Ensures: publishes an overlay of kind <c>StageMessage</c> only; no audience layer changes (See I116).
    /// Ensures: <paramref name="visible"/> with null or empty <paramref name="text"/> hides the message (it publishes a not-visible overlay with empty text).
    /// </summary>
    Task<bool> SetStageMessageAsync(string text, bool visible, CancellationToken cancellationToken = default);
}
