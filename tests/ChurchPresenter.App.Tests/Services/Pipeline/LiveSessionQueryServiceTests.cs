using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Pipeline;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

[TestClass]
public sealed class LiveSessionQueryServiceTests
{
    [TestMethod]
    public async Task Current_projects_active_layers_from_pipeline_snapshot()
    {
        FakeOutputRoutingService routing = PipelineTestRuntime.CreateDefaultRouting();
        routing.ActiveLookId = "service";
        routing.Looks = [
            new OutputLookDefinition { Id = "service", Name = "Service" },
            new OutputLookDefinition { Id = "alt", Name = "Alt" },
        ];

        FakeCuePreparationCoordinator preparation = new();
        var prepareSlideAsyncResult = new PreparedCueRecord
            {
                Target = BuiltInLayerIds.For(BackendOutputLayerKind.Slide), Role = BackendOutputLayerKind.Slide,
                ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = "slide-1" },
                Payload = new RenderPayloadDescriptor
                {
                    Id = "slide-1",
                    Kind = RenderPayloadKind.Presentation,
                    DisplayName = "Slide 1",
                    Detail = new PresentationRenderPayload
                    {
                        PresentationPath = @"C:\shows\service.cpres",
                        SlideId = "slide-1",
                        ArrangementInstanceKey = "slide-1:repeat-2",
                    },
                },
            };
        preparation.PrepareSlideAsyncHandler = (_, _) => Task.FromResult<PreparedCueRecord?>(prepareSlideAsyncResult);

        CuePipelineRuntime runtime = PipelineTestRuntime.Create(routing: routing, preparation: preparation);
        await runtime.DispatchSlideCueAsync(new PreparedSlideCue
        {
            PresentationPath = @"C:\shows\service.cpres",
            SlideId = "slide-1",
            InstanceKey = "slide-1:repeat-2",
        });

        LiveSessionQueryService service = new(runtime, routing, new FakeLayerStackService());
        LiveSessionQuerySnapshot query = service.Current;

        Assert.AreEqual("service", query.ActiveLookId);
        Assert.AreEqual(@"C:\shows\service.cpres", query.LivePresentationPath);
        Assert.AreEqual("slide-1", query.LiveSlideId);
        Assert.ContainsSingle(layer =>
            layer.Role == BackendOutputLayerKind.Slide
            && layer.IsLive
            && layer.PayloadId == "slide-1"
            && layer.PayloadPresentationPath == @"C:\shows\service.cpres"
            && layer.PayloadSlideId == "slide-1"
            && layer.PayloadInstanceKey == "slide-1:repeat-2", query.ActiveLayers);
        Assert.ContainsSingle(look => look.Id == "service" && look.IsActive, query.Looks);
    }

    [TestMethod]
    public void Current_projects_clear_groups_from_active_look()
    {
        FakeOutputRoutingService routing = PipelineTestRuntime.CreateDefaultRouting();
        routing.ActiveLook = new OutputLookDefinition
        {
            Id = "default",
            Name = "Default",
            ClearGroups =
            [
                new OutputLookClearGroupDefinition
                {
                    Id = "clear-overlays",
                    Name = "Overlays",
                    Scopes = [OutputClearScope.Messages, OutputClearScope.Props],
                    Layers = OutputRoutingDefaults.CreateClearGroupLayers(OutputClearScope.Messages, OutputClearScope.Props),
                },
            ],
        };

        CuePipelineRuntime runtime = PipelineTestRuntime.Create(routing: routing);
        LiveSessionQueryService service = new(runtime, routing, new FakeLayerStackService());

        Assert.ContainsSingle(group =>
            group.Id == "clear-overlays"
            && group.Layers.Contains(BuiltInLayerIds.For(BackendOutputLayerKind.Messages))
            && group.Layers.Contains(BuiltInLayerIds.For(BackendOutputLayerKind.Props)), service.Current.ClearGroups);
    }

    [TestMethod]
    public void Changed_refreshes_projection_when_routing_changes()
    {
        FakeOutputRoutingService routing = PipelineTestRuntime.CreateDefaultRouting();
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(routing: routing);
        LiveSessionQueryService service = new(runtime, routing, new FakeLayerStackService());

        LiveSessionQuerySnapshot? raised = null;
        service.Changed += (_, args) => raised = args.Snapshot;

        routing.ActiveLookId = "custom";
        routing.ActiveLook = new OutputLookDefinition { Id = "custom", Name = "Custom" };
        routing.Looks = [
            new OutputLookDefinition { Id = "default", Name = "Default" },
            new OutputLookDefinition { Id = "custom", Name = "Custom" },
        ];
        routing.RaiseChanged(routing, EventArgs.Empty);

        Assert.IsNotNull(raised);
        Assert.AreEqual("custom", raised!.ActiveLookId);
        Assert.ContainsSingle(look => look.Id == "custom" && look.IsActive, raised.Looks);
    }

    [TestMethod]
    public async Task C815_slot_shows_the_taken_slide_and_clears_with_the_slot()
    {
        FakeOutputRoutingService routing = PipelineTestRuntime.CreateDefaultRouting();
        FakeCuePreparationCoordinator preparation = new();
        preparation.PrepareSlideAsyncHandler = (_, _) => Task.FromResult<PreparedCueRecord?>(new PreparedCueRecord
        {
            Target = BuiltInLayerIds.For(BackendOutputLayerKind.Slide),
            Role = BackendOutputLayerKind.Slide,
            ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = "slide-9" },
            Payload = new RenderPayloadDescriptor
            {
                Id = "slide-9",
                Kind = RenderPayloadKind.Presentation,
                DisplayName = "Slide 9",
                Detail = new PresentationRenderPayload { PresentationPath = @"C:\shows\c815.cpres", SlideId = "slide-9" },
            },
        });
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(routing: routing, preparation: preparation);
        LiveSessionQueryService service = new(runtime, routing, new FakeLayerStackService());
        LayerId slide = BuiltInLayerIds.For(BackendOutputLayerKind.Slide);

        await runtime.DispatchSlideCueAsync(new PreparedSlideCue { PresentationPath = @"C:\shows\c815.cpres", SlideId = "slide-9" });

        Assert.AreEqual(@"C:\shows\c815.cpres", service.Current.LayerSlots[slide].PresentationPath);
        Assert.AreEqual("slide-9", service.Current.LayerSlots[slide].SlideId);

        await runtime.ClearLayersAsync([slide]);

        Assert.IsNull(service.Current.LayerSlots[slide].PresentationPath);
        Assert.IsNull(service.Current.LayerSlots[slide].SlideId);
    }

    [TestMethod]
    public async Task C815_timers_are_projected_and_a_tick_raises_Changed()
    {
        FakeOutputRoutingService routing = PipelineTestRuntime.CreateDefaultRouting();
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(routing: routing);
        LiveSessionQueryService service = new(runtime, routing, new FakeLayerStackService());
        int raised = 0;
        service.Changed += (_, _) => raised++;

        Assert.IsFalse(service.Current.Timers.ContainsKey("t1"), "a timer that never ran has no entry");

        await runtime.SetTimerAsync(new TimerSnapshot { Id = "T1", Name = "Countdown", Status = GeneratedTimerStatus.Running, Elapsed = TimeSpan.FromSeconds(1) });

        Assert.AreEqual(GeneratedTimerStatus.Running, service.Current.Timers["t1"].Status, "keys are case-insensitive");
        int afterStart = raised;

        await runtime.SetTimerAsync(new TimerSnapshot { Id = "T1", Name = "Countdown", Status = GeneratedTimerStatus.Running, Elapsed = TimeSpan.FromSeconds(2) });

        Assert.IsGreaterThan(afterStart, raised);
        Assert.AreEqual(TimeSpan.FromSeconds(2), service.Current.Timers["T1"].Elapsed);
    }

    [TestMethod]
    public void C815_AreEquivalent_sees_timer_and_slot_content_changes_at_the_same_version()
    {
        LiveSessionQuerySnapshot baseline = new() { Version = 5 };
        LayerId slide = BuiltInLayerIds.For(BackendOutputLayerKind.Slide);

        LiveSessionQuerySnapshot withTimer = baseline with
        {
            Timers = new Dictionary<string, TimerSnapshot>(StringComparer.OrdinalIgnoreCase) { ["t1"] = new TimerSnapshot { Id = "t1", Status = GeneratedTimerStatus.Running } },
        };
        LiveSessionQuerySnapshot withPath = baseline with
        {
            LayerSlots = new Dictionary<LayerId, LiveLayerSlotQuery> { [slide] = new LiveLayerSlotQuery { Layer = slide, PresentationPath = "a.cpres" } },
        };
        LiveSessionQuerySnapshot withSlide = baseline with
        {
            LayerSlots = new Dictionary<LayerId, LiveLayerSlotQuery> { [slide] = new LiveLayerSlotQuery { Layer = slide, PresentationPath = "a.cpres", SlideId = "s1" } },
        };

        Assert.IsTrue(LiveSessionQueryService.AreEquivalent(baseline, baseline with { }));
        Assert.IsFalse(LiveSessionQueryService.AreEquivalent(baseline, withTimer), "a timer change");
        Assert.IsFalse(LiveSessionQueryService.AreEquivalent(baseline, withPath), "a slot presentation path change");
        Assert.IsFalse(LiveSessionQueryService.AreEquivalent(withPath, withSlide), "a slot slide id change");
    }
}
