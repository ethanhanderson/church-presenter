namespace ChurchPresenter.Models.Editor;

/// <summary>
/// Which property sections are visible in the editor right panel (REQ-EDT-003, AUTH-024).
/// <c>MediaCue</c> is a separate window, not an Inspector tab.
/// Gap: C407 (target removes <c>SlideNotes</c>: notes formatting lives in the canvas footer drawer, AUTH-021).
/// </summary>
public enum EditorInspectorScope
{
    Slide,
    SlideObject,
    SlideNotes,
    MediaCue,
}

/// <summary>Viewport state for the editor canvas column.</summary>
public sealed class EditorViewportState
{
    public double Zoom { get; set; } = 1.0;

    public double PanX { get; set; }

    public double PanY { get; set; }

    public bool ShowGrid { get; set; }

    public bool ShowRulers { get; set; }

    public bool ShowCheckerboard { get; set; } = true;
}

/// <summary>Result of a slide/layer mutation commit.</summary>
public sealed class EditorMutationResult
{
    public required PresentationProject Project { get; init; }

    public string? SelectedSlideId { get; init; }

    public IReadOnlyList<string> SelectedLayerIds { get; init; } = Array.Empty<string>();

    public bool Changed { get; init; }
}
