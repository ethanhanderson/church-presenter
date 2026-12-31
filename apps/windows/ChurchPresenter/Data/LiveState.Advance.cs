namespace ChurchPresenter.Data;

/// <summary>
/// Slides that go on by themselves: each one stays for its seconds, and the next one of the same presentation follows. The slides of each
/// layer count on their own, so a loop in the lobby goes on while the operator works in a song.
/// The builds of a slide share its seconds.
/// Ensures: nothing counts while the layer is off or locked, while the operator paused it, or with no window.
/// </summary>
public sealed partial class LiveState
{
    public static string SlidesText(int count) => count == 1 ? "1 slide" : $"{count} slides";

    /// <summary>The seconds that a slide stays, or 0 when it waits for the operator.</summary>
    public static int SecondsOf(Slide slide) => slide.Item is { HasWords: true } item ? slide.Seconds ?? item.Seconds : 0;

    /// <summary>The seconds that the show needs for all slides of an item; a slide that waits for the operator counts nothing.</summary>
    public static int SecondsOf(ServiceItem item) => SongEdit.Playing(item).Where(s => s.IsEnabled).Sum(SecondsOf);

    /// <summary>True when the last slide came by itself: the pages then leave the operator where they look.</summary>
    public bool CameByClock { get; private set; }

    LiveSpot? CountingFor(ServiceItem item) => item.HasWords && SpotOf(item) is var spot && On(spot) is { } slide && slide.Item == item && Shows(spot, slide) ? spot : null;

    /// <summary>The seconds until the next slide of this item comes; null while it is not live, or nothing follows.</summary>
    public int? SecondsLeft(ServiceItem item) => CountingFor(item)?.Left;

    /// <summary>True while the operator holds the live slide of this item.</summary>
    public bool IsHeld(ServiceItem item) => CountingFor(item)?.Held == item;

    /// <summary>Stops the clock of a live item, or lets it go on from where it stood. Requires: the item is live.</summary>
    public void Hold(ServiceItem item, bool on)
    {
        if (CountingFor(item) is not { } spot) return;
        spot.Held = on ? item : null;
        RaiseOutput();
    }

    /// <summary>The slide of the same item that comes by itself after the live one, or null at the end.</summary>
    int? NextByClock(LiveSpot spot, ServiceItem item)
    {
        for (int i = spot.Index + 1; SlideAt(i)?.Item == item; i++) if (Comes(i)) return i;
        if (!item.Loops) return null;
        for (int i = FirstOf(item); i < spot.Index; i++) if (Comes(i)) return i;
        return null;

        // A picture card needs the media layer, which can belong to what the operator shows now.
        bool Comes(int i) => Slides[i].IsEnabled && (!Slides[i].IsMedia || _layered == spot || Brings(On(spot), "media"));
    }

    void AdvanceTick()
    {
        if (!_attended) return;
        foreach (var spot in SlideSpots.ToList())
        {
            var slide = spot.Carried is null ? SlideAt(spot.Index) : null;
            if (spot.Held is { } held && held != slide?.Item) spot.Held = null;
            if (slide is null || !Shows(spot, slide) || SecondsOf(slide) is not (> 0 and var seconds)) { spot.Left = null; continue; }
            var next = NextByClock(spot, slide.Item);
            var (step, steps) = StepsOf(spot, slide);
            if (next is null && step >= steps) { spot.Left = null; continue; }
            // The first tick comes within a second of the click, so a slide never stays shorter than it should.
            if (spot.Left is not { } left) { spot.Left = seconds; continue; }
            if (spot.Held is not null || L(spot.Layer).IsLocked) continue;
            if (left > 1 || step < steps)
            {
                spot.Left = left = Math.Clamp(left - 1, 1, seconds);
                if (step < steps && left <= seconds * (steps - step) / (steps + 1.0)) GoBuild(spot, 1, byClock: true);
                continue;
            }
            if (next is not { } at) { spot.Left = null; continue; }
            Take(at, step: false, byClock: true);
            // A macro of the slide can take another one.
            if (spot.Index == at && spot.Left is null) spot.Left = SlideAt(at) is { } now && NextByClock(spot, now.Item) is not null && SecondsOf(now) is > 0 and var its ? its : null;
        }
    }
}
