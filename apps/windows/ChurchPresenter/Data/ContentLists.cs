using System.Collections;

namespace ChurchPresenter.Data;

/// <summary>
/// Rename, copy and delete for the kinds that are whole in memory: themes, props, stage layouts, layer sets, looks, audio
/// playlists, groups, labels, shaders, masks, styles, video and audio inputs, and captures. The library and the settings pages share these; the save finds what changed by itself.
/// </summary>
public static class ContentLists
{
    static IList ListOf(IContent item) => item switch
    {
        Theme => ThemeCatalog.All, PropItem => PropCatalog.All, StageLayout => StageLayout.All, Look => LookCatalog.All, LookPreset => LookPresets.All, AudioPlaylist => LiveState.Current.Playlists,
        SlideGroup => GroupCatalog.All, SlideTag => LabelCatalog.All, Shader => ShaderCatalog.All, Mask => MaskCatalog.All, VideoInput => VideoInputs.All, AudioInput => AudioInputs.All, CapturePreset => Captures.All, SavedStyle => SavedStyles.All,
        _ => throw new ArgumentException($"No list holds a {item.GetType().Name}."),
    };

    static string FreeName(IContent item, string name)
    {
        if (item is Shader s) return Library.FreeName(name, ShaderCatalog.Taken(s.Use, s));
        if (item is VideoInput v) return VideoInputs.FreeName(name, v);
        var free = Library.FreeName(name, ListOf(item).Cast<IContent>().Where(x => x != item).Select(x => x.Name));
        // A song that has another group with this name keeps two groups.
        for (int n = 2; item is SlideGroup g && AppLibrary.HasBoth(g, free) is not null; n++) free = Library.FreeName($"{name} {n}", GroupCatalog.All.Where(x => x != item).Select(x => x.Name));
        return free;
    }

    /// <summary>Renames an item as a step that Undo takes back, and everything that uses it follows. A name in use gets a number.</summary>
    public static void Rename(IContent item, string name)
    {
        // "Theme/Slide" is how a slide names its theme, so a theme's own name has no slash.
        name = item is Theme ? name.Replace('/', '-').Trim() : name.Trim();
        if (name.Length == 0 || name == item.Name) return;
        var was = item.Name;
        Edit($"Rename {was}", item, () => item.Name = FreeName(item, name), () => item.Name = FreeName(item, was));
    }

    /// <summary>Puts a copy after the item, as a step that Undo takes back. Ensures: the copy shares no id with it, so each one saves on its own.</summary>
    public static T Duplicate<T>(T item) where T : class, IContent
    {
        var list = ListOf(item);
        var json = ContentLinks.Pack(item).Json;
        IEnumerable<Guid> ids = new[] { item.Id };
        if (item is Theme t) ids = ids.Concat(t.Slides.Select(s => s.Id));
        foreach (var id in ids) json = json.Replace(id.ToString(), Guid.CreateVersion7().ToString(), StringComparison.Ordinal);
        var copy = (T)ContentLinks.Unpack(json, item.GetType());
        copy.Name = FreeName(copy, $"{item.Name} copy");
        if (copy is SlideGroup g) g.Shortcut = "";
        if (copy is Theme made) made.ForNew = false;
        int at = list.IndexOf(item) + 1;
        Edit($"Duplicate {item.Name}", copy, () => { if (!list.Contains(copy)) list.Insert(Trash.At(at, list.Count), copy); }, () => { AppLibrary.SaveNow(); list.Remove(copy); });
        return copy;
    }

    /// <summary>Why an item cannot be deleted now, for the menu; empty when it can.</summary>
    public static string Kept(IContent item)
    {
        if (item is not (AudioPlaylist or LookPreset or SlideGroup or SlideTag or Shader or Mask or VideoInput or AudioInput or CapturePreset or SavedStyle) && ListOf(item).Count < 2) return "the only one";
        if (item is PropItem { IsLive: true }) return "on screen now";
        if (item is AudioInput sound && LiveState.Current.IsHeard(sound)) return "on now";
        if (item is CapturePreset capture && LiveState.Current.IsCapturing(capture)) return "running now";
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
        Publish(item);
        Trash.Push("library", item.Name, () =>
        {
            if (list.Contains(item)) return;
            item.Name = FreeName(item, item.Name);
            Shortcuts.GiveWay(item);
            list.Insert(Trash.At(at, list.Count), item);
            Publish(item);
        }, item.Id);
    }

    /// <summary>Changes an item as a step that Undo takes back, on its settings page and on the Edit page.</summary>
    public static void Edit(string name, IContent about, Action redo, Action undo)
    {
        void Run(Action change) { change(); Publish(about); }
        UndoStack.Edit.Do(name, () => Run(redo), () => Run(undo), about: about);
    }

    /// <summary>Puts a new item at the end of its list, as a step.</summary>
    public static void Add(string name, IContent item)
    {
        var list = ListOf(item);
        Edit(name, item, () => { if (!list.Contains(item)) list.Add(item); }, () => { AppLibrary.SaveNow(); list.Remove(item); });
    }

    /// <summary>Moves an item in its list, as a step.</summary>
    public static void Move(string name, IContent item, int to)
    {
        var list = ListOf(item);
        int from = list.IndexOf(item);
        if (from < 0 || to < 0 || to >= list.Count || to == from) return;
        void Put(int at) { if (!list.Contains(item)) return; list.Remove(item); list.Insert(Trash.At(at, list.Count), item); }
        Edit(name, item, () => Put(to), () => Put(from));
    }

    /// <summary>Call after a change of an item that these methods did not make, so that every page shows it.</summary>
    public static void Publish(IContent item)
    {
        // The bin comes first: a cue that is live follows a new name only when an item has it.
        if (item is IBinContent) MediaBin.ShowContent();
        // An undo can take an input away while it is on. When it comes back, it is off.
        if (item is AudioInput sound && !AudioInputs.All.Contains(sound)) sound.IsOn = false;
        ContentNames.Sync();
        LiveState.Current.NotifyOutput();
        Library.RaiseChanged();
    }
}
