using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

/// <summary>Where a chooser card comes from; the filter shows one source or all of them.</summary>
public enum ChooserSource { Service = 1, Library, Themes, Props, Masks, Stage, Shaders }

/// <summary>One card on the chooser. Open returns the target to edit; for a library entry it first adds the entry to the service.</summary>
public sealed record ChooserEntry
{
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Glyph { get; init; } = "";
    public ChooserSource Source { get; init; }
    /// <summary>What the card draws: a SlideItem, ThemeSlide, PropItem, Mask, StageLayout or Shader, or null for a target with nothing to draw.</summary>
    public object? Look { get; init; }
    public Func<object> Open { get; init; } = null!;
    /// <summary>The presentation in the library, for the search.</summary>
    public Guid? Id { get; init; }
}

/// <summary>Picks the preview for a card's Look, so each kind draws as it does on its own page.</summary>
public sealed partial class LookSelector : DataTemplateSelector
{
    public DataTemplate? Slide { get; set; }
    public DataTemplate? Theme { get; set; }
    public DataTemplate? Prop { get; set; }
    public DataTemplate? Stage { get; set; }
    public DataTemplate? Shader { get; set; }
    public DataTemplate? Mask { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item switch
    {
        SlideItem => Slide,
        ThemeSlide => Theme,
        PropItem => Prop,
        StageLayout => Stage,
        Data.Shader => Shader,
        Data.Mask => Mask,
        _ => null,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}

/// <summary>The new-tab page. Raises <see cref="Picked"/> with the target the user chose or made, and the view to open it in.</summary>
public sealed partial class DocumentChooser : UserControl
{
    public event Action<object, PresentationView?>? Picked;

    public DocumentChooser()
    {
        InitializeComponent();
        Search.TextChanged += (_, _) => Fill();
        Search.QuerySubmitted += (_, _) => { if (Results.Items.FirstOrDefault() is ChooserEntry e) Choose(e); };
        Filter.SelectionChanged += (_, _) => Fill();
        Results.ItemClick += (_, e) => Choose((ChooserEntry)e.ClickedItem);
        BrowseLibrary.Click += async (_, _) =>
        {
            await Controls.LibraryDialog.ShowAsync(XamlRoot, Controls.LibraryHost.Edit);
            Fill(); // The library can rename, copy and delete.
        };
        NewPresentation.Click += async (_, _) => { if (await Edit.NewPresentation.ShowAsync(XamlRoot) is { } item) Pick(AddToService(item, "New presentation")); };
        NewText.Click += async (_, _) => { if (await NewFromText.ShowAsync(XamlRoot) is { } made) Pick(AddToService(made.Item, "New from text", folder: made.Folder), PresentationView.Reflow); };
        NewSlides.Click += async (_, _) => { if (await Controls.Ask.PowerPointAsync(this) is { } file && await NewFromPowerPoint.ShowAsync(XamlRoot, file) is { } item) Pick(item); };
        NewTheme.Click += (_, _) => Pick(Make(ThemeCatalog.All, ThemeCatalog.Blank(), "New theme"));
        NewProp.Click += (_, _) => Pick(Make(PropCatalog.All, PropsEditor.Blank(), "New prop"));
        NewMask.Click += (_, _) => { var m = Mask.Blank(); ContentLists.Add("New mask", m); Pick(m); };
        NewStage.Click += (_, _) => Pick(Make(StageLayout.All, StageLayout.Blank(), "New stage layout"));
        NewShader.Click += (_, _) => MakeShader(ShaderUse.Background);
        NewFilter.Click += (_, _) => MakeShader(ShaderUse.Filter);
        NewTransition.Click += (_, _) => MakeShader(ShaderUse.Transition);
        NewMaterial.Click += (_, _) => MakeShader(ShaderUse.Shape);
        NewPreset.Click += (_, _) => { var p = ShaderCatalog.Preset("New preset", []); ContentLists.Add("New preset", p); Pick(p); };
    }

    /// <summary>Shows the chooser fresh: empty search with focus, all sources, current contents.</summary>
    public void Activated()
    {
        Search.Text = "";
        Filter.SelectedItem = Filter.Items[0];
        Fill();
        DispatcherQueue.TryEnqueue(() => Search.Focus(FocusState.Programmatic));
    }

    void Pick(object target, PresentationView? view = null) => Picked?.Invoke(target, view);
    void Choose(ChooserEntry e) => Pick(e.Open());

    void Fill() => Show(Rows());

    List<ChooserEntry> Rows()
    {
        var source = Filter.Items.IndexOf(Filter.SelectedItem);
        var q = Search.Text.Trim();
        // What is in the library is also found by its words, and comes in the order of the search.
        var found = q.Length == 0 ? [] : LibrarySearch.Find(q).Select((h, at) => (h, at)).ToDictionary(x => x.h.Entry.Id);
        var cards = Entries().Where(e => source <= 0 || (int)e.Source == source).Select(e => (Entry: e, Found: e.Id is { } id && found.TryGetValue(id, out var f) ? f : default))
            .Where(x => q.Length == 0 || x.Found.h is not null || x.Entry.Title.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Entry.Source).ThenBy(x => x.Found.at).ToList();
        // One card for each song of the library. The editor has a menu with its other versions.
        return SongVersions.OnePerSong(cards, x => x.Entry is { Source: ChooserSource.Library, Id: { } id } ? Library.Find(id) : null, x => x.Found.h?.Rank ?? 0)
            .Select(x => x.Found.h?.Line is { Length: > 0 } line ? x.Entry with { Detail = $"“{line}”" } : x.Entry).ToList();
    }

    void Show(List<ChooserEntry> rows)
    {
        Results.ItemsSource = rows;
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Follows an edit from outside, such as the undo of an import. The list keeps its place when it has the same rows.</summary>
    public void Refresh()
    {
        if (Visibility != Visibility.Visible) return;
        var rows = Rows();
        if (Results.ItemsSource is not List<ChooserEntry> was || !was.Select(e => (e.Title, e.Detail)).SequenceEqual(rows.Select(e => (e.Title, e.Detail)))) Show(rows);
    }

    /// <summary>The first slide that an item plays, as its preview.</summary>
    static SlideItem? FirstSlide(ServiceItem item) => SongEdit.Playing(item).FirstOrDefault() is { } s ? new SlideItem { Slide = s } : null;

    static IEnumerable<ChooserEntry> Entries()
    {
        var live = LiveState.Current;
        var items = EditSession.TextItems.DistinctBy(i => i.Id).ToList(); // A song that comes twice is one presentation.
        foreach (var i in items)
            yield return new() { Title = i.Title, Detail = $"In this service · {(SongVersions.LabelOf(i) is { Length: > 0 } version ? version : i.Section)}", Glyph = Glyphs.Of(EditDocument.For(i)), Source = ChooserSource.Service, Look = FirstSlide(i), Open = () => i, Id = i.Id };
        foreach (var e in Library.All.Where(e => e.Kind is not (ItemKind.Media or ItemKind.Cue) && !items.Any(i => i.Id == e.Id)))
            yield return new() { Title = e.Title, Id = e.Id, Detail = $"{e.KindName} · {(SongVersions.Of(e).Count is > 1 and var n ? $"{SongVersions.Label(e)}, 1 of {n} versions" : e.Folder.Length > 0 ? e.Folder : "in the library")}", Glyph = e.Kind == ItemKind.Song ? Glyphs.Song : e.Kind == ItemKind.Scripture ? Glyphs.Scripture : Glyphs.Presentation, Source = ChooserSource.Library, Look = FirstSlide(Library.Look(e)), Open = () => Library.Open(e) };
        foreach (var t in ThemeCatalog.All)
            yield return new() { Title = t.Name, Detail = t.Slides.Count == 1 ? "Theme · 1 slide" : $"Theme · {t.Slides.Count} slides", Glyph = Glyphs.Theme, Source = ChooserSource.Themes, Look = t.Slides.FirstOrDefault(), Open = () => t };
        foreach (var p in PropCatalog.All)
            yield return new() { Title = p.Name, Detail = $"Prop · {p.Meta}", Glyph = Glyphs.Prop, Source = ChooserSource.Props, Look = p, Open = () => p };
        foreach (var m in MaskCatalog.All)
            yield return new() { Title = m.Name, Detail = $"Mask · {m.Meta}", Glyph = Glyphs.Mask, Source = ChooserSource.Masks, Look = m, Open = () => m };
        foreach (var l in StageLayout.All)
            yield return new() { Title = l.Name, Detail = $"Stage layout · {l.Detail}", Glyph = Glyphs.Stage, Source = ChooserSource.Stage, Look = l, Open = () => l };
        foreach (var s in ShaderCatalog.All.OrderBy(s => s.Use))
            yield return new() { Title = s.Name, Detail = s.Use switch { ShaderUse.Filter => s.IsPreset ? "Preset of filters" : "Filter", ShaderUse.Transition => "Transition", ShaderUse.Shape => "Shape material", _ => s.Layers.Count == 1 ? "Shader · 1 layer" : $"Shader · {s.Layers.Count} layers" }, Glyph = s.Use switch { ShaderUse.Filter => s.IsPreset ? "\uE8FD" : "\uE71C", ShaderUse.Transition => Glyphs.Transition, ShaderUse.Shape => "\uE739", _ => Glyphs.Shader }, Source = ChooserSource.Shaders, Look = s, Open = () => s };
    }

    /// <summary>Adds a new item to the end of its list as one undo step. Undo removes it, and the Edit page then closes its tab.</summary>
    static T Make<T>(IList<T> list, T item, string name)
    {
        UndoStack.Edit.Do(name, () => list.Add(item), () => list.Remove(item));
        return item;
    }

    void MakeShader(ShaderUse use)
    {
        var shader = ShaderCatalog.Blank(use);
        ContentLists.Add(use switch { ShaderUse.Filter => "New filter", ShaderUse.Transition => "New transition", ShaderUse.Shape => "New shape material", _ => "New shader" }, shader);
        Pick(shader);
    }

    /// <param name="slide">The theme slide for all slides, or null for the one that is for each of them.</param>
    internal static ServiceItem NewItem(string name, SlideSize size, Theme? theme, ThemeSlide? slide = null)
    {
        var item = LiveState.Make(name.Trim() is { Length: > 0 } title ? title : "New presentation", ItemKind.Presentation, Library.SectionName, "", [("Slide", "New slide")]);
        item.Size = size;
        return theme is null ? item : ThemeCatalog.Dress(item, theme, slide);
    }

    /// <summary>
    /// Puts a new item in the library and in the service, as one undo step. No header gives the last one, and no index the end. A title in
    /// use gets a number. In a folder, only the titles of this folder count: two music groups can have the same song.
    /// </summary>
    /// <param name="with">What comes into the library before the item, such as its pictures.</param>
    internal static ServiceItem AddToService(ServiceItem item, string step, ServiceSection? under = null, int? index = null, List<Commands.Change>? with = null, Guid? folder = null)
    {
        var live = LiveState.Current;
        if (with is not null) Commands.Editor.Redo(with);
        item.Title = FreeTitle(item.Title, folder);
        var entry = Library.Add(item, folder);
        var section = under is not null && live.Service.Contains(under) ? under : live.LastSection;
        void Join() { Library.Join(item, ""); item.Section = section.Name; section.Insert(Trash.At(index ?? section.Count, section.Count), item); live.RebuildSlides(); }
        Join();
        UndoStack.Edit.Record(step,
            () => { if (with is not null) Commands.Editor.Redo(with); Library.PutBack(entry); Join(); },
            () => { section.Remove(item); Library.LeaveService(item); Library.Withdraw(entry); live.RebuildSlides(); if (with is not null) Commands.Editor.Undo(with); });
        return item;
    }

    static string FreeTitle(string title, Guid? folder) => Library.FreeName(title, folder is null ? Library.All.Select(e => e.Title).Concat(LiveState.Current.Items.Select(i => i.Title)) : Library.All.Where(e => e.FolderId == folder).Select(e => e.Title));

    /// <summary>Puts a new item only in the library, as one undo step.</summary>
    internal static ServiceItem AddToLibrary(ServiceItem item, string step, Guid? folder, List<Commands.Change>? with = null)
    {
        if (with is not null) Commands.Editor.Redo(with);
        item.Title = FreeTitle(item.Title, folder);
        var entry = Library.Add(item, folder);
        UndoStack.Edit.Record(step, () => { if (with is not null) Commands.Editor.Redo(with); Library.PutBack(entry); }, () => { Library.Withdraw(entry); if (with is not null) Commands.Editor.Undo(with); });
        LiveState.Current.Announce($"Imported {item.Title}");
        return item;
    }
}
