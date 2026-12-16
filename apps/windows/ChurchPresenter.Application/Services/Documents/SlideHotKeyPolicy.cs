namespace ChurchPresenter.Services.Documents;

/// <summary>Outcome of a slide hot key assignment.</summary>
public enum HotKeyAssignOutcome
{
    /// <summary>The key was free (or cleared) and is now on the slide.</summary>
    Assigned,

    /// <summary>The key was on another slide; that slide lost it after the operator confirmed.</summary>
    Reassigned,

    /// <summary>The key is taken and reassignment was not confirmed. Nothing changed.</summary>
    Rejected,

    /// <summary>The key text is not a valid hot key, or the slide id does not exist. Nothing changed.</summary>
    Invalid,
}

/// <summary>Result of <see cref="SlideHotKeyPolicy.TryAssign"/>.</summary>
public sealed record HotKeyAssignResult(HotKeyAssignOutcome Outcome, string? PreviousHolderSlideId);

/// <summary>
/// Slide hot keys are unique within one presentation (AUTH-062, AC-015).
/// Gap: C424 (no uniqueness logic exists; <c>hotKey</c> is a free field).
/// </summary>
public static class SlideHotKeyPolicy
{
    /// <summary>
    /// Requires: project not null.
    /// Ensures: after any outcome, no two slides in <paramref name="project"/> share a hot key (case-insensitive).
    /// Ensures: a null or blank <paramref name="hotKey"/> clears the slide's key (<see cref="HotKeyAssignOutcome.Assigned"/>).
    /// Ensures: a key held by another slide and <paramref name="reassignConfirmed"/> false gives
    /// <see cref="HotKeyAssignOutcome.Rejected"/> and no change; with true, the other slide's key becomes null.
    /// </summary>
    public static HotKeyAssignResult TryAssign(PresentationProject project, string slideId, string? hotKey, bool reassignConfirmed) =>
        throw new NotImplementedException("Skeleton stub: SlideHotKeyPolicy.TryAssign.");
}
