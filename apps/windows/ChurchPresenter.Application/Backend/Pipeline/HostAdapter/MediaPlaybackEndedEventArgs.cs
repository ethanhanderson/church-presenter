namespace ChurchPresenter.Backend.Pipeline.HostAdapter;

/// <summary>Event data for <see cref="IMediaSlotBinding.PlaybackEnded"/>.</summary>
/// <param name="sourcePath">
/// The source path the player was playing when it ended (the <c>ResolvedSourcePath</c> of the media payload).
/// Null when the player no longer knew its source. The runtime ignores an end whose source is not the live media of the layer (C737).
/// </param>
/// <param name="takeId">
/// The <c>RenderPayloadDescriptor.TakeId</c> of the take the player was created for, or null when the player does not know it.
/// The runtime ignores an end whose take is not the live take of the layer, so a late end of an older take never clears a retake of the same file (I159, C737).
/// </param>
public sealed class MediaPlaybackEndedEventArgs(string? sourcePath, long? takeId = null) : EventArgs
{
    /// <summary>The source path that ended, or null.</summary>
    public string? SourcePath { get; } = sourcePath;

    /// <summary>The take the ended player belongs to, or null when unknown. A null value falls back to the source check alone.</summary>
    public long? TakeId { get; } = takeId;
}
