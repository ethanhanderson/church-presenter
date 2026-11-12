namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>What deleting a library removes: its presentations and the playlist occurrences that point at them (LIB-005).</summary>
public sealed record SidebarLibraryDeleteImpact(
    int PresentationCount,
    IReadOnlyList<(string PlaylistName, int Occurrences)> PlaylistOccurrences)
{
    /// <summary>Plain-language confirm text. It states the counts, then that the delete cannot be undone.</summary>
    public string ToMessage(string libraryName)
    {
        var text = $"Delete library \"{libraryName}\" and its {PresentationCount} presentation(s) from disk?";
        if (PlaylistOccurrences.Count > 0)
        {
            var total = PlaylistOccurrences.Sum(o => o.Occurrences);
            var where = string.Join(", ", PlaylistOccurrences.Select(o => $"{o.PlaylistName} ({o.Occurrences})"));
            text += $" This also removes {total} playlist occurrence(s) in: {where}.";
        }

        return text + " This cannot be undone.";
    }
}

/// <summary>Computes delete impacts from the catalog. Read-only.</summary>
public static class SidebarDeleteImpact
{
    public static SidebarLibraryDeleteImpact ForLibrary(CatalogDto catalog, string libraryId, Func<string, string> normalize)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(normalize);
        var library = catalog.Libraries.FirstOrDefault(l => string.Equals(l.Id, libraryId, StringComparison.OrdinalIgnoreCase));
        if (library == null)
            return new SidebarLibraryDeleteImpact(0, Array.Empty<(string, int)>());

        var owned = new HashSet<string>(library.Presentations.Select(p => normalize(p.Path)), StringComparer.OrdinalIgnoreCase);
        var occurrences = new List<(string, int)>();
        foreach (var playlist in catalog.Playlists.Where(p => !p.IsTemplate))
        {
            var count = playlist.Items.Count(i =>
                i.ItemKind == Backend.Content.PlaylistItemKind.PresentationReference && owned.Contains(normalize(i.Path)));
            if (count > 0)
                occurrences.Add((playlist.Name, count));
        }

        return new SidebarLibraryDeleteImpact(owned.Count, occurrences);
    }
}
