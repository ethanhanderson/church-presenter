using ChurchPresenter.Models.Editor;
using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Features.Editor.Shells;

/// <summary>
/// The document an Editor shell has open. The shared core edits <see cref="Project"/> and never looks at how it was loaded.
/// <see cref="Path"/> is a file path for a presentation and the theme pseudo path for a theme (I143); the core passes it only back to the plugin.
/// </summary>
/// <param name="Key">Stable key of the document (presentation path or theme id); equal keys mean the same document.</param>
/// <param name="Path">Session path for <c>IEditorSessionService.Load</c>; null for a presentation that has no file yet.</param>
/// <param name="Project">Working document the shared session, mutation service, canvas, and inspector edit.</param>
/// <param name="SelectedSlideId">Slide to select after load; null selects the first slide.</param>
/// <param name="IsDirty">True when <see cref="Project"/> holds changes that are not committed.</param>
public sealed record EditorShellDocument(
    string Key,
    string? Path,
    PresentationProject Project,
    string? SelectedSlideId,
    bool IsDirty);

/// <summary>Text of the leave prompt. The core shows it; the plugin owns the words.</summary>
public sealed record EditorLeavePrompt(string Title, string Message, string SaveText, string DiscardText);

/// <summary>
/// Presentation text of the shared slide inspector. The core shows it; the plugin owns the words.
/// Ensures: no behavior; headers only. <paramref name="SectionEmptyChoice"/> is the first Section choice with an empty value, or null for no empty choice.
/// </summary>
/// <param name="GroupHeader">Header of the Group inspector section.</param>
/// <param name="SectionHeader">Header above the section choice.</param>
/// <param name="LabelHeader">Header above the slide label field.</param>
/// <param name="SectionEmptyChoice">Display text of the empty section choice; null when the shell has none.</param>
/// <param name="WideSectionField">True when the section choice needs more than half of the inspector row (the Theme choice text is long).</param>
public sealed record EditorShellLabels(string GroupHeader, string SectionHeader, string LabelHeader, string? SectionEmptyChoice, bool WideSectionField = false)
{
    /// <summary>Ensures: the words the presentation editor shows: "Group", "Section", "Label", and no empty choice.</summary>
    public static EditorShellLabels Presentation { get; } = new("Group", "Section", "Label", null);
}

/// <summary>
/// Document-specific half of the shared Editor core (REQ-EDT-018, EDT 4.9). The shared core (canvas, layers panel, inspector, chrome,
/// <c>EditorWorkspaceViewModel</c>) calls this interface unconditionally and holds no per-shell branch. Everything that depends on
/// which document is open lives behind it: load, commit, leave prompt, navigator content, slide structure, selection sync, live, Save As, capabilities.
/// Contracts for all members: a plugin never takes, clears, or replaces a live payload except through its own Show capability (I73),
/// and never reaches the live write path other than through the intent dispatcher (I9). It holds no document state in the navigator (I79).
/// </summary>
public interface IEditorShellPlugin
{
    EditorShellKind Kind { get; }

    /// <summary>Ensures: equals <c>EditorShellCapabilityTable.For(Kind)</c>.</summary>
    EditorShellCapabilities Capabilities { get; }

    /// <summary>Inspector scopes this shell offers.</summary>
    IReadOnlyList<EditorInspectorScope> InspectorScopes { get; }

    /// <summary>Ensures: the text for the leave prompt of this document type. Shown only when still dirty after a flush.</summary>
    EditorLeavePrompt LeavePrompt { get; }

    /// <summary>Ensures: the headers of the Group inspector section for this document type. Never null; constant for the life of the plugin.</summary>
    EditorShellLabels Labels { get; }

    /// <summary>Ensures: the message shown when <see cref="LoadAsync"/> returns null.</summary>
    string EmptyMessage { get; }

    /// <summary>
    /// Navigator column content (a WinUI element) bound to <paramref name="viewModel"/>.
    /// Ensures: holds no document state (I79). Presentation returns the slide navigator; Theme returns theme list and theme slides.
    /// </summary>
    object CreateNavigatorContent(EditorWorkspaceViewModel viewModel);

    /// <summary>
    /// Opens the document to edit. <paramref name="requestedKey"/> is a theme id for Theme and ignored by Presentation (it uses the active presentation).
    /// Ensures: returns null when there is nothing to edit. Throws on a corrupt document; the caller shows the failure.
    /// </summary>
    Task<EditorShellDocument?> LoadAsync(string? requestedKey, CancellationToken cancellationToken);

    /// <summary>
    /// Commits the working copy through the owning Application service. The only save path of the shell, also used by autosave and flush.
    /// Ensures: saves once; never writes a live layer slot (I73).
    /// Ensures: returns the committed document (IsDirty false). Throws on failure; the caller stays dirty.
    /// </summary>
    Task<EditorShellDocument> CommitAsync(EditorShellDocument document, CancellationToken cancellationToken);

    /// <summary>
    /// Requires: <see cref="EditorShellCapabilities.SaveAs"/> in <see cref="Capabilities"/>.
    /// Ensures: returns null when the user cancels the path prompt; otherwise the committed copy. Never called for Theme.
    /// </summary>
    Task<EditorShellDocument?> SaveAsAsync(EditorShellDocument document, CancellationToken cancellationToken);

    /// <summary>Ensures: a new slide after <paramref name="afterSlideId"/> (end when null); the result selects it. Keeps unsaved edits.</summary>
    Task<EditorShellDocument> AddSlideAsync(EditorShellDocument document, string? afterSlideId, CancellationToken cancellationToken);

    /// <summary>Requires: the slide exists. Ensures: a copy right after it with new ids; the result selects the copy. Keeps unsaved edits.</summary>
    Task<EditorShellDocument> DuplicateSlideAsync(EditorShellDocument document, string slideId, CancellationToken cancellationToken);

    /// <summary>Requires: the slide exists. Ensures: removes it; the result selects the neighbour. A Theme never ends with zero slides.</summary>
    Task<EditorShellDocument> DeleteSlideAsync(EditorShellDocument document, string slideId, CancellationToken cancellationToken);

    /// <summary>Requires: the slide exists. Ensures: moves it by <paramref name="delta"/> positions, clamped; the result selects it.</summary>
    Task<EditorShellDocument> MoveSlideAsync(EditorShellDocument document, string slideId, int delta, CancellationToken cancellationToken);

    /// <summary>
    /// Requires: both slides exist and differ. Ensures: moves the source slide before or after the anchor slide; the result selects the source slide.
    /// Ensures: Presentation persists first and applies <paramref name="sectionMutation"/> (group change on a cross-group drag) to the moved slide;
    /// Theme moves in memory and ignores <paramref name="sectionMutation"/>, because a theme slide group is its own mapping (not a run of names).
    /// </summary>
    Task<EditorShellDocument> MoveSlideRelativeAsync(
        EditorShellDocument document,
        string sourceSlideId,
        string anchorSlideId,
        SlidePastePosition position,
        Action<PresentationSlide>? sectionMutation,
        CancellationToken cancellationToken);

    /// <summary>
    /// Selection sync hook, called by the core after every slide selection change.
    /// Ensures: Presentation publishes the slide id to the active-presentation service for Show and Reflow; Theme does nothing.
    /// </summary>
    void OnSlideSelectionChanged(string? slideId);

    /// <summary>
    /// Requires: <see cref="EditorShellCapabilities.ShowLive"/> in <see cref="Capabilities"/>.
    /// Ensures: when the document has no path it goes through Save As, when it is dirty it is committed, then the slide is taken with the Show take path; returns false when not taken. The core saves through its own save path first, so the plugin commit is a no-op there.
    /// </summary>
    Task<bool> ShowLiveAsync(EditorShellDocument document, string slideId, CancellationToken cancellationToken);

    /// <summary>
    /// Ensures: true when <paramref name="change"/> is an external change of <paramref name="document"/> (the core then reloads if not dirty).
    /// Ensures: ignores changes that this plugin's own commit made.
    /// </summary>
    bool IsExternalChangeOf(EditorShellDocument document, ContentChangeEvent change);
}
