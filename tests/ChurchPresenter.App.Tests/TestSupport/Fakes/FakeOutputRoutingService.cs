using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Output;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IOutputRoutingService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeOutputRoutingService : IOutputRoutingService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public IReadOnlyList<OutputFeedDefinition> Feeds { get; set; } = [];

    public IReadOnlyList<OutputLookDefinition> Looks { get; set; } = [];

    public string ActiveLookId { get; set; } = default!;

    public OutputLookDefinition ActiveLook { get; set; } = default!;

    public event EventHandler? Changed;

    /// <summary>Raises <see cref="Changed"/>.</summary>
    public void RaiseChanged(object? sender, EventArgs e) => Changed?.Invoke(sender, e);

    public Func<string, OutputLayerKind, bool>? RoutesLayerHandler { get; set; }

    public List<(string FeedId, OutputLayerKind LayerKind)> RoutesLayerCalls { get; } = [];

    public bool RoutesLayer(string feedId, OutputLayerKind layerKind)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(RoutesLayer));
            RoutesLayerCalls.Add((feedId, layerKind));
        }

        return RoutesLayerHandler is { } handler ? handler(feedId, layerKind) : default;
    }

    public Func<string, CancellationToken, Task>? SetActiveLookAsyncHandler { get; set; }

    public List<(string LookId, CancellationToken CancellationToken)> SetActiveLookAsyncCalls { get; } = [];

    public Task SetActiveLookAsync(string lookId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetActiveLookAsync));
            SetActiveLookAsyncCalls.Add((lookId, cancellationToken));
        }

        return SetActiveLookAsyncHandler is { } handler ? handler(lookId, cancellationToken) : Task.CompletedTask;
    }

    public Func<string, OutputLayerKind, bool, CancellationToken, Task>? SetLayerRoutingAsyncHandler { get; set; }

    public List<(string FeedId, OutputLayerKind LayerKind, bool Enabled, CancellationToken CancellationToken)> SetLayerRoutingAsyncCalls { get; } = [];

    public Task SetLayerRoutingAsync(string feedId, OutputLayerKind layerKind, bool enabled, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetLayerRoutingAsync));
            SetLayerRoutingAsyncCalls.Add((feedId, layerKind, enabled, cancellationToken));
        }

        return SetLayerRoutingAsyncHandler is { } handler ? handler(feedId, layerKind, enabled, cancellationToken) : Task.CompletedTask;
    }

    public Func<IEnumerable<OutputLookFeedRouting>, CancellationToken, Task>? SetRoutesAsyncHandler { get; set; }

    public List<(IEnumerable<OutputLookFeedRouting> Routes, CancellationToken CancellationToken)> SetRoutesAsyncCalls { get; } = [];

    public Task SetRoutesAsync(IEnumerable<OutputLookFeedRouting> routes, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetRoutesAsync));
            SetRoutesAsyncCalls.Add((routes, cancellationToken));
        }

        return SetRoutesAsyncHandler is { } handler ? handler(routes, cancellationToken) : Task.CompletedTask;
    }

    public Func<IEnumerable<OutputLookClearGroupDefinition>, CancellationToken, Task>? SetClearGroupsAsyncHandler { get; set; }

    public List<(IEnumerable<OutputLookClearGroupDefinition> ClearGroups, CancellationToken CancellationToken)> SetClearGroupsAsyncCalls { get; } = [];

    public Task SetClearGroupsAsync(IEnumerable<OutputLookClearGroupDefinition> clearGroups, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetClearGroupsAsync));
            SetClearGroupsAsyncCalls.Add((clearGroups, cancellationToken));
        }

        return SetClearGroupsAsyncHandler is { } handler ? handler(clearGroups, cancellationToken) : Task.CompletedTask;
    }

    public Func<string?, string?, CancellationToken, Task<OutputLookDefinition>>? CreateLookAsyncHandler { get; set; }

    public Task<OutputLookDefinition> CreateLookAsync(string? name, string? copyFromLookId = null, CancellationToken cancellationToken = default)
    {
        lock (_gate)
            Invocations.Add(nameof(CreateLookAsync));

        return CreateLookAsyncHandler is { } handler
            ? handler(name, copyFromLookId, cancellationToken)
            : Task.FromResult(new OutputLookDefinition { Id = "look-test", Name = name ?? "New look" });
    }

    public Func<string, string, CancellationToken, Task>? RenameLookAsyncHandler { get; set; }

    public Task RenameLookAsync(string lookId, string name, CancellationToken cancellationToken = default)
    {
        lock (_gate)
            Invocations.Add(nameof(RenameLookAsync));

        return RenameLookAsyncHandler is { } handler ? handler(lookId, name, cancellationToken) : Task.CompletedTask;
    }

    public Func<string, CancellationToken, Task>? DeleteLookAsyncHandler { get; set; }

    public Task DeleteLookAsync(string lookId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
            Invocations.Add(nameof(DeleteLookAsync));

        return DeleteLookAsyncHandler is { } handler ? handler(lookId, cancellationToken) : Task.CompletedTask;
    }

    public Func<string, IEnumerable<OutputLookFeedRouting>, CancellationToken, Task>? SetLookRoutesAsyncHandler { get; set; }

    public Task SetLookRoutesAsync(string lookId, IEnumerable<OutputLookFeedRouting> routes, CancellationToken cancellationToken = default)
    {
        lock (_gate)
            Invocations.Add(nameof(SetLookRoutesAsync));

        return SetLookRoutesAsyncHandler is { } handler ? handler(lookId, routes, cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            RoutesLayerCalls.Clear();
            SetActiveLookAsyncCalls.Clear();
            SetLayerRoutingAsyncCalls.Clear();
            SetRoutesAsyncCalls.Clear();
            SetClearGroupsAsyncCalls.Clear();
        }
    }
}
