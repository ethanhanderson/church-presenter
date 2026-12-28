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

    /// <summary>Lists what changes with the show. A slide has no slides in it.</summary>
    public static void Live(IList<MenuFlyoutItemBase> items, bool onSlide, Action<CanvasObject> add)
    {
        items.Clear();
        MenuFlyoutItem One(string text, string glyph, Func<CanvasObject> make) => BinMenu.Command(text, glyph, true, () => add(make()));
        MenuFlyoutSubItem Sub(string text, string glyph) { var sub = new MenuFlyoutSubItem { Text = text, Icon = new FontIcon { Glyph = glyph } }; items.Add(sub); return sub; }
        if (!onSlide)
        {
            foreach (var (name, glyph, source, words) in new (string, string, string, Func<CanvasObject>)[]
            {
                ("Current slide", "\uE8A9", LiveParts.CurrentSlide, () => LiveParts.Slide(96, 200, 1728, 560)), ("Next slide", "\uE893", LiveParts.NextSlide, () => LiveParts.Next(96, 740, 1728, 280)),
            })
            {
                var slide = Sub(name, glyph);
                slide.Items.Add(One("Words", "\uE8D2", words));
                slide.Items.Add(One("Picture", "\uEB9F", () => LiveParts.Picture(source, 16 / 9.0)));
            }
            items.Add(One("Slide notes", "\uE70B", () => LiveParts.Notes(360, 240, 1200, 600)));
            items.Add(One("Name of the presentation", "\uE8A5", () => LiveParts.Label("Presentation", "{title}", 480, 480, 960, 100)));
            items.Add(One("Slide number", "\uE8EF", () => LiveParts.Label("Slide number", "{slide} / {slides}", 760, 480, 400, 100)));
            items.Add(One("Stage message", "\uE7F8", () => LiveParts.Message(0, 990, 1920, 90)));
            items.Add(new MenuFlyoutSeparator());
        }
        items.Add(One("Clock", "\uE823", () => LiveParts.Clock(660, 440, 600, 200)));
        var timers = Sub("Timer", "\uE916");
        timers.Items.Add(One("The one that runs", "\uE768", () => LiveParts.Timer("", 660, 440, 600, 200)));
        if (LiveState.Current.Timers.Count > 0) timers.Items.Add(new MenuFlyoutSeparator());
        foreach (var t in LiveState.Current.Timers) timers.Items.Add(One(t.Name, "\uE916", () => LiveParts.Timer(t.Name, 660, 440, 600, 200)));
        items.Add(One("Recording status", "\uE7C8", () => LiveParts.Capture(1200, 48, 672, 88)));
        var screens = Sub("Screen", "\uE7F4");
        foreach (var s in LiveState.Current.Screens) screens.Items.Add(One(s.Name, s.Group == ScreenGroup.Stage ? "\uE7B5" : "\uE7F4", () => LiveParts.Picture(LiveParts.ScreenPrefix + s.Key, s.Shape)));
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
