using ChurchPresenter.Data;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>What a stage layout shows at one moment. An empty text leaves its place empty.</summary>
public sealed record StageContent(string Current, string Next, string Clock, string TimerName, string Timer, bool TimerIsOver, string Message, string Notes, double SlideOpacity = 1)
{
    public static readonly StageContent Sample = new("I once was lost\nBut now am found", "Was blind, but now I see", "9:41", "", "12:04", false, "Repeat chorus ×2, then bridge",
        "• Welcome first-time guests\n• John 3:16 — grace is a gift\n• Baptism video after point 2\n• Close with Doxology");

    /// <summary>
    /// What a stage screen shows now, with the slides of this snapshot. An opacity of 0 means that the layer does not show. The stage follows
    /// the slide layer. When that is off and the operator took an announcement last, the stage shows it, for the person who reads it.
    /// </summary>
    internal static StageContent Of(OutputSnapshot o, double slideOpacity, double announcementOpacity)
    {
        var live = LiveState.Current;
        bool announces = slideOpacity <= 0 && o.InAnnouncements && announcementOpacity > 0;
        int at = announces ? o.Announced : o.LiveSlide;
        var slide = (announces ? o.CarriedAnnouncement : o.Carried) ?? live.SlideAt(at);
        if (announces) slideOpacity = announcementOpacity;
        bool shown = slideOpacity > 0;
        // The first timer that runs. A layout has one place for a timer.
        var timer = live.Timers.FirstOrDefault(t => t.IsRunning);
        return new(!shown || slide is null or { IsMedia: true } ? "" : slide.Text, shown ? NextText(slide, live.SlideAt(at + 1)) : "", DateTime.Now.ToString("h:mm"),
            timer?.Name ?? "", timer?.Text ?? "", timer?.IsOverrun ?? false, o.StageMessage, shown ? slide?.Notes ?? "" : "", slideOpacity);
    }

    /// <summary>The stage "Next" text crosses item boundaries and names the next item when it changes.</summary>
    static string NextText(Slide? cur, Slide? next)
    {
        if (next is null) return "End of service";
        var text = next.IsMedia ? $"{next.Item.Title} ({next.Group})" : next.Text.Replace('\n', ' ');
        return next.Item != cur?.Item ? $"Next item: {next.Item.Title}" + (next.IsMedia ? "" : $"\n{text}") : text;
    }
}
