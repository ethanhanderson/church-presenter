using System.Collections.ObjectModel;
using ChurchPresenter.Storage;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// The show engine: snapshots and history, locks, props, stage message, timers, messages, the audio playlist, and macros
/// with waits, triggers, a dry run and whole-run undo. Every change goes through these methods and TakeSlide, Cue and
/// Clear, so locks and history see all of them. Tick runs from the window's timer, so it keeps time on every page.
/// </summary>
public sealed partial class LiveState : IScriptHost
{
    bool _quiet, _dry;
    int _batch, _inMacro;

    void RaiseOutput() { if (!_quiet) OutputChanged?.Invoke(); }

    // ---- Notes: what the engine did not do, and why ----
    /// <summary>Raised when the engine holds or skips something the operator should know about, such as a cue a lock stopped.</summary>
    public event Action<string>? Noted;
    List<string>? _runLog;
    List<string>? _dryNotes;
    void Log(string text) { if (_dry) _dryNotes?.Add(text); else _runLog?.Add(text); }
    void Note(string text) { Log(text); if (!_dry && _inMacro == 0) Noted?.Invoke(text); }
    /// <summary>A short notice for the operator from outside the engine, such as a delete that can be undone.</summary>
    public void Announce(string text) => Noted?.Invoke(text);

    /// <summary>
    /// A step that will not do its work (a missing file, a locked layer, a name that does not exist). The dry run lists
    /// these lines in DrySkips, so the editor warns about them by fact, not by guessing from the words of a log line.
    /// </summary>
    internal void Skip(string text) { if (_dry) _drySkips.Add(text); Note(text); }
    readonly HashSet<string> _drySkips = [];
    public IReadOnlyCollection<string> DrySkips => _drySkips;

    // ---- Snapshots and history ----
    public ObservableCollection<HistoryEntry> History { get; } = [];

    public OutputSnapshot Snapshot() => new(
        Layers.ToDictionary(l => l.Key, l => new LayerState(l.IsOn, l.Content, _cues.GetValueOrDefault(l.Key), l.Opacity, l.FadeSeconds) { Area = l.Area, Blend = l.Blend, Props = l.Kind == LayerKind.Props ? _props.ToArray() : Array.Empty<LiveProp>() }),
        _words.Index, _stageMessage, Screens.ToDictionary(s => s.Key, s => s.Look), AudienceOn, StageOn) { Order = Layers.Select(l => l.Key).ToList(), Enabled = Screens.ToDictionary(s => s.Key, s => s.IsEnabled), Carried = _words.Carried,
            Announced = _announced.Index, CarriedAnnouncement = _announced.Carried, InAnnouncements = _layered == _announced, Cued = _cued.Index, InCue = _place == _cued };

    /// <summary>The slide at a place in the show, or null.</summary>
    public Slide? SlideAt(int index) => index >= 0 && index < Slides.Count ? Slides[index] : null;

    void Commit(string summary, string glyph, OutputSnapshot? beforeMacro = null, ServiceItem? clock = null)
    {
        if (_batch > 0 || _dry) return;
        if (clock is not null && History.Count > 0 && History[0].Clock == clock) History.RemoveAt(0);
        History.Insert(0, new HistoryEntry { Summary = summary, Glyph = glyph, After = Snapshot(), BeforeMacro = beforeMacro, Clock = clock });
        while (History.Count > 80) History.RemoveAt(History.Count - 1);
    }

    void RestoreCore(OutputSnapshot o)
    {
        foreach (var l in Layers)
        {
            if (!o.Layers.ContainsKey(l.Key)) continue; // Added after that moment: leave it as it is.
            var st = o.Layer(l.Key);
            l.Content = st.Content;
            l.IsOn = st.On;
            l.Opacity = st.Opacity;
            l.FadeSeconds = st.Fade;
            (l.Area, l.Blend) = (st.Area, st.Blend);
            if (l.Kind == LayerKind.Props) { _props.Clear(); _props.AddRange(st.Props); }
            if (st.Cue is { } c)
            {
                bool changed = !_cues.TryGetValue(l.Key, out var old) || old.Title != c.Title;
                _cues[l.Key] = c;
                if (changed && !_dry) TrackCue(l.Key, c);
            }
            else _cues.Remove(l.Key);
        }
        _words.Set(o.LiveSlide, o.Carried);
        _announced.Set(o.Announced, o.CarriedAnnouncement);
        _cued.Set(o.Cued);
        _layered = o.InAnnouncements ? _announced : _words;
        _place = o.InCue ? _cued : _layered;
        _stageMessage = o.StageMessage;
        foreach (var sc in Screens) if (o.Looks.TryGetValue(sc.Key, out var look)) sc.Look = look;
        foreach (var sc in Screens) if (o.Enabled.TryGetValue(sc.Key, out var on)) sc.IsEnabled = on;
        var msg = L("msg");
        foreach (var m in Messages) if (m.IsShowing && !(msg.IsOn && msg.Content == m.Preview)) { m.IsShowing = false; m.HideLeft = 0; }
    }


    /// <summary>Puts the screens back as they were at that moment. The return is itself a point in the history.</summary>
    public void Restore(HistoryEntry e) { RestoreCore(e.After); AfterRestore($"Went back to {e.TimeText}"); }

    /// <summary>Undoes a whole macro run in one step: the screens go back to the moment before it started.</summary>
    public void UndoMacro(HistoryEntry e)
    {
        if (e.BeforeMacro is not { } before) return;
        RestoreCore(before);
        AfterRestore($"Undid {e.Summary}");
    }

    void AfterRestore(string why)
    {
        CameByClock = false;
        MarkLiveItem();
        _lastClear = null;
        Raise(nameof(CanUndo)); Raise(nameof(LiveSlideIndex)); Raise(nameof(StageMessage)); Raise(nameof(AudienceOn)); Raise(nameof(StageOn));
        Commit(why, "\uE7A7");
        RaiseOutput();
    }

    // ---- Custom layers ----
    int _customCount;

    /// <summary>
    /// Adds a layer of the operator's own. A color wash goes on top, so it can fade the whole picture; text goes just
    /// above the slide; video that fills the screen goes below the media, so a loop covers the camera; other layers just above the media. A new
    /// layer thus starts where it is most often wanted.
    /// </summary>
    /// <param name="fills">See <see cref="Layer.Fills"/>.</param>
    public Layer AddLayer(string name, LayerKind kind, bool fills = false)
    {
        var key = $"c{++_customCount}";
        var layer = new Layer
        {
            Key = key, Name = name.Trim().Length > 0 ? name.Trim() : $"Layer {_customCount}", Kind = kind, Glyph = Layer.KindGlyph(kind),
            Content = kind switch { LayerKind.Shader => ShaderCatalog.Backgrounds.FirstOrDefault()?.Name ?? "", LayerKind.Color => "#000000", LayerKind.Text => "Text", _ => "" },
            Opacity = kind == LayerKind.Color ? 0.5 : 1, Fills = fills,
        };
        // A key comes again after a restart. What a layer set said about the layer that had it before is not about this one.
        foreach (var set in LookCatalog.All) { set.Hides.Remove(key); set.Masks.Remove(key); }
        int at = kind == LayerKind.Color ? 0 : Layers.IndexOf(L(kind == LayerKind.Text ? "slide" : "media")) + (fills ? 1 : 0);
        Layers.Insert(Math.Max(0, at), layer);
        foreach (var g in ClearGroups.Where(g => g.TakesNewLayers && (layer.IsVisual))) g.Keys.Add(key);
        NotifyClearGroups();
        Commit($"Added layer {layer.Name}", layer.Glyph);
        RaiseOutput();
        return layer;
    }

    /// <summary>
    /// Makes the stack equal to a list, top first: it adds, renames, moves and removes layers of the operator's own, and sets each
    /// opacity. A layer that stays is the same object, so what it shows goes on. Requires: the list has every built-in layer once.
    /// </summary>
    internal void ArrangeLayers(IReadOnlyList<LayerSetting> wanted)
    {
        foreach (var gone in Layers.Where(l => wanted.All(w => w.Key != l.Key)).ToList())
        {
            Layers.Remove(gone);
            _cues.Remove(gone.Key);
            Transport.RemoveAll(t => t.LayerKey == gone.Key);
            foreach (var g in ClearGroups) g.Keys.Remove(gone.Key);
        }
        int at = 0;
        foreach (var w in wanted.OrderBy(w => w.Key == "audio"))
        {
            var layer = Layers.FirstOrDefault(l => l.Key == w.Key);
            if (layer is null)
            {
                Layers.Insert(at, layer = new Layer { Key = w.Key, Name = w.Name, Kind = w.Kind, Glyph = Layer.KindGlyph(w.Kind), Content = w.Content });
                foreach (var set in LookCatalog.All) { set.Hides.Remove(w.Key); set.Masks.Remove(w.Key); }
                foreach (var g in ClearGroups.Where(g => g.TakesNewLayers && !g.Keys.Contains(w.Key))) g.Keys.Add(w.Key);
                if (int.TryParse(w.Key.AsSpan(1), out var n)) _customCount = Math.Max(_customCount, n);
            }
            else if (Layers.IndexOf(layer) != at) Layers.Move(Layers.IndexOf(layer), at);
            if (layer.IsCustom)
            {
                layer.Name = w.Name;
                if (layer.Content != w.Content) { if (layer.IsVideo) { _cues.Remove(w.Key); layer.IsOn = false; } layer.Content = w.Content; }
            }
            (layer.FadeSeconds, layer.Opacity, layer.Area, layer.Blend, layer.Fills) = (0, w.Opacity, w.Area, w.Blend, w.Fills);
            at++;
        }
        NotifyClearGroups();
        Commit("Changed the layers", "\uE81E");
        RaiseOutput();
    }

    /// <summary>A key for a new layer that no layer has.</summary>
    internal string FreeLayerKey(IEnumerable<string> also)
    {
        var used = Layers.Select(l => l.Key).Concat(also).ToHashSet();
        int n = _customCount + 1;
        while (used.Contains($"c{n}")) n++;
        return $"c{n}";
    }

    /// <summary>Puts the stored layer stack back. Ensures: every built-in layer is there, and audio is last.</summary>
    internal void RestoreLayers(IReadOnlyList<LayerSetting> saved)
    {
        var builtIn = Layers.Where(l => !l.IsCustom).ToDictionary(l => l.Key);
        var order = new List<Layer>();
        foreach (var s in saved.DistinctBy(s => s.Key))
        {
            // A macro can leave a layer faded out. A built-in layer that starts out invisible would look like a broken app.
            if (builtIn.Remove(s.Key, out var l)) l.Opacity = s.Opacity > 0 ? s.Opacity : 1;
            else if (s.Kind >= LayerKind.Text) l = new Layer { Key = s.Key, Name = s.Name, Kind = s.Kind, Glyph = Layer.KindGlyph(s.Kind), Content = s.Content, Opacity = s.Opacity };
            else continue;
            (l.Area, l.Blend, l.Fills) = (s.Area is { IsValid: true } ? s.Area : null, s.Blend, s.Fills);
            order.Add(l);
            if (s.Key.StartsWith('c') && int.TryParse(s.Key.AsSpan(1), out var n)) _customCount = Math.Max(_customCount, n);
        }
        order.AddRange(builtIn.Values);
        Layers.Clear();
        foreach (var l in order.OrderBy(l => l.Key == "audio")) Layers.Add(l);
    }

    public void RemoveLayer(string key)
    {
        var l = L(key);
        if (!l.IsCustom) return;
        int at = Layers.IndexOf(l);
        bool hadCue = _cues.TryGetValue(key, out var cue);
        var groups = ClearGroups.Where(g => g.Keys.Contains(key)).ToList();
        Layers.Remove(l);
        _cues.Remove(key);
        Transport.RemoveAll(t => t.LayerKey == key);
        foreach (var g in groups) g.Keys.Remove(key);
        NotifyClearGroups();
        Commit($"Removed layer {l.Name}", "\uE74D");
        RaiseOutput();
        Trash.Push("layers", $"layer {l.Name}", () =>
        {
            if (Layers.Any(x => x.Key == key)) return;
            Layers.Insert(Trash.At(at, Layers.Count), l);
            if (hadCue) { _cues[key] = cue!; if (l.IsOn) TrackCue(key, cue!); }
            foreach (var g in groups.Where(ClearGroups.Contains)) g.Keys.Add(key);
            NotifyClearGroups();
            Commit($"Restored layer {l.Name}", "\uE7A7");
            RaiseOutput();
        });
    }

    /// <summary>Moves a layer up (toward the top of the stack) or down. Audio stays last: it draws nothing.</summary>
    /// <summary>After a drag in the layers list: audio goes back to the end, and the screens redraw in the new order.</summary>
    public void LayersReordered()
    {
        var audio = L("audio");
        if (Layers.IndexOf(audio) != Layers.Count - 1) Layers.Move(Layers.IndexOf(audio), Layers.Count - 1);
        RaiseOutput();
    }

    public void MoveLayer(string key, int delta)
    {
        var l = L(key);
        int from = Layers.IndexOf(l), to = Math.Clamp(from - delta, 0, Layers.Count - 2);
        if (l.Key == "audio" || to == from) return;
        Layers.Move(from, to);
        RaiseOutput();
    }

    /// <summary>Sets what a custom layer shows (text, a shader name, a #color or a bin file) and turns it on.</summary>
    public void SetLayer(string key, string content)
    {
        var l = L(key);
        if (l.IsLocked && _inMacro > 0) { Skip($"{l.Name} is locked: not changed"); return; }
        if (l.Kind == LayerKind.Video)
        {
            if (SourceCatalog.Find(content) is { Missing: false } e)
            {
                bool same = l.IsOn && _cues.TryGetValue(key, out var old) && old.Title == e.Cue.Title;
                _cues[key] = e.Cue;
                l.Content = e.Name;
                if (!same && !_dry) TrackCue(key, e.Cue);
            }
            else { Skip($"{content}: not a playable file"); return; }
        }
        else l.Content = content;
        l.IsOn = true;
        _lastClear?.Remove(key);
        Log($"{l.Name}: {content}");
        Commit($"{l.Name}: {content}", l.Glyph);
        RaiseOutput();
    }

    /// <summary>Puts a layer at a place on the screens (null for all of it), and says how it mixes with the layers below it.</summary>
    public void SetPlace(string key, LayerArea? area, PictureBlend blend)
    {
        var l = L(key);
        if (l.Area == area && l.Blend == blend) return;
        (l.Area, l.Blend) = (area, blend);
        CommitLast($"{l.Name} place", $": {(area is null ? "whole screen" : $"{area.Width:P0} × {area.Height:P0}")}, {Layer.BlendName(blend).ToLowerInvariant()} blend", l.Glyph);
        RaiseOutput();
    }

    /// <summary>A drag of a slider and a spin button send many values: this keeps one history entry for them, not one per step.</summary>
    void CommitLast(string what, string value, string glyph)
    {
        if (_batch == 0 && !_dry && History.Count > 0 && History[0].Summary.StartsWith(what, StringComparison.Ordinal) && (DateTime.Now - History[0].Time).TotalSeconds < 3)
            History.RemoveAt(0);
        Commit(what + value, glyph);
    }

    /// <summary>Changes a layer's opacity, over seconds when asked, so a macro can fade a layer in or out.</summary>
    public void SetOpacity(string key, double value, double seconds = 0)
    {
        var l = L(key);
        l.FadeSeconds = seconds;
        l.Opacity = value;
        Log($"{l.Name} opacity {l.Opacity:P0}{(seconds > 0 ? $" over {seconds:0.#} s" : "")}");
        CommitLast($"{l.Name} opacity", $" {l.Opacity:P0}", l.Glyph);
        RaiseOutput();
    }

    // ---- Deletes that the panels and the commands share ----
    /// <summary>
    /// Deletes a timer. Ctrl+Z puts it back in its place, stopped where it was, under a free name. Messages and macros that name
    /// it work again once it is back.
    /// </summary>
    public void RemoveTimer(ShowTimer t)
    {
        int at = Timers.IndexOf(t);
        if (at < 0) return;
        if (t.IsRunning) t.Stop();
        Timers.RemoveAt(at);
        Trash.Push("timers", t.Name, () =>
        {
            if (Timers.Contains(t)) return;
            t.Name = MacroCommands.UniqueName(t.Name, n => Timer(n) is not null);
            Timers.Insert(Trash.At(at, Timers.Count), t);
        }, t.Id);
    }

    /// <summary>
    /// Takes a message down if it is up, then deletes it. Ctrl+Z puts it back in its place, off screen: a restore never shows a
    /// message by itself.
    /// </summary>
    public void RemoveMessage(ShowMessage m)
    {
        int at = Messages.IndexOf(m);
        if (at < 0) return;
        if (m.IsShowing) HideMessage();
        Messages.RemoveAt(at);
        Trash.Push("messages", m.Name, () =>
        {
            if (Messages.Contains(m)) return;
            m.IsShowing = false;
            m.Name = MacroCommands.UniqueName(m.Name.Length > 0 ? m.Name : "Message", n => Messages.Any(x => x.Name == n));
            Messages.Insert(Trash.At(at, Messages.Count), m);
        }, m.Id);
    }

    // ---- Locks ----
    public void SetLocked(string key, bool locked)
    {
        var l = L(key);
        if (!l.CanLock || l.IsLocked == locked) return;
        l.IsLocked = locked;
        if (!locked && _inMacro == 0) Noted?.Invoke($"{l.Name} unlocked");
        RaiseOutput();
    }

    /// <summary>Plays the cue a lock held back, and unlocks the layer: the operator chose it over what was locked.</summary>
    public void PlayHeld(string key)
    {
        var l = L(key);
        if (l.Held is not { } cue) return;
        l.Held = null;
        l.IsLocked = false;
        Cue(key, cue);
    }

    public void DropHeld(string key) { L(key).Held = null; RaiseOutput(); }

    // ---- Props and stage message ----
    /// <summary>The props on the layer, the last one on top. The ones that left stay for their fade, until the layer has new ones.</summary>
    readonly List<LiveProp> _props = [];
    /// <summary>The most props that wait for their fade.</summary>
    const int MostLeaving = 4;

    /// <summary>The names of the props that show, the top one last.</summary>
    public IReadOnlyList<string> PropsOn => L("props").IsOn ? _props.Where(p => p.IsOn).Select(p => p.Name).ToList() : [];
    public bool IsPropOn(string name) => L("props").IsOn && _props.Exists(p => p.IsOn && p.Name == name);
    /// <summary>Seconds before a prop clears by itself; 0 when it stays or does not show.</summary>
    public double PropClearLeft(string name) => IsPropOn(name) ? _props.Find(p => p.IsOn && p.Name == name)!.Left : 0;

    /// <summary>The countdown of a prop that comes on now. A video gets one second more, because the first tick comes sooner than after a second.</summary>
    static double StayOf(string name) => PropCatalog.Find(name) is not { } prop ? 0 : prop.ClearsAtEnd && prop.VideoSeconds is > 0 and var video ? Math.Ceiling(video) + 1 : prop.AutoClear;

    /// <summary>Sets a prop's auto-clear. Ensures: a prop already on air starts the new countdown now (or stops it, for 0).</summary>
    public void SetPropAutoClear(string name, double seconds, bool atEnd = false)
    {
        if (PropCatalog.Find(name) is not { } prop) return;
        prop.AutoClear = Math.Max(0, seconds);
        prop.ClearsAtEnd = atEnd;
        if (!IsPropOn(name)) return;
        int at = _props.FindIndex(p => p.IsOn && p.Name == name);
        _props[at] = _props[at] with { Left = StayOf(name) };
        RaiseOutput();
    }

    /// <summary>Puts a prop on top of the ones that show. One that shows already stays where it is, and its countdown starts again.</summary>
    /// <param name="alone">The other props leave.</param>
    public void ShowProp(string name, bool alone = false)
    {
        var layer = L("props");
        if (layer.IsLocked && _inMacro > 0) { Skip("Props is locked: prop not changed"); return; }
        if (PropCatalog.Find(name) is null) { Skip($"No prop named {name}"); return; }
        if (!layer.IsOn || alone) for (int i = 0; i < _props.Count; i++) if (_props[i].Name != name || !layer.IsOn) _props[i] = _props[i] with { IsOn = false, Left = 0 };
        var now = new LiveProp(name, true, StayOf(name));
        int at = _props.FindIndex(p => p.Name == name);
        if (at >= 0 && _props[at].IsOn) _props[at] = now;
        else { if (at >= 0) _props.RemoveAt(at); _props.Add(now); }
        while (_props.Count(p => !p.IsOn) > MostLeaving) _props.Remove(_props.Find(p => !p.IsOn)!);
        layer.IsOn = true;
        layer.Content = PropText;
        _lastClear?.Remove("props");
        Raise(nameof(CanUndo));
        Log($"Showed prop {name}");
        Commit($"Prop: {name}", "\uECA5");
        RaiseOutput();
    }

    /// <summary>Takes one prop off, or all of them with an empty name. The others stay.</summary>
    public void ClearProp(string name = "")
    {
        var layer = L("props");
        if (layer.IsLocked && _inMacro > 0) { Skip("Props is locked: prop not changed"); return; }
        if (name.Length > 0 && !IsPropOn(name) || !layer.IsOn) return;
        if (name.Length == 0 || PropsOn.Count == 1) layer.IsOn = false;
        else
        {
            int at = _props.FindIndex(p => p.IsOn && p.Name == name);
            _props[at] = _props[at] with { IsOn = false, Left = 0 };
            layer.Content = PropText;
        }
        layer.FadeSeconds = 0;
        Log(name.Length == 0 ? "Cleared the props" : $"Cleared prop {name}");
        Commit(name.Length == 0 ? "Cleared Props" : $"Cleared prop {name}", "\uECA5");
        RaiseOutput();
    }

    /// <summary>What a click on a prop does: it comes on over the others, or it goes off.</summary>
    public void ToggleProp(string name) { if (IsPropOn(name)) ClearProp(name); else ShowProp(name); }

    string PropText => string.Join(", ", _props.Where(p => p.IsOn).Select(p => p.Name));

    string _stageMessage = "";
    public string StageMessage => _stageMessage;

    public void SetStageMessage(string text)
    {
        text = text.Trim();
        if (text == _stageMessage) return;
        _stageMessage = text;
        Log(text.Length == 0 ? "Cleared the stage message" : $"Stage message: {text}");
        Raise(nameof(StageMessage));
        Commit(text.Length == 0 ? "Cleared the stage message" : $"Stage: {text}", "\uE7F8");
        RaiseOutput();
    }

    // ---- Timers ----
    public ObservableCollection<ShowTimer> Timers { get; } = [];
    public ShowTimer? Timer(string name) => Timers.FirstOrDefault(t => t.Name == name);
    public string? TimerText(string name) => Timer(name)?.Text;

    // ---- Messages ----
    public ObservableCollection<ShowMessage> Messages { get; } = [];

    /// <summary>Shows a message on the messages layer, replacing the one there.</summary>
    public void ShowMessage(ShowMessage m)
    {
        var layer = L("msg");
        if (layer.IsLocked && _inMacro > 0) { Skip($"Messages is locked: {m.Name} not shown"); return; }
        foreach (var other in Messages) if (other != m) { other.IsShowing = false; other.HideLeft = 0; }
        layer.Content = m.Render(TimerText);
        layer.IsOn = true;
        if (!_dry) { m.IsShowing = true; m.HideLeft = m.AutoHide; }
        _lastClear?.Remove("msg");
        Log($"Showed message {m.Name}");
        Commit($"Message: {m.Name}", "\uE8BD");
        RaiseOutput();
    }

    /// <summary>
    /// Updates the text of a message already on screen, for a field edit. It is the same message, so it writes no
    /// history entry and does not restart the auto-hide.
    /// </summary>
    public void RefreshMessage(ShowMessage m)
    {
        var text = m.Render(TimerText);
        if (!m.IsShowing || L("msg").Content == text) return;
        L("msg").Content = text;
        RaiseOutput();
    }

    public void HideMessage()
    {
        if (!L("msg").IsOn) return;
        ClearCore(["msg"], skipLocked: _inMacro > 0);
    }

    // ---- Audio playlists ----
    /// <summary>Audio playlists of audio bin titles. Play-through and shuffle follow the playlist of the song that ended.</summary>
    public ObservableCollection<AudioPlaylist> Playlists { get; } = [];
    bool _playThrough = true;
    /// <summary>When a song ends, the next one in its playlist starts. Off: the audio stops after each song.</summary>
    public bool PlayThrough { get => _playThrough; set => Set(ref _playThrough, value); }
    bool _shuffle;
    /// <summary>With play-through, the next song is a random other song of the playlist, not the one below.</summary>
    public bool Shuffle { get => _shuffle; set => Set(ref _shuffle, value); }

    /// <summary>
    /// Plays a playlist song on the audio layer, with that playlist's loop choice for it.
    /// Requires: the name is in the playlist. Ensures: the same result as CueSource, with Loop from the playlist.
    /// </summary>
    public bool CueTrack(AudioPlaylist list, string name)
    {
        if (SourceCatalog.Find(name) is not { } e) { Skip($"{name}: not in the bins"); return false; }
        if (e.Missing) { Skip($"{name}: file missing, nothing played"); return false; }
        // The playlist says if the song loops. What else the song does at its end is its own choice.
        Cue(e.Layer, e.Cue with { AtEnd = list.Loops(name) ? EndAction.Loop : e.Cue.AtEnd == EndAction.Loop ? EndAction.Hold : e.Cue.AtEnd });
        _track = (list, name, list.Tracks.IndexOf(name), Transport.FirstOrDefault(t => t.LayerKey == e.Layer)?.CueOrder ?? 0);
        return true;
    }

    /// <summary>
    /// The playlist song on air and where it was, so play-through still knows what comes next after it is removed. Cue is its place in
    /// the order of all cues: the same song from the bin or from a card is another cue.
    /// </summary>
    (AudioPlaylist List, string Name, int Index, int Cue)? _track;
    /// <summary>The audio playlist that plays now, or null.</summary>
    internal AudioPlaylist? PlayingList => L("audio").IsOn ? _track?.List : null;

    /// <summary>The index play-through continues after: the song's place now, or the place before the song that took its slot.</summary>
    static int PlaceOf((AudioPlaylist List, string Name, int Index, int Cue) t)
    {
        int now = t.List.Tracks.IndexOf(t.Name);
        return now >= 0 ? now : t.Index - 1;
    }

    /// <summary>The playlist song after <paramref name="current"/>, or a random other one with Shuffle. Null at the end.</summary>
    string? NextTrack(AudioPlaylist list, int at)
    {
        if (!Shuffle) return at + 1 < list.Tracks.Count ? list.Tracks[at + 1] : null;
        if (list.Tracks.Count < 2) return null;
        int pick = Random.Shared.Next(list.Tracks.Count - 1);
        return list.Tracks[pick >= at ? pick + 1 : pick];
    }

    /// <summary>Plays a named file from the media or audio bin on its layer. A missing file plays nothing. See Cue for ready.</summary>
    public bool CueSource(string name, bool ready = false)
    {
        if (SourceCatalog.Find(name) is not { } e) { Skip($"{name}: not in the bins"); return false; }
        if (e.Missing) { Skip($"{name}: file missing, nothing played"); return false; }
        if (_inMacro > 0 || _dry)
        {
            int cues = CueCount;
            bool ok = PutCue(e.Layer, e.Cue);
            if (ready && CueCount != cues && Transport.FirstOrDefault(t => t.LayerKey == e.Layer) is { } waits) waits.IsPlaying = false;
            if (ok) Log($"{(ready ? "Put" : "Played")} {name} on {L(e.Layer).Name}");
            if (!_dry) RaiseOutput();
            return ok;
        }
        Cue(e.Layer, e.Cue, ready);
        return true;
    }

    // ---- Macros ----
    public ObservableCollection<Macro> Macros { get; } = [];
    /// <summary>The macro collections, in the order the panel lists them. A macro names the ones it is in.</summary>
    public ObservableCollection<string> MacroCollections { get; } = [];

    sealed class MacroRun
    {
        public Macro M = null!;
        public int Next;
        public double WaitLeft;
        public string? WaitLayer;
        public OutputSnapshot Before = null!;
        public string Reason = "";
        /// <summary>Open Repeat blocks: the Repeat step's index and the passes left.</summary>
        public Stack<(int Start, int Left)> Loops = new();
        public int Passes;
        public bool Waiting => WaitLeft > 0 || WaitLayer is not null;
    }
    int _callDepth;
    readonly List<MacroRun> _runs = [];

    /// <summary>Starts a macro. A macro already running starts over. The reason shows in its status and the history.</summary>
    public void RunMacro(Macro m, string reason = "")
    {
        if (_runs.FirstOrDefault(r => r.M == m) is { } old) _runs.Remove(old);
        m.Log.Clear();
        if (reason.Length > 0) m.Log.Add($"Started: {reason}");
        m.LastReason = reason;
        var run = new MacroRun { M = m, Before = Snapshot(), Reason = reason };
        _runs.Add(run);
        m.IsRunning = true;
        Advance(run);
    }


    /// <summary>
    /// Opens a service plan from the Show page's picker. Ensures: the plan becomes current and its items are the running order;
    /// what is on the screens stays there until the operator takes something new; macros with a "When a service opens" trigger
    /// run, as they do when the app starts.
    /// </summary>
    public void OpenPlan(ServicePlan plan)
    {
        if (plan.IsCurrent || plan.IsTemplate) return;
        AppLibrary.ReadCurrentPlan();
        AppLibrary.SaveNow();
        var live = Spots.Select(On).ToList();
        // Between these two lines the new service is the current one with no items, and a save would keep it so.
        AppLibrary.Read(() => { foreach (var p in Plans.All) p.IsCurrent = p == plan; FillService(plan); });
        _selected = null;
        foreach (var (spot, slide) in Spots.Zip(live))
        {
            int at = slide is null ? -1 : Slides.IndexOf(slide);
            spot.Set(at, at < 0 ? slide : null);
        }
        // The history points to places in the old running order, and an old delete or edit would come back into this one.
        Trash.Clear();
        UndoStack.Edit.Clear();
        History.Clear();
        MarkLiveItem();
        Commit($"{plan.Name} opened", "\uE8F1");
        Raise(nameof(ServiceName));
        Raise(nameof(LiveSlideIndex));
        ServiceChanged?.Invoke();
        RaiseOutput();
        FireTriggers(TriggerKind.ShowOpens, "", $"the {plan.Name} service opened");
    }

    public bool RunShortcut(string shortcut)
    {
        if (Macros.FirstOrDefault(m => m.Shortcut == shortcut) is not { } m) return false;
        RunMacro(m, shortcut);
        return true;
    }

    public void StopMacro(Macro m)
    {
        if (_runs.FirstOrDefault(r => r.M == m) is not { } r) return;
        m.Log.Add($"Stopped by hand before step {r.Next + 1}");
        Finish(r, stopped: true);
    }

    void Advance(MacroRun r)
    {
        var m = r.M;
        r.WaitLeft = 0;
        r.WaitLayer = null;
        m.WaitText = "";
        // A Run-a-macro step starts the other macro inside this one, so keep the outer log and put it back after.
        var outer = _runLog;
        _batch++; _inMacro++; _runLog = [.. m.Log]; _active.Push(m);
        try { Interpret(r, dry: false); }
        finally
        {
            var log = _runLog!;
            _batch--; _inMacro--; _runLog = outer; _active.Pop();
            m.Log.Clear();
            foreach (var line in log) m.Log.Add(line);
        }
        if (!r.Waiting && r.Next >= m.Steps.Count) Finish(r, stopped: false);
        RaiseOutput();
    }

    /// <summary>
    /// Runs steps from where the run stands until it ends or waits. If, Else, Repeat and End steer the order.
    /// In a dry run waits are listed and skipped, and Run-a-macro plays the other macro's steps inline.
    /// </summary>
    void Interpret(MacroRun r, bool dry)
    {
        var m = r.M;
        while (r.Next < m.Steps.Count && !r.Waiting)
        {
            int at = r.Next;
            var step = m.Steps[at];
            if (!dry) m.CurrentStep = at;
            r.Next++;
            switch (step)
            {
                case WaitStep w when dry:
                case WaitMediaStep when dry:
                    Log(step.Summary);
                    break;
                case WaitStep w:
                    r.WaitLeft = Math.Max(1, Math.Round(w.Seconds));
                    m.WaitText = $"waiting {r.WaitLeft:0} s";
                    Log($"Waiting {w.Seconds:0.#} s");
                    break;
                case WaitMediaStep wm when MediaPlaying(wm.Layer) is { } t:
                    r.WaitLayer = wm.Layer;
                    m.WaitText = $"waiting for {t.Title}";
                    Log($"Waiting for {t.Title} to end");
                    break;
                case WaitMediaStep wm:
                    Log($"Nothing ends on {MacroStep.LayerName(wm.Layer)}: went on");
                    break;
                case IfStep i:
                    bool yes = Script.Truthy(Eval(i.Condition, at));
                    Log($"If {i.Condition}: {(yes ? "yes" : "no")}");
                    if (!yes) r.Next = BlockEnd(m, at, stopAtElse: true) + 1;
                    break;
                case ElseStep:
                    // Reached by finishing the true branch: skip the false branch.
                    r.Next = BlockEnd(m, at, stopAtElse: false) + 1;
                    break;
                case RepeatStep rp:
                    int times = (int)Math.Floor(Script.Truthy(Eval(rp.Times, at)) ? ToNumber(Eval(rp.Times, at)) : 0);
                    if (times <= 0) { r.Next = BlockEnd(m, at, stopAtElse: false) + 1; Log("Repeat 0 times: skipped"); }
                    else r.Loops.Push((at, times));
                    break;
                case EndStep:
                    if (r.Loops.Count > 0 && BlockEnd(m, r.Loops.Peek().Start, stopAtElse: false) == at)
                    {
                        var (start, left) = r.Loops.Pop();
                        if (left > 1)
                        {
                            if (++r.Passes > 500) { Log("Stopped: more than 500 repeats"); r.Next = m.Steps.Count; break; }
                            r.Loops.Push((start, left - 1));
                            r.Next = start + 1;
                        }
                    }
                    break;
                case SetVariableStep sv:
                    var value = Eval(sv.Value, at);
                    SetVariable(sv.Name, value); // A dry run restores the variables afterwards.
                    Log($"{sv.Name} = {Script.Text(value)}");
                    break;
                case ScriptStep sc:
                    foreach (var line in Script.Run(sc.Code, this)) Log(line);
                    break;
                case RunMacroStep rm:
                    RunNested(m, rm.Macro, dry);
                    break;
                default:
                    Execute(step);
                    break;
            }
        }
    }

    object Eval(string expr, int stepIndex)
    {
        try { return Script.Evaluate(expr, this); }
        catch (ScriptError e) { Log($"Step {stepIndex + 1}: {e.Message}"); return false; }
    }

    static double ToNumber(object v) => v is double d ? d : double.TryParse(Script.Text(v), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;

    /// <summary>The index of the End (or, if asked, the Else) that closes the block opened at index open.</summary>
    static int BlockEnd(Macro m, int open, bool stopAtElse)
    {
        int depth = 0;
        for (int j = open + 1; j < m.Steps.Count; j++)
        {
            switch (m.Steps[j])
            {
                case IfStep or RepeatStep: depth++; break;
                case ElseStep when depth == 0 && stopAtElse: return j;
                case EndStep when depth == 0: return j;
                case EndStep: depth--; break;
            }
        }
        return m.Steps.Count - 1;
    }

    // The macros whose steps are running now, innermost on top; a macro may not start one of them again.
    readonly Stack<Macro> _active = new();

    void RunNested(Macro? caller, string name, bool dry)
    {
        if (Macros.FirstOrDefault(x => x.Name == name) is not { } other) { Skip($"No macro named {name}"); return; }
        if (other == caller || _active.Contains(other) || _callDepth >= 4) { Skip($"Skipped {name}: a macro cannot run itself or nest more than 4 deep"); return; }
        _callDepth++;
        try
        {
            if (dry) { Log($"Runs {name}:"); _active.Push(other); try { Interpret(new MacroRun { M = other }, dry: true); } finally { _active.Pop(); } }
            else { Log($"Started macro {name}"); RunMacro(other, $"run by {caller?.Name ?? "a macro"}"); }
        }
        finally { _callDepth--; }
    }

    // ---- Variables and the script host ----
    public ObservableCollection<MacroVariable> Variables { get; } = [];

    public object? Variable(string name) => Variables.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))?.Value;

    public void SetVariable(string name, object value)
    {
        if (Variables.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)) is { } v) v.Value = value;
        else Variables.Add(new MacroVariable { Name = name, Value = value });
        // A message that shows {var:name} must follow the variable, as a {timer:name} message follows its timer.
        foreach (var m in Messages) RefreshMessage(m);
    }

    public object Call(string name, IReadOnlyList<object> a, bool commandsAllowed)
    {
        string S(int i) => i < a.Count ? Script.Text(a[i]) : throw new ScriptError($"{name}() needs {i + 1} value{(i == 0 ? "" : "s")}");
        Layer Lay(int i) => Layers.FirstOrDefault(l => l.Key == S(i) || string.Equals(l.Name, S(i), StringComparison.OrdinalIgnoreCase)) ?? throw new ScriptError($"No layer named {S(i)}");
        ShowTimer Tim(int i) => Timer(S(i)) ?? throw new ScriptError($"No timer named {S(i)}");
        var info = ScriptFunctions.All.FirstOrDefault(f => f.Name == name);
        if (info.Name is null) throw new ScriptError($"Unknown function {name}()");
        if (info.Command && !commandsAllowed) throw new ScriptError($"{name}() changes the show; use it in a Script step, not a condition");
        var now = DateTime.Now;
        switch (name)
        {
            case "on": return Lay(0).IsOn;
            case "playing": { var l = Lay(0); return l.IsOn ? l.Content : ""; }
            case "remaining": { var l = Lay(0); return Transport.FirstOrDefault(t => t.LayerKey == l.Key) is { } t && l.IsOn ? Math.Max(0, t.Duration - t.Position) : 0.0; }
            case "locked": return Lay(0).IsLocked;
            case "timer": return Math.Round(Tim(0).Value(now));
            case "running": return Tim(0).IsRunning;
            case "item": return TakenItem?.Title ?? "";
            case "group": return TakenSlide?.Group ?? "";
            case "slide": return (double)(TakenSlide is null ? 0 : NumberOf(TakenIndex));
            case "hour": return (double)now.Hour;
            case "minute": return (double)now.Minute;
            case "time": return now.ToString("h:mm");
            case "contains": return S(0).Contains(S(1), StringComparison.OrdinalIgnoreCase);
            case "random": return (double)Random.Shared.Next(1, Math.Max(1, (int)ToNumber(a.Count > 0 ? a[0] : 6.0)) + 1);
            case "play": CueSource(S(0)); return true;
            case "ready": CueSource(S(0), ready: true); return true;
            case "clear": Execute(new ClearStep { Layers = a.Count == 0 ? Layers.Select(l => l.Key).ToArray() : a.Select((_, i) => Lay(i).Key).ToArray() }); return true;
            case "cleargroup": Execute(new ClearGroupStep { Group = S(0) }); return true;
            case "show": Execute(new MessageStep { Message = S(0), Show = true }); return true;
            case "hide": Execute(new MessageStep { Show = false }); return true;
            case "stage": SetStageMessage(a.Count == 0 ? "" : S(0)); return true;
            // prop("Logo") shows it in place of the others; prop("Logo", true) adds it, and false takes it off.
            case "prop": Execute(new PropStep { Prop = a.Count == 0 ? "" : S(0), Mode = a.Count < 2 ? PropMode.Only : Script.Truthy(a[1]) ? PropMode.Show : PropMode.Clear }); return true;
            // look("Teaching") switches a whole look; look("Lobby", "Full") sets one screen's layers.
            case "look": Execute(a.Count == 1 ? new LookStep { Look = S(0) } : new LookStep { Screen = S(0), Look = S(1) }); return true;
            case "lock": Execute(new LockStep { Layer = Lay(0).Key, Lock = true }); return true;
            case "unlock": Execute(new LockStep { Layer = Lay(0).Key, Lock = false }); return true;
            case "goto" when a.Count > 1:
            {
                if (Items.FirstOrDefault(i => i.Title == S(0)) is not { } to) { Skip($"No item named {S(0)} in this service"); return true; }
                int first = FirstOf(to), n = (int)ToNumber(a[1]);
                if (n < 1 || n > Slides.Count(s => s.Item == to)) { Skip($"{to.Title} has no slide {n}"); return true; }
                TakeSlide(first + n - 1);
                Log($"Went to slide {n} of {to.Title}");
                return true;
            }
            case "goto": Execute(new GoToStep { Item = S(0) }); return true;
            case "next": Step(1); return true;
            case "back": Step(-1); return true;
            case "screen":
            {
                if (FindScreen(S(0)) is not { } sc) { Skip($"No screen named {S(0)}"); return true; }
                sc.IsEnabled = a.Count < 2 || Script.Truthy(a[1]);
                Log($"{sc.Name} {(sc.IsEnabled ? "on" : "off")}");
                return true;
            }
            case "signal": return AudioInputs.Find(S(0)) is { } heard ? Math.Round(InputLevel?.Invoke(heard) ?? 0) : throw new ScriptError($"No audio input named {S(0)}");
            case "input" or "mute":
            {
                if (AudioInputs.Find(S(0)) is not { } input) { Skip($"No audio input named {S(0)}"); return true; }
                bool yes = a.Count < 2 || Script.Truthy(a[1]);
                if (name == "input") TurnInput(input, yes); else MuteInput(input, yes);
                return true;
            }
            case "capturing": return Captures.Find(S(0)) is { } asked ? IsCapturing(asked) : throw new ScriptError($"No recording or stream named {S(0)}");
            case "capture": Execute(new CaptureStep { Capture = S(0), On = a.Count < 2 || Script.Truthy(a[1]) }); return true;
            case "start": Execute(new TimerStep { Timer = Tim(0).Name, Op = a.Count > 1 ? TimerOp.Restart : TimerOp.Start, Length = a.Count > 1 ? Math.Max(1, ToNumber(a[1])) : 0 }); return true;
            case "stop": Execute(new TimerStep { Timer = Tim(0).Name, Op = TimerOp.Stop }); return true;
            case "reset": Execute(new TimerStep { Timer = Tim(0).Name, Op = TimerOp.Reset }); return true;
            case "run": RunNested(_active.Count > 0 ? _active.Peek() : null, S(0), _dry); return true;
            case "layer": { var l = Lay(0); if (l.IsCustom) SetLayer(l.Key, S(1)); else Skip($"{l.Name} is built in: use play(), show() or prop()"); return true; }
            case "opacity": SetOpacity(Lay(0).Key, ToNumber(a.Count > 1 ? a[1] : 1.0), a.Count > 2 ? ToNumber(a[2]) : 0); return true;
            case "log": Log(string.Join(" ", a.Select(Script.Text))); return true;
        }
        throw new ScriptError($"Unknown function {name}()");
    }

    /// <summary>The slide that Next (1) or Previous (-1) takes, without the disabled ones; null at either end. With no slide taken, Next is the first one.</summary>
    public int? SlideBeside(int by)
    {
        int at = TakenIndex >= 0 ? TakenIndex + by : by > 0 ? 0 : -1;
        while (at >= 0 && at < Slides.Count && !Slides[at].IsEnabled) at += by;
        return at >= 0 && at < Slides.Count ? at : null;
    }

    /// <summary>Takes the next or the previous slide, as the arrow keys do.</summary>
    void Step(int by)
    {
        if (SlideBeside(by) is not { } at) { Skip(by > 0 ? "There is no next slide" : "There is no slide before this one"); return; }
        TakeSlide(at, step: true);
        Log($"Went to slide {NumberOf(at)} of {Slides[at].Item.Title}");
    }

    /// <summary>The transport that will end on a layer, or null when the layer is off, still, or looping.</summary>
    TransportSource? MediaPlaying(string key) =>
        L(key).IsOn && Transport.FirstOrDefault(t => t.LayerKey == key) is { IsPlaying: true, IsLooping: false } t ? t : null;

    void Finish(MacroRun r, bool stopped)
    {
        _runs.Remove(r);
        var m = r.M;
        m.IsRunning = false;
        m.CurrentStep = -1;
        m.WaitText = "";
        m.LastRun = DateTime.Now;
        Commit($"Macro {m.Name}{(stopped ? " (stopped)" : "")}{(r.Reason.Length > 0 ? $" · {r.Reason}" : "")}", m.Glyph, r.Before);
        RaiseOutput();
    }

    /// <summary>
    /// Fires a slide's actions as it goes live, inside the slide's own history entry, so one undo takes back the slide
    /// and what its actions did.
    /// Requires: s is the slide that TakeSlide just took live.
    /// Ensures: each action runs once, in order, through the same code as a macro step; locked layers stay as they are;
    /// a step that cannot run (no such timer, prop, message, look or macro) is skipped with a note, and the actions
    /// after it still run.
    /// Returns the macros that the slide's Run-macro actions start. TakeSlide starts them after it commits the slide,
    /// because a macro run inside this batch could not write its own history entry. A macro whose steps are running
    /// now is left out with a note: a macro that goes to a slide that runs the same macro would never end.
    /// </summary>
    List<Macro> RunSlideActions(Slide s)
    {
        var start = new List<Macro>();
        if (s.Actions.Count == 0) return start;
        _batch++;
        try
        {
            foreach (var step in s.Actions.Steps.ToList())
            {
                if (step is not RunMacroStep rm) { Execute(step); continue; }
                if (Macros.FirstOrDefault(x => x.Name == rm.Macro) is not { } m) Skip($"No macro named {rm.Macro}");
                else if (_active.Contains(m) || start.Contains(m)) Skip($"Skipped macro {m.Name}: it is running this slide");
                else if (_dry) Log($"Runs macro {m.Name}");
                else start.Add(m);
            }
        }
        finally { _batch--; }
        return start;
    }

    void Execute(MacroStep step)
    {
        switch (step)
        {
            case CueStep c:
                if (c.Source.Length > 0) CueSource(c.Source);
                else Skip("Play step has no file: skipped");
                break;
            case ClearStep c:
                foreach (var k in c.Layers.Where(k => L(k).IsOn && L(k).IsLocked)) Log($"{L(k).Name} is locked: not cleared");
                var clearing = c.Layers.Where(k => L(k).IsOn && !L(k).IsLocked).ToArray();
                if (clearing.Length > 0) { ClearCore(clearing, skipLocked: true); Log("Cleared " + string.Join(", ", clearing.Select(k => L(k).Name))); }
                if (clearing.Contains("msg")) foreach (var msg in Messages) msg.IsShowing = false;
                break;
            case MessageStep ms when ms.Show:
                if (Messages.FirstOrDefault(x => x.Name == ms.Message) is { } found) ShowMessage(found);
                else Skip($"No message named {ms.Message}");
                break;
            case MessageStep:
                HideMessage();
                Log("Hid the message");
                break;
            case TimerStep t:
                if (Timer(t.Timer) is not { } timer) { Skip($"No timer named {t.Timer}"); break; }
                if (_dry) { Log(t.Summary); break; }
                if (t.Length > 0) { (timer.Kind, timer.Duration) = (TimerKind.Countdown, t.Length); timer.Edited(); }
                else if (t.Until is { } until) { (timer.Kind, timer.Target) = (TimerKind.CountdownTo, until); timer.Edited(); }
                switch (t.Op)
                {
                    case TimerOp.Start: timer.Start(); break;
                    case TimerOp.Stop: timer.Stop(); break;
                    case TimerOp.Reset: timer.Reset(); break;
                    default: timer.Reset(); timer.Start(); break;
                }
                Log(t.Summary);
                break;
            case ClearGroupStep c:
                if (ClearGroups.FirstOrDefault(g => g.Name == c.Group) is not { } group) { Skip(c.Group.Length == 0 ? "Clear group step has no group: skipped" : $"No clear group named {c.Group}"); break; }
                Execute(new ClearStep { Layers = [.. Layers.Select(l => l.Key).Where(group.Keys.Contains)] });
                break;
            case AudioInputStep i:
                if (AudioInputs.Find(i.Input) is { } input) TurnInput(input, i.On); else Skip($"No audio input named {i.Input}");
                break;
            case CaptureStep c:
                if (Captures.Find(c.Capture) is not { } capture) Skip(c.Capture.Length == 0 ? "Record or stream step has no choice: skipped" : $"No recording or stream named {c.Capture}");
                else if (c.On) StartCapture(capture); else StopCapture(capture);
                break;
            case PropStep p:
                if (p.Prop.Length == 0 || p.Mode == PropMode.Clear) ClearProp(p.Prop); else ShowProp(p.Prop, alone: p.Mode == PropMode.Only);
                break;
            case StageMessageStep s:
                SetStageMessage(s.Text);
                break;
            case LookStep { Screen: "" } l:
                if (!ApplyLook(l.Look)) Skip($"No look named {l.Look}");
                break;
            case LookStep l:
                if (FindScreen(l.Screen) is { } sc) { sc.Look = l.Look; Log($"Look {l.Look} on {sc.Name}"); }
                else Skip($"No screen named {l.Screen}");
                break;
            case LockStep l:
                L(l.Layer).IsLocked = l.Lock && L(l.Layer).CanLock;
                Log($"{(l.Lock ? "Locked" : "Unlocked")} {L(l.Layer).Name}");
                break;
            case GoToStep g:
                if (Items.FirstOrDefault(i => i.Title == g.Item) is { Slides.Count: > 0 } item) { TakeItem(item); Log($"Went to {item.Title}"); }
                else Skip($"No item named {g.Item} in this service");
                break;
            case LayerStep ls:
                if (Layers.FirstOrDefault(x => x.Key == ls.Layer || x.Name == ls.Layer) is { } target)
                {
                    if (ls.Content.Length > 0 && target.IsCustom) SetLayer(target.Key, ls.Content);
                    if (ls.SetOpacity) SetOpacity(target.Key, ls.Opacity / 100.0, ls.Fade);
                }
                else Skip($"No layer named {ls.Layer}");
                break;
            case OutputStep o:
                SetGroup(o.Group, o.On);
                Log($"{o.Group} output {(o.On ? "on" : "off")}");
                break;
        }
    }

    /// <summary>
    /// Plays a macro on a copy of the output and returns what the screens would show, what changes, and every note,
    /// without touching the live output. Waits are listed, not waited. ProPresenter has no way to see a macro before it fires.
    /// </summary>
    public (OutputSnapshot After, List<string> Changes, List<string> Notes) DryRun(Macro m)
    {
        var before = Snapshot();
        var locks = Layers.ToDictionary(l => l.Key, l => (l.IsLocked, l.Held));
        var messages = Messages.Select(x => (x, x.IsShowing, x.HideLeft)).ToList();
        var lastClear = _lastClear?.ToList();
        var variables = Variables.Select(v => (v.Name, v.Value)).ToList();
        _drySkips.Clear();
        var notes = new List<string>();
        OutputSnapshot after;
        _quiet = true; _dry = true; _batch++; _inMacro++; _dryNotes = notes;
        try
        {
            if (m.Reindent() is { } problem) notes.Add(problem);
            _active.Push(m);
            try { Interpret(new MacroRun { M = m }, dry: true); } finally { _active.Pop(); }
            after = Snapshot();
        }
        finally
        {
            RestoreCore(before);
            foreach (var l in Layers) (l.IsLocked, l.Held) = locks[l.Key];
            foreach (var (msg, showing, left) in messages) { msg.IsShowing = showing; msg.HideLeft = left; }
            _lastClear = lastClear;
            // Put the values back on the same objects, so lists bound to them stay put; drop variables the run made.
            foreach (var v in Variables.ToList())
            {
                var old = variables.FirstOrDefault(x => x.Name == v.Name);
                if (old.Name is null) Variables.Remove(v); else v.Value = old.Value;
            }
            _batch--; _inMacro--; _dry = false; _dryNotes = null;
            MarkLiveItem();
            _quiet = false;
            // The dry run may have changed these through their setters; tell the switches the real values again.
            Raise(nameof(AudienceOn)); Raise(nameof(StageOn)); Raise(nameof(StageMessage));
        }
        return (after, after.ChangesFrom(before, Layers), notes);
    }

    // ---- Triggers ----
    bool _attended = true;
    /// <summary>
    /// False while the app runs with no window, for an agent. Macros then do not start by themselves, because no operator sees
    /// what they do. The macros for "when a service opens" run when the window comes.
    /// </summary>
    public bool IsAttended
    {
        get => _attended;
        set
        {
            if (_attended == value) return;
            _attended = value;
            if (value) FireTriggers(TriggerKind.ShowOpens, "", $"the {ServiceName} service opened");
        }
    }

    string _lastClock = "";

    /// <summary>
    /// Starts every macro with a matching trigger. Changes a macro's own steps make never start other macros,
    /// so two macros cannot set each other off in a loop.
    /// </summary>
    void FireTriggers(TriggerKind kind, string value, string why)
    {
        if (_batch > 0 || _dry || !_attended) return;
        foreach (var m in Macros.ToList())
            if (m.Triggers.Any(t => t.IsEnabled && t.Kind == kind && Matches(kind, t.Value, value) && t.IsOnDay(DateTime.Now.DayOfWeek)))
                RunMacro(m, why);
    }

    static bool Matches(TriggerKind kind, string want, string got)
    {
        if (kind != TriggerKind.ClockTime) return string.Equals(want.Trim(), got, StringComparison.OrdinalIgnoreCase);
        return DateTime.TryParse(want, out var a) && DateTime.TryParse(got, out var b) && a.TimeOfDay == b.TimeOfDay;
    }

    // ---- Tick ----
    /// <summary>
    /// Where the video of a transport is now, or null when no video plays for it. The player sets it while the outputs run. Without
    /// it, the tick counts the seconds, so a macro that waits for the end goes on also when the file is missing.
    /// </summary>
    public Func<TransportSource, double?>? PlayedTo { get; set; }
    void EngineTick(DateTime now)
    {
        var ended = new List<(string Layer, int Cue)>();
        foreach (var t in Transport.Where(t => t.IsPlaying && L(t.LayerKey).IsOn))
        {
            var next = PlayedTo?.Invoke(t) ?? t.Position + 1;
            if (next >= t.Duration) { if (t.IsLooping) next = 0; else { next = t.Duration; t.IsPlaying = false; ended.Add((t.LayerKey, t.CueOrder)); } }
            t.GoOn(next);
        }

        var timersEnded = Timers.Where(t => t.Tick(now)).Select(t => t.Name).ToList();

        bool changed = false;
        // A clear stops the countdowns, and an undo brings a prop back with the seconds that it had.
        if (L("props").IsOn)
            foreach (var p in _props.Where(p => p is { IsOn: true, Left: > 0 }).ToList())
            {
                if (p.Left <= 1) ClearProp(p.Name); else _props[_props.IndexOf(p)] = p with { Left = p.Left - 1 };
                changed = true;
            }
        foreach (var m in Messages.Where(m => m.IsShowing).ToList())
        {
            if (m.TimerName is not null)
            {
                var text = m.Render(TimerText);
                if (L("msg").Content != text) { L("msg").Content = text; changed = true; }
            }
            if (m.HideLeft > 0 && --m.HideLeft <= 0) HideMessage();
        }
        changed |= L("props").IsOn && _props.Exists(p => p.IsOn && PropCatalog.Find(p.Name) is { } prop && ShaderCatalog.ShowsTimer(prop.Objects));
        changed |= L("slide").IsOn && LiveSlide is { } words && ShaderCatalog.ShowsTimer(words.Objects) || L("ann").IsOn && Announcement is { } news && ShaderCatalog.ShowsTimer(news.Objects);
        // The words of a shader can have a timer.
        changed |= Layers.Any(l => l.IsOn && ShaderCatalog.Find(l.Kind switch { LayerKind.Slide => LiveSlide?.Shader ?? "", LayerKind.Announcements => Announcement?.Shader ?? "", LayerKind.Shader => l.Content, _ => CueOn(l.Key) is { Kind: MediaKind.Shader } c ? c.Source : "" }) is { } s && ShaderCatalog.ShowsTimer(s.Layers));

        foreach (var r in _runs.ToList())
        {
            if (r.WaitLeft > 0)
            {
                r.WaitLeft--;
                r.M.WaitText = $"waiting {r.WaitLeft:0} s";
                if (r.WaitLeft <= 0) Advance(r);
            }
            else if (r.WaitLayer is { } key && MediaPlaying(key) is null) Advance(r);
        }

        foreach (var (key, cue) in ended) OnMediaEnded(key, cue);
        AdvanceTick();
        foreach (var name in timersEnded) FireTriggers(TriggerKind.TimerEnds, name, $"timer {name} ended");

        var clock = now.ToString("h:mm tt");
        if (clock != _lastClock)
        {
            bool first = _lastClock.Length == 0;
            _lastClock = clock;
            if (!first) FireTriggers(TriggerKind.ClockTime, clock, $"clock reached {now:h:mm}");
        }
        if (changed) RaiseOutput();
    }

    // ---- Sample macros ----
    static Color Rgb(uint v) => Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);

    internal static IEnumerable<Macro> DefaultMacros()
    {
        Macro M(string name, string glyph, uint color, string key, MacroStep[] steps, params MacroTrigger[] triggers)
        {
            var m = new Macro { Name = name, Glyph = glyph, Color = Rgb(color), Shortcut = key };
            foreach (var s in steps) m.Steps.Add(s);
            foreach (var t in triggers) m.Triggers.Add(t);
            return m;
        }
        yield return M("Walk-in", "\uE916", 0x2563eb, "Ctrl+Alt+1",
        [
            new ClearStep { Layers = ["slide"] },
            new CueStep { Source = "Countdown 5 min" },
            new CueStep { Source = "Walk-in pad (C major)" },
            new TimerStep { Timer = "Walk-in", Op = TimerOp.Restart },
            new MessageStep { Message = "Welcome guests" },
        ], new MacroTrigger { Kind = TriggerKind.ClockTime, Value = "8:50 AM" });
        yield return M("Worship", "\uEC4F", 0xd97706, "Ctrl+Alt+2",
        [
            new CueStep { Source = "Clouds loop" },
            new ClearStep { Layers = ["audio", "msg"] },
            new LookStep { Look = "Default" },
            new StageMessageStep { Text = "Repeat chorus ×2, then bridge" },
        ], new MacroTrigger { Kind = TriggerKind.TimerEnds, Value = "Walk-in" });
        yield return M("Sermon", "\uE736", 0x059669, "Ctrl+Alt+3",
        [
            new ClearStep { Layers = ["media"] },
            new PropStep { Prop = "Sermon title bar" },
            new LookStep { Look = "Teaching" },
            new TimerStep { Timer = "Sermon", Op = TimerOp.Restart },
            new StageMessageStep { Text = "" },
            new LockStep { Layer = "props", Lock = true },
        ], new MacroTrigger { Kind = TriggerKind.ItemLive, Value = "Sermon: Grace Upon Grace" });
        yield return M("Baptism", "\uE714", 0x9333ea, "Ctrl+Alt+4",
        [
            new ClearStep { Layers = ["slide", "audio"] },
            new CueStep { Source = "Welcome bumper" },
            new WaitMediaStep { Layer = "media" },
            new CueStep { Source = "Clouds loop" },
        ]);
        yield return M("Response", "\uE706", 0xdc2626, "Ctrl+Alt+5",
        [
            new CueStep { Source = "Walk-in pad (C major)" },
            new PropStep { Prop = "Giving QR" },
            new StageMessageStep { Text = "Keep the pad going until the pastor closes" },
        ], new MacroTrigger { Kind = TriggerKind.GroupLive, Value = "Ending" });
        yield return M("Dismiss", "\uE894", 0x64748b, "Ctrl+Alt+6",
        [
            new LockStep { Layer = "props", Lock = false },
            new ClearStep { Layers = ["msg", "props", "ann", "slide", "media", "audio"] },
            new WaitStep { Seconds = 2 },
            new CueStep { Source = "Walk-in pad (C major)" },
            new MessageStep { Message = "Welcome guests" },
        ]);
        // Logic macros: ProPresenter cannot branch, loop, keep state or fade a layer.
        yield return M("Fade to black", "\uE708", 0x111827, "Ctrl+Alt+7",
        [
            new IfStep { Condition = "on(\"Wash\")" },
            new LayerStep { Layer = "Wash", SetOpacity = true, Opacity = 0, Fade = 2 },
            new WaitStep { Seconds = 2 },
            new ScriptStep { Code = "clear(\"Wash\")" },
            new ElseStep(),
            new ScriptStep { Code = "// Start clear, then fade up over 3 seconds\nopacity(\"Wash\", 0)\nlayer(\"Wash\", \"#000000\")\nopacity(\"Wash\", 1, 3)" },
            new EndStep(),
        ]);
        yield return M("Smart start", "\uE8AB", 0x0d9488, "Ctrl+Alt+8",
        [
            new SetVariableStep { Name = "services", Value = "services + 1" },
            new IfStep { Condition = "contains(playing(\"media\"), \"Countdown\")" },
            new WaitMediaStep { Layer = "media" },
            new EndStep(),
            new IfStep { Condition = "services == 1" },
            new CueStep { Source = "Welcome bumper" },
            new WaitMediaStep { Layer = "media" },
            new ElseStep(),
            new ScriptStep { Code = "show(\"Welcome guests\")\nlog(\"Service \" + services + \": no welcome video this time\")" },
            new EndStep(),
            new GoToStep { Item = "Amazing Grace" },
        ]);
        // A loop: shows the welcome three times with a gap, counting each pass in a variable.
        yield return M("Welcome loop", "\uE8EE", 0x9333ea, "",
        [
            new SetVariableStep { Name = "passes", Value = "0" },
            new RepeatStep { Times = "3" },
            new MessageStep { Message = "Welcome guests" },
            new SetVariableStep { Name = "passes", Value = "passes + 1" },
            new WaitStep { Seconds = 2 },
            new MessageStep { Show = false },
            new WaitStep { Seconds = 1 },
            new EndStep(),
            new ScriptStep { Code = "log(\"Showed the welcome \" + passes + \" times\")" },
        ]);
        yield return M("Pre-service", "\uE7C1", 0x7c3aed, "Ctrl+Alt+9",
        [
            new RunMacroStep { Macro = "Walk-in" },
            new ScriptStep { Code = "stage(\"Walk-in running · service at \" + time())\nlog(\"Lobby ready at \" + time())" },
        ]);
    }
}
