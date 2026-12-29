namespace ChurchPresenter.Data;

/// <summary>
/// Changes of a property on one or more objects, for a panel of fields. A drag makes many changes and one undo step: the step starts
/// with the first change and ends with <see cref="Close"/>. Ensures: each change shows at once; a step holds the values from before
/// its first change; another property, or other objects, start a step of their own.
/// </summary>
public sealed class PropertySteps
{
    sealed class Step(string label, List<CanvasObject> on, object old, Action undo)
    {
        public string Label => label;
        public List<CanvasObject> On => on;
        public object Old => old;
        public Action Undo => undo;
        public Action Redo { get; set; } = () => { };
    }

    (string Key, Step Step)? _open;

    /// <summary>This property changes now, and its step is not closed.</summary>
    public bool IsOpen(string key) => _open?.Key == key;

    /// <param name="next">The new value of an object, from the value before the step.</param>
    public void Change<T>(string key, string label, List<CanvasObject> on, Func<CanvasObject, T> get, Action<CanvasObject, T> set, Func<CanvasObject, T, T> next)
    {
        if (_open is not { } open || open.Key != key || !open.Step.On.SequenceEqual(on))
        {
            if (on.TrueForAll(o => EqualityComparer<T>.Default.Equals(get(o), next(o, get(o))))) return;
            Close();
            var before = on.Select(get).ToList();
            open = (key, new(label, on, before, () => { for (int i = 0; i < on.Count; i++) set(on[i], before[i]); }));
            _open = open;
        }
        var after = on.Zip((List<T>)open.Step.Old, next).ToList();
        void Do() { for (int i = 0; i < on.Count; i++) set(on[i], after[i]); }
        Do();
        open.Step.Redo = Do;
    }

    /// <summary>Makes the changes one undo step. Returns false when there are none.</summary>
    public bool Close()
    {
        if (_open is not { Step: var s }) return false;
        _open = null;
        UndoStack.Edit.Record(s.Label, s.Redo, s.Undo);
        return true;
    }
}
