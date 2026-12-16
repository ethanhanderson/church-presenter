using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.Services.Show.Take;

/// <summary>
/// The live slide-destination override: the layer that slide takes use when neither the take nor the presentation names one
/// (I153). Set by the <c>setSlideDestination</c> macro action. Session state only (See I169).
/// Ensures: in memory only; never written to a document, Show.json, or any configuration (I167); empty at startup; process exit loses it.
/// Ensures: thread-safe; <see cref="Changed"/> is raised once after each call that alters <see cref="Current"/>, outside any lock; a call
/// that leaves the value as it was raises nothing.
/// Ensures: the host end-live path clears it: <c>ShowViewModel.ClearDeletedPresentationAsync</c> calls <see cref="Clear"/> after
/// <c>IMacroAutomationService.CancelAll()</c> and before <c>ICueDispatcher.EndLiveAsync</c>. An operator Clear All does not clear it.
/// Ensures: read only by <c>IPresentationTakeService</c> (the take port) and the macro handler that sets it; layer existence is the
/// caller's check (the handler checks it through <c>IMacroReferenceCatalog</c> before <see cref="Set"/>).
/// </summary>
public interface ISlideDestinationOverride
{
    /// <summary>Raised after <see cref="Current"/> changes.</summary>
    event EventHandler? Changed;

    /// <summary>The override layer, or null when none is set.</summary>
    LayerId? Current { get; }

    /// <summary>Sets the override. Ensures: later takes that name no layer and whose presentation stores none use <paramref name="layer"/>; a slide already live does not move.</summary>
    void Set(LayerId layer);

    /// <summary>Removes the override. Ensures: <see cref="Current"/> is null; later takes fall through to the default slide layer.</summary>
    void Clear();
}

/// <summary>The in-memory <see cref="ISlideDestinationOverride"/>. One instance per process (singleton, in DI).</summary>
public sealed class SlideDestinationOverride : ISlideDestinationOverride
{
    private readonly Lock _gate = new();
    private LayerId? _current;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public LayerId? Current
    {
        get
        {
            lock (_gate)
                return _current;
        }
    }

    /// <inheritdoc />
    public void Set(LayerId layer) => Replace(layer);

    /// <inheritdoc />
    public void Clear() => Replace(null);

    // The event is raised outside the lock, so a handler can read Current or call Set without a deadlock.
    private void Replace(LayerId? value)
    {
        lock (_gate)
        {
            if (_current == value)
                return;

            _current = value;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
