using System.Collections;

namespace ChurchPresenter.Data;

/// <summary>
/// Rename, copy and delete for the kinds that are whole in memory: themes, props, stage layouts, layer sets, looks and audio
/// playlists. The library and the settings pages share these; the save finds what changed by itself.
/// </summary>
public static class ContentLists
{
    static IList ListOf(IContent item) => item switch
    {
        Theme => ThemeCatalog.All, PropItem => PropCatalog.All, StageLayout => StageLayout.All, Look => LookCatalog.All, LookPreset => LookPresets.All, AudioPlaylist => LiveState.Current.Playlists,
        _ => throw new ArgumentException($"No list holds a {item.GetType().Name}."),
    };

    static string FreeName(IContent item, string name) => Library.FreeName(name, ListOf(item).Cast<IContent>().Where(x => x != item).Select(x => x.Name));

    /// <summary>Renames an item, and everything that uses it follows. A name in use gets a number.</summary>
    public static void Rename(IContent item, string name)
    {
        // "Theme/Slide" is how a slide names its theme, so a theme's own name has no slash.
        name = item is Theme ? name.Replace('/', '-').Trim() : name.Trim();
        if (name.Length == 0 || name == item.Name) return;
        item.Name = FreeName(item, name);
        ContentNames.Sync();
        Publish();
    }

    /// <summary>Puts a copy after the item. Ensures: the copy shares no id with it, so each one saves on its own.</summary>
    public static T Duplicate<T>(T item) where T : class, IContent
    {
        var list = ListOf(item);
        var json = ContentLinks.Pack(item).Json;
        IEnumerable<Guid> ids = new[] { item.Id };
        if (item is Theme t) ids = ids.Concat(t.Slides.Select(s => s.Id));
        foreach (var id in ids) json = json.Replace(id.ToString(), Guid.CreateVersion7().ToString(), StringComparison.Ordinal);
        var copy = (T)ContentLinks.Unpack(json, item.GetType());
        copy.Name = FreeName(copy, $"{item.Name} copy");
        list.Insert(list.IndexOf(item) + 1, copy);
        Publish();
        return copy;
    }

    /// <summary>Why an item cannot be deleted now, for the menu; empty when it can.</summary>
    public static string Kept(IContent item)
    {
        if (item is not (AudioPlaylist or LookPreset) && ListOf(item).Count < 2) return "the only one";
        if (item is PropItem { IsLive: true }) return "on screen now";
        if (item is StageLayout or Look && LiveState.Current.Screens.Any(s => s.Look == item.Name && item is StageLayout == (s.Group == ScreenGroup.Stage))) return "a screen uses it";
        return "";
    }

    /// <summary>Deletes an item. Content that used it keeps the link, so Ctrl+Z or Recently deleted makes it whole again.</summary>
    public static void Delete(IContent item)
    {
        if (Kept(item).Length > 0) return;
        var list = ListOf(item);
        int at = list.IndexOf(item);
        if (at < 0) return;
        AppLibrary.SaveNow(); // What uses the item is linked to its id before the item goes.
        list.RemoveAt(at);
        Publish();
        Trash.Push("library", item.Name, () =>
        {
            if (list.Contains(item)) return;
            item.Name = FreeName(item, item.Name);
            list.Insert(Trash.At(at, list.Count), item);
            Publish();
        }, item.Id);
    }

    static void Publish()
    {
        LiveState.Current.NotifyOutput();
        Library.RaiseChanged();
    }
}
