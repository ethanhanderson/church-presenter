using ChurchPresenter.App.Tests.Backend.Layers;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Models.Output;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Output;

/// <summary>The "Default layers" rows and edits of the Layers page (C741), and the deck header chip (C743).</summary>
[TestClass]
public sealed class LayerStackEditorDefaultTargetsTests
{
    private static async Task<(LayerStackEditor Editor, LayerStackService Service)> CreateAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Configurations"));
        var config = new SharedConfigService(TestContentPaths.Create(root), NullLogger<SharedConfigService>.Instance);
        await config.LoadAsync();
        var service = new LayerStackService(config, NullLogger<LayerStackService>.Instance);
        return (new LayerStackEditor(service), service);
    }

    private static LayerContentChoice Choice(string label) =>
        LayerStackEditor.ContentChoices.Single(choice => choice.Label == label);

    [TestMethod]
    public async Task C741_only_a_kind_with_more_than_one_candidate_layer_has_a_row()
    {
        var (editor, _) = await CreateAsync();

        // Only Slide has two built-in candidates (Slide and Announcements).
        Assert.AreEqual(1, editor.DefaultTargetRows().Count);
        Assert.AreEqual(LayerContentKinds.Slide, editor.DefaultTargetRows()[0].Kind);

        await editor.AddAsync("Lobby media", Choice("Media and images"), true);
        await editor.AddAsync("Lobby props", Choice("Props"), true);

        CollectionAssert.AreEqual(
            new[] { LayerContentKinds.Slide, LayerContentKinds.Media, LayerContentKinds.Prop },
            editor.DefaultTargetRows().Select(static row => row.Kind).ToList());
    }

    [TestMethod]
    public async Task C741_candidates_list_the_built_in_layer_first_and_include_disabled_layers()
    {
        var (editor, _) = await CreateAsync();
        await editor.AddAsync("Lobby", Choice("Slides"), true);
        await editor.SetEnabledAsync(new LayerId("custom-lobby-1"), false);

        DefaultTargetRow row = editor.DefaultTargetRows().Single(static r => r.Kind == LayerContentKinds.Slide);

        Assert.AreEqual(BuiltInLayerIds.Slide, row.Candidates[0].Id.Value);
        Assert.IsTrue(row.Candidates.Any(static layer => layer.Id.Value == "custom-lobby-1" && !layer.IsEnabled));
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Slide), row.Selected);
    }

    [TestMethod]
    public async Task C741_SetDefaultTargetAsync_changes_the_selected_layer_and_null_returns_to_the_built_in_layer()
    {
        var (editor, service) = await CreateAsync();
        await editor.AddAsync("Lobby", Choice("Slides"), true);
        var lobby = new LayerId("custom-lobby-1");

        LayerStackResult set = await editor.SetDefaultTargetAsync(LayerContentKinds.Slide, lobby);

        Assert.IsTrue(set.IsSuccess);
        Assert.AreEqual(lobby, editor.DefaultTargetRows().Single(static r => r.Kind == LayerContentKinds.Slide).Selected);

        await editor.SetDefaultTargetAsync(LayerContentKinds.Slide, null);

        Assert.AreEqual(new LayerId(BuiltInLayerIds.Slide), LayerTargetResolver.DefaultFor(service.Current, LayerContentKinds.Slide));
    }

    [TestMethod]
    public async Task C741_a_layer_that_does_not_accept_the_kind_gives_an_error_the_operator_can_read()
    {
        var (editor, _) = await CreateAsync();

        LayerStackResult result = await editor.SetDefaultTargetAsync(LayerContentKinds.Slide, new LayerId(BuiltInLayerIds.Props));

        Assert.AreEqual(LayerStackErrorCode.DefaultTargetNotAccepted, result.Error!.Code);
        Assert.AreEqual("That layer does not accept this kind of content.", LayerStackEditor.Describe(result.Error));
    }

    [TestMethod]
    public void C742_Describe_names_what_the_operator_can_do()
    {
        StringAssert.Contains(LayerStackEditor.Describe(new LayerStackDiagnostic(LayerStackErrorCode.IoFailed, "x")), "not saved");
        StringAssert.Contains(LayerStackEditor.Describe(new LayerStackDiagnostic(LayerStackErrorCode.InvalidDocument, "bad file")), "reset to the defaults");
    }

    [TestMethod]
    public void C743_the_chip_is_empty_for_the_stack_default_and_names_another_layer()
    {
        LayerStackDefinition stack = LayerTestStacks.Build([LayerTestStacks.Custom("custom-lobby", LayerContentKinds.Slide)]);
        LayerStackDefinition set = LayerStackEdits.SetDefaultTarget(stack, LayerContentKinds.Slide, new LayerId("custom-lobby")).Stack!;

        Assert.AreEqual(string.Empty, PresentationDestinationResolver.Chip(null, set).Label);
        Assert.AreEqual(string.Empty, PresentationDestinationResolver.Chip("custom-lobby", set).Label);
        Assert.AreEqual(BuiltInLayerIds.Slide, PresentationDestinationResolver.Chip("slide", set).Label.ToLowerInvariant());
    }

    [TestMethod]
    public void C743_the_chip_warns_when_the_layer_is_off_or_deleted()
    {
        LayerStackDefinition stack = LayerTestStacks.Build([LayerTestStacks.Custom("custom-lobby", LayerContentKinds.Slide)]);
        LayerStackDefinition off = LayerStackEdits.SetEnabled(stack, new LayerId("custom-lobby"), false).Stack!;
        LayerStackDefinition gone = LayerStackEdits.Remove(stack, new LayerId("custom-lobby")).Stack!;

        DestinationChipInfo disabled = PresentationDestinationResolver.Chip("custom-lobby", off);
        DestinationChipInfo deleted = PresentationDestinationResolver.Chip("custom-lobby", gone);

        Assert.IsTrue(disabled.IsWarning);
        Assert.IsTrue(deleted.IsWarning);
        Assert.IsFalse(string.IsNullOrWhiteSpace(disabled.Reason));
        Assert.IsFalse(PresentationDestinationResolver.Chip("custom-lobby", stack).IsWarning);
    }
}
