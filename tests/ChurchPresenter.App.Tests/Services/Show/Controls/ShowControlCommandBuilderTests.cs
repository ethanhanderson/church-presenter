using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Settings;
using ChurchPresenter.Services.Show.Controls;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Controls;

/// <summary>Contract tests for <see cref="ShowControlCommandBuilder"/> (C813): read-only, null for an unknown id, the caller stamps the correlation id.</summary>
[TestClass]
public sealed class ShowControlCommandBuilderTests
{
    private static readonly LiveCommandSource MacroSource = new() { Kind = LiveCommandSourceKind.Macro };

    [TestMethod]
    public async Task BuildMessage_replaces_tokens_and_lets_a_supplied_value_override_the_default()
    {
        (ShowControlCommandBuilder builder, SharedConfigService config, _) = await CreateAsync();
        config.Show.Messages.Add(new ShowMessageDefinition
        {
            Id = "welcome",
            Name = "Welcome",
            Template = "Welcome [name] to {place}",
            Tokens =
            [
                new ShowMessageTokenDefinition { Id = "name", Name = "name", DefaultValue = "guest" },
                new ShowMessageTokenDefinition { Id = "place", Name = "place" },
            ],
        });

        LiveCommand? withDefault = builder.BuildMessage("WELCOME", null, MacroSource);
        LiveCommand? withValue = builder.BuildMessage("welcome", new Dictionary<string, string> { ["NAME"] = "NCBF", ["place"] = "church" }, MacroSource);

        Assert.AreEqual("Welcome guest to ", withDefault!.Overlay!.Text);
        Assert.AreEqual("Welcome NCBF to church", withValue!.Overlay!.Text);
        Assert.AreEqual(LiveCommandKind.SetOverlayState, withValue.Kind);
        Assert.AreEqual(OverlayContentKind.Message, withValue.Overlay.Kind);
        Assert.IsTrue(withValue.Overlay.IsVisible);
        Assert.AreEqual(MacroSource, withValue.Source);
        Assert.IsNull(builder.BuildMessage("missing", null, MacroSource));
        Assert.IsNull(builder.BuildMessage(" ", null, MacroSource));
    }

    [TestMethod]
    public async Task BuildHideMessage_is_not_visible_and_keeps_the_message_id()
    {
        (ShowControlCommandBuilder builder, SharedConfigService config, _) = await CreateAsync();
        config.Show.Messages.Add(new ShowMessageDefinition { Id = "welcome", Name = "Welcome", Template = "Hi" });

        LiveCommand? hide = builder.BuildHideMessage("Welcome", MacroSource);

        Assert.IsFalse(hide!.Overlay!.IsVisible);
        Assert.AreEqual("welcome", hide.Overlay.Id);
        Assert.IsNull(builder.BuildHideMessage("missing", MacroSource));
    }

    [TestMethod]
    public async Task BuildProp_carries_text_payload_and_the_stored_transition_and_toggles_visibility()
    {
        (ShowControlCommandBuilder builder, SharedConfigService config, _) = await CreateAsync();
        config.Show.Props.Add(new ShowPropDefinition
        {
            Id = "bug",
            Name = "Bug",
            Text = "Live",
            AssetReference = "media/bug.png",
            Transition = new SlideTransition { Type = "dissolve", Duration = 750 },
        });

        LiveCommand? show = builder.BuildProp("BUG", true, MacroSource);
        LiveCommand? hide = builder.BuildProp("bug", false, MacroSource);

        Assert.IsTrue(show!.Overlay!.IsVisible);
        Assert.IsFalse(hide!.Overlay!.IsVisible);
        Assert.AreEqual("Live", show.Overlay.Text);
        Assert.AreEqual("media/bug.png", show.Overlay.Payload!.SourceReference);
        Assert.IsNotNull(show.Transition);
        Assert.AreEqual("dissolve", show.Transition.Type);
        Assert.AreEqual(TimeSpan.FromMilliseconds(750), show.Transition.Duration);
        Assert.IsNull(builder.BuildProp("missing", true, MacroSource));
    }

    [TestMethod]
    public async Task BuildLook_returns_SetLook_for_a_stored_Look_and_writes_nothing()
    {
        (ShowControlCommandBuilder builder, SharedConfigService config, FakeOutputTopologyService topology) = await CreateAsync();
        topology.AudienceScreens = [new OutputFeedDefinition { Id = "main", DisplayName = "Main" }];
        config.Output.Looks.Add(new OutputLookDefinition
        {
            Id = "worship",
            Name = "Worship",
            Routes = [new OutputLookFeedRouting { FeedId = "main", Layers = OutputRoutingDefaults.CreateDefaultLook(topology.AudienceScreens).Routes[0].Layers }],
        });
        int looksBefore = config.Output.Looks.Count;

        LiveCommand? command = builder.BuildLook("WORSHIP", MacroSource);

        Assert.AreEqual(LiveCommandKind.SetLook, command!.Kind);
        Assert.AreEqual("worship", command.Look!.Id);
        Assert.AreEqual("main", Assert.ContainsSingle(command.Look.ScreenRoutes).ScreenId);
        Assert.AreEqual(MacroSource, command.Source);
        Assert.AreEqual(looksBefore, config.Output.Looks.Count);
        Assert.IsNull(builder.BuildLook("missing", MacroSource));
    }

    [TestMethod]
    public async Task BuildStageMessage_is_visible_only_for_a_show_with_text()
    {
        (ShowControlCommandBuilder builder, _, _) = await CreateAsync();

        LiveCommand shown = builder.BuildStageMessage("Wrap up", true, MacroSource);
        LiveCommand hidden = builder.BuildStageMessage("Wrap up", false, MacroSource);
        LiveCommand emptyShow = builder.BuildStageMessage(null, true, MacroSource);

        Assert.AreEqual("stage-message", shown.Overlay!.Id);
        Assert.AreEqual(OverlayContentKind.StageMessage, shown.Overlay.Kind);
        Assert.IsTrue(shown.Overlay.IsVisible);
        Assert.AreEqual("Wrap up", shown.Overlay.Text);
        Assert.IsFalse(hidden.Overlay!.IsVisible);
        Assert.AreEqual(string.Empty, hidden.Overlay.Text);
        Assert.IsFalse(emptyShow.Overlay!.IsVisible);
        Assert.AreEqual(string.Empty, emptyShow.Overlay.Text);
    }

    private static async Task<(ShowControlCommandBuilder Builder, SharedConfigService Config, FakeOutputTopologyService Topology)> CreateAsync()
    {
        (ShowControlCommandBuilder builder, SharedConfigService config, FakeOutputTopologyService topology, _) = await CreateWithSettingsAsync();
        return (builder, config, topology);
    }

    private static async Task<(ShowControlCommandBuilder Builder, SharedConfigService Config, FakeOutputTopologyService Topology, SettingsService Settings)> CreateWithSettingsAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        SharedConfigService config = new(paths, NullLogger<SharedConfigService>.Instance);
        SettingsService settings = new(paths, config, new MachineStateService(paths, NullLogger<MachineStateService>.Instance), NullLogger<SettingsService>.Instance);
        await config.LoadAsync();
        await settings.LoadAsync();
        FakeOutputTopologyService topology = new();
        return (new ShowControlCommandBuilder(config, settings, new FakeLayerStackService(), topology), config, topology, settings);
    }
}
