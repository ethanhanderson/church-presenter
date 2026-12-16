namespace ChurchPresenter.Services.Authoring;

/// <summary>What a timeline marker does when the playhead reaches it.</summary>
public enum TimelineMarkerKind
{
    TakeSlide,
    FireAction,
    CueMedia,
}

/// <summary>One marker on a presentation timeline.</summary>
/// <param name="Id">Stable marker id.</param>
/// <param name="AtMilliseconds">Offset from timeline start. Not negative.</param>
/// <param name="Kind">Command kind.</param>
/// <param name="TargetId">Slide id, action id, or media cue id.</param>
public sealed record TimelineMarker(string Id, long AtMilliseconds, TimelineMarkerKind Kind, string TargetId);

/// <summary>An authored or recorded schedule for one presentation (AUTH-053, AUTH-054, AUTH-072).</summary>
/// <param name="Id">Stable timeline id.</param>
/// <param name="PresentationId">Owning presentation.</param>
/// <param name="AudioMediaId">Optional audio or video asset the timeline follows.</param>
/// <param name="Markers">Markers in ascending <see cref="TimelineMarker.AtMilliseconds"/>.</param>
/// <param name="Loop">Restart at the end.</param>
public sealed record PresentationTimeline(
    string Id,
    string PresentationId,
    string? AudioMediaId,
    IReadOnlyList<TimelineMarker> Markers,
    bool Loop);

/// <summary>
/// Plays and records timelines (AUTH-053, AUTH-054, AUTH-072). Gap: C425 (not built; no implementation).
/// A timeline is a command scheduler, not a view timer: it never paints audience frames.
/// </summary>
public interface ITimelineService
{
    bool IsPlaying { get; }

    /// <summary>
    /// Ensures: each marker reached enqueues exactly one live command through <c>ICueDispatcher</c>, in marker order.
    /// Ensures: manual take and clear keep working while it plays (they are not blocked or undone).
    /// Ensures: disabled slides are skipped (AUTH-045).
    /// </summary>
    Task PlayAsync(PresentationTimeline timeline, CancellationToken cancellationToken);

    /// <summary>Ensures: no further marker fires; no layer is cleared unless the timeline's own end action says so.</summary>
    void Stop();

    /// <summary>
    /// Recording mode: captures take-live times against the chosen asset.
    /// Ensures: returns markers in ascending time; enqueues nothing itself. Scrubbing fires no audience mutation.
    /// </summary>
    Task<IReadOnlyList<TimelineMarker>> RecordAsync(string presentationId, string? audioMediaId, CancellationToken cancellationToken);
}
