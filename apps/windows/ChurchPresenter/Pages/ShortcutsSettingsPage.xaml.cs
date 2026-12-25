using System.Collections.ObjectModel;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>One line of the page: a command, a macro or a slide group, with its key.</summary>
public sealed class KeyRow(object source) : Observable
{
    public object Source { get; } = source;
    AppCommand? Command => Source as AppCommand;
    public bool IsFixed => Command is { IsFixed: true };
    public string Name => Command?.Name ?? ((IContent)Source).Name;
    public string Key => Shortcuts.KeyOf(Source);
    public string Without => Source is SlideGroup ? "Each song picks one" : "No key";
    public bool IsChanged => Command is { } c && Shortcuts.IsChanged(c);
    public string Note => !IsChanged ? "" : Command!.Default.Length > 0 ? $"Customized. It started with {Command.Default}." : "Customized. It started with no key.";
    public string ResetText => Command is { Default.Length: > 0 } c ? $"Reset to {c.Default}" : "Reset to no key";
    /// <summary>For a group: the presentations where a slide has its key.</summary>
    public IReadOnlyList<string> Slides { get; set; } = [];
    public string Conflict => string.Join(". ", new[]
    {
        string.Join(", ", (IsFixed ? [] : Shortcuts.Users(Key, Source)).Select(u => u.Name)) is { Length: > 0 } others ? $"Also the key of {others}" : "",
        Slides.Count > 0 ? $"Also the hot key of a slide, which goes first, in {Shortcuts.Some(Slides)}" : "",
    }.Where(t => t.Length > 0));
    public string Spoken => string.Join(", ", new[] { Name, Key.Length > 0 ? Key : Without, IsFixed ? "cannot change" : "", Note, Conflict }.Where(t => t.Length > 0));

    public void Refresh() { foreach (var p in new[] { nameof(Name), nameof(Key), nameof(IsChanged), nameof(Note), nameof(Conflict), nameof(Spoken) }) Raise(p); }
    public static Visibility HasNone(string key) => key.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
    public static Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    public override string ToString() => Spoken;
}

/// <summary>The rows of one place where keys work. All has every row, and Rows has those that the filter lets through.</summary>
public sealed record KeySection(string Title, List<KeyRow> All)
{
    public ObservableCollection<KeyRow> Rows { get; } = [];
}

/// <summary>Settings › Keyboard shortcuts: each command, macro and slide group with its key.</summary>
public sealed partial class ShortcutsSettingsPage : Page
{
    List<KeySection> _all = [];
    readonly ObservableCollection<KeySection> _shown = [];

    public ShortcutsSettingsPage()
    {
        InitializeComponent();
        Sections.ItemsSource = _shown;
        Loaded += (_, _) => { Shortcuts.Changed += Refresh; Library.Changed += Fill; LiveState.Current.Macros.CollectionChanged += OnMacros; Fill(); };
        Unloaded += (_, _) => { Shortcuts.Changed -= Refresh; Library.Changed -= Fill; LiveState.Current.Macros.CollectionChanged -= OnMacros; };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Shortcuts);

    void OnMacros(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Fill();

    /// <summary>Makes the rows. A row that is there already stays, so the list keeps its place and its focus.</summary>
    void Fill()
    {
        var known = _all.SelectMany(s => s.All).ToDictionary(r => r.Source);
        KeySection Section(string title, IEnumerable<object> sources)
        {
            var rows = sources.Select(s => known.GetValueOrDefault(s) ?? new KeyRow(s)).ToList();
            return _all.Find(s => s.Title == title && s.All.SequenceEqual(rows)) ?? new(title, rows);
        }
        KeySection Area(string title, KeyArea area) => Section(title, Shortcuts.Commands.Where(c => c.Area == area));
        ReadSlides(GroupCatalog.All.Select(g => known.GetValueOrDefault(g) ?? (known[g] = new KeyRow(g))));
        _all = [Area("Every page", KeyArea.Everywhere), Area("Show page", KeyArea.Show), Section("Slide groups, on the Show page", GroupCatalog.All), Section("Macros, on every page", LiveState.Current.Macros), Area("Edit page", KeyArea.Edit), Area("Lists", KeyArea.Lists)];
        Refresh();
    }

    /// <summary>Finds the slides that have the key of a group. It reads the library, so it runs when a key can have changed and not at each letter of a search.</summary>
    static void ReadSlides(IEnumerable<KeyRow> groups)
    {
        var rows = groups.ToList();
        var slides = AppLibrary.SlidesWithKey(rows.Select(r => (SlideGroup)r.Source).Where(g => g.Shortcut.Length == 1).Select(g => (g, g.Shortcut[0])).ToList());
        foreach (var r in rows) r.Slides = slides[((SlideGroup)r.Source).Id].ToList();
    }

    /// <summary>Shows the rows that the search and the filter let through.</summary>
    void Refresh()
    {
        if (_all.Count == 0) return; // The filter picks its first item while the page is being made.
        var rows = _all.SelectMany(s => s.All).ToList();
        foreach (var r in rows) r.Refresh();
        ResetAll.IsEnabled = rows.Any(r => r.IsChanged);
        int conflicts = rows.Count(r => r.Conflict.Length > 0);
        ConflictsTab.Text = conflicts > 0 ? $"Conflicts ({conflicts})" : "Conflicts";
        var words = Find.Text.Trim();
        bool Fits(KeyRow r) => (r.Name.Contains(words, StringComparison.CurrentCultureIgnoreCase) || r.Key.Contains(words, StringComparison.OrdinalIgnoreCase))
            && (Filters.SelectedItem == ChangedTab ? r.IsChanged : Filters.SelectedItem == NoneTab ? r.Key.Length == 0 : Filters.SelectedItem != ConflictsTab || r.Conflict.Length > 0);
        foreach (var s in _all) Put(s.Rows, s.All.Where(Fits).ToList());
        Put(_shown, _all.Where(s => s.Rows.Count > 0).ToList());
        Nothing.Visibility = _shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Nothing.Text = words.Length > 0 ? $"Nothing here has “{words}” in its name or its key." : Filters.SelectedItem == ChangedTab ? "Each command has the key that it started with." : Filters.SelectedItem == ConflictsTab ? "Each key has one use." : "Everything has a key.";
    }

    static void Put<T>(ObservableCollection<T> list, List<T> next)
    {
        if (list.SequenceEqual(next)) return;
        list.Clear();
        foreach (var x in next) list.Add(x);
    }

    void OnFind(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => Refresh();
    void OnFilter(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => Refresh();

    async void OnRow(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not KeyRow { IsFixed: false } row) return;
        await KeyDialog.ShowAsync(XamlRoot, row.Source);
        if (row.Source is SlideGroup) ReadSlides(_all.SelectMany(s => s.All).Where(r => r.Source is SlideGroup));
        Refresh();
        if (sender is ListView list && list.ContainerFromItem(row) is ListViewItem item) item.Focus(FocusState.Programmatic);
    }

    void OnReset(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: KeyRow { Source: AppCommand c } } at) return;
        void Go() { Shortcuts.Assign(c, c.Default); Refresh(); }
        var others = Shortcuts.Users(c.Default, c).Select(u => $"“{u.Name}”").ToList();
        if (others.Count == 0) Go(); else Ask.Confirm(at, $"{string.Join(" and ", others)} has {c.Default} now. If you reset “{c.Name}”, it loses that key.", "Reset", Go);
    }

    void OnResetAll(object sender, RoutedEventArgs e)
    {
        int count = _all.SelectMany(s => s.All).Count(r => r.IsChanged);
        // A macro can have a key that a command gave up.
        var lose = LiveState.Current.Macros.Where(m => Shortcuts.Users(m.Shortcut, m, c => c.Default).Any(u => u.Source is AppCommand)).ToList();
        var text = $"{(count == 1 ? "One command gets the key that it" : $"{count} commands get the key that they")} started with. ";
        text += lose.Count > 0 ? $"{string.Join(", ", lose.Select(m => $"“{m.Name}”"))} {(lose.Count == 1 ? "loses its key" : "lose their keys")}. Other macros and slide groups keep theirs." : "Macros and slide groups keep their keys.";
        Ask.Confirm(ResetAll, text, "Reset all", () =>
        {
            foreach (var m in lose) Shortcuts.Assign(m, "");
            Shortcuts.Changes = new Dictionary<string, string>();
        });
    }
}
