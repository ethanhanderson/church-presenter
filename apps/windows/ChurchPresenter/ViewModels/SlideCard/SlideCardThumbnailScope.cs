namespace ChurchPresenter.ViewModels;

/// <summary>
/// Identifies which surface hosts a slide card so thumbnail cache keys and raster layout stay stable per context.
/// </summary>
public enum SlideCardThumbnailScope
{
    ShowGrid,
    ShowList,
    EditorPane,
    ReflowPane,
    ThemesPane,
}
