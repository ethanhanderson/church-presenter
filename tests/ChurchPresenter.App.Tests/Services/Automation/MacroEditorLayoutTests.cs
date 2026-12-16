using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Settings;
using ChurchPresenter.Services.Show.Take;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The macro editor's list layout, field tables, and reference options (C808): pure helpers behind the host view models.</summary>
[TestClass]
public sealed class MacroEditorLayoutTests
{
    private static readonly MacroDefinition Sample = new()
    {
        Id = "m",
        Name = "Sample",
        Actions =
        [
            new ClearAllAction { Id = "a" },
            new IfAction(new MacroCondition.All([]), [new WaitAction(TimeSpan.FromSeconds(1)) { Id = "w" }], [new RunMacroAction("other") { Id = "r" }]) { Id = "if" },
            new SetLookAction("look") { Id = "b" },
        ],
    };

    [TestMethod]
    public void Flatten_lists_actions_depth_first_with_branch_headers()
    {
        IReadOnlyList<MacroEditorRow> rows = MacroEditorLayout.Flatten(Sample);

        CollectionAssert.AreEqual(new[] { "a", "if", "if#then", "w", "if#else", "r", "b" }, rows.Select(row => row.Key).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 0, 1, 1, 1, 1, 0 }, rows.Select(row => row.Depth).ToArray());
        Assert.AreEqual(new MacroActionSlot("if", MacroIfBranch.Else), rows[5].Slot);
        Assert.AreEqual(2, rows[6].Index);
    }

    [TestMethod]
    public void Validator_paths_map_to_the_draft_action_or_trigger()
    {
        Assert.AreEqual("w", MacroEditorLayout.ActionIdForPath(Sample, "m/if/then/w"));
        Assert.AreEqual("r", MacroEditorLayout.ActionIdForPath(Sample, "m/if/else/r/other/x"), "a path into a nested macro names the Run Macro action");
        Assert.AreEqual("if", MacroEditorLayout.ActionIdForPath(Sample, "m/if/then/missing"));
        Assert.AreEqual("a", MacroEditorLayout.ActionIdForPath(Sample, "M/A"), "ids compare case-insensitively");
        Assert.IsNull(MacroEditorLayout.ActionIdForPath(Sample, "m/w"), "w is not top level");
        Assert.IsNull(MacroEditorLayout.ActionIdForPath(Sample, "other/a"));
        Assert.AreEqual(1, MacroEditorLayout.TriggerIndexForPath(Sample, "m/eventTriggers/1"));
        Assert.IsNull(MacroEditorLayout.TriggerIndexForPath(Sample, "m/a"));
    }

    [TestMethod]
    public void Insert_drop_and_step_targets_follow_the_move_rules()
    {
        IReadOnlyList<MacroEditorRow> rows = MacroEditorLayout.Flatten(Sample);

        Assert.AreEqual(new MacroEditorTarget(MacroActionSlot.TopLevel, 3), MacroEditorLayout.InsertTarget(Sample, null));
        Assert.AreEqual(new MacroEditorTarget(new MacroActionSlot("if", MacroIfBranch.Then), 1), MacroEditorLayout.InsertTarget(Sample, "w"));
        Assert.AreEqual(new MacroEditorTarget(new MacroActionSlot("if", MacroIfBranch.Else), 0), MacroEditorLayout.InsertTarget(Sample, "if#else"));

        Assert.AreEqual(new MacroEditorTarget(MacroActionSlot.TopLevel, 1), MacroEditorLayout.DropTarget(Sample, rows, 6, "a"), "a drop before b counts after a is taken out");
        Assert.AreEqual(new MacroEditorTarget(new MacroActionSlot("if", MacroIfBranch.Then), 0), MacroEditorLayout.DropTarget(Sample, rows, 2, "b"));
        Assert.AreEqual(new MacroEditorTarget(MacroActionSlot.TopLevel, 2), MacroEditorLayout.DropTarget(Sample, rows, rows.Count, "a"));
        Assert.IsNull(MacroEditorLayout.DropTarget(Sample, rows, 3, "if"), "an If action cannot move into its own branch");
        Assert.AreEqual(new MacroEditorTarget(MacroActionSlot.TopLevel, 3), MacroEditorLayout.DropTarget(Sample, rows, rows.Count, null), "a palette drop inserts");

        MacroEditorTarget target = MacroEditorLayout.DropTarget(Sample, rows, 6, "a")!.Value;
        CollectionAssert.AreEqual(new[] { "if", "a", "b" }, MacroDraftEdits.Move(Sample, "a", target.Slot, target.Index).Actions.Select(a => a.Id).ToArray());

        Assert.AreEqual(new MacroEditorTarget(MacroActionSlot.TopLevel, 1), MacroEditorLayout.StepTarget(Sample, "a", 1));
        Assert.IsNull(MacroEditorLayout.StepTarget(Sample, "a", -1));
        Assert.IsNull(MacroEditorLayout.StepTarget(Sample, "w", 1), "w is the last of its branch");
    }

    [TestMethod]
    public void SetTrigger_appends_replaces_and_removes_by_index()
    {
        MacroDefinition one = MacroEditorLayout.SetTrigger(Sample, 0, new MacroEventTrigger.LookActivated("x"));
        MacroDefinition two = MacroEditorLayout.SetTrigger(one, 1, new MacroEventTrigger.TimerEnded("t"));
        MacroDefinition replaced = MacroEditorLayout.SetTrigger(two, 0, new MacroEventTrigger.LookActivated("y"));
        MacroDefinition removed = MacroEditorLayout.SetTrigger(replaced, 0, null);

        Assert.HasCount(2, replaced.EventTriggers);
        Assert.AreEqual("y", ((MacroEventTrigger.LookActivated)replaced.EventTriggers[0]).LookId);
        Assert.IsInstanceOfType<MacroEventTrigger.TimerEnded>(Assert.ContainsSingle(removed.EventTriggers));
        Assert.IsEmpty(Sample.EventTriggers, "the input never changes");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MacroEditorLayout.SetTrigger(Sample, 0, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MacroEditorLayout.SetTrigger(Sample, 1, new MacroEventTrigger.LookActivated("x")));
    }

    [TestMethod]
    public void Every_palette_kind_has_a_field_table_and_writes_keep_id_enabled_and_note()
    {
        ActionPalette palette = new(new MacroActionHandlerRegistry([]));
        foreach (string kind in AllKinds())
        {
            MacroAction action = palette.CreateDefault(kind)! with { Enabled = false, Note = "keep" };
            foreach (MacroFieldSpec<MacroAction> field in MacroActionFields.For(action).Where(field => field.Kind != MacroFieldKind.ReadOnly))
            {
                MacroAction written = field.Write(action, field.Read(action));
                Assert.AreEqual(action.Id, written.Id, $"{kind}.{field.Key}");
                Assert.IsFalse(written.Enabled, $"{kind}.{field.Key}");
                Assert.AreEqual("keep", written.Note, $"{kind}.{field.Key}");
                Assert.AreEqual(field.Read(action), field.Read(written), $"{kind}.{field.Key} round-trips");
            }
        }

        Assert.IsEmpty(MacroActionFields.For(new UnsupportedMacroAction("audioInput", "{}")), "unsupported actions are read-only (I164)");
    }

    [TestMethod]
    public void Field_writes_parse_values_and_refuse_bad_text()
    {
        MacroFieldSpec<MacroAction> wait = Assert.ContainsSingle(MacroActionFields.For(new WaitAction(TimeSpan.FromSeconds(1))));
        Assert.AreEqual(TimeSpan.FromSeconds(2.5), ((WaitAction)wait.Write(new WaitAction(TimeSpan.Zero), "2.5")).Duration);
        Assert.ThrowsExactly<FormatException>(() => wait.Write(new WaitAction(TimeSpan.Zero), "soon"));

        var take = new TakeSlideAction(new PresentationRef.Live("custom-a"), new SlideRef.Relative(SlideStep.Next));
        IReadOnlyList<MacroFieldSpec<MacroAction>> fields = MacroActionFields.For(take);
        var byPath = (TakeSlideAction)fields.Single(f => f.Key == "presentation").Write(take, "Presentations/Song");
        Assert.AreEqual(new PresentationRef.ByPath("Presentations/Song"), byPath.Presentation);
        Assert.AreEqual(new PresentationRef.Live("custom-a"), ((TakeSlideAction)fields.Single(f => f.Key == "presentation").Write(take, string.Empty)).Presentation, "a live layer id is kept");
        var byPosition = (TakeSlideAction)fields.Single(f => f.Key == "slide").Write(take, "Position");
        byPosition = (TakeSlideAction)fields.Single(f => f.Key == "slidePosition").Write(byPosition, "3");
        Assert.AreEqual(new SlideRef.ByPosition(3), byPosition.Slide);

        var row = new TakePlaylistItemAction("p", null, SlideStep.Next);
        MacroFieldSpec<MacroAction> mode = MacroActionFields.For(row).Single(f => f.Key == "row");
        var fixedRow = (TakePlaylistItemAction)mode.Write(row, MacroSlideFields.ItemMode);
        Assert.AreEqual(string.Empty, fixedRow.ItemId);
        Assert.IsNull(fixedRow.Step, "exactly one of item and step is set");

        var variable = new SetVariableAction("v", MacroVariableOperation.Set);
        MacroFieldSpec<MacroAction> value = MacroActionFields.For(variable).Single(f => f.Key == "value");
        Assert.AreEqual(MacroValue.Of(4d), ((SetVariableAction)value.Write(variable, "4")).Value);
        Assert.AreEqual(MacroValue.Of(true), ((SetVariableAction)value.Write(variable, "true")).Value);
        Assert.IsNull(((SetVariableAction)value.Write(variable, string.Empty)).Value);
    }

    [TestMethod]
    public void Condition_lists_read_flat_trees_and_keep_deeper_ones()
    {
        MacroCondition flat = new MacroCondition.Any([new MacroCondition.LookActive("l"), new MacroCondition.Not(new MacroCondition.LayerOccupied("slide"))]);
        Assert.IsTrue(MacroConditionList.TryRead(flat, out MacroConditionMatch match, out IReadOnlyList<MacroConditionItem> items));
        Assert.AreEqual(MacroConditionMatch.Any, match);
        Assert.IsTrue(items[1].Negated);
        Assert.AreEqual(MacroConditionMatch.Any, MacroConditionList.TryRead(MacroConditionList.Compose(match, items), out MacroConditionMatch again, out _) ? again : MacroConditionMatch.All);

        Assert.IsTrue(MacroConditionList.TryRead(new MacroCondition.LookActive("l"), out _, out IReadOnlyList<MacroConditionItem> single));
        Assert.HasCount(1, single);
        Assert.IsFalse(MacroConditionList.TryRead(new MacroCondition.All([new MacroCondition.Any([])]), out _, out _), "a group inside a group is not editable here");

        foreach (MacroChoice kind in MacroConditionList.KindChoices)
        {
            MacroCondition leaf = MacroConditionList.CreateDefault(kind.Key)!;
            Assert.AreEqual(kind.Key, MacroConditionList.KindOf(leaf));
            Assert.IsNotEmpty(MacroConditionList.FieldsOf(leaf), kind.Key);
        }
    }

    [TestMethod]
    public void Trigger_fields_cover_every_kind_and_keep_the_minimum_interval()
    {
        foreach (MacroChoice kind in MacroTriggerFields.KindChoices)
        {
            MacroEventTrigger trigger = MacroTriggerFields.CreateDefault(kind.Key, TimeSpan.FromSeconds(2))!;
            Assert.AreEqual(kind.Key, MacroTriggerFields.KindOf(trigger));
            Assert.AreEqual(TimeSpan.FromSeconds(2), trigger.MinInterval);
            Assert.AreEqual("minInterval", MacroTriggerFields.FieldsOf(trigger)[^1].Key);
        }

        var at = new MacroEventTrigger.AtTime(new TimeOnly(9, 0));
        MacroFieldSpec<MacroEventTrigger> days = MacroTriggerFields.FieldsOf(at).Single(f => f.Key == "days");
        var weekdays = (MacroEventTrigger.AtTime)days.Write(at, "Monday,Sunday");
        CollectionAssert.AreEqual(new[] { DayOfWeek.Sunday, DayOfWeek.Monday }, weekdays.Days!.ToArray());
        Assert.IsNull(((MacroEventTrigger.AtTime)days.Write(weekdays, string.Empty)).Days, "no day means every day");
        Assert.ThrowsExactly<FormatException>(() => MacroTriggerFields.FieldsOf(at).Single(f => f.Key == "time").Write(at, "nine"));
    }

    [TestMethod]
    public async Task Reference_options_list_audio_items_of_the_media_library_as_audio_cues_after_a_refresh()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        SharedConfigService config = new(paths, NullLogger<SharedConfigService>.Instance);
        await config.LoadAsync();
        config.Show.AudioPlaylists.Add(new ShowAudioPlaylistDefinition { Id = "ap", Name = "Walk in", ItemIds = ["bin"] });
        var media = new FakeMediaLibraryService
        {
            GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>(
            [
                new MediaLibraryItem { Id = "bin", Name = "Bin.mp3", Type = "audio" },
                new MediaLibraryItem { Id = "added", Name = "Added.wav", Type = "audio" },
                new MediaLibraryItem { Id = "clip", Name = "Clip.mp4", Type = "video" },
            ]),
        };
        var library = new FakeMacroLibrary(MacroCatalog.Empty);
        var options = new MacroReferenceOptions(config, new FakeLayerStackService(), new LiveInputCatalog(), new FakeCatalogService(), library, media, new FakePresentationDocumentService());

        await options.RefreshAsync();

        // An audio file that Add Media Action imported is in no Audio Bin playlist, but an audio cue plays it, so the picker names it (C825).
        CollectionAssert.AreEqual(new[] { "Bin.mp3", "Added.wav" }, options.List(MacroReferenceKind.AudioCue).Select(o => o.Name).ToArray(), "Audio Bin cues first, once each; no video");
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    [TestMethod]
    public async Task Reference_options_list_names_from_each_source_once()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        SharedConfigService config = new(paths, NullLogger<SharedConfigService>.Instance);
        await config.LoadAsync();
        config.Show.Timers.Add(new ShowTimerDefinition { Id = "t1", Name = "Countdown" });
        config.Show.Timers.Add(new ShowTimerDefinition { Id = "T1", Name = "Duplicate" });
        config.Show.AudioPlaylists.Add(new ShowAudioPlaylistDefinition { Id = "ap", Name = "Walk in", ItemIds = ["song"] });
        var catalog = new FakeCatalogService { Catalog = new CatalogDto { Playlists = [new PlaylistDto { Id = "p", Name = "Sunday", Items = [new PresentationRefDto { ItemId = "row1", Title = "Welcome" }] }] } };
        var media = new FakeMediaLibraryService { GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>([new MediaLibraryItem { Id = "song", Name = "Song.mp3" }]) };
        var library = new FakeMacroLibrary(MacroCatalog.Empty with { Macros = new Dictionary<string, MacroDefinition>(StringComparer.OrdinalIgnoreCase) { ["m"] = Sample } });
        var documents = new FakePresentationDocumentService
        {
            OpenHandler = path => path == "Presentations/Song"
                ? new PresentationDocument { Slides = [new SlideDto { Id = "s1", SectionLabel = "Verse 1" }, new SlideDto { Id = "s2" }] }
                : throw new FileNotFoundException(path),
        };
        config.Show.Messages.Add(new ShowMessageDefinition { Id = "msg", Name = "Welcome", Tokens = [new ShowMessageTokenDefinition { Id = "who", Name = "Guest" }] });
        var options = new MacroReferenceOptions(config, new FakeLayerStackService(), new LiveInputCatalog(), catalog, library, media, documents);

        Assert.AreEqual("Countdown", Assert.ContainsSingle(options.List(MacroReferenceKind.Timer)).Name);
        Assert.AreEqual("song", Assert.ContainsSingle(options.List(MacroReferenceKind.AudioCue)).Name, "no media names before a refresh");
        await options.RefreshAsync();
        Assert.AreEqual("Song.mp3", Assert.ContainsSingle(options.List(MacroReferenceKind.AudioCue)).Name);
        Assert.AreEqual("Song.mp3", Assert.ContainsSingle(options.List(MacroReferenceKind.MediaItem)).Name);
        Assert.AreEqual("Welcome", Assert.ContainsSingle(options.List(MacroReferenceKind.PlaylistItem, "P")).Name);
        Assert.IsEmpty(options.List(MacroReferenceKind.PlaylistItem, "missing"));
        Assert.AreEqual("Sample", Assert.ContainsSingle(options.List(MacroReferenceKind.Macro)).Name);
        Assert.IsNotEmpty(options.List(MacroReferenceKind.Layer));
        Assert.IsNotEmpty(options.List(MacroReferenceKind.VideoInput));

        Assert.IsEmpty(options.List(MacroReferenceKind.Slide, "Presentations/Song"), "List never reads a file");
        Assert.IsEmpty(documents.OpenCalls);
        Assert.IsTrue(await options.LoadAsync(MacroReferenceKind.Slide, " /Presentations\\Song/ "), "the key is normalized");
        CollectionAssert.AreEqual(new[] { "1. Verse 1", "Slide 2" }, options.List(MacroReferenceKind.Slide, "Presentations/Song").Select(o => o.Name).ToArray());
        Assert.IsFalse(await options.LoadAsync(MacroReferenceKind.Slide, "presentations/song"), "a loaded path is not read again");
        Assert.HasCount(1, documents.OpenCalls);
        Assert.IsFalse(await options.LoadAsync(MacroReferenceKind.Slide, "Presentations/Gone"), "an unreadable presentation stores nothing and does not throw");
        Assert.IsFalse(await options.LoadAsync(MacroReferenceKind.Slide, "Presentations/Gone"));
        Assert.HasCount(3, documents.OpenCalls, "a failure is not cached: the next load tries again");
        Assert.IsFalse(await options.LoadAsync(MacroReferenceKind.Timer, "x"));
        Assert.IsEmpty(options.List(MacroReferenceKind.Slide, null));
        Assert.AreEqual("Guest", Assert.ContainsSingle(options.List(MacroReferenceKind.MessageToken, "MSG")).Name);
        await options.RefreshAsync();
        Assert.IsEmpty(options.List(MacroReferenceKind.Slide, "Presentations/Song"), "a refresh drops the slide lists");
        Assert.IsTrue(await options.LoadAsync(MacroReferenceKind.Slide, "Presentations/Song"));
        Assert.HasCount(4, documents.OpenCalls);
    }

    private static IEnumerable<string> AllKinds() =>
        typeof(MacroActionKinds).GetFields()
            .Where(field => field.IsLiteral && field.Name != nameof(MacroActionKinds.AudioInput))
            .Select(field => (string)field.GetRawConstantValue()!);
}
