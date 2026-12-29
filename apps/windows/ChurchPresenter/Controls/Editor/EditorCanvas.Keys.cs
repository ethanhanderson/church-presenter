using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;

namespace ChurchPresenter.Controls.Editor;

// The keys while the focus is on the canvas, and the menu of a right-click. "Shortcuts" lists the keys, so a macro cannot take one.
public sealed partial class EditorCanvas
{
    /// <summary>The places before the arrow key that is down now. A held arrow is one undo step.</summary>
    List<(CanvasObject Object, TurnedBox Was)>? _nudge;

    void StartKeys()
    {
        KeyDown += OnKeyDown;
        KeyUp += (_, e) => { EndNudge(); if (e.Key == VirtualKey.Space) { _space = false; Point(null, null); } };
        LostFocus += (_, _) => { EndNudge(); _space = false; };
        View.ContextRequested += OnContext;
    }

    void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // The code box is in this control too, and its keys are for text.
        if (!ReferenceEquals(e.OriginalSource, this)) return;
        e.Handled = _drag is null ? Do(e.Key, e.KeyStatus.WasKeyDown) : e.Key == VirtualKey.Escape;
        if (_drag is not null && e.Key == VirtualKey.Escape) Cancel();
    }

    /// <summary>Does what a key is for. Returns false when it is for nothing here.</summary>
    bool Do(VirtualKey key, bool isHeld)
    {
        if (Alt) return false;
        if (Ctrl)
        {
            Action? act = key switch
            {
                VirtualKey.A => Selection.SelectAll,
                VirtualKey.C => Copy,
                VirtualKey.X => Cut,
                VirtualKey.V => Paste,
                VirtualKey.D when !Shift => Selection.Duplicate,
                VirtualKey.G => Shift ? Selection.Ungroup : Selection.Group,
                // The keys of ] and [.
                (VirtualKey)0xDD => () => Selection.Order(true, Shift),
                (VirtualKey)0xDB => () => Selection.Order(false, Shift),
                (VirtualKey)0xBB or VirtualKey.Add => ZoomIn,
                (VirtualKey)0xBD or VirtualKey.Subtract => ZoomOut,
                _ => null,
            };
            if (act is null) return false;
            if (!isHeld || act == ZoomIn || act == ZoomOut) act();
            return true;
        }
        if (Shift && key is VirtualKey.Number0 or VirtualKey.Number1 or VirtualKey.Number2)
        {
            if (!Shift) return false;
            if (key == VirtualKey.Number0) ZoomTo(1); else if (key == VirtualKey.Number1) Fit(); else FitSelection();
            return true;
        }
        if (Shift && key == VirtualKey.R) { if (!isHeld) CanvasGuides.IsOn = !CanvasGuides.IsOn; return true; }
        double step = Shift ? 10 : 1;
        switch (key)
        {
            case VirtualKey.Space: _space = true; if (!isHeld) SetCursor(Microsoft.UI.Input.InputSystemCursorShape.Hand); return true;
            case VirtualKey.Escape when Selection.All.Count > 0: Selection.Leave(); return true;
            case VirtualKey.Delete: if (!isHeld) Selection.Delete(); return true;
            case VirtualKey.Enter when Selection.All is [{ Kind: CanvasKind.Text, IsLocked: false }]: Type(); return true;
            case VirtualKey.Enter when Selection.Enter(): return true;
            case VirtualKey.Left: return Nudge(-step, 0);
            case VirtualKey.Right: return Nudge(step, 0);
            case VirtualKey.Up: return Nudge(0, -step);
            case VirtualKey.Down: return Nudge(0, step);
            default: return false;
        }
    }

    bool Nudge(double dx, double dy)
    {
        var free = Selection.Free.Where(o => o.IsOnCanvas).ToList();
        if (free.Count == 0) return false;
        _nudge ??= Selection.Places();
        var box = TurnedBox.Around(free.Select(TurnedBox.Of));
        var to = OnFrame(box.Moved(dx, dy));
        foreach (var o in Selection.FreeWithGroups) (o.X, o.Y) = (o.X + Math.Round(to.X - box.X), o.Y + Math.Round(to.Y - box.Y));
        return true;
    }

    void EndNudge()
    {
        if (_nudge is not { } places) return;
        _nudge = null;
        Selection.Record("Move", places);
    }

    // ---- The clipboard ----

    const string Format = "ChurchPresenter objects";

    void Copy()
    {
        if (Selection.Copy() is not { Length: > 0 } text) return;
        var data = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        data.SetData(Format, text);
        try { Clipboard.SetContent(data); } catch (System.Runtime.InteropServices.COMException) { /* Another app has the clipboard open. */ }
    }

    void Cut() { Copy(); Selection.Cut(); }

    static bool CanPaste { get { try { return Clipboard.GetContent().Contains(Format); } catch (System.Runtime.InteropServices.COMException) { return false; } } }

    async void Paste()
    {
        if (!CanPaste) return;
        try { if (await Clipboard.GetContent().GetDataAsync(Format) is string text) Selection.Paste(text); }
        catch (System.Runtime.InteropServices.COMException) { /* Another app changed the clipboard. */ }
    }

    // ---- The menu ----

    void OnContext(UIElement sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        EndDrag();
        if (_typing is not null && e.TryGetPosition(View, out var inWords) && IsTypingAt(inWords)) { WordsMenu(inWords); return; }
        EndTyping();
        Point at;
        if (e.TryGetPosition(View, out var p))
        {
            at = p;
            if (HitTest(ToFrame(p)) is { } hit) { if (!Selection.Holds(hit)) Selection.Set(Reach(hit)); }
            else if (HandleAt(p) is null) Selection.Clear();
        }
        else at = Handles is { } box ? ToView((box.Outer.CenterX, box.Outer.CenterY)) : new(View.ActualWidth / 2, View.ActualHeight / 2);
        Menu().ShowAt(View, new FlyoutShowOptions { Position = at, ShowMode = FlyoutShowMode.Standard });
    }

    /// <summary>The menu of the words while the user types: what Windows has for each text box.</summary>
    void WordsMenu(Point at)
    {
        if (Typist.ContextFlyout is not { } menu) return;
        // The menu has the focus while it is open, and the typing goes on after it.
        _inMenu = true;
        void Closed(object? s, object e) { menu.Closed -= Closed; _inMenu = false; if (_typing is not null) Typist.Focus(FocusState.Programmatic); }
        menu.Closed += Closed;
        menu.ShowAt(Typist, new() { Position = View.TransformToVisual(Typist).TransformPoint(at), ShowMode = FlyoutShowMode.Standard });
    }

    static AppBarButton Item(string text, string glyph, string key, bool enabled, Action act)
    {
        var item = new AppBarButton { Label = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
        // The canvas has the keys. The menu only shows them.
        if (key.Length > 0) item.KeyboardAcceleratorTextOverride = key;
        ToolTipService.SetToolTip(item, key.Length > 0 ? $"{text} ({key})" : text);
        item.Click += (_, _) => act();
        return item;
    }

    CommandBarFlyout Menu()
    {
        var menu = new CommandBarFlyout { AlwaysExpanded = true };
        var (free, units) = (Selection.FreeWithGroups, Selection.Units);
        bool has = free.Count > 0;
        // A click on a command of the bar does not close the menu by itself.
        AppBarButton Main(string text, string glyph, string key, bool enabled, Action act) => Item(text, glyph, key, enabled, () => { menu.Hide(); act(); });
        menu.PrimaryCommands.Add(Main("Cut", "\uE8C6", "Ctrl+X", free.Exists(o => !o.IsSlideText), Cut));
        menu.PrimaryCommands.Add(Main("Copy", "\uE8C8", "Ctrl+C", Selection.All.Count > 0, Copy));
        menu.PrimaryCommands.Add(Main("Paste", "\uE77F", "Ctrl+V", CanPaste, Paste));
        menu.PrimaryCommands.Add(Main("Duplicate", "\uF413", "Ctrl+D", has, Selection.Duplicate));
        menu.PrimaryCommands.Add(Main("Delete", "\uE74D", "Delete", Selection.CanDelete, Selection.Delete));
        var more = menu.SecondaryCommands;
        if (Selection.All.Count == 0)
        {
            more.Add(Item("Select all", "\uE8B3", "Ctrl+A", Objects?.Any(o => o is { IsLocked: false, IsOnCanvas: true }) == true, Selection.SelectAll));
            more.Add(Item("Fit the screen", "\uE9A6", "Shift+1", true, Fit));
            return menu;
        }
        if (Selection.All is [{ Kind: CanvasKind.Text, IsLocked: false } words] && _canType(words)) more.Add(Item("Edit words", "\uE70F", "Enter", true, () => Type()));
        int count = Objects?.Count ?? 0;
        more.Add(Item("Group", "\uECA5", "Ctrl+G", Selection.CanGroup, Selection.Group));
        if (Selection.CanUngroup) more.Add(Item("Ungroup", "\uE8A9", "Ctrl+Shift+G", true, Selection.Ungroup));
        more.Add(new AppBarSeparator());
        more.Add(Item("Bring to front", "\uE74A", "Ctrl+Shift+]", has && count > 1, () => Selection.Order(true, true)));
        more.Add(Item("Bring forward", "\uE70E", "Ctrl+]", has && count > 1, () => Selection.Order(true, false)));
        more.Add(Item("Send backward", "\uE70D", "Ctrl+[", has && count > 1, () => Selection.Order(false, false)));
        more.Add(Item("Send to back", "\uE74B", "Ctrl+Shift+[", has && count > 1, () => Selection.Order(false, true)));
        more.Add(new AppBarSeparator());
        more.Add(Item("Hide", "\uED1A", "", has, () => Flag("Hide", units, free, o => o.IsHidden, (o, v) => o.IsHidden = v)));
        bool locks = has;
        more.Add(Item(locks ? "Lock" : "Unlock", locks ? "\uE72E" : "\uE785", "", true, () => Flag(locks ? "Lock" : "Unlock", locks ? units : Selection.All, locks ? free : Selection.All.SelectMany(Selection.Tree.Under).ToList(), o => o.IsLocked, (o, v) => o.IsLocked = v)));
        more.Add(Item("Zoom to the selection", "\uE8A3", "Shift+2", true, FitSelection));
        return menu;
    }

    /// <summary>Turns something of all these objects to the other state, as one undo step.</summary>
    static void Flag(string verb, IReadOnlyList<CanvasObject> named, List<CanvasObject> objects, Func<CanvasObject, bool> get, Action<CanvasObject, bool> set)
    {
        bool now = !get(objects[0]);
        var before = objects.Select(o => (Object: o, Was: get(o))).ToList();
        UndoStack.Edit.Do(named.Count == 1 ? $"{verb} {named[0].Name}" : $"{verb} {named.Count} objects", () => objects.ForEach(o => set(o, now)), () => before.ForEach(b => set(b.Object, b.Was)));
    }
}
