using ChurchPresenter.Backend.Content;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show.Sidebar;

/// <summary>Picks the NavigationView menu template by node kind: a header for a section label, an item otherwise (LIB-054, LIB-076).</summary>
public sealed class OutlineMenuTemplateSelector : DataTemplateSelector
{
    public DataTemplate? SectionLabelTemplate { get; set; }

    public DataTemplate? LibraryTemplate { get; set; }

    public DataTemplate? FolderTemplate { get; set; }

    public DataTemplate? PlaylistTemplate { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item is OutlineNodeViewModel node
        ? Select(node.Kind)
        : null;

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) =>
        SelectTemplateCore(item);

    private DataTemplate? Select(OutlineNodeKind kind) => kind switch
    {
        OutlineNodeKind.SectionLabel => SectionLabelTemplate,
        OutlineNodeKind.Library => LibraryTemplate,
        OutlineNodeKind.Folder => FolderTemplate,
        _ => PlaylistTemplate,
    };
}

/// <summary>Picks the items-pane row template by playlist item kind (LIB-064, LIB-076).</summary>
public sealed class ItemRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? PresentationTemplate { get; set; }

    public DataTemplate? MediaTemplate { get; set; }

    public DataTemplate? StreamTemplate { get; set; }

    public DataTemplate? CueTemplate { get; set; }

    public DataTemplate? HeaderTemplate { get; set; }

    public DataTemplate? PlaceholderTemplate { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item is SourceItemRowViewModel row
        ? Select(row.Kind)
        : null;

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) =>
        SelectTemplateCore(item);

    private DataTemplate? Select(PlaylistItemKind kind) => kind switch
    {
        PlaylistItemKind.MediaReference => MediaTemplate,
        PlaylistItemKind.VideoStream or PlaylistItemKind.AudioStream => StreamTemplate,
        PlaylistItemKind.Cue => CueTemplate,
        PlaylistItemKind.Header => HeaderTemplate,
        PlaylistItemKind.Placeholder => PlaceholderTemplate,
        _ => PresentationTemplate,
    };
}
