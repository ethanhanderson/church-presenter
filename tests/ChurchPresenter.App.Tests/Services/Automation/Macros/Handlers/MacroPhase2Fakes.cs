using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Show.Take;
using ChurchPresenter.Backend.Commands;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros.Handlers;

/// <summary>Media source double: the ids in the dictionaries resolve; anything else is null. A <see cref="Throw"/> exception is thrown by every call.</summary>
internal sealed class FakeMacroMediaSource : IMacroMediaSource
{
    public HashSet<string> AudioCues { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string?> MediaItems { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Exception? Throw { get; set; }

    public bool? LastFadeIn { get; private set; }

    public Task<PreparedMediaCue?> ResolveAudioCueAsync(string audioCueId, bool fadeIn, CancellationToken cancellationToken)
    {
        LastFadeIn = fadeIn;
        if (Throw is not null)
            throw Throw;

        return Task.FromResult<PreparedMediaCue?>(AudioCues.Contains(audioCueId) ? new PreparedMediaCue() : null);
    }

    public Task<MacroMediaItemCue?> ResolveMediaItemAsync(string mediaItemId, CancellationToken cancellationToken)
    {
        if (Throw is not null)
            throw Throw;

        return Task.FromResult(MediaItems.TryGetValue(mediaItemId, out string? layer) ? new MacroMediaItemCue(new PreparedMediaCue(), layer) : null);
    }

    public Task<ChurchPresenter.Backend.Rendering.RenderPayloadDescriptor?> ResolveLiveInputAsync(string inputId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The videoInput handler dispatches by input id.");
}

/// <summary>Slide destination store double that records the value.</summary>
internal sealed class FakeSlideDestinationOverride : ISlideDestinationOverride
{
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public LayerId? Current { get; private set; }

    public void Set(LayerId layer) => Current = layer;

    public void Clear() => Current = null;
}

/// <summary>Presentation take port double: records the call and returns <see cref="Result"/>, or throws <see cref="Throw"/>.</summary>
internal sealed class FakePresentationTakeService : IPresentationTakeService
{
    public SlideTakeResult Result { get; set; } = new(SlideTakeError.None);

    public Exception? Throw { get; set; }

    public int Calls { get; private set; }

    public (PresentationRef Presentation, SlideRef Slide, LayerId? Layer, LiveCommandSource Source, string? CorrelationId, bool RunActions)? Last { get; private set; }

    public Task<SlideTakeResult> TakeSlideAsync(SlideTakeRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<SlideTakeResult> TakeReferenceAsync(PresentationRef presentation, SlideRef slide, LayerId? targetLayer, LiveCommandSource source, string? correlationId, bool runSlideActions, CancellationToken cancellationToken = default)
    {
        Calls++;
        Last = (presentation, slide, targetLayer, source, correlationId, runSlideActions);
        cancellationToken.ThrowIfCancellationRequested();
        if (Throw is not null)
            throw Throw;

        return Task.FromResult(Result);
    }
}

/// <summary>Playlist take port double.</summary>
internal sealed class FakePlaylistItemTakeService : IPlaylistItemTakeService
{
    public PlaylistItemTakeResult Result { get; set; } = new(PlaylistItemTakeError.None, ItemId: "i1");

    public Exception? Throw { get; set; }

    public PlaylistItemTakeRequest? Last { get; private set; }

    public Task<PlaylistItemTakeResult> TakeAsync(PlaylistItemTakeRequest request, CancellationToken cancellationToken = default)
    {
        Last = request;
        if (Throw is not null)
            throw Throw;

        return Task.FromResult(Result);
    }
}
