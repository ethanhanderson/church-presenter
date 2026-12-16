using System.Globalization;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.Cloud.SetLists;

/// <summary>How one song of a set was resolved.</summary>
internal enum SongOutcome
{
    Matched,
    Created,
    Missing,
}

/// <summary>One song with the catalog entry it resolved to (a placeholder path for <see cref="SongOutcome.Missing"/>).</summary>
internal sealed record ResolvedSong(ExternalSetSong Song, PresentationRefDto Ref, SongOutcome Outcome, bool Ambiguous);

/// <summary>Builds the item list of a set playlist and writes the set link. Pure functions over DTOs.</summary>
internal static class SetPlaylistItems
{
    /// <summary>Prefix of the item id of every set-sourced item. An item without it is operator-added.</summary>
    public const string ItemIdPrefix = "sm-";

    /// <summary>
    /// Set items in set order, then the operator-added items of <paramref name="previous"/> in their previous order. A set item that already
    /// exists keeps every field (arrangement, notes, actions, ...): it only moves. Only a path that is no longer in <paramref name="knownPaths"/>
    /// is pointed at the resolved presentation.
    /// </summary>
    public static List<PresentationRefDto> Build(
        IReadOnlyList<PresentationRefDto> previous,
        IReadOnlyList<ResolvedSong> resolved,
        IReadOnlySet<string> knownPaths)
    {
        var existing = previous.Where(IsSetItem).GroupBy(i => i.ItemId!).ToDictionary(g => g.Key, g => g.First());
        var seen = new Dictionary<Guid, int>();
        var items = new List<PresentationRefDto>();
        foreach (var song in resolved)
        {
            seen.TryGetValue(song.Song.SongId, out var occurrence);
            seen[song.Song.SongId] = occurrence + 1;
            var itemId = ItemIdFor(song.Song.SongId, occurrence);
            items.Add(existing.TryGetValue(itemId, out var kept) ? Refresh(kept, song, knownPaths) : ToItem(song, itemId));
        }

        items.AddRange(previous.Where(i => !IsSetItem(i)));
        return items;
    }

    private static PresentationRefDto Refresh(PresentationRefDto kept, ResolvedSong song, IReadOnlySet<string> knownPaths)
    {
        var stale = !knownPaths.Contains(kept.Path.Replace('\\', '/'));
        if (stale && song.Outcome != SongOutcome.Missing)
        {
            kept.Path = song.Ref.Path;
            kept.Title = song.Ref.Title;
            kept.UpdatedAt = song.Ref.UpdatedAt;
        }

        return kept;
    }

    private static string ItemIdFor(Guid songId, int occurrence) =>
        ItemIdPrefix + songId.ToString("N") + (occurrence == 0 ? string.Empty : "-" + occurrence.ToString(CultureInfo.InvariantCulture));

    public static bool IsSetItem(PresentationRefDto item) =>
        item.ItemId?.StartsWith(ItemIdPrefix, StringComparison.Ordinal) == true;

    public static void WriteLink(PlaylistDto playlist, ExternalSet set, DateTimeOffset now)
    {
        var link = playlist.ExternalSet ??= new ExternalSetLinkDto();
        link.SetId = set.Id.ToString();
        link.GroupId = set.GroupId.ToString();
        link.ServiceDate = set.ServiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        link.SyncedAt = now.ToString("O", CultureInfo.InvariantCulture);
    }

    /// <summary>Finds the playlist linked to the set (set id equal, case-insensitive).</summary>
    public static PlaylistDto? Find(CatalogDto catalog, Guid setId) =>
        catalog.Playlists.FirstOrDefault(p =>
            string.Equals(p.ExternalSet?.SetId, setId.ToString(), StringComparison.OrdinalIgnoreCase));

    public static string PlaylistName(string groupName, DateOnly date) =>
        $"{groupName.Trim()} {date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    private static PresentationRefDto ToItem(ResolvedSong song, string itemId)
    {
        var item = song.Ref.Clone(newItemId: true);
        item.ItemId = itemId;
        item.Kind = PlaylistCatalogItemKinds.Presentation;
        return item;
    }
}
