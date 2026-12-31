using Windows.System;

namespace ChurchPresenter.Data;

/// <summary>Where a key works. Everywhere is every page, so a key there cannot have another use on one page.</summary>
public enum KeyArea { Everywhere, Show, Edit, Lists }

/// <summary>A key with its modifiers. Its text, such as "Ctrl+Shift+K", is what the library stores and what the app shows.</summary>
public readonly record struct KeyChord(VirtualKey Key, VirtualKeyModifiers Modifiers = VirtualKeyModifiers.None)
{
    static readonly Dictionary<VirtualKey, string> Names = MakeNames();
    static readonly Dictionary<string, VirtualKey> Keys = Names.ToDictionary(n => n.Value, n => n.Key, StringComparer.OrdinalIgnoreCase);
    static readonly (VirtualKeyModifiers Flag, string Name)[] Order = [(VirtualKeyModifiers.Control, "Ctrl"), (VirtualKeyModifiers.Menu, "Alt"), (VirtualKeyModifiers.Shift, "Shift")];

    static Dictionary<VirtualKey, string> MakeNames()
    {
        var names = new Dictionary<VirtualKey, string>
        {
            [VirtualKey.PageUp] = "PageUp", [VirtualKey.PageDown] = "PageDown", [VirtualKey.Home] = "Home", [VirtualKey.End] = "End", [VirtualKey.Insert] = "Insert", [VirtualKey.Delete] = "Delete",
            [VirtualKey.Left] = "Left", [VirtualKey.Right] = "Right", [VirtualKey.Up] = "Up", [VirtualKey.Down] = "Down", [VirtualKey.Space] = "Space", [VirtualKey.Enter] = "Enter",
            [VirtualKey.Tab] = "Tab", [VirtualKey.Escape] = "Esc", [VirtualKey.Back] = "Backspace",
            // The signs of a US keyboard, by the number that Windows gives the key.
            [(VirtualKey)186] = ";", [(VirtualKey)187] = "=", [(VirtualKey)188] = ",", [(VirtualKey)189] = "-", [(VirtualKey)190] = ".", [(VirtualKey)191] = "/", [(VirtualKey)192] = "`",
            [(VirtualKey)219] = "[", [(VirtualKey)220] = "\\", [(VirtualKey)221] = "]", [(VirtualKey)222] = "'",
        };
        for (int i = 0; i < 24; i++) names[VirtualKey.F1 + i] = $"F{i + 1}";
        for (int i = 0; i < 26; i++) names[VirtualKey.A + i] = ((char)('A' + i)).ToString();
        for (int i = 0; i < 10; i++) { names[VirtualKey.Number0 + i] = i.ToString(); names[VirtualKey.NumberPad0 + i] = $"Num{i}"; }
        return names;
    }

    /// <summary>Reads a text such as "ctrl + shift + k"; null when it names no key.</summary>
    public static KeyChord? Parse(string text)
    {
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = VirtualKeyModifiers.None;
        foreach (var part in parts.SkipLast(1))
        {
            var flag = Order.FirstOrDefault(o => o.Name.Equals(part, StringComparison.OrdinalIgnoreCase)).Flag;
            if (flag == VirtualKeyModifiers.None) return null;
            modifiers |= flag;
        }
        return Keys.TryGetValue(parts[^1], out var key) ? new(key, modifiers) : null;
    }

    public override string ToString()
    {
        var held = Modifiers;
        return string.Join("+", Order.Where(o => held.HasFlag(o.Flag)).Select(o => o.Name).Append(Names.GetValueOrDefault(Key, "")));
    }

    public bool HasName => Names.ContainsKey(Key);
    /// <summary>Whether Ctrl or Alt is down. Without one, the key can be typing.</summary>
    public bool HasCommandModifier => (Modifiers & (VirtualKeyModifiers.Control | VirtualKeyModifiers.Menu)) != 0;
    public bool IsFunctionKey => Key is >= VirtualKey.F1 and <= VirtualKey.F24;

    /// <summary>Why this key cannot start a command or a macro; null when it can.</summary>
    public string? Refusal
    {
        get
        {
            bool ctrl = Modifiers.HasFlag(VirtualKeyModifiers.Control), alt = Modifiers.HasFlag(VirtualKeyModifiers.Menu), shift = Modifiers.HasFlag(VirtualKeyModifiers.Shift);
            if (Key == VirtualKey.F10 && !HasCommandModifier || alt && Key is VirtualKey.F4 or VirtualKey.Tab or VirtualKey.Space || Key == VirtualKey.Escape && HasCommandModifier || ctrl && alt && Key == VirtualKey.Delete)
                return $"Windows uses {this}.";
            if (!HasCommandModifier && !IsFunctionKey && Key is not (VirtualKey.PageUp or VirtualKey.PageDown)) return $"{this} needs Ctrl or Alt with it. A function key, PageUp or PageDown can be alone.";
            if (ctrl && !alt && (Key is VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down or VirtualKey.Home or VirtualKey.End or VirtualKey.Insert or VirtualKey.Delete or VirtualKey.Back or VirtualKey.Enter
                || !shift && Key is VirtualKey.C or VirtualKey.X or VirtualKey.V or VirtualKey.A))
                return $"{this} edits text in Windows apps.";
            return null;
        }
    }
}

/// <summary>
/// A command that has a key, or can get one. Default is the key it starts with. A fixed one only tells the operator its keys,
/// split with a comma. KeepsTyping: a text box gets the key.
/// </summary>
public sealed record AppCommand(string Id, string Name, KeyArea Area, string Default = "", bool IsFixed = false, bool KeepsTyping = false);

/// <summary>What has a key: a command, a macro or a slide group.</summary>
public sealed record KeyUse(object Source, string Name, bool IsFixed = false);

/// <summary>
/// The keys of the app. Each command is one line in <see cref="Commands"/>, and the library stores only what the user changed.
/// The key of a macro is in the macro and the key of a group is in the group; the check for a key in use knows all three.
/// </summary>
public static class Shortcuts
{
    public static AppCommand[] Commands { get; } =
    [
        new("ClearAll", "Clear all layers", KeyArea.Everywhere, "F1", KeepsTyping: true),
        new("ClearSlide", "Clear the slide", KeyArea.Everywhere, "F2"),
        new("ClearMedia", "Clear media", KeyArea.Everywhere, "F3"),
        new("ClearProps", "Clear props", KeyArea.Everywhere, "F4"),
        new("ClearAudio", "Clear audio", KeyArea.Everywhere, "F5"),
        new("ClearMessages", "Clear messages", KeyArea.Everywhere, "F6"),
        new("ClearAnnouncements", "Clear announcements", KeyArea.Everywhere, "F7"),
        new("ClearStage", "Clear the slide for the stage only", KeyArea.Everywhere),
        new("ScreensAudience", "Turn audience screens on or off", KeyArea.Everywhere),
        new("ScreensStage", "Turn stage screens on or off", KeyArea.Everywhere),
        new("Search", "Search", KeyArea.Everywhere, "Ctrl+K"),
        new("SampleNext", "Show the next sample content", KeyArea.Everywhere),
        new("PageShow", "Show page", KeyArea.Everywhere, "Ctrl+1", IsFixed: true),
        new("PageEdit", "Edit page", KeyArea.Everywhere, "Ctrl+2", IsFixed: true),
        new("Undo", "Undo a clear, a delete or an edit", KeyArea.Everywhere, "Ctrl+Z", IsFixed: true),
        new("Redo", "Redo an edit", KeyArea.Everywhere, "Ctrl+Y, Ctrl+Shift+Z", IsFixed: true),

        new("SlideNext", "Next slide", KeyArea.Show, "PageDown"),
        new("SlidePrevious", "Previous slide", KeyArea.Show, "PageUp"),
        new("SlideLive", "Go to the live slide", KeyArea.Show, "Ctrl+L"),
        new("ServiceChoose", "Choose a service", KeyArea.Show, "Ctrl+O"),
        new("ViewMedia", "Show or hide the media pane", KeyArea.Show, "Ctrl+B"),
        new("ViewSidebar", "Show or hide the sidebar", KeyArea.Show, "Ctrl+\\"),
        new("BinBack", "Back in the media bin", KeyArea.Show, "Alt+Left"),
        new("BinForward", "Forward in the media bin", KeyArea.Show, "Alt+Right"),
        new("SlideWords", "Edit the words of the selected or the live slide", KeyArea.Show, "Ctrl+E", KeepsTyping: true),
        new("SlideStep", "Next or previous slide, from the slides or the service", KeyArea.Show, "Right, Down, Space, Left, Up", IsFixed: true),
        new("SlideSelectAll", "Select all slides of the presentation, from the slides", KeyArea.Show, "Ctrl+A", IsFixed: true),
        new("SlideClipboard", "Cut, copy or paste the selected slides", KeyArea.Show, "Ctrl+X, Ctrl+C, Ctrl+V", IsFixed: true),
        new("SlideDuplicate", "Duplicate the selected slides", KeyArea.Show, "Ctrl+D", IsFixed: true),

        new("TabNew", "New tab", KeyArea.Edit, "Ctrl+T"),
        new("TabClose", "Close the tab", KeyArea.Edit, "Ctrl+W"),
        new("TabNext", "Next tab", KeyArea.Edit, "Ctrl+Tab"),
        new("TabPrevious", "Previous tab", KeyArea.Edit, "Ctrl+Shift+Tab"),
        new("TabCloseWindows", "Close the tab, as in other Windows apps", KeyArea.Edit, "Ctrl+F4", IsFixed: true),
        new("EditSlidesMove", "Move the selected slides, in their list", KeyArea.Edit, "Alt+Up, Alt+Down", IsFixed: true),
        // The keys of the canvas. EditorCanvas.Keys.cs does them.
        new("CanvasSelectAll", "Select all objects, on the canvas", KeyArea.Edit, "Ctrl+A", IsFixed: true),
        new("CanvasClipboard", "Cut, copy or paste: objects on the canvas, or slides in their list", KeyArea.Edit, "Ctrl+X, Ctrl+C, Ctrl+V", IsFixed: true),
        new("CanvasInPlace", "Paste objects where they were, on the canvas", KeyArea.Edit, "Ctrl+Shift+V", IsFixed: true),
        new("CanvasStyle", "Copy or paste the style of an object, on the canvas", KeyArea.Edit, "Ctrl+Alt+C, Ctrl+Alt+V", IsFixed: true),
        new("CanvasLetters", "Bold, italic or underlined words, on the canvas", KeyArea.Edit, "Ctrl+B, Ctrl+I, Ctrl+U", IsFixed: true),
        new("CanvasOpacity", "Opacity: 5 is 50%, 4 and 5 are 45%, and 0 is 100%, on the canvas", KeyArea.Edit, "0, 1, 2, 3, 4, 5, 6, 7, 8, 9", IsFixed: true),
        new("CanvasNext", "Select the next or the previous object, on the canvas", KeyArea.Edit, "Tab, Shift+Tab", IsFixed: true),
        new("CanvasDelete", "Delete objects, on the canvas", KeyArea.Edit, "Delete, Backspace", IsFixed: true),
        new("CanvasDuplicate", "Duplicate: objects on the canvas, or slides in their list", KeyArea.Edit, "Ctrl+D", IsFixed: true),
        new("CanvasGroup", "Group or ungroup objects, on the canvas", KeyArea.Edit, "Ctrl+G, Ctrl+Shift+G", IsFixed: true),
        new("CanvasForward", "Bring objects forward or to the front, on the canvas", KeyArea.Edit, "Ctrl+], Ctrl+Shift+]", IsFixed: true),
        new("CanvasBackward", "Send objects backward or to the back, on the canvas", KeyArea.Edit, "Ctrl+[, Ctrl+Shift+[", IsFixed: true),
        new("CanvasZoom", "Zoom in or out, on the canvas", KeyArea.Edit, "Ctrl+=, Ctrl+-", IsFixed: true),
        new("CanvasView", "Zoom to 100%, to the screen or to the selection, on the canvas", KeyArea.Edit, "Shift+0, Shift+1, Shift+2", IsFixed: true),
        new("CanvasMove", "Move objects, by 10 pixels with Shift, on the canvas", KeyArea.Edit, "Left, Right, Up, Down", IsFixed: true),

        new("ReflowSplit", "Split the slide at the caret, in Reflow", KeyArea.Edit, "Ctrl+Enter", IsFixed: true),
        new("ArrangementMove", "Move a group of the arrangement, in Reflow", KeyArea.Edit, "Ctrl+Left, Ctrl+Right", IsFixed: true),

        new("ListDelete", "Delete the selected item", KeyArea.Lists, "Delete", IsFixed: true),
        new("ListRename", "Rename the selected item", KeyArea.Lists, "F2", IsFixed: true),
        new("ListClear", "Clear the selection", KeyArea.Lists, "Esc", IsFixed: true),
    ];

    static Dictionary<string, string> _changes = [];

    /// <summary>A command got another key. Macros and groups tell of theirs by themselves.</summary>
    public static event Action? Changed;

    /// <summary>What the user changed: the id of a command and its key, empty for none. Set it to put back what the library stored.</summary>
    public static IReadOnlyDictionary<string, string> Changes
    {
        get => _changes;
        set { _changes = new(value); Changed?.Invoke(); }
    }

    public static AppCommand? Find(string id) => Array.Find(Commands, c => c.Id == id);
    public static bool IsChanged(AppCommand c) => _changes.TryGetValue(c.Id, out var key) && key != c.Default;
    public static string KeyOf(AppCommand c) => c.IsFixed ? c.Default : _changes.GetValueOrDefault(c.Id, c.Default);
    public static string KeyOf(string id) => Find(id) is { } c ? KeyOf(c) : "";
    /// <summary>A text for a tooltip, with the key of the command: "Back (Alt+Left)".</summary>
    public static string Tip(string text, string id) => KeyOf(id) is { Length: > 0 } key ? $"{text} ({key})" : text;

    public static void Set(AppCommand c, string key)
    {
        if (c.IsFixed || KeyOf(c) == key) return;
        if (key == c.Default) _changes.Remove(c.Id); else _changes[c.Id] = key;
        Changed?.Invoke();
    }

    // ---- Who has a key ----

    static bool Meet(KeyArea a, KeyArea b) => a != KeyArea.Lists && b != KeyArea.Lists && (a == b || a == KeyArea.Everywhere || b == KeyArea.Everywhere);

    /// <summary>
    /// What else has this key where it would work for <paramref name="source"/>. A group's key works alone and a command's key does
    /// not, so a group can only meet another group. <paramref name="keyOf"/> gives the keys of commands that are not set yet.
    /// </summary>
    public static IEnumerable<KeyUse> Users(string key, object source, Func<AppCommand, string>? keyOf = null)
    {
        if (key.Length == 0) yield break;
        if (source is SlideGroup group)
        {
            foreach (var g in GroupCatalog.All) if (g.Id != group.Id && g.Shortcut == key) yield return new(g, g.Name);
            yield break;
        }
        var area = (source as AppCommand)?.Area ?? KeyArea.Everywhere;
        foreach (var c in Commands)
            if (c != source as AppCommand && Meet(c.Area, area) && (c.IsFixed ? c.Default.Split(", ").Contains(key) : (keyOf ?? KeyOf)(c) == key)) yield return new(c, c.Name, c.IsFixed);
        foreach (var m in LiveState.Current.Macros)
            if (m.Id != (source as Macro)?.Id && m.Shortcut == key) yield return new(m, m.Name);
    }

    public static string KeyOf(object source) => source switch { AppCommand c => KeyOf(c), Macro m => m.Shortcut, SlideGroup g => g.Shortcut, _ => "" };

    /// <summary>
    /// Gives a key, or none, to a command, a macro or a group. What had the key loses it. Requires: nothing fixed has it.
    /// It is one step that Undo takes back.
    /// </summary>
    public static void Assign(object source, string key)
    {
        var others = Users(key, source).Where(u => !u.IsFixed).Select(u => u.Source).ToList();
        if (source is SlideGroup g)
        {
            var was = g.Shortcut;
            var lose = others.OfType<SlideGroup>().ToList();
            ContentLists.Edit($"Change key of {g.Name}", g, () => { foreach (var o in lose) o.Shortcut = ""; g.Shortcut = key; }, () => { g.Shortcut = was; foreach (var o in lose) o.Shortcut = key; });
            return;
        }
        var all = others.Append(source).Select(o => (Of: o, Was: KeyOf(o), Now: o == source ? key : "")).Where(x => x.Was != x.Now).ToList();
        if (all.Count == 0) return;
        static void Give(object to, string next)
        {
            if (to is AppCommand c) Set(c, next);
            else if (to is Macro m) { m.Shortcut = next; m.Touch(); }
        }
        var name = source switch { AppCommand c => c.Name, Macro m => m.Name, _ => "" };
        // First the keys that go, so two never have one key.
        UndoStack.Edit.Do($"Change key of {name}", () => { foreach (var x in all) Give(x.Of, x.Now); }, () => { foreach (var x in all.AsEnumerable().Reverse()) Give(x.Of, x.Was); }, about: source as IContent);
    }

    // ---- The keys of slides ----

    /// <summary>The key that a text names, for a slide: a letter A to Z, also a small one, or a digit. Null when it is something else.</summary>
    public static char? SlideKey(string text) => text is [var c] && char.IsAsciiLetterOrDigit(c) ? char.ToUpperInvariant(c) : null;

    /// <summary>
    /// The slide that a letter or a digit takes on the Show page: its index in the slides of the show, or null. The order is:
    /// 1. A text box, a list of choices or a dialog that has the focus gets the key, and nothing goes live.
    /// 2. A command or a macro cannot have such a key: its key has Ctrl or Alt with it, or is a function key, PageUp or PageDown.
    /// 3. The hot key of a slide of this item. It is only for this slide, so it goes before the key of a group, which is for every song.
    /// 4. The key of a group of this item, at the start of the group.
    /// When more than one place has the key, such as a chorus that plays again, the next one after the live slide goes live, and
    /// after the last one the first. A slide that Next skips goes live too, because the operator asks for it by name.
    /// </summary>
    public static int? SlideFor(LiveState live, ServiceItem item, char key)
    {
        var mine = Enumerable.Range(0, live.Slides.Count).Where(i => live.Slides[i].Item == item).ToList();
        var places = mine.Where(i => live.Slides[i].KeyText == key.ToString()).ToList();
        if (places.Count == 0 && item.GroupForKey(key) is { } group) places = mine.Where(i => live.Slides[i].Group == group && live.StartsGroup(i)).ToList();
        if (places.Count == 0) return null;
        return live.NextOf(places);
    }

    /// <summary>The first three names, and how many more there are.</summary>
    public static string Some(IReadOnlyList<string> names) => $"{string.Join(", ", names.Take(3))}{(names.Count > 3 ? $" and {names.Count - 3} more" : "")}";

    /// <summary>What else has the hot key of this slide in its presentation; null when nothing has. It is no error, because the order is fixed.</summary>
    public static string? SlideNote(Slide slide)
    {
        if (slide.KeyText is not [var key]) return null;
        var slides = slide.Item.Slides;
        var same = slides.Where(s => s != slide && s.KeyText == slide.KeyText).Select(s => s.Number).ToList();
        if (same.Count > 0) return $"{(same.Count == 1 ? $"Slide {same[0]} has" : $"Slides {string.Join(", ", same.SkipLast(1))} and {same[^1]} have")} the key {key} too. Each press goes to the next one.";
        var group = slides.Select(s => s.Group).Distinct().FirstOrDefault(g => GroupCatalog.Find(g)?.Shortcut == slide.KeyText);
        return group is null || slide.Group == group && slides.First(s => s.Group == group) == slide ? null : $"{key} is the key of the group {group}. In this presentation it goes to this slide and not to {group}.";
    }

    /// <summary>An item that comes back from a delete gives up its key when something else has it now.</summary>
    public static void GiveWay(object item)
    {
        if (!Users(KeyOf(item), item).Any()) return;
        if (item is Macro m) m.Shortcut = ""; else if (item is SlideGroup g) g.Shortcut = "";
    }

    /// <summary>What is wrong with a key that somebody wrote for a macro or a command; null when it is good or empty.</summary>
    public static string? Problem(string key, object source, Func<AppCommand, string>? keyOf = null)
    {
        if (key.Length == 0) return null;
        if (source is SlideGroup)
        {
            if (key is not [>= 'A' and <= 'Z' or >= '0' and <= '9']) return $"\"{key}\" is not one letter A to Z or one digit";
        }
        else if (KeyChord.Parse(key) is not { } chord) return $"\"{key}\" is no key. Write it as Ctrl+Shift+K or F8";
        else if (chord.ToString() != key) return $"write \"{key}\" as {chord}";
        else if (chord.Refusal is { } why) return why.TrimEnd('.');
        return Users(key, source, keyOf).FirstOrDefault() is { } user ? $"{user.Name} has {key}" : null;
    }
}
