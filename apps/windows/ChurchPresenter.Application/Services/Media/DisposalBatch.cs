#nullable enable

namespace ChurchPresenter.Services.Media;

/// <summary>
/// Disposes a group of resources so one failure does not leave the rest alive (I159).
/// Ensures: every item passed to <see cref="DisposeAsync"/> or <see cref="Dispose"/> is disposed even when an earlier one throws;
/// <see cref="ThrowIfAny"/> throws one <see cref="AggregateException"/> holding every failure, or nothing when none failed.
/// </summary>
public sealed class DisposalBatch
{
    private List<Exception>? _errors;

    /// <summary>Gets the number of failures so far.</summary>
    public int ErrorCount => _errors?.Count ?? 0;

    /// <summary>Disposes one async item and records a failure instead of throwing.</summary>
    public async Task DisposeAsync(IAsyncDisposable? item)
    {
        if (item is null)
            return;

        try
        {
            await item.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            (_errors ??= []).Add(ex);
        }
    }

    /// <summary>Disposes one item and records a failure instead of throwing.</summary>
    public void Dispose(IDisposable? item)
    {
        if (item is null)
            return;

        try
        {
            item.Dispose();
        }
        catch (Exception ex)
        {
            (_errors ??= []).Add(ex);
        }
    }

    /// <summary>Throws an <see cref="AggregateException"/> when any disposal failed.</summary>
    public void ThrowIfAny()
    {
        if (_errors is { Count: > 0 })
            throw new AggregateException(_errors);
    }
}
