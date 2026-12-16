namespace ChurchPresenter.Features.Show.Sidebar;

/// <summary>A slide size offered by the Resize menu: a configured screen or a common size.</summary>
public sealed record SidebarSizeChoice(string Label, int Width, int Height);

/// <summary>
/// Outcome of a presentation-level UI flow. The ids tell the sidebar what to select afterwards.
/// Ensures: a success carries no text, because a confirmation never opens the sidebar notice. <see cref="Alert"/> is set
/// only when part of the flow failed and the operator must act (I175).
/// </summary>
public sealed record SidebarHostResult(
    string? LibraryId = null,
    string? PlaylistId = null,
    string? PresentationPath = null,
    OperatorAlert? Alert = null);

/// <summary>
/// Presentation-level flows that need WinUI or document services: create, import, export, info, resize, and
/// navigation to the Editor. The implementation lives outside the sidebar folders so the sidebar view models stay free
/// of catalog writes (invariant I4). Every method returns null when the operator cancels.
/// </summary>
public interface ISidebarPresentationHost
{
    /// <summary>The current layer stack. The Destination menu lists its Slide layers each time it opens (I153).</summary>
    ChurchPresenter.Backend.Layers.LayerStackDefinition LayerStack { get; }

    Task<SidebarHostResult?> CreatePresentationAsync(string? libraryId, string? playlistId, CancellationToken cancellationToken);

    Task<SidebarHostResult?> ImportPresentationsAsync(IReadOnlyList<string> paths, string? libraryId, string? playlistId, CancellationToken cancellationToken);

    Task<SidebarHostResult?> ImportLibraryFolderAsync(CancellationToken cancellationToken);

    Task<SidebarHostResult?> ImportLibraryPackageAsync(CancellationToken cancellationToken);

    Task<SidebarHostResult?> ImportPlaylistPackageAsync(CancellationToken cancellationToken);

    Task<SidebarHostResult?> ExportLibraryAsync(string libraryId, string name, CancellationToken cancellationToken);

    Task<SidebarHostResult?> ExportPlaylistAsync(string playlistId, string name, CancellationToken cancellationToken);

    /// <summary>Opens the shared presentation info dialog (LIB-051). Returns true when the operator saved changes.</summary>
    Task<bool> ShowPresentationInfoAsync(string presentationPath, CancellationToken cancellationToken);

    /// <summary>Configured screen sizes first, then common sizes (LIB-070 Resize).</summary>
    IReadOnlyList<SidebarSizeChoice> GetSizeChoices();

    /// <summary>Asks for a custom size, starting from the presentation's current size.</summary>
    Task<SidebarSizeChoice?> PromptCustomSizeAsync(string presentationPath, CancellationToken cancellationToken);

    Task<SidebarHostResult?> ExportImagesAsync(string presentationPath, string title, CancellationToken cancellationToken);

    void OpenFileLocation(string path);

    void OpenInEditor();

    void OpenInReflow();
}
