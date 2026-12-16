using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;

namespace ChurchPresenter.Features.Editor.Navigator;

/// <summary>
/// What <see cref="EditorSlideGroupExpander"/> needs from the navigator that contains it. The slide navigator (Presentation) and the
/// theme navigator (Theme) both implement it, so the expander holds no per-shell branch. Implementations hold no document state (I79).
/// </summary>
internal interface IEditorNavigatorHost
{
    EditorWorkspaceViewModel? ViewModel { get; }

    FrameworkElement? ActiveSlideDropTarget { get; }

    string? ActiveDragSlideId { get; }

    /// <summary>Text of the slide context menu entry that sets the slide group.</summary>
    string GroupMenuText { get; }

    /// <summary>Text of the group menu entry that clears the group.</summary>
    string ClearGroupText { get; }

    void SyncSelection();

    void BeginSlideDrag(string slideId);

    void EndSlideDrag();

    void SetActiveSlideDropIndicator(FrameworkElement target, EditorSlideDropIndicator indicator);

    void ClearActiveSlideDropIndicator();

    /// <summary>Ensures: the slide gets the group (null clears it). Presentation edits the slide group; Theme maps the theme slide.</summary>
    void AssignSlideGroup(string slideId, string? section);
}
