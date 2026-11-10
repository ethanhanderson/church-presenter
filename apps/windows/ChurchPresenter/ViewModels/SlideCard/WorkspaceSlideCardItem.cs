namespace ChurchPresenter.ViewModels;

/// <summary>
/// Slide card row for Editor, Reflow, and Themes panes.
/// </summary>
public sealed partial class WorkspaceSlideCardItem : SlideCardItem
{
    public WorkspaceSlideCardItem(
        PresentationSlide slide,
        int ordinal,
        PresentationProject? thumbnailProject,
        SlideCardThumbnailScope scope)
        : base(slide, ordinal, thumbnailProject, slide.Id, scope)
    {
    }

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    public partial bool IsSelected { get; set; }

    public override bool ShowSelectedOutline => IsSelected;

    public double EditorNavigatorThumbnailWidth => SlideCardItem.EditorNavigatorThumbnailWidthValue;

    public double EditorNavigatorThumbnailHeight =>
        ThumbnailStageWidth > 0
            ? EditorNavigatorThumbnailWidth * ThumbnailStageHeight / ThumbnailStageWidth
            : EditorNavigatorThumbnailWidth * 9.0 / 16.0;

    partial void OnIsSelectedChanged(bool value) => NotifySelectionChromeChanged();
}
