using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Services.Pipeline;

/// <summary>
/// Asks for the next playlist media item when non-looping media with <c>PlayNext</c> ends on its live take (C737).
/// Ensures: the runtime raises it outside its gate, and only for the live take of the layer.
/// </summary>
/// <param name="layer">The layer whose media ended. The next item takes on this layer.</param>
/// <param name="takeId">The take id of the media that ended.</param>
/// <param name="media">The frozen payload of the media that ended.</param>
public sealed class MediaPlayNextRequestedEventArgs(LayerId layer, long takeId, OutputLayerMedia media) : EventArgs
{
    /// <summary>The layer whose media ended.</summary>
    public LayerId Layer { get; } = layer;

    /// <summary>The take id of the media that ended.</summary>
    public long TakeId { get; } = takeId;

    /// <summary>The frozen payload of the media that ended.</summary>
    public OutputLayerMedia Media { get; } = media;

    /// <summary>
    /// A handler sets it to true when a next item exists and it started that take through <c>ICueDispatcher</c> (I9).
    /// The runtime then keeps the layer until the take replaces it. False (default) gives the Stop mapping of the cue.
    /// </summary>
    public bool Handled { get; set; }
}

/// <summary>Source of <see cref="MediaPlayNextRequestedEventArgs"/> for services that own a playlist (the host adapter never sees a playlist).</summary>
public interface IMediaPlayNextSource
{
    /// <summary>Raised when non-looping media with PlayNext ends on its live take. Handlers can run on any thread.</summary>
    event EventHandler<MediaPlayNextRequestedEventArgs>? MediaPlayNextRequested;
}
