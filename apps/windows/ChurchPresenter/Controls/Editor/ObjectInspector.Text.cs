using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

// The words and the font.
public sealed partial class ObjectInspector
{
    /// <summary>The fonts on this computer, read once.</summary>
    static readonly Lazy<string[]> s_fonts = new(() =>
        [.. Microsoft.Graphics.Canvas.Text.CanvasTextFormat.GetSystemFontFamilies().Distinct().Order(StringComparer.CurrentCultureIgnoreCase)]);

    CanvasObject? _wordsTarget;
    string _wordsBefore = "";

    void ShowText(List<CanvasObject> on)
    {
        if (_shown is [var one] && Lines(InsWords.Text) != one.Text) InsWords.Text = one.Text;
        bool same = Same(on, o => o.FontFamily);
        // A font that is not on this computer stays on the object (the show may run on another PC) and gets a warning.
        string name = on[0].FontFamily;
        var installed = s_fonts.Value.FirstOrDefault(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase));
        InsFont.SelectedItem = same ? installed : null;
        InsFont.PlaceholderText = same ? name : "Mixed";
        FontMissing.Visibility = Ui.Vis(same && installed is null);
        FontMissingText.Text = $"{name} is not on this computer, so the screens use a stand-in font.";
    }

    void OnFont(object s, SelectionChangedEventArgs e)
    {
        if (InsFont.SelectedItem is string f) Change("font", "Change font", IsText, o => o.FontFamily, (o, v) => o.FontFamily = v, (_, _) => f, true);
    }

    void OnWords(object s, TextChangedEventArgs e)
    {
        if (!_loading && _shown is [{ Kind: CanvasKind.Text, IsLocked: false } t] && t.Text != Lines(InsWords.Text)) t.Text = Lines(InsWords.Text);
    }

    // A TextBox gives "\r" line breaks. Slides keep "\n", so the line checks and Reflow see each line.
    static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    void OnWordsFocus(object s, RoutedEventArgs e) => (_wordsTarget, _wordsBefore) = (Target, Target?.Text ?? "");

    /// <summary>One undo step for a whole typing session in the box, from focus to focus loss.</summary>
    void OnWordsLost(object s, RoutedEventArgs e)
    {
        if (_wordsTarget is not { } t) return;
        string before = _wordsBefore, after = t.Text;
        _wordsTarget = null;
        if (before == after) return;
        UndoStack.Edit.Record("Change words", () => t.Text = after, () => t.Text = before);
    }

    void OnLiveTextOpening(object? sender, object e)
    {
        LiveTextMenu.Items.Clear();
        foreach (var p in LiveParts.All.Where(p => p.OnSlides || !IsForSlide)) LiveTextMenu.Items.Add(BinMenu.Command(p.Name, p.Glyph, true, () => PutInWords(p.Text)));
        if (LiveState.Current.Timers.Count > 0) LiveTextMenu.Items.Add(new MenuFlyoutSeparator());
        foreach (var t in LiveState.Current.Timers) LiveTextMenu.Items.Add(BinMenu.Command(t.Name, "\uE916", true, () => PutInWords($"{{timer:{t.Name}}}")));
    }

    /// <summary>Puts a live part where the cursor was, in place of the words that were selected.</summary>
    void PutInWords(string part)
    {
        if (_shown is not [{ IsLocked: false } t]) return;
        int at = Math.Min(InsWords.SelectionStart, t.Text.Length), end = Math.Min(at + InsWords.SelectionLength, t.Text.Length);
        string text = t.Text[..at] + part + t.Text[end..];
        Change("live text", "Insert live text", IsText, o => o.Text, (o, v) => o.Text = v, (_, _) => text, true);
        Refresh();
        InsWords.Focus(FocusState.Programmatic);
        InsWords.Select(at + part.Length, 0);
    }
}
