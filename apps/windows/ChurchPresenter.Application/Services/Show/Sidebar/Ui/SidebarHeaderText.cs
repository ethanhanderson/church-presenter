using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>Formats the items pane header (LIB-062, LIB-072) and the rename rule (LIB-058).</summary>
public static class SidebarHeaderText
{
    /// <summary>
    /// <c>{n} ITEMS</c> (<c>1 ITEM</c>), <c>{n} ITEMS • {m} MINUTES</c> (<c>1 MINUTE</c>) for a playlist with known durations,
    /// or <c>{shown} OF {n} ITEMS</c> while a filter is active.
    /// </summary>
    public static string Format(SidebarItemsSnapshot snapshot, bool filterActive)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (filterActive)
            return $"{snapshot.ShownCount} OF {snapshot.ItemCount} {(snapshot.ItemCount == 1 ? "ITEM" : "ITEMS")}";

        var items = snapshot.ItemCount == 1 ? "1 ITEM" : $"{snapshot.ItemCount} ITEMS";
        if (snapshot.Source?.Kind != SidebarSourceKind.Playlist || snapshot.TotalMinutes <= 0)
            return items;

        var minutes = snapshot.TotalMinutes == 1 ? "1 MINUTE" : $"{snapshot.TotalMinutes} MINUTES";
        return $"{items} • {minutes}";
    }

    /// <summary>
    /// Decides what an inline rename commits. Returns null to cancel: a blank name or an unchanged name
    /// restores the old label and sends no command.
    /// </summary>
    public static string? NormalizeRename(string oldName, string? entered)
    {
        var trimmed = entered?.Trim();
        if (string.IsNullOrEmpty(trimmed) || string.Equals(trimmed, oldName, StringComparison.Ordinal))
            return null;

        return trimmed;
    }
}
