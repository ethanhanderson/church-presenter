using System.Text.RegularExpressions;
using ChurchPresenter.Services.Import.Text;

namespace ChurchPresenter.Cloud.SetLists;

/// <summary>One lyric slide: its section (null when the lyrics have no label before it), the zero-based section number, and its lines.</summary>
internal sealed record LyricSlide(string? Section, int? SectionIndex, IReadOnlyList<string> Lines);

/// <summary>
/// Splits plain lyrics into slides. Reuses the label vocabulary of <see cref="TextLyricsImporter.GroupLabels"/>; the importer's own
/// <c>Parse</c> is still a stub, so the blank-line rule lives here.
/// </summary>
/// <remarks>
/// Ensures: a run of blank lines ends a slide; a label line (<c>[Verse 1]</c>, <c>Chorus:</c>, <c>V2</c>) sets the section of the slides after it and is
/// never a lyric line; ChordPro tokens like <c>[G]</c> are removed; empty lyrics give no slides.
/// </remarks>
internal static partial class LyricsSlideParser
{
    private static readonly Regex LabelLine = BuildLabelRegex();

    [GeneratedRegex(@"\[[A-G][#b]?[^\]\s]{0,6}\]")]
    private static partial Regex ChordToken();

    public static IReadOnlyList<LyricSlide> Parse(string? lyrics)
    {
        var slides = new List<LyricSlide>();
        if (string.IsNullOrWhiteSpace(lyrics))
            return slides;

        string? section = null;
        int? index = null;
        var current = new List<string>();
        foreach (var raw in lyrics.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                Flush(slides, current, section, index);
            }
            else if (TryReadLabel(raw, out var labelSection, out var labelIndex))
            {
                Flush(slides, current, section, index);
                (section, index) = (labelSection, labelIndex);
            }
            else
            {
                var line = ChordToken().Replace(raw, string.Empty).Trim();
                if (line.Length > 0)
                    current.Add(line);
            }
        }

        Flush(slides, current, section, index);
        return slides;
    }

    private static void Flush(List<LyricSlide> slides, List<string> current, string? section, int? index)
    {
        if (current.Count == 0)
            return;
        slides.Add(new LyricSlide(section, index, current.ToArray()));
        current.Clear();
    }

    private static bool TryReadLabel(string line, out string section, out int? index)
    {
        section = string.Empty;
        index = null;
        var match = LabelLine.Match(line.Trim());
        if (!match.Success)
            return false;

        var name = match.Groups["name"].Value;
        var number = match.Groups["num"].Value;
        var decorated = match.Groups["open"].Length > 0 || match.Groups["colon"].Length > 0 || number.Length > 0;
        if (name.Length == 1 && !decorated)
            return false;

        section = Canonical(name);
        index = number.Length > 0 ? int.Parse(number, System.Globalization.CultureInfo.InvariantCulture) - 1 : null;
        return true;
    }

    private static string Canonical(string name) => name.ToLowerInvariant() switch
    {
        "v" => "verse",
        "c" => "chorus",
        "prechorus" => "pre-chorus",
        var other => other,
    };

    private static Regex BuildLabelRegex()
    {
        var names = string.Join('|', TextLyricsImporter.GroupLabels.OrderByDescending(l => l.Length).Select(Regex.Escape));
        return new Regex(
            $@"^(?<open>\[)?\s*(?<name>{names})\s*(?<num>\d+)?\s*\]?\s*(?<colon>:)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
