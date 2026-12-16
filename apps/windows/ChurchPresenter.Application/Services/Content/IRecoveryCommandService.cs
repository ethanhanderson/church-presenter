namespace ChurchPresenter.Services.Content;

/// <summary>
/// Runs operator recovery commands for content failures (REQ-FIL-014, file-access §4.8, §4.10). Not registered in DI. Gap: C347.
/// </summary>
public interface IRecoveryCommandService
{
    /// <summary>
    /// Requires: <paramref name="subjectId"/> names an asset, cue, or presentation id; <paramref name="operatorChosenPath"/>
    /// is set for a manual relink.
    /// Ensures: <see cref="RecoveryCommandKind.Relink"/> searches last dir, then MachineState search roots, then <c>Media/</c>,
    /// then the bundle <c>media/</c>, then asks the host picker; it skips online-only cloud placeholders; it never auto-picks
    /// among two or more equal matches; it publishes one change event and returns the new stamp.
    /// <see cref="RecoveryCommandKind.RemapEndpoint"/> writes MachineState only. No command removes a reference (I7) or changes
    /// a live layer slot.
    /// </summary>
    Task<ContentResourceStamp?> RunAsync(
        RecoveryCommandKind kind,
        string subjectId,
        string? operatorChosenPath,
        CancellationToken cancellationToken = default);
}
