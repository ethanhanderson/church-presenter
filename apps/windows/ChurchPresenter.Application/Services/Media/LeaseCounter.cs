#nullable enable

namespace ChurchPresenter.Services.Media;

/// <summary>
/// Counts the holders of one shared resource and never goes below zero (I159).
/// Requires: the caller serializes calls (the host calls it on the UI thread).
/// Ensures: <see cref="Count"/> is never negative; a release without a holder changes nothing and reports failure.
/// </summary>
public sealed class LeaseCounter
{
    /// <summary>Gets the number of holders.</summary>
    public int Count { get; private set; }

    /// <summary>Adds one holder.</summary>
    public void Acquire() => Count++;

    /// <summary>
    /// Removes one holder.
    /// Ensures: returns false and changes nothing when there is no holder; otherwise true, and
    /// <paramref name="isLast"/> is true when this release removed the last holder.
    /// </summary>
    public bool TryRelease(out bool isLast)
    {
        isLast = false;
        if (Count <= 0)
            return false;

        Count--;
        isLast = Count == 0;
        return true;
    }
}
