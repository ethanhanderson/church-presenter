using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;

namespace ChurchPresenter.Models.Show;

/// <summary>
/// Snapshot used by the Show Controls panels.
/// </summary>
public sealed record ShowControlsSnapshot
{
    public IReadOnlyList<ShowAudioPlaylistPanelItem> AudioPlaylists { get; init; } = Array.Empty<ShowAudioPlaylistPanelItem>();

    public IReadOnlyList<ShowAudioCuePanelItem> AudioItems { get; init; } = Array.Empty<ShowAudioCuePanelItem>();

    public IReadOnlyList<ShowStageScreenPanelItem> StageScreens { get; init; } = Array.Empty<ShowStageScreenPanelItem>();

    public IReadOnlyList<ShowStageLayoutPanelItem> StageLayouts { get; init; } = Array.Empty<ShowStageLayoutPanelItem>();

    public IReadOnlyList<ShowTimerPanelItem> Timers { get; init; } = Array.Empty<ShowTimerPanelItem>();

    public IReadOnlyList<ShowMessagePanelItem> Messages { get; init; } = Array.Empty<ShowMessagePanelItem>();

    public IReadOnlyList<ShowCollectionPanelItem> PropCollections { get; init; } = Array.Empty<ShowCollectionPanelItem>();

    public IReadOnlyList<ShowPropPanelItem> Props { get; init; } = Array.Empty<ShowPropPanelItem>();

    public IReadOnlyList<ShowCollectionPanelItem> MacroCollections { get; init; } = Array.Empty<ShowCollectionPanelItem>();

    public IReadOnlyList<ShowMacroPanelItem> Macros { get; init; } = Array.Empty<ShowMacroPanelItem>();
}

public sealed record ShowCollectionPanelItem
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public int Count { get; init; }
}

public sealed record ShowAudioPlaylistPanelItem
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public int Count { get; init; }

    public bool Shuffle { get; init; }

    public double TransitionSeconds { get; init; }
}

public sealed record ShowAudioCuePanelItem
{
    public string Id { get; init; } = string.Empty;

    public string PlaylistId { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Path { get; init; } = string.Empty;

    public bool IsAvailable { get; init; }

    public string AudioKind { get; init; } = "track";

    public string DurationLabel { get; init; } = string.Empty;

    public double FadeInSeconds { get; init; } = 0.5;
}

public sealed record ShowStageScreenPanelItem
{
    public string ScreenId { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? ActiveLayoutId { get; init; }

    public string ActiveLayoutName { get; init; } = "No layout";

    public StageAudienceCommandMode? CommandMode { get; init; }

    public bool HasResolvedFrame { get; init; }
}

public sealed record ShowStageLayoutPanelItem
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public int ElementCount { get; init; }
}

/// <summary>
/// One row of the Timers panel. <see cref="Live"/> is the last timer snapshot the pipeline holds for the timer; <see cref="Refresh"/> derives the shown value
/// and state from it and the clock the caller passes, so a view model updates the row once a second without reading the pipeline (I3, I9, I11).
/// </summary>
public sealed record ShowTimerPanelItem : System.ComponentModel.INotifyPropertyChanged
{
    private string? _liveText;
    private string? _stateText;
    private DateTimeOffset _lastRefresh = DateTimeOffset.MinValue;

    /// <inheritdoc />
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The timer snapshot this row shows; null when the timer has never been sent to the pipeline.</summary>
    public TimerSnapshot? Live { get; init; }

    /// <summary>The value shown now (<c>mm:ss</c>, <c>h:mm:ss</c>, or <c>-mm:ss</c> in an allowed overrun). Starts as <see cref="DisplayValue"/>; <see cref="Refresh"/> keeps it current.</summary>
    public string LiveText => _liveText ?? DisplayValue;

    /// <summary>The state shown now: Stopped, Running, Paused, Done, or Overrun. Starts from <see cref="Status"/>; <see cref="Refresh"/> keeps it current.</summary>
    public string StateText => _stateText ?? StateOf(Status, null, AllowsOverrun, DateTimeOffset.MinValue);

    /// <summary>
    /// Whether the row still changes by itself, so a caller needs a one-second refresh: a Running snapshot, until a countdown that cannot overrun passes its <c>EndsAt</c> (state Done) at the time of the last <see cref="Refresh"/>.
    /// A countdown with allowed overrun, and an elapsed timer, keep ticking.
    /// </summary>
    public bool IsTicking => Live is { Status: GeneratedTimerStatus.Running } live
        && !(live.EndsAt is { } ends && ends <= _lastRefresh && !AllowsOverrun);

    /// <summary>
    /// Recomputes <see cref="LiveText"/> and <see cref="StateText"/> at <paramref name="now"/> and raises <c>PropertyChanged</c> for each that changed.
    /// Ensures: reads only <see cref="Live"/> and the arguments; a countdown past <c>EndsAt</c> is Done, or Overrun when <see cref="AllowsOverrun"/>.
    /// </summary>
    public void Refresh(DateTimeOffset now)
    {
        _lastRefresh = now;
        string text = Live is null ? DisplayValue : TimerDisplayFormat.Format(Live, AllowsOverrun, now);
        string state = StateOf(Live?.Status ?? Status, Live, AllowsOverrun, now);
        if (text != LiveText)
        {
            _liveText = text;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(LiveText)));
        }

        if (state != StateText)
        {
            _stateText = state;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(StateText)));
        }
    }

    /// <summary>The row's accessible name (a list row reads its item's text): name, state, and the value shown now. Never the raw record fields.</summary>
    public override string ToString() => $"{Name}, {StateText}, {LiveText}";

    private static string StateOf(GeneratedTimerStatus status, TimerSnapshot? live, bool allowsOverrun, DateTimeOffset now)
    {
        if (live is not null)
            status = TimerDisplayFormat.StatusAt(live, allowsOverrun, now);

        return status switch
        {
            GeneratedTimerStatus.Running => "Running",
            GeneratedTimerStatus.Paused => "Paused",
            GeneratedTimerStatus.Completed => "Done",
            GeneratedTimerStatus.Overrun => "Overrun",
            _ => "Stopped",
        };
    }

    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public GeneratedTimerKind Kind { get; init; } = GeneratedTimerKind.Countdown;

    public GeneratedTimerStatus Status { get; init; } = GeneratedTimerStatus.Stopped;

    public string DisplayValue { get; init; } = "00:00";

    public bool AllowsOverrun { get; init; }

    public int DurationSeconds { get; init; }
}

public sealed record ShowMessagePanelItem
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Template { get; init; } = string.Empty;

    public IReadOnlyList<ShowMessageTokenDefinition> Tokens { get; init; } = Array.Empty<ShowMessageTokenDefinition>();

    public bool IsVisible { get; init; }

    public string PreviewText { get; init; } = string.Empty;
}

public sealed record ShowPropPanelItem
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? CollectionId { get; init; }

    public string? AssetReference { get; init; }

    public string? Text { get; init; }

    public bool IsVisible { get; init; }

    public double DissolveSeconds { get; init; } = 0.3;
}

public sealed record ShowMacroPanelItem
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? CollectionId { get; init; }

    public string IconKey { get; init; } = "\uE756";

    public string? AccentColor { get; init; }

    public int ActionCount { get; init; }
}

/// <summary>
/// Operator-entered token values for one message fire.
/// </summary>
public sealed record ShowMessageRuntimeTokenValue(string TokenId, string Value);

/// <summary>
/// Stable conversion helpers for panel models.
/// </summary>
public static class ShowControlsModelHelpers
{
    /// <summary>Parses a persisted timer kind key. Ensures: unknown or null keys parse as Countdown.</summary>
    public static GeneratedTimerKind ParseTimerKind(string? kind) =>
        kind?.Trim() switch
        {
            "countdownToTime" => GeneratedTimerKind.CountdownToTime,
            "elapsed" => GeneratedTimerKind.ElapsedTime,
            _ => GeneratedTimerKind.Countdown,
        };

    public static string ToTimerKindKey(GeneratedTimerKind kind) =>
        kind switch
        {
            GeneratedTimerKind.CountdownToTime => "countdownToTime",
            GeneratedTimerKind.ElapsedTime => "elapsed",
            _ => "countdown",
        };

    public static OutputLayerKind? ParseLayerKind(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return Enum.TryParse(value, ignoreCase: true, out OutputLayerKind parsed)
            ? parsed
            : null;
    }
}
