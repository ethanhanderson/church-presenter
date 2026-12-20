using ChurchPresenter.Data;

namespace ChurchPresenter.Pages.Edit;

public enum EditorKind { Slides, Reflow, Props, Themes, Stage }

/// <summary>An editor on the Edit page. The page calls Activated each time it shows the editor, so it redraws after edits made elsewhere.</summary>
public interface IEditorView
{
    void Activated();
}

/// <summary>
/// What the Edit page has open, shared by its editors: the presentation that Slides and Reflow edit.
/// Ensures: CurrentItem is always an item with words (song, presentation or scripture), never media.
/// </summary>
public static class EditSession
{
    static ServiceItem? _item;

    /// <summary>The items the Slides and Reflow editors can open, in service order.</summary>
    public static IReadOnlyList<ServiceItem> TextItems => LiveState.Current.Items.Where(i => i.Kind != ItemKind.Media).ToList();

    public static ServiceItem CurrentItem
    {
        get => _item is { } i && TextItems.Contains(i) ? i : TextItems.FirstOrDefault(i => i.IsSong) ?? TextItems[0];
        set { if (ReferenceEquals(_item, value)) return; _item = value; CurrentItemChanged?.Invoke(); }
    }

    public static event Action? CurrentItemChanged;

    /// <summary>Call after any edit to the current item's slides: rebuilds the live slide list and tells listeners.</summary>
    public static void SlidesEdited(ServiceItem item)
    {
        LiveState.Current.RebuildSlides();
        item.RaiseSlidesChanged();
    }
}
