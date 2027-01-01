using System.Collections.ObjectModel;

namespace ChurchPresenter.Data;

/// <summary>
/// The steps, the triggers and the start choice of one macro at one time. A step names other content by its name, and an undo that
/// brings an old name back is settled by <see cref="ContentNames"/>, as for all other content.
/// </summary>
public sealed record MacroState(string Steps, string Triggers, RunAgain WhenRunning)
{
    public static MacroState Of(Macro m) => new(ContentJson.Write(m.Steps), ContentJson.Write(m.Triggers), m.WhenRunning);

    /// <summary>Gives the macro this state, with new step and trigger objects.</summary>
    public void Put(Macro m)
    {
        m.Steps.Clear();
        foreach (var s in ContentJson.Read<List<MacroStep>>(Steps)) m.Steps.Add(s);
        m.Triggers.Clear();
        foreach (var t in ContentJson.Read<List<MacroTrigger>>(Triggers)) m.Triggers.Add(t);
        m.WhenRunning = WhenRunning;
        m.Touch();
    }
}

/// <summary>
/// The undo steps of one open macro. The editor changes the macro in place and then calls <see cref="Record"/>, so one undo step can
/// hold a whole word that someone typed.
/// </summary>
public sealed class MacroEdits(Macro macro)
{
    MacroState _last = MacroState.Of(macro);

    /// <summary>Raised when an undo or a redo gave a macro other step objects.</summary>
    public static event Action<Macro>? Replaced;

    /// <summary>Makes what changed since the last call one undo step. Does nothing when the macro is as it was.</summary>
    public void Record(string name)
    {
        var (before, after, m) = (_last, MacroState.Of(macro), macro);
        if (before == after) return;
        _last = after;
        UndoStack.Edit.Record($"{name} in {m.Name}", () => Put(m, after), () => Put(m, before));
    }

    /// <summary>Takes the macro as it is now, because something else changed it and that has its own undo step.</summary>
    public void Forget() => _last = MacroState.Of(macro);

    /// <summary>Tells an open editor that something else changed the macro, such as an agent.</summary>
    public static void Renew(Macro m) => Replaced?.Invoke(m);

    static void Put(Macro m, MacroState state) { state.Put(m); Renew(m); }
}

/// <summary>
/// Changes of the step list. An If or a Repeat is one thing with the steps to its End: a copy, a duplicate and a move take them all.
/// None of these makes an undo step; <see cref="MacroEdits"/> does.
/// </summary>
public static class StepCommands
{
    /// <summary>The steps that the last copy took. They stay in the app: another program has no use for them.</summary>
    public static IReadOnlyList<MacroStep> Copied { get; private set; } = [];
    /// <summary>Copied steps name the content of their library, so they do not go to another one.</summary>
    internal static void ForgetCopied() => Copied = [];

    /// <summary>The chosen steps in the order of the macro, each If and Repeat with its whole block. An Else or an End alone means nothing, so it is left out.</summary>
    public static List<MacroStep> Whole(Macro m, IEnumerable<MacroStep> chosen)
    {
        var want = new SortedSet<int>();
        foreach (int i in chosen.Select(m.Steps.IndexOf).Where(i => i >= 0))
        {
            if (m.Steps[i] is IfStep or RepeatStep) for (int j = i, end = m.BlockAt(i).End; j <= end; j++) want.Add(j);
            else if (!m.Steps[i].IsStructural) want.Add(i);
        }
        return want.Select(i => m.Steps[i]).ToList();
    }

    public static void Copy(Macro m, IEnumerable<MacroStep> chosen)
    {
        if (Whole(m, chosen) is { Count: > 0 } steps) Copied = steps.Select(s => s.Copy()).ToList();
    }

    /// <summary>Puts the copied steps after a step, or at the end when it is null. Returns the new steps.</summary>
    public static List<MacroStep> Paste(Macro m, MacroStep? after) => Insert(m, Copied.Select(s => s.Copy()).ToList(), after);

    /// <summary>Puts a copy right after the chosen steps and returns it.</summary>
    public static List<MacroStep> Duplicate(Macro m, IEnumerable<MacroStep> chosen)
    {
        var steps = Whole(m, chosen);
        return steps.Count == 0 ? steps : Insert(m, steps.Select(s => s.Copy()).ToList(), steps[^1]);
    }

    public static List<MacroStep> Insert(Macro m, List<MacroStep> steps, MacroStep? after)
    {
        int at = after is null ? m.Steps.Count : m.Steps.IndexOf(after) + 1;
        foreach (var s in steps) m.Steps.Insert(at++, s);
        return steps;
    }

    /// <summary>
    /// Removes the chosen steps. Without its If, an Else or an End would close another block, so the If, its Else and its End always go
    /// together, whichever of them was chosen but for an Else alone. The steps between them stay when they are not chosen.
    /// </summary>
    public static void Delete(Macro m, IEnumerable<MacroStep> chosen)
    {
        var gone = chosen.ToHashSet();
        for (int i = 0; i < m.Steps.Count; i++)
        {
            if (m.Steps[i] is not (IfStep or RepeatStep)) continue;
            var (other, end, closed) = m.BlockAt(i);
            if (!gone.Contains(m.Steps[i]) && !(closed && gone.Contains(m.Steps[end]))) continue;
            gone.Add(m.Steps[i]);
            if (closed) gone.Add(m.Steps[end]);
            if (other is { } e) gone.Add(m.Steps[e]);
        }
        foreach (var s in gone) m.Steps.Remove(s);
    }

    /// <summary>Moves the chosen steps by one place up (-1) or down (1). Returns false when there is no place left.</summary>
    public static bool Move(Macro m, IEnumerable<MacroStep> chosen, int by)
    {
        // An Else or an End can move alone: that changes which steps are in the block.
        var picked = chosen.ToList();
        var steps = Whole(m, picked).Union(picked).Select(m.Steps.IndexOf).Where(i => i >= 0).Order().ToList();
        if (steps.Count == 0 || steps[0] + by < 0 || steps[^1] + by >= m.Steps.Count) return false;
        if (by > 0) steps.Reverse();
        foreach (int i in steps) m.Steps.Move(i, i + by);
        return true;
    }

    /// <summary>Turns steps off or on. An Else and an End follow their If or Repeat.</summary>
    public static void Turn(IEnumerable<MacroStep> chosen, bool on)
    {
        foreach (var s in chosen.Where(s => !s.IsStructural)) s.IsEnabled = on;
    }
}
