using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Services.Output.Screens;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Output.Screens;

/// <summary>Screen configuration rules (INVARIANTS I20, I21, I147, I148, I149) over the real shared-config and machine-state services.</summary>
[TestClass]
public sealed class ScreenConfigurationServiceTests
{
    [TestMethod]
    public async Task I147_first_load_seeds_Main_and_Stage_from_the_legacy_monitor_ids()
    {
        Fixture fixture = Fixture.Create(FakeLocalDisplayCatalogService.Monitor(0), FakeLocalDisplayCatalogService.Monitor(1, "Projector", 1280, 720));
        fixture.Machine.UpdateOutputBinding(binding =>
        {
            binding.AudienceMonitorIds = ["1"];
            binding.StageMonitorIds = ["0"];
        });

        await fixture.Service.LoadAsync();

        Assert.HasCount(2, fixture.Service.Screens);
        ConfiguredScreen main = fixture.Service.Screens[0];
        ConfiguredScreen stage = fixture.Service.Screens[1];
        Assert.AreEqual("audience", main.Id);
        Assert.AreEqual(OutputScreenKind.Audience, main.Kind);
        Assert.AreEqual(ScreenArrangement.Single, main.Arrangement);
        Assert.AreEqual("device-1", main.Slots[0].DisplayKey);
        Assert.AreEqual(1280, main.CellWidth);
        Assert.AreEqual(720, main.CellHeight);
        Assert.AreEqual("stage", stage.Id);
        Assert.AreEqual(OutputScreenKind.Stage, stage.Kind);
        Assert.AreEqual("device-0", stage.Slots[0].DisplayKey);
    }

    [TestMethod]
    public async Task I147_seeding_is_idempotent_and_without_legacy_ids_uses_a_free_slot_and_full_hd()
    {
        Fixture fixture = Fixture.Create();

        await fixture.Service.LoadAsync();
        await fixture.Service.LoadAsync();

        Assert.HasCount(2, fixture.Service.Screens);
        Assert.IsNull(fixture.Service.Screens[0].Slots[0].DisplayKey);
        Assert.AreEqual(1920, fixture.Service.Screens[0].CellWidth);
        Assert.AreEqual(1080, fixture.Service.Screens[0].CellHeight);
    }

    [TestMethod]
    public void Screens_loads_lazily_when_LoadAsync_was_not_called()
    {
        Fixture fixture = Fixture.Create();

        Assert.HasCount(2, fixture.Service.Screens);
    }

    [TestMethod]
    public async Task I20_a_created_screen_id_does_not_derive_from_a_display()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();

        ConfiguredScreen created = await fixture.Service.CreateScreenAsync(OutputScreenKind.Audience, null);

        Assert.DoesNotContain("display", created.Id, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("screen-", created.Id);
        Assert.AreEqual("Audience 2", created.Name);

        ConfiguredScreen stage = await fixture.Service.CreateScreenAsync(OutputScreenKind.Stage, null);

        Assert.AreEqual("Stage 2", stage.Name);
    }

    [TestMethod]
    public async Task I147_assigning_a_display_to_a_second_slot_moves_it()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();

        await fixture.Service.AssignDisplayAsync("audience", 0, "display-a");
        await fixture.Service.AssignDisplayAsync("stage", 0, "display-a");

        Assert.IsNull(fixture.Service.Screens.Single(screen => screen.Id == "audience").Slots[0].DisplayKey);
        Assert.AreEqual("display-a", fixture.Service.Screens.Single(screen => screen.Id == "stage").Slots[0].DisplayKey);
    }

    [TestMethod]
    public async Task I21_assigning_a_ninth_distinct_display_is_rejected_and_changes_nothing()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();
        await fixture.Service.SetArrangementAsync("audience", new ScreenArrangement(ScreenArrangementType.Mirror));
        for (int slot = 0; slot < OutputCapacity.MaxUniqueOutputs; slot++)
            await fixture.Service.AssignDisplayAsync("audience", slot, $"display-{slot}");

        OutputCommandResult result = await fixture.Service.AssignDisplayAsync("stage", 0, "display-extra");

        Assert.AreEqual(OutputCommandError.OutputCapacityExceeded, result.Error);
        Assert.IsNull(fixture.Service.Screens.Single(screen => screen.Id == "stage").Slots[0].DisplayKey);
    }

    [TestMethod]
    public async Task I149_shrinking_an_arrangement_drops_assignments_outside_the_slot_range()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();
        await fixture.Service.SetArrangementAsync("audience", new ScreenArrangement(ScreenArrangementType.Grouped, 1, 2));
        await fixture.Service.AssignDisplayAsync("audience", 1, "display-b");

        await fixture.Service.SetArrangementAsync("audience", ScreenArrangement.Single);

        Assert.HasCount(1, fixture.Service.Screens.Single(screen => screen.Id == "audience").Slots);
        Assert.IsNull(fixture.Service.Screens.Single(screen => screen.Id == "audience").Slots[0].DisplayKey);
    }

    [TestMethod]
    public async Task I149_an_arrangement_that_fails_validation_is_rejected()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            fixture.Service.SetArrangementAsync("stage", new ScreenArrangement(ScreenArrangementType.Grouped, 1, 2)));
    }

    [TestMethod]
    public async Task I149_mirror_shows_assigned_slots_plus_one_free_slot()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();
        await fixture.Service.SetArrangementAsync("audience", new ScreenArrangement(ScreenArrangementType.Mirror));
        Assert.HasCount(1, fixture.Service.Screens[0].Slots);

        await fixture.Service.AssignDisplayAsync("audience", 0, "display-a");
        await fixture.Service.AssignDisplayAsync("audience", 1, "display-b");
        Assert.HasCount(3, fixture.Service.Screens[0].Slots);

        await fixture.Service.AssignDisplayAsync("audience", 0, null);
        Assert.HasCount(2, fixture.Service.Screens[0].Slots);
        Assert.AreEqual("display-b", fixture.Service.Screens[0].Slots[0].DisplayKey);
    }

    [TestMethod]
    public async Task I149_the_last_audience_screen_cannot_be_deleted()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => fixture.Service.DeleteScreenAsync("audience"));
    }

    [TestMethod]
    public async Task Deleting_a_screen_drops_its_assignments_and_its_look_routes()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();
        ConfiguredScreen extra = await fixture.Service.CreateScreenAsync(OutputScreenKind.Audience, "Lobby");
        await fixture.Service.AssignDisplayAsync(extra.Id, 0, "display-x");
        fixture.Shared.UpdateOutput(output => output.Looks.Add(new OutputLookDefinition
        {
            Id = "look-a",
            Name = "A",
            Routes = [new OutputLookFeedRouting { FeedId = extra.Id }, new OutputLookFeedRouting { FeedId = "audience" }],
        }));

        await fixture.Service.DeleteScreenAsync(extra.Id);

        Assert.DoesNotContain(screen => screen.Id == extra.Id, fixture.Service.Screens);
        Assert.DoesNotContain(item => item.ScreenId == extra.Id, fixture.Machine.OutputBinding.ScreenDisplays);
        Assert.AreSequenceEqual(new[] { "audience" }, fixture.Shared.Output.Looks.Single().Routes.Select(route => route.FeedId));
    }

    [TestMethod]
    public async Task I148_a_disconnected_assigned_display_keeps_its_slot_and_screen_id()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();
        await fixture.Service.AssignDisplayAsync("audience", 0, "display-gone");

        ScreenSlotAssignment slot = fixture.Service.Screens.Single(screen => screen.Id == "audience").Slots[0];

        Assert.AreEqual("display-gone", slot.DisplayKey);
        Assert.IsFalse(slot.IsConnected);
    }

    [TestMethod]
    public async Task I148_a_reconnected_display_fills_its_slot_again_by_key_with_its_last_known_name()
    {
        Fixture fixture = Fixture.Create(FakeLocalDisplayCatalogService.Monitor(1, "Projector"));
        await fixture.Service.AssignDisplayAsync("audience", 0, "device-1");
        fixture.Displays.Displays = [];

        ScreenSlotAssignment gone = fixture.Service.Screens[0].Slots[0];
        fixture.Displays.Displays = [FakeLocalDisplayCatalogService.Monitor(1, "Projector")];
        ScreenSlotAssignment back = fixture.Service.Screens[0].Slots[0];

        Assert.IsFalse(gone.IsConnected);
        Assert.AreEqual("Projector", gone.DisplayName);
        Assert.IsTrue(back.IsConnected);
    }

    [TestMethod]
    public async Task I147_assignments_persist_in_machine_state_and_screens_in_the_shared_config()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();
        ConfiguredScreen wall = await fixture.Service.CreateScreenAsync(OutputScreenKind.Audience, "Wall");
        await fixture.Service.SetArrangementAsync(wall.Id, new ScreenArrangement(ScreenArrangementType.Grouped, 1, 2));
        await fixture.Service.AssignDisplayAsync(wall.Id, 1, "display-b");

        Fixture reloaded = fixture.Reopen();
        await reloaded.Shared.LoadAsync();
        await reloaded.Machine.LoadAsync();
        await reloaded.Service.LoadAsync();

        ConfiguredScreen loaded = reloaded.Service.Screens.Single(screen => screen.Id == wall.Id);
        Assert.AreEqual("Wall", loaded.Name);
        Assert.AreEqual(new ScreenArrangement(ScreenArrangementType.Grouped, 1, 2), loaded.Arrangement);
        Assert.AreEqual("display-b", loaded.Slots[1].DisplayKey);
        string portable = await File.ReadAllTextAsync(Path.Combine(fixture.Root, "Configurations", "Output.json"));
        Assert.DoesNotContain("display-b", portable);
    }

    [TestMethod]
    public async Task Changed_is_raised_after_a_change()
    {
        Fixture fixture = Fixture.Create();
        await fixture.Service.LoadAsync();
        int raised = 0;
        fixture.Service.Changed += (_, _) => raised++;

        await fixture.Service.RenameScreenAsync("audience", "Sanctuary");

        Assert.AreEqual(1, raised);
        Assert.AreEqual("Sanctuary", fixture.Service.Screens[0].Name);
    }

    private sealed class Fixture
    {
        private Fixture(string root, FakeLocalDisplayCatalogService displays)
        {
            Root = root;
            Displays = displays;
            IContentDirectoryService paths = TestContentPaths.Create(root);
            Shared = new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance);
            Machine = new MachineStateService(paths, NullLogger<MachineStateService>.Instance);
            Service = new ScreenConfigurationService(Shared, Machine, displays);
        }

        public string Root { get; }

        public FakeLocalDisplayCatalogService Displays { get; }

        public SharedConfigService Shared { get; }

        public MachineStateService Machine { get; }

        public ScreenConfigurationService Service { get; }

        public static Fixture Create(params MonitorInfoDto[] displays)
        {
            string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "Configurations"));
            return new Fixture(root, new FakeLocalDisplayCatalogService(displays));
        }

        public Fixture Reopen() => new(Root, Displays);
    }
}
