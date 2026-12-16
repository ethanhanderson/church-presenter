using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>
/// Add Media Action and Import Icon over the real library, a fake media library, and a real temp content root (C825, I173).
/// The icon tests copy real files, so the folder rules are proven on disk.
/// </summary>
public sealed partial class MacroPanelServiceTests
{
    private readonly List<string> _roots = [];

    [TestCleanup]
    public void DeleteRoots()
    {
        foreach (string root in _roots.Where(Directory.Exists))
            Directory.Delete(root, recursive: true);
    }

    private sealed record ImportRig(MacroPanelService Service, MacroLibraryService Library, FakeMediaLibraryService Media, string Root)
    {
        public string IconFolder => Path.Combine(Root, "Configurations", MacroPanelChoices.IconFolderName);
    }

    private async Task<ImportRig> ImportRigAsync(params MacroDefinition[] stored)
    {
        string root = Path.Combine(Path.GetTempPath(), "cp-macro-panel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _roots.Add(root);

        var registry = new MacroActionHandlerRegistry([]);
        var validator = new MacroValidator(registry, new FakeMacroReferenceCatalog());
        var library = new MacroLibraryService(new FakeConfig(), validator);
        await library.LoadAsync();
        foreach (MacroDefinition macro in stored)
            Assert.IsTrue((await library.SaveMacroAsync(macro)).Succeeded, macro.Id);

        IMacroAutomationService engine = MacroTestRig.CreateEngine(library, [], MacroTestRig.AcceptingDispatcher(), new FakeDeferredEffects());
        var editors = new MacroEditorService(library, validator, new CountingRefresh(), engine);
        var media = new FakeMediaLibraryService();
        var directories = new FakeContentDirectoryService { GetConfigurationsDirectoryHandler = () => Path.Combine(root, "Configurations") };
        return new ImportRig(new MacroPanelService(editors, validator, library, engine, media, directories), library, media, root);
    }

    private string SourceFile(ImportRig rig, string name, int bytes)
    {
        string path = Path.Combine(rig.Root, "source", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    [TestMethod]
    public async Task AddMediaActionAsync_appends_an_audio_cue_for_an_audio_item_and_returns_its_id()
    {
        ImportRig rig = await ImportRigAsync(Sample);
        rig.Media.AddRootItemAsyncHandler = (_, _) => Task.FromResult(new MediaLibraryItem { Id = "song", Name = "Song.mp3", Type = "audio" });

        MacroPanelEditResult result = await rig.Service.AddMediaActionAsync("m", @"C:\music\Song.mp3");

        Assert.AreEqual(MacroPanelEditOutcome.Saved, result.Outcome, result.Message);
        MacroAction added = rig.Library.Current.Macros["m"].Actions[^1];
        Assert.AreEqual(new AudioCueAction("song") { Id = result.ActionId! }, added);
        Assert.AreEqual(@"C:\music\Song.mp3", Assert.ContainsSingle(rig.Media.AddRootItemAsyncCalls).FilePath);
    }

    [TestMethod]
    [DataRow("video", DisplayName = "a video item")]
    [DataRow("image", DisplayName = "an image item")]
    public async Task AddMediaActionAsync_appends_a_media_item_for_a_visual_item(string type)
    {
        ImportRig rig = await ImportRigAsync(Sample);
        rig.Media.AddRootItemAsyncHandler = (_, _) => Task.FromResult(new MediaLibraryItem { Id = "clip", Name = "Clip", Type = type });

        MacroPanelEditResult result = await rig.Service.AddMediaActionAsync("m", @"C:\media\clip");

        Assert.AreEqual(MacroPanelEditOutcome.Saved, result.Outcome, result.Message);
        Assert.AreEqual(new MediaItemAction("clip") { Id = result.ActionId! }, rig.Library.Current.Macros["m"].Actions[^1]);
        Assert.HasCount(Sample.Actions.Count + 1, rig.Library.Current.Macros["m"].Actions);
    }

    [TestMethod]
    public async Task AddMediaActionAsync_is_NotFound_for_an_unknown_macro_and_imports_nothing()
    {
        ImportRig rig = await ImportRigAsync(Sample);

        MacroPanelEditResult result = await rig.Service.AddMediaActionAsync("gone", @"C:\media\clip.mp4");

        Assert.AreEqual(MacroPanelEditOutcome.NotFound, result.Outcome);
        Assert.IsEmpty(rig.Media.AddRootItemAsyncCalls, "an unknown macro never adds a file to the media library");
    }

    [TestMethod]
    public async Task AddMediaActionAsync_is_Failed_with_a_plain_message_when_the_import_fails()
    {
        ImportRig rig = await ImportRigAsync(Sample);
        long version = rig.Library.Current.Version;
        rig.Media.AddRootItemAsyncHandler = (_, _) => throw new IOException("The disk is full.");

        MacroPanelEditResult failed = await rig.Service.AddMediaActionAsync("m", @"C:\media\clip.mp4");
        rig.Media.AddRootItemAsyncHandler = (_, _) => Task.FromResult<MediaLibraryItem>(null!);
        MacroPanelEditResult empty = await rig.Service.AddMediaActionAsync("m", @"C:\media\clip.mp4");

        Assert.AreEqual(new MacroPanelEditResult(MacroPanelEditOutcome.Failed, "m", "Could not import the file: The disk is full."), failed);
        Assert.AreEqual(MacroPanelEditOutcome.Failed, empty.Outcome);
        Assert.AreEqual("The media library did not add the file.", empty.Message);
        Assert.AreEqual(version, rig.Library.Current.Version, "the macro was not written");
    }

    [TestMethod]
    public async Task ImportIconAsync_copies_the_image_into_the_icon_folder_and_sets_an_image_key()
    {
        ImportRig rig = await ImportRigAsync(Sample);
        string source = SourceFile(rig, "Logo.PNG", 64);

        MacroPanelEditResult result = await rig.Service.ImportIconAsync("m", source);

        Assert.AreEqual(MacroPanelEditOutcome.Saved, result.Outcome, result.Message);
        string icon = rig.Library.Current.Macros["m"].Icon!;
        string fileName = MacroPanelChoices.ImageFileName(icon)!;
        Assert.IsNotNull(fileName, icon);
        StringAssert.EndsWith(fileName, ".png", "the extension is kept in lower case");
        Assert.IsTrue(Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out _), "the name is a new GUID");
        string copied = Path.Combine(rig.IconFolder, fileName);
        Assert.IsTrue(File.Exists(copied));
        Assert.AreEqual(copied, rig.Service.IconImagePath(icon));
        Assert.IsTrue(File.Exists(source), "the source stays where it was");
    }

    [TestMethod]
    [DataRow("logo.gif", 64, "Pick a PNG, JPEG, or BMP image.", DisplayName = "a type that is not allowed")]
    [DataRow("big.jpg", (int)MacroPanelChoices.MaxImageIconBytes + 1, "The image is larger than 2 MB. Pick a smaller image.", DisplayName = "a file over 2 MB")]
    public async Task ImportIconAsync_refuses_a_bad_image_and_copies_nothing(string name, int bytes, string message)
    {
        ImportRig rig = await ImportRigAsync(Sample with { Icon = "camera" });
        string source = SourceFile(rig, name, bytes);

        MacroPanelEditResult result = await rig.Service.ImportIconAsync("m", source);

        Assert.AreEqual(new MacroPanelEditResult(MacroPanelEditOutcome.Invalid, "m", message), result);
        Assert.AreEqual("camera", rig.Library.Current.Macros["m"].Icon);
        Assert.IsFalse(Directory.Exists(rig.IconFolder), "nothing was copied");
    }

    [TestMethod]
    public async Task ImportIconAsync_accepts_a_file_of_exactly_2_MB()
    {
        ImportRig rig = await ImportRigAsync(Sample);

        MacroPanelEditResult result = await rig.Service.ImportIconAsync("m", SourceFile(rig, "edge.bmp", (int)MacroPanelChoices.MaxImageIconBytes));

        Assert.AreEqual(MacroPanelEditOutcome.Saved, result.Outcome, result.Message);
    }

    [TestMethod]
    public async Task ImportIconAsync_is_Invalid_for_a_missing_file_and_NotFound_for_an_unknown_macro()
    {
        ImportRig rig = await ImportRigAsync(Sample);
        string source = SourceFile(rig, "logo.png", 64);

        MacroPanelEditResult missing = await rig.Service.ImportIconAsync("m", Path.Combine(rig.Root, "nope.png"));
        MacroPanelEditResult unknown = await rig.Service.ImportIconAsync("gone", source);

        Assert.AreEqual(new MacroPanelEditResult(MacroPanelEditOutcome.Invalid, "m", "The image file was not found."), missing);
        Assert.AreEqual(MacroPanelEditOutcome.NotFound, unknown.Outcome);
        Assert.IsFalse(Directory.Exists(rig.IconFolder), "nothing was copied");
    }

    [TestMethod]
    public async Task IconImagePath_is_null_for_a_missing_file_a_glyph_key_and_an_untrusted_key()
    {
        ImportRig rig = await ImportRigAsync(Sample);
        Directory.CreateDirectory(rig.IconFolder);
        File.WriteAllBytes(Path.Combine(rig.Root, "Configurations", "outside.png"), [1]);

        Assert.IsNull(rig.Service.IconImagePath("image:absent.png"));
        Assert.IsNull(rig.Service.IconImagePath("camera"));
        Assert.IsNull(rig.Service.IconImagePath(null));
        Assert.IsNull(rig.Service.IconImagePath("image:../outside.png"), "a key never leaves the icon folder");
    }
}
