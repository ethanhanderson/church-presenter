using ChurchPresenter.Services.Content;

namespace ChurchPresenter.Cloud.Workspaces;

/// <summary>Removes the per-workspace MachineState folder (<c>Cloud/&lt;workspaceId&gt;/</c>) that holds <c>SyncState.json</c>.</summary>
/// <remarks>Ensures: touches only MachineState (I50, I134); a missing folder is not an error; never touches the content root.</remarks>
internal static class WorkspaceStateCleaner
{
    public static void Remove(IContentDirectoryService directories, Guid workspaceId)
    {
        var folder = Path.Combine(directories.GetMachineStateDirectory(), "Cloud", workspaceId.ToString("D"));
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover state file only forces a full re-plan on a later join.
        }
    }
}
