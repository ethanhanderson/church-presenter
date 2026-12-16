using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Services.Automation;

/// <summary>
/// Playback marker on a video or audio file cue (REQ-AUT-020). Never on images or slide media objects. Gap: C632.
/// </summary>
/// <param name="Id">Stable id.</param>
/// <param name="CueId">Video or audio file cue id.</param>
/// <param name="Position">Marker time.</param>
/// <param name="Name">Name.</param>
/// <param name="Color">Color.</param>
/// <param name="Actions">Commands that run when the marker fires.</param>
public sealed record PlaybackMarker(string Id, string CueId, TimeSpan Position, string Name, string? Color, IReadOnlyList<LiveCommand> Actions);

/// <summary>Fires playback marker actions as the playhead moves (REQ-AUT-021).</summary>
public interface IPlaybackMarkerService
{
    /// <summary>
    /// Requires: <paramref name="cueId"/> is a video or audio file cue.
    /// Ensures: a forward crossing enqueues the marker actions once with a Marker source; a loop wrap may fire again;
    /// a reverse seek fires nothing. Dispatches through <c>ICueDispatcher</c> only (See I118).
    /// </summary>
    void OnPlayheadMoved(string cueId, TimeSpan previous, TimeSpan current, bool loopWrapped);

    /// <summary>Jumps the playhead to a marker and runs its actions.</summary>
    Task JumpToMarkerAsync(string markerId, CancellationToken cancellationToken = default);
}

/// <summary>Outcome of one timeline event.</summary>
public enum TimelineEventOutcome
{
    /// <summary>Ran on time.</summary>
    Fired,

    /// <summary>Ran late.</summary>
    Late,

    /// <summary>Skipped because the operator overrode the layer.</summary>
    Skipped,

    /// <summary>Cancelled by stop or Clear All.</summary>
    Cancelled,
}

/// <summary>Presentation and announcement timelines (REQ-AUT-022). Gap: C632.</summary>
public interface ITimelineService
{
    /// <summary>Starts or resumes a timeline on its internal clock.</summary>
    Task StartAsync(string timelineId, CancellationToken cancellationToken = default);

    /// <summary>Pauses a timeline.</summary>
    void Pause(string timelineId);

    /// <summary>Stops a timeline. Ensures: later events are recorded as Cancelled.</summary>
    void Stop(string timelineId);

    /// <summary>
    /// Records a manual take or clear on one layer of the stack, built-in or custom, by layer id (C743).
    /// Ensures: the operator wins; later timeline events for that layer are recorded as Skipped until the operator resumes.
    /// </summary>
    void RecordOperatorOverride(LayerId layer);

    /// <summary>Arms recording. Ensures: operator actions are written as events until disarmed.</summary>
    void SetRecordArmed(string timelineId, bool armed);
}

/// <summary>Timecode lock state.</summary>
public enum TimecodeHealth
{
    /// <summary>Input off.</summary>
    Disabled,

    /// <summary>Locked to the source.</summary>
    Locked,

    /// <summary>Signal lost. The timeline freezes with a red diagnostic.</summary>
    Lost,
}

/// <summary>Timecode input adapter (REQ-AUT-023). Gap: C632.</summary>
public interface ITimecodeInput
{
    /// <summary>Current health.</summary>
    TimecodeHealth Health { get; }

    /// <summary>Offset applied to incoming positions.</summary>
    TimeSpan Offset { get; set; }

    /// <summary>Raised for each position. Ensures: never raised while <see cref="Health"/> is Lost; loss never throws to the caller.</summary>
    event EventHandler<TimeSpan>? PositionChanged;
}

/// <summary>One calendar item (REQ-AUT-024).</summary>
/// <param name="Id">Stable id.</param>
/// <param name="Enabled">Disabled items never fire.</param>
/// <param name="TimeZoneId">IANA or Windows time zone id. Required.</param>
/// <param name="FirstFire">First fire time.</param>
/// <param name="Recurrence">Recurrence rule, or null for one-shot.</param>
/// <param name="TargetId">Target playlist or macro id.</param>
/// <param name="Actions">Commands to run.</param>
public sealed record CalendarItem(string Id, bool Enabled, string TimeZoneId, DateTimeOffset FirstFire, string? Recurrence, string TargetId, IReadOnlyList<LiveCommand> Actions);

/// <summary>Calendar scheduler (REQ-AUT-024). Gap: C632.</summary>
public interface ICalendarScheduler
{
    /// <summary>Whether the calendar is on (master enable).</summary>
    bool IsEnabled { get; set; }

    /// <summary>Items that fire after <paramref name="now"/>, in fire order. Ensures: DST changes follow the item time zone.</summary>
    IReadOnlyList<CalendarItem> Upcoming(DateTimeOffset now);

    /// <summary>Test button. Ensures: enqueues the item actions with a Calendar source.</summary>
    Task TestFireAsync(string itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called at startup. Ensures: each fire missed while the app was closed logs <c>CalendarMissedWhileClosed</c> once
    /// per item and enqueues nothing (no dump).
    /// </summary>
    void ReportMissedFires(DateTimeOffset lastRun, DateTimeOffset now);
}
