using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Services.Output.Screens;

/// <summary>
/// The part of one screen surface that one output window shows, and the fades on its edges (I151).
/// </summary>
/// <param name="X">Source rectangle left, 0..1 of the screen canvas.</param>
/// <param name="Y">Source rectangle top, 0..1 of the screen canvas.</param>
/// <param name="Width">Source rectangle width, 0..1 of the screen canvas.</param>
/// <param name="Height">Source rectangle height, 0..1 of the screen canvas.</param>
/// <param name="BlendLeft">Left fade width, 0..1 of the cell; 0 for no fade.</param>
/// <param name="BlendRight">Right fade width, 0..1 of the cell; 0 for no fade.</param>
public sealed record ScreenViewport(double X, double Y, double Width, double Height, double BlendLeft = 0, double BlendRight = 0)
{
    /// <summary>The whole surface with no fade.</summary>
    public static ScreenViewport Full { get; } = new(0, 0, 1, 1);
}

/// <summary>Computes the viewport of one slot (I151).</summary>
public static class ScreenViewportCalculator
{
    /// <summary>Computes the viewport of a slot of a screen.</summary>
    /// <remarks>
    /// Requires: <c>slot</c> is in 0..SlotCount-1 of the screen arrangement.
    /// Ensures: Single and Mirror return <see cref="ScreenViewport.Full"/> with no fade; Grouped returns the grid cell
    /// (row-major slots); EdgeBlend returns the column that overlaps its neighbours by OverlapPx, with a fade only on inner edges.
    /// A Grouped screen without <c>Grid</c>, or an EdgeBlend screen whose spec has no <c>Columns</c> and <c>CellWidth</c>, returns Full.
    /// </remarks>
    public static ScreenViewport Compute(OutputScreen screen, int slot)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentOutOfRangeException.ThrowIfNegative(slot);

        return screen.ScreenType switch
        {
            OutputScreenType.Grouped when screen.Grid is { } grid => ComputeGrid(grid, slot),
            OutputScreenType.EdgeBlend when screen.EdgeBlend is { Columns: > 0, CellWidth: > 0 } blend => ComputeEdgeBlend(blend, slot),
            _ => ScreenViewport.Full,
        };
    }

    /// <summary>Canvas size of a screen arrangement.</summary>
    /// <remarks>Ensures: same result as <see cref="ScreenArrangement.CanvasSize"/>.</remarks>
    public static PixelSize CanvasSize(ScreenArrangement arrangement, int cellWidth, int cellHeight)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        return arrangement.CanvasSize(cellWidth, cellHeight);
    }

    private static ScreenViewport ComputeGrid(ScreenGridSpec grid, int slot)
    {
        int rows = Math.Max(1, grid.Rows);
        int columns = Math.Max(1, grid.Columns);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, rows * columns);
        return new ScreenViewport((double)(slot % columns) / columns, (double)(slot / columns) / rows, 1.0 / columns, 1.0 / rows);
    }

    private static ScreenViewport ComputeEdgeBlend(EdgeBlendSpec blend, int slot)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, blend.Columns);
        double cell = blend.CellWidth;
        double canvas = (blend.Columns * cell) - ((blend.Columns - 1) * blend.OverlapPx);
        double fade = blend.OverlapPx / cell;
        return new ScreenViewport(
            slot * (cell - blend.OverlapPx) / canvas,
            0,
            cell / canvas,
            1,
            slot > 0 ? fade : 0,
            slot < blend.Columns - 1 ? fade : 0);
    }
}
