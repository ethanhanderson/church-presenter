using ChurchPresenter.Data;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;

namespace ChurchPresenter.Controls.Editor;

// What the pointer does. A click picks the top object that is not locked, and Shift adds or removes one. A drag on empty space, or on an
// object that fills the frame and is not selected yet, draws a box that picks all it touches. A drag on an object moves the selection,
// and with Alt it moves copies. The handles change the size: Shift keeps the shape, and Alt keeps the center. A drag outside a corner
// turns the selection, with Shift in steps of 15 degrees. Ctrl places freely, with no snap. The wheel with Ctrl zooms at the pointer;
// Space or the middle button and a drag move the view. A click on an object in a group picks the group, a double click goes into it, and
// Ctrl picks the object itself. Alt over an object, with something selected, shows the distances to it.
// Each drag is one undo step, and Escape takes it back. A double click on words puts the cursor there; then a drag selects letters.
public sealed partial class EditorCanvas
{
    enum DragKind { Pan, Marquee, Move, Size, Turn, Letters, Guide }

    /// <summary>A drag from its start to now.</summary>
    /// <param name="From">Where it started, in the view.</param>
    /// <param name="Box">The box with the handles at the start.</param>
    /// <param name="Hit">The object under the pointer at the start.</param>
    sealed record Drag(DragKind Kind, Point From, Point FromFrame, TurnedBox Box, List<(CanvasObject Object, TurnedBox Was)> Places, CanvasObject? Hit = null)
    {
        public (double X, double Y) Handle { get; init; }
        /// <summary>What was selected before a box is drawn with Shift.</summary>
        public List<CanvasObject> Kept { get; init; } = [];
        /// <summary>The groups that the user was in at the start.</summary>
        public HashSet<CanvasObject> Open { get; init; } = [];
        public bool Moved { get; set; }
        public List<CanvasObject> Copies { get; set; } = [];
        /// <summary>What was selected before the copies were made.</summary>
        public List<CanvasObject> Copied { get; set; } = [];
        public Snapping? Snaps { get; set; }
    }

    /// <summary>A press that moves less is a click.</summary>
    const double IsDrag = 4;
    /// <summary>How near an edge must be to snap, on the page.</summary>
    const double SnapDistance = 6;
    /// <summary>How much of the selection stays on the frame, so a user can always see it and get hold of it.</summary>
    const double StaysOn = 48;

    Drag? _drag;
    CanvasObject? _hover;
    /// <summary>The place of the sign that a drag from here turns the selection.</summary>
    Point? _turnAt;
    TurnedBox? _marquee;
    readonly List<Guide> _guides = [];
    string? _label;
    bool _space;
    readonly Dictionary<uint, Point> _touches = [];

    void StartPointer()
    {
        View.PointerPressed += OnPressed;
        View.PointerMoved += OnMoved;
        // Without Handled, the scroll view of the page can take the focus at the end of a drag, and the keys go nowhere.
        View.PointerReleased += (_, e) => { e.Handled = true; _touches.Remove(e.Pointer.PointerId); View.ReleasePointerCapture(e.Pointer); EndDrag(); };
        View.PointerCaptureLost += (_, e) => { _touches.Remove(e.Pointer.PointerId); EndDrag(); };
        View.PointerExited += (_, _) => { if (_drag is null) Point(null, null); };
        View.PointerWheelChanged += OnWheel;
        View.DoubleTapped += (_, e) =>
        {
            var at = e.GetPosition(View);
            if (IsTypingAt(at)) { _doubled = DateTime.UtcNow; var (start, length) = WordsCursor.WordAt(_typing!.Text, IndexAt(at)); Select(start, length); }
            else if (HitTest(ToFrame(at)) is { } hit && Selection.All is [{ Kind: CanvasKind.Group }]) { EndDrag(); Selection.Enter(hit); }
            else if (Selection.All is [{ Kind: CanvasKind.Text, IsLocked: false } o] && Contains(o, ToFrame(at))) { EndDrag(); Type(at); }
        };
    }

    /// <summary>The top object under a point that is drawn and not locked.</summary>
    CanvasObject? HitTest(Point p) => Drawn.FindLast(o => !o.IsLocked && Contains(o, p));
    /// <summary>What a press on an object picks: the group that it is in, or with Ctrl the object itself.</summary>
    CanvasObject Reach(CanvasObject o) => Ctrl ? o : Selection.Tree.Reach(o, Selection.Open);
    static bool Contains(CanvasObject o, Point p) => TurnedBox.Of(o).Contains(p.X, p.Y);
    bool FillsFrame(CanvasObject o) => FrameSize.IsCoveredBy(TurnedBox.Of(o));

    static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
    static bool Shift => IsDown(VirtualKey.Shift);
    static bool Alt => IsDown(VirtualKey.Menu);
    static bool Ctrl => IsDown(VirtualKey.Control);

    // ---- What is under the pointer ----

    /// <summary>The handle at a place of the view, or a turn when it is outside a corner. All of a side is its handle.</summary>
    ((double X, double Y) Handle, bool Turns)? HandleAt(Point at)
    {
        if (Handles is not { } box) return null;
        var p = ToFrame(at);
        var (x, y) = box.Into(p.X, p.Y);
        double w = box.W * _zoom, h = box.H * _zoom;
        (x, y) = (x * _zoom, y * _zoom);
        // A handle reaches less far into a small object, so the object can still be moved.
        double inX = Math.Min(6, w / 4), inY = Math.Min(6, h / 4);
        const double outside = 8, turn = 28;
        double? hx = x >= -outside && x <= inX ? 0 : x >= w - inX && x <= w + outside ? 1 : null, hy = y >= -outside && y <= inY ? 0 : y >= h - inY && y <= h + outside ? 1 : null;
        if (hx is { } cx && hy is { } cy) return ((cx, cy), false);
        if (hx is { } sx && y > 0 && y < h) return ((sx, 0.5), false);
        if (hy is { } sy && x > 0 && x < w) return ((0.5, sy), false);
        bool isOutside = x < 0 || y < 0 || x > w || y > h;
        foreach (var (kx, ky) in new[] { (0.0, 0.0), (1, 0), (0, 1), (1, 1) })
            if (isOutside && Math.Abs(x - kx * w) <= turn && Math.Abs(y - ky * h) <= turn) return ((kx, ky), true);
        return null;
    }

    /// <summary>Shows what a press here would do.</summary>
    void Point(CanvasObject? hover, ((double X, double Y) Handle, bool Turns)? handle, Point at = default)
    {
        var turn = handle is { Turns: true } ? at : (Point?)null;
        bool isNew = !ReferenceEquals(hover, _hover) || turn != _turnAt || _guides.Count > 0;
        (_hover, _turnAt) = (hover, turn);
        _guides.Clear();
        if (hover is null && turn is null && Alt && Handles is { } box && at != default)
        {
            var p = ToFrame(at);
            var other = Drawn.FindLast(o => !Selection.Holds(o) && !FillsFrame(o) && Contains(o, p));
            _guides.AddRange(Snapping.Distances(box.Outer, other is null ? FrameSize.Box : TurnedBox.Of(other).Outer));
            isNew = true;
        }
        SetCursor(_space ? InputSystemCursorShape.Hand : handle is null && at != default && PullAt(at) is { } pull ? CursorOf(pull.IsUpright) : IsTypingAt(at) ? InputSystemCursorShape.IBeam : handle is { Turns: false } h && Handles is { } b ? CursorOf(h.Handle, b.Angle) : InputSystemCursorShape.Arrow);
        if (isNew) DrawMarks();
    }

    InputSystemCursorShape _cursor = InputSystemCursorShape.Arrow;
    void SetCursor(InputSystemCursorShape shape)
    {
        if (_cursor == shape) return;
        _cursor = shape;
        ProtectedCursor = InputSystemCursor.Create(shape);
    }

    /// <summary>The arrow that is nearest to the direction in which a handle moves.</summary>
    static InputSystemCursorShape CursorOf((double X, double Y) handle, double angle)
    {
        double way = Math.Atan2(handle.Y - 0.5, handle.X - 0.5) * 180 / Math.PI + angle;
        return (((int)Math.Round(way / 45) % 4 + 4) % 4) switch
        {
            0 => InputSystemCursorShape.SizeWestEast, 1 => InputSystemCursorShape.SizeNorthwestSoutheast, 2 => InputSystemCursorShape.SizeNorthSouth, _ => InputSystemCursorShape.SizeNortheastSouthwest,
        };
    }

    // ---- A drag ----

    void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(View);
        var at = point.Position;
        var p = ToFrame(at);
        EndNudge();
        if (_typing is { } typed && point.Properties.IsLeftButtonPressed && IsTypingAt(at) && _drag is null)
        {
            e.Handled = true;
            Typist.Focus(FocusState.Programmatic);
            // A third click selects the line.
            if (DateTime.UtcNow - _doubled < TimeSpan.FromMilliseconds(400)) { var (start, length) = WordsCursor.LineAt(typed.Text, IndexAt(at)); Select(start, length); return; }
            View.CapturePointer(e.Pointer);
            SelectTo(Shift ? _anchor : IndexAt(at), IndexAt(at));
            _drag = new(DragKind.Letters, at, p, default, []);
            return;
        }
        if (_typing is not null && !point.Properties.IsRightButtonPressed && !point.Properties.IsMiddleButtonPressed) EndTyping();
        if (_typing is null) Focus(FocusState.Pointer);
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Touch)
        {
            _touches[e.Pointer.PointerId] = at;
            View.CapturePointer(e.Pointer);
            // Two fingers move the view, so what the first one began does not count.
            if (_touches.Count > 1) { Cancel(); return; }
        }
        if (_drag is not null || point.Properties.IsRightButtonPressed) return;
        e.Handled = true;
        View.CapturePointer(e.Pointer);
        Picture.IsQuick = true;
        if (point.Properties.IsMiddleButtonPressed || _space) { _drag = new(DragKind.Pan, at, p, default, []); return; }
        if (PullAt(at) is { } pull && (pull.Was is null || HandleAt(at) is null))
        {
            _drag = new(DragKind.Guide, at, p, default, []) { Handle = (pull.IsUpright ? 1 : 0, 0) };
            _pulled = (pull.Was, pull.Was);
            return;
        }

        var under = HitTest(p);
        if (HandleAt(at) is { } handle && Handles is { } box)
        {
            // The handles of a small object cover it, so a click with Shift still picks the object under the handle.
            _drag = new(handle.Turns ? DragKind.Turn : DragKind.Size, at, p, box, Selection.Places(), Shift && under is not null ? Reach(under) : null) { Handle = handle.Handle };
            return;
        }
        // A press on what is selected keeps the selection, also when that is a group around the object.
        var hit = under is null ? null : Selection.Holds(under) && !Shift ? Selection.Tree.Above(under).Prepend(under).First(Selection.Contains) : Reach(under);
        if (hit is null || FillsFrame(under!) && !Selection.Contains(hit))
        {
            _drag = new(DragKind.Marquee, at, p, default, [], hit) { Kept = Shift ? [.. Selection.All] : [], Open = Selection.Open };
            return;
        }
        if (Shift) Selection.Toggle(hit);
        else if (!Selection.Contains(hit)) Selection.Set(hit);
        if (Selection.Contains(hit) && Handles is { } all) _drag = new(DragKind.Move, at, p, all, Selection.Places(), hit);
    }

    void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        var at = e.GetCurrentPoint(View).Position;
        if (_touches.Count > 1 && _touches.ContainsKey(e.Pointer.PointerId)) { Pinch(e.Pointer.PointerId, at); return; }
        if (_drag is not { } d)
        {
            var p = ToFrame(at);
            var handle = _space || RulerAt(at) is not null ? null : HandleAt(at);
            Point(handle is null && !_space && PullAt(at) is null && _typing is null && HitTest(p) is { } o && !Selection.Holds(o) && !(Alt && Selection.All.Count > 0) ? Reach(o) : null, handle, at);
            return;
        }
        if (!d.Moved && Math.Abs(at.X - d.From.X) < IsDrag && Math.Abs(at.Y - d.From.Y) < IsDrag) return;
        if (!d.Moved)
        {
            d.Moved = true;
            (_hover, _turnAt) = (null, null);
            if (d.Kind == DragKind.Move && Alt) { d.Copied = [.. Selection.All]; d.Copies = Selection.Copies(); d.Places.Clear(); d.Places.AddRange(Selection.Places()); }
            var moving = d.Places.Select(x => x.Object).ToHashSet();
            d.Snaps = new(Drawn.Where(o => !moving.Contains(o)).Select(o => TurnedBox.Of(o).Outer).ToList(), SnapDistance / _zoom, d.Kind == DragKind.Guide ? null : CanvasGuides.For(GuideSet, FrameSize.Key).ToList(), FrameSize);
        }
        Go(d, at);
    }

    void Go(Drag d, Point at)
    {
        var p = ToFrame(at);
        double dx = p.X - d.FromFrame.X, dy = p.Y - d.FromFrame.Y;
        _guides.Clear();
        switch (d.Kind)
        {
            case DragKind.Pan:
                // The point that was under the pointer at the start stays under it.
                Pan((at.X - d.From.X) - (ToView((d.FromFrame.X, d.FromFrame.Y)).X - d.From.X), (at.Y - d.From.Y) - (ToView((d.FromFrame.X, d.FromFrame.Y)).Y - d.From.Y));
                return;
            case DragKind.Guide: Pull(d, at, p); break;
            case DragKind.Letters: SelectTo(_anchor, IndexAt(at)); return;
            case DragKind.Marquee:
                var area = new TurnedBox(Math.Min(p.X, d.FromFrame.X), Math.Min(p.Y, d.FromFrame.Y), Math.Abs(dx), Math.Abs(dy));
                _marquee = area;
                var tree = Selection.Tree;
                Selection.Set(d.Kept.Concat(Drawn.Where(o => !o.IsLocked && !FillsFrame(o) && TurnedBox.Of(o).Outer.Meets(area)).Select(o => tree.Reach(o, d.Open))));
                break;
            case DragKind.Move: Move(d, dx, dy); break;
            case DragKind.Size: Size(d, dx, dy); break;
            case DragKind.Turn: Turn(d, p); break;
        }
        DrawLater();
    }

    void Move(Drag d, double dx, double dy)
    {
        if (Shift) { if (Math.Abs(dx) > Math.Abs(dy)) dy = 0; else dx = 0; }
        var start = d.Box.Outer;
        var to = start.Moved(dx, dy);
        if (!Ctrl)
        {
            var (snapped, guides) = d.Snaps!.Move(to);
            // With Shift, only the direction of the drag can snap.
            if (Shift) snapped = to with { X = dy == 0 ? snapped.X : to.X, Y = dx == 0 ? snapped.Y : to.Y };
            to = snapped;
            _guides.AddRange(Shift ? guides.Where(g => g.X1 == g.X2 == (dy == 0) == (g.Length is null)) : guides);
        }
        to = OnFrame(to);
        var (mx, my) = (Math.Round(to.X - start.X), Math.Round(to.Y - start.Y));
        foreach (var (o, was) in d.Places) (o.X, o.Y) = (was.X + mx, was.Y + my);
        _label = $"{start.X + mx:0}, {start.Y + my:0}";
    }

    TurnedBox OnFrame(TurnedBox b)
    {
        double w = Math.Min(StaysOn, b.W), h = Math.Min(StaysOn, b.H);
        return b with { X = Math.Clamp(b.X, w - b.W, FrameSize.W - w), Y = Math.Clamp(b.Y, h - b.H, FrameSize.H - h) };
    }

    void Size(Drag d, double dx, double dy)
    {
        bool keeps = Shift, center = Alt;
        var to = d.Box.Resized(d.Handle, dx, dy, keeps, center);
        if (!Ctrl && !keeps && d.Box.Angle == 0)
        {
            if (d.Handle.X != 0.5) { double edge = d.Handle.X == 0 ? to.X : to.Right; dx += d.Snaps!.Edge(edge, true, _guides) - edge; }
            if (d.Handle.Y != 0.5) { double edge = d.Handle.Y == 0 ? to.Y : to.Bottom; dy += d.Snaps!.Edge(edge, false, _guides) - edge; }
            to = d.Box.Resized(d.Handle, dx, dy, false, center);
        }
        if (d.Places is [var (one, _)]) to.To(one);
        else foreach (var (o, was) in d.Places) to.Carry(d.Box, was).To(o);
        _label = $"{to.W:0} × {to.H:0}";
    }

    void Turn(Drag d, Point p)
    {
        var (cx, cy) = (d.Box.CenterX, d.Box.CenterY);
        double by = (Math.Atan2(p.Y - cy, p.X - cx) - Math.Atan2(d.FromFrame.Y - cy, d.FromFrame.X - cx)) * 180 / Math.PI;
        double angle = d.Box.Angle + by;
        if (Shift) angle = Math.Round(angle / 15) * 15;
        else if (!Ctrl && Math.Abs(angle - Math.Round(angle / 90) * 90) < 2) angle = Math.Round(angle / 90) * 90;
        else angle = Math.Round(angle);
        foreach (var (o, was) in d.Places) was.Turned(angle - d.Box.Angle, cx, cy).To(o);
        _label = $"{d.Box.Turned(angle - d.Box.Angle, cx, cy).Angle:0}°";
    }

    /// <summary>Ends the drag and records one undo step for all of it.</summary>
    void EndDrag()
    {
        if (_drag is not { } d) return;
        var pulled = _pulled;
        Leave();
        if (d.Kind == DragKind.Guide) { if (d.Moved && pulled is { } guide) CanvasGuides.Put(guide.Was, guide.Now); return; }
        if (!d.Moved)
        {
            // A click on one of several selected objects picks only that one, and a click on nothing picks nothing.
            if (d.Kind == DragKind.Marquee && !(Shift && d.Hit is null)) { if (Shift) Selection.Toggle(d.Hit!); else Selection.Only(d.Hit); }
            else if (d.Kind == DragKind.Move && !Shift) Selection.Set(d.Hit!);
            else if (d.Kind is DragKind.Size or DragKind.Turn && d.Hit is { } shifted) Selection.Toggle(shifted);
            return;
        }
        if (d.Copies.Count > 0) Selection.KeepCopies(d.Copies);
        else if (d.Places.Count > 0) Selection.Record(d.Kind switch { DragKind.Size => "Resize", DragKind.Turn => "Rotate", _ => "Move" }, d.Places);
    }

    /// <summary>An undo or another step comes now, so what the hand did up to now is a step before it.</summary>
    void SettleHand()
    {
        EndNudge();
        EndFade();
        if (_drag is not { Kind: DragKind.Move or DragKind.Size or DragKind.Turn } d) return;
        if (d.Moved) EndDrag(); else Leave();
    }

    /// <summary>Takes the drag back.</summary>
    void Cancel()
    {
        if (_drag is not { } d) return;
        Leave();
        View.ReleasePointerCaptures();
        if (d.Copies.Count > 0) { foreach (var o in d.Copies) Objects?.Remove(o); Selection.Set(d.Copied); }
        else foreach (var (o, was) in d.Places) was.To(o);
    }

    void Leave()
    {
        (_drag, _marquee, _label, _pulled, Picture.IsQuick) = (null, null, null, null, false);
        _guides.Clear();
        DrawLater();
    }

    // ---- The view ----

    void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(View);
        int turn = point.Properties.MouseWheelDelta;
        e.Handled = true;
        if (Ctrl) { ZoomAt(_zoom * Math.Pow(1.2, turn / 120.0), point.Position); return; }
        bool across = point.Properties.IsHorizontalMouseWheel, side = across || Shift;
        // When all of the frame shows in this direction, there is nothing to go to.
        if (side ? FrameSize.W * _zoom <= View.ActualWidth : FrameSize.H * _zoom <= View.ActualHeight) return;
        double by = turn / 120.0 * 64;
        Pan(side ? across ? -by : by : 0, side ? 0 : by);
    }

    /// <summary>Two fingers: the point between them and their distance move the view and change the zoom.</summary>
    void Pinch(uint id, Point to)
    {
        var other = _touches.First(t => t.Key != id).Value;
        var from = _touches[id];
        _touches[id] = to;
        static double Apart(Point a, Point b) => Math.Max(16, Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2)));
        ZoomAt(_zoom * Apart(to, other) / Apart(from, other), new((to.X + other.X) / 2, (to.Y + other.Y) / 2));
        Pan((to.X - from.X) / 2, (to.Y - from.Y) / 2);
    }
}
