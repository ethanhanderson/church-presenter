using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

// The words and the font.
public sealed partial class ObjectInspector
{
    CanvasObject? _wordsTarget;
    (string Text, IReadOnlyList<TextMark> Marks) _wordsBefore;

    void ShowText(List<CanvasObject> on)
    {
        if (_shown is [var one] && Lines(InsWords.Text) != one.Text) InsWords.Text = one.Text;
        OwnLook.Visibility = Ui.Vis(on.Exists(o => o.Marks.Count > 0));
        bool same = Same(on, o => o.FontFamily);
        // A font that is not on this computer stays on the object (the show may run on another PC) and gets a warning.
        string name = on[0].FontFamily;
        InsFont.Show(same ? name : null);
        bool missing = same && !FontFacts.Has(name);
        FontMissing.Visibility = Ui.Vis(missing);
        if (missing) ShowMissing(name);
        ShowWeights(on, same);
    }

    string _missing = "";

    void ShowMissing(string name)
    {
        var place = LibraryFonts.Find(name)?.Place;
        _missing = name;
        FontMissingText.Text = place == FontPlace.Waits ? $"{name} is installed. ChurchPresenter shows it after its next start." : $"{name} is not on this computer, so the screens use a stand-in font.";
        FontInstall.Visibility = Ui.Vis(place == FontPlace.Stored);
    }

    /// <summary>The library looked for its fonts, or one was installed.</summary>
    void OnFontsFound() { if (FontMissing.Visibility == Visibility.Visible) ShowMissing(_missing); }

    void OnInstallFont(object s, RoutedEventArgs e) { if (LibraryFonts.Find(_missing) is { } font) FontDialog.ShowAsync(XamlRoot, new[] { font }).Watch(); }

    /// <summary>The numbers behind the rows of the weights.</summary>
    List<int> _weights = [], _widths = [];

    void ShowWeights(List<CanvasObject> on, bool same)
    {
        // A font of the list can have fewer weights than an object asks for. The object keeps its own, and it is in the list too.
        IEnumerable<int> has = same && FontFacts.Has(on[0].FontFamily) && FontFacts.Of(on[0].FontFamily).Weights is { Count: > 0 } known ? known : new[] { 400, 600, 700 };
        var weights = has.Concat(on.Select(o => o.ShownWeight)).Distinct().Order().ToList();
        if (!weights.SequenceEqual(_weights) || InsWeight.ItemsSource is null) { _weights = weights; InsWeight.ItemsSource = weights.Select(FontFacts.WeightName).ToList(); }
        InsWeight.PlaceholderText = "Mixed";
        InsWeight.SelectedIndex = Same(on, o => o.ShownWeight) ? _weights.IndexOf(on[0].ShownWeight) : -1;
    }

    void OnWeight(object s, SelectionChangedEventArgs e)
    {
        if (InsWeight.SelectedIndex is >= 0 and var i) Change("weight", "Change weight", IsText, o => o.ShownWeight, (o, v) => o.ShownWeight = v, (_, _) => _weights[i], true);
    }

    void OnFont(string name, bool done) => Change("font", "Change font", IsText, o => o.FontFamily, (o, v) => o.FontFamily = v, (_, _) => name, done);

    /// <summary>The fonts of what is open here and of the themes, so one presentation does not end with many.</summary>
    IEnumerable<string> FontsInUse() => (Selection?.Objects ?? []).Concat(ThemeCatalog.All.SelectMany(t => t.Slides).SelectMany(s => s.Objects)).Where(IsText).Select(o => o.FontFamily);

    void OnClearMarks(object s, RoutedEventArgs e) => Change("marks", "Clear the look of some words", IsText, o => o.Marks, (o, v) => o.Marks = v, (_, _) => [], true);

    // ---- Type details ----

    void OnDetails(object? s, object e)
    {
        var on = _shown.Where(IsText).ToList();
        if (on.Count == 0) return;
        bool one = Same(on, o => o.FontFamily) && FontFacts.Has(on[0].FontFamily);
        var font = one ? FontFacts.Of(on[0].FontFamily) : null;
        _loading = true;
        _widths = (font?.Widths ?? []).Concat(on.Select(o => o.FontWidth)).Distinct().Order().ToList();
        InsWidth.ItemsSource = _widths.Select(w => FontFacts.WidthNames[w]).ToList();
        InsWidth.PlaceholderText = "Mixed";
        InsWidth.SelectedIndex = Same(on, o => o.FontWidth) ? _widths.IndexOf(on[0].FontWidth) : -1;
        InsWidth.Visibility = Ui.Vis(_widths.Count > 1);
        FeatureRows.Children.Clear();
        // What an object has already can always go away, also when the font does not know it.
        foreach (var tag in (font?.Features ?? []).Concat(on.SelectMany(o => o.Features)).Distinct())
        {
            var box = new CheckBox { Content = FontFacts.NameOf(tag), IsChecked = Same(on, o => o.Features.Contains(tag)) ? on[0].Features.Contains(tag) : null };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(box, $"Type_{tag}");
            box.Click += (_, _) =>
            {
                bool has = box.IsChecked == true;
                Change($"type {tag}", "Change type details", IsText, o => o.Features, (o, v) => o.Features = v, (_, was) => was.Where(f => f != tag).Concat(has ? new[] { tag } : Array.Empty<string>()).ToList(), true);
            };
            FeatureRows.Children.Add(box);
        }
        NoDetails.Visibility = Ui.Vis(_widths.Count <= 1 && FeatureRows.Children.Count == 0);
        _loading = false;
    }

    void OnWidth(object s, SelectionChangedEventArgs e)
    {
        if (InsWidth.SelectedIndex is >= 0 and var i) Change("width", "Change width of the letters", IsText, o => o.FontWidth, (o, v) => o.FontWidth = v, (_, _) => _widths[i], true);
    }

    void OnWords(object s, TextChangedEventArgs e)
    {
        if (!_loading && _shown is [{ Kind: CanvasKind.Text, IsLocked: false } t] && t.Text != Lines(InsWords.Text)) t.Text = Lines(InsWords.Text);
    }

    // A TextBox gives "\r" line breaks. Slides keep "\n", so the line checks and Reflow see each line.
    static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    void OnWordsFocus(object s, RoutedEventArgs e) => (_wordsTarget, _wordsBefore) = (Target, Target?.Said ?? ("", []));

    /// <summary>One undo step for a whole typing session in the box, from focus to focus loss.</summary>
    void OnWordsLost(object s, RoutedEventArgs e)
    {
        if (_wordsTarget is not { } t) return;
        var (before, after) = (_wordsBefore, t.Said);
        _wordsTarget = null;
        if (before.Text == after.Text) return;
        UndoStack.Edit.Record("Change words", () => t.Said = after, () => t.Said = before);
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
        Change("live text", "Insert live text", IsText, o => o.Said, (o, v) => o.Said = v, (o, was) => (text, TextMarks.After(was.Marks, was.Text, text)), true);
        Refresh();
        InsWords.Focus(FocusState.Programmatic);
        InsWords.Select(at + part.Length, 0);
    }
}
