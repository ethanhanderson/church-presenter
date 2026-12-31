namespace ChurchPresenter.Data;

/// <summary>The layers that the slides of presentations go to. Each one has a live slide of its own.</summary>
public sealed partial class LiveState
{
    /// <summary>The layer that shows the slides of an item. It is the slide layer when the layer of the user that it names is not there.</summary>
    public Layer LayerOf(ServiceItem item)
    {
        var key = !item.HasWords ? "slide" : item.Destination switch { Destination.Announcements => "ann", Destination.Stage => "stage", Destination.Own => item.OwnLayer, _ => "slide" };
        return Layers.FirstOrDefault(l => l.Key == key && l.TakesSlides) ?? L("slide");
    }

    /// <summary>The layers that a presentation can go to: the slide layer, the ones above it, and the one of the stage last.</summary>
    public List<Layer> Places => [.. Layers.Where(l => l.TakesSlides).OrderBy(l => l.Kind switch { LayerKind.Slide => 0, LayerKind.Announcements => 1, LayerKind.Stage => 3, _ => 2 })];

    /// <summary>The slide of a layer, also while the layer is off. Null for a layer that takes no slides.</summary>
    public Slide? SlideOn(Layer layer) => layer.TakesSlides ? On(SpotOf(layer.Key)) : null;

    /// <summary>The slides of all layers, also of those that are off.</summary>
    public IEnumerable<Slide> SlidesTaken => SlideSpots.Select(On).OfType<Slide>();

    /// <summary>Changes the layer of a presentation, as one undo step. Its slide goes along when it is on the screens.</summary>
    /// <param name="own">The key of the layer of the user, for <see cref="Destination.Own"/>.</param>
    public void SetDestination(ServiceItem item, Destination to, string own = "")
    {
        var (before, ownBefore) = (item.Destination, item.OwnLayer);
        if ((before, ownBefore) == (to, own)) return;
        // The running order stays as it is, so the pages do not build their lists again and the operator keeps the place.
        void Set(Destination d, string key)
        {
            (item.Destination, item.OwnLayer) = (d, key);
            FollowDestination();
            Raise(nameof(LiveSlideIndex));
            RaiseOutput();
        }
        UndoStack.Edit.Do("Change layer", () => Set(to, own), () => Set(before, ownBefore));
    }

    /// <summary>Requires: the layer takes slides.</summary>
    public void SetDestination(ServiceItem item, Layer to) => SetDestination(item, to.Kind switch
    {
        LayerKind.Announcements => Destination.Announcements, LayerKind.Stage => Destination.Stage, LayerKind.Slides => Destination.Own, _ => Destination.Slide,
    }, to.Kind == LayerKind.Slides ? to.Key : "");

    /// <summary>Moves a live slide to the layer that its presentation has now. A locked layer keeps what it shows.</summary>
    void FollowDestination()
    {
        foreach (var from in SlideSpots)
        {
            if (On(from) is not { } slide || SpotOf(slide.Item) is var to && to == from || L(from.Layer).IsLocked || L(to.Layer).IsLocked) continue;
            var (index, carried, on, step, stepAt) = (from.Index, from.Carried, L(from.Layer).IsOn, (from.Steps, from.Step), from.StepAt);
            from.Set(-1);
            L(from.Layer).IsOn = false;
            if (_place == from) _place = to;
            if (_layered == from) _layered = to;
            // A cleared slide must not take the place of one that the other layer shows.
            if (!on && L(to.Layer).IsOn) break;
            to.Set(index, carried);
            ((to.Steps, to.Step), to.StepAt) = (step, stepAt);
            (L(to.Layer).Content, L(to.Layer).IsOn) = (L(from.Layer).Content, on);
            break;
        }
        MarkLiveItem();
    }

    /// <summary>A layer of slides came, went or has another name, so the items say again where they show.</summary>
    internal void PlacesChanged() { foreach (var item in Items) item.RaisePlace(); }

    /// <summary>
    /// A layer of slides leaves the stack. What it shows leaves the screens, and it comes back empty. Its presentations show on the slide
    /// layer until it is back.
    /// </summary>
    void Leave(Layer layer)
    {
        if (layer.Kind != LayerKind.Slides) return;
        var spot = SpotOf(layer.Key);
        spot.Set(-1);
        layer.IsOn = false;
        if (_place == spot) _place = _words;
        if (_layered == spot) _layered = _words;
    }
}
