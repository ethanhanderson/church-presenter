using System.Text.RegularExpressions;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// The live parts that the words of an object can have, written as {name} or {name:detail}, and the objects that show live things. A slide
/// can have only the clock, the timers and the recordings, because the others are about the slide itself.
/// </summary>
public static partial class LiveParts
{
    /// <summary>A live part, for the menus. Text is what goes into the words.</summary>
    public sealed record Part(string Text, string Name, string Glyph, bool OnSlides = false);

    public static readonly IReadOnlyList<Part> All = new Part[]
    {
        new("{words}", "Words of the current slide", "\uE8D2"), new("{next}", "Words of the next slide", "\uE893"), new("{notes}", "Notes of the slide", "\uE70B"),
        new("{title}", "Name of the presentation", "\uE8A5"), new("{group}", "Group of the slide", "\uE8EC"), new("{slide}", "Number of the slide", "\uE8EF"), new("{slides}", "Count of its slides", "\uE8EF"),
        new("{message}", "Stage message", "\uE7F8"), new("{clock}", "Clock", "\uE823", true), new("{timer}", "Timer that runs", "\uE916", true), new("{timer name}", "Name of the timer that runs", "\uE916", true),
        new("{recording}", "Recording or stream", "\uE7C8", true),
    };

    [GeneratedRegex(@"\{(words|next|notes|title|group|slides|slide|message|clock|timer name|timer|recording)(?::([^{}]+))?\}", RegexOptions.IgnoreCase)] public static partial Regex Pattern();

    static bool Has(string text, Func<string, bool> name) => text.Contains('{') && Pattern().Matches(text).Any(m => name(m.Groups[1].Value.ToLowerInvariant()));
    /// <summary>The words change with the time, also when nobody does something.</summary>
    public static bool Ticks(string text) => Has(text, n => n is "clock" or "timer" or "timer name" or "recording");
    /// <summary>The words come from the live slide.</summary>
    public static bool FollowsSlide(string text) => Has(text, n => n is "words" or "next" or "notes" or "title" or "group" or "slide" or "slides");

    // ---- What a Live object shows ----

    public const string CurrentSlide = "slide", NextSlide = "next", ScreenPrefix = "screen:";
    /// <summary>The key of the screen that a Live object shows, or null.</summary>
    public static string? ScreenOf(string source) => source.StartsWith(ScreenPrefix, StringComparison.Ordinal) ? source[ScreenPrefix.Length..] : null;
    /// <summary>What a Live object shows, for a person.</summary>
    public static string NameOf(string source) => ScreenOf(source) is { } key ? LiveState.Current.FindScreen(key)?.Name ?? "Deleted screen" : source == NextSlide ? "Next slide" : "Current slide";

    /// <summary>
    /// The name of an object that starts to show another source. It follows the source, also when it has a number, such as "Next slide 2".
    /// A name that the user gave stays.
    /// </summary>
    public static string NameFor(CanvasObject o, string source, IEnumerable<string> others)
    {
        var was = NameOf(o.Source);
        bool follows = o.Name == was || o.Name.StartsWith(was + " ") && int.TryParse(o.Name.AsSpan(was.Length + 1), out _);
        return follows ? Library.FreeName(NameOf(source), others) : o.Name;
    }

    // ---- Objects. Their words get smaller when there are too many, because people read them from far away. ----

    static readonly Color White = Color.FromArgb(255, 255, 255, 255), Gray = Color.FromArgb(255, 0xA1, 0xA1, 0xAA), Amber = Color.FromArgb(255, 0xFB, 0xBF, 0x24), Red = Color.FromArgb(255, 0xC4, 0x2B, 0x1C);

    static CanvasObject Words(string name, string text, double x, double y, double w, double h, double size, Color color, bool bold = true) => new()
    {
        Kind = CanvasKind.Text, Name = name, Text = text, X = x, Y = y, W = w, H = h, FontSize = Math.Round(size), TextColor = color, Bold = bold, Shadow = false,
    };

    public static CanvasObject Slide(double x, double y, double w, double h) => Words("Current slide", "{words}", x, y, w, h, Math.Min(h * 0.2, 110), White);
    public static CanvasObject Next(double x, double y, double w, double h) => Words("Next slide", "{next}", x, y, w, h, Math.Min(h * 0.2, 60), Gray, false);
    public static CanvasObject Clock(double x, double y, double w, double h) => Words("Clock", "{clock}", x, y, w, h, Math.Min(h * 0.42, w * 0.12) * 1.3, White);
    public static CanvasObject Notes(double x, double y, double w, double h)
    {
        var o = Words("Slide notes", "{notes}", x, y, w, h, Math.Min(h * 0.07, 56), White, false);
        (o.Align, o.VAlign, o.FontFamily, o.LineSpacing) = (TextAlign.Left, TextVAlign.Top, "Segoe UI Variable Text", 1.2);
        return o;
    }
    /// <param name="name">The timer, or empty for the first one that runs.</param>
    public static CanvasObject Timer(string name, double x, double y, double w, double h) =>
        Words(name.Length > 0 ? name : "Timer", name.Length > 0 ? $"{{timer:{name}}}" : "{timer}", x, y, w, h, Math.Min(h * 0.42, w * 0.12) * 1.3, Amber);
    /// <summary>The name of the timer that runs, for below the timer.</summary>
    public static CanvasObject TimerName(double x, double y, double w, double h) => Words("Timer name", "{timer name}", x, y, w, h, Math.Clamp(h * 0.7, 16, 40), Gray, false);
    /// <summary>One line of live words.</summary>
    public static CanvasObject Label(string name, string text, double x, double y, double w, double h) => Words(name, text, x, y, w, h, 56, White);
    /// <summary>A red bar that is there only while there is a message.</summary>
    public static CanvasObject Message(double x, double y, double w, double h)
    {
        var o = Words("Stage message", "{message}", x, y, w, h, 48, White);
        (o.Fill, o.Show) = (Red, ShowRule.HasWords);
        return o;
    }
    public static CanvasObject Capture(double x, double y, double w, double h)
    {
        var o = Words("Recording", "{recording}", x, y, w, h, 44, White);
        (o.Fill, o.CornerRadius, o.Show) = (Red, 16, ShowRule.Captures);
        return o;
    }
    /// <param name="shape">Width divided by height of what it shows.</param>
    public static CanvasObject Picture(string source, double shape)
    {
        double w = Math.Round(Math.Min(960, 540 * shape)), h = Math.Round(w / shape);
        return new() { Kind = CanvasKind.Live, Name = NameOf(source), Source = source, X = (1920 - w) / 2, Y = (1080 - h) / 2, W = w, H = h, Shadow = false };
    }
}
