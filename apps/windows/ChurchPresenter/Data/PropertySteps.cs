namespace ChurchPresenter.Data;

/// <summary>
/// Changes of a property on one or more objects, for a panel of fields. A drag makes many changes and one undo step: the step starts
/// with the first change and ends with <see cref="Close"/>. Ensures: each change shows at once; a step holds the values from before
/// its first change; another property, or other objects, start a step of their own. When a stack closes up because of a change, that is in the step too.
/// </summary>
/// <param name="list">All objects of the editor; null when the changes are not on a canvas.</param>
public sealed class PropertySteps(Func<IEnumerable<CanvasObject>?>? list = null)
{
    sealed class Step(string label, List<CanvasObject> on, object old, ObjectPlaces places, Action undo)
    {
        public ObjectPlaces Places => places;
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
            var places = new ObjectPlaces(list?.Invoke());
            open = (key, new(label, on, before, places, () => { for (int i = 0; i < on.Count; i++) set(on[i], before[i]); places.Restore(); }));
            _open = open;
        }
        var after = on.Zip((List<T>)open.Step.Old, next).ToList();
        var all = list?.Invoke();
        void Do() { for (int i = 0; i < on.Count; i++) set(on[i], after[i]); ObjectPlaces.Settle(all); }
        // Each change starts from the places before the step, so a slider that comes back brings all objects back.
        open.Step.Places.Restore();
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
