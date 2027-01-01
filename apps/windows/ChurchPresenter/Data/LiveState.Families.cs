namespace ChurchPresenter.Data;

/// <summary>
/// The four groups of layers that the clear buttons of the Show page have. Each layer is in one of them by its kind, so the buttons are the
/// same with three layers and with twenty, and a layer that the user adds is on air in one of them too.
/// </summary>
public enum LayerFamily { Slides, Media, Graphics, Audio }

/// <summary>What the clear buttons and the player of the Show page show.</summary>
public sealed partial class LiveState
{
    /// <summary>A button of the clear panel: the layers of one family, without the locked ones, as Clear all does.</summary>
    public void ClearFamily(LayerFamily family) => ClearKinds(l => l.Family == family);

    /// <summary>The layers of a family that show or play something, top first.</summary>
    public IReadOnlyList<Layer> OnAir(LayerFamily family) => Layers.Where(l => l.Family == family && l.IsOn).ToList();

    /// <summary>
    /// The media with a time that an operator follows: what ends, and a picture that takes the room. Ensures: at most two, the ones that were
    /// cued last, in the order of the layers.
    /// </summary>
    public IReadOnlyList<TransportSource> Players() =>
        Timed().Where(t => !IsBackground(t)).OrderByDescending(t => t.CueOrder).Take(2).OrderBy(t => Layers.IndexOf(L(t.LayerKey))).ToList();

    /// <summary>The media that plays again and again behind the rest, in the order of the layers. The operator leaves it alone.</summary>
    public IReadOnlyList<TransportSource> Backgrounds() => Timed().Where(IsBackground).OrderBy(t => Layers.IndexOf(L(t.LayerKey))).ToList();

    /// <summary>An image and a live input have no time, and a source stays in the list after its layer is cleared or removed.</summary>
    IEnumerable<TransportSource> Timed() => Transport.Where(t => t.Duration > 0 && Layers.Any(l => l.Key == t.LayerKey && l.IsOn));

    /// <summary>A loop is in the background, unless it takes the words off as <see cref="MakeRoom"/> says. A song has no picture, so its loop is always there.</summary>
    bool IsBackground(TransportSource t) =>
        t.IsLooping && (t.LayerKey == "audio" || CueOn(t.LayerKey)?.Foreground != true && !(Bringer(t.LayerKey) is { } spot && On(spot)!.IsMedia));
}
