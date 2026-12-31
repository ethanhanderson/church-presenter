using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;
using System.Numerics;
using Windows.Foundation;
using Windows.System;

namespace ChurchPresenter.Controls.Editor;

// The words in their place on the canvas. The painter goes on to draw them, with their shaders, their size and their turn, so nothing
// jumps when the typing starts or ends. A text box that nobody sees gets the keys, the clipboard, the input of other languages and the
// screen reader. The canvas draws the cursor and the selection where the painter puts the letters.
// Each pause of the typing ends an undo step. Escape, Ctrl+Enter or a click outside the box ends the typing.
public sealed partial class EditorCanvas
{
    CanvasObject? _typing;
    WordsLayout? _letters;
    TextItem? _lettersOf;
    /// <summary>The selection goes from the anchor to the cursor, which can be before it.</summary>
    int _anchor, _cursorAt;
    double? _goal;
    bool _placing, _inMenu, _shines = true;
    /// <summary>The words before the step that is not recorded yet; null when nothing waits. An undo or an agent can change the words too, and that is no step of the typing.</summary>
    (string Text, IReadOnlyList<TextMark> Marks)? _before;
    DispatcherTimer _pause = null!, _blink = null!;
    DateTime _doubled;

    /// <summary>Whether this editor lets the user write the words of an object. The words of a theme are a sample.</summary>
    Func<CanvasObject, bool> _canType = _ => true;

    int First => Math.Min(_anchor, _cursorAt);
    int Count => Math.Abs(_anchor - _cursorAt);

    void StartTyping()
    {
        _pause = Ui.Pause(900, KeepWords);
        uint rate = new Windows.UI.ViewManagement.UISettings().CaretBlinkRate;
        _blink = new() { Interval = TimeSpan.FromMilliseconds(rate is > 100 and < 5000 ? rate : 530) };
        _blink.Tick += (_, _) => { _shines = !_shines || rate is 0 or >= 5000; DrawMarks(); };
        Typist.TextChanging += (_, _) => OnTyped();
        Typist.SelectionChanged += (_, _) => OnTypistSelection();
        Typist.PreviewKeyDown += OnTypingKey;
        // The bar can have the focus: for its colors, and for a user who has no mouse. Escape goes back to the words.
        void Left(object s, RoutedEventArgs e) => DispatcherQueue.TryEnqueue(() => { if (_typing is not null && !Look.IsBusy && !_inMenu && XamlRoot is { } root && FocusManager.GetFocusedElement(root) is DependencyObject now && !ReferenceEquals(now, Typist) && !Look.Has(now)) EndTyping(); });
        Typist.LostFocus += Left;
        Look.LostFocus += Left;
        Look.KeyDown += (_, e) => { if (e.Key == VirtualKey.Escape) { e.Handled = true; Typist.Focus(FocusState.Keyboard); } };
        Look.Changed += change => Restyle(change);
        Look.Closed += () => { if (_typing is not null) Typist.Focus(FocusState.Programmatic); };
        Look.SizeChanged += (_, _) => PlaceBar();
    }

    /// <summary>Puts the cursor into the words of the selected object: at a point of the view, or with all words selected.</summary>
    internal void Type(Point? at = null)
    {
        if (Selection.All is not [{ Kind: CanvasKind.Text, IsLocked: false, IsOnCanvas: true } o] || !_canType(o) || Objects?.Contains(o) != true) return;
        if (_typing != o)
        {
            EndTyping();
            _typing = _builder.Typing = o;
            UndoStack.Edit.Settling += KeepWords;
            _before = null;
            Typist.Visibility = Visibility.Visible;
            Fill(o.Text);
        }
        _hover = null;
        Typist.Focus(FocusState.Programmatic);
        if (at is { } p) Select(IndexAt(p), 0); else Select(0, o.Text.Length);
        DrawLater();
    }

    /// <summary>A new object with words is there. The user can write at once, but for words that the show fills in.</summary>
    internal void TypeNew(CanvasObject o)
    {
        // The editor selects it after this.
        if (o.Kind == CanvasKind.Text && !o.Text.Contains('{')) DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => { if (Selection.All is [var one] && one == o) Type(); });
    }

    /// <summary>Ends the typing. The object stays selected.</summary>
    void EndTyping()
    {
        if (_typing is null) return;
        bool had = ReferenceEquals(XamlRoot is null ? null : FocusManager.GetFocusedElement(XamlRoot), Typist);
        KeepWords();
        UndoStack.Edit.Settling -= KeepWords;
        _typing = _builder.Typing = null;
        _blink.Stop();
        _letters?.Dispose();
        (_letters, _lettersOf) = (null, null);
        // The focus goes before the box does, or it lands on something else of the page.
        if (had) Focus(FocusState.Programmatic);
        Typist.Visibility = Look.Visibility = Visibility.Collapsed;
        DrawLater();
    }

    /// <summary>Records what was typed since the last step.</summary>
    void KeepWords()
    {
        _pause.Stop();
        if (_typing is not { } o || _before is not { } was) return;
        _before = null;
        var now = o.Said;
        if (was.Text == now.Text && was.Marks.SequenceEqual(now.Marks)) return;
        UndoStack.Edit.Record("Change words", () => o.Said = now, () => o.Said = was);
    }

    // ---- The text box that gets the keys ----

    // A TextBox has "\r" for a line break. The letters have the same places.
    static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    void Fill(string text)
    {
        _placing = true;
        Typist.Text = text;
        _placing = false;
    }

    void OnTyped()
    {
        if (_placing || _typing is not { } o || Lines(Typist.Text) is var text && text == o.Text) return;
        _before ??= o.Said;
        o.Text = text;
        _goal = null;
        _pause.Stop();
        _pause.Start();
    }

    void OnTypistSelection()
    {
        if (_placing || _typing is null) return;
        int start = Typist.SelectionStart, end = start + Typist.SelectionLength;
        // The box does not say at which end the cursor is.
        (_anchor, _cursorAt) = start == end ? (start, start) : end == _anchor ? (end, start) : (start, end);
        _goal = null;
        Shine();
    }

    void Select(int anchor, int length) => SelectTo(anchor, anchor + length);

    void SelectTo(int anchor, int cursor)
    {
        (_anchor, _cursorAt) = (anchor, cursor);
        _placing = true;
        Typist.Select(First, Count);
        _placing = false;
        Shine();
    }

    /// <summary>The cursor shows at once after each change, and then it blinks.</summary>
    void Shine()
    {
        // A drag can still select letters while the typing ends, and then no cursor is there.
        if (_typing is null) return;
        _shines = true;
        _blink.Stop();
        _blink.Start();
        DrawLater();
    }

    void OnTypingKey(object sender, KeyRoutedEventArgs e)
    {
        if (_typing is not { } o || Alt) return;
        CursorStep? step = (e.Key, Ctrl) switch
        {
            (VirtualKey.Left, false) => CursorStep.Left, (VirtualKey.Right, false) => CursorStep.Right, (VirtualKey.Left, true) => CursorStep.WordLeft, (VirtualKey.Right, true) => CursorStep.WordRight,
            (VirtualKey.Up, false) => CursorStep.Up, (VirtualKey.Down, false) => CursorStep.Down, (VirtualKey.Home, false) => CursorStep.LineStart, (VirtualKey.End, false) => CursorStep.LineEnd,
            (VirtualKey.Home, true) => CursorStep.Start, (VirtualKey.End, true) => CursorStep.End, _ => null,
        };
        e.Handled = true;
        if (step is { } go)
        {
            if (WordsCursor.RunsLeft(o.Text, _cursorAt)) go = WordsCursor.Mirrored(go);
            // Without Shift, an arrow goes to the end of the selection on its side.
            int to = !Shift && Count > 0 && (go is CursorStep.Left or CursorStep.Right) ? go == CursorStep.Left ? First : First + Count : WordsCursor.Go(o.Text, Letters(o), _cursorAt, go, ref _goal);
            var goal = _goal;
            SelectTo(Shift ? _anchor : to, to);
            _goal = goal;
        }
        else if (e.Key == VirtualKey.Escape || e.Key == VirtualKey.Enter && Ctrl) EndTyping();
        else if (Ctrl && e.Key is VirtualKey.B or VirtualKey.I or VirtualKey.U) Restyle(LookBar.For(e.Key));
        else if (Ctrl && e.Key == VirtualKey.Z && !Shift) UndoStack.Edit.Undo();
        else if (Ctrl && e.Key is VirtualKey.Y or VirtualKey.Z) UndoStack.Edit.Redo();
        else e.Handled = false;
    }

    // ---- The look of some words ----

    /// <summary>The words that a change of the look is for: the selected ones, or else the word at the cursor.</summary>
    (int Start, int Length) Chosen(CanvasObject o) => Count > 0 ? (First, Count) : WordsCursor.WordAt(o.Text, Math.Min(_cursorAt, o.Text.Length));

    void Restyle(Func<CanvasObject, IReadOnlyList<TextMark>, Func<TextMark, TextMark>> change)
    {
        if (_typing is not { } o || Chosen(o) is not { Length: > 0 } on) return;
        _before ??= o.Said;
        o.Marks = TextMarks.With(o.Marks, o.Text.Length, on.Start, on.Length, change(o, TextMarks.LooksIn(o.Marks, o.Text.Length, on.Start, on.Length)));
        _pause.Stop();
        _pause.Start();
        DrawLater();
    }

    // ---- Places ----

    WordsLayout Letters(CanvasObject o)
    {
        var item = _builder.Letters(o, o.ShowCase(o.Text), new(o.X, o.Y, o.W, o.H));
        if (_letters is null || !item.Equals(_lettersOf))
        {
            _letters?.Dispose();
            (_letters, _lettersOf) = (new(CanvasDevice.GetSharedDevice(), item), item);
        }
        return _letters;
    }

    /// <summary>The place in the words under a point of the view.</summary>
    int IndexAt(Point at)
    {
        if (_typing is not { } o) return 0;
        var letters = Letters(o);
        var p = ToFrame(at);
        var (x, y) = TurnedBox.Of(o).Into(p.X, p.Y);
        Matrix3x2.Invert(letters.Place, out var back);
        var to = Vector2.Transform(new((float)(o.X + x), (float)(o.Y + y)), back);
        return letters.IndexAt(to.X, to.Y);
    }

    bool IsTypingAt(Point at) => _typing is { } o && Contains(o, ToFrame(at));

    /// <summary>The cursor or the selection, over the picture.</summary>
    void DrawTyping()
    {
        if (_typing is not { } o) return;
        if (Selection.All is not [var one] || one != o || !o.IsOnCanvas || o.IsLocked || Objects?.Contains(o) != true) { EndTyping(); return; }
        // An undo, or an agent, changed the words.
        if (Lines(Typist.Text) != o.Text)
        {
            string was = Lines(Typist.Text), now = o.Text;
            Fill(now);
            // The cursor goes behind the letters that changed.
            int same = 0;
            while (same < Math.Min(was.Length, now.Length) && was[^(same + 1)] == now[^(same + 1)]) same++;
            _anchor = _cursorAt = now.Length - same;
            _placing = true;
            Typist.Select(First, Count);
            _placing = false;
        }
        var letters = Letters(o);
        var turned = TurnedBox.Of(o);
        double scale = letters.Place.M11 * _zoom;
        void Put(string style, Rect r, double? wide)
        {
            var middle = Vector2.Transform(new((float)(r.X + r.Width / 2), (float)(r.Y + r.Height / 2)), letters.Place);
            var at = ToView(turned.Out(middle.X - o.X, middle.Y - o.Y));
            double w = wide ?? r.Width * scale, h = r.Height * scale;
            Mark<Rectangle>(style, at.X - w / 2, at.Y - h / 2, w, h, o.Rotation);
        }
        if (Count > 0) foreach (var r in letters.Behind(First, Count)) Put("EditorSelectedWordsStyle", r, null);
        else if (_shines) Put("EditorCursorStyle", letters.Cursor(_cursorAt), 2);
        // The window for other languages opens at the box.
        var here = ToView(turned.Out(letters.Cursor(_cursorAt) is var c && Vector2.Transform(new((float)c.X, (float)c.Y), letters.Place) is var top ? top.X - o.X : 0, top.Y - o.Y));
        Canvas.SetLeft(Typist, here.X);
        Canvas.SetTop(Typist, here.Y);
        var on = Chosen(o);
        Look.Show(o, on.Length > 0 ? TextMarks.LooksIn(o.Marks, o.Text.Length, on.Start, on.Length) : []);
        Look.Visibility = Visibility.Visible;
        PlaceBar();
    }

    /// <summary>The bar is over the box, or under it when there is no room, and never outside of the view.</summary>
    void PlaceBar()
    {
        if (_typing is not { } o) return;
        var outer = TurnedBox.Of(o).Outer;
        double w = Look.ActualWidth, h = Look.ActualHeight, top = ToView((outer.X, outer.Y)).Y - h - 12, under = ToView((outer.X, outer.Bottom)).Y + 12;
        if (top < 8) top = under + h + 8 <= View.ActualHeight ? under : 8;
        Canvas.SetLeft(Look, Math.Max(8, Math.Min(ToView((outer.CenterX, 0)).X - w / 2, View.ActualWidth - w - 8)));
        Canvas.SetTop(Look, top);
    }
}
