namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Layout-only text transforms for lists, wrap style, indent, and paragraph spacing (REQ-OBJ-024).
/// </summary>
public static class TextTypeFormatting
{
    public const char ParagraphSpacer = '\u00A0';

    public readonly record struct PreparedText(string Text, IReadOnlyList<int> SpacerIndexes);

    public static PreparedText Prepare(string text, SceneTextTypeSettings type, double maxWidth, Func<string, double>? measure)
    {
        string normalized = (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        string[] paragraphs = normalized.Split('\n');
        for (int i = 0; i < paragraphs.Length; i++)
            paragraphs[i] = FormatParagraph(paragraphs[i], i, type, maxWidth, measure);

        if (type.ParagraphSpacing <= 0)
            return new PreparedText(string.Join('\n', paragraphs), Array.Empty<int>());

        var builder = new System.Text.StringBuilder();
        var spacers = new List<int>();
        for (int i = 0; i < paragraphs.Length; i++)
        {
            if (i > 0)
            {
                builder.Append('\n');
                spacers.Add(builder.Length);
                builder.Append(ParagraphSpacer);
            }

            builder.Append(paragraphs[i]);
        }

        return new PreparedText(builder.ToString(), spacers);
    }

    private static string FormatParagraph(
        string paragraph,
        int index,
        SceneTextTypeSettings type,
        double maxWidth,
        Func<string, double>? measure)
    {
        string body = ApplyListMarker(paragraph, index, type);
        body = ApplyIndent(body, type);
        if (measure is null || maxWidth <= 1 || type.WrapStyle is not ("balance" or "pretty"))
            return body;

        return type.WrapStyle == "balance"
            ? Balance(body, maxWidth, measure)
            : Pretty(body, maxWidth, measure);
    }

    private static string ApplyListMarker(string paragraph, int index, SceneTextTypeSettings type)
    {
        if (type.ListStyle is not ("bullet" or "numbered"))
            return paragraph;

        string marker = type.ListStyle == "numbered" ? $"{index + 1}. " : "• ";
        return type.HangingLists ? marker + "\t" + paragraph : marker + paragraph;
    }

    private static string ApplyIndent(string paragraph, SceneTextTypeSettings type)
    {
        if (type.ParagraphIndent <= 0)
            return paragraph;

        if (type.HangingPunctuation && paragraph.Length > 0 && IsOpeningQuote(paragraph[0]))
            return paragraph[0] + "\t" + paragraph[1..];

        return "\t" + paragraph;
    }

    private static bool IsOpeningQuote(char value) =>
        value is '"' or '\'' or '“' or '‘' or '«' or '‹';

    private static string Balance(string paragraph, double maxWidth, Func<string, double> measure)
    {
        string[] words = SplitWords(paragraph);
        if (words.Length <= 1 || measure(paragraph) <= maxWidth)
            return paragraph;

        List<string> greedy = Pack(words, maxWidth, measure);
        if (greedy.Count <= 1)
            return paragraph;

        double low = 1;
        double high = maxWidth;
        List<string> best = greedy;
        for (int step = 0; step < 12; step++)
        {
            double mid = (low + high) / 2d;
            List<string> attempt = Pack(words, mid, measure);
            if (attempt.Count <= greedy.Count)
            {
                best = attempt;
                high = mid;
            }
            else
            {
                low = mid;
            }
        }

        return string.Join('\u2028', best);
    }

    private static string Pretty(string paragraph, double maxWidth, Func<string, double> measure)
    {
        string[] words = SplitWords(paragraph);
        if (words.Length <= 1 || measure(paragraph) <= maxWidth)
            return paragraph;

        List<string> lines = Pack(words, maxWidth, measure);
        for (int guard = 0; guard < 4 && lines.Count >= 2; guard++)
        {
            int last = lines.Count - 1;
            string[] lastWords = lines[last].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (lastWords.Length != 1)
                break;

            string[] previous = lines[last - 1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (previous.Length < 2)
                break;

            string moved = previous[^1];
            string newPrevious = string.Join(' ', previous[..^1]);
            string newLast = moved + " " + lines[last];
            if (measure(newLast) > maxWidth)
                break;

            lines[last - 1] = newPrevious;
            lines[last] = newLast;
        }

        return string.Join('\u2028', lines);
    }

    private static string[] SplitWords(string paragraph) =>
        paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static List<string> Pack(IReadOnlyList<string> words, double maxWidth, Func<string, double> measure)
    {
        var lines = new List<string>();
        string current = string.Empty;
        foreach (string word in words)
        {
            string next = current.Length == 0 ? word : current + " " + word;
            if (current.Length > 0 && measure(next) > maxWidth)
            {
                lines.Add(current);
                current = word;
            }
            else
            {
                current = next;
            }
        }

        if (current.Length > 0)
            lines.Add(current);

        return lines;
    }
}
