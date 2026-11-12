using ChurchPresenter.Features.Show.Sidebar;
using ChurchPresenter.Models.Show.Sidebar;

using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

// Create menu (LIB-056). A new library, playlist, or folder appears in inline rename with a unique default name.
public sealed partial class SourceOutlineViewModel
{
    [RelayCommand]
    private async Task NewLibraryAsync()
    {
        var result = await _runner.RunAsync(() => _commands.CreateLibraryAsync(null, default), "Could not create the library").ConfigureAwait(true);
        StartRename(OutlineNodeKind.Library, result);
    }

    [RelayCommand]
    private async Task NewPresentationAsync()
    {
        await _runner.GuardAndRefreshAsync(async () =>
        {
            var active = ActiveNode;
            var libraryId = active?.Kind == OutlineNodeKind.Library ? active.Id : null;
            var playlistId = active?.Kind == OutlineNodeKind.Playlist ? active.Id : null;
            var result = await _host.CreatePresentationAsync(libraryId, playlistId, default).ConfigureAwait(true);
            if (result != null)
                HostResultApplied?.Invoke(result);
        }, "Could not create the presentation").ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task NewPlaylistAsync(OutlineNodeViewModel? context)
    {
        var folderId = ResolveParentFolder(context);
        var result = await _runner.RunAsync(() => _commands.CreatePlaylistAsync(folderId, null, default), "Could not create the playlist").ConfigureAwait(true);
        StartRename(OutlineNodeKind.Playlist, result);
    }

    [RelayCommand]
    private async Task NewPlaylistFromTemplateAsync(SidebarTarget? template)
    {
        if (template == null)
            return;

        var folderId = ResolveParentFolder(ActiveNode);
        var result = await _runner.RunAsync(
            () => _commands.CreatePlaylistFromTemplateAsync(template.Id, folderId, null, default),
            "Could not create the playlist from the template").ConfigureAwait(true);
        StartRename(OutlineNodeKind.Playlist, result);
    }

    [RelayCommand]
    private async Task NewFolderAsync(OutlineNodeViewModel? context)
    {
        var parentId = ResolveParentFolder(context);
        var result = await _runner.RunAsync(() => _commands.CreateFolderAsync(parentId, null, default), "Could not create the folder").ConfigureAwait(true);
        StartRename(OutlineNodeKind.Folder, result);
        if (result != null && parentId != null && FindNode(OutlineNodeKind.Folder, parentId) is { } parent)
            parent.IsExpanded = true;
    }

    [RelayCommand]
    private Task ImportLibraryFolderAsync() => RunHostFlowAsync(() => _host.ImportLibraryFolderAsync(default), "Could not import the folder");

    [RelayCommand]
    private Task ImportLibraryPackageAsync() => RunHostFlowAsync(() => _host.ImportLibraryPackageAsync(default), "Could not import the library package");

    [RelayCommand]
    private Task ImportPlaylistPackageAsync() => RunHostFlowAsync(() => _host.ImportPlaylistPackageAsync(default), "Could not import the playlist package");

    /// <summary>A new playlist or folder goes into the selected folder, or the folder of the selected playlist, else the root (LIB-056).</summary>
    private string? ResolveParentFolder(OutlineNodeViewModel? context) => context?.Kind switch
    {
        OutlineNodeKind.Folder => context.Id,
        OutlineNodeKind.Playlist => ParentFolderOf(context),
        _ => null,
    };

    private void StartRename(OutlineNodeKind kind, SidebarCommandResult? result)
    {
        if (result is not { AffectedIds.Count: > 0 })
            return;

        var node = FindNode(kind, result.AffectedIds[0]);
        if (node == null)
            return;

        if (node.ToSourceRef() is { Kind: not SidebarSourceKind.Folder } source)
            SourceRequested?.Invoke(source);

        BeginRename(node);
    }

    private async Task RunHostFlowAsync(Func<Task<SidebarHostResult?>> flow, string failureText)
    {
        await _runner.GuardAndRefreshAsync(async () =>
        {
            var result = await flow().ConfigureAwait(true);
            if (result != null)
                HostResultApplied?.Invoke(result);
        }, failureText).ConfigureAwait(true);
    }
}
