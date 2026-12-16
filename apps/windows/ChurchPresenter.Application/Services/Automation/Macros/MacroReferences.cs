namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// The read-only port through which macro code checks configuration references (I161, I167). Handlers call it when a step
/// runs; the validator calls it for editor warnings. It never writes and never dispatches.
/// Implemented outside this folder by <c>Services/Automation/MacroReferenceCatalog.cs</c>, which reads the shared
/// configuration, the layer stack, the content catalog, and a media library snapshot. Gap: C811.
/// </summary>
/// <remarks>Ensures for every member: ids compare case-insensitively; a null, empty, or white-space id returns false; never throws.</remarks>
public interface IMacroReferenceCatalog
{
    /// <summary>Whether an output layer (built-in slug or <c>custom-*</c> id) exists.</summary>
    bool LayerExists(string layerId);

    /// <summary>Whether the layer exists and is enabled. False for an unknown layer.</summary>
    bool LayerEnabled(string layerId);

    /// <summary>
    /// The behavior role of the layer (the built-in kind, or the role derived from a custom layer, as <c>LayerRoles.RoleOf</c> gives it),
    /// or null for an unknown layer. The <c>nextBuild</c> command handler needs it to build <c>LiveCommandExecutor.NextBuild</c>. Gap: C811.
    /// </summary>
    ChurchPresenter.Backend.Rendering.OutputLayerKind? LayerRole(string layerId);

    /// <summary>Whether a clear group exists.</summary>
    bool ClearGroupExists(string clearGroupId);

    /// <summary>Whether an audience Look exists.</summary>
    bool LookExists(string lookId);

    /// <summary>Whether a stage screen exists.</summary>
    bool StageScreenExists(string screenId);

    /// <summary>Whether the stage layout exists and can show on that screen.</summary>
    bool StageLayoutExists(string screenId, string layoutId);

    /// <summary>Whether a configured timer exists.</summary>
    bool TimerExists(string timerId);

    /// <summary>Whether a configured message exists.</summary>
    bool MessageExists(string messageId);

    /// <summary>Whether a configured prop exists.</summary>
    bool PropExists(string propId);

    /// <summary>Whether an Audio Bin cue exists: an id in the <c>ItemIds</c> of a stored Audio Bin playlist (synchronous, from the configuration).</summary>
    bool AudioCueExists(string audioCueId);

    /// <summary>
    /// Whether a Media Bin item exists, from a snapshot of the media library item ids (root items and media playlist items).
    /// The media library is async only and raises no change event, so the snapshot can be stale; it serves editor and validator
    /// warnings only. Handlers resolve the item at step time through <see cref="IMacroMediaSource"/>, never through this member. Gap: C817.
    /// </summary>
    bool MediaItemExists(string mediaItemId);

    /// <summary>Whether a live video input source exists (<c>ILiveInputCatalog.Resolve</c> is not null).</summary>
    bool LiveInputExists(string inputId);

    /// <summary>Whether a playlist exists in the in-memory content catalog (synchronous).</summary>
    bool PlaylistExists(string playlistId);

    /// <summary>Whether the playlist exists in the in-memory content catalog and holds the row (synchronous).</summary>
    bool PlaylistItemExists(string playlistId, string itemId);
}
