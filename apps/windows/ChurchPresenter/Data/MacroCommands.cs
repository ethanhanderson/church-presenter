namespace ChurchPresenter.Data;

/// <summary>
/// Macro list changes that the Show page's macro panel and Settings › Macros both offer, so both behave the same.
/// Deletes go to <see cref="Trash"/> under <see cref="Scope"/>, so "Undo delete" and Ctrl+Z bring a macro back.
/// </summary>
public static class MacroCommands
{
    public const string Scope = "macros";
    static LiveState Live => LiveState.Current;

    /// <summary>The name, or the name with the lowest free number after it.</summary>
    public static string UniqueName(string name, Func<string, bool> taken)
    {
        if (!taken(name)) return name;
        int n = 2;
        while (taken($"{name} {n}")) n++;
        return $"{name} {n}";
    }

    public static string UniqueMacroName(string name) => UniqueName(name, n => Live.Macros.Any(m => m.Name == n));

    /// <summary>A change of the macros themselves, as a step that Undo takes back.</summary>
    static void Edit(string name, Macro m, Action redo, Action undo) => UndoStack.Edit.Do(name, redo, undo, about: m);

    /// <summary>Puts a new macro at a place, or at the end. Its name is free.</summary>
    public static void Add(Macro m, int? index = null)
    {
        m.Name = UniqueMacroName(m.Name);
        int at = index ?? Live.Macros.Count;
        Edit($"New macro {m.Name}", m, () => { if (!Live.Macros.Contains(m)) Live.Macros.Insert(Trash.At(at, Live.Macros.Count), m); }, () =>
        {
            Live.StopMacro(m);
            AppLibrary.SaveNow(); // What uses the macro is linked to its id before the macro goes.
            Live.Macros.Remove(m);
        });
    }

    /// <summary>Gives a macro another color or icon.</summary>
    public static void Dress(Macro m, Windows.UI.Color color, string glyph)
    {
        var (was, icon) = (m.Color, m.Glyph);
        if ((was, icon) != (color, glyph)) Edit($"Look of {m.Name}", m, () => (m.Color, m.Glyph) = (color, glyph), () => (m.Color, m.Glyph) = (was, icon));
    }

    /// <summary>
    /// Moves a macro next to another one of a list, which can show only some of the macros. Requires: shown has the macro at its new place.
    /// </summary>
    public static void MoveAsShown(Macro m, IReadOnlyList<Macro> shown)
    {
        int at = shown.ToList().IndexOf(m), from = Live.Macros.IndexOf(m);
        if (at < 0 || from < 0 || shown.Count < 2) return;
        var others = Live.Macros.Where(x => x != m).ToList();
        int to = at > 0 ? others.IndexOf(shown[at - 1]) + 1 : others.IndexOf(shown[1]);
        if (to == from) return;
        void Put(int place) { if (Live.Macros.IndexOf(m) is >= 0 and var now) Live.Macros.Move(now, Trash.At(place, Live.Macros.Count - 1)); }
        Edit($"Move {m.Name}", m, () => Put(to), () => Put(from));
    }

    /// <summary>The macros of a collection, or all of them, that have the typed words in the name, the key, what starts them or the first steps.</summary>
    public static List<Macro> Matching(string? collection, string typed) =>
        Live.Macros.Where(m => (collection is null || m.Collections.Contains(collection)) && typed.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => m.Tip.Contains(w, StringComparison.CurrentCultureIgnoreCase))).ToList();

    /// <summary>
    /// Removes the macro at once, with no dialog. Ensures: a running macro stops first; the restore puts it back at its
    /// place with its steps, triggers and collections, gives up a name or key another macro took meanwhile, and then calls
    /// <paramref name="restored"/>.
    /// </summary>
    public static void Delete(Macro m, Action<Macro>? restored = null)
    {
        if (m.IsRunning) Live.StopMacro(m);
        int at = Live.Macros.IndexOf(m);
        Live.Macros.Remove(m);
        Trash.Push(Scope, m.Name, () =>
        {
            if (Live.Macros.Contains(m)) return;
            var original = m.Name;
            m.Name = UniqueName(original, n => Live.Macros.Any(x => x.Name == n));
            Shortcuts.GiveWay(m);
            foreach (var c in m.Collections.Where(c => !Live.MacroCollections.Contains(c)).ToList()) m.Collections.Remove(c);
            Live.Macros.Insert(Trash.At(at, Live.Macros.Count), m);
            restored?.Invoke(m);
        }, m.Id);
    }

    static Macro? _naming;
    static string _nameBefore = "";

    /// <summary>Call when the caret goes into a macro's name box. Steps and scripts keep the name of now until <see cref="EndName"/>.</summary>
    public static void BeginName(Macro m)
    {
        if (_naming == m) return;
        EndName();
        ContentNames.Sync();
        (_naming, _nameBefore, ContentNames.Typing) = (m, m.Name, m.Id);
    }

    /// <summary>
    /// Call when the name is typed. Ensures: the macro has a name, and no other macro has it, because steps find a macro by its
    /// name; every step that ran it follows.
    /// </summary>
    /// <param name="typed">The text of the name box; null when the macro has it already.</param>
    public static void EndName(string? typed = null)
    {
        if (_naming is not { } m) return;
        var name = (typed ?? m.Name).Trim();
        m.Name = UniqueName(name.Length > 0 ? name : _nameBefore, n => Live.Macros.Any(x => x != m && x.Name == n));
        (_naming, ContentNames.Typing) = (null, null);
        ContentNames.Sync();
        var (was, now) = (_nameBefore, m.Name);
        // A macro of a dialog that is still open is in no list.
        if (now != was && Live.Macros.Contains(m)) UndoStack.Edit.Record($"Rename {was}", () => Put(now), () => Put(was));
        void Put(string to) { m.Name = UniqueName(to, n => Live.Macros.Any(x => x != m && x.Name == n)); ContentNames.Sync(); }
    }

    /// <summary>Adds a copy right after the macro and returns it. The copy has no key, so two macros never share one.</summary>
    public static Macro Duplicate(Macro m)
    {
        var copy = m.Duplicate(UniqueMacroName($"{m.Name} copy"));
        Add(copy, Live.Macros.IndexOf(m) + 1);
        return copy;
    }

    /// <summary>Adds a collection and returns its name, which is unique.</summary>
    public static string AddCollection(string name = "New collection")
    {
        var unique = UniqueName(name.Trim().Length == 0 ? "New collection" : name.Trim(), n => Live.MacroCollections.Contains(n));
        UndoStack.Edit.Do($"New collection {unique}", () => { if (!Live.MacroCollections.Contains(unique)) Live.MacroCollections.Add(unique); }, () => RemoveCollection(unique, forGood: true));
        return unique;
    }

    /// <summary>Renames a collection and every macro's membership. Returns false when the new name is empty or taken.</summary>
    public static bool RenameCollection(string old, string name)
    {
        name = name.Trim();
        if (!Live.MacroCollections.Contains(old) || name.Length == 0 || (name != old && Live.MacroCollections.Contains(name))) return false;
        static void Put(string from, string to)
        {
            int at = Live.MacroCollections.IndexOf(from);
            if (at < 0 || Live.MacroCollections.Contains(to)) return;
            Live.MacroCollections[at] = to;
            foreach (var m in Live.Macros) if (m.Collections.IndexOf(from) is >= 0 and var i) m.Collections[i] = to;
        }
        if (name != old) UndoStack.Edit.Do($"Rename {old}", () => Put(old, name), () => Put(name, old));
        return true;
    }

    /// <summary>Removes the collection only. Its macros stay, as in ProPresenter, and remain under All macros. Undo brings it back with its macros.</summary>
    /// <param name="forGood">For the undo of a new collection: it does not come to the deleted things.</param>
    public static void RemoveCollection(string name, bool forGood = false)
    {
        int at = Live.MacroCollections.IndexOf(name);
        if (at < 0) return;
        var members = Live.Macros.Where(m => m.Collections.Contains(name)).ToList();
        Live.MacroCollections.RemoveAt(at);
        foreach (var m in members) m.Collections.Remove(name);
        if (!forGood) Trash.Push(Scope, $"collection {name}", () =>
        {
            if (!Live.MacroCollections.Contains(name)) Live.MacroCollections.Insert(Trash.At(at, Live.MacroCollections.Count), name);
            foreach (var m in members.Where(Live.Macros.Contains)) if (!m.Collections.Contains(name)) m.Collections.Add(name);
        });
    }

    /// <summary>Puts the macro in the collection, or takes it out.</summary>
    public static void SetMember(Macro m, string collection, bool member)
    {
        void Put(bool on) { if (!on) m.Collections.Remove(collection); else if (!m.Collections.Contains(collection)) m.Collections.Add(collection); }
        if (m.Collections.Contains(collection) != member) Edit($"Collections of {m.Name}", m, () => Put(member), () => Put(!member));
    }
}
