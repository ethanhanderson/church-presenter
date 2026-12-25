using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

/// <summary>What the editors can put on a canvas from the library.</summary>
static class InsertMenus
{
    /// <summary>Lists the pictures and videos of the library: one submenu for each folder, then the items in no folder.</summary>
    public static void Media(IList<MenuFlyoutItemBase> items, Action<BinItem> pick)
    {
        items.Clear();
        var media = MediaBin.Items.Where(i => !i.IsAudio && i.Input.Length == 0 && i.Shader is null).ToLookup(i => i.FolderId);
        foreach (var f in Library.FoldersOf(FolderKind.Media).Where(f => media.Contains(f.Id)))
        {
            var sub = new MenuFlyoutSubItem { Text = f.Name, Icon = new FontIcon { Glyph = "\uE8B7" } };
            foreach (var i in media[f.Id]) sub.Items.Add(Choice(i));
            items.Add(sub);
        }
        foreach (var i in media.Where(g => g.Key is not { } id || Library.Folders.All(f => f.Id != id)).SelectMany(g => g)) items.Add(Choice(i));
        if (items.Count == 0) items.Add(new MenuFlyoutItem { Text = "No media. Import files on the Show page.", IsEnabled = false });

        MenuFlyoutItem Choice(BinItem i) => BinMenu.Command(i.Name, i.Kind == MediaKind.Image ? "\uEB9F" : "\uE714", !i.IsMissing, () => pick(i));
    }

    /// <summary>New shader code, or a background of the library as one layer.</summary>
    /// <param name="within">The background that gets the layer. It cannot show itself.</param>
    public static void Shaders(IList<MenuFlyoutItemBase> items, Shader? within, Action<CanvasObject> add)
    {
        items.Clear();
        items.Add(BinMenu.Command("New shader code", "\uE943", true, () => add(ShaderCatalog.CodeLayer("Shader", ShaderCatalog.StarterCode(ShaderUse.Background)))));
        var all = ShaderCatalog.Backgrounds.Where(b => within is null || b != within && !ShaderCatalog.IsLoop(within.Name, b.Layers)).ToList();
        if (all.Count > 0) items.Add(new MenuFlyoutSeparator());
        foreach (var b in all)
            items.Add(BinMenu.Command(b.Name, Glyphs.Shader, true, () => { var o = ShaderCatalog.CodeLayer(b.Name, ""); o.Shader = b.Name; add(o); }));
    }
}
