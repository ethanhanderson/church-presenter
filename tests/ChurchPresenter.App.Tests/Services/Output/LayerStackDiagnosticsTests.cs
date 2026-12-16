using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Layers;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Output;

/// <summary>Save and reload diagnostics, reset, and event order of the layer stack service (C742, I152, I154).</summary>
[TestClass]
public sealed class LayerStackDiagnosticsTests
{
    private static string CreateRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Configurations"));
        return root;
    }

    private static string OutputPath(string root) => Path.Combine(root, "Configurations", "Output.json");

    private static async Task<(SharedConfigService Config, LayerStackService Service)> CreateAsync(string root)
    {
        var config = new SharedConfigService(TestContentPaths.Create(root), NullLogger<SharedConfigService>.Instance);
        await config.LoadAsync();
        return (config, new LayerStackService(config, NullLogger<LayerStackService>.Instance));
    }

    private static LayerStackResult AddLobby(LayerStackDefinition stack) =>
        LayerStackEdits.AddCustom(stack, new LayerId("custom-lobby"), "Lobby", LayerContentKinds.Slide, LayerOccupancy.Single, 0);

    [TestMethod]
    public async Task C742_a_failed_write_gives_IoFailed_and_rolls_memory_back()
    {
        string root = CreateRoot();
        var (config, service) = await CreateAsync(root);
        Directory.CreateDirectory(OutputPath(root)); // A folder where the file belongs: the write fails.
        int events = 0;
        service.Changed += (_, _) => events++;

        LayerStackResult result = await service.ApplyEditAsync(AddLobby);

        Assert.AreEqual(LayerStackErrorCode.IoFailed, result.Error!.Code);
        Assert.AreEqual(1, service.Current.Version);
        Assert.IsNull(service.Current.Find(new LayerId("custom-lobby")));
        Assert.IsNull(config.Output.LayerStack);
        Assert.AreEqual(0, events);
        Assert.AreEqual(LayerStackErrorCode.IoFailed, service.Diagnostic!.Code);
    }

    [TestMethod]
    public async Task C742_the_next_good_save_clears_the_save_failure()
    {
        string root = CreateRoot();
        var (_, service) = await CreateAsync(root);
        Directory.CreateDirectory(OutputPath(root));
        await service.ApplyEditAsync(AddLobby);
        Directory.Delete(OutputPath(root));
        int diagnosticEvents = 0;
        service.DiagnosticChanged += (_, _) => diagnosticEvents++;

        LayerStackResult result = await service.ApplyEditAsync(AddLobby);

        Assert.IsTrue(result.IsSuccess);
        Assert.IsNull(service.Diagnostic);
        Assert.AreEqual(1, diagnosticEvents);
    }

    [TestMethod]
    public async Task C742_an_invalid_stored_section_gives_InvalidDocument_and_refuses_edits()
    {
        string root = CreateRoot();
        File.WriteAllText(OutputPath(root), """{"layerStack":{"version":3,"layers":[]}}""");
        var (_, service) = await CreateAsync(root);

        await service.ReloadAsync();
        LayerStackResult edit = await service.ApplyEditAsync(AddLobby);

        Assert.AreEqual(LayerStackErrorCode.InvalidDocument, service.Diagnostic!.Code);
        Assert.AreEqual(LayerStackErrorCode.InvalidDocument, edit.Error!.Code);
        Assert.AreEqual(1, service.Current.Version);
    }

    [TestMethod]
    public async Task C742_an_Output_json_that_is_not_JSON_gives_InvalidDocument_and_other_sections_still_load()
    {
        string root = CreateRoot();
        File.WriteAllText(OutputPath(root), "{ this is not json");
        File.WriteAllText(Path.Combine(root, "Configurations", "Show.json"), """{"deckViewMode":"list"}""");
        var (config, service) = await CreateAsync(root);

        await service.ReloadAsync();

        Assert.AreEqual(LayerStackErrorCode.InvalidDocument, service.Diagnostic!.Code);
        Assert.IsNotNull(config.OutputLoadError);
        Assert.AreEqual("list", config.Show.DeckViewMode);
    }

    [TestMethod]
    public async Task C742_a_missing_Output_json_is_not_an_error()
    {
        var (config, service) = await CreateAsync(CreateRoot());

        await service.ReloadAsync();

        Assert.IsNull(config.OutputLoadError);
        Assert.IsNull(service.Diagnostic);
    }

    [TestMethod]
    public async Task C742_fixing_the_file_and_reloading_clears_the_diagnostic()
    {
        string root = CreateRoot();
        File.WriteAllText(OutputPath(root), "{ this is not json");
        var (_, service) = await CreateAsync(root);
        await service.ReloadAsync();
        File.WriteAllText(OutputPath(root), "{}");

        await service.ReloadAsync();

        Assert.IsNull(service.Diagnostic);
        Assert.IsTrue((await service.ApplyEditAsync(AddLobby)).IsSuccess);
    }

    [TestMethod]
    public async Task C742_ResetToDefault_replaces_an_invalid_file_clears_the_diagnostic_and_raises_events()
    {
        string root = CreateRoot();
        File.WriteAllText(OutputPath(root), """{"layerStack":{"version":3,"layers":[]}}""");
        var (_, service) = await CreateAsync(root);
        await service.ReloadAsync();
        int changed = 0;
        int diagnostic = 0;
        service.Changed += (_, _) => changed++;
        service.DiagnosticChanged += (_, _) => diagnostic++;

        LayerStackResult result = await service.ResetToDefaultAsync();

        Assert.IsTrue(result.IsSuccess);
        Assert.IsNull(service.Diagnostic);
        Assert.AreEqual(1, changed);
        Assert.AreEqual(1, diagnostic);
        var (_, reloaded) = await CreateAsync(root);
        await reloaded.ReloadAsync();
        Assert.IsNull(reloaded.Diagnostic);
        Assert.AreEqual(service.Current.Version, reloaded.Current.Version);
    }

    [TestMethod]
    public async Task C742_ResetToDefault_removes_custom_layers_default_targets_and_their_routes()
    {
        var (config, service) = await CreateAsync(CreateRoot());
        await service.ApplyEditAsync(AddLobby);
        await service.ApplyEditAsync(stack => LayerStackEdits.SetDefaultTarget(stack, LayerContentKinds.Slide, new LayerId("custom-lobby")));
        LayerStackDiff? diff = null;
        service.Changed += (_, args) => diff = args.Diff;

        LayerStackResult result = await service.ResetToDefaultAsync();

        Assert.IsTrue(result.IsSuccess);
        Assert.IsNull(service.Current.Find(new LayerId("custom-lobby")));
        Assert.IsEmpty(service.Current.DefaultTargets);
        CollectionAssert.Contains(diff!.LayersToClear.Select(static id => id.Value).ToList(), "custom-lobby");
        Assert.IsNull(config.Output.LayerStack!.DefaultTargets);
    }

    [TestMethod]
    public async Task C742_ResetToDefault_with_a_failed_write_gives_IoFailed_and_keeps_the_stack()
    {
        string root = CreateRoot();
        var (_, service) = await CreateAsync(root);
        await service.ApplyEditAsync(AddLobby);
        File.Delete(OutputPath(root));
        Directory.CreateDirectory(OutputPath(root));

        LayerStackResult result = await service.ResetToDefaultAsync();

        Assert.AreEqual(LayerStackErrorCode.IoFailed, result.Error!.Code);
        Assert.IsNotNull(service.Current.Find(new LayerId("custom-lobby")));
    }

    [TestMethod]
    public async Task I154_Changed_events_arrive_in_edit_order_for_concurrent_edits()
    {
        var (_, service) = await CreateAsync(CreateRoot());
        List<int> versions = [];
        service.Changed += (_, args) =>
        {
            lock (versions)
                versions.Add(args.After.Version);
        };

        await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Task.Run(() => service.ApplyEditAsync(stack =>
            LayerStackEdits.AddCustom(stack, new LayerId($"custom-l{i}"), $"L{i}", LayerContentKinds.Slide, LayerOccupancy.Single, 0)))));
        // A last call lets the drain finish when another thread was raising.
        await service.ApplyEditAsync(stack => LayerStackEdits.Rename(stack, new LayerId("custom-l0"), "Zero"));

        lock (versions)
        {
            CollectionAssert.AreEqual(versions.OrderBy(static v => v).ToList(), versions);
            Assert.AreEqual(13, versions.Count);
        }
    }

    [TestMethod]
    public async Task I154_a_handler_that_edits_does_not_deadlock_and_its_event_comes_after()
    {
        var (_, service) = await CreateAsync(CreateRoot());
        List<int> versions = [];
        service.Changed += (_, args) =>
        {
            versions.Add(args.After.Version);
            if (args.After.Version == 2)
                service.ApplyEditAsync(stack => LayerStackEdits.Rename(stack, new LayerId("custom-lobby"), "Again")).GetAwaiter().GetResult();
        };

        await service.ApplyEditAsync(AddLobby);

        CollectionAssert.AreEqual(new[] { 2, 3 }, versions);
    }

    [TestMethod]
    public async Task C741_a_saved_default_target_validates_against_the_schema_and_survives_a_reload()
    {
        string root = CreateRoot();
        var (_, service) = await CreateAsync(root);
        await service.ApplyEditAsync(AddLobby);
        await service.ApplyEditAsync(stack => LayerStackEdits.SetDefaultTarget(stack, LayerContentKinds.Slide, new LayerId("custom-lobby")));

        using System.Text.Json.JsonDocument file = System.Text.Json.JsonDocument.Parse(File.ReadAllText(OutputPath(root)));
        string section = file.RootElement.GetProperty("layerStack").GetRawText();
        var (_, reloaded) = await CreateAsync(root);
        await reloaded.ReloadAsync();

        Assert.IsEmpty(ChurchPresenter.App.Tests.Schemas.SchemaSet.Validate("output.layer-stack.schema.json", section));
        Assert.AreEqual(new LayerId("custom-lobby"), reloaded.Current.DefaultTargets[LayerContentKinds.Slide]);
    }
}
