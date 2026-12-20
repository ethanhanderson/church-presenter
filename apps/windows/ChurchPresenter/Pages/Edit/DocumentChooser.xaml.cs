using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

/// <summary>Where a chooser card comes from; the filter shows one source or all of them.</summary>
public enum ChooserSource { Service = 1, Library, Themes, Props, Stage }

/// <summary>One card on the chooser. Open returns the target to edit; for a library entry it first adds the entry to the service.</summary>
public sealed class ChooserEntry
{
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Glyph { get; init; } = "";
    public ChooserSource Source { get; init; }
    public Func<object> Open { get; init; } = null!;
}

/// <summary>The new-tab page. Raises <see cref="Picked"/> with the target the user chose or made.</summary>
public sealed partial class DocumentChooser : UserControl
{
    public event Action<object>? Picked;

    public DocumentChooser()
    {
        InitializeComponent();
        Search.TextChanged += (_, _) => Fill();
        Search.QuerySubmitted += (_, _) => { if (Results.Items.FirstOrDefault() is ChooserEntry e) Choose(e); };
        Filter.SelectionChanged += (_, _) => Fill();
        Results.ItemClick += (_, e) => Choose((ChooserEntry)e.ClickedItem);
        NewPresentation.Click += (_, _) => Picked?.Invoke(MakePresentation());
        NewTheme.Click += (_, _) => Picked?.Invoke(Make(ThemeCatalog.All, ThemeCatalog.Blank(), "New theme"));
        NewProp.Click += (_, _) => Picked?.Invoke(Make(ShowPage.PropCatalog, PropsEditor.Blank(), "New prop"));
        NewStage.Click += (_, _) => Picked?.Invoke(Make(StageLayout.All, StageLayout.Blank(), "New stage layout"));
    }

    /// <summary>Shows the chooser fresh: empty search with focus, all sources, current contents.</summary>
    public void Activated()
    {
        Search.Text = "";
        Filter.SelectedItem = Filter.Items[0];
        Fill();
        DispatcherQueue.TryEnqueue(() => Search.Focus(FocusState.Programmatic));
    }

    void Choose(ChooserEntry e) => Picked?.Invoke(e.Open());

    void Fill()
    {
        var source = Filter.Items.IndexOf(Filter.SelectedItem);
        var q = Search.Text.Trim();
        var rows = Entries().Where(e => (source <= 0 || (int)e.Source == source) && (q.Length == 0 || e.Title.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        Results.ItemsSource = rows;
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    static IEnumerable<ChooserEntry> Entries()
    {
        var live = LiveState.Current;
        var items = EditSession.TextItems;
        foreach (var i in items)
            yield return new() { Title = i.Title, Detail = $"In this service · {i.Section}", Glyph = Glyphs.Of(EditDocument.For(i)), Source = ChooserSource.Service, Open = () => i };
        foreach (var e in Library.All.Where(e => e.Kind != ItemKind.Media && !items.Any(i => i.Title == e.Title)))
            yield return new() { Title = e.Title, Detail = $"{e.KindName} · opens into this service", Glyph = e.Kind == ItemKind.Song ? Glyphs.Song : e.Kind == ItemKind.Scripture ? Glyphs.Scripture : Glyphs.Presentation, Source = ChooserSource.Library, Open = () => AddFromLibrary(e) };
        foreach (var t in ThemeCatalog.All)
            yield return new() { Title = t.Name, Detail = t.Slides.Count == 1 ? "Theme · 1 slide" : $"Theme · {t.Slides.Count} slides", Glyph = Glyphs.Theme, Source = ChooserSource.Themes, Open = () => t };
        foreach (var p in ShowPage.PropCatalog)
            yield return new() { Title = p.Name, Detail = $"Prop · {p.Meta}", Glyph = Glyphs.Prop, Source = ChooserSource.Props, Open = () => p };
        foreach (var l in StageLayout.All)
            yield return new() { Title = l.Name, Detail = $"Stage layout · {l.Detail}", Glyph = Glyphs.Stage, Source = ChooserSource.Stage, Open = () => l };
    }

    /// <summary>Adds a new item to the end of its list as one undo step. Undo removes it, and the Edit page then closes its tab.</summary>
    static T Make<T>(IList<T> list, T item, string name)
    {
        UndoStack.Edit.Do(name, () => list.Add(item), () => list.Remove(item));
        return item;
    }

    /// <summary>Adds a one-slide presentation to the end of the service as one undo step.</summary>
    static ServiceItem MakePresentation()
    {
        var live = LiveState.Current;
        var title = "New presentation";
        for (var n = 2; live.Items.Any(i => i.Title == title); n++) title = $"New presentation {n}";
        return AddUndoable(new LibraryEntry { Title = title, Kind = ItemKind.Presentation, Slides = 1 }, "New presentation");
    }

    /// <summary>Opening a library entry adds it to the service; undo takes it out again, which also closes its tab.</summary>
    static ServiceItem AddFromLibrary(LibraryEntry e) => AddUndoable(e, $"Add {e.Title}");

    static ServiceItem AddUndoable(LibraryEntry e, string name)
    {
        var live = LiveState.Current;
        var item = live.AddToService(e);
        var section = live.Service.First(s => s.Contains(item));
        UndoStack.Edit.Record(name,
            () => { if (!section.Contains(item)) section.Add(item); live.RebuildSlides(); },
            () => { section.Remove(item); live.RebuildSlides(); });
        return item;
    }
}
