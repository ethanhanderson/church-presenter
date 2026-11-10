namespace ChurchPresenter.Features.Show.Deck;

internal static class ShowSlideReorderDrag
{
    public const string SlideIdFormat = "application/x-churchpresenter-show-slide-id";

    /// <summary>Semicolon-delimited master slide ids when dragging a multi-selection block.</summary>
    public const string SlideIdsFormat = "application/x-churchpresenter-show-slide-ids";

    /// <summary>Playback instance key; required when the active arrangement repeats section groups.</summary>
    public const string InstanceKeyFormat = "application/x-churchpresenter-show-slide-instance";
}

internal enum ShowSlideDropIndicator
{
    None,
    Before,
    After,
}
