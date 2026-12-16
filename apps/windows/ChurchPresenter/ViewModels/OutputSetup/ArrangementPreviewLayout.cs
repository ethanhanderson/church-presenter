#nullable enable

using ChurchPresenter.Services.Output.Screens;

namespace ChurchPresenter.ViewModels;

/// <summary>Tiles of one screen preview and the aspect ratio of the area that they fill.</summary>
/// <param name="Aspect">Width divided by height of the preview area.</param>
/// <param name="Tiles">One tile per drawn slot.</param>
public sealed record ArrangementPreviewLayoutResult(double Aspect, IReadOnlyList<ArrangementPreviewTile> Tiles);

/// <summary>Lays out the audience view of a screen: how its monitors sit next to each other for the audience, not on the desk.</summary>
public static class ArrangementPreviewLayout
{
    private const double MirrorGapRatio = 0.08;

    /// <summary>Builds the preview of a screen.</summary>
    /// <remarks>Ensures: every tile is inside 0..1 of the preview area; edge-blend tiles overlap and carry blend zones on inner edges only.</remarks>
    public static ArrangementPreviewLayoutResult Build(ConfiguredScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        double cw = Math.Max(1, screen.CellWidth);
        double ch = Math.Max(1, screen.CellHeight);
        return screen.Arrangement.Type switch
        {
            ScreenArrangementType.Mirror => BuildMirror(screen, cw, ch),
            ScreenArrangementType.Grouped => BuildGrouped(screen, cw, ch),
            ScreenArrangementType.EdgeBlend => BuildEdgeBlend(screen, cw, ch),
            _ => new ArrangementPreviewLayoutResult(cw / ch, [Tile(screen, 0, 0, 0, 1, 1, [])]),
        };
    }

    private static ArrangementPreviewLayoutResult BuildMirror(ConfiguredScreen screen, double cw, double ch)
    {
        List<int> slots = screen.Slots.Where(s => s.DisplayKey is not null).Select(s => s.Slot).ToList();
        if (slots.Count == 0)
            slots.Add(0);

        double gap = cw * MirrorGapRatio;
        double total = (slots.Count * cw) + ((slots.Count - 1) * gap);
        var tiles = new List<ArrangementPreviewTile>();
        for (int i = 0; i < slots.Count; i++)
            tiles.Add(Tile(screen, slots[i], i * (cw + gap) / total, 0, cw / total, 1, []));

        return new ArrangementPreviewLayoutResult(total / ch, tiles);
    }

    private static ArrangementPreviewLayoutResult BuildGrouped(ConfiguredScreen screen, double cw, double ch)
    {
        int rows = Math.Max(1, screen.Arrangement.Rows);
        int cols = Math.Max(1, screen.Arrangement.Columns);
        var tiles = new List<ArrangementPreviewTile>();
        for (int slot = 0; slot < rows * cols; slot++)
            tiles.Add(Tile(screen, slot, (double)(slot % cols) / cols, (double)(slot / cols) / rows, 1.0 / cols, 1.0 / rows, []));

        return new ArrangementPreviewLayoutResult(cols * cw / (rows * ch), tiles);
    }

    private static ArrangementPreviewLayoutResult BuildEdgeBlend(ConfiguredScreen screen, double cw, double ch)
    {
        int cols = Math.Max(1, screen.Arrangement.Columns);
        double overlap = Math.Clamp(screen.Arrangement.OverlapPx, 0, cw / 2);
        double canvas = (cols * cw) - ((cols - 1) * overlap);
        double fade = overlap / cw;
        var tiles = new List<ArrangementPreviewTile>();
        for (int slot = 0; slot < cols; slot++)
        {
            var zones = new List<PreviewBlendZone>();
            if (fade > 0 && slot > 0)
                zones.Add(new PreviewBlendZone(0, fade));
            if (fade > 0 && slot < cols - 1)
                zones.Add(new PreviewBlendZone(1 - fade, fade));

            tiles.Add(Tile(screen, slot, slot * (cw - overlap) / canvas, 0, cw / canvas, 1, zones));
        }

        return new ArrangementPreviewLayoutResult(canvas / ch, tiles);
    }

    private static ArrangementPreviewTile Tile(
        ConfiguredScreen screen, int slot, double x, double y, double w, double h, IReadOnlyList<PreviewBlendZone> zones)
    {
        ScreenSlotAssignment? assignment = screen.Slots.FirstOrDefault(s => s.Slot == slot);
        string name = assignment?.DisplayKey is null ? string.Empty : assignment.DisplayName;
        if (assignment?.DisplayKey is not null && string.IsNullOrWhiteSpace(name))
            name = "Display";

        return new ArrangementPreviewTile(slot, x, y, w, h, name, zones);
    }

    /// <summary>True when two tile lists draw the same picture.</summary>
    public static bool SameTiles(IReadOnlyList<ArrangementPreviewTile> a, IReadOnlyList<ArrangementPreviewTile> b) =>
        a.Count == b.Count && a.Zip(b).All(pair =>
            pair.First with { BlendZones = [] } == pair.Second with { BlendZones = [] }
            && pair.First.BlendZones.SequenceEqual(pair.Second.BlendZones));
}
