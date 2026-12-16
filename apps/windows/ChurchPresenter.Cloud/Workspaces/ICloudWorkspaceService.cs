using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Workspaces;

/// <summary>Convert, join, leave, and delete: the migration between local and cloud. Not registered in DI. Gap: C713.</summary>
/// <remarks>Ensures: no step deletes a local file; every transfer reports progress and can be cancelled without data loss (I138, I140).</remarks>
public interface ICloudWorkspaceService
{
    /// <summary>Uploads the active content root as a new cloud workspace and binds the root to it.</summary>
    /// <remarks>Requires: signed in. Ensures: the local root is the baseline after the upload; a cancel leaves the root unbound.</remarks>
    Task<CloudWorkspaceBinding> ConvertActiveRootAsync(string name, IProgress<CloudTransferProgress> progress, CancellationToken cancellationToken = default);

    /// <summary>Downloads a cloud workspace into a new local content root and binds it.</summary>
    /// <remarks>Requires: signed in; <paramref name="emptyTargetFolder"/> is empty or missing (else throws before any write).</remarks>
    Task<CloudWorkspaceBinding> JoinAsync(Guid workspaceId, string emptyTargetFolder, IProgress<CloudTransferProgress> progress, CancellationToken cancellationToken = default);

    /// <summary>Unbinds the active root. Ensures: local files stay and the root becomes a plain local workspace.</summary>
    Task LeaveAsync(CancellationToken cancellationToken = default);

    /// <summary>Deletes a cloud workspace.</summary>
    /// <remarks>Requires: caller is Owner or Admin (server check, I137). Ensures: a soft delete (blobs kept server side); every joined copy then finds its workspace missing from the list and becomes a plain local workspace (I141); no local file is removed.</remarks>
    Task DeleteAsync(Guid workspaceId, CancellationToken cancellationToken = default);
}
