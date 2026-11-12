using ChurchPresenter.Backend.Content;

namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>Commands that can appear in an items-pane row menu (LIB-070).</summary>
public enum SidebarRowCommand
{
    ToggleHidden,
    AddTo,
    MoveTo,
    Arrangement,
    Destination,
    Edit,
    Resize,
    Reflow,
    Info,
    Copy,
    Paste,
    Duplicate,
    Rename,
    Delete,
    OpenLocation,
    ExportBundle,
    ExportImages,
    ShowInLibrary,
    Relink,
    EditUrl,
    ChangeColor,
    AddAction,
    RemoveAction,
    LinkPresentation,
}

/// <summary>
/// Which commands each row kind offers and in what order (LIB-070), plus the multi-selection intersection rule.
/// Pure data and logic, so the menu content is testable without WinUI.
/// </summary>
public static class SidebarRowMenuModel
{
    private static readonly SidebarRowCommand[] StreamCommands =
    {
        SidebarRowCommand.Rename, SidebarRowCommand.EditUrl, SidebarRowCommand.ToggleHidden, SidebarRowCommand.Copy,
        SidebarRowCommand.Paste, SidebarRowCommand.Duplicate, SidebarRowCommand.Delete,
    };

    private static readonly Dictionary<(bool InLibrary, PlaylistItemKind Kind), SidebarRowCommand[]> Table = new()
    {
        [(true, PlaylistItemKind.PresentationReference)] = new[]
        {
            SidebarRowCommand.AddTo, SidebarRowCommand.MoveTo, SidebarRowCommand.Arrangement, SidebarRowCommand.Destination,
            SidebarRowCommand.Edit, SidebarRowCommand.Resize, SidebarRowCommand.Reflow, SidebarRowCommand.Info,
            SidebarRowCommand.Copy, SidebarRowCommand.Paste, SidebarRowCommand.Duplicate, SidebarRowCommand.Rename,
            SidebarRowCommand.Delete, SidebarRowCommand.OpenLocation, SidebarRowCommand.ExportBundle, SidebarRowCommand.ExportImages,
        },
        [(false, PlaylistItemKind.PresentationReference)] = new[]
        {
            SidebarRowCommand.ToggleHidden, SidebarRowCommand.AddTo, SidebarRowCommand.Arrangement, SidebarRowCommand.Destination,
            SidebarRowCommand.Edit, SidebarRowCommand.Resize, SidebarRowCommand.Reflow, SidebarRowCommand.Info,
            SidebarRowCommand.Copy, SidebarRowCommand.Paste, SidebarRowCommand.Duplicate, SidebarRowCommand.Delete,
            SidebarRowCommand.ShowInLibrary, SidebarRowCommand.ExportBundle, SidebarRowCommand.ExportImages,
        },
        [(false, PlaylistItemKind.MediaReference)] = new[]
        {
            SidebarRowCommand.Rename, SidebarRowCommand.ToggleHidden, SidebarRowCommand.AddTo, SidebarRowCommand.OpenLocation,
            SidebarRowCommand.Copy, SidebarRowCommand.Paste, SidebarRowCommand.Duplicate, SidebarRowCommand.Delete,
            SidebarRowCommand.Relink,
        },
        [(false, PlaylistItemKind.VideoStream)] = StreamCommands,
        [(false, PlaylistItemKind.AudioStream)] = StreamCommands,
        [(false, PlaylistItemKind.Cue)] = new[]
        {
            SidebarRowCommand.Rename, SidebarRowCommand.ToggleHidden, SidebarRowCommand.AddAction, SidebarRowCommand.RemoveAction,
            SidebarRowCommand.Copy, SidebarRowCommand.Paste, SidebarRowCommand.Duplicate, SidebarRowCommand.Delete,
        },
        [(false, PlaylistItemKind.Header)] = new[]
        {
            SidebarRowCommand.ToggleHidden, SidebarRowCommand.ChangeColor, SidebarRowCommand.AddAction, SidebarRowCommand.RemoveAction,
            SidebarRowCommand.Copy, SidebarRowCommand.Paste, SidebarRowCommand.Duplicate, SidebarRowCommand.Rename,
            SidebarRowCommand.Delete,
        },
        [(false, PlaylistItemKind.Placeholder)] = new[]
        {
            SidebarRowCommand.Rename, SidebarRowCommand.LinkPresentation, SidebarRowCommand.Copy, SidebarRowCommand.Paste,
            SidebarRowCommand.Duplicate, SidebarRowCommand.Delete,
        },
    };

    /// <summary>Commands for one kind in order. Empty for a kind the sidebar does not support.</summary>
    public static IReadOnlyList<SidebarRowCommand> CommandsFor(bool inLibrary, PlaylistItemKind kind) =>
        Table.TryGetValue((inLibrary, kind), out var list) ? list : Array.Empty<SidebarRowCommand>();

    /// <summary>
    /// Commands valid for every selected row, in the order of the first row (LIB-070).
    /// Empty when no row is selected or one row kind has no menu.
    /// </summary>
    public static IReadOnlyList<SidebarRowCommand> CommonCommands(bool inLibrary, IReadOnlyList<PlaylistItemKind> kinds)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        if (kinds.Count == 0)
            return Array.Empty<SidebarRowCommand>();

        var lists = kinds.Select(k => CommandsFor(inLibrary, k)).ToList();
        return lists[0].Where(c => lists.All(l => l.Contains(c))).ToList();
    }

    /// <summary>
    /// Commands that make sense for a single row only (they open a dialog or show one row's data).
    /// With several rows selected they stay in the menu but are disabled (LIB-070).
    /// </summary>
    public static bool IsSingleRowOnly(SidebarRowCommand command) => command is
        SidebarRowCommand.Rename or SidebarRowCommand.Info or SidebarRowCommand.Edit or SidebarRowCommand.Reflow
        or SidebarRowCommand.EditUrl or SidebarRowCommand.ChangeColor or SidebarRowCommand.AddAction
        or SidebarRowCommand.RemoveAction or SidebarRowCommand.LinkPresentation or SidebarRowCommand.Relink
        or SidebarRowCommand.OpenLocation or SidebarRowCommand.ShowInLibrary or SidebarRowCommand.Arrangement
        or SidebarRowCommand.ExportBundle or SidebarRowCommand.ExportImages;
}
