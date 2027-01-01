using System.Collections.ObjectModel;
using ChurchPresenter.Data;

namespace ChurchPresenter.Pages.Edit;

/// <summary>What a tab on the Edit page holds. Chooser is the new-tab page, where the user picks what to open.</summary>
public enum DocKind { Chooser, Presentation, Theme, Prop, Stage, Shader, Mask }

/// <summary>The two views of a presentation: its slides on the canvas, or its words as text with arrangements.</summary>
public enum PresentationView { Slides, Reflow }

/// <summary>
/// The arrangement Reflow starts on when a song opens: the one the show plays, for a song opened from the service, or the
/// song's default, for one chosen in a picker.
/// </summary>
public enum StartArrangement { Playing, Default }

/// <summary>An editor on the Edit page. The page calls Activated each time it shows the editor, so it redraws after edits made elsewhere.</summary>
public interface IEditorView
{
    void Activated();
}

/// <summary>
/// One tab on the Edit page: one thing the user edits. Target is a ServiceItem, Theme, PropItem, StageLayout, Shader or Mask, and is null
/// only for the chooser tab. View applies to presentations only.
/// </summary>
public sealed class EditDocument : Observable
{
    PresentationView _view;

    public DocKind Kind { get; init; }
    public object? Target { get; init; }
    public PresentationView View { get => _view; set => Set(ref _view, value); }
    /// <summary>The arrangement that Reflow shows for a song. It is this tab's own choice: changing it does not change what the show plays.</summary>
    public SongArrangement? Arrangement { get; set; }

    public string Title => Target switch
    {
        ServiceItem i => i.Title,
        Theme t => t.Name,
        PropItem p => p.Name,
        StageLayout l => l.Name,
        Shader s => s.Name,
        Mask m => m.Name,
        _ => "New tab",
    };

    public string Glyph => Glyphs.Of(this);

    /// <summary>True while a presentation's item is on the audience screen.</summary>
    public bool IsLive => Target is ServiceItem { IsLive: true };

    /// <summary>Tells listeners that the title or the live state may have changed; the targets have no common change event.</summary>
    public void Refresh() { Raise(nameof(Title)); Raise(nameof(IsLive)); }

    public static EditDocument For(object target, PresentationView view = PresentationView.Slides) => new()
    {
        Kind = target switch
        {
            ServiceItem => DocKind.Presentation,
            Theme => DocKind.Theme,
            PropItem => DocKind.Prop,
            StageLayout => DocKind.Stage,
            Shader => DocKind.Shader,
            Mask => DocKind.Mask,
            _ => throw new ArgumentException("Not an editable target", nameof(target)),
        },
        Target = target,
        View = view,
    };
}

/// <summary>The icon for each kind of document, so tabs and chooser cards use the same ones.</summary>
public static class Glyphs
{
    public const string Song = "\uEC4F", Scripture = "\uE736", Presentation = "\uE8A5", Theme = "\uE790", Prop = "\uE8B9", Stage = "\uE7F4", Shader = "\uE706", Transition = "\uE8AB", Mask = "\uE7A8", NewTab = "\uE710";

    public static string Of(EditDocument d) => d.Target switch
    {
        ServiceItem { Kind: ItemKind.Song } => Song,
        ServiceItem { Kind: ItemKind.Scripture } => Scripture,
        ServiceItem => Presentation,
        // Data.Theme names the type; a bare Theme here would be this class's string constant.
        Data.Theme => Theme,
        PropItem => Prop,
        StageLayout => Stage,
        Data.Shader => Shader,
        Data.Mask => Mask,
        _ => NewTab,
    };
}

/// <summary>
/// The open tabs of the Edit page, kept here so they survive page switches. The page shows Documents as tabs and the editor
/// for Selected. Ensures: Documents is never empty (a chooser tab takes the place of the last closed tab), and Selected is
/// always one of Documents.
/// </summary>
public static class EditSession
{
    static ServiceItem? _item;
    static EditDocument? _selected;

    public static ObservableCollection<EditDocument> Documents { get; } = [new EditDocument { Kind = DocKind.Chooser }];

    public static EditDocument Selected
    {
        get => _selected is { } s && Documents.Contains(s) ? s : Documents[0];
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            if (value.Target is ServiceItem item) CurrentItem = item;
            SelectedChanged?.Invoke();
        }
    }

    public static event Action? SelectedChanged;

    /// <summary>The items with words in the current service, in service order.</summary>
    public static IReadOnlyList<ServiceItem> TextItems => LiveState.Current.Items.Where(i => i.HasWords).ToList();

    /// <summary>The presentation that the Slides and Reflow editors show: the target of the last presentation tab selected.</summary>
    public static ServiceItem CurrentItem
    {
        get => _item is { } i && (TextItems.Contains(i) || Library.IsOpened(i)) ? i : TextItems.FirstOrDefault(i => i.IsSong) ?? TextItems.FirstOrDefault() ?? NoItem;
        set { if (ReferenceEquals(_item, value)) return; _item = value; CurrentItemChanged?.Invoke(); }
    }

    /// <summary>Stands in while no presentation is open and the service has none. It is never saved.</summary>
    static ServiceItem NoItem { get; } = LiveState.Make("", ItemKind.Presentation, Library.SectionName, "", [("Slide", "")]);

    public static event Action? CurrentItemChanged;

    /// <summary>
    /// Shows a target in a tab and selects it. A target that is already open selects its tab. Otherwise the target takes the
    /// place of the chooser tab, if one is selected, or opens a new tab after the selected one. A song's tab goes to the
    /// arrangement that <paramref name="start"/> names, also when the tab was open: the last place it was opened from decides.
    /// </summary>
    public static EditDocument Open(object target, PresentationView? view = null, StartArrangement start = StartArrangement.Playing)
    {
        var doc = DocumentOf(target);
        SongArrangement? arrangement = null;
        if (target is ServiceItem { IsSong: true } song)
        {
            SongEdit.EnsureArrangements(song);
            arrangement = start == StartArrangement.Playing ? SongEdit.PlayingArrangement(song) : SongEdit.DefaultArrangement(song);
        }
        if (doc is null)
        {
            doc = EditDocument.For(target, view ?? PresentationView.Slides);
            doc.Arrangement = arrangement;
            var at = Documents.IndexOf(Selected);
            if (Selected.Kind == DocKind.Chooser) Documents[at] = doc;
            else Documents.Insert(at + 1, doc);
        }
        else if ((view is { } v && doc.View != v) || !ReferenceEquals(doc.Arrangement, arrangement))
        {
            doc.View = view ?? doc.View;
            doc.Arrangement = arrangement;
            // The setter below ignores a doc that is already selected, so a change on it must announce itself.
            if (ReferenceEquals(Selected, doc)) SelectedChanged?.Invoke();
        }
        Selected = doc;
        return doc;
    }

    /// <summary>The open tab for a target, or null.</summary>
    public static EditDocument? DocumentOf(object target) => Documents.FirstOrDefault(d => ReferenceEquals(d.Target, target));

    /// <summary>Opens a chooser tab after the selected tab, or selects the chooser tab that is already open.</summary>
    public static void OpenChooser()
    {
        var doc = Documents.FirstOrDefault(d => d.Kind == DocKind.Chooser);
        if (doc is null) { doc = new EditDocument { Kind = DocKind.Chooser }; Documents.Insert(Documents.IndexOf(Selected) + 1, doc); }
        Selected = doc;
    }

    /// <summary>Closes a tab. The next tab is selected; when the last tab closes, a chooser tab takes its place.</summary>
    public static void Close(EditDocument doc)
    {
        var at = Documents.IndexOf(doc);
        if (at < 0) return;
        var wasSelected = ReferenceEquals(Selected, doc);
        // The last tab is replaced, not removed, so listeners never see an empty list.
        if (Documents.Count == 1) Documents[0] = new EditDocument { Kind = DocKind.Chooser };
        else Documents.RemoveAt(at);
        if (wasSelected) Selected = Documents[Math.Min(at, Documents.Count - 1)];
    }

    /// <summary>Closes the tabs whose target no longer exists, for example after a delete or after undoing a new item.</summary>
    public static void Prune()
    {
        foreach (var d in Documents.Where(d => d.Target is not null && !Exists(d.Target)).ToList()) Close(d);
    }

    /// <summary>Closes all tabs, for a library that takes the place of this one.</summary>
    public static void CloseAll()
    {
        Prune();
        _item = null;
    }

    static bool Exists(object target) => target switch
    {
        ServiceItem i => LiveState.Current.Items.Contains(i) || (Library.IsOpened(i) && !Library.Deleted.ContainsKey(i.Id)),
        Theme t => ThemeCatalog.All.Contains(t),
        PropItem p => PropCatalog.All.Contains(p),
        StageLayout l => StageLayout.All.Contains(l),
        Shader s => ShaderCatalog.All.Contains(s),
        Mask m => MaskCatalog.All.Contains(m),
        _ => false,
    };

    /// <summary>
    /// Puts a library item that is open on its own at the end of the service, as one undo step. Its tab stays open on the same
    /// item. Requires: Library.IsOpened(item).
    /// </summary>
    public static void AddToService(ServiceItem item)
    {
        var live = LiveState.Current;
        if (!Library.IsOpened(item)) return;
        var section = live.LastSection;
        UndoStack.Edit.Do($"Add {item.Title} to the service",
            () => { Library.Join(item, item.Arrangement); item.Section = section.Name; section.Add(item); live.RebuildSlides(); },
            () => { section.Remove(item); Library.LeaveService(item); live.RebuildSlides(); });
    }

    /// <summary>Call after any edit to the current item's slides: rebuilds the live slide list and tells listeners.</summary>
    public static void SlidesEdited(ServiceItem item)
    {
        LiveState.Current.RebuildSlides();
        item.RaiseSlidesChanged();
    }
}
