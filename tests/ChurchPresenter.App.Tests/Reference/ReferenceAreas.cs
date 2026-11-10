namespace ChurchPresenter.App.Tests.Reference;

/// <summary>
/// Trait categories aligned with the product specs.
/// Filter in Test Explorer: <c>Trait=ReferenceArea&amp;Value=ContentManagement</c>.
/// </summary>
public static class ReferenceAreas
{
    public const string TraitName = "ReferenceArea";

    /// <summary><c>spec/spec-architecture-content.md</c> — libraries, playlists, graph-safe mutations.</summary>
    public const string ContentManagement = "ContentManagement";

    /// <summary><c>spec/spec-architecture-runtime.md</c> — command bus, layer routing, live session.</summary>
    public const string LivePipeline = "LivePipeline";

    /// <summary><c>spec/spec-architecture-output.md</c> — Looks, clears, stage vs audience.</summary>
    public const string OutputRouting = "OutputRouting";

    /// <summary><c>spec/spec-architecture-file-access.md</c> — stamps, invalidation, relink.</summary>
    public const string CacheAndRecovery = "CacheAndRecovery";

    /// <summary><c>spec/spec-design-media-audio.md</c> — cues, playback, relink.</summary>
    public const string MediaCues = "MediaCues";

    /// <summary><c>spec/spec-design-stage-operator.md</c> — Show operator semantics.</summary>
    public const string ShowWorkflow = "ShowWorkflow";

    /// <summary>Scene compile, transparency preview, frame composition.</summary>
    public const string Rendering = "Rendering";

    public static IReadOnlyList<string> All { get; } =
    [
        ContentManagement,
        LivePipeline,
        OutputRouting,
        CacheAndRecovery,
        MediaCues,
        ShowWorkflow,
        Rendering,
    ];
}
