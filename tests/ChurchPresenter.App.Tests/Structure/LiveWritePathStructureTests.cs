using ChurchPresenter.App.Tests.Reference;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// I9: one live write path (the Application and Cloud sources are scanned; Cloud has no pipeline owner). Only the pipeline (<c>Backend/Pipeline/**</c>) and its owner <c>CuePipelineRuntime</c>
/// call the layer-slot mutators or create a <c>LayerSlot</c>; host pages, views, view models, and controls never
/// reference the runtime, the router, or the executor (this widens I3 from the sidebar to the whole host UI).
/// </summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class LiveWritePathStructureTests
{
    private const string ApplicationRoot = "apps/windows/ChurchPresenter.Application/";
    private const string HostRoot = "apps/windows/ChurchPresenter/";
    private const string CloudRoot = "apps/windows/ChurchPresenter.Cloud/";

    /// <summary>Members that change a live layer slot (<c>ILayerRouter</c> mutators and <c>CuePipelineRuntime.ReplaceLayerPayloadAsync</c>).</summary>
    private static readonly HashSet<string> SlotMutators = new(StringComparer.Ordinal)
    {
        "ReplaceLayerPayloadAsync", "ReplaceLayerPayload", "ApplyPreparedCue", "ReleaseClearedLayers", "ApplyNextBuild",
        "TickSlidePayloads", "ClearLayers", "ClearGroup",
    };

    /// <summary>
    /// <c>LiveCommandExecutor.ClearLayers(...)</c> and <c>.ClearGroup(...)</c> are static factories that build a
    /// <c>LiveCommand</c> (intent), not slot writes, so a call on this receiver is allowed.
    /// </summary>
    private const string CommandFactoryReceiver = "LiveCommandExecutor";

    private static readonly string[] HostUiFolders = { "Features/", "Views/", "ViewModels/", "Controls/" };

    private static readonly HashSet<string> HostForbiddenTypes = new(StringComparer.Ordinal)
    {
        "CuePipelineRuntime", "LayerRouter", "ILayerRouter", "LiveCommandExecutor", "ILiveCommandExecutor",
    };

    [TestMethod]
    public void I9_only_the_pipeline_writes_live_layer_slots_and_host_ui_never_reaches_the_runtime()
    {
        var files = StructureSources.EnumerateAppSources(".cs");
        Assert.IsNotEmpty(files);

        var violations = files
            .SelectMany(file => FindViolations(StructureSources.Relative(file), File.ReadAllText(file)))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.IsEmpty(string.Join(Environment.NewLine, violations), "live slots change only through ICueDispatcher → CuePipelineRuntime → LayerRouter (I9, REQ-WIN-004)");
    }

    [TestMethod]
    public void I9_detector_reports_a_slot_write_outside_the_pipeline()
    {
        const string source = "class ThemeWatcher { async Task Run(CuePipelineRuntime runtime) { await runtime.ReplaceLayerPayloadAsync(layer, cue); } }";
        Assert.Contains(ApplicationRoot + "Services/Themes/ThemeWatcher.cs|mutator|ReplaceLayerPayloadAsync", FindViolations(ApplicationRoot + "Services/Themes/ThemeWatcher.cs", source));
    }

    [TestMethod]
    public void I9_detector_reports_host_ui_that_references_the_router_and_allows_the_pipeline_owner()
    {
        const string hostSource = "class OutputViewModel { private readonly ILayerRouter _router; }";
        Assert.EndsWith("|host-reference|ILayerRouter", Assert.ContainsSingle(FindViolations(HostRoot + "ViewModels/Output/OutputViewModel.cs", hostSource)));

        const string ownerSource = "class CuePipelineRuntime { void Clear() { _snapshot = _layerRouter.ClearLayers(_snapshot, layers); } }";
        Assert.IsEmpty(FindViolations(ApplicationRoot + "Services/Pipeline/CuePipelineRuntime.cs", ownerSource));
    }

    [TestMethod]
    public void I9_detector_allows_live_command_factories_and_reports_new_layer_slots()
    {
        const string source = """
            class Actions
            {
                void A() { var c = LiveCommandExecutor.ClearLayers([layer], source); }
                void B() { var s = new LayerSlot { Kind = kind }; }
            }
            """;
        Assert.EndsWith("|new|LayerSlot", Assert.ContainsSingle(FindViolations(ApplicationRoot + "Services/Runtime/Actions.cs", source)));
    }

    [TestMethod]
    public void I9_detector_reports_a_slot_write_and_a_runtime_reference_in_the_cloud_project()
    {
        const string source = "class Sync { ILayerRouter _router; void A() { _router.ClearLayers(s, l); } }";
        var violations = FindViolations(CloudRoot + "Sync/Sync.cs", source).ToList();
        Assert.Contains(CloudRoot + "Sync/Sync.cs|mutator|ClearLayers", violations);
        Assert.Contains(CloudRoot + "Sync/Sync.cs|host-reference|ILayerRouter", violations);
    }

    private static IEnumerable<string> FindViolations(string relativePath, string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();

        if ((relativePath.StartsWith(ApplicationRoot, StringComparison.Ordinal) || relativePath.StartsWith(CloudRoot, StringComparison.Ordinal)) && !IsPipelineOwner(relativePath))
        {
            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                // Only calls on a receiver count: an unqualified call is a local helper that shares the name.
                if (invocation.Expression is not MemberAccessExpressionSyntax member)
                    continue;

                var name = member.Name.Identifier.ValueText;
                if (SlotMutators.Contains(name) && member.Expression.ToString() != CommandFactoryReceiver)
                    yield return $"{relativePath}|mutator|{name}";
            }

            foreach (var creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
            {
                if (creation.Type is IdentifierNameSyntax { Identifier.ValueText: "LayerSlot" })
                    yield return $"{relativePath}|new|LayerSlot";
            }
        }

        if (IsHostUi(relativePath) || relativePath.StartsWith(CloudRoot, StringComparison.Ordinal))
        {
            foreach (var identifier in root.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                if (HostForbiddenTypes.Contains(identifier.Identifier.ValueText))
                    yield return $"{relativePath}|host-reference|{identifier.Identifier.ValueText}";
            }
        }
    }

    private static bool IsPipelineOwner(string relativePath) =>
        relativePath.StartsWith(ApplicationRoot + "Backend/Pipeline/", StringComparison.Ordinal)
        || relativePath.StartsWith(ApplicationRoot + "Services/Pipeline/CuePipelineRuntime", StringComparison.Ordinal);

    private static bool IsHostUi(string relativePath) =>
        relativePath.StartsWith(HostRoot, StringComparison.Ordinal)
        && HostUiFolders.Any(folder => relativePath.AsSpan(HostRoot.Length).StartsWith(folder, StringComparison.Ordinal));
}
