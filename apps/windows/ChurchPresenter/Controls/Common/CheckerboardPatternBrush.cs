using System.Runtime.InteropServices.WindowsRuntime;

using ChurchPresenter.Backend.Rendering;

using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>
/// Checkerboard for transparent slide previews. Cell size is specified in WinUI logical pixels (DIPs).
/// <see cref="WriteableBitmap"/> tiles are DIP-sized so Editor and thumbnail hosts share the same
/// on-screen cell size (<see cref="LogicalCellSize"/> DIPs) after parent Viewbox scale.
/// </summary>
public static class CheckerboardPatternBrush
{
    /// <summary>Canonical tile size in logical pixels (DIPs) for every transparency grid.</summary>
    public const int LogicalCellSize = 8;

    /// <summary>Fallback cell size when no scale is supplied (logical px).</summary>
    public const int DefaultCellSize = LogicalCellSize;

    /// <summary>Legacy tile-count hint for callers that have not switched to logical cell size.</summary>
    public const int ThumbnailTileCount = 32;

    /// <summary>Legacy tile-count hint for editor surfaces.</summary>
    public const int EditorTileCount = 40;

    /// <summary>Legacy tile-count hint for generic preview surfaces.</summary>
    public const int PreviewTileCount = 36;

    /// <summary>
    /// Physical pixel cell size for a surface rasterized at <paramref name="rasterizationScale"/>
    /// with optional supersampling. Resulting tiles display at <see cref="LogicalCellSize"/> DIPs.
    /// </summary>
    public static int ResolvePixelCellSize(double rasterizationScale, int supersampleFactor = 1)
    {
        double scale = Math.Max(1e-3, rasterizationScale) * Math.Max(1, supersampleFactor);
        return Math.Clamp((int)Math.Round(LogicalCellSize * scale, MidpointRounding.AwayFromZero), 2, 256);
    }

    /// <summary>
    /// Creates an <see cref="ImageBrush"/> covering <paramref name="dipWidth"/> × <paramref name="dipHeight"/>
    /// so tiles stay <see cref="LogicalCellSize"/> DIPs on screen.
    /// </summary>
    public static ImageBrush CreateLogicalBrush(
        double dipWidth,
        double dipHeight,
        double rasterizationScale,
        bool isDarkTheme = false)
    {
        ResolveCellRgb(
            isDarkTheme,
            out byte rLight,
            out byte gLight,
            out byte bLight,
            out byte rDark,
            out byte gDark,
            out byte bDark);
        return CreateLogicalBrush(
            dipWidth,
            dipHeight,
            rasterizationScale,
            Color.FromArgb(255, rDark, gDark, bDark),
            Color.FromArgb(255, rLight, gLight, bLight));
    }

    /// <summary>
    /// Creates an <see cref="ImageBrush"/> covering <paramref name="dipWidth"/> × <paramref name="dipHeight"/>
    /// so tiles stay <see cref="LogicalCellSize"/> DIPs on screen. <see cref="WriteableBitmap"/> pixels
    /// are DIPs (not physical pixels); do not multiply the bitmap or cell size by rasterization scale
    /// or the pattern inflates on high-DPI displays relative to the Editor composition grid.
    /// <paramref name="visualScale"/> is layout-to-root scale (parent Viewbox) so local cells
    /// compensate when the host is scaled.
    /// </summary>
    public static ImageBrush CreateLogicalBrush(
        double dipWidth,
        double dipHeight,
        double rasterizationScale,
        Color patternCell,
        Color alternateCell,
        double visualScale = 1.0)
    {
        _ = rasterizationScale;
        int pixelWidth = Math.Max(1, (int)Math.Round(dipWidth, MidpointRounding.AwayFromZero));
        int pixelHeight = Math.Max(1, (int)Math.Round(dipHeight, MidpointRounding.AwayFromZero));
        int cellSize = LastMileRasterBudget.ResolveHostPaperCellDip(LogicalCellSize, visualScale);
        return CreateBrush(pixelWidth, pixelHeight, cellSize, patternCell, alternateCell);
    }

    /// <summary>
    /// Light and dark cell RGB for the transparency grid. Dark-theme cells stay in the dark-grey
    /// range so the artboard sits just above LayerFill (~#202020–#2C2C2C) without lifting into
    /// mid-grey. Light-theme cells use white plus a stronger cool grey so the pattern reads in
    /// front of LayerFill (~#F3F3F3).
    /// </summary>
    public static void ResolveCellRgb(
        bool isDarkTheme,
        out byte rLight,
        out byte gLight,
        out byte bLight,
        out byte rDark,
        out byte gDark,
        out byte bDark)
    {
        if (isDarkTheme)
        {
            rLight = 0x3C;
            gLight = 0x43;
            bLight = 0x50;
            rDark = 0x2A;
            gDark = 0x2E;
            bDark = 0x36;
        }
        else
        {
            rLight = 0xFF;
            gLight = 0xFF;
            bLight = 0xFF;
            rDark = 0xC2;
            gDark = 0xC7;
            bDark = 0xD0;
        }
    }

    /// <summary>
    /// Creates an <see cref="ImageBrush"/> sized exactly to <paramref name="pixelWidth"/> × <paramref name="pixelHeight"/>.
    /// Light theme: white / cool grey. Dark theme: dark blue-grey pair just above the canvas.
    /// </summary>
    public static ImageBrush CreateBrush(int pixelWidth, int pixelHeight, int cellSize = DefaultCellSize, bool isDarkTheme = false)
    {
        ResolveCellRgb(
            isDarkTheme,
            out byte rLight,
            out byte gLight,
            out byte bLight,
            out byte rDark,
            out byte gDark,
            out byte bDark);
        return CreateBrush(
            pixelWidth,
            pixelHeight,
            cellSize,
            Color.FromArgb(255, rDark, gDark, bDark),
            Color.FromArgb(255, rLight, gLight, bLight));
    }

    /// <summary>
    /// Creates an <see cref="ImageBrush"/> sized exactly to <paramref name="pixelWidth"/> × <paramref name="pixelHeight"/>.
    /// Even cells use <paramref name="patternCell"/>; odd cells use <paramref name="alternateCell"/>.
    /// </summary>
    public static ImageBrush CreateBrush(
        int pixelWidth,
        int pixelHeight,
        int cellSize,
        Color patternCell,
        Color alternateCell)
    {
        pixelWidth = Math.Clamp(pixelWidth, 1, 8192);
        pixelHeight = Math.Clamp(pixelHeight, 1, 8192);
        cellSize = Math.Clamp(cellSize, 2, 256);

        var w = pixelWidth;
        var h = pixelHeight;
        var wb = new WriteableBitmap(w, h);
        var bytes = new byte[w * h * 4];

        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                bool evenCell = (((x / cellSize) + (y / cellSize)) & 1) == 0;
                WritePremultipliedBgra(bytes, i, evenCell ? patternCell : alternateCell);
            }
        }

        using (var stream = wb.PixelBuffer.AsStream())
            stream.Write(bytes, 0, bytes.Length);

        return new ImageBrush
        {
            ImageSource = wb,
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
        };
    }

    private static void WritePremultipliedBgra(byte[] bytes, int index, Color color)
    {
        byte a = color.A;
        if (a == 0)
        {
            bytes[index] = 0;
            bytes[index + 1] = 0;
            bytes[index + 2] = 0;
            bytes[index + 3] = 0;
            return;
        }

        bytes[index] = (byte)(color.B * a / 255);
        bytes[index + 1] = (byte)(color.G * a / 255);
        bytes[index + 2] = (byte)(color.R * a / 255);
        bytes[index + 3] = a;
    }
}
