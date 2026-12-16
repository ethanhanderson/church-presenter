namespace ChurchPresenter.App.Tests.Reference;

/// <summary>
/// Trait categories aligned with the product specs.
/// Filter in Test Explorer: <c>Trait=ReferenceArea&amp;Value=ContentManagement</c>.
/// </summary>
public static class ReferenceAreas
{
    public const string TraitName = "ReferenceArea";

    /// <summary>the content area of <c>REPO_MAP.md</c> — libraries, playlists, graph-safe mutations.</summary>
    public const string ContentManagement = "ContentManagement";

    /// <summary>the runtime area of <c>REPO_MAP.md</c> — command bus, layer routing, live session.</summary>
    public const string LivePipeline = "LivePipeline";

    /// <summary>the output part of the runtime area in <c>REPO_MAP.md</c> — Looks, clears, stage vs audience.</summary>
    public const string OutputRouting = "OutputRouting";

    /// <summary>the content area of <c>REPO_MAP.md</c> — stamps, invalidation, relink.</summary>
    public const string CacheAndRecovery = "CacheAndRecovery";

    /// <summary>the media area of <c>REPO_MAP.md</c> — cues, playback, relink.</summary>
    public const string MediaCues = "MediaCues";

    /// <summary>the Show operator area of <c>REPO_MAP.md</c> — Show operator semantics.</summary>
    public const string ShowWorkflow = "ShowWorkflow";

    /// <summary>Scene compile, transparency preview, frame composition.</summary>
    public const string Rendering = "Rendering";
}
