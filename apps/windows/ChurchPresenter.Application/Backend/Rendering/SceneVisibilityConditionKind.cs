namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Visibility-link condition kinds (REQ-OBJ-027). Skeleton stub (C211): no model or evaluator uses this enum yet.
/// Target: <c>SceneVisibilityLink.Condition</c> and <c>VisibilityLinkModel.Condition</c> carry it, and the runtime
/// evaluates it at prepare and on provider ticks without a change to frozen scene identity.
/// </summary>
public enum SceneVisibilityConditionKind
{
    /// <summary>Visible while the provider reports a value (the current provider-id-only behavior).</summary>
    ProviderActive,

    /// <summary>Visible when the bound text is not empty.</summary>
    HasText,

    /// <summary>Visible when the bound text is empty.</summary>
    HasNoText,

    /// <summary>Visible while the bound timer runs.</summary>
    TimerRunning,

    /// <summary>Visible after the bound timer expires.</summary>
    TimerExpired,

    /// <summary>Visible while capture or recording is active.</summary>
    CaptureActive,
}
