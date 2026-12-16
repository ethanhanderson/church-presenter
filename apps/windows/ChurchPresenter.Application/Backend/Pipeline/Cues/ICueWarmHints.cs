namespace ChurchPresenter.Backend.Pipeline.Cues;

/// <summary>
/// Why a cue should be prepared ahead of a take (skeleton stub, REQ-RT-016).
/// </summary>
public enum CueWarmReason
{
    /// <summary>The operator selected the source.</summary>
    Selection,

    /// <summary>The pointer is over the source.</summary>
    Hover,

    /// <summary>A media drawer or bin opened.</summary>
    DrawerOpen,

    /// <summary>The next item in arrangement or playlist order.</summary>
    LookAhead,

    /// <summary>A macro will fan out to this cue.</summary>
    MacroFanOut,

    /// <summary>The managed media catalog warms at startup.</summary>
    Bootstrap,
}

/// <summary>
/// Warm-hint surface for cue preparation (skeleton stub). Target: a member of <see cref="ICuePreparationCoordinator"/>
/// (see CAVEATS C112). Not registered in DI.
/// </summary>
public interface ICueWarmHints
{
    /// <summary>Asks the coordinator to prepare a cue soon.</summary>
    /// <remarks>
    /// Ensures: returns at once; preparation runs on the thread pool; never changes a live slot or the snapshot version;
    /// a repeated hint for the same <paramref name="contentRef"/> and stamp does no new work.
    /// </remarks>
    void Hint(ContentRef contentRef, CueWarmReason reason);
}
