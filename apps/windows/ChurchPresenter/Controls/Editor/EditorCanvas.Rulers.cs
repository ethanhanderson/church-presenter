using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace ChurchPresenter.Controls.Editor;

// The rulers and the guides. A drag out of a ruler makes a guide, and a drag back into it or off the frame takes the guide away.
// Objects snap to the guides, and a guide snaps to the objects; Ctrl places it freely.
public sealed partial class EditorCanvas
{
    /// <summary>The guide that a drag moves: how it was, null for a new one, and how it is now, null when the end of the drag takes it away.</summary>
    (CanvasGuide? Was, CanvasGuide? Now)? _pulled;

    /// <summary>The layer set of the version that shows; empty for all screens.</summary>
    string GuideSet => Objects is VersionList version ? version.Set.Id.ToString() : "";

    /// <summary>A place in a ruler: true at the left side, which gives upright guides, and false at the top.</summary>
    static bool? RulerAt(Point at) => !CanvasGuides.IsOn ? null : at.Y < RulerBar.Thick && at.X >= RulerBar.Thick ? false : at.X < RulerBar.Thick && at.Y >= RulerBar.Thick ? true : null;

    /// <summary>The guide under a place of the view.</summary>
    CanvasGuide? GuideAt(Point at) => CanvasGuides.For(GuideSet).Select(g => (Guide: g, Far: Away(g, at))).Where(g => g.Far <= 3).OrderBy(g => g.Far).Select(g => g.Guide).FirstOrDefault();
    double Away(CanvasGuide g, Point at) => ToView((g.At, g.At)) is var line && g.IsUpright ? Math.Abs(line.X - at.X) : Math.Abs(line.Y - at.Y);

    /// <summary>What a press at this place would pull: a guide, or a new one out of a ruler.</summary>
    (CanvasGuide? Was, bool IsUpright)? PullAt(Point at) => RulerAt(at) is { } upright ? (null, upright) : GuideAt(at) is { } guide ? (guide, guide.IsUpright) : null;

    void Pull(Drag d, Point at, Point p)
    {
        if (_pulled is not { } pulled) return;
        bool upright = d.Handle.X == 1;
        double to = upright ? p.X : p.Y, room = upright ? 1920 : 1080;
        if (!Ctrl) to = d.Snaps!.Edge(to, upright, []);
        to = Math.Round(to);
        bool stays = to >= 0 && to <= room && at.X >= RulerBar.Thick && at.Y >= RulerBar.Thick;
        _pulled = pulled with { Now = !stays ? null : pulled.Was is { } was ? was with { At = to } : new CanvasGuide(to, upright, GuideSet) };
        _label = null;
    }

    void DrawGuides()
    {
        foreach (var g in CanvasGuides.For(GuideSet)) if (_pulled is null || g != _pulled.Value.Was) Draw(g);
        if (_pulled is not { Now: { } now }) return;
        Draw(now);
        var at = ToView((now.At, now.At));
        Label($"{now.At:0}", now.IsUpright ? new(at.X + 24, 36) : new(44, at.Y - 14));

        void Draw(CanvasGuide g)
        {
            var line = ToView((g.At, g.At));
            Mark<Rectangle>("EditorUserGuideStyle", g.IsUpright ? line.X - 0.5 : 0, g.IsUpright ? 0 : line.Y - 0.5, g.IsUpright ? 1 : View.ActualWidth, g.IsUpright ? View.ActualHeight : 1);
        }
    }

    void DrawRulers()
    {
        bool on = CanvasGuides.IsOn && _following;
        TopRuler.Visibility = LeftRuler.Visibility = Ui.Vis(on);
        if (!on) return;
        var c = Corner;
        var span = Handles?.Outer;
        TopRuler.Show(c.X, _zoom, View.ActualWidth, span is { } a ? (Math.Round(a.X), Math.Round(a.Right)) : null);
        LeftRuler.Show(c.Y, _zoom, View.ActualHeight, span is { } b ? (Math.Round(b.Y), Math.Round(b.Bottom)) : null);
    }

    static InputSystemCursorShape CursorOf(bool upright) => upright ? InputSystemCursorShape.SizeWestEast : InputSystemCursorShape.SizeNorthSouth;

    /// <summary>Puts a guide through the middle of the selection, or of the frame when nothing is selected.</summary>
    internal void AddGuide(bool upright)
    {
        var box = Handles?.Outer ?? TurnedBox.Frame;
        double at = Math.Round(upright ? box.CenterX : box.CenterY);
        if (at >= 0 && at <= (upright ? 1920 : 1080) && !CanvasGuides.All.Contains(new(at, upright, GuideSet))) CanvasGuides.Put(null, new(at, upright, GuideSet));
    }

    internal void ClearGuides() => CanvasGuides.Clear(GuideSet);

    /// <summary>What is behind the objects; null when that is only the pattern of a clear background.</summary>
    internal Items<PlanItem>? Back => Behind?.Invoke(_builder) is { } back && !back.Equals(PlanBuilder.Empty()) ? back : null;

    // ---- Playing ----

    /// <summary>Something on the canvas changes as it goes live, so there is something to play.</summary>
    internal bool CanPlay => _following && ((Objects?.Any(o => o.IsOnCanvas && o.FollowsLive) ?? false) || Filters.Any(f => f.Values?.FollowsLive == true));

    /// <summary>Shows what happens as the picture goes live, from its start.</summary>
    internal void Play()
    {
        _builder.Since = FrameClock.Now;
        DrawPicture();
    }
}
