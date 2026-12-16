using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Pipeline;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Controls;

/// <summary>Show Controls message, stage message, prop, and feature-id behavior (STG). Enforces I113 and I116.</summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class ShowControlsTargetTests
{
    [TestMethod]
    public async Task STG_message_token_without_a_value_renders_empty_and_does_not_block()
    {
        (ShowControlsService service, FakeCueDispatcher dispatcher) = await CreateAsync();
        ShowMessageDefinition message = await service.SaveMessageAsync(new ShowMessageDefinition
        {
            Name = "Parking",
            Template = "Car [plate] please move",
            Tokens = [new ShowMessageTokenDefinition { Id = "plate", Name = "plate" }],
        });

        bool shown = await service.ShowMessageAsync(message.Id);

        Assert.IsTrue(shown);
        Assert.AreEqual("Car  please move", dispatcher.LastOverlay!.Text);
    }

    [TestMethod]
    public async Task STG_unknown_message_or_prop_id_returns_false_and_dispatches_nothing()
    {
        (ShowControlsService service, FakeCueDispatcher dispatcher) = await CreateAsync();

        Assert.IsFalse((await service.ShowMessageAsync("missing")));
        Assert.IsFalse((await service.HideMessageAsync("missing")));
        Assert.IsFalse((await service.TogglePropAsync("missing")));

        Assert.IsNull(dispatcher.LastOverlay);
        Assert.IsNull(dispatcher.LastMacro);
    }

    [TestMethod]
    public async Task I116_stage_message_is_published_as_a_stage_only_overlay()
    {
        (ShowControlsService service, FakeCueDispatcher dispatcher) = await CreateAsync();

        Assert.IsTrue((await service.SetStageMessageAsync("Wrap up", visible: true)));

        Assert.AreEqual(OverlayContentKind.StageMessage, dispatcher.LastOverlay!.Kind);
        Assert.IsTrue(OverlayLayerIdentity.IsStageOnly(dispatcher.LastOverlay.Kind));
        Assert.IsFalse(OverlayLayerIdentity.TryGetAudienceLayer(dispatcher.LastOverlay.Kind, out _));
    }

    [TestMethod]
    public void I116_only_the_stage_message_kind_lacks_an_audience_layer()
    {
        foreach (OverlayContentKind kind in Enum.GetValues<OverlayContentKind>())
            Assert.AreEqual(!OverlayLayerIdentity.IsStageOnly(kind), OverlayLayerIdentity.TryGetAudienceLayer(kind, out _), kind.ToString());
    }

    [TestMethod]
    public async Task STG_set_stage_layout_with_a_blank_id_returns_false()
    {
        (ShowControlsService service, _) = await CreateAsync();

        Assert.IsFalse((await service.SetStageLayoutAsync("stage", " ")));
        Assert.IsFalse((await service.SetStageLayoutAsync("", "layout")));
    }

    [TestMethod]
    public void I113_show_controls_feature_ids_are_six_unique_stable_ids()
    {
        Assert.AreSequenceEqual(new string[] { "show.audioBin", "show.stage", "show.timers", "show.messages", "show.props", "show.macros" }, ShowControlsFeatureIds.All);
        Assert.AreAllDistinct(ShowControlsFeatureIds.All);
    }

    [TestMethod]
    [Ignore("Gap C605: no featureOrder preference or reorder yet")]
    public void I113_feature_order_normalizes_to_a_permutation_of_the_ids()
    {
        Assert.AreSequenceEqual(new string[] { "show.props", "show.audioBin", "show.stage", "show.timers", "show.messages", "show.macros" }, ShowControlsFeatureOrder.Normalize(["show.props", "bogus", "show.props", "show.audioBin"]));
        Assert.AreSequenceEqual(
            ShowControlsFeatureIds.All,
            ShowControlsFeatureOrder.Move(ShowControlsFeatureIds.All, "show.macros", 0),
            SequenceOrder.InAnyOrder);
    }

    [TestMethod]
    [Ignore("Gap C612: Show Controls commands return bool, not StageCommandResult")]
    public void STG_command_errors_cover_every_spec_code()
    {
        Assert.ContainsAll([
            "UnknownLayoutId", "UnknownTimerId", "UnknownPropId", "UnknownMessageTemplate", "ClearGroupEmpty", "ProviderSourceMissing",
        ], Enum.GetNames<StageCommandError>());
        Assert.AreEqual(typeof(Task<StageCommandResult>), typeof(IShowControlsService).GetMethod(nameof(IShowControlsService.TogglePropAsync))!.ReturnType);
    }

    private static async Task<(ShowControlsService Service, FakeCueDispatcher Dispatcher)> CreateAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        SharedConfigService sharedConfig = new(paths, NullLogger<SharedConfigService>.Instance);
        SettingsService settings = new(paths, sharedConfig, new MachineStateService(paths, NullLogger<MachineStateService>.Instance), NullLogger<SettingsService>.Instance);
        await sharedConfig.LoadAsync();
        await settings.LoadAsync();
        FakeCueDispatcher dispatcher = new();
        CuePipelineRuntime runtime = PipelineTestRuntime.Create();

        ShowControlsService service = new(
            sharedConfig,
            settings,
            new FakeMediaLibraryService(),
            new FakeCuePreparationService(),
            dispatcher,
            new FakeLiveSessionQueryService(),
            runtime,
            new FakeOutputTopologyService(),
            new FakeStageLayoutRegistryService(),
            new FakeDeferredEffects(),
            new ShowControlCommandBuilder(sharedConfig, settings, new FakeLayerStackService(), new FakeOutputTopologyService()));
        return (service, dispatcher);
    }
}
