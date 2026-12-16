using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;

namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Editor selection and working-copy session state. Holds no live layer state (AUTH-CON-003, REQ-EDT-001).
/// Gap: C408 (target names this state <c>EditorHostState</c>: active presentation and slide, ordered selected ids, scope,
/// zoom, view offsets).
/// </summary>
public interface IEditorSessionService
{
    PresentationProject? Project { get; }

    string? CurrentPath { get; }

    bool IsDirty { get; }

    string? ActiveSlideId { get; }

    PresentationSlide? ActiveSlide { get; }

    IReadOnlyList<string> SelectedLayerIds { get; }

    /// <summary>
    /// Ensures: <see cref="EditorInspectorScope.SlideObject"/> when one or more layers are selected, else
    /// <see cref="EditorInspectorScope.Slide"/>; never a presentation scope and never <see cref="EditorInspectorScope.SlideNotes"/>
    /// (REQ-EDT-003, AUTH-024).
    /// </summary>
    EditorInspectorScope InspectorScope { get; }

    /// <summary>Zoom and pan only. Changing it never changes the document (I77).</summary>
    EditorViewportState Viewport { get; }

    event EventHandler? SessionChanged;

    event EventHandler? SelectionChanged;

    void Load(PresentationProject project, string path, string? activeSlideId = null);

    void Clear();

    void SetDirty(bool dirty);

    void SetActiveSlideId(string? slideId, bool clearLayerSelection = true);

    void SetSelectedLayerIds(IReadOnlyList<string> layerIds);

    void ClearLayerSelection();
}
