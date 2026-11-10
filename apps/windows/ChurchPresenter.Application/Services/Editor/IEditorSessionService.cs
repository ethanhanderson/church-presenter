using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;

namespace ChurchPresenter.Services.Editor;

/// <summary>Editor selection and working-copy session state.</summary>
public interface IEditorSessionService
{
    PresentationProject? Project { get; }

    string? CurrentPath { get; }

    bool IsDirty { get; }

    string? ActiveSlideId { get; }

    PresentationSlide? ActiveSlide { get; }

    IReadOnlyList<string> SelectedLayerIds { get; }

    EditorInspectorScope InspectorScope { get; }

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
