namespace ChurchPresenter.Features.Show.Sources;

using System;

public enum ShowSourceNavigationKind
{
    Library,
    Playlist,
    Presentation,
}

public sealed record ShowSourceNavigationTag(
    ShowSourceNavigationKind Kind,
    string? LibraryId,
    string? PlaylistId,
    string? PresentationPath,
    int PlaylistIndex)
{
    public static ShowSourceNavigationTag ForLibrary(string libraryId) =>
        new(ShowSourceNavigationKind.Library, libraryId, null, null, -1);

    public static ShowSourceNavigationTag ForPlaylist(string playlistId) =>
        new(ShowSourceNavigationKind.Playlist, null, playlistId, null, -1);

    public static ShowSourceNavigationTag ForPresentation(
        string presentationPath,
        string? libraryId,
        string? playlistId,
        int playlistIndex) =>
        new(ShowSourceNavigationKind.Presentation, libraryId, playlistId, presentationPath, playlistIndex);
}

/// <summary>Sidebar source selection commit payload (single or multi-select of one kind).</summary>
public sealed class ShowSourceNavigationSelection
{
    public required IReadOnlyList<ShowSourceNavigationTag> Tags { get; init; }

    public ShowSourceNavigationTag Primary =>
        Tags.Count > 0 ? Tags[^1] : throw new InvalidOperationException("Source navigation selection is empty.");

    public static ShowSourceNavigationSelection Single(ShowSourceNavigationTag tag) =>
        new() { Tags = new[] { tag } };
}
