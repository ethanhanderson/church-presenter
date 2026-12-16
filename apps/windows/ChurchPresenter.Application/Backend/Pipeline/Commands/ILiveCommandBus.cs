using ChurchPresenter.Backend.Commands;

namespace ChurchPresenter.Backend.Pipeline.Commands;

/// <summary>
/// Serializes live commands through a single-consumer channel.
/// Ensures: commands reach the one executor in arrival order, one at a time; no coalescing. See I28.
/// Ensures (target): bounded capacity; the bus stamps <c>Sequence</c> and <c>EnqueueTimestamp</c>; when full,
/// Remote/network/device producers get a nack (<c>BusBackpressure</c>) and the UI thread never blocks.
/// Gap: C106 (unbounded; no production producer calls <see cref="EnqueueAsync"/>; the runtime lock serializes instead).
/// </summary>
public interface ILiveCommandBus
{
    /// <summary>Enqueues a live command for serialized execution.</summary>
    ValueTask EnqueueAsync(LiveCommand command, CancellationToken cancellationToken = default);

    /// <summary>Starts the background consumer loop.</summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Raised after each command has been processed by the consumer.</summary>
    event Action<LiveCommand>? CommandProcessed;
}
