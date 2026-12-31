using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

public sealed partial class ScriptureLookup : UserControl
{
    Passage _passage = Scripture.All[0];

    /// <summary>Raised when the selection changes, so hosts can enable their buttons.</summary>
    public event Action? SelectionChanged;

    public ScriptureLookup()
    {
        InitializeComponent();
        TranslationBox.ItemsSource = Scripture.Translations;
        RecentList.ItemsSource = Scripture.Recent;
        // The list is shared and outlives this control; follow it only while on screen.
        Loaded += (_, _) => { Scripture.Recent.CollectionChanged += OnRecentChanged; UpdateRecent(); };
        Unloaded += (_, _) => Scripture.Recent.CollectionChanged -= OnRecentChanged;
        ShowOptions(ScriptureOptions.Last);
        UpdateRecent();
        Load("John 3:16–21");
    }

    void OnRecentChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => UpdateRecent();

    public string TranslationName => (string)TranslationBox.SelectedItem;
    public List<Verse> SelectedVerses => VerseList.SelectedItems.Cast<Verse>().OrderBy(v => v.Number).ToList();
    public string Reference => Scripture.Reference(_passage, SelectedVerses);
    public bool HasSelection => VerseList.SelectedItems.Count > 0;

    /// <summary>The slide options as the menu shows them.</summary>
    public ScriptureOptions Options => new(
        Per3.IsChecked ? 3 : Per2.IsChecked ? 2 : 1, NumbersItem.IsChecked, ReferenceItem.IsChecked);

    /// <summary>
    /// Opens a chapter and selects the verses in the reference, or the whole chapter when it names none. A reference that the app has not
    /// shows no verses, so nobody adds another passage than the typed one.
    /// </summary>
    public void Load(string reference)
    {
        if (RefBox.Text != reference) RefBox.Text = reference;
        Show(reference);
    }

    void Show(string reference)
    {
        var p = Scripture.Match(reference, out var verses);
        if (p is null) Heading.Text = reference.Trim().Length == 0 ? "Type a reference" : $"“{reference.Trim()}” is not in this app";
        else (_passage, Heading.Text) = (p, p.Heading);
        VerseList.ItemsSource = p?.Verses;
        VerseList.SelectedItems.Clear();
        foreach (var v in verses) VerseList.SelectedItems.Add(v);
        if (verses.Count > 0) VerseList.ScrollIntoView(verses[0]);
        UpdateCount();
    }

    public void FocusReference() => RefBox.Focus(FocusState.Programmatic);

    void ShowOptions(ScriptureOptions o)
    {
        Per1.IsChecked = o.VersesPerSlide <= 1;
        Per2.IsChecked = o.VersesPerSlide == 2;
        Per3.IsChecked = o.VersesPerSlide >= 3;
        NumbersItem.IsChecked = o.VerseNumbers;
        ReferenceItem.IsChecked = o.ReferenceOnSlide;
    }

    void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        ScriptureOptions.Last = Options;
        UpdateCount();
    }

    void UpdateRecent() => RecentRow.Visibility = Scripture.Recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    void OnRecentClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string reference) Load(reference);
    }

    void OnRefTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        sender.ItemsSource = Scripture.Suggestions(sender.Text.Trim()).ToList();
        // The verses follow the typing, so the button under them always adds what the box says.
        Show(sender.Text);
    }

    void OnRefSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) => Load(args.ChosenSuggestion as string ?? args.QueryText);

    void OnVersesChanged(object sender, SelectionChangedEventArgs e) => UpdateCount();

    /// <summary>"3 verses · 2 slides": the slide count is what the operator steps through live.</summary>
    void UpdateCount()
    {
        int n = VerseList.SelectedItems.Count;
        int slides = (n + Options.VersesPerSlide - 1) / Options.VersesPerSlide;
        CountText.Text = n == 0 ? "No verses selected" : $"{(n == 1 ? "1 verse" : $"{n} verses")} · {(slides == 1 ? "1 slide" : $"{slides} slides")}";
        SelectionChanged?.Invoke();
    }
}
