namespace ChurchPresenter.Data;

/// <summary>
/// The edits of a look for some of its screens. Ensures: each edit is one step of <see cref="UndoStack.Edit"/>, and the screens that
/// show the look or the layer set follow at once.
/// </summary>
public static class LookEdits
{
    static LiveState Live => LiveState.Current;

    /// <summary>The layer sets that a look gives these screens, each one once. A screen that the look leaves alone has none.</summary>
    public static List<Look> SetsOf(LookPreset look, IEnumerable<Screen> screens) =>
        screens.Select(s => look.Layers.GetValueOrDefault(s.Key)).OfType<string>().Distinct().Select(n => LookCatalog.All.FirstOrDefault(l => l.Name == n)).OfType<Look>().ToList();

    /// <summary>The layer sets that no screen, look, macro or slide uses, so they can go.</summary>
    public static List<Look> Unused => LookCatalog.All.Where(l => ContentLists.Kept(l).Length == 0 && AppLibrary.UsedBy(l.Id).Count == 0).ToList();

    /// <summary>All that an edit can change in a layer set.</summary>
    sealed record State(string[] Shows, string[] Hides, KeyValuePair<string, string>[] Masks, string Theme, bool LowerThird)
    {
        public static State Of(Look set) => new(set.Shows.ToArray(), set.Hides.ToArray(), set.Masks.ToArray(), set.Theme, set.LowerThird);
        public void To(Look set)
        {
            set.Shows.Clear(); set.Shows.UnionWith(Shows);
            set.Hides.Clear(); set.Hides.UnionWith(Hides);
            set.Masks.Clear();
            foreach (var (layer, mask) in Masks) set.Masks[layer] = mask;
            (set.Theme, set.LowerThird) = (Theme, LowerThird);
        }
    }

    /// <summary>Changes the layer sets that these screens have in the look. Every other user of the sets gets the change too.</summary>
    public static void Change(string name, LookPreset look, IEnumerable<Screen> screens, Action<Look> change)
    {
        var sets = SetsOf(look, screens);
        if (sets.Count == 0) return;
        var before = sets.Select(State.Of).ToList();
        ContentLists.Edit(name, look, () => sets.ForEach(change), () => { for (int i = 0; i < sets.Count; i++) before[i].To(sets[i]); });
    }

    /// <summary>Gives the screens this layer set in the look. Null leaves them as they are when the look comes on.</summary>
    public static void Give(LookPreset look, IEnumerable<Screen> screens, string? set)
    {
        var keys = screens.Select(s => s.Key).ToList();
        var before = keys.ToDictionary(k => k, k => look.Layers.GetValueOrDefault(k));
        ContentLists.Edit("Layer set", look, () => Live.SetLookLayers(look, keys.ToDictionary(k => k, _ => set)), () => Live.SetLookLayers(look, before));
    }

    /// <summary>
    /// Adds a look with what the screens show now, on layer sets of its own. Ensures: no screen changes, and no edit of the new look reaches
    /// a screen or another look before it goes live. One undo step takes all of it back.
    /// </summary>
    public static LookPreset Add()
    {
        var name = Library.FreeName("New look", LookPresets.All.Select(l => l.Name));
        var screens = Live.ScreensIn(ScreenGroup.Audience).ToList();
        var copies = new Dictionary<string, Look>();
        foreach (var set in screens.Select(s => s.Look).Distinct().Select(n => LookCatalog.All.FirstOrDefault(l => l.Name == n)).OfType<Look>())
        {
            var with = screens.Where(s => s.Look == set.Name).ToList();
            var copy = new Look(Library.FreeName(with.Count == screens.Count ? name : $"{(with.Count == 1 ? with[0].Name : set.Name)} in {name}", LookCatalog.All.Concat(copies.Values).Select(l => l.Name)), "");
            State.Of(set).To(copy);
            copies[set.Name] = copy;
        }
        var look = new LookPreset(name, "", screens.ToDictionary(s => s.Key, s => copies.TryGetValue(s.Look, out var own) ? own.Name : s.Look));
        ContentLists.Edit("New look", look, () => { LookCatalog.All.AddRange(copies.Values); LookPresets.All.Add(look); }, () =>
        {
            AppLibrary.SaveNow();
            LookPresets.All.Remove(look);
            LookCatalog.All.RemoveAll(l => copies.ContainsValue(l) && ContentLists.Kept(l).Length == 0);
        });
        return look;
    }

    /// <summary>
    /// Gives the screens copies of their layer sets, so that a change of them reaches no other screen and no other look. Nothing on the
    /// screens changes.
    /// </summary>
    public static void Separate(LookPreset look, IEnumerable<Screen> screens)
    {
        var list = screens.ToList();
        var before = list.ToDictionary(s => s.Key, s => look.Layers.GetValueOrDefault(s.Key));
        var copies = new Dictionary<string, Look>();
        foreach (var set in SetsOf(look, list))
        {
            var with = list.Where(s => before[s.Key] == set.Name).ToList();
            var copy = new Look(Library.FreeName($"{(with.Count == 1 ? with[0].Name : set.Name)} in {look.Name}", LookCatalog.All.Concat(copies.Values).Select(l => l.Name)), "");
            State.Of(set).To(copy);
            copies[set.Name] = copy;
        }
        if (copies.Count == 0) return;
        var after = before.ToDictionary(b => b.Key, b => b.Value is { } n && copies.TryGetValue(n, out var copy) ? copy.Name : b.Value);
        ContentLists.Edit("Separate layer set", look, () => { LookCatalog.All.AddRange(copies.Values); Live.SetLookLayers(look, after); }, () =>
        {
            Live.SetLookLayers(look, before);
            AppLibrary.SaveNow();
            LookCatalog.All.RemoveAll(copies.ContainsValue);
        });
    }

    /// <summary>
    /// What the look puts on this screen, for a picture of it. Ensures: the picture has what is live now, and a layer that is empty has a
    /// sample, so that each switch of the look shows what it does. A layer of the user has no sample.
    /// </summary>
    public static OutputSnapshot Preview(LookPreset look, Screen screen)
    {
        var now = Live.Snapshot();
        var set = look.Layers.GetValueOrDefault(screen.Key) ?? screen.Look;
        var layers = new Dictionary<string, LayerState>(now.Layers);
        void Sample(string key, LayerState state) { if (!now.IsOn(key)) layers[key] = state; }

        Sample("msg", new(true, "A message for the room", null));
        if (PropCatalog.All.FirstOrDefault() is { } prop) Sample("props", new(true, prop.Name, null) { Props = new[] { new LiveProp(prop.Name) } });
        if (MediaBin.Items.FirstOrDefault(i => i.Kind is MediaKind.Video or MediaKind.Image && !i.IsMissing) is { } media) Sample("media", new(true, media.Name, media.ToCue()));
        int First(bool announcement) => Live.Slides.ToList().FindIndex(s => !s.IsMedia && s.Text.Length > 0 && s.Item.IsAnnouncements == announcement && s.Item.HasWords);
        int slide = now.LiveSlide;
        if (!now.IsOn("slide") && First(false) is >= 0 and var words) { slide = words; Sample("slide", new(true, "", null)); }
        // An announcement covers the words, so its sample comes only where the words do not show.
        if (!now.IsOn("ann") && !LookCatalog.Find(set).ShowsLayer("slide") && First(true) is >= 0 and var first) Sample("ann", new(true, "", null) { Index = first });
        return now with
        {
            Layers = layers, LiveSlide = slide, Carried = now.IsOn("slide") ? now.Carried : null,
            Looks = new Dictionary<string, string>(now.Looks) { [screen.Key] = set }, Enabled = new Dictionary<string, bool>(now.Enabled) { [screen.Key] = true },
        };
    }
}
