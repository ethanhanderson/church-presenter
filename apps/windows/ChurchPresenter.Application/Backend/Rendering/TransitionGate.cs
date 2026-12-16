#nullable enable

namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Tells a finished crossfade whether it is still the transition of its slot. A slot has a front and a back sprite and at most one transition between them.
/// A take that lands while an earlier crossfade still runs must first settle that crossfade (<see cref="Settle"/>); the old crossfade's completion then finds its token stale and does nothing.
/// Without it, two completions swap front and back twice and fade out the sprite that shows the new slide, so the slot stays frozen on an old slide (C738).
/// Requires: the caller serializes calls (the UI thread).
/// Ensures: <see cref="IsCurrent"/> is true only for the token of the latest <see cref="Begin"/> that no <see cref="Settle"/> or <see cref="Reset"/> followed.
/// </summary>
public sealed class TransitionGate
{
    private int _generation;
    private bool _running;

    /// <summary>Gets whether a transition began and was neither completed nor settled.</summary>
    public bool IsRunning => _running;

    /// <summary>Starts a transition and returns its token. An earlier running transition becomes stale.</summary>
    public int Begin()
    {
        _running = true;
        return ++_generation;
    }

    /// <summary>Gets whether <paramref name="token"/> is the running transition.</summary>
    public bool IsCurrent(int token) => _running && token == _generation;

    /// <summary>Marks the running transition done. Returns false (and changes nothing) when the token is stale.</summary>
    public bool Complete(int token)
    {
        if (!IsCurrent(token))
            return false;

        _running = false;
        return true;
    }

    /// <summary>Ends a running transition at once. Returns true when one was running; its completion is now stale.</summary>
    public bool Settle()
    {
        if (!_running)
            return false;

        _running = false;
        _generation++;
        return true;
    }

    /// <summary>Drops any running transition (the slot was cleared or removed).</summary>
    public void Reset() => Settle();
}
