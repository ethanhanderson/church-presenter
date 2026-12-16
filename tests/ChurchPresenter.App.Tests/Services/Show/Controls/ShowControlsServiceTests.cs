using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Pipeline;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Controls;

[TestClass]
public sealed class ShowControlsServiceTests
{
    [TestMethod]
    public async Task SaveAudioPlaylistAsync_persists_portable_audio_bin_definition()
    {
        TestContext context = await TestContext.CreateAsync();
        ShowControlsService service = context.CreateService();

        ShowAudioPlaylistDefinition saved = await service.SaveAudioPlaylistAsync(new ShowAudioPlaylistDefinition
        {
            Name = "Walk In",
            ItemIds = ["track-1"],
            Shuffle = true,
            TransitionSeconds = 1.25,
        });

        await context.SharedConfig.LoadAsync();
        ShowAudioPlaylistDefinition playlist = Assert.ContainsSingle(context.SharedConfig.Show.AudioPlaylists);
        Assert.AreEqual(saved.Id, playlist.Id);
        Assert.AreEqual("Walk In", playlist.Name);
        Assert.AreSequenceEqual(new string[] { "track-1" }, playlist.ItemIds);
        Assert.IsTrue(playlist.Shuffle);
        Assert.AreEqual(1.25, playlist.TransitionSeconds);
    }

    [TestMethod]
    public async Task ShowMessageAsync_resolves_runtime_text_and_publishes_message_overlay()
    {
        TestContext context = await TestContext.CreateAsync();
        ShowControlsService service = context.CreateService();
        ShowMessageDefinition message = await service.SaveMessageAsync(new ShowMessageDefinition
        {
            Name = "Welcome",
            Template = "Welcome [name]",
            Tokens =
            [
                new ShowMessageTokenDefinition { Id = "name", Name = "name", DefaultValue = "guest" },
            ],
        });

        bool shown = await service.ShowMessageAsync(message.Id, [new ShowMessageRuntimeTokenValue("name", "NCBF")]);

        Assert.IsTrue(shown);
        Assert.IsNotNull(context.CueDispatcher.LastOverlay);
        Assert.AreEqual(OverlayContentKind.Message, context.CueDispatcher.LastOverlay!.Kind);
        Assert.IsTrue(context.CueDispatcher.LastOverlay.IsVisible);
        Assert.AreEqual("Welcome NCBF", context.CueDispatcher.LastOverlay.Text);
    }

    [TestMethod]
    public async Task TogglePropAsync_publishes_prop_overlay()
    {
        TestContext context = await TestContext.CreateAsync();
        ShowControlsService service = context.CreateService();
        ShowPropDefinition prop = await service.SavePropAsync(new ShowPropDefinition
        {
            Name = "Lower Third",
            Text = "Prayer Team",
        });

        bool toggled = await service.TogglePropAsync(prop.Id);

        Assert.IsTrue(toggled);
        Assert.IsNotNull(context.CueDispatcher.LastOverlay);
        Assert.AreEqual(OverlayContentKind.Prop, context.CueDispatcher.LastOverlay!.Kind);
        Assert.IsTrue(context.CueDispatcher.LastOverlay.IsVisible);
    }

    [TestMethod]
    public async Task TogglePropAsync_toggles_a_stored_prop_that_has_a_blank_id()
    {
        TestContext context = await TestContext.CreateAsync();
        context.SharedConfig.Show.Props.Add(new ShowPropDefinition { Id = string.Empty, Name = "Legacy", Text = "Hello" });
        await context.SharedConfig.SaveAsync();
        ShowControlsService service = context.CreateService();

        bool toggled = await service.TogglePropAsync(string.Empty);

        Assert.IsTrue(toggled);
        Assert.IsNotNull(context.CueDispatcher.LastOverlay);
        Assert.AreEqual("Hello", context.CueDispatcher.LastOverlay!.Text);
        Assert.IsFalse(string.IsNullOrWhiteSpace(context.CueDispatcher.LastOverlay.Id));
    }

    [TestMethod]
    public async Task TriggerAudioCueAsync_prepares_an_audio_lane_item_and_releases_the_audio_layer()
    {
        TestContext context = await TestContext.CreateAsync();
        FakeMediaLibraryService media = new()
        {
            GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>([new MediaLibraryItem { Id = "Song", Type = "video" }]),
        };
        FakeCuePreparationService preparation = new() { PrepareMediaCueHandler = _ => new PreparedMediaCue() };
        ShowControlsService service = context.CreateService(media, preparation);

        bool played = await service.TriggerAudioCueAsync("song");

        Assert.IsTrue(played);
        MediaLibraryItem prepared = Assert.ContainsSingle(preparation.PrepareMediaCueCalls);
        Assert.AreEqual("audio", prepared.Type);
        Assert.AreEqual(MediaPlaybackLayerTargetNames.Audio, prepared.CueDefaults.Target);
        Assert.IsFalse(prepared.CueDefaults.Muted);
        Assert.IsTrue(prepared.CueDefaults.Autoplay);
        Assert.AreEqual(500, prepared.CueDefaults.Transition?.Duration);
        Assert.AreEqual(1, context.CueDispatcher.DispatchMediaCueCount);
        Assert.AreEqual(BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Audio), context.CueDispatcher.LastMediaCueTarget);
        Assert.AreEqual(BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Audio), Assert.ContainsSingle(context.CueDispatcher.ReleasedLayers));
    }

    private sealed class TestContext
    {
        public required SharedConfigService SharedConfig { get; init; }

        public required SettingsService Settings { get; init; }

        public required FakeCueDispatcher CueDispatcher { get; init; }

        public required CuePipelineRuntime Runtime { get; init; }

        public static async Task<TestContext> CreateAsync()
        {
            string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
            var paths = TestContentPaths.Create(root);
            await paths.EnsureDocumentsLayoutAsync();
            SharedConfigService sharedConfig = new(paths, NullLogger<SharedConfigService>.Instance);
            SettingsService settings = new(paths, sharedConfig, new MachineStateService(paths, NullLogger<MachineStateService>.Instance), NullLogger<SettingsService>.Instance);
            await sharedConfig.LoadAsync();
            await settings.LoadAsync();

            FakeCueDispatcher cueDispatcher = new();
            CuePipelineRuntime runtime = PipelineTestRuntime.Create();

            return new TestContext
            {
                SharedConfig = sharedConfig,
                Settings = settings,
                CueDispatcher = cueDispatcher,
                Runtime = runtime,
            };
        }

        public ShowControlsService CreateService(FakeMediaLibraryService? media = null, FakeCuePreparationService? preparation = null) =>
            new(
                SharedConfig,
                Settings,
                media ?? new FakeMediaLibraryService(),
                preparation ?? new FakeCuePreparationService(),
                CueDispatcher,
                new FakeLiveSessionQueryService(),
                Runtime,
                new FakeOutputTopologyService(),
                new FakeStageLayoutRegistryService(),
                new FakeDeferredEffects(),
                new ShowControlCommandBuilder(SharedConfig, Settings, new FakeLayerStackService(), new FakeOutputTopologyService()));
    }

    private sealed class FakeLiveSessionQueryService : ILiveSessionQueryService
    {
        public event EventHandler<LiveSessionQueryChangedEventArgs>? Changed
        {
            add { }
            remove { }
        }

        public LiveSessionQuerySnapshot Current { get; } = LiveSessionQuerySnapshot.Empty;
    }

    private sealed class FakeOutputTopologyService : IOutputTopologyService
    {
#pragma warning disable CS0067
        public event EventHandler? Changed;
#pragma warning restore CS0067

        public IReadOnlyList<OutputFeedDefinition> AudienceScreens { get; } = [];

        public OutputTopologySnapshot GetSnapshot() => new();
    }

    private sealed class FakeStageLayoutRegistryService : IStageLayoutRegistryService
    {
        public IReadOnlyDictionary<string, StageLayout> GetLayouts() => new Dictionary<string, StageLayout>();

        public IReadOnlyDictionary<string, string> GetDefaultLayoutIdsByScreenId() => new Dictionary<string, string>();
    }
}
