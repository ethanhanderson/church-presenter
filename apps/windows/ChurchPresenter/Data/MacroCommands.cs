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
            if (m.Shortcut.Length > 0 && Live.Macros.Any(x => x.Shortcut == m.Shortcut)) m.Shortcut = "";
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
    }

    /// <summary>Adds a copy right after the macro and returns it. The copy has no key, so two macros never share one.</summary>
    public static Macro Duplicate(Macro m)
    {
        var copy = m.Duplicate(UniqueMacroName($"{m.Name} copy"));
        Live.Macros.Insert(Live.Macros.IndexOf(m) + 1, copy);
        return copy;
    }

    /// <summary>Adds a collection and returns its name, which is unique.</summary>
    public static string AddCollection(string name = "New collection")
    {
        var unique = UniqueName(name.Trim().Length == 0 ? "New collection" : name.Trim(), n => Live.MacroCollections.Contains(n));
        Live.MacroCollections.Add(unique);
        return unique;
    }

    /// <summary>Renames a collection and every macro's membership. Returns false when the new name is empty or taken.</summary>
    public static bool RenameCollection(string old, string name)
    {
        name = name.Trim();
        int at = Live.MacroCollections.IndexOf(old);
        if (at < 0 || name.Length == 0 || (name != old && Live.MacroCollections.Contains(name))) return false;
        Live.MacroCollections[at] = name;
        foreach (var m in Live.Macros)
        {
            int i = m.Collections.IndexOf(old);
            if (i >= 0) m.Collections[i] = name;
        }
        return true;
    }

    /// <summary>Removes the collection only. Its macros stay, as in ProPresenter, and remain under All macros.</summary>
    public static void RemoveCollection(string name)
    {
        Live.MacroCollections.Remove(name);
        foreach (var m in Live.Macros) m.Collections.Remove(name);
    }

    /// <summary>Puts the macro in the collection, or takes it out.</summary>
    public static void SetMember(Macro m, string collection, bool member)
    {
        if (member && !m.Collections.Contains(collection)) m.Collections.Add(collection);
        else if (!member) m.Collections.Remove(collection);
    }
}
