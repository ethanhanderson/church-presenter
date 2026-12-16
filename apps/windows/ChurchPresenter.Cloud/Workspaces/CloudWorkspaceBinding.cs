using ChurchPresenter.Models.Settings;

namespace ChurchPresenter.Cloud.Workspaces;

/// <summary>
/// Binds one content root on this PC to one cloud workspace. Stored under MachineState, never in the content root.
/// </summary>
/// <remarks>Ensures: never travels in a package or a sync (I66, I134); holds no token (I136). Gap: C713.</remarks>
[Portability(PortabilityClass.MachineBinding)]
public sealed record CloudWorkspaceBinding(string ContentRootPath, Guid WorkspaceId, string WorkspaceName, DateTimeOffset BoundAt);
