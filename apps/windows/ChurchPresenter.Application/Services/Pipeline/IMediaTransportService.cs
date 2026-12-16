namespace ChurchPresenter.Services.Pipeline;

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Media;

/// <summary>
/// Transport display snapshot for the selected playback target.
/// </summary>
public sealed record TransportDisplaySnapshot
{
    /// <summary>Whether the selected playback target has a live cue in the show.</summary>
    public bool HasActiveCue { get; init; }

    /// <summary>Whether transport controls should be enabled.</summary>
    public bool IsEnabled { get; init; }

    /// <summary>Media display name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Current playback position label.</summary>
    public string PositionLabel { get; init; } = "0:00";

    /// <summary>Duration label.</summary>
    public string DurationLabel { get; init; } = "0:00";

    /// <summary>Current position in seconds.</summary>
    public double PositionSeconds { get; init; }

    /// <summary>Duration in seconds when known.</summary>
    public double? DurationSeconds { get; init; }

    /// <summary>Whether media is currently playing.</summary>
    public bool IsPlaying { get; init; }
}

/// <summary>One live media layer the transport can control.</summary>
/// <param name="Layer">The layer id.</param>
/// <param name="LayerName">The layer name in the stack.</param>
/// <param name="CueName">The name of the media that is live on the layer.</param>
/// <param name="IsActive">True when this is the layer the transport commands act on.</param>
public sealed record LiveMediaLayerOption(LayerId Layer, string LayerName, string CueName, bool IsActive);

/// <summary>The display and the live media layers of one transport read.</summary>
/// <param name="Display">The display of the requested lane.</param>
/// <param name="LiveMediaLayers">The live playable media layers, the most recently taken first.</param>
public sealed record TransportSnapshot(TransportDisplaySnapshot Display, IReadOnlyList<LiveMediaLayerOption> LiveMediaLayers);

/// <summary>
/// Operator transport controls for playback targets in the live show.
/// </summary>
public interface IMediaTransportService : IMediaPlayNextSource
{
    /// <summary>Player id of the media layer the transport acts on, or null when no media layer is live.</summary>
    string? SelectedTransportTarget { get; }

    /// <summary>
    /// The media layer the operator chose for the Media lane, or null to follow the most recently taken live media layer.
    /// Ensures: a chosen layer that is no longer live is ignored until it is live again.
    /// </summary>
    LayerId? SelectedMediaLayer { get; set; }

    /// <summary>
    /// The media layer that display and commands of the Media lane use: <see cref="SelectedMediaLayer"/> when it is live, else the most recently taken live media-role layer, else null.
    /// <see cref="SelectedTransportTarget"/>, <see cref="GetDisplay"/>, and every command read this one layer.
    /// </summary>
    LayerId? ActiveMediaLayer { get; }

    /// <summary>The live media layers, the most recently taken first, for a transport picker. Built-in and custom layers both appear.</summary>
    IReadOnlyList<LiveMediaLayerOption> LiveMediaLayers { get; }

    /// <summary>Raised when transport display state may have changed.</summary>
    event EventHandler? Changed;

    /// <summary>Current transport display snapshot for the requested target.</summary>
    TransportDisplaySnapshot GetDisplay(MediaPlaybackTarget target);

    /// <summary>The display and the picker list of one moment, read once. A host that refreshes on a timer calls this once for each tick.</summary>
    TransportSnapshot GetSnapshot(MediaPlaybackTarget target);

    /// <summary>Starts playback on the selected target binding.</summary>
    Task PlayAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default);

    /// <summary>Pauses playback on the selected target binding.</summary>
    Task PauseAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default);

    /// <summary>Seeks forward by the configured interval.</summary>
    Task SeekForwardAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default);

    /// <summary>Seeks backward by the configured interval.</summary>
    Task SeekBackwardAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default);

    /// <summary>Restarts playback from the beginning.</summary>
    Task RestartAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default);

    /// <summary>Begins a scrub gesture.</summary>
    void BeginScrub(MediaPlaybackTarget target);

    /// <summary>Updates scrub position in seconds.</summary>
    void UpdateScrub(double positionSeconds);

    /// <summary>Commits the scrub position to the selected media binding.</summary>
    Task CommitScrubAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default);
}
