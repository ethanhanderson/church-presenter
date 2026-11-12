using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>What is being dragged.</summary>
public enum SidebarDragKind
{
    ItemRows,
    OutlineNode,
    ExternalFiles,
}

/// <summary>Drag payload. Item rows carry their source; outline nodes carry kind and id; files carry classified paths.</summary>
public sealed record SidebarDragPayload(
    SidebarDragKind Kind,
    SidebarSourceRef? Source = null,
    IReadOnlyList<PlaylistItemKind>? RowKinds = null,
    SidebarOutlineNodeKind? NodeKind = null,
    string? NodeId = null,
    bool HasPresentationFiles = false,
    bool HasMediaFiles = false);

/// <summary>Part of the outline or items pane under the pointer.</summary>
public enum SidebarDropArea
{
    OutlineLibrary,
    OutlineFolder,
    OutlinePlaylist,
    OutlineBlank,
    ItemsList,
    ItemsPlaceholderRow,
}

/// <summary>Where on the target row the pointer is.</summary>
public enum SidebarDropPosition
{
    Before,
    Into,
    After,
}

/// <summary>The target of a drop. <see cref="Name"/> feeds the caption.</summary>
public sealed record SidebarDropTarget(
    SidebarDropArea Area,
    string? Id = null,
    string? Name = null,
    SidebarDropPosition Position = SidebarDropPosition.Into);

/// <summary>What a drop would do.</summary>
public enum SidebarDropOperation
{
    None,
    Move,
    Copy,
    Add,
    Reorder,
    Import,
    Link,
}

/// <summary>Result of a drop check. <see cref="Caption"/> is the accepted-operation text shown while dragging (LIB-060).</summary>
public sealed record SidebarDropDecision(SidebarDropOperation Operation, string Caption)
{
    public bool IsAllowed => Operation != SidebarDropOperation.None;

    public static SidebarDropDecision NotAllowed { get; } = new(SidebarDropOperation.None, "Not allowed");
}

/// <summary>Decides whether a drop is valid and what it does (LIB-060, LIB-069). No UI types.</summary>
public static class SidebarDropRules
{
    /// <summary>Checks one drop.</summary>
    /// <param name="outline">The current outline, used for the folder cycle check (I5).</param>
    /// <param name="activeSource">The source shown in the items pane.</param>
    /// <param name="filterActive">While a filter is active, reorder is disabled (LIB-072).</param>
    public static SidebarDropDecision Evaluate(
        SidebarDragPayload payload,
        SidebarDropTarget target,
        SidebarOutlineSnapshot outline,
        SidebarSourceRef? activeSource,
        bool ctrl,
        bool filterActive)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(outline);

        return payload.Kind switch
        {
            SidebarDragKind.ItemRows => EvaluateRows(payload, target, ctrl, filterActive),
            SidebarDragKind.OutlineNode => EvaluateNode(payload, target, outline),
            _ => EvaluateFiles(payload, target, activeSource),
        };
    }

    private static SidebarDropDecision EvaluateRows(SidebarDragPayload payload, SidebarDropTarget target, bool ctrl, bool filterActive)
    {
        var source = payload.Source;
        var allPresentations = payload.RowKinds is { Count: > 0 } kinds && kinds.All(k => k == PlaylistItemKind.PresentationReference);
        switch (target.Area)
        {
            case SidebarDropArea.ItemsList:
                return source != null && !filterActive ? new(SidebarDropOperation.Reorder, "Move here") : SidebarDropDecision.NotAllowed;

            case SidebarDropArea.ItemsPlaceholderRow:
                return source?.Kind == SidebarSourceKind.Playlist && allPresentations && payload.RowKinds!.Count == 1
                    ? new(SidebarDropOperation.Link, $"Link to {target.Name}")
                    : SidebarDropDecision.NotAllowed;

            case SidebarDropArea.OutlineLibrary when allPresentations && source != null:
                return RowsOnLibrary(source, target, ctrl);

            case SidebarDropArea.OutlinePlaylist when allPresentations && source != null:
                return source.Kind == SidebarSourceKind.Playlist && string.Equals(source.Id, target.Id, StringComparison.OrdinalIgnoreCase)
                    ? SidebarDropDecision.NotAllowed
                    : new(SidebarDropOperation.Add, $"Add to {target.Name}");

            default:
                return SidebarDropDecision.NotAllowed;
        }
    }

    private static SidebarDropDecision RowsOnLibrary(SidebarSourceRef source, SidebarDropTarget target, bool ctrl)
    {
        if (source.Kind == SidebarSourceKind.Library)
        {
            if (string.Equals(source.Id, target.Id, StringComparison.OrdinalIgnoreCase))
                return SidebarDropDecision.NotAllowed;

            return ctrl
                ? new(SidebarDropOperation.Copy, $"Copy to {target.Name}")
                : new(SidebarDropOperation.Move, $"Move to {target.Name}");
        }

        // A playlist row only references a presentation, so dropping it on a library adds a reference.
        return new(SidebarDropOperation.Copy, $"Add to {target.Name}");
    }

    private static SidebarDropDecision EvaluateNode(SidebarDragPayload payload, SidebarDropTarget target, SidebarOutlineSnapshot outline)
    {
        if (payload.NodeKind is not { } kind || payload.NodeId is null)
            return SidebarDropDecision.NotAllowed;

        if (kind == SidebarOutlineNodeKind.Library)
        {
            var onLibrary = target.Area == SidebarDropArea.OutlineLibrary && target.Position != SidebarDropPosition.Into
                && !string.Equals(target.Id, payload.NodeId, StringComparison.OrdinalIgnoreCase);
            return onLibrary ? new(SidebarDropOperation.Reorder, "Move here") : SidebarDropDecision.NotAllowed;
        }

        if (target.Area == SidebarDropArea.OutlineFolder && target.Position == SidebarDropPosition.Into)
        {
            if (kind == SidebarOutlineNodeKind.Folder && SidebarOutlineQueries.IsSelfOrDescendant(outline, payload.NodeId, target.Id))
                return SidebarDropDecision.NotAllowed;

            return new(SidebarDropOperation.Move, $"Move to {target.Name}");
        }

        var onPlaylistTree = target.Area is SidebarDropArea.OutlineFolder or SidebarDropArea.OutlinePlaylist
            && target.Position != SidebarDropPosition.Into;
        if (!onPlaylistTree || string.Equals(target.Id, payload.NodeId, StringComparison.OrdinalIgnoreCase))
            return SidebarDropDecision.NotAllowed;

        if (kind == SidebarOutlineNodeKind.Folder && SidebarOutlineQueries.IsSelfOrDescendant(outline, payload.NodeId, target.Id))
            return SidebarDropDecision.NotAllowed;

        return new(SidebarDropOperation.Reorder, "Move here");
    }

    private static SidebarDropDecision EvaluateFiles(SidebarDragPayload payload, SidebarDropTarget target, SidebarSourceRef? activeSource)
    {
        if (!payload.HasPresentationFiles && !payload.HasMediaFiles)
            return SidebarDropDecision.NotAllowed;

        switch (target.Area)
        {
            case SidebarDropArea.OutlineLibrary when payload.HasPresentationFiles && !payload.HasMediaFiles:
                return new(SidebarDropOperation.Import, $"Import into {target.Name}");

            case SidebarDropArea.OutlinePlaylist when payload.HasPresentationFiles && !payload.HasMediaFiles:
                return new(SidebarDropOperation.Import, $"Import into {target.Name}");

            case SidebarDropArea.ItemsList when activeSource?.Kind == SidebarSourceKind.Library && payload.HasPresentationFiles && !payload.HasMediaFiles:
                return new(SidebarDropOperation.Import, "Import here");

            case SidebarDropArea.ItemsList when activeSource?.Kind == SidebarSourceKind.Playlist:
                return new(SidebarDropOperation.Import, payload.HasMediaFiles ? "Add media here" : "Import here");

            default:
                return SidebarDropDecision.NotAllowed;
        }
    }
}
