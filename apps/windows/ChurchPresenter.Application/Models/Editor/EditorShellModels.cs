namespace ChurchPresenter.Models.Editor;

/// <summary>Which document an Editor shell edits (REQ-EDT-018, AUTH-031). Pure model; the host plugins live in <c>Features/Editor/Shells</c>.</summary>
public enum EditorShellKind
{
    Presentation,
    Theme,
    Stage,
    Props,
    Mask,
}

/// <summary>
/// Document-specific features that the shared Editor core shows or hides. The core reads these flags and never
/// asks which shell is active (owner rule: no per-shell branches in the shared view model).
/// </summary>
[Flags]
public enum EditorShellCapabilities
{
    None = 0,

    /// <summary>Slide notes drawer and notes editing.</summary>
    Notes = 1 << 0,

    /// <summary>Build (animation step) section and build timeline.</summary>
    Build = 1 << 1,

    /// <summary>Canvas guides and the guide store.</summary>
    Guides = 1 << 2,

    /// <summary>Editor Show: take the selected slide live (REQ-EDT-013).</summary>
    ShowLive = 1 << 3,

    /// <summary>Save As to a new document path.</summary>
    SaveAs = 1 << 4,

    /// <summary>Slide inspector Theme section: apply a library theme to the open presentation.</summary>
    ApplyThemeInInspector = 1 << 5,

    /// <summary>Slide hot keys, actions, and media cue editing (presentation-only slide data).</summary>
    SlideShowData = 1 << 6,

    /// <summary>Slide inspector Transition section: the slide transition (presentation-only slide data; <c>ThemeDocumentProjection.ApplyBack</c> drops it, I143).</summary>
    SlideTransition = 1 << 7,

    /// <summary>Picking a section in the slide inspector also rewrites the slide label to the formatted section name (a theme slide label is its own name, so Theme does not).</summary>
    SectionSetsSlideLabel = 1 << 8,
}

/// <summary>
/// Pure capability table. Ensures: the host plugins return exactly this table, so the rule is testable without WinUI.
/// </summary>
public static class EditorShellCapabilityTable
{
    /// <summary>
    /// Requires: <paramref name="kind"/> is Presentation or Theme.
    /// Ensures: Presentation returns Notes, Build, Guides, ShowLive, SaveAs, ApplyThemeInInspector, SlideShowData, SlideTransition, SectionSetsSlideLabel.
    /// Ensures: Theme returns None (no Notes, Build, Guides, ShowLive, SaveAs, slide show data, slide transition, or section-sets-label; no file format change).
    /// Ensures: throws <see cref="NotSupportedException"/> for Stage, Props, and Mask (C421).
    /// </summary>
    public static EditorShellCapabilities For(EditorShellKind kind) => kind switch
    {
        EditorShellKind.Presentation => EditorShellCapabilities.Notes
            | EditorShellCapabilities.Build
            | EditorShellCapabilities.Guides
            | EditorShellCapabilities.ShowLive
            | EditorShellCapabilities.SaveAs
            | EditorShellCapabilities.ApplyThemeInInspector
            | EditorShellCapabilities.SlideShowData
            | EditorShellCapabilities.SlideTransition
            | EditorShellCapabilities.SectionSetsSlideLabel,
        EditorShellKind.Theme => EditorShellCapabilities.None,
        _ => throw new NotSupportedException($"Editor shell '{kind}' is not built (C421)."),
    };

    /// <summary>Ensures: true for Presentation and Theme only.</summary>
    public static bool IsBuilt(EditorShellKind kind) =>
        kind is EditorShellKind.Presentation or EditorShellKind.Theme;
}
