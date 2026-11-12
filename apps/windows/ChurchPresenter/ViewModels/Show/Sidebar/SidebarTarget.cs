namespace ChurchPresenter.ViewModels;

/// <summary>An id and display name for a submenu target such as a playlist, library, or template.</summary>
public sealed record SidebarTarget(string Id, string Name);

/// <summary>Why the items pane shows hint text instead of rows (LIB-058, LIB-073).</summary>
public enum SidebarEmptyState
{
    None,
    NoSource,
    SelectPlaylist,
    EmptyLibrary,
    EmptyPlaylist,
    NoFilterMatch,
}
