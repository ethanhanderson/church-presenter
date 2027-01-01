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
    /// <summary>The places before the first of the arrow keys. A held arrow, or several taps after each other, are one undo step.</summary>
    List<(CanvasObject Object, TurnedBox Was)>? _nudge;
    /// <summary>The opacity that digits give. Two digits after each other are one number, as in 4 and 5 for 45%.</summary>
    PropertySteps _fade = null!;
    int? _digit;
    DispatcherTimer _nudgeRest = null!, _fadeRest = null!;

    void StartKeys()
    {
        (_nudgeRest, _fadeRest) = (Ui.Pause(700, EndNudge), Ui.Pause(700, EndFade));
        _fade = new(() => Objects);
        KeyDown += OnKeyDown;
        KeyUp += (_, e) => { if (_nudge is not null) _nudgeRest.Start(); if (e.Key == VirtualKey.Space) { _space = false; Point(null, null); } };
        LostFocus += (_, _) => { EndNudge(); EndFade(); _space = false; };
        Selection.Changing += () => { EndNudge(); EndFade(); EndPlay(); };
        View.ContextRequested += OnContext;
        StartDrop();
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
        if (Alt)
        {
            if (!Ctrl || Shift || isHeld || key is not (VirtualKey.C or VirtualKey.V) || Selection.All.Count == 0) return false;
            if (key == VirtualKey.C) Selection.CopyStyle(); else Selection.PasteStyle();
            return true;
        }
        if (Ctrl)
        {
            Action? act = key switch
            {
                VirtualKey.A => Selection.SelectAll,
                VirtualKey.C when !Shift => () => Copy(),
                VirtualKey.X => Cut,
                VirtualKey.V => () => Paste(Shift),
                // The keys of a text editor also work on whole objects.
                VirtualKey.B when !Shift => () => Selection.Turn("Change weight", o => o.ShownWeight, (o, v) => o.ShownWeight = v, w => w >= 600, 600, 400),
                VirtualKey.I when !Shift => () => Selection.Turn("Change italic", o => o.Italic, (o, v) => o.Italic = v, v => v, true, false),
                VirtualKey.U when !Shift => () => Selection.Turn("Change underline", o => o.Underline, (o, v) => o.Underline = v, v => v, true, false),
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
        if (!Shift && DigitOf(key) is { } digit) return isHeld || Fade(digit);
        if (Shift && key == VirtualKey.R) { if (!isHeld) CanvasGuides.IsOn = !CanvasGuides.IsOn; return true; }
        double step = Shift ? 10 : 1;
        switch (key)
        {
            case VirtualKey.Space: _space = true; if (!isHeld) SetCursor(Microsoft.UI.Input.InputSystemCursorShape.Hand); return true;
            case VirtualKey.Escape when Selection.All.Count > 0: Selection.Leave(); return true;
            // At the last object, and with none, the key goes on to the next control, so the keyboard is never caught here.
            case VirtualKey.Tab: return Selection.Next(!Shift);
            case VirtualKey.Delete or VirtualKey.Back: if (!isHeld) Selection.Delete(); return true;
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
        _nudgeRest.Stop();
        _nudge ??= Selection.Places();
        var box = TurnedBox.Around(free.Select(TurnedBox.Of));
        var to = OnFrame(box.Moved(dx, dy));
        foreach (var o in Selection.FreeWithGroups) (o.X, o.Y) = (o.X + Math.Round(to.X - box.X), o.Y + Math.Round(to.Y - box.Y));
        return true;
    }

    static int? DigitOf(VirtualKey key) => key is >= VirtualKey.Number0 and <= VirtualKey.Number9 ? key - VirtualKey.Number0 : key is >= VirtualKey.NumberPad0 and <= VirtualKey.NumberPad9 ? key - VirtualKey.NumberPad0 : null;

    /// <summary>5 is 50%, 4 and 5 are 45%, 0 is 100%, and 0 and 5 are 5%.</summary>
    internal static int Percent(int? before, int digit) => before is { } first ? first * 10 + digit : digit == 0 ? 100 : digit * 10;

    bool Fade(int digit)
    {
        if (Selection.Units is not { Count: > 0 } units) return false;
        double to = Percent(_digit, digit) / 100.0;
        _fade.Change("opacity", "Change opacity", units, o => o.Opacity, (o, v) => o.Opacity = v, (_, _) => to);
        _digit = _digit is null ? digit : null;
        _fadeRest.Stop();
        _fadeRest.Start();
        return true;
    }

    void EndFade()
    {
        _fadeRest.Stop();
        _digit = null;
        _fade.Close();
    }

    void EndNudge()
    {
        _nudgeRest.Stop();
        if (_nudge is not { } places) return;
        _nudge = null;
        Selection.Record("Move", places);
    }

    // ---- The clipboard ----

    const string Kind = "ChurchPresenter objects";
    static string Format => Pages.SlideClipboard.OwnFormat(Kind);

    /// <summary>Returns false when nothing was copied, so that a cut takes nothing away.</summary>
    bool Copy()
    {
        if (Selection.Copy() is not { Length: > 0 } text) return false;
        var data = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        data.SetData(Format, text);
        try { Clipboard.SetContent(data); return true; }
        catch (System.Runtime.InteropServices.COMException) { LiveState.Current.Announce("Another app uses the clipboard. Nothing was copied"); return false; }
    }

    void Cut() { if (Copy()) Selection.Cut(); }

    static bool CanPaste
    {
        get
        {
            try { return Clipboard.GetContent() is var data && new[] { Format, StandardDataFormats.StorageItems, StandardDataFormats.Text, StandardDataFormats.Bitmap }.Any(data.Contains); }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }
    }

    /// <summary>Puts what is in the clipboard on the canvas: objects of this app, or files, words or a picture of another one.</summary>
    async void Paste(bool inPlace)
    {
        var on = Objects;
        try
        {
            var data = Clipboard.GetContent();
            if (Pages.SlideClipboard.IsOfAnother(data, Kind)) return;
            if (data.Contains(Format)) { if (await data.GetDataAsync(Format) is string text && Objects == on) Selection.Paste(text, inPlace); }
            else if (data.Contains(StandardDataFormats.StorageItems)) await AddFiles((await data.GetStorageItemsAsync()).Select(i => i.Path).Where(p => p.Length > 0).ToList(), null);
            else if (data.Contains(StandardDataFormats.Text)) { if (WordsOf(await data.GetTextAsync()) is { } words && Objects == on) Selection.Insert("Paste", SlideSize.Fit(words, SlideSize.Normal, FrameSize)); }
            else if (data.Contains(StandardDataFormats.Bitmap)) await AddBitmap(await data.GetBitmapAsync());
        }
        // Another app changed the clipboard, or what it has there is no picture.
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException or TimeoutException) { LiveState.Current.Announce("The clipboard could not be read"); }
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
        menu.PrimaryCommands.Add(Main("Cut", "\uE8C6", "Ctrl+X", Selection.CanDelete, Cut));
        menu.PrimaryCommands.Add(Main("Copy", "\uE8C8", "Ctrl+C", Selection.All.Count > 0, () => Copy()));
        menu.PrimaryCommands.Add(Main("Paste", "\uE77F", "Ctrl+V", CanPaste, () => Paste(false)));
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
        more.Add(Item("Copy the style", "\uE771", "Ctrl+Alt+C", Selection.CanCopyStyle, Selection.CopyStyle));
        more.Add(Item("Paste the style", "\uE790", "Ctrl+Alt+V", Selection.CanPasteStyle, Selection.PasteStyle));
        more.Add(new AppBarSeparator());
        more.Add(Item("Hide", "\uED1A", "", has, () => Selection.Flag(units, hide: true)));
        bool locks = has;
        more.Add(Item(locks ? "Lock" : "Unlock", locks ? "\uE72E" : "\uE785", "", true, () => Selection.Flag(locks ? units : Selection.All, locks: locks)));
        more.Add(Item("Zoom to the selection", "\uE8A3", "Shift+2", true, FitSelection));
        return menu;
    }
}
