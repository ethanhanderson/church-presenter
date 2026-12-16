namespace ChurchPresenter.Cloud.Workspaces;

/// <summary>One content root known on this PC. <paramref name="Binding"/> is null for a plain local workspace.</summary>
public sealed record LocalWorkspaceSummary(string ContentRootPath, string Name, CloudWorkspaceBinding? Binding);
