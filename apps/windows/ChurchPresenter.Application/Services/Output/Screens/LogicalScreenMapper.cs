using ChurchPresenter.Backend.Output;
using ChurchPresenter.Models.Settings;

namespace ChurchPresenter.Services.Output.Screens;

/// <summary>Maps the portable <see cref="LogicalScreenDefinition"/> to the typed arrangement and back.</summary>
internal static class LogicalScreenMapper
{
    public static bool TryReadKind(LogicalScreenDefinition definition, out OutputScreenKind kind)
    {
        kind = OutputScreenKind.Audience;
        if (string.Equals(definition.Kind, "audience", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!string.Equals(definition.Kind, "stage", StringComparison.OrdinalIgnoreCase))
            return false;

        kind = OutputScreenKind.Stage;
        return true;
    }

    public static string WriteKind(OutputScreenKind kind) => kind == OutputScreenKind.Stage ? "stage" : "audience";

    /// <summary>Reads the arrangement; an unknown or invalid stored value loads as Single.</summary>
    public static ScreenArrangement ReadArrangement(LogicalScreenDefinition definition, OutputScreenKind kind)
    {
        int rows = Math.Clamp(definition.Rows, 1, ScreenArrangement.MaxGridDimension);
        int columns = Math.Clamp(definition.Columns, 1, ScreenArrangement.MaxGridDimension);
        ScreenArrangement arrangement = definition.Arrangement?.Trim().ToLowerInvariant() switch
        {
            "mirror" => new ScreenArrangement(ScreenArrangementType.Mirror),
            "grouped" => new ScreenArrangement(ScreenArrangementType.Grouped, rows, columns),
            "edgeblend" => new ScreenArrangement(ScreenArrangementType.EdgeBlend, 1, columns, Math.Max(0, definition.EdgeBlendOverlapPx)),
            _ => ScreenArrangement.Single,
        };

        int cellWidth = Math.Max(1, definition.Width);
        return arrangement.Validate(kind, cellWidth) is null ? arrangement : ScreenArrangement.Single;
    }

    public static void WriteArrangement(LogicalScreenDefinition definition, ScreenArrangement arrangement)
    {
        definition.Arrangement = arrangement.Type switch
        {
            ScreenArrangementType.Mirror => "mirror",
            ScreenArrangementType.Grouped => "grouped",
            ScreenArrangementType.EdgeBlend => "edgeBlend",
            _ => "single",
        };
        definition.Rows = arrangement.Rows;
        definition.Columns = arrangement.Columns;
        definition.EdgeBlendOverlapPx = arrangement.OverlapPx;
    }
}
