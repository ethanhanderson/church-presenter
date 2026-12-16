namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Look variant scenes for one slide without a copy of the document (REQ-OBJ-006, Look variant edge case).
/// Skeleton stub (C210). Today callers compile one scene for each <see cref="SceneCompileRequest.ThemeVariantId"/>.
/// </summary>
/// <param name="Base">Scene for the request with no theme variant.</param>
/// <param name="ByVariantId">Scene for each requested variant id (case-insensitive keys).</param>
public sealed record SlideSceneVariants(SlideScene Base, IReadOnlyDictionary<string, SlideScene> ByVariantId);

/// <summary>Builds <see cref="SlideSceneVariants"/> through the one scene compiler (I30). Skeleton stub (C210).</summary>
public static class SlideSceneVariantCompiler
{
    /// <summary>
    /// Requires: the compiler and the request are non-null; variant ids are non-blank and distinct.
    /// Ensures: one compile for the base and one for each variant id; the document is never copied or changed.
    /// Ensures: each variant scene has its own <c>Version</c>, so static-batch caches key by variant.
    /// Ensures: media ids do not change between variants, so an unchanged media id keeps the same live player (I44).
    /// </summary>
    public static SlideSceneVariants Compile(
        ISlideSceneCompiler compiler,
        SceneCompileRequest request,
        IReadOnlyList<string> variantIds) =>
        throw new NotImplementedException("Skeleton stub: Look variant scenes (REQ-OBJ-006).");
}
