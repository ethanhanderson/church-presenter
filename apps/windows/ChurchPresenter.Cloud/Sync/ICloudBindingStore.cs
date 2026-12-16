using ChurchPresenter.Cloud.Workspaces;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>Removes the machine-local <see cref="CloudWorkspaceBinding"/>. Internal; the workspace service owns the real store (C713).</summary>
internal interface ICloudBindingStore
{
    /// <summary>Removes the binding of a workspace that vanished.</summary>
    /// <remarks>Ensures: the content root and its files are untouched (I141); removing a missing binding is not an error.</remarks>
    Task RemoveAsync(CloudWorkspaceBinding binding, CancellationToken cancellationToken = default);
}
