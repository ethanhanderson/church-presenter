namespace ChurchPresenter.Backend.Output;

/// <summary>
/// How one logical screen maps to its endpoints (skeleton stub, REQ-OUT-004, REQ-OUT-020..023).
/// Target field <c>OutputScreen.ScreenType</c> (see CAVEATS C116).
/// </summary>
public enum OutputScreenType
{
    /// <summary>One render to one endpoint.</summary>
    Single,

    /// <summary>One render, the same composed frame on many endpoints; the leftmost endpoint is primary.</summary>
    Mirror,

    /// <summary>One logical screen split over a grid of endpoints; one Look column.</summary>
    Grouped,

    /// <summary>One logical screen over overlapping projectors with a blend; one Look column.</summary>
    EdgeBlend,
}

/// <summary>
/// Grid layout of a <see cref="OutputScreenType.Grouped"/> screen (skeleton stub).
/// Requires: <c>Rows</c> and <c>Columns</c> &gt; 0; each cell is inside the grid; each endpoint id appears once.
/// </summary>
/// <param name="Rows">Row count.</param>
/// <param name="Columns">Column count.</param>
/// <param name="BezelPx">Bezel compensation in pixels.</param>
/// <param name="Cells">Endpoint placement.</param>
public sealed record ScreenGridSpec(int Rows, int Columns, int BezelPx, IReadOnlyList<ScreenGridCell> Cells);

/// <summary>One endpoint cell in a grouped screen grid.</summary>
/// <param name="EndpointId">Mapped endpoint id.</param>
/// <param name="Row">Zero-based row.</param>
/// <param name="Column">Zero-based column.</param>
public sealed record ScreenGridCell(string EndpointId, int Row, int Column);

/// <summary>Blend curve for an edge-blend overlap.</summary>
public enum EdgeBlendMode
{
    /// <summary>Linear ramp.</summary>
    Linear,

    /// <summary>Cubic ramp.</summary>
    Cubic,

    /// <summary>Quadratic ramp.</summary>
    Quadratic,
}

/// <summary>
/// Edge-blend calibration for an <see cref="OutputScreenType.EdgeBlend"/> screen (skeleton stub, REQ-OUT-023).
/// Calibration is operator-owned; photometric quality is not guaranteed.
/// Requires: <c>OverlapPx</c> &gt;= 0; <c>Intensity</c> and <c>BlackLevel</c> in 0..1.
/// </summary>
/// <param name="OverlapPx">Overlap width in pixels.</param>
/// <param name="Mode">Blend curve.</param>
/// <param name="Radius">Curve radius.</param>
/// <param name="Intensity">Blend intensity.</param>
/// <param name="BlackLevel">Black-level lift.</param>
public sealed record EdgeBlendSpec(int OverlapPx, EdgeBlendMode Mode, double Radius, double Intensity, double BlackLevel)
{
    /// <summary>Column count of the screen; 0 when unknown (the viewport is then the whole surface).</summary>
    public int Columns { get; init; }

    /// <summary>Width in pixels of one output cell; 0 when unknown.</summary>
    public int CellWidth { get; init; }
}
