using System.Globalization;
using ChurchPresenter.Data;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>What the live parts of words mean at one moment; see <see cref="LiveParts"/>. An empty text leaves its place empty.</summary>
/// <param name="SlideOpacity">How strongly the slide shows. 0 is a slide that is not on the screens, and then its words are empty.</param>
sealed record LiveText(string Words, string Next, string Notes, string Title, string Group, string Slide, string Slides, string Message, DateTime Time, ShowTimer? Timer, double SlideOpacity = 1)
{
    /// <summary>The slides themselves, for a picture of them. Null when there is none.</summary>
    public Slide? Now { get; init; }
    public Slide? Then { get; init; }

    /// <summary>For a picture that is not of the live show, such as a card or an editor.</summary>
    public static readonly LiveText Sample = new("I once was lost\nBut now am found", "Was blind, but now I see",
        "• Welcome first-time guests\n• John 3:16 — grace is a gift\n• Baptism video after point 2\n• Close with Doxology", "Amazing Grace", "Verse 1", "2", "9", "Repeat chorus ×2, then bridge", new(2026, 1, 4, 9, 41, 0), null);

    /// <summary>
    /// The key of the layer that the stage follows: the slide that is for the stage only, or else the slide layer. When both are off and the
    /// operator took a slide of another layer last, such as an announcement, it is that one, for the person who reads it on the stage.
    /// </summary>
    internal static string LayerOf(OutputSnapshot o, Func<string, double> opacity) =>
        opacity("stage") > 0 ? "stage" : opacity("slide") <= 0 && opacity(o.Taken) > 0 ? o.Taken : "slide";

    /// <summary>What shows now on a layer that takes slides, with the slides of this snapshot. An opacity of 0 means that the layer does not show.</summary>
    internal static LiveText Of(OutputSnapshot o, string layer, double slideOpacity)
    {
        var live = LiveState.Current;
        int at = layer == "slide" ? o.LiveSlide : o.Layer(layer).Index;
        var slide = o.SlideOn(layer);
        bool shown = slideOpacity > 0;
        // A cue leaves the words as they are, but the show has gone on. So what comes next is what comes after the cue, also before the first slide.
        bool cued = o.InCue && live.SlideAt(o.Cued) is not null;
        var next = live.SlideAt((cued ? o.Cued : at) + 1);
        var (number, count) = shown ? Place(slide, at) : ("", "");
        // The first timer that runs. The other ones have their names in the words.
        return new(!shown || slide is null or { IsMedia: true } ? "" : slide.Text, shown || cued ? NextText(cued ? live.SlideAt(o.Cued) : slide, next) : "", shown ? slide?.Notes ?? "" : "",
            shown ? slide?.Item.Title ?? "" : "", shown ? slide?.Group ?? "" : "", number, count, o.StageMessage, DateTime.Now, live.Timers.FirstOrDefault(t => t.IsRunning), slideOpacity) { Now = shown ? slide : null, Then = shown || cued ? next : null };
    }

    /// <summary>The place of a slide in its presentation as the show plays it, so a chorus that comes again counts again.</summary>
    static (string Number, string Count) Place(Slide? slide, int at)
    {
        if (slide is null) return ("", "");
        var live = LiveState.Current;
        if (at < 0 || live.SlideAt(at) != slide) return ($"{slide.Number}", $"{slide.Item.Slides.Count}");
        int first = at, last = at;
        while (live.SlideAt(first - 1)?.Item == slide.Item) first--;
        while (live.SlideAt(last + 1)?.Item == slide.Item) last++;
        return ($"{at - first + 1}", $"{last - first + 1}");
    }

    /// <summary>The next words cross from one item to the other, and name the next item when it changes.</summary>
    static string NextText(Slide? cur, Slide? next)
    {
        if (next is null) return "End of service";
        var text = next.IsMedia ? $"{next.Item.Title} ({next.Group})" : next.Text.Replace('\n', ' ');
        return next.Item != cur?.Item ? $"Next item: {next.Item.Title}" + (next.IsMedia ? "" : $"\n{text}") : text;
    }

    /// <summary>The words with their live parts.</summary>
    /// <param name="onSlide">The words are on a slide, so a part that is about the slide stays as it was typed.</param>
    public string In(string text, bool onSlide = false)
    {
        if (!text.Contains('{')) return text;
        return LiveParts.Pattern().Replace(text, m => Of(m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value, onSlide) ?? m.Value);
    }

    /// <summary>The marks of the words that In gives for the same text. A live part looks as the first letter of its name.</summary>
    internal IReadOnlyList<TextMark> Marks(string text, IReadOnlyList<TextMark> marks, bool onSlide) => TextMarks.Filled(marks, text.Length,
        LiveParts.Pattern().Matches(text).Select(m => (m.Index, m.Length, (Of(m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value, onSlide) ?? m.Value).Length)));

    /// <summary>True when a live part of the words has something to say now. Words without one count as they are.</summary>
    public bool Says(string text)
    {
        var parts = LiveParts.Pattern().Matches(text);
        return parts.Count == 0 ? text.Trim().Length > 0 : parts.Any(m => Of(m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value, false) is { Length: > 0 });
    }

    /// <summary>A timer in the words is over its time.</summary>
    public bool IsOver(string text) => text.Contains("{timer", StringComparison.OrdinalIgnoreCase) && LiveParts.Pattern().Matches(text).Any(m =>
        m.Groups[1].Value.Equals("timer", StringComparison.OrdinalIgnoreCase) && (m.Groups[2].Length > 0 ? LiveState.Current.Timer(m.Groups[2].Value) : Timer) is { IsOverrun: true });

    string? Of(string part, string detail, bool onSlide) => part switch
    {
        "clock" => Clock(detail),
        "timer" when detail.Length > 0 => LiveState.Current.TimerText(detail) ?? "--:--",
        "timer" => Timer?.Text ?? (this == Sample ? "12:04" : ""),
        "timer name" => Timer?.Name ?? (this == Sample ? "Sermon" : ""),
        "recording" => this == Sample ? "Recording · 4:15" : string.Join("\n", LiveState.Current.CaptureRuns.Where(r => r.IsRunning && (detail.Length == 0 || r.Preset.Name == detail)).Select(r => r.Line)),
        _ when onSlide => null,
        // A slide can have a clock or a timer in its own words.
        "words" => In(Words, true),
        "next" => In(Next, true),
        "notes" => Notes, "title" => Title, "group" => Group, "slide" => Slide, "slides" => Slides, _ => Message,
    };

    string Clock(string format)
    {
        if (format.Length > 0) try { return Time.ToString(format.Length == 1 ? "%" + format : format, CultureInfo.CurrentCulture); } catch (FormatException) { }
        return Time.ToString("h:mm");
    }
}
