namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Stable compile-warning text for <see cref="SceneCompileDiagnostics"/> (REQ-OBJ-016, REQ-OBJ-030, SEC-OBJ-001).
/// Skeleton stub: the compiler does not emit these warnings yet (C200, C201, C202).
/// </summary>
public static class SceneCompileWarnings
{
    /// <summary>
    /// Warning for a shape type that is not in the closed shape list.
    /// Ensures: the text names the layer id and the shape type and says the shape paints as a rectangle.
    /// Ensures: the same inputs give the same text.
    /// </summary>
    public static string UnknownShapeType(string layerId, string shapeType) =>
        throw new NotImplementedException("Skeleton stub: unknown shape type warning (REQ-OBJ-030).");

    /// <summary>
    /// Warning for a blend mode that is not in <see cref="BlendModeKind"/>.
    /// Ensures: the text names the layer id and the blend mode and says the layer paints Normal.
    /// Ensures: the same inputs give the same text.
    /// </summary>
    public static string UnknownBlendMode(string layerId, string blendMode) =>
        throw new NotImplementedException("Skeleton stub: unknown blend mode warning (REQ-OBJ-016).");

    /// <summary>
    /// Warning for an objectRef fill whose resolution path comes back to an id already on the path.
    /// Ensures: the text names the layer id and the object id and says the link is off and the fill is solid.
    /// Ensures: the same inputs give the same text.
    /// </summary>
    public static string ObjectRefCycle(string layerId, string objectId) =>
        throw new NotImplementedException("Skeleton stub: objectRef cycle warning (SEC-OBJ-001).");
}
