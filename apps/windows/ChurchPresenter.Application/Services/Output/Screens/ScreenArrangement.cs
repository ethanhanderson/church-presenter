using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Services.Output.Screens;

/// <summary>Portable arrangement of one configured screen over its monitor slots.</summary>
public enum ScreenArrangementType
{
    /// <summary>One slot, one monitor.</summary>
    Single,

    /// <summary>The same surface on up to <see cref="ScreenArrangement.MaxMirrorSlots"/> monitors.</summary>
    Mirror,

    /// <summary>One surface cut into a grid of monitors.</summary>
    Grouped,

    /// <summary>One surface over overlapping projectors with a fade on each seam.</summary>
    EdgeBlend,
}

/// <summary>
/// Arrangement of one configured screen (I149).
/// Maps to the portable <c>LogicalScreenDefinition.Arrangement/Rows/Columns/EdgeBlendOverlapPx</c> fields.
/// </summary>
/// <param name="Type">Arrangement type.</param>
/// <param name="Rows">Grid rows: 1..4 for Grouped, 1 otherwise.</param>
/// <param name="Columns">Grid columns: 1..4 for Grouped and EdgeBlend, 1 otherwise.</param>
/// <param name="OverlapPx">Edge-blend overlap in pixels: 0 unless EdgeBlend.</param>
public sealed record ScreenArrangement(ScreenArrangementType Type, int Rows = 1, int Columns = 1, int OverlapPx = 0)
{
    /// <summary>Highest mirror slot count.</summary>
    public const int MaxMirrorSlots = 8;

    /// <summary>Largest row or column count.</summary>
    public const int MaxGridDimension = 4;

    /// <summary>The Single arrangement.</summary>
    public static ScreenArrangement Single { get; } = new(ScreenArrangementType.Single);

    /// <summary>Number of slots the arrangement has.</summary>
    /// <remarks>
    /// Ensures: Single is 1; Mirror is <see cref="MaxMirrorSlots"/> (the UI shows assigned slots plus one free slot);
    /// Grouped is Rows * Columns; EdgeBlend is Columns. Never less than 1.
    /// </remarks>
    public int SlotCount => Type switch
    {
        ScreenArrangementType.Mirror => MaxMirrorSlots,
        ScreenArrangementType.Grouped => Math.Max(1, Rows) * Math.Max(1, Columns),
        ScreenArrangementType.EdgeBlend => Math.Max(1, Columns),
        _ => 1,
    };

    /// <summary>Checks the arrangement against the screen kind.</summary>
    /// <remarks>
    /// Ensures: returns operator-facing error text, or null when valid. A Stage screen allows Single and Mirror only;
    /// Rows and Columns are 1..<see cref="MaxGridDimension"/>; overlap is 0..50% of <paramref name="cellWidth"/>.
    /// </remarks>
    public string? Validate(OutputScreenKind kind, int cellWidth)
    {
        if (kind == OutputScreenKind.Stage && Type is ScreenArrangementType.Grouped or ScreenArrangementType.EdgeBlend)
            return "A stage screen can be Single or Mirror only.";

        return ValidateGrid() ?? ValidateOverlap(cellWidth);
    }

    /// <summary>Canvas size of the whole screen surface for one output cell size.</summary>
    /// <remarks>
    /// Ensures: Grouped is Columns*W by Rows*H; EdgeBlend is Columns*W - (Columns-1)*OverlapPx by H; otherwise W by H.
    /// </remarks>
    public PixelSize CanvasSize(int cellWidth, int cellHeight)
    {
        int columns = Math.Max(1, Columns);
        return Type switch
        {
            ScreenArrangementType.Grouped => new PixelSize(columns * cellWidth, Math.Max(1, Rows) * cellHeight),
            ScreenArrangementType.EdgeBlend => new PixelSize(columns * cellWidth - (columns - 1) * OverlapPx, cellHeight),
            _ => new PixelSize(cellWidth, cellHeight),
        };
    }

    private string? ValidateGrid()
    {
        if (Rows is < 1 or > MaxGridDimension)
            return $"Rows must be 1 to {MaxGridDimension}.";
        if (Columns is < 1 or > MaxGridDimension)
            return $"Columns must be 1 to {MaxGridDimension}.";
        if (Rows > 1 && Type != ScreenArrangementType.Grouped)
            return "Only a grouped screen can have more than one row.";
        if (Columns > 1 && Type is ScreenArrangementType.Single or ScreenArrangementType.Mirror)
            return "Only a grouped or edge-blend screen can have more than one column.";
        return null;
    }

    private string? ValidateOverlap(int cellWidth)
    {
        if (Type != ScreenArrangementType.EdgeBlend)
            return OverlapPx == 0 ? null : "Only an edge-blend screen can have an overlap.";
        if (OverlapPx < 0 || OverlapPx * 2L > cellWidth)
            return "The overlap must be 0 to 50% of the output width.";
        return null;
    }
}
