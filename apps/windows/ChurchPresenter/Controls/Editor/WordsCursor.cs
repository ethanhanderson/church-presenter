using System.Globalization;
using ChurchPresenter.Controls.Rendering;

namespace ChurchPresenter.Controls.Editor;

/// <summary>A step of the cursor in some words.</summary>
enum CursorStep { Left, Right, WordLeft, WordRight, Up, Down, LineStart, LineEnd, Start, End }

/// <summary>Where the cursor goes from a place in some words.</summary>
static class WordsCursor
{
    /// <param name="goal">Where Up and Down want to be in a line. It stays through a short line, and all other steps forget it.</param>
    internal static int Go(string text, WordsLayout at, int index, CursorStep step, ref double? goal)
    {
        if (step is CursorStep.Up or CursorStep.Down)
        {
            goal ??= at.Cursor(index).X;
            int line = at.LineOf(index) + (step == CursorStep.Up ? -1 : 1);
            return line < 0 ? 0 : line >= at.Lines.Count ? text.Length : at.IndexIn(line, goal.Value);
        }
        goal = null;
        return step switch
        {
            CursorStep.Left => Before(text, index),
            CursorStep.Right => index >= text.Length ? index : index + StringInfo.GetNextTextElementLength(text, index),
            CursorStep.WordLeft => WordBefore(text, index),
            CursorStep.WordRight => WordAfter(text, index),
            CursorStep.LineStart => at.Lines[at.LineOf(index)].Start,
            CursorStep.LineEnd => at.Lines[at.LineOf(index)].End,
            CursorStep.Start => 0,
            _ => text.Length,
        };
    }

    /// <summary>A letter can have several parts, such as an accent, and the cursor does not go between them.</summary>
    static int Before(string text, int index)
    {
        int at = 0;
        while (at < index && at + StringInfo.GetNextTextElementLength(text, at) is var next && next < index) at = next;
        return at;
    }

    static bool IsWord(char c) => char.IsLetterOrDigit(c) || c is '\'' or '’' or '_' || char.IsSurrogate(c);

    static int WordBefore(string text, int index)
    {
        while (index > 0 && !IsWord(text[index - 1])) index--;
        while (index > 0 && IsWord(text[index - 1])) index--;
        return index;
    }

    static int WordAfter(string text, int index)
    {
        while (index < text.Length && IsWord(text[index])) index++;
        while (index < text.Length && !IsWord(text[index])) index++;
        return index;
    }

    /// <summary>The word that a place touches. Its length is 0 when there is none.</summary>
    internal static (int Start, int Length) WordAt(string text, int index)
    {
        int start = index, end = index;
        while (start > 0 && IsWord(text[start - 1])) start--;
        while (end < text.Length && IsWord(text[end])) end++;
        return (start, end - start);
    }

    /// <summary>The line that the writer made and that has this place.</summary>
    internal static (int Start, int Length) LineAt(string text, int index)
    {
        int start = index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1, end = text.IndexOf('\n', index);
        return (start, (end < 0 ? text.Length : end) - start);
    }
}
