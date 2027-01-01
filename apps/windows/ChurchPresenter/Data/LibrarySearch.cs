using System.Globalization;
using System.Text;

namespace ChurchPresenter.Data;

/// <summary>A presentation that a search found.</summary>
/// <param name="Rank">0 when the title starts with the words, 1 when each word starts a word of the title, 2 for the title, the folder and the song details, 3 for a line on a slide, 4 for words of one slide in any place.</param>
/// <param name="Line">The line of the slide that has the words; empty when the title or the details have them.</param>
public sealed record LibraryHit(LibraryEntry Entry, int Rank, string Line = "");

/// <summary>
/// Finds presentations by what a person remembers: a part of the title, a line of the song, the folder, the author or the CCLI number. Letter case,
/// accents and punctuation do not count. It reads summaries only, so it is as fast for a presentation that was never open.
/// </summary>
public static class LibrarySearch
{
    /// <summary>The best first, and the same rank in title order. No words find everything.</summary>
    public static List<LibraryHit> Find(string query, IEnumerable<LibraryEntry>? among = null)
    {
        var q = Fold(query);
        if (q.Length == 0) return (among ?? Library.All).Select(e => new LibraryHit(e, 0)).ToList();
        var words = q.Split(' ');
        return (among ?? Library.All).Select(e => Match(e, q, words)).OfType<LibraryHit>().OrderBy(h => h.Rank).ToList();
    }

    /// <summary>The same with one hit for each song: the version that has the words best, or else the one that the open service takes.
    /// Of the songs that fit as well, those of the music group of the service come first.</summary>
    public static List<LibraryHit> FindSongs(string query)
    {
        var songs = SongVersions.OnePerSong(Find(query), h => h.Entry, h => h.Rank);
        return SongVersions.FolderOfService is { } group ? songs.OrderBy(h => h.Rank).ThenByDescending(h => h.Entry.FolderId == group).ToList() : songs;
    }

    static LibraryHit? Match(LibraryEntry e, string q, string[] words)
    {
        var text = e.Searched;
        if (text.Title.StartsWith(q, StringComparison.Ordinal)) return new(e, 0);
        if (words.All(w => Starts(text.Title, w))) return new(e, 1);
        var about = $"{text.Title} {Fold(e.Folder)} {text.About}";
        if (text.Title.Contains(q, StringComparison.Ordinal) || words.All(w => Starts(about, w))) return new(e, 2);
        if (q.Length < 3) return null; // Nearly every song has a word with these letters.
        int slide = Array.FindIndex(text.Slides, s => Starts(s, q));
        if (slide >= 0) return new(e, 3, LineOf(e.Summary.Words![slide], words));
        slide = words.Length < 2 ? -1 : Array.FindIndex(text.Slides, s => words.Any(w => Starts(s, w)) && words.All(w => Starts(s, w) || Starts(about, w)));
        return slide >= 0 ? new(e, 4, LineOf(e.Summary.Words![slide], words)) : null;
    }

    /// <summary>True when a word of the text starts with these letters, so "grace" finds "Graceful" and not "disgrace".</summary>
    static bool Starts(string text, string letters)
    {
        for (int at = text.IndexOf(letters, StringComparison.Ordinal); at >= 0; at = text.IndexOf(letters, at + 1, StringComparison.Ordinal))
            if (at == 0 || text[at - 1] == ' ') return true;
        return false;
    }

    /// <summary>The line of a slide that has the most of the words.</summary>
    static string LineOf(string slide, string[] words) =>
        slide.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).MaxBy(l => { var line = Fold(l); return words.Count(w => Starts(line, w)); }) ?? "";

    /// <summary>Small letters and digits with one space between words. "God’s" and "Gods" are the same.</summary>
    public static string Fold(string text)
    {
        var made = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c)) made.Append(char.ToLowerInvariant(c));
            else if (c is '\'' or '\u2019' or '\u2018' or '\u02BC' or '`' || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format) continue;
            else if (made.Length > 0 && made[^1] != ' ') made.Append(' ');
        }
        return made.ToString().TrimEnd();
    }

    /// <summary>What a search looks at, folded once.</summary>
    public sealed record Text(string Title, string About, string[] Slides)
    {
        public static Text Of(LibraryEntry e) => new(Fold(e.Title), Fold($"{e.KindName} {e.Summary.VersionName} {e.Summary.Info?.Title} {e.Summary.Info?.Text}"), (e.Summary.Words ?? []).Select(Fold).ToArray());
    }
}
