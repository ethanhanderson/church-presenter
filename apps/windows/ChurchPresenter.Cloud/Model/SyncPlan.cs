namespace ChurchPresenter.Cloud.Model;

/// <summary>The output of <c>SyncPlanner.Plan</c>: ordered actions, no I/O done yet.</summary>
/// <remarks>Ensures: ordered by path (ordinal); each path appears in at most one action.</remarks>
public sealed record SyncPlan(IReadOnlyList<SyncAction> Actions);
