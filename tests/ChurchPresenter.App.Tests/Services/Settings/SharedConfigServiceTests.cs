using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Stage;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Settings;

/// <summary>
/// Tests for portable shared configuration files under the managed content root.
/// </summary>
[TestClass]
public sealed class SharedConfigServiceTests
{
    [TestMethod]
    public async Task SaveAsync_and_LoadAsync_roundtrips_portable_stage_configuration()
    {
        string root = CreateRoot();
        SharedConfigService service = CreateService(root);
        service.UpdateStage(stage =>
        {
            stage.Layouts =
            [
                new StageLayout
                {
                    Id = "confidence",
                    Name = "Confidence",
                    Elements =
                    [
                        new StageLayoutElement
                        {
                            Id = "current",
                            Kind = StageLayoutElementKind.CurrentSlideText,
                            Label = "Current",
                        },
                        new StageLayoutElement
                        {
                            Id = "timer",
                            Kind = StageLayoutElementKind.Timer,
                            SourceId = "service-start",
                        },
                    ],
                },
            ];
            stage.DefaultLayoutIdsByScreenId["stage"] = "confidence";
        });

        await service.SaveAsync();

        SharedConfigService loaded = CreateService(root);
        await loaded.LoadAsync();

        Assert.ContainsSingle(layout => layout.Id == "confidence", loaded.Stage.Layouts);
        Assert.HasCount(2, loaded.Stage.Layouts[0].Elements);
        Assert.IsTrue(loaded.Stage.DefaultLayoutIdsByScreenId.ContainsKey("stage"));
        Assert.AreEqual("confidence", loaded.Stage.DefaultLayoutIdsByScreenId["stage"]);
    }

    [TestMethod]
    public async Task LoadAsync_missing_stage_file_uses_portable_defaults()
    {
        SharedConfigService service = CreateService(CreateRoot());

        await service.LoadAsync();

        Assert.AreEqual(1, service.Stage.SchemaVersion);
        Assert.IsEmpty(service.Stage.Layouts);
        Assert.IsEmpty(service.Stage.DefaultLayoutIdsByScreenId);
    }

    [TestMethod]
    public async Task SaveAsync_and_LoadAsync_roundtrips_portable_output_looks()
    {
        string root = CreateRoot();
        SharedConfigService service = CreateService(root);
        service.UpdateOutput(output =>
        {
            output.Looks =
            [
                new OutputLookDefinition
                {
                    Id = "custom",
                    Name = "Custom",
                    Routes =
                    [
                        new OutputLookFeedRouting
                        {
                            FeedId = OutputFeedIds.Stream,
                            Slide = true,
                            Media = false,
                        },
                    ],
                },
            ];
        });

        await service.SaveAsync();

        SharedConfigService loaded = CreateService(root);
        await loaded.LoadAsync();

        Assert.ContainsSingle(look => look.Id == "custom", loaded.Output.Looks);
        Assert.IsFalse(Assert.ContainsSingle(route => route.FeedId == OutputFeedIds.Stream, loaded.Output.Looks[0].Routes).Media);
    }

    [TestMethod]
    public async Task SaveAsync_and_LoadAsync_roundtrips_portable_support_boundaries()
    {
        string root = CreateRoot();
        SharedConfigService service = CreateService(root);
        service.UpdateOutput(output =>
        {
            output.LogicalScreens.Add(new LogicalScreenDefinition { Id = "main", Name = "Main", Kind = "audience" });
            output.Looks.Add(new OutputLookDefinition
            {
                Id = "stream",
                Name = "Stream",
                ClearGroups =
                [
                    new OutputLookClearGroupDefinition { Id = "lyrics", Name = "Lyrics", Layers = ["slide", "messages"] },
                ],
            });
        });
        service.UpdateShow(show =>
        {
            show.Timers.Add(new ShowTimerDefinition { Id = "countdown", Name = "Countdown", DurationSeconds = 300 });
            show.Messages.Add(new ShowMessageDefinition { Id = "welcome", Name = "Welcome", Template = "Welcome {{name}}" });
            show.Props.Add(new ShowPropDefinition { Id = "qr", Name = "QR", AssetReference = "Media/Files/qr.png" });
            show.Macros.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["schemaVersion"] = 2,
                ["id"] = "clear",
                ["name"] = "Clear",
                ["futureField"] = new System.Text.Json.Nodes.JsonObject { ["k"] = 1 },
            });
        });
        service.UpdateSupport(support =>
        {
            support.ThemeBindings.Add(new ThemeBindingDefinition { SurfaceId = "stream", ThemeId = "lower-third" });
            support.Labels.Add(new SupportLabelDefinition { Id = "worship", Name = "Worship" });
        });

        await service.SaveAsync();

        SharedConfigService loaded = CreateService(root);
        await loaded.LoadAsync();

        Assert.ContainsSingle(screen => screen.Id == "main", loaded.Output.LogicalScreens);
        Assert.ContainsSingle(group => group.Id == "lyrics", loaded.Output.Looks.Single().ClearGroups);
        Assert.ContainsSingle(timer => timer.Id == "countdown", loaded.Show.Timers);
        Assert.ContainsSingle(message => message.Id == "welcome", loaded.Show.Messages);
        Assert.ContainsSingle(prop => prop.Id == "qr", loaded.Show.Props);
        System.Text.Json.Nodes.JsonObject macro = Assert.ContainsSingle(loaded.Show.Macros);
        Assert.AreEqual("clear", macro["id"]?.GetValue<string>());
        Assert.AreEqual(2, macro["schemaVersion"]?.GetValue<int>());
        Assert.AreEqual(1, macro["futureField"]?["k"]?.GetValue<int>(), "a save by another service keeps macro fields it does not know (C801)");
        Assert.ContainsSingle(binding => binding.ThemeId == "lower-third", loaded.Support.ThemeBindings);
        Assert.ContainsSingle(label => label.Id == "worship", loaded.Support.Labels);
    }

    [TestMethod]
    public async Task C742_TrySaveAsync_reports_an_Output_write_failure_and_SaveAsync_still_swallows_it()
    {
        string root = CreateRoot();
        SharedConfigService service = CreateService(root);
        Directory.CreateDirectory(Path.Combine(root, "Configurations", "Output.json"));

        ConfigSaveResult result = await service.TrySaveAsync();
        await service.SaveAsync();

        Assert.IsFalse(result.Succeeded);
        Assert.IsTrue(result.OutputFailed);
        CollectionAssert.AreEqual(new[] { "Output" }, result.FailedFiles.ToList());
        Assert.IsTrue(File.Exists(Path.Combine(root, "Configurations", "Show.json")));
    }

    [TestMethod]
    public async Task C742_TrySaveAsync_succeeds_on_a_writable_folder()
    {
        SharedConfigService service = CreateService(CreateRoot());

        Assert.IsTrue((await service.TrySaveAsync()).Succeeded);
    }

    [TestMethod]
    public async Task C742_LoadAsync_sets_OutputLoadError_only_for_a_file_that_cannot_be_used()
    {
        string root = CreateRoot();
        SharedConfigService service = CreateService(root);
        await service.LoadAsync();
        Assert.IsNull(service.OutputLoadError);

        File.WriteAllText(Path.Combine(root, "Configurations", "Output.json"), "not json");
        await service.LoadAsync();

        Assert.IsNotNull(service.OutputLoadError);
        Assert.IsEmpty(service.Output.Looks);
    }

    private static SharedConfigService CreateService(string root)
    {
        return new SharedConfigService(
            TestContentPaths.Create(root),
            NullLogger<SharedConfigService>.Instance);
    }

    private static string CreateRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, "Configurations"));
        return root;
    }
}