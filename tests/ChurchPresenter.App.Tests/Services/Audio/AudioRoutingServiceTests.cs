using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Audio;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Audio;

/// <summary>Audio routing persistence, migration and mute (I161) over the real shared-config service and real files.</summary>
[TestClass]
public sealed class AudioRoutingServiceTests
{
    private static readonly AudioOutputId Stage = new("output-stage");

    private static string CreateRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Configurations"));
        return root;
    }

    private static string AudioPath(string root) => Path.Combine(root, "Configurations", "Audio.json");

    private static string OutputPath(string root) => Path.Combine(root, "Configurations", "Output.json");

    private static SharedConfigService CreateConfig(string root) =>
        new(TestContentPaths.Create(root), NullLogger<SharedConfigService>.Instance);

    private static AudioRoutingService CreateService(ISharedConfigService config) =>
        new(config, NullLogger<AudioRoutingService>.Instance);

    private static async Task<(AudioRoutingService Service, SharedConfigService Config)> LoadedAsync(string root)
    {
        SharedConfigService config = CreateConfig(root);
        await config.LoadAsync();
        AudioRoutingService service = CreateService(config);
        await service.LoadAsync();
        return (service, config);
    }

    private static void WriteOutputWithLegacy(string root, string audioEnabled) =>
        File.WriteAllText(
            OutputPath(root),
            "{\"layerStack\":{\"version\":1,\"audioEnabled\":" + audioEnabled + ",\"layers\":[]}}");

    [TestMethod]
    public async Task I161_an_Audio_json_that_is_not_JSON_is_kept_byte_identical_and_edits_are_refused()
    {
        string root = CreateRoot();
        const string broken = "{ \"version\": 2, \"outputs\": [";
        File.WriteAllText(AudioPath(root), broken);

        (AudioRoutingService service, _) = await LoadedAsync(root);
        AudioRoutingResult edit = await service.ApplyEditAsync(r => AudioRoutingEdits.AddOutput(r, "Stage"));

        Assert.IsNotNull(service.Diagnostic);
        Assert.IsFalse(edit.IsSuccess);
        Assert.AreEqual(broken, File.ReadAllText(AudioPath(root)));
    }

    [TestMethod]
    public async Task I161_the_migration_never_saves_over_an_Output_json_that_did_not_load()
    {
        string root = CreateRoot();
        const string broken = "{ \"layerStack\": { \"audioEnabled\": false, ";
        File.WriteAllText(OutputPath(root), broken);

        (AudioRoutingService service, _) = await LoadedAsync(root);

        Assert.AreEqual(AudioOutputId.Main, service.Current.AudioBin);
        Assert.AreEqual(broken, File.ReadAllText(OutputPath(root)));
        Assert.IsFalse(File.Exists(AudioPath(root)));
    }

    [TestMethod]
    public void I161_Current_is_the_default_before_LoadAsync()
    {
        AudioRoutingService service = CreateService(CreateConfig(CreateRoot()));

        Assert.AreEqual(1, service.Current.Version);
        Assert.AreEqual(AudioOutputId.Main, service.Current.AudioBin);
        Assert.IsNull(service.Diagnostic);
    }

    [TestMethod]
    public async Task I161_with_no_file_and_no_legacy_field_the_default_is_saved_once()
    {
        string root = CreateRoot();

        (AudioRoutingService service, _) = await LoadedAsync(root);

        Assert.AreEqual(AudioOutputId.Main, service.Current.AudioBin);
        Assert.IsTrue(File.Exists(AudioPath(root)));
        var stored = System.Text.Json.JsonSerializer.Deserialize<AudioRoutingDocument>(File.ReadAllText(AudioPath(root)))!;
        Assert.AreEqual(1, stored.Version);
        Assert.AreEqual("main", stored.AudioBin);
    }

    [TestMethod]
    public async Task I161_the_old_audioEnabled_false_becomes_audio_bin_off_and_the_old_field_is_removed_from_Output_json()
    {
        string root = CreateRoot();
        WriteOutputWithLegacy(root, "false");

        (AudioRoutingService service, SharedConfigService config) = await LoadedAsync(root);

        Assert.IsNull(service.Current.AudioBin);
        Assert.IsNull(config.Output.LayerStack!.LegacyAudioEnabled);
        Assert.IsFalse(File.ReadAllText(OutputPath(root)).Contains("audioEnabled", StringComparison.Ordinal));
        StringAssert.Contains(File.ReadAllText(AudioPath(root)), "off");

        // A new instance reads the saved file and does not migrate again.
        (AudioRoutingService again, _) = await LoadedAsync(root);
        Assert.IsNull(again.Current.AudioBin);
    }

    [TestMethod]
    public async Task I161_the_old_audioEnabled_true_gives_the_default_and_the_old_field_is_removed()
    {
        string root = CreateRoot();
        WriteOutputWithLegacy(root, "true");

        (AudioRoutingService service, _) = await LoadedAsync(root);

        Assert.AreEqual(AudioOutputId.Main, service.Current.AudioBin);
        Assert.IsFalse(File.ReadAllText(OutputPath(root)).Contains("audioEnabled", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task I161_a_stored_Audio_json_wins_and_a_left_over_old_field_is_still_cleared()
    {
        string root = CreateRoot();
        (AudioRoutingService first, _) = await LoadedAsync(root);
        await first.ApplyEditAsync(r => AudioRoutingEdits.SetAudioBin(r, null));
        WriteOutputWithLegacy(root, "true");

        (AudioRoutingService second, _) = await LoadedAsync(root);

        Assert.IsNull(second.Current.AudioBin, "the stored file is not replaced by the legacy value");
        Assert.IsFalse(File.ReadAllText(OutputPath(root)).Contains("audioEnabled", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task I161_an_invalid_Audio_json_sets_the_Diagnostic_keeps_the_file_and_refuses_edits()
    {
        string root = CreateRoot();
        const string bad = "{\"version\":1,\"outputs\":[{\"id\":\"speakers\",\"name\":\"X\",\"volume\":1}]}";
        File.WriteAllText(AudioPath(root), bad);

        (AudioRoutingService service, _) = await LoadedAsync(root);
        AudioRoutingResult edit = await service.ApplyEditAsync(r => AudioRoutingEdits.AddOutput(r, "Stage"));

        Assert.IsNotNull(service.Diagnostic);
        Assert.AreEqual(1, service.Current.Outputs.Count, "the default routing runs");
        Assert.IsFalse(edit.IsSuccess);
        Assert.AreEqual(AudioRoutingErrorCode.InvalidDocument, edit.Error!.Code);
        Assert.AreEqual(bad, File.ReadAllText(AudioPath(root)), "the file is not overwritten");
    }

    [TestMethod]
    public async Task I161_an_edit_is_saved_raises_Changed_after_the_save_and_survives_a_new_instance()
    {
        string root = CreateRoot();
        (AudioRoutingService service, _) = await LoadedAsync(root);
        int raised = 0;
        bool savedWhenRaised = false;
        service.Changed += (_, _) =>
        {
            raised++;
            savedWhenRaised = File.ReadAllText(AudioPath(root)).Contains("output-stage", StringComparison.Ordinal);
        };

        AudioRoutingResult result = await service.ApplyEditAsync(r => AudioRoutingEdits.AddOutput(r, "Stage"));

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual(1, raised);
        Assert.IsTrue(savedWhenRaised);
        Assert.AreSame(result.Routing, service.Current);

        (AudioRoutingService reloaded, _) = await LoadedAsync(root);
        Assert.IsNotNull(reloaded.Current.Find(Stage));
    }

    [TestMethod]
    public async Task I161_a_refused_edit_changes_nothing_and_raises_no_event()
    {
        (AudioRoutingService service, _) = await LoadedAsync(CreateRoot());
        int raised = 0;
        service.Changed += (_, _) => raised++;
        AudioRoutingDefinition before = service.Current;

        AudioRoutingResult result = await service.ApplyEditAsync(r => AudioRoutingEdits.RemoveOutput(r, AudioOutputId.Main));

        Assert.AreEqual(AudioRoutingErrorCode.MainChanged, result.Error!.Code);
        Assert.AreSame(before, service.Current);
        Assert.AreEqual(0, raised);
    }

    [TestMethod]
    public async Task I161_a_failed_save_rolls_back_the_document_and_returns_an_error()
    {
        string root = CreateRoot();
        SharedConfigService inner = CreateConfig(root);
        await inner.LoadAsync();
        var config = new FailingAudioSaveConfig(inner);
        AudioRoutingService service = CreateService(config);
        await service.LoadAsync();
        int versionBefore = config.Audio.Version;
        AudioRoutingDefinition before = service.Current;
        config.FailAudio = true;
        int raised = 0;
        service.Changed += (_, _) => raised++;

        AudioRoutingResult result = await service.ApplyEditAsync(r => AudioRoutingEdits.AddOutput(r, "Stage"));

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual(AudioRoutingErrorCode.IoFailed, result.Error!.Code);
        Assert.AreSame(before, service.Current);
        Assert.AreEqual(versionBefore, config.Audio.Version);
        Assert.HasCount(1, config.Audio.Outputs);
        Assert.AreEqual(0, raised);
    }

    [TestMethod]
    public async Task I161_mute_is_session_state_raises_Changed_and_is_never_stored()
    {
        string root = CreateRoot();
        (AudioRoutingService service, _) = await LoadedAsync(root);
        await service.ApplyEditAsync(r => AudioRoutingEdits.AddOutput(r, "Stage"));
        string fileBefore = File.ReadAllText(AudioPath(root));
        int raised = 0;
        service.Changed += (_, _) => raised++;

        service.SetMuted(Stage, true);
        service.SetMuted(Stage, true);

        Assert.IsTrue(service.IsMuted(Stage));
        Assert.AreEqual(1, raised, "an unchanged mute raises nothing");
        Assert.AreEqual(fileBefore, File.ReadAllText(AudioPath(root)));
        Assert.AreEqual(1d, service.Resolve(new LayerId(BuiltInLayerIds.Media)).Gain, "Main is not muted");

        service.SetMuted(Stage, false);
        Assert.IsFalse(service.IsMuted(Stage));
        Assert.AreEqual(2, raised);

        (AudioRoutingService fresh, _) = await LoadedAsync(root);
        Assert.IsFalse(fresh.IsMuted(Stage));
    }

    [TestMethod]
    public async Task I161_SetMuted_on_an_unknown_output_is_ignored()
    {
        (AudioRoutingService service, _) = await LoadedAsync(CreateRoot());
        int raised = 0;
        service.Changed += (_, _) => raised++;

        service.SetMuted(Stage, true);

        Assert.IsFalse(service.IsMuted(Stage));
        Assert.AreEqual(0, raised);
    }

    [TestMethod]
    public async Task I161_removing_an_output_drops_its_mute_and_Resolve_uses_the_mute_set()
    {
        (AudioRoutingService service, _) = await LoadedAsync(CreateRoot());
        var media = new LayerId(BuiltInLayerIds.Media);
        await service.ApplyEditAsync(r => AudioRoutingEdits.AddOutput(r, "Stage"));
        await service.ApplyEditAsync(r => AudioRoutingEdits.SetLayerRoute(r, media, Stage));
        service.SetMuted(Stage, true);

        Assert.AreEqual(new ResolvedAudioRoute(Stage, 0d), service.Resolve(media));

        await service.ApplyEditAsync(r => AudioRoutingEdits.RemoveOutput(r, Stage));
        Assert.IsFalse(service.IsMuted(Stage));
        Assert.AreEqual(new ResolvedAudioRoute(AudioOutputId.Main, 1d), service.Resolve(media));

        // The mute does not come back when an output with the same id is added again.
        await service.ApplyEditAsync(r => AudioRoutingEdits.AddOutput(r, "Stage"));
        Assert.IsFalse(service.IsMuted(Stage));
    }

    /// <summary>Wraps the real config; <see cref="FailAudio"/> makes TrySaveAsync report Audio.json as not written.</summary>
    private sealed class FailingAudioSaveConfig(ISharedConfigService inner) : ISharedConfigService
    {
        public bool FailAudio { get; set; }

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
        public Task SaveAsync(CancellationToken cancellationToken = default) => inner.SaveAsync(cancellationToken);

        public async Task<ConfigSaveResult> TrySaveAsync(CancellationToken cancellationToken = default)
        {
            ConfigSaveResult real = await inner.TrySaveAsync(cancellationToken);
            return FailAudio ? new ConfigSaveResult(["Audio"]) : real;
        }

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
