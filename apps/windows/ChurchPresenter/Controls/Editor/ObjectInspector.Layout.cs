using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls.Editor;

// How a group puts its objects, and the side that an object holds to on a screen with another shape.
public sealed partial class ObjectInspector
{
    /// <summary>Where an object goes on a wider screen when nobody chose a side: Middle, or Usual for the side of a prop. Null when that cannot be chosen.</summary>
    internal HoldTo? Side
    {
        get;
        set
        {
            field = value;
            bool prop = value == HoldTo.Usual;
            _sides = prop ? [HoldTo.Usual, HoldTo.Start, HoldTo.Middle, HoldTo.End, HoldTo.Both] : [HoldTo.Usual, HoldTo.Start, HoldTo.End, HoldTo.Both];
            InsHoldX.ItemsSource = prop ? new[] { "As the prop", "Left", "Middle", "Right", "Left and right" } : ["Middle", "Left", "Right", "Left and right"];
            InsHoldY.ItemsSource = prop ? new[] { "As the prop", "Top", "Middle", "Bottom", "Top and bottom" } : ["Middle", "Top", "Bottom", "Top and bottom"];
        }
    }

    /// <summary>The values of the choices in InsHoldX and InsHoldY, in their order.</summary>
    HoldTo[] _sides = [];

    static bool IsGroup(CanvasObject o) => o.Kind == CanvasKind.Group;
    bool HasStack(CanvasObject o) => Unit(o) && IsGroup(o);
    bool Stacks(CanvasObject o) => HasStack(o) && o.Stack != StackWay.None;

    /// <summary>In a group, only one that gets larger with the screen has sides to hold to.</summary>
    bool HasSide(CanvasObject o) => Side is not null && Unit(o) && (Selection?.Tree.Parent(o) is not { } g || g.HoldX == HoldTo.Both || g.HoldY == HoldTo.Both);

    void MakeLayoutTable()
    {
        Group(InsStack, "stack", "Change stack", HasStack, o => (o.Stack, o.Gap), v => (int)v.Stack, (o, was, v) => ((StackWay)v, was.Stack == StackWay.None && v > 0 ? Selection!.Tree.GapOf(o, (StackWay)v) : was.Gap), (o, v) => { Selection!.Tree.Turn(o, v.Stack); o.Gap = v.Gap; });
        Number(InsStackGap, "stack gap", "Change gap", Stacks, o => o.Gap, (o, v) => o.Gap = v);
        Group(InsStackAlign, "stack align", "Change alignment", Stacks, o => (int)o.StackAlign, (o, v) => o.StackAlign = (StackAlign)v);
        Pick(InsHoldX, "hold x", "Change side", HasSide, o => Math.Max(0, Array.IndexOf(_sides, o.HoldX)), (o, v) => o.HoldX = _sides[v]);
        Pick(InsHoldY, "hold y", "Change side", HasSide, o => Math.Max(0, Array.IndexOf(_sides, o.HoldY)), (o, v) => o.HoldY = _sides[v]);
    }

    void ShowLayout()
    {
        bool stack = _shown.Exists(HasStack), side = _shown.Exists(HasSide);
        LayoutSection.Visibility = Ui.Vis(stack || side);
        StackFields.Visibility = Ui.Vis(stack);
        StackDetails.Visibility = Ui.Vis(_shown.Exists(Stacks));
        SideFields.Visibility = Ui.Vis(side);
        // A column has a left and a right where a row has a top and a bottom.
        bool column = _shown.Exists(o => Stacks(o) && o.Stack == StackWay.Column);
        foreach (var icon in InsStackAlign.Children.OfType<ToggleButton>().Select(b => b.Content).OfType<PathIcon>()) (icon.CenterPoint, icon.Rotation) = (new(8, 8, 0), column ? -90 : 0);
        Grid.SetColumn(InsRadius, InsRotation.Visibility == Visibility.Visible ? 1 : 0);
    }
}
