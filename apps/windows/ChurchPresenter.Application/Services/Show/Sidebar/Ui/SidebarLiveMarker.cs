namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>Which outline sources own the live Slide-layer presentation (LIB-074).</summary>
public sealed record SidebarLiveOwners(IReadOnlySet<string> LibraryIds, IReadOnlySet<string> PlaylistIds)
{
    public static SidebarLiveOwners None { get; } = new(new HashSet<string>(), new HashSet<string>());
}

/// <summary>Finds the libraries and playlists that hold the live presentation. Driven by the live query, never by selection.</summary>
public static class SidebarLiveMarker
{
    /// <param name="catalog">The catalog to search.</param>
    /// <param name="livePresentationPath">The live Slide-layer presentation path, or null when nothing is live.</param>
    /// <param name="normalize">Maps a stored path to a comparable absolute path.</param>
    public static SidebarLiveOwners Resolve(CatalogDto catalog, string? livePresentationPath, Func<string, string> normalize)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(normalize);
        if (string.IsNullOrWhiteSpace(livePresentationPath))
            return SidebarLiveOwners.None;

        var live = Safe(normalize, livePresentationPath);
        bool Same(string path) => string.Equals(Safe(normalize, path), live, StringComparison.OrdinalIgnoreCase);

        var libraries = catalog.Libraries.Where(l => l.Presentations.Any(p => Same(p.Path))).Select(l => l.Id);
        var playlists = catalog.Playlists
            .Where(p => !p.IsTemplate && p.Items.Any(i => i.ItemKind == Backend.Content.PlaylistItemKind.PresentationReference && Same(i.Path)))
            .Select(p => p.Id);
        return new SidebarLiveOwners(new HashSet<string>(libraries), new HashSet<string>(playlists));
    }

    private static string Safe(Func<string, string> normalize, string path)
    {
        try
        {
            return normalize(path);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return path;
        }
    }
}
