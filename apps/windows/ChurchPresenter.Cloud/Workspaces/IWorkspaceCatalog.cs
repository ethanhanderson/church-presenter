using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Workspaces;

/// <summary>Lists local and cloud workspaces and switches the active content root.</summary>
public interface IWorkspaceCatalog
{
    /// <summary>Lists the content roots known on this PC. Ensures: works offline; reads only machine state.</summary>
    Task<IReadOnlyList<LocalWorkspaceSummary>> ListLocalAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists the cloud workspaces of the signed-in user. Requires: signed in.</summary>
    Task<IReadOnlyList<CloudWorkspaceSummary>> ListCloudAsync(CancellationToken cancellationToken = default);

    /// <summary>Makes another content root the active one.</summary>
    /// <remarks>
    /// Requires: the folder is a known content root.
    /// Ensures: stops sync of the old root and starts sync of the new one when it is bound; never replaces a live payload (I10, I140).
    /// </remarks>
    Task SwitchToAsync(string contentRootPath, CancellationToken cancellationToken = default);

    /// <summary>Forgets a plain local root in the switcher. No file is touched.</summary>
    /// <remarks>Requires: the root is not the active root and not bound (else throws InvalidOperationException).</remarks>
    Task ForgetLocalAsync(string contentRoot, CancellationToken cancellationToken = default);
}
