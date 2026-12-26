using System.Collections.ObjectModel;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// A mask: objects on a canvas of 1920×1080 that say which part of a layer shows. The layer shows where the objects are, and as
/// strongly as they are. A layer set chooses the mask of each layer. The mask goes over the whole layer, so it moves and changes its
/// size with it, and it is pulled when the layer has another shape.
/// </summary>
public sealed class Mask : Observable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "";
    bool _inverted;
    public string Name { get => _name; set => Set(ref _name, value); }
    /// <summary>The objects are holes: the layer shows where they are not.</summary>
    [SkipUsual(false)] public bool Inverted { get => _inverted; set => Set(ref _inverted, value); }
    /// <summary>The bottom one first. Only how solid they are counts, and not their colors.</summary>
    [Stored] public ObservableCollection<CanvasObject> Objects { get; } = [];
    public string Meta => $"{(Inverted ? "Hides" : "Shows")} {(Objects.Count == 1 ? Objects[0].Name.ToLowerInvariant() : $"{Objects.Count} objects")}";
    public override string ToString() => Name;

    /// <summary>A new mask shows the middle of a layer, with a shape that the user can change.</summary>
    public static Mask Blank() => new() { Name = Library.FreeName("New mask", MaskCatalog.All.Select(m => m.Name)), Objects = { Area("Box", ShapeForm.Box, 240, 135, 1440, 810) } };

    public static CanvasObject Area(string name, ShapeForm form, double x, double y, double w, double h) => new()
    {
        Kind = CanvasKind.Shape, Name = name, Form = form, X = x, Y = y, W = w, H = h, Fill = Color.FromArgb(255, 255, 255, 255), Shadow = false,
    };
}

/// <summary>The masks of the open library.</summary>
public static class MaskCatalog
{
    public static List<Mask> All { get; } = [];
    /// <summary>The masks of a new library: a round camera picture, and one with round corners.</summary>
    public static List<Mask> Samples() =>
    [
        new() { Name = "Circle", Objects = { Mask.Area("Circle", ShapeForm.Ellipse, 420, 0, 1080, 1080) } },
        new() { Name = "Round corners", Objects = { Rounded() } },
    ];
    static CanvasObject Rounded() { var box = Mask.Area("Box", ShapeForm.Box, 0, 0, 1920, 1080); box.CornerRadius = 64; return box; }
    public static Mask? Find(string name) => name.Length == 0 ? null : All.Find(m => m.Name == name);
}
