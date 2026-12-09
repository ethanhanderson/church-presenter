using ChurchPresenter.Backend.Audio;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Layers;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Output;

/// <summary>Layer stack persistence (I152, I154) over the real shared-config service and real files.</summary>
[TestClass]
public sealed class LayerStackServiceTests
{
    private static string CreateRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Configurations"));
        return root;
    }

    private static SharedConfigService CreateConfig(string root) =>
        new(TestContentPaths.Create(root), NullLogger<SharedConfigService>.Instance);

    private static LayerStackService CreateService(ISharedConfigService config) =>
        new(config, NullLogger<LayerStackService>.Instance);

    private static LayerStackResult AddLobby(LayerStackDefinition stack) =>
        LayerStackEdits.AddCustom(stack, new LayerId("custom-lobby"), "Lobby", LayerContentKinds.Slide, LayerOccupancy.Single, 0);

    [TestMethod]
    public async Task I152_a_missing_section_gives_the_default_stack()
    {
        SharedConfigService config = CreateConfig(CreateRoot());
        await config.LoadAsync();

        LayerStackService service = CreateService(config);
        await service.ReloadAsync();

        Assert.AreEqual(1, service.Current.Version);
        Assert.IsNotNull(service.Current.Find(new LayerId(BuiltInLayerIds.Slide)));
    }

    [TestMethod]
    public async Task I152_an_edit_is_saved_to_Output_json_and_survives_a_new_instance()
    {
        string root = CreateRoot();
        SharedConfigService config = CreateConfig(root);
        await config.LoadAsync();
        LayerStackService service = CreateService(config);

        LayerStackResult result = await service.ApplyEditAsync(AddLobby);

        Assert.IsTrue(result.IsSuccess);
        Assert.IsTrue(File.ReadAllText(Path.Combine(root, "Configurations", "Output.json")).Contains("custom-lobby", StringComparison.Ordinal));

        SharedConfigService reloadedConfig = CreateConfig(root);
        LayerStackService reloaded = CreateService(reloadedConfig);
        await reloaded.ReloadAsync();

        Assert.AreEqual(2, reloaded.Current.Version);
        Assert.IsNotNull(reloaded.Current.Find(new LayerId("custom-lobby")));
    }

    [TestMethod]
    public async Task I154_Changed_is_raised_after_the_save_with_the_diff()
    {
        SharedConfigService config = CreateConfig(CreateRoot());
        await config.LoadAsync();
        LayerStackService service = CreateService(config);
        await service.ApplyEditAsync(AddLobby);
        LayerStackChangedEventArgs? seen = null;
        service.Changed += (_, args) => seen = args;

        await service.ApplyEditAsync(stack => LayerStackEdits.SetEnabled(stack, new LayerId("custom-lobby"), false));

        Assert.IsNotNull(seen);
        CollectionAssert.AreEqual(new[] { "custom-lobby" }, seen.Diff.LayersToClear.Select(static l => l.Value).ToArray());
        Assert.AreSame(service.Current, seen.After);
    }

    [TestMethod]
    public async Task I152_an_edit_error_writes_nothing_and_raises_no_event()
    {
        string root = CreateRoot();
        SharedConfigService config = CreateConfig(root);
        await config.LoadAsync();
        LayerStackService service = CreateService(config);
        int events = 0;
        service.Changed += (_, _) => events++;

        LayerStackResult result = await service.ApplyEditAsync(stack => LayerStackEdits.Remove(stack, new LayerId("slide")));

        Assert.AreEqual(LayerStackErrorCode.BuiltInChanged, result.Error!.Code);
        Assert.AreEqual(0, events);
        Assert.AreEqual(1, service.Current.Version);
        Assert.IsFalse(File.Exists(Path.Combine(root, "Configurations", "Output.json")));
    }

    [TestMethod]
    public async Task I152_Remove_prunes_routes_and_clear_group_ids_in_the_same_write()
    {
        string root = CreateRoot();
        SharedConfigService config = CreateConfig(root);
        await config.LoadAsync();
        LayerStackService service = CreateService(config);
        await service.ApplyEditAsync(AddLobby);
        config.UpdateOutput(output => output.Looks.Add(new OutputLookDefinition
        {
            Id = "stream",
            Name = "Stream",
            Routes =
            [
                new OutputLookFeedRouting
                {
                    FeedId = "audience",
                    Layers =
                    [
                        new OutputLayerRouteDefinition { Layer = "custom-lobby" },
                        new OutputLayerRouteDefinition { Layer = "slide" },
                    ],
                },
            ],
            ClearGroups = [new OutputLookClearGroupDefinition { Id = "g", Layers = ["Custom-Lobby", "slide"] }],
        }));

        LayerStackResult result = await service.ApplyEditAsync(stack => LayerStackEdits.Remove(stack, new LayerId("custom-lobby")));

        Assert.IsTrue(result.IsSuccess);
        SharedConfigService fresh = CreateConfig(root);
        await fresh.LoadAsync();
        OutputLookDefinition look = fresh.Output.Looks.Single();
        CollectionAssert.AreEqual(new[] { "slide" }, look.Routes[0].Layers.Select(static r => r.Layer).ToArray());
        CollectionAssert.AreEqual(new[] { "slide" }, look.ClearGroups[0].Layers.ToArray());
    }

    [TestMethod]
    public async Task I152_a_failed_write_gives_IoFailed_and_changes_nothing()
    {
        SharedConfigService inner = CreateConfig(CreateRoot());
        await inner.LoadAsync();
        var failing = new FailingSaveConfig(inner);
        LayerStackService service = CreateService(failing);
        int events = 0;
        service.Changed += (_, _) => events++;

        LayerStackResult result = await service.ApplyEditAsync(AddLobby);

        Assert.AreEqual(LayerStackErrorCode.IoFailed, result.Error!.Code);
        Assert.AreEqual(0, events);
        Assert.AreEqual(1, service.Current.Version);
        Assert.IsNull(inner.Output.LayerStack);
    }

    [TestMethod]
    public async Task I152_an_invalid_file_keeps_the_current_stack_and_raises_no_event()
    {
        string root = CreateRoot();
        SharedConfigService config = CreateConfig(root);
        await config.LoadAsync();
        LayerStackService service = CreateService(config);
        await service.ApplyEditAsync(AddLobby);
        int events = 0;
        service.Changed += (_, _) => events++;

        string path = Path.Combine(root, "Configurations", "Output.json");
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"Normal\"", "\"Sparkle\"", StringComparison.Ordinal));
        await service.ReloadAsync();

        Assert.AreEqual(0, events);
        Assert.AreEqual(2, service.Current.Version);
        Assert.IsNotNull(service.Current.Find(new LayerId("custom-lobby")));
    }

    [TestMethod]
    public async Task I154_a_reload_that_changes_the_stack_raises_Changed_with_the_diff()
    {
        string root = CreateRoot();
        SharedConfigService writerConfig = CreateConfig(root);
        await writerConfig.LoadAsync();
        await CreateService(writerConfig).ApplyEditAsync(AddLobby);

        SharedConfigService readerConfig = CreateConfig(root);
        await readerConfig.LoadAsync();
        LayerStackService reader = CreateService(readerConfig);
        await reader.ApplyEditAsync(stack => LayerStackEdits.Remove(stack, new LayerId("custom-lobby")));
        LayerStackChangedEventArgs? seen = null;
        reader.Changed += (_, args) => seen = args;

        // A second writer with a stale stack overwrites the file.
        await CreateService(writerConfig).ApplyEditAsync(stack => LayerStackEdits.Rename(stack, new LayerId("custom-lobby"), "Lobby 2"));
        await reader.ReloadAsync();

        Assert.IsNotNull(seen);
        CollectionAssert.AreEqual(new[] { "custom-lobby" }, seen.Diff.Added.Select(static l => l.Value).ToArray());
    }

    [TestMethod]
    public async Task I152_edits_run_one_at_a_time_in_call_order()
    {
        SharedConfigService config = CreateConfig(CreateRoot());
        await config.LoadAsync();
        LayerStackService service = CreateService(config);

        Task<LayerStackResult>[] edits = Enumerable.Range(0, 5)
            .Select(i => service.ApplyEditAsync(stack => LayerStackEdits.AddCustom(
                stack, new LayerId($"custom-l{i}"), $"L{i}", LayerContentKinds.Slide, LayerOccupancy.Single, 0)))
            .ToArray();
        LayerStackResult[] results = await Task.WhenAll(edits);

        Assert.IsTrue(results.All(static r => r.IsSuccess));
        Assert.AreEqual(6, service.Current.Version);
    }


    [TestMethod]
    public async Task I154_a_Changed_handler_can_call_ApplyEditAsync_without_deadlock()
    {
        SharedConfigService config = CreateConfig(CreateRoot());
        await config.LoadAsync();
        LayerStackService service = CreateService(config);
        bool nestedDone = false;
        bool entered = false;
        service.Changed += (_, _) =>
        {
            if (entered)
                return;

            entered = true;
            nestedDone = service.ApplyEditAsync(stack => LayerStackEdits.Rename(stack, new LayerId("custom-lobby"), "Nested"))
                .Wait(TimeSpan.FromSeconds(10));
        };

        Task<LayerStackResult> outer = service.ApplyEditAsync(AddLobby);

        Assert.IsTrue(await Task.WhenAny(outer, Task.Delay(TimeSpan.FromSeconds(20))) == outer, "The edit did not finish.");
        Assert.IsTrue(nestedDone);
        Assert.AreEqual("Nested", service.Current.Find(new LayerId("custom-lobby"))!.Name);
    }

    [TestMethod]
    public async Task I154_a_throwing_Changed_handler_does_not_stop_others_or_fail_the_edit()
    {
        SharedConfigService config = CreateConfig(CreateRoot());
        await config.LoadAsync();
        LayerStackService service = CreateService(config);
        int secondCalls = 0;
        service.Changed += (_, _) => throw new InvalidOperationException("handler failed");
        service.Changed += (_, _) => secondCalls++;

        LayerStackResult result = await service.ApplyEditAsync(AddLobby);

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual(1, secondCalls);
        Assert.AreEqual(2, service.Current.Version);
    }

    [TestMethod]
    public async Task I152_Remove_copes_with_null_routes_and_null_elements()
    {
        string root = CreateRoot();
        SharedConfigService config = CreateConfig(root);
        await config.LoadAsync();
        LayerStackService service = CreateService(config);
        await service.ApplyEditAsync(AddLobby);
        config.UpdateOutput(output => output.Looks.Add(new OutputLookDefinition
        {
            Id = "odd",
            Name = "Odd",
            Routes =
            [
                null!,
                new OutputLookFeedRouting { FeedId = "a", Layers = null! },
                new OutputLookFeedRouting
                {
                    FeedId = "b",
                    Layers = [null!, new OutputLayerRouteDefinition { Layer = "custom-lobby" }, new OutputLayerRouteDefinition { Layer = "slide" }],
                },
            ],
            ClearGroups = [null!, new OutputLookClearGroupDefinition { Id = "g", Layers = null! }],
        }));
        config.Output.Looks.Add(null!);

        LayerStackResult result = await service.ApplyEditAsync(stack => LayerStackEdits.Remove(stack, new LayerId("custom-lobby")));

        Assert.IsTrue(result.IsSuccess);
        OutputLookDefinition odd = config.Output.Looks.OfType<OutputLookDefinition>().Single(static l => l.Id == "odd");
        Assert.IsTrue(odd.Routes[2].Layers.Select(static r => r?.Layer).SequenceEqual([null, "slide"]));
    }

    [TestMethod]
    public async Task I152_a_cancelled_token_stops_before_any_write()
    {
        string root = CreateRoot();
        SharedConfigService config = CreateConfig(root);
        await config.LoadAsync();
        LayerStackService service = CreateService(config);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => service.ApplyEditAsync(AddLobby, cts.Token));

        Assert.AreEqual(1, service.Current.Version);
        Assert.IsNull(config.Output.LayerStack);
        Assert.IsFalse(File.Exists(Path.Combine(root, "Configurations", "Output.json")));
    }

    [TestMethod]
    public async Task I152_an_invalid_stored_section_refuses_edits_until_it_is_fixed_and_reloaded()
    {
        string root = CreateRoot();
        SharedConfigService first = CreateConfig(root);
        await first.LoadAsync();
        await CreateService(first).ApplyEditAsync(AddLobby);
        string path = Path.Combine(root, "Configurations", "Output.json");
        string valid = File.ReadAllText(path);
        string broken = valid.Replace("\"Normal\"", "\"Sparkle\"", StringComparison.Ordinal);
        File.WriteAllText(path, broken);

        SharedConfigService config = CreateConfig(root);
        await config.LoadAsync();
        LayerStackService service = CreateService(config);

        Assert.AreEqual(1, service.Current.Version);
        LayerStackResult refused = await service.ApplyEditAsync(AddLobby);
        Assert.AreEqual(LayerStackErrorCode.InvalidDocument, refused.Error!.Code);
        Assert.AreEqual(broken, File.ReadAllText(path));

        File.WriteAllText(path, valid);
        await service.ReloadAsync();
        Assert.AreEqual(2, service.Current.Version);
        Assert.IsTrue((await service.ApplyEditAsync(stack => LayerStackEdits.Rename(stack, new LayerId("custom-lobby"), "Lobby 2"))).IsSuccess);
    }
    private sealed class FailingSaveConfig(ISharedConfigService inner) : ISharedConfigService
    {
        public OutputConfig Output => inner.Output;
        public ShowConfig Show => inner.Show;
        public StageConfig Stage => inner.Stage;
        public EditorConfig Editor => inner.Editor;
        public ReflowConfig Reflow => inner.Reflow;
        public AppearanceConfig Appearance => inner.Appearance;
        public LibraryManagementConfig LibraryManagement => inner.LibraryManagement;
        public SupportConfig Support => inner.Support;
        public AudioRoutingDocument Audio => inner.Audio;
        public Task LoadAsync(CancellationToken cancellationToken = default) => inner.LoadAsync(cancellationToken);
        public Task SaveAsync(CancellationToken cancellationToken = default) => throw new IOException("disk full");
        public void UpdateOutput(Action<OutputConfig> mutator) => inner.UpdateOutput(mutator);
        public void UpdateShow(Action<ShowConfig> mutator) => inner.UpdateShow(mutator);
        public void UpdateStage(Action<StageConfig> mutator) => inner.UpdateStage(mutator);
        public void UpdateEditor(Action<EditorConfig> mutator) => inner.UpdateEditor(mutator);
        public void UpdateReflow(Action<ReflowConfig> mutator) => inner.UpdateReflow(mutator);
        public void UpdateAppearance(Action<AppearanceConfig> mutator) => inner.UpdateAppearance(mutator);
        public void UpdateLibraryManagement(Action<LibraryManagementConfig> mutator) => inner.UpdateLibraryManagement(mutator);
        public void UpdateSupport(Action<SupportConfig> mutator) => inner.UpdateSupport(mutator);
        public void UpdateAudio(AudioRoutingDocument document) => inner.UpdateAudio(document);
    }
}
