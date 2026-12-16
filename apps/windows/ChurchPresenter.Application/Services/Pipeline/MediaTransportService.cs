using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.HostAdapter;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Media;

namespace ChurchPresenter.Services.Pipeline;

/// <summary>
/// Delegates media transport commands to the active pipeline media slot binding.
/// Ensures: the Media lane acts on one <see cref="LayerId"/> (the operator-selected live media layer, else the most recently taken live media-role layer),
/// and display, commands, and <c>SelectedTransportTarget</c> all read that layer; the Audio and Announcements lanes keep their built-in layers.
/// Never changes the Look, clears a layer, or changes the slide selection.
/// Gap: C102 (target: Play, Pause, Seek, Restart, and marker jump are <c>LiveCommand</c> values through <c>ICueDispatcher</c>).
/// </summary>
public sealed class MediaTransportService(CuePipelineRuntime runtime) : IMediaTransportService
{
    private const int DefaultSeekSeconds = 5;
    private readonly CuePipelineRuntime _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
    private double? _scrubPositionSeconds;
    private LayerId? _selectedMediaLayer;

    /// <inheritdoc />
    public string? SelectedTransportTarget =>
        Read(MediaPlaybackTarget.MediaFiles) is { ActiveLayer: not null } read ? read.LaneBindings.FirstOrDefault()?.PlayerId : null;

    /// <inheritdoc />
    public LayerId? SelectedMediaLayer
    {
        get => _selectedMediaLayer;
        set
        {
            if (_selectedMediaLayer == value)
                return;

            _selectedMediaLayer = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <inheritdoc />
    public LayerId? ActiveMediaLayer => Read(MediaPlaybackTarget.MediaFiles).ActiveLayer;

    /// <inheritdoc />
    public IReadOnlyList<LiveMediaLayerOption> LiveMediaLayers => GetSnapshot(MediaPlaybackTarget.MediaFiles).LiveMediaLayers;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public event EventHandler<MediaPlayNextRequestedEventArgs>? MediaPlayNextRequested
    {
        add => _runtime.MediaPlayNextRequested += value;
        remove => _runtime.MediaPlayNextRequested -= value;
    }

    /// <inheritdoc />
    public TransportDisplaySnapshot GetDisplay(MediaPlaybackTarget target) => BuildDisplay(Read(target), target);

    /// <inheritdoc />
    public TransportSnapshot GetSnapshot(MediaPlaybackTarget target)
    {
        CuePipelineRuntime.TransportRead read = Read(target);
        return new TransportSnapshot(BuildDisplay(read, target), BuildOptions(read));
    }

    /// <inheritdoc />
    public Task PlayAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<IMediaSlotBinding> bindings = GetBindings(target);
        return bindings.Count == 0
            ? Task.CompletedTask
            : Task.WhenAll(bindings.Select(binding => binding.PlayAsync(cancellationToken)));
    }

    /// <inheritdoc />
    public Task PauseAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<IMediaSlotBinding> bindings = GetBindings(target);
        return bindings.Count == 0
            ? Task.CompletedTask
            : Task.WhenAll(bindings.Select(binding => binding.PauseAsync(cancellationToken)));
    }

    /// <inheritdoc />
    public async Task SeekForwardAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<IMediaSlotBinding> bindings = GetBindings(target);
        if (bindings.Count == 0)
            return;

        await Task.WhenAll(bindings.Select(binding =>
        {
            TimeSpan next = binding.Position + TimeSpan.FromSeconds(DefaultSeekSeconds);
            if (binding.Duration.HasValue)
                next = next > binding.Duration.Value ? binding.Duration.Value : next;

            return binding.SeekAsync(next, cancellationToken);
        })).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SeekBackwardAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<IMediaSlotBinding> bindings = GetBindings(target);
        if (bindings.Count == 0)
            return;

        await Task.WhenAll(bindings.Select(binding =>
        {
            TimeSpan next = binding.Position - TimeSpan.FromSeconds(DefaultSeekSeconds);
            if (next < TimeSpan.Zero)
                next = TimeSpan.Zero;

            return binding.SeekAsync(next, cancellationToken);
        })).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task RestartAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<IMediaSlotBinding> bindings = GetBindings(target);
        return bindings.Count == 0
            ? Task.CompletedTask
            : Task.WhenAll(bindings.Select(binding => binding.RestartAsync(cancellationToken)));
    }

    /// <inheritdoc />
    public void BeginScrub(MediaPlaybackTarget target)
    {
        IMediaSlotBinding? binding = GetPrimaryBinding(target);
        _scrubPositionSeconds = binding?.Position.TotalSeconds ?? 0;
    }

    /// <inheritdoc />
    public void UpdateScrub(double positionSeconds)
    {
        _scrubPositionSeconds = Math.Max(0, positionSeconds);
    }

    /// <inheritdoc />
    public Task CommitScrubAsync(MediaPlaybackTarget target, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<IMediaSlotBinding> bindings = GetBindings(target);
        if (bindings.Count == 0 || !_scrubPositionSeconds.HasValue)
            return Task.CompletedTask;

        TimeSpan position = TimeSpan.FromSeconds(_scrubPositionSeconds.Value);
        _scrubPositionSeconds = null;
        return Task.WhenAll(bindings.Select(binding => binding.SeekAsync(position, cancellationToken)));
    }

    private IMediaSlotBinding? GetPrimaryBinding(MediaPlaybackTarget target) =>
        Read(target).LaneBindings.FirstOrDefault();

    private IReadOnlyList<IMediaSlotBinding> GetBindings(MediaPlaybackTarget target) =>
        Read(target).LaneBindings;

    // One read for one tick. A chosen layer that is no longer live is forgotten, so the lane follows the most recent live layer again.
    private CuePipelineRuntime.TransportRead Read(MediaPlaybackTarget target)
    {
        CuePipelineRuntime.TransportRead read = _runtime.ReadTransport(_selectedMediaLayer, FixedLane(target));
        if (_selectedMediaLayer is { } chosen && read.LiveMediaLayers.All(item => item.Layer != chosen))
            _selectedMediaLayer = null;

        return read;
    }

    // The Audio and Announcements lanes keep their built-in layers; the Media lane follows the active media layer (built-in or custom).
    private static LayerId? FixedLane(MediaPlaybackTarget target) => target switch
    {
        MediaPlaybackTarget.AudioFiles => BuiltInLayerIds.For(OutputLayerKind.Audio),
        MediaPlaybackTarget.Announcements => BuiltInLayerIds.For(OutputLayerKind.Announcements),
        _ => null,
    };

    private static LiveMediaLayerOption[] BuildOptions(CuePipelineRuntime.TransportRead read) =>
        read.LiveMediaLayers
            .Select(item => new LiveMediaLayerOption(
                item.Layer,
                read.Stack.Find(item.Layer)?.Name ?? item.Layer.Value,
                item.State.Payload is { } payload ? ResolvePayloadDisplayName(payload, MediaPlaybackTarget.MediaFiles) : string.Empty,
                item.Layer == read.ActiveLayer))
            .ToArray();

    private static TransportDisplaySnapshot BuildDisplay(CuePipelineRuntime.TransportRead read, MediaPlaybackTarget target)
    {
        LayerState? layerState = read.LaneState;
        if (layerState is not { Payload: not null }
            || !layerState.IsVisible
            || layerState.IsSuppressed
            || layerState.IsCleared)
        {
            return new TransportDisplaySnapshot
            {
                HasActiveCue = false,
                IsEnabled = false,
                Name = string.Empty,
            };
        }

        return BuildDisplay(read.LaneBindings.FirstOrDefault(), ResolvePayloadDisplayName(layerState.Payload, target), hasActiveCue: true);
    }

    private static TransportDisplaySnapshot BuildDisplay(IMediaSlotBinding? binding, string displayName, bool hasActiveCue)
    {
        if (binding == null)
        {
            return new TransportDisplaySnapshot
            {
                HasActiveCue = hasActiveCue,
                IsEnabled = false,
                Name = displayName,
            };
        }

        double positionSeconds = binding.Position.TotalSeconds;
        double? durationSeconds = binding.Duration?.TotalSeconds;
        TransportDisplaySnapshot display = new()
        {
            HasActiveCue = hasActiveCue,
            IsEnabled = true,
            Name = displayName,
            PositionSeconds = positionSeconds,
            DurationSeconds = durationSeconds,
            PositionLabel = FormatTime(positionSeconds),
            DurationLabel = durationSeconds.HasValue ? FormatTime(durationSeconds.Value) : "0:00",
            IsPlaying = binding.IsPlaying,
        };

        return display;
    }

    private static string ResolvePayloadDisplayName(RenderPayloadDescriptor payload, MediaPlaybackTarget target)
    {
        return payload.Detail switch
        {
            MediaRenderPayload media => FirstNonWhiteSpace(
                media.Media.DisplayName,
                FileNameWithoutExtension(media.Media.ResolvedSourcePath),
                FileNameWithoutExtension(media.Media.MediaId),
                FileNameWithoutExtension(payload.DisplayName),
                payload.DisplayName,
                payload.Id),
            PresentationRenderPayload presentation => FirstNonWhiteSpace(
                FileNameWithoutExtension(presentation.PresentationPath),
                payload.DisplayName,
                presentation.SlideId,
                target == MediaPlaybackTarget.Announcements ? "Announcement" : "Presentation"),
            _ => FirstNonWhiteSpace(
                FileNameWithoutExtension(payload.SourceReference),
                FileNameWithoutExtension(payload.DisplayName),
                payload.DisplayName,
                payload.Id),
        };
    }

    private static string? FileNameWithoutExtension(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string fileName = Path.GetFileNameWithoutExtension(value);
        return string.IsNullOrWhiteSpace(fileName) ? null : fileName;
    }

    private static string FirstNonWhiteSpace(params string?[] values) =>
        values.FirstOrDefault(static value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;

    private static string FormatTime(double totalSeconds)
    {
        int seconds = Math.Max(0, (int)Math.Floor(totalSeconds));
        int minutes = seconds / 60;
        seconds %= 60;
        return $"{minutes}:{seconds:00}";
    }
}
