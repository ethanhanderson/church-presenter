using ChurchPresenter.Controls.Rendering;

namespace ChurchPresenter.Data;

/// <summary>
/// The builds of the live slides. Next runs the next build of the slide that was taken last, and after the last one it takes the next slide.
/// Previous takes the builds back one by one, at once, and then goes to the slide before, which is then complete.
/// </summary>
public sealed partial class LiveState
{
    /// <summary>The time of a step that is over. Everything in it is at its end.</summary>
    const double LongAgo = double.NegativeInfinity;

    /// <summary>The clicks that the slide of a layer had, and those that it needs.</summary>
    static (int Step, int Steps) StepsOf(LiveSpot spot, Slide? slide) => SlideBuilds.Of(slide).Steps is var all && all == spot.Steps ? (Math.Clamp(spot.Step, 0, all), all) : (all, all);

    /// <summary>The builds of the live slide at a place in the show: how many ran, and how many there are. Null when it is not live or has none that wait for a click.</summary>
    public (int Step, int Steps)? BuildsAt(int index) =>
        SlideSpots.FirstOrDefault(s => s.Index == index && s.Carried is null) is { } spot && SlideAt(index) is { } slide && Shows(spot, slide) && StepsOf(spot, slide) is { Steps: > 0 } on ? on : null;

    /// <summary>The next or the previous arrow stays on the slide that was taken last, because it still has a build.</summary>
    public bool Builds(int by) => BuildsAt(TakenIndex) is { } on && !L(_place.Layer).IsLocked && (by > 0 ? on.Step < on.Steps : on.Step > 0);

    /// <summary>False at either end of the service.</summary>
    public bool CanGo(int by) => Builds(by) || SlideBeside(by) is not null;

    /// <summary>What the arrow keys do. Returns false at either end of the service.</summary>
    /// <param name="by">1 or -1.</param>
    public bool Go(int by)
    {
        if (Builds(by)) { GoBuild(_place, by); return true; }
        if (SlideBeside(by) is not { } at) return false;
        Take(at, step: true, byClock: false, built: by < 0);
        return true;
    }

    /// <summary>Runs the next build of a slide, or takes the last one back. Requires: there is one.</summary>
    void GoBuild(LiveSpot spot, int by, bool byClock = false)
    {
        var slide = On(spot)!;
        var (step, all) = StepsOf(spot, slide);
        CameByClock = byClock;
        (spot.Steps, spot.Step, spot.StepAt) = (all, step + by, by > 0 ? FrameClock.Now : LongAgo);
        Raise(nameof(LiveSlideIndex));
        Commit($"Build {spot.Step} of {all}: {slide.Item.Title} · {slide.Group}", "\uE8A5", steps: slide);
        RaiseOutput();
    }

    /// <summary>What a slide shows at this moment of its builds, for the players: an object that has not come yet plays no video.</summary>
    IEnumerable<CanvasObject> ObjectsNow(LiveSpot spot, Slide slide)
    {
        var builds = SlideBuilds.Of(slide);
        if (builds.Steps == 0) return slide.Objects;
        int step = StepsOf(spot, slide).Step;
        return slide.Objects.Where(o => !builds.Of(o).Any(e => !e.Goes && e.Step > step));
    }
}
