using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Backend.Rendering;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Output;

/// <summary>
/// Regression tests for <see cref="OutputRoutingService"/>.
/// </summary>
[TestClass]
public sealed class OutputRoutingServiceTests
{
    [TestMethod]
    public void Default_look_routes_all_layers_to_all_known_feeds()
    {
        var machineState = new FakeMachineStateService();
        var (service, _) = Create(machineState);

        Assert.AreEqual(OutputLookIds.Default, service.ActiveLookId);
        Assert.AreSequenceEqual(new string[] { OutputFeedIds.Main, OutputFeedIds.Stream, OutputFeedIds.Lobby }, service.Feeds.Select(feed => feed.Id));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.Slide));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.Media));
        Assert.IsFalse(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.Audio));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.Messages));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.Props));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.Announcements));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.LiveVideo));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.Mask));
        Assert.IsTrue(OutputRoutingDefaults.GetLayerDefinition(OutputLayerKind.Mask).IsRoutable);
        Assert.IsFalse(OutputRoutingDefaults.GetLayerDefinition(OutputLayerKind.Mask).IsClearable);
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Stream, OutputLayerKind.Slide));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Lobby, OutputLayerKind.Media));
        Assert.IsNotEmpty(service.ActiveLook.Routes);
        foreach (var route in service.ActiveLook.Routes)
        {
            Assert.AreSequenceEqual(
                OutputRoutingDefaults.Layers.Where(layer => layer.IsRoutable).Select(layer => layer.Id),
                route.Layers.Select(layer => layer.Layer),
                SequenceOrder.InAnyOrder);
        }
        Assert.IsEmpty(service.ActiveLook.ClearGroups, "custom clear groups should only exist after the operator creates them");
    }

    [TestMethod]
    public async Task C740_SetRoutesAsync_drops_a_stale_audio_route_so_it_is_not_written_back()
    {
        var (service, sharedConfig) = Create(new FakeMachineStateService());

        await service.SetRoutesAsync(
        [
            new OutputLookFeedRouting
            {
                FeedId = OutputFeedIds.Main,
                Layers =
                [
                    new OutputLayerRouteDefinition { Layer = "slide", Enabled = true },
                    new OutputLayerRouteDefinition { Layer = "Audio", Enabled = false },
                ],
            },
        ]);

        OutputLookFeedRouting stored = sharedConfig.Output.Looks.Single(look => look.Id == OutputLookIds.Default).ResolveRouting(OutputFeedIds.Main);
        Assert.IsFalse(stored.Layers.Any(route => string.Equals(route.Layer, "audio", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public async Task SetRoutesAsync_persists_theme_variant_and_screen_mask_without_clearable_mask()
    {
        var machineState = new FakeMachineStateService();
        var (service, sharedConfig) = Create(machineState);

        await service.SetRoutesAsync(
        [
            new OutputLookFeedRouting
            {
                FeedId = OutputFeedIds.Main,
                Slide = true,
                Media = true,
                Layers =
                [
                    new OutputLayerRouteDefinition { Layer = "slide", Enabled = true },
                    new OutputLayerRouteDefinition { Layer = "mask", Enabled = true, MaskId = "main-mask" },
                ],
            },
            new OutputLookFeedRouting
            {
                FeedId = OutputFeedIds.Stream,
                Slide = true,
                Media = false,
                Layers =
                [
                    new OutputLayerRouteDefinition { Layer = "slide", Enabled = true, ThemeVariantId = "lower-third" },
                    new OutputLayerRouteDefinition { Layer = "mask", Enabled = false },
                ],
            },
        ]);

        OutputLookDefinition edited = sharedConfig.Output.Looks.Single(look => look.Id == OutputLookIds.Default);
        Assert.AreEqual("main-mask", edited.ResolveRouting(OutputFeedIds.Main).ResolveLayerRoute(OutputLayerKind.Mask)!.MaskId);
        Assert.AreEqual("lower-third", edited.ResolveRouting(OutputFeedIds.Stream).ResolveLayerRoute(OutputLayerKind.Slide)!.ThemeVariantId);
        Assert.ContainsSingle(mask => mask.Id == "main-mask", sharedConfig.Output.Masks);
        Assert.IsEmpty(OutputRoutingDefaults.ResolveClearGroupLayers(new OutputLookClearGroupDefinition { Layers = ["mask"] }));
    }

    [TestMethod]
    public async Task SetLayerRoutingAsync_edits_the_active_look_in_place_and_persists_feed_change()
    {
        var machineState = new FakeMachineStateService();
        var (service, sharedConfig) = Create(machineState);

        await service.SetLayerRoutingAsync(OutputFeedIds.Stream, OutputLayerKind.Media, enabled: false);

        Assert.AreEqual(OutputLookIds.Default, service.ActiveLookId);
        Assert.IsFalse(service.RoutesLayer(OutputFeedIds.Stream, OutputLayerKind.Media));
        Assert.IsFalse(service.RoutesLayer(OutputFeedIds.Stream, OutputLayerKind.Audio));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Stream, OutputLayerKind.Slide));
        Assert.ContainsSingle(look => look.Id == OutputLookIds.Default, sharedConfig.Output.Looks);
        Assert.DoesNotContain(look => look.Id == OutputLookIds.Custom, sharedConfig.Output.Looks);
        Assert.IsEmpty(machineState.OutputBinding.Looks, "Looks must be portable support settings, not machine-local bindings");
        Assert.AreEqual(1, sharedConfig.SaveCalls);
        Assert.AreEqual(0, machineState.SaveCalls, "the active Look id does not change, so machine state is not saved");
    }

    [TestMethod]
    public async Task SetLayerRoutingAsync_persists_backend_overlay_layer_without_changing_slide_media_defaults()
    {
        var machineState = new FakeMachineStateService();
        var (service, sharedConfig) = Create(machineState);

        await service.SetLayerRoutingAsync(OutputFeedIds.Main, OutputLayerKind.Messages, enabled: false);

        Assert.AreEqual(OutputLookIds.Default, service.ActiveLookId);
        Assert.IsFalse(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.Messages));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.Slide));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Main, OutputLayerKind.Media));
        Assert.ContainsSingle(layer => layer.Layer == "messages" && !layer.Enabled, sharedConfig.Output.Looks
            .Single(look => look.Id == OutputLookIds.Default)
            .ResolveRouting(OutputFeedIds.Main)
            .Layers);
    }

    [TestMethod]
    public async Task Layer_edits_stay_in_the_active_look_and_other_looks_keep_their_routing()
    {
        var machineState = new FakeMachineStateService();
        var (service, _) = Create(machineState);
        OutputLookDefinition other = await service.CreateLookAsync("Other");
        await service.SetActiveLookAsync(other.Id);

        await service.SetLayerRoutingAsync(OutputFeedIds.Stream, OutputLayerKind.Media, enabled: false);

        Assert.AreEqual(other.Id, service.ActiveLookId);
        Assert.IsFalse(service.RoutesLayer(OutputFeedIds.Stream, OutputLayerKind.Media));
        OutputLookDefinition seed = service.Looks.Single(look => look.Id == OutputLookIds.Default);
        Assert.IsTrue(seed.ResolveRouting(OutputFeedIds.Stream).Routes(OutputLayerKind.Media));
        Assert.DoesNotContain(look => look.Id == OutputLookIds.Custom, service.Looks);
    }

    [TestMethod]
    public async Task SetClearGroupsAsync_edits_the_active_look_in_place()
    {
        var machineState = new FakeMachineStateService();
        var (service, sharedConfig) = Create(machineState);

        await service.SetClearGroupsAsync(
        [
            new OutputLookClearGroupDefinition { Id = "cg", Name = "Clear", Layers = ["slide"] },
        ]);

        Assert.AreEqual(OutputLookIds.Default, service.ActiveLookId);
        Assert.ContainsSingle(group => group.Id == "cg", service.ActiveLook.ClearGroups);
        Assert.ContainsSingle(look => look.Id == OutputLookIds.Default, sharedConfig.Output.Looks);
        Assert.DoesNotContain(look => look.Id == OutputLookIds.Custom, sharedConfig.Output.Looks);
    }

    [TestMethod]
    public async Task C736_a_clear_group_keeps_explicit_custom_layer_ids_and_does_not_expand_its_scopes()
    {
        var (service, _) = Create(new FakeMachineStateService());

        await service.SetClearGroupsAsync(
        [
            new OutputLookClearGroupDefinition
            {
                Id = "cg",
                Name = "Lobby",
                Scopes = [OutputClearScope.Presentation],
                Layers = ["Custom-Lobby-1", "custom-lobby-1", "mask", "bogus", "LiveVideo"],
            },
        ]);

        OutputLookClearGroupDefinition stored = service.ActiveLook.ClearGroups.Single();
        Assert.AreSequenceEqual(new[] { "custom-lobby-1", "live-video" }, stored.Layers);
        Assert.AreSequenceEqual(new[] { OutputClearScope.Presentation }, stored.Scopes);
    }

    [TestMethod]
    public async Task C736_a_clear_group_that_names_only_a_custom_layer_is_kept()
    {
        var (service, _) = Create(new FakeMachineStateService());

        await service.SetClearGroupsAsync(
        [
            new OutputLookClearGroupDefinition { Id = "cg", Name = "Only custom", Layers = ["custom-lobby-1"] },
            new OutputLookClearGroupDefinition { Id = "empty", Name = "Nothing", Layers = ["mask"] },
        ]);

        Assert.AreSequenceEqual(new[] { "cg" }, service.ActiveLook.ClearGroups.Select(static group => group.Id));
    }

    [TestMethod]
    public async Task C736_a_route_for_a_custom_layer_survives_a_write_and_a_legacy_spelling_is_made_canonical()
    {
        var (service, _) = Create(new FakeMachineStateService());
        OutputLookFeedRouting routing = service.ActiveLook.ResolveRouting(OutputFeedIds.Main);
        routing.SetRoute(new ChurchPresenter.Backend.Layers.LayerId("custom-lobby-1"), false);
        routing.Layers.First(static route => route.Layer == "live-video").Layer = "LiveVideo";

        await service.SetRoutesAsync([routing]);

        OutputLookFeedRouting stored = service.ActiveLook.ResolveRouting(OutputFeedIds.Main);
        Assert.IsFalse(stored.Layers.Single(static route => route.Layer == "custom-lobby-1").Enabled);
        Assert.ContainsSingle(static route => route.Layer == "live-video", stored.Layers);
        Assert.DoesNotContain(static route => route.Layer == "audio", stored.Layers);
    }

    [TestMethod]
    public async Task C736_reading_keeps_a_legacy_group_that_names_only_Mask_or_an_unknown_custom_id()
    {
        var (service, sharedConfig) = Create(new FakeMachineStateService());
        OutputLookDefinition seed = OutputRoutingDefaults.CreateDefaultLook();
        seed.ClearGroups =
        [
            new OutputLookClearGroupDefinition { Id = "m", Name = "Mask only", Layers = ["mask"] },
            new OutputLookClearGroupDefinition { Id = "u", Name = "Unknown", Layers = ["Custom-Gone-9"] },
        ];
        sharedConfig.Output.Looks = [seed];

        Assert.AreSequenceEqual(new[] { "m", "u" }, service.ActiveLook.ClearGroups.Select(static group => group.Id));
        Assert.AreSequenceEqual(new[] { "mask" }, service.ActiveLook.ClearGroups[0].Layers);
        Assert.AreSequenceEqual(new[] { "custom-gone-9" }, service.ActiveLook.ClearGroups[1].Layers);

        // A write of something else does not delete them.
        await service.SetRoutesAsync([service.ActiveLook.ResolveRouting(OutputFeedIds.Main)]);
        Assert.AreEqual(2, sharedConfig.Output.Looks.Single().ClearGroups.Count);

        // An operator save of the groups drops the Mask id (and a group left with nothing to clear), and keeps the custom id.
        await service.SetClearGroupsAsync(service.ActiveLook.ClearGroups);
        Assert.AreSequenceEqual(new[] { "u" }, service.ActiveLook.ClearGroups.Select(static group => group.Id));
        Assert.AreSequenceEqual(new[] { "custom-gone-9" }, service.ActiveLook.ClearGroups[0].Layers);
    }

    private static (OutputRoutingService Service, FakeSharedConfigService SharedConfig) Create(FakeMachineStateService machineState)
    {
        var sharedConfig = new FakeSharedConfigService();
        var service = new OutputRoutingService(
            machineState,
            sharedConfig,
            new FakeOutputTopologyService(),
            NullLogger<OutputRoutingService>.Instance);
        return (service, sharedConfig);
    }

    private sealed class FakeOutputTopologyService : IOutputTopologyService
    {
#pragma warning disable CS0067
        public event EventHandler? Changed;
#pragma warning restore CS0067

        public IReadOnlyList<OutputFeedDefinition> AudienceScreens => OutputRoutingDefaults.BuiltInFeeds;

        public OutputTopologySnapshot GetSnapshot() => new();
    }

    private sealed class FakeMachineStateService : IMachineStateService
    {
        public OutputBinding OutputBinding { get; } = new();

        public RecentFilesState RecentFiles { get; } = new();

        public UpdatesState Updates { get; } = new();

        public DeviceBindingsState DeviceBindings { get; } = new();

        public CredentialsState Credentials { get; } = new();

        public CacheState Caches { get; } = new();

        public DiagnosticsState Diagnostics { get; } = new();

        public SettingsHealthSnapshot? SettingsHealth { get; private set; }

        public int SaveCalls { get; private set; }

        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SaveAsync(CancellationToken cancellationToken = default)
        {
            SaveCalls++;
            return Task.CompletedTask;
        }

        public void UpdateOutputBinding(Action<OutputBinding> mutator)
        {
            ArgumentNullException.ThrowIfNull(mutator);
            mutator(OutputBinding);
        }

        public void UpdateRecentFiles(Action<RecentFilesState> mutator)
        {
            ArgumentNullException.ThrowIfNull(mutator);
            mutator(RecentFiles);
        }

        public void UpdateUpdates(Action<UpdatesState> mutator)
        {
            ArgumentNullException.ThrowIfNull(mutator);
            mutator(Updates);
        }

        public void UpdateDeviceBindings(Action<DeviceBindingsState> mutator)
        {
            ArgumentNullException.ThrowIfNull(mutator);
            mutator(DeviceBindings);
        }

        public void UpdateCredentials(Action<CredentialsState> mutator)
        {
            ArgumentNullException.ThrowIfNull(mutator);
            mutator(Credentials);
        }

        public void UpdateCaches(Action<CacheState> mutator)
        {
            ArgumentNullException.ThrowIfNull(mutator);
            mutator(Caches);
        }

        public void UpdateDiagnostics(Action<DiagnosticsState> mutator)
        {
            ArgumentNullException.ThrowIfNull(mutator);
            mutator(Diagnostics);
        }

        public Task SaveHealthSnapshotAsync(SettingsHealthSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            SettingsHealth = snapshot;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSharedConfigService : ISharedConfigService
    {
        public OutputConfig Output { get; } = new();

        public ShowConfig Show { get; } = new();

        public StageConfig Stage { get; } = new();

        public EditorConfig Editor { get; } = new();

        public ReflowConfig Reflow { get; } = new();


        public AppearanceConfig Appearance { get; } = new();

        public LibraryManagementConfig LibraryManagement { get; } = new();

        public SupportConfig Support { get; } = new();
        public AudioRoutingDocument Audio { get; private set; } = new();

        public int SaveCalls { get; private set; }

        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SaveAsync(CancellationToken cancellationToken = default)
        {
            SaveCalls++;
            return Task.CompletedTask;
        }

        public void UpdateOutput(Action<OutputConfig> mutator)
        {
            ArgumentNullException.ThrowIfNull(mutator);
            mutator(Output);
        }

        public void UpdateShow(Action<ShowConfig> mutator) => mutator(Show);

        public void UpdateStage(Action<StageConfig> mutator) => mutator(Stage);

        public void UpdateEditor(Action<EditorConfig> mutator) => mutator(Editor);

        public void UpdateReflow(Action<ReflowConfig> mutator) => mutator(Reflow);


        public void UpdateAppearance(Action<AppearanceConfig> mutator) => mutator(Appearance);

        public void UpdateLibraryManagement(Action<LibraryManagementConfig> mutator) => mutator(LibraryManagement);

        public void UpdateSupport(Action<SupportConfig> mutator) => mutator(Support);
        public void UpdateAudio(AudioRoutingDocument document) => Audio = document;
    }
}