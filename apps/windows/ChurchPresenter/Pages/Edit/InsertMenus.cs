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
        var media = MediaBin.Items.Where(i => !i.IsAudio && (i.Input.Length == 0 || i.Kind == MediaKind.Input) && i.Shader is null).ToLookup(i => i.FolderId);
        foreach (var f in Library.FoldersOf(FolderKind.Media).Where(f => media.Contains(f.Id)))
        {
            var sub = new MenuFlyoutSubItem { Text = f.Name, Icon = new FontIcon { Glyph = "\uE8B7" } };
            foreach (var i in media[f.Id]) sub.Items.Add(Choice(i));
            items.Add(sub);
        }
        foreach (var i in media.Where(g => g.Key is not { } id || Library.Folders.All(f => f.Id != id)).SelectMany(g => g)) items.Add(Choice(i));
        if (items.Count == 0) items.Add(new MenuFlyoutItem { Text = "No media. Import files on the Show page.", IsEnabled = false });

        MenuFlyoutItem Choice(BinItem i) => BinMenu.Command(i.Name, i.KindGlyph, !i.IsMissing, () => pick(i));
    }

    /// <summary>The object that shows a picture or a video: half the frame at most, and in its own shape.</summary>
    public static CanvasObject Picture(BinItem i)
    {
        double fit = i.Width > 0 && i.Height > 0 ? Math.Min(960.0 / i.Width, 540.0 / i.Height) : 0;
        var (w, h) = fit > 0 ? (i.Width * fit, i.Height * fit) : (960, 540);
        return new() { Kind = CanvasKind.Media, Name = i.Name, MediaFile = i.Name, W = w, H = h, X = (1920 - w) / 2, Y = (1080 - h) / 2 };
    }

    /// <summary>The object that shows what the user picked in a gallery of backgrounds: one of the library by its name, one of the app with its code.</summary>
    public static CanvasObject Layer(EffectTile tile)
    {
        var o = ShaderCatalog.CodeLayer(tile.Name, tile.Background is null ? tile.Effect.Code : "");
        if (tile.Background is { } b) o.Shader = b.Name;
        return o;
    }

    public static CanvasObject NewCode() => ShaderCatalog.CodeLayer("Shader", ShaderCatalog.StarterCode(ShaderUse.Background));
}
