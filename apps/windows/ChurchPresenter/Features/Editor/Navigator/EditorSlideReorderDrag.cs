namespace ChurchPresenter.Features.Editor.Navigator;

internal static class EditorSlideReorderDrag
{
    public const string Format = "application/x-churchpresenter-editor-slide-id";
}

internal enum EditorSlideDropIndicator
{
    None,
    Before,
    After,
}
