using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.TestSupport;

/// <summary>
/// In-memory <see cref="ILayerStackService"/>. It saves nothing. An edit sets <see cref="Current"/> and raises
/// <see cref="Changed"/> with the real <see cref="LayerStackDiff.Compute"/>, like the real service after a save.
/// </summary>
internal sealed class FakeLayerStackService : ILayerStackService
{
    public FakeLayerStackService(LayerStackDefinition? stack = null) =>
        Current = stack ?? LayerStackDefaults.CreateDefault();

    public LayerStackDefinition Current { get; private set; }

    public event EventHandler<LayerStackChangedEventArgs>? Changed;

    public LayerStackDiagnostic? Diagnostic { get; set; }

    public event EventHandler? DiagnosticChanged;

    public Task<LayerStackResult> ResetToDefaultAsync(CancellationToken ct = default)
    {
        LayerStackDefinition defaults = LayerStackDefaults.CreateDefault();
        LayerStackResult result = LayerStackDefinition.TryCreate(Current.Version + 1, defaults.VisualBottomToTop, defaults.Audio);
        Replace(result.Stack!);
        Diagnostic = null;
        DiagnosticChanged?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(result);
    }

    public Task<LayerStackResult> ApplyEditAsync(Func<LayerStackDefinition, LayerStackResult> edit, CancellationToken ct = default)
    {
        LayerStackResult result = edit(Current);
        if (result.IsSuccess)
            Replace(result.Stack!);

        return Task.FromResult(result);
    }

    public Task ReloadAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>Replaces the stack and raises <see cref="Changed"/>.</summary>
    public void Replace(LayerStackDefinition after)
    {
        LayerStackDefinition before = Current;
        Current = after;
        Changed?.Invoke(this, new LayerStackChangedEventArgs(before, after, LayerStackDiff.Compute(before, after)));
    }

    /// <summary>Sets <see cref="Current"/> without raising <see cref="Changed"/>. A test uses it to build a stale-handler race.</summary>
    public void SetCurrentSilently(LayerStackDefinition stack) => Current = stack;

    /// <summary>Raises <see cref="Changed"/> for a change that already happened, with the real diff.</summary>
    public void RaiseChanged(LayerStackDefinition before, LayerStackDefinition after) =>
        Changed?.Invoke(this, new LayerStackChangedEventArgs(before, after, LayerStackDiff.Compute(before, after)));
}
