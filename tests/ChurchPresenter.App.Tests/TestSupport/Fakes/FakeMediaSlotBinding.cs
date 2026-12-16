using ChurchPresenter.Backend.Pipeline.HostAdapter;

namespace ChurchPresenter.App.Tests.TestSupport;

/// <summary>A media player double that records transport calls and raises <see cref="PlaybackEnded"/> on request.</summary>
internal sealed class FakeMediaSlotBinding(LayerSlotId slotId, string playerId) : IMediaSlotBinding
{
    public LayerSlotId SlotId { get; } = slotId;

    public event EventHandler? StateChanged;

    public event EventHandler<MediaPlaybackEndedEventArgs>? PlaybackEnded;

    public string PlayerId { get; } = playerId;

    public bool IsReady { get; private set; } = true;

    public bool IsPlaying { get; private set; } = true;

    public TimeSpan Position { get; set; }

    public TimeSpan? Duration { get; } = TimeSpan.FromSeconds(60);

    public double LoopGapMs => 0;

    public int PlayCount { get; private set; }

    public int PauseCount { get; private set; }

    public int SubscriberCount => PlaybackEnded?.GetInvocationList().Length ?? 0;

    /// <summary>Raises the end of the media at <paramref name="sourcePath"/>, like a player that reached the last frame.</summary>
    public void RaisePlaybackEnded(string? sourcePath, long? takeId = null) => PlaybackEnded?.Invoke(this, new MediaPlaybackEndedEventArgs(sourcePath, takeId));

    public Task PlayAsync(CancellationToken cancellationToken = default)
    {
        IsPlaying = true;
        PlayCount++;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task PauseAsync(CancellationToken cancellationToken = default)
    {
        IsPlaying = false;
        PauseCount++;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default)
    {
        Position = position;
        return Task.CompletedTask;
    }

    public Task RestartAsync(CancellationToken cancellationToken = default)
    {
        Position = TimeSpan.Zero;
        IsPlaying = true;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
