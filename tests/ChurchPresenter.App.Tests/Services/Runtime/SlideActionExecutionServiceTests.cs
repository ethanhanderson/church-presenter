using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;

using Microsoft.Extensions.Logging.Abstractions;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.App.Tests.Services.Runtime;

/// <summary>
/// Covers slide-action runtime integration points.
/// </summary>
[TestClass]
public sealed class SlideActionExecutionServiceTests
{
    [TestMethod]
    public void ExecuteForSlide_routes_clear_actions_to_backend_command_pipeline()
    {
        FakeCueDispatcher cueDispatcher = new();
        FakeShowTimerService timers = new();
        SlideActionExecutionService service = new(
            cueDispatcher,
            new FakeMacroLibrary(MacroCatalog.Empty),
            new FakeMacroAutomationService(),
            timers,
            NullLogger<SlideActionExecutionService>.Instance);
        PresentationSlide slide = new()
        {
            Actions =
            [
                new SlideActionDefinition { Type = "clearPresentation" },
                new SlideActionDefinition { Type = "clearMedia" },
            ],
        };

        service.ExecuteForSlide(slide);

        LiveCommand[] commands = cueDispatcher.CommandBatches.SelectMany(batch => batch).ToArray();
        Assert.HasCount(2, commands);
        // A role-wide clear names its scope; the runtime resolves the layers from the stack under its gate (I158, C743).
        Assert.AreSequenceEqual(new[] { ChurchPresenter.Models.Output.OutputClearScope.Presentation }, commands[0].Clear!.Scopes);
        Assert.AreSequenceEqual(new[] { ChurchPresenter.Models.Output.OutputClearScope.PresentationMedia }, commands[1].Clear!.Scopes);
    }

    [TestMethod]
    public void ExecuteForSlide_routes_generated_overlay_actions_to_backend_command_pipeline()
    {
        FakeCueDispatcher cueDispatcher = new();
        FakeShowTimerService timers = new();
        SlideActionExecutionService service = new(
            cueDispatcher,
            new FakeMacroLibrary(MacroCatalog.Empty),
            new FakeMacroAutomationService(),
            timers,
            NullLogger<SlideActionExecutionService>.Instance);
        PresentationSlide slide = new()
        {
            Id = "slide-1",
            Actions =
            [
                new SlideActionDefinition { Id = "msg-1", Type = "showMessage", Label = "Greeting", Value = "Welcome!" },
                new SlideActionDefinition { Id = "prop-1", Type = "showProp", Label = "Lower Third", Value = "Pastor Ethan" },
                new SlideActionDefinition { Id = "ann-1", Type = "showAnnouncement", Label = "Lobby", Value = "Join us after service" },
                new SlideActionDefinition { Id = "stage-1", Type = "showStageMessage", Value = "Stand by" },
            ],
        };

        service.ExecuteForSlide(slide);

        LiveCommand[] commands = cueDispatcher.CommandBatches.SelectMany(batch => batch).ToArray();
        Assert.HasCount(4, commands);
        foreach (var command in commands)
        {
            Assert.AreEqual(LiveCommandSourceKind.SlideAction, command.Source.Kind);
        }
        Assert.IsTrue(commands.Any(command =>
            command.Overlay != null
            && command.Overlay.Kind == OverlayContentKind.Message
            && command.Overlay.Id == "msg-1"
            && command.Overlay.IsVisible
            && command.Overlay.Text == "Welcome!"));
        Assert.IsTrue(commands.Any(command =>
            command.Overlay != null
            && command.Overlay.Kind == OverlayContentKind.Prop
            && command.Overlay.Id == "prop-1"
            && command.Overlay.IsVisible
            && command.Overlay.Text == "Pastor Ethan"));
        Assert.IsTrue(commands.Any(command =>
            command.Overlay != null
            && command.Overlay.Kind == OverlayContentKind.Announcement
            && command.Overlay.Id == "ann-1"
            && command.Overlay.IsVisible
            && command.Overlay.Text == "Join us after service"));
        Assert.IsTrue(commands.Any(command =>
            command.Overlay != null
            && command.Overlay.Kind == OverlayContentKind.StageMessage
            && command.Overlay.Id == "stage-1"
            && command.Overlay.IsVisible
            && command.Overlay.Text == "Stand by"));
    }

    [TestMethod]
    public void ExecuteForSlide_routes_macro_action_to_backend_macro_pipeline()
    {
        FakeCueDispatcher cueDispatcher = new();
        FakeShowTimerService timers = new();
        SlideActionExecutionService service = new(
            cueDispatcher,
            new FakeMacroLibrary(MacroCatalog.Empty),
            new FakeMacroAutomationService(),
            timers,
            NullLogger<SlideActionExecutionService>.Instance);
        PresentationSlide slide = new()
        {
            Id = "slide-1",
            Actions =
            [
                new SlideActionDefinition
                {
                    Id = "macro-action",
                    Type = "triggerMacro",
                    Label = "Walk In",
                    Value = "walk-in",
                    ExtensionData = new Dictionary<string, System.Text.Json.JsonElement>
                    {
                        ["commands"] = System.Text.Json.JsonSerializer.SerializeToElement(new[]
                        {
                            LiveCommandExecutor.SetOverlay(new OverlayContentState
                            {
                                Id = "walk-in-message",
                                Name = "Walk In",
                                Kind = OverlayContentKind.Message,
                                IsVisible = true,
                                Text = "Welcome",
                            }),
                        }),
                    },
                },
            ],
        };

        service.ExecuteForSlide(slide);

        Assert.IsNotNull(cueDispatcher.LastMacro);
        Assert.AreEqual("walk-in", cueDispatcher.LastMacro!.Id);
        Assert.AreEqual(1, cueDispatcher.LastMacro.Commands.Count(command =>
            command.Overlay != null
            && command.Overlay.Kind == OverlayContentKind.Message
            && command.Overlay.Id == "walk-in-message"));
    }

    [TestMethod]
    public void ExecuteForSlide_runs_a_stored_macro_through_the_engine_and_not_the_inline_commands()
    {
        FakeCueDispatcher cueDispatcher = new();
        FakeMacroAutomationService engine = new();
        SlideActionExecutionService service = new(
            cueDispatcher,
            new FakeMacroLibrary(MacroTestRig.Catalog(new MacroDefinition { Id = "walk-in", Name = "Walk In" })),
            engine,
            new FakeShowTimerService(),
            NullLogger<SlideActionExecutionService>.Instance);
        PresentationSlide slide = new()
        {
            Id = "slide-1",
            Actions = [new SlideActionDefinition { Id = "a", Type = "macro", Value = "walk-in" }],
        };

        service.ExecuteForSlide(slide);

        MacroRunRequest request = Assert.ContainsSingle(engine.Started);
        Assert.AreEqual("walk-in", request.MacroId);
        Assert.AreEqual(MacroTriggerKind.SlideAction, request.Trigger);
        Assert.IsNull(cueDispatcher.LastMacro);
    }

    [TestMethod]
    public void ExecuteForSlide_stamps_the_slide_action_source_on_legacy_inline_macro_commands()
    {
        FakeCueDispatcher cueDispatcher = new();
        SlideActionExecutionService service = new(
            cueDispatcher,
            new FakeMacroLibrary(MacroCatalog.Empty),
            new FakeMacroAutomationService(),
            new FakeShowTimerService(),
            NullLogger<SlideActionExecutionService>.Instance);
        PresentationSlide slide = new()
        {
            Id = "slide-9",
            Actions =
            [
                new SlideActionDefinition
                {
                    Id = "macro-action",
                    Type = "triggerMacro",
                    Value = "walk-in",
                    ExtensionData = new Dictionary<string, System.Text.Json.JsonElement>
                    {
                        ["commands"] = System.Text.Json.JsonSerializer.SerializeToElement(new[]
                        {
                            LiveCommandExecutor.SetOverlay(new OverlayContentState { Id = "m", Name = "m", Kind = OverlayContentKind.Message, IsVisible = true, Text = "Hi" }),
                        }),
                    },
                },
            ],
        };

        service.ExecuteForSlide(slide);

        Assert.IsNotNull(cueDispatcher.LastMacro);
        Assert.IsTrue(cueDispatcher.LastMacro!.Commands.Count > 0);
        Assert.IsTrue(cueDispatcher.LastMacro.Commands.All(command =>
            command.Source.Kind == LiveCommandSourceKind.SlideAction && command.Source.Id == "slide-9"));
    }

    [TestMethod]
    public void ExecuteForSlide_trims_a_padded_stored_macro_id()
    {
        FakeMacroAutomationService engine = new();
        SlideActionExecutionService service = new(
            new FakeCueDispatcher(),
            new FakeMacroLibrary(MacroTestRig.Catalog(new MacroDefinition { Id = "walk-in", Name = "Walk In" })),
            engine,
            new FakeShowTimerService(),
            NullLogger<SlideActionExecutionService>.Instance);
        PresentationSlide slide = new()
        {
            Id = "slide-1",
            Actions = [new SlideActionDefinition { Id = "a", Type = "macro", Value = "  walk-in " }],
        };

        service.ExecuteForSlide(slide);

        Assert.AreEqual("walk-in", Assert.ContainsSingle(engine.Started).MacroId);
    }

    [TestMethod]
    public void ExecuteForSlide_with_a_source_stamps_the_source_and_correlation_id_on_every_dispatch()
    {
        FakeCueDispatcher cueDispatcher = new();
        SlideActionExecutionService service = new(
            cueDispatcher,
            new FakeMacroLibrary(MacroCatalog.Empty),
            new FakeMacroAutomationService(),
            new FakeShowTimerService(),
            NullLogger<SlideActionExecutionService>.Instance);
        LiveCommandSource source = new() { Kind = LiveCommandSourceKind.Macro, Id = "outer" };
        PresentationSlide slide = new()
        {
            Id = "slide-1",
            Actions =
            [
                new SlideActionDefinition { Type = "clearProps" },
                new SlideActionDefinition { Id = "msg", Type = "showMessage", Value = "Hi" },
            ],
        };

        IReadOnlyList<MacroRunHandle> handles = service.ExecuteForSlide(slide, source, "corr-1");

        LiveCommand[] commands = cueDispatcher.CommandBatches.SelectMany(batch => batch).ToArray();
        Assert.HasCount(2, commands);
        Assert.IsTrue(commands.All(command => command.Source == source && command.CorrelationId == "corr-1"), "I162");
        Assert.IsEmpty(handles, "a slide with no stored macro action starts no run");
    }

    [TestMethod]
    public void ExecuteForSlide_with_a_source_returns_the_started_runs_in_action_order_with_the_slide_as_trigger_detail()
    {
        FakeMacroAutomationService engine = new();
        SlideActionExecutionService service = new(
            new FakeCueDispatcher(),
            new FakeMacroLibrary(MacroTestRig.Catalog(new MacroDefinition { Id = "a", Name = "A" }, new MacroDefinition { Id = "b", Name = "B" })),
            engine,
            new FakeShowTimerService(),
            NullLogger<SlideActionExecutionService>.Instance);
        PresentationSlide slide = new()
        {
            Id = "slide-1",
            Actions =
            [
                new SlideActionDefinition { Id = "1", Type = "macro", Value = "b" },
                new SlideActionDefinition { Id = "2", Type = "macro", Value = "a" },
            ],
        };

        IReadOnlyList<MacroRunHandle> handles = service.ExecuteForSlide(slide, new LiveCommandSource { Kind = LiveCommandSourceKind.Macro, Id = "outer" }, "corr");

        Assert.HasCount(2, handles);
        CollectionAssert.AreEqual(new[] { "b", "a" }, engine.Started.Select(request => request.MacroId).ToArray());
        Assert.IsTrue(engine.Started.All(request => request.TriggerDetail == "slide-1" && request.Trigger == MacroTriggerKind.SlideAction));
    }

    [TestMethod]
    public void ExecuteForSlide_with_a_source_stamps_legacy_inline_macro_commands_with_the_caller_ids()
    {
        FakeCueDispatcher cueDispatcher = new();
        SlideActionExecutionService service = new(
            cueDispatcher,
            new FakeMacroLibrary(MacroCatalog.Empty),
            new FakeMacroAutomationService(),
            new FakeShowTimerService(),
            NullLogger<SlideActionExecutionService>.Instance);
        LiveCommandSource source = new() { Kind = LiveCommandSourceKind.Macro, Id = "outer" };
        PresentationSlide slide = new()
        {
            Id = "slide-9",
            Actions =
            [
                new SlideActionDefinition
                {
                    Id = "macro-action",
                    Type = "triggerMacro",
                    Value = "walk-in",
                    ExtensionData = new Dictionary<string, System.Text.Json.JsonElement>
                    {
                        ["commands"] = System.Text.Json.JsonSerializer.SerializeToElement(new[]
                        {
                            LiveCommandExecutor.SetOverlay(new OverlayContentState { Id = "m", Name = "m", Kind = OverlayContentKind.Message, IsVisible = true, Text = "Hi" }),
                        }),
                    },
                },
            ],
        };

        IReadOnlyList<MacroRunHandle> handles = service.ExecuteForSlide(slide, source, "corr-2");

        Assert.IsEmpty(handles, "an inline command copy starts no run");
        Assert.IsTrue(cueDispatcher.LastMacro!.Commands.All(command => command.Source == source && command.CorrelationId == "corr-2"));
    }

    [TestMethod]
    public void ExecuteForSlide_with_a_null_slide_returns_no_runs()
    {
        SlideActionExecutionService service = new(
            new FakeCueDispatcher(),
            new FakeMacroLibrary(MacroCatalog.Empty),
            new FakeMacroAutomationService(),
            new FakeShowTimerService(),
            NullLogger<SlideActionExecutionService>.Instance);

        Assert.IsEmpty(service.ExecuteForSlide(null, new LiveCommandSource(), null));
    }

    [TestMethod]
    public void Only_the_legacy_ExecuteForSlide_activates_the_go_to_next_timer()
    {
        var settings = new FakeSettingsService { Settings = new AppSettingsDto { Show = { Timers = [new ShowTimerDefinition { Id = "t1", Name = "T1", DurationSeconds = 60 }] } } };
        var timers = new ShowTimerService(settings, NullLogger<ShowTimerService>.Instance, new FakeCueDispatcher());
        SlideActionExecutionService service = new(
            new FakeCueDispatcher(),
            new FakeMacroLibrary(MacroCatalog.Empty),
            new FakeMacroAutomationService(),
            timers,
            NullLogger<SlideActionExecutionService>.Instance);
        PresentationSlide slide = new() { Id = "slide-1", GoToNextTimerId = "t1" };

        _ = service.ExecuteForSlide(slide, new LiveCommandSource { Kind = LiveCommandSourceKind.Macro, Id = "m" }, "corr");
        Assert.IsNull(timers.CurrentTimerId, "the take port starts the go-to-next timer, so the port overload must not (I166)");

        service.ExecuteForSlide(slide);
        Assert.AreEqual("t1", timers.CurrentTimerId);
    }

    [TestMethod]
    public void ExecuteForSlideWithDispatches_returns_every_dispatch_task_in_action_order()
    {
        FakeCueDispatcher cueDispatcher = new();
        SlideActionExecutionService service = new(
            cueDispatcher,
            new FakeMacroLibrary(MacroCatalog.Empty),
            new FakeMacroAutomationService(),
            new FakeShowTimerService(),
            NullLogger<SlideActionExecutionService>.Instance);
        PresentationSlide slide = new()
        {
            Id = "slide-1",
            Actions = [new SlideActionDefinition { Type = "clearProps" }, new SlideActionDefinition { Type = "clearMessages" }],
        };

        SlideActionExecution started = service.ExecuteForSlideWithDispatches(slide, new LiveCommandSource { Kind = LiveCommandSourceKind.Macro, Id = "m" }, "corr");

        Assert.HasCount(2, started.Dispatches);
        Assert.IsEmpty(started.Runs);
    }
}
