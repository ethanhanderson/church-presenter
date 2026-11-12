using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>
/// Pure projections from <see cref="CatalogDto"/> to sidebar read models. No I/O and no UI types,
/// so view models stay free of catalog logic and the projections are testable without WinUI.
/// </summary>
public static class SidebarProjection
{
    /// <summary>Builds the outline tree.</summary>
    /// <remarks>
    /// Requires: <paramref name="catalog"/> is not null; its lists may be empty.
    /// Ensures: libraries keep catalog order and are leaves (LIB-054).
    /// Ensures: template playlists are not listed.
    /// Ensures: a playlist whose <c>FolderId</c> is missing or unknown appears at the root (LIB-055).
    /// Ensures: a folder whose <c>ParentFolderId</c> is missing or unknown appears at the root (LIB-055).
    /// Ensures: no folder appears under itself or a descendant, even for corrupt input (LIB-060).
    /// Ensures: node ids equal the catalog ids.
    /// Ensures: inside one parent, folders come first and playlists second, each in catalog order.
    /// </remarks>
    public static SidebarOutlineSnapshot BuildOutline(CatalogDto catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        var libraries = catalog.Libraries
            .Select(static l => new SidebarOutlineNode(SidebarOutlineNodeKind.Library, l.Id, l.Name, Array.Empty<SidebarOutlineNode>()))
            .ToList();

        var folders = SidebarFolderTree.Resolve(catalog);
        var roots = BuildChildren(null, folders, catalog);
        return new SidebarOutlineSnapshot(libraries, roots);
    }

    private static List<SidebarOutlineNode> BuildChildren(string? parentId, SidebarFolderTree folders, CatalogDto catalog)
    {
        var nodes = new List<SidebarOutlineNode>();
        foreach (var folder in folders.ChildrenOf(parentId))
        {
            nodes.Add(new SidebarOutlineNode(
                SidebarOutlineNodeKind.Folder,
                folder.Id,
                folder.Name,
                BuildChildren(folder.Id, folders, catalog)));
        }

        foreach (var playlist in catalog.Playlists)
        {
            var home = folders.EffectiveFolderOf(playlist);
            var belongsHere = string.Equals(home ?? string.Empty, parentId ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            if (playlist.IsTemplate || !belongsHere)
                continue;

            nodes.Add(new SidebarOutlineNode(SidebarOutlineNodeKind.Playlist, playlist.Id, playlist.Name, Array.Empty<SidebarOutlineNode>()));
        }

        return nodes;
    }

    /// <summary>Builds the items pane rows for one source.</summary>
    /// <remarks>
    /// Requires: <paramref name="catalog"/>, <paramref name="source"/>, and <paramref name="presentationExists"/> are not null.
    /// Ensures: a folder source or an unknown source id returns an empty snapshot (LIB-058).
    /// Ensures: <c>ItemCount</c> does not count hidden rows or header rows (LIB-062).
    /// Ensures: <c>TotalMinutes</c> is the rounded-up sum of known durations of visible media and stream rows, or 0 (LIB-062).
    /// Ensures: a row whose presentation file or media asset cannot be found has <c>IsMissing</c> set and stays in the list (LIB-064).
    /// Ensures: a hidden row stays in the list with <c>IsHidden</c> set (LIB-066).
    /// Ensures: a null or white-space <paramref name="filter"/> keeps every row. Otherwise a row stays when its label,
    /// title, or owning library name contains the filter, ignoring case (LIB-072).
    /// Ensures: while a filter is active, a header stays only when a following row in its section matches (LIB-072).
    /// Ensures: <c>ShownCount</c> equals the number of countable rows left after the filter.
    /// Ensures: row ids are unique in the result and equal the stored item ids (I6). Corrupt duplicate ids get a "#n" suffix.
    /// </remarks>
    /// <param name="catalog">The catalog to read.</param>
    /// <param name="source">The active source.</param>
    /// <param name="filter">The filter text, or null for none.</param>
    /// <param name="presentationExists">
    /// Answers whether a stored path resolves to a file. The projection asks it for presentation rows,
    /// library rows, and media rows, so the host callback must accept content-relative and absolute paths.
    /// </param>
    public static SidebarItemsSnapshot BuildItems(
        CatalogDto catalog,
        SidebarSourceRef source,
        string? filter,
        Func<string, bool> presentationExists)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(presentationExists);

        var candidates = source.Kind switch
        {
            SidebarSourceKind.Library => LibraryCandidates(catalog, source.Id, presentationExists),
            SidebarSourceKind.Playlist => PlaylistCandidates(catalog, source.Id, presentationExists),
            _ => null,
        };
        if (candidates == null)
            return SidebarItemsSnapshot.Empty(source);

        var itemCount = candidates.Count(static c => c.IsCountable);
        var totalMinutes = ToRoundedUpMinutes(candidates.Where(static c => c.IsCountable).Sum(static c => c.DurationMilliseconds));

        var needle = filter?.Trim();
        var shown = string.IsNullOrEmpty(needle) ? candidates : ApplyFilter(candidates, needle);
        return new SidebarItemsSnapshot(
            source,
            shown.Select(static c => c.Row).ToList(),
            itemCount,
            totalMinutes,
            shown.Count(static c => c.IsCountable));
    }

    private static List<Candidate>? LibraryCandidates(CatalogDto catalog, string libraryId, Func<string, bool> exists)
    {
        var library = catalog.Libraries.FirstOrDefault(l => string.Equals(l.Id, libraryId, StringComparison.OrdinalIgnoreCase));
        if (library == null)
            return null;

        var ids = new UniqueIds();
        var result = new List<Candidate>();
        foreach (var item in library.Presentations)
        {
            var label = FirstNonBlank(item.Title, item.Label, Path.GetFileNameWithoutExtension(item.Path)) ?? string.Empty;
            var row = new SidebarItemRow(
                ids.Make(item.Path),
                PlaylistItemKind.PresentationReference,
                label,
                null,
                null,
                item.Path,
                library.Id,
                library.Name,
                false,
                !exists(item.Path),
                null);
            result.Add(new Candidate(row, item.Title, isCountable: true, durationMilliseconds: 0));
        }

        return result;
    }

    private static List<Candidate>? PlaylistCandidates(CatalogDto catalog, string playlistId, Func<string, bool> exists)
    {
        var playlist = catalog.Playlists.FirstOrDefault(p => string.Equals(p.Id, playlistId, StringComparison.OrdinalIgnoreCase));
        if (playlist == null)
            return null;

        var owners = BuildOwnerMap(catalog);
        var ids = new UniqueIds();
        var result = new List<Candidate>(playlist.Items.Count);
        for (var index = 0; index < playlist.Items.Count; index++)
            result.Add(PlaylistCandidate(playlist.Items[index], index, ids, owners, exists));

        return result;
    }

    private static Candidate PlaylistCandidate(
        PresentationRefDto item,
        int index,
        UniqueIds ids,
        IReadOnlyDictionary<string, LibraryDto> owners,
        Func<string, bool> exists)
    {
        var kind = item.ItemKind;
        var owner = OwnerOf(item, kind, owners);
        var duration = DurationOf(item, kind);

        var row = new SidebarItemRow(
            ids.Make(string.IsNullOrWhiteSpace(item.ItemId) ? $"row-{index}" : item.ItemId),
            kind,
            FirstNonBlank(item.Label, item.Title, Path.GetFileNameWithoutExtension(item.Path)) ?? string.Empty,
            owner?.Name ?? FormatDuration(duration),
            duration,
            kind == PlaylistItemKind.PresentationReference ? item.Path : null,
            owner?.Id,
            owner?.Name,
            item.Hidden,
            IsMissing(item, kind, exists),
            kind == PlaylistItemKind.Header ? item.Color : null);

        var countable = kind != PlaylistItemKind.Header && !item.Hidden;
        return new Candidate(row, item.Title, countable, countable ? (long)(duration?.TotalMilliseconds ?? 0) : 0);
    }

    private static LibraryDto? OwnerOf(PresentationRefDto item, PlaylistItemKind kind, IReadOnlyDictionary<string, LibraryDto> owners) =>
        kind == PlaylistItemKind.PresentationReference && owners.TryGetValue(NormalizePath(item.Path), out var library) ? library : null;

    private static TimeSpan? DurationOf(PresentationRefDto item, PlaylistItemKind kind) =>
        HasDuration(kind) && item.DurationMs is > 0 ? TimeSpan.FromMilliseconds(item.DurationMs.Value) : null;

    private static bool IsMissing(PresentationRefDto item, PlaylistItemKind kind, Func<string, bool> exists) =>
        kind is PlaylistItemKind.PresentationReference or PlaylistItemKind.MediaReference
        && (string.IsNullOrWhiteSpace(item.Path) || !exists(item.Path));

    private static bool HasDuration(PlaylistItemKind kind) =>
        kind is PlaylistItemKind.MediaReference or PlaylistItemKind.VideoStream or PlaylistItemKind.AudioStream;

    private static string? FormatDuration(TimeSpan? duration) =>
        duration is { } value ? $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}" : null;

    private static int ToRoundedUpMinutes(long milliseconds) =>
        milliseconds <= 0 ? 0 : (int)Math.Ceiling(milliseconds / 60000.0);

    /// <summary>First library in catalog order that lists the path owns the presentation row (LIB-001).</summary>
    private static Dictionary<string, LibraryDto> BuildOwnerMap(CatalogDto catalog)
    {
        var owners = new Dictionary<string, LibraryDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var library in catalog.Libraries)
        {
            foreach (var item in library.Presentations)
                owners.TryAdd(NormalizePath(item.Path), library);
        }

        return owners;
    }

    private static List<Candidate> ApplyFilter(List<Candidate> candidates, string needle)
    {
        var matches = candidates.Select(c => !c.IsHeader && c.Matches(needle)).ToList();
        var result = new List<Candidate>();
        for (var index = 0; index < candidates.Count; index++)
        {
            var candidate = candidates[index];
            if (candidate.IsHeader ? SectionHasMatch(candidates, matches, index) : matches[index])
                result.Add(candidate);
        }

        return result;
    }

    private static bool SectionHasMatch(List<Candidate> candidates, List<bool> matches, int headerIndex)
    {
        for (var next = headerIndex + 1; next < candidates.Count && !candidates[next].IsHeader; next++)
        {
            if (matches[next])
                return true;
        }

        return false;
    }

    private static string? FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(static v => !string.IsNullOrWhiteSpace(v));

    private static string NormalizePath(string? path) =>
        (path ?? string.Empty).Trim().Replace('\\', '/');

    private sealed class Candidate(SidebarItemRow row, string? title, bool isCountable, long durationMilliseconds)
    {
        public SidebarItemRow Row { get; } = row;

        public bool IsCountable { get; } = isCountable;

        public long DurationMilliseconds { get; } = durationMilliseconds;

        public bool IsHeader => Row.Kind == PlaylistItemKind.Header;

        public bool Matches(string needle) =>
            Contains(Row.Label, needle) || Contains(title, needle) || Contains(Row.OwningLibraryName, needle);

        private static bool Contains(string? text, string needle) =>
            text != null && text.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Makes row ids unique. Good data never collides, so the suffix only appears for corrupt input.</summary>
    private sealed class UniqueIds
    {
        private readonly HashSet<string> _used = new(StringComparer.Ordinal);

        public string Make(string id)
        {
            if (_used.Add(id))
                return id;

            for (var counter = 2; ; counter++)
            {
                var candidate = $"{id}#{counter}";
                if (_used.Add(candidate))
                    return candidate;
            }
        }
    }
}
