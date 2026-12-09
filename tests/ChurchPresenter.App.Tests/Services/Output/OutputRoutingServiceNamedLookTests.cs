using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Backend.Rendering;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Output;

/// <summary>
/// I146: the named-Look API of <see cref="OutputRoutingService"/>.
/// </summary>
[TestClass]
public sealed class OutputRoutingServiceNamedLookTests
{
    [TestMethod]
    public async Task CreateLookAsync_copies_routes_from_source_and_keeps_active_look()
    {
        var (service, sharedConfig, machineState) = Create();
        OutputLookDefinition source = await service.CreateLookAsync("Source");
        await service.SetLookRoutesAsync(source.Id, StreamMediaOff());
        await service.SetActiveLookAsync(OutputLookIds.Default);

        OutputLookDefinition copy = await service.CreateLookAsync("Copy", source.Id);

        Assert.StartsWith("look-", copy.Id);
        Assert.AreEqual(5 + 32, copy.Id.Length);
        Assert.IsFalse(copy.Id.Any(char.IsUpper));
        Assert.IsFalse(copy.ResolveRouting(OutputFeedIds.Stream).Routes(OutputLayerKind.Media));
        Assert.IsTrue(copy.ResolveRouting(OutputFeedIds.Main).Routes(OutputLayerKind.Media));
        Assert.AreEqual(OutputLookIds.Default, service.ActiveLookId);
        Assert.AreEqual(OutputLookIds.Default, machineState.OutputBinding.ActiveLookId);
        Assert.ContainsSingle(look => look.Id == copy.Id, sharedConfig.Output.Looks);
        Assert.AreNotSame(copy, sharedConfig.Output.Looks.Single(look => look.Id == copy.Id));
    }

    [TestMethod]
    public async Task CreateLookAsync_without_source_copies_the_default_look()
    {
        var (service, _, _) = Create();

        OutputLookDefinition created = await service.CreateLookAsync("Plain");

        Assert.IsTrue(created.ResolveRouting(OutputFeedIds.Stream).Routes(OutputLayerKind.Media));
    }

    [TestMethod]
    public async Task CreateLookAsync_makes_names_unique_case_insensitively()
    {
        var (service, _, _) = Create();

        OutputLookDefinition first = await service.CreateLookAsync("  Sunday  ");
        OutputLookDefinition second = await service.CreateLookAsync("sunday");
        OutputLookDefinition third = await service.CreateLookAsync("SUNDAY");
        OutputLookDefinition builtIn = await service.CreateLookAsync("default");

        Assert.AreEqual("Sunday", first.Name);
        Assert.AreEqual("sunday 2", second.Name);
        Assert.AreEqual("SUNDAY 3", third.Name);
        Assert.AreEqual("default 2", builtIn.Name);
    }

    [TestMethod]
    public async Task CreateLookAsync_uses_New_look_for_a_blank_name()
    {
        var (service, _, _) = Create();

        OutputLookDefinition first = await service.CreateLookAsync("   ");
        OutputLookDefinition second = await service.CreateLookAsync(null);

        Assert.AreEqual("New look", first.Name);
        Assert.AreEqual("New look 2", second.Name);
    }

    [TestMethod]
    public async Task CreateLookAsync_throws_for_an_unknown_source()
    {
        var (service, _, _) = Create();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.CreateLookAsync("x", "look-missing"));
    }

    [TestMethod]
    public async Task RenameLookAsync_renames_uniquely_and_leaves_routes_and_active_look()
    {
        var (service, _, _) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");
        OutputLookDefinition b = await service.CreateLookAsync("Beta");
        await service.SetLookRoutesAsync(b.Id, StreamMediaOff());

        await service.RenameLookAsync(b.Id, "  alpha ");

        OutputLookDefinition renamed = service.Looks.Single(look => look.Id == b.Id);
        Assert.AreEqual("alpha 2", renamed.Name);
        Assert.IsFalse(renamed.ResolveRouting(OutputFeedIds.Stream).Routes(OutputLayerKind.Media));
        Assert.AreEqual("Alpha", service.Looks.Single(look => look.Id == a.Id).Name);
        Assert.AreEqual(OutputLookIds.Default, service.ActiveLookId);
    }

    [TestMethod]
    public async Task RenameLookAsync_allows_a_case_change_of_its_own_name()
    {
        var (service, _, _) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");

        await service.RenameLookAsync(a.Id, "ALPHA");

        Assert.AreEqual("ALPHA", service.Looks.Single(look => look.Id == a.Id).Name);
    }

    [TestMethod]
    public async Task RenameLookAsync_ignores_a_blank_name_without_saving_or_raising_Changed()
    {
        var (service, sharedConfig, _) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");
        int saves = sharedConfig.SaveCalls;
        int changes = 0;
        service.Changed += (_, _) => changes++;

        await service.RenameLookAsync(a.Id, "   ");

        Assert.AreEqual("Alpha", service.Looks.Single(look => look.Id == a.Id).Name);
        Assert.AreEqual(saves, sharedConfig.SaveCalls);
        Assert.AreEqual(0, changes);
    }

    [TestMethod]
    public async Task Rename_and_SetLookRoutes_edit_the_default_look_like_any_other()
    {
        var (service, sharedConfig, _) = Create();

        await service.RenameLookAsync(OutputLookIds.Default, "Sunday");
        await service.SetLookRoutesAsync(OutputLookIds.Default, StreamMediaOff());

        OutputLookDefinition stored = sharedConfig.Output.Looks.Single(look => look.Id == OutputLookIds.Default);
        Assert.AreEqual("Sunday", stored.Name);
        Assert.IsFalse(stored.ResolveRouting(OutputFeedIds.Stream).Routes(OutputLayerKind.Media));
        Assert.AreEqual(OutputLookIds.Default, service.ActiveLookId);
    }

    [TestMethod]
    public async Task DeleteLookAsync_allows_the_default_look_when_it_is_not_active()
    {
        var (service, sharedConfig, _) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");
        await service.SetActiveLookAsync(a.Id);

        await service.DeleteLookAsync(OutputLookIds.Default);

        Assert.AreSequenceEqual(new[] { a.Id }, service.Looks.Select(look => look.Id));
        Assert.AreSequenceEqual(new[] { a.Id }, sharedConfig.Output.Looks.Select(look => look.Id));
        Assert.AreEqual(a.Id, service.ActiveLookId);
    }

    [TestMethod]
    public async Task Looks_does_not_reseed_after_default_was_deleted_while_another_look_is_live()
    {
        var (service, _, machineState) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");
        await service.SetActiveLookAsync(a.Id);
        await service.DeleteLookAsync(OutputLookIds.Default);

        await service.RenameLookAsync(a.Id, "Renamed");

        Assert.AreSequenceEqual(new[] { a.Id }, service.Looks.Select(look => look.Id));
        Assert.AreEqual(a.Id, machineState.OutputBinding.ActiveLookId);
    }

    [TestMethod]
    public async Task Rename_delete_and_SetLookRoutes_throw_for_an_unknown_look()
    {
        var (service, _, _) = Create();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.RenameLookAsync("look-missing", "x"));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.DeleteLookAsync("look-missing"));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.SetLookRoutesAsync("look-missing", StreamMediaOff()));
    }

    [TestMethod]
    public async Task DeleteLookAsync_removes_a_non_active_look_and_keeps_the_active_one()
    {
        var (service, sharedConfig, _) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");
        OutputLookDefinition b = await service.CreateLookAsync("Beta");
        await service.SetActiveLookAsync(a.Id);

        await service.DeleteLookAsync(b.Id);

        Assert.AreEqual(a.Id, service.ActiveLookId);
        Assert.IsFalse(sharedConfig.Output.Looks.Any(look => look.Id == b.Id));
    }

    [TestMethod]
    public async Task DeleteLookAsync_throws_for_the_active_look()
    {
        var (service, sharedConfig, _) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");
        await service.SetActiveLookAsync(a.Id);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.DeleteLookAsync(a.Id));

        Assert.AreEqual(a.Id, service.ActiveLookId);
        Assert.ContainsSingle(look => look.Id == a.Id, sharedConfig.Output.Looks);
    }

    [TestMethod]
    public async Task DeleteLookAsync_throws_for_the_only_look()
    {
        var (service, _, _) = Create();

        // The seed Look is the only Look and also the active one.
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.DeleteLookAsync(OutputLookIds.Default));
        Assert.AreEqual(1, service.Looks.Count);
    }

    [TestMethod]
    public async Task DeleteLookAsync_throws_for_the_only_look_even_when_the_active_id_is_stale()
    {
        var (service, sharedConfig, machineState) = Create();
        sharedConfig.Output.Looks.Add(new OutputLookDefinition { Id = "solo", Name = "Solo" });
        machineState.OutputBinding.ActiveLookId = "gone";

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.DeleteLookAsync("solo"));
    }

    [TestMethod]
    public void Looks_seeds_the_default_look_when_nothing_is_stored_and_reads_do_not_write()
    {
        var (service, sharedConfig, machineState) = Create();

        Assert.AreEqual(1, service.Looks.Count);
        OutputLookDefinition seed = service.Looks[0];
        Assert.AreEqual(OutputLookIds.Default, seed.Id);
        Assert.AreEqual("Default", seed.Name);
        Assert.AreEqual(service.Feeds.Count, seed.Routes.Count);
        Assert.AreEqual(OutputLookIds.Default, service.ActiveLookId);
        Assert.IsEmpty(sharedConfig.Output.Looks);
        Assert.AreEqual(0, sharedConfig.SaveCalls);
        Assert.AreEqual(0, machineState.SaveCalls);
    }

    [TestMethod]
    public async Task First_write_stores_the_seed_look_at_index_zero_on_an_empty_store()
    {
        var (service, sharedConfig, _) = Create();

        OutputLookDefinition created = await service.CreateLookAsync("Alpha");

        Assert.AreSequenceEqual(new[] { OutputLookIds.Default, created.Id }, sharedConfig.Output.Looks.Select(look => look.Id));
    }

    [TestMethod]
    public async Task Looks_seeds_the_default_look_first_on_upgrade_when_active_id_is_default_and_absent()
    {
        var (service, sharedConfig, _) = Create();
        sharedConfig.Output.Looks.Add(new OutputLookDefinition { Id = "custom", Name = "Custom" });

        Assert.AreSequenceEqual(new[] { OutputLookIds.Default, "custom" }, service.Looks.Select(look => look.Id));

        await service.RenameLookAsync("custom", "Sunday");

        Assert.AreSequenceEqual(new[] { OutputLookIds.Default, "custom" }, sharedConfig.Output.Looks.Select(look => look.Id));
    }

    [TestMethod]
    public void Looks_does_not_seed_when_the_active_id_names_another_stored_look()
    {
        var (service, sharedConfig, machineState) = Create();
        sharedConfig.Output.Looks.Add(new OutputLookDefinition { Id = "custom", Name = "Custom" });
        machineState.OutputBinding.ActiveLookId = "custom";

        Assert.AreSequenceEqual(new[] { "custom" }, service.Looks.Select(look => look.Id));
        Assert.AreEqual("custom", service.ActiveLookId);
    }

    [TestMethod]
    public async Task An_unknown_or_blank_active_id_resolves_to_the_first_look()
    {
        var (service, sharedConfig, machineState) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");
        sharedConfig.Output.Looks.RemoveAll(look => look.Id == OutputLookIds.Default);
        machineState.OutputBinding.ActiveLookId = "look-missing";

        Assert.AreEqual(a.Id, service.ActiveLookId);
        Assert.AreEqual(a.Id, service.ActiveLook.Id);

        machineState.OutputBinding.ActiveLookId = "  ";
        Assert.AreEqual(a.Id, service.ActiveLookId);

        await service.SetActiveLookAsync("look-missing");
        Assert.AreEqual(a.Id, machineState.OutputBinding.ActiveLookId);
    }

    [TestMethod]
    public async Task Legacy_setters_edit_the_active_look_in_place_without_changing_the_active_id()
    {
        var (service, sharedConfig, machineState) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");
        await service.SetActiveLookAsync(a.Id);
        int machineSaves = machineState.SaveCalls;

        await service.SetLayerRoutingAsync(OutputFeedIds.Stream, OutputLayerKind.Media, enabled: false);
        await service.SetRoutesAsync(StreamMediaOff());
        await service.SetClearGroupsAsync([new OutputLookClearGroupDefinition { Id = "cg", Name = "Clear", Layers = ["slide"] }]);

        Assert.AreEqual(a.Id, service.ActiveLookId);
        Assert.AreEqual(a.Id, machineState.OutputBinding.ActiveLookId);
        Assert.AreEqual(machineSaves, machineState.SaveCalls);
        Assert.AreSequenceEqual(new[] { OutputLookIds.Default, a.Id }, sharedConfig.Output.Looks.Select(look => look.Id));
        Assert.DoesNotContain(look => look.Id == OutputLookIds.Custom, sharedConfig.Output.Looks);
        OutputLookDefinition edited = sharedConfig.Output.Looks.Single(look => look.Id == a.Id);
        Assert.IsFalse(edited.ResolveRouting(OutputFeedIds.Stream).Routes(OutputLayerKind.Media));
        Assert.ContainsSingle(group => group.Id == "cg", edited.ClearGroups);
    }

    [TestMethod]
    public async Task A_stored_custom_look_stays_an_ordinary_editable_look()
    {
        var (service, sharedConfig, machineState) = Create();
        sharedConfig.Output.Looks.Add(new OutputLookDefinition { Id = OutputLookIds.Custom, Name = "Custom" });
        machineState.OutputBinding.ActiveLookId = OutputLookIds.Custom;

        await service.SetLayerRoutingAsync(OutputFeedIds.Stream, OutputLayerKind.Media, enabled: false);
        await service.RenameLookAsync(OutputLookIds.Custom, "Sunday");

        Assert.AreEqual(OutputLookIds.Custom, service.ActiveLookId);
        Assert.AreEqual("Sunday", sharedConfig.Output.Looks.Single().Name);
        Assert.IsFalse(service.RoutesLayer(OutputFeedIds.Stream, OutputLayerKind.Media));
    }

    [TestMethod]
    public async Task SetLookRoutesAsync_on_a_non_active_look_leaves_the_active_look_unchanged()
    {
        var (service, sharedConfig, _) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");
        OutputLookDefinition b = await service.CreateLookAsync("Beta");
        await service.SetActiveLookAsync(a.Id);

        await service.SetLookRoutesAsync(b.Id, StreamMediaOff());

        Assert.AreEqual(a.Id, service.ActiveLookId);
        Assert.IsTrue(service.ActiveLook.ResolveRouting(OutputFeedIds.Stream).Routes(OutputLayerKind.Media));
        Assert.IsTrue(service.RoutesLayer(OutputFeedIds.Stream, OutputLayerKind.Media));
        OutputLookDefinition edited = service.Looks.Single(look => look.Id == b.Id);
        Assert.IsFalse(edited.ResolveRouting(OutputFeedIds.Stream).Routes(OutputLayerKind.Media));
        Assert.AreEqual(service.Feeds.Count, edited.Routes.Count);
        Assert.AreEqual(1, sharedConfig.Output.Looks.Count(look => look.Id == b.Id));
    }

    [TestMethod]
    public async Task SetLookRoutesAsync_keeps_mask_definitions_in_step()
    {
        var (service, sharedConfig, _) = Create();
        OutputLookDefinition a = await service.CreateLookAsync("Alpha");

        await service.SetLookRoutesAsync(a.Id,
        [
            new OutputLookFeedRouting
            {
                FeedId = OutputFeedIds.Main,
                Layers = [new OutputLayerRouteDefinition { Layer = "mask", Enabled = true, MaskId = "main-mask" }],
            },
        ]);

        Assert.ContainsSingle(mask => mask.Id == "main-mask", sharedConfig.Output.Masks);
    }

    [TestMethod]
    public async Task CreateLookAsync_keeps_legacy_machine_state_looks()
    {
        var (service, sharedConfig, machineState) = Create();
        machineState.OutputBinding.Looks.Add(new OutputLookDefinition { Id = "legacy-one", Name = "Legacy One" });
        machineState.OutputBinding.Looks.Add(new OutputLookDefinition { Id = "legacy-two", Name = "Legacy Two" });
        Assert.AreEqual(3, service.Looks.Count);

        OutputLookDefinition created = await service.CreateLookAsync("Legacy One");

        Assert.AreEqual("Legacy One 2", created.Name);
        Assert.AreSequenceEqual(
            new[] { OutputLookIds.Default, "legacy-one", "legacy-two", created.Id },
            service.Looks.Select(look => look.Id));
        Assert.AreEqual(4, sharedConfig.Output.Looks.Count, "the first write stores the seed Look and the promoted legacy Looks");
    }

    [TestMethod]
    public async Task DeleteLookAsync_of_a_legacy_look_does_not_resurrect_it()
    {
        var (service, _, machineState) = Create();
        machineState.OutputBinding.Looks.Add(new OutputLookDefinition { Id = "legacy-one", Name = "Legacy One" });

        await service.DeleteLookAsync("legacy-one");

        Assert.AreSequenceEqual(new[] { OutputLookIds.Default }, service.Looks.Select(look => look.Id));
    }

    [TestMethod]
    public async Task Each_mutation_raises_Changed_exactly_once()
    {
        var (service, _, _) = Create();
        int changes = 0;
        service.Changed += (_, _) => changes++;

        OutputLookDefinition a = await service.CreateLookAsync("Alpha");
        Assert.AreEqual(1, changes);
        await service.RenameLookAsync(a.Id, "Beta");
        Assert.AreEqual(2, changes);
        await service.SetLookRoutesAsync(a.Id, StreamMediaOff());
        Assert.AreEqual(3, changes);
        await service.SetActiveLookAsync(a.Id);
        Assert.AreEqual(4, changes);
        await service.DeleteLookAsync(OutputLookIds.Default);
        Assert.AreEqual(5, changes);
    }

    private static OutputLookFeedRouting[] StreamMediaOff() =>
    [
        new OutputLookFeedRouting
        {
            FeedId = OutputFeedIds.Stream,
            Slide = true,
            Media = false,
            Layers =
            [
                new OutputLayerRouteDefinition { Layer = "slide", Enabled = true },
                new OutputLayerRouteDefinition { Layer = "media", Enabled = false },
            ],
        },
    ];

    private static (OutputRoutingService Service, FakeSharedConfigService SharedConfig, FakeMachineStateService MachineState) Create()
    {
        var machineState = new FakeMachineStateService();
        var sharedConfig = new FakeSharedConfigService();
        var service = new OutputRoutingService(
            machineState,
            sharedConfig,
            new FakeOutputTopologyService(),
            NullLogger<OutputRoutingService>.Instance);
        return (service, sharedConfig, machineState);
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
