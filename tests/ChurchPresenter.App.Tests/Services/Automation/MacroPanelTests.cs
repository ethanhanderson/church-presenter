using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The pure panel rules: rows, chips, menus, edits, and choices (C825, I172, I173).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroPanelTests
{
    private static readonly IActionPalette Palette = new ActionPalette(new MacroActionHandlerRegistry(
    [
        new FakeCommandHandler(typeof(ClearAllAction)),
        new FakeCommandHandler(typeof(SetLookAction)),
        new FakeCommandHandler(typeof(TimerAction)),
    ]));

    private static readonly MacroDefinition Sample = new()
    {
        Id = "m",
        Name = "Walk In",
        CollectionIds = ["c2"],
        Actions =
        [
            new ClearAllAction { Id = "a" },
            new IfAction(new MacroCondition.All([]), [new WaitAction(TimeSpan.FromSeconds(1)) { Id = "w" }]) { Id = "if" },
            new SetLookAction("look") { Id = "b" },
            new WaitUntilAction(new MacroCondition.All([]), TimeSpan.FromSeconds(30)) { Id = "wu" },
            new UnsupportedMacroAction("futureKind", "{\"id\":\"u\",\"kind\":\"futureKind\"}") { Id = "u" },
        ],
    };

    private static MacroCatalog Catalog() => new(
        new Dictionary<string, MacroDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["m"] = Sample,
            ["x"] = new() { Id = "x", Name = "Announcements", CollectionIds = ["c1", "c2"] },
            ["y"] = new() { Id = "y", Name = "Benediction", CollectionIds = ["c1"], Color = "#112233", Icon = "camera" },
            ["z"] = new() { Id = "z", Name = "Countdown" },
        },
        [
            new MacroCollection { Id = "c1", Name = "Sunday", Order = ["y", "x"], HardwareEnabled = false },
            new MacroCollection { Id = "c2", Name = "Youth" },
        ],
        1);

    private static IReadOnlyList<MacroPanelRow> Rows(string collectionId, string filter = "", params string[] running) =>
        MacroPanelLayout.Rows(Catalog(), collectionId, filter, _ => MacroValidationResult.Valid, running.ToHashSet(StringComparer.OrdinalIgnoreCase), Palette);

    [TestMethod]
    public void A_disabled_action_gives_a_chip_that_is_not_enabled()
    {
        MacroDefinition macro = Sample with { Actions = [new ClearAllAction { Id = "a", Enabled = false }, new SetLookAction("look") { Id = "b" }] };

        IReadOnlyList<MacroPanelChip> chips = MacroPanelLayout.Chips(macro, MacroValidationResult.Valid, new HashSet<string>(), Palette);

        Assert.IsFalse(chips[0].IsEnabled);
        Assert.IsTrue(chips[1].IsEnabled);
    }

    [TestMethod]
    public void MemberIndex_is_the_position_in_the_full_member_order_and_minus_one_otherwise()
    {
        Assert.AreEqual(0, MacroPanelLayout.MemberIndex(Catalog(), "c1", "y"));
        Assert.AreEqual(1, MacroPanelLayout.MemberIndex(Catalog(), "C1", "X"), "ids ignore case");
        Assert.AreEqual(1, MacroPanelLayout.MemberIndex(Catalog(), "c2", "m"), "members not in Order follow by name");
        Assert.AreEqual(-1, MacroPanelLayout.MemberIndex(Catalog(), "c1", "z"), "not a member");
        Assert.AreEqual(-1, MacroPanelLayout.MemberIndex(Catalog(), MacroPanelLayout.AllMacrosId, "x"), "All Macros has no stored order");
        Assert.AreEqual(-1, MacroPanelLayout.MemberIndex(Catalog(), "none", "x"));
    }

    [TestMethod]
    public void Collections_list_all_macros_first_then_the_stored_collections_with_member_counts()
    {
        IReadOnlyList<MacroPanelCollection> collections = MacroPanelLayout.Collections(Catalog());

        CollectionAssert.AreEqual(new[] { MacroPanelLayout.AllMacrosId, "c1", "c2" }, collections.Select(c => c.Id).ToArray());
        Assert.AreEqual(new MacroPanelCollection(MacroPanelLayout.AllMacrosId, "All Macros", 4, true, true), collections[0]);
        Assert.AreEqual(new MacroPanelCollection("c1", "Sunday", 2, false, false), collections[1]);
        Assert.AreEqual(new MacroPanelCollection("c2", "Youth", 2, true, false), collections[2]);
    }

    [TestMethod]
    public void Background_menu_checks_exactly_the_shown_collection_and_ignores_a_blank_filter()
    {
        MacroPanelBackgroundMenu menu = MacroPanelMenus.ForBackground(Catalog(), "C2", "  ", isGrid: true, canPaste: false);

        CollectionAssert.AreEqual(new[] { MacroPanelLayout.AllMacrosId, "c1", "c2" }, menu.Collections.Select(c => c.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "c2" }, menu.Collections.Where(c => c.IsChecked).Select(c => c.Id).ToArray(), "case-insensitive match");
        Assert.IsFalse(menu.HasFilter, "white space is no filter");
        Assert.IsTrue(menu.IsGrid);
        Assert.IsFalse(menu.CanPaste);

        MacroPanelBackgroundMenu unknown = MacroPanelMenus.ForBackground(Catalog(), "gone", "abc", isGrid: false, canPaste: true);
        CollectionAssert.AreEqual(new[] { MacroPanelLayout.AllMacrosId }, unknown.Collections.Where(c => c.IsChecked).Select(c => c.Id).ToArray());
        Assert.IsTrue(unknown.HasFilter);
        Assert.IsTrue(unknown.CanPaste);
    }

    [TestMethod]
    public void Rows_follow_the_collection_order_and_all_macros_and_an_unknown_id_list_every_macro_by_name()
    {
        CollectionAssert.AreEqual(new[] { "y", "x" }, Rows("c1").Select(r => r.Id).ToArray(), "Order first");
        CollectionAssert.AreEqual(new[] { "x", "m" }, Rows("c2").Select(r => r.Id).ToArray(), "members not in Order follow by name");
        CollectionAssert.AreEqual(new[] { "x", "y", "z", "m" }, Rows(MacroPanelLayout.AllMacrosId).Select(r => r.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "x", "y", "z", "m" }, Rows("no-such-collection").Select(r => r.Id).ToArray());
    }

    [TestMethod]
    public void Rows_filter_by_the_trimmed_name_ignoring_case_and_carry_state()
    {
        CollectionAssert.AreEqual(new[] { "z" }, Rows("", "  COUNT ").Select(r => r.Id).ToArray());
        Assert.HasCount(4, Rows("", "   "));

        IReadOnlyList<MacroPanelRow> rows = Rows("", "", "Y");
        MacroPanelRow y = rows.Single(r => r.Id == "y");
        Assert.IsTrue(y.IsRunning);
        Assert.AreEqual("#112233", y.Color);
        Assert.AreEqual(MacroPanelChoices.GlyphOf("camera"), y.IconGlyph);
        MacroPanelRow z = rows.Single(r => r.Id == "z");
        Assert.IsFalse(z.IsRunning);
        Assert.AreEqual(MacroPanelChoices.DefaultColor, z.Color);
        Assert.AreEqual(MacroPanelChoices.GlyphOf(null), z.IconGlyph);
        Assert.IsFalse(z.HasWarning);
        Assert.AreEqual("Countdown, 0 actions", z.AutomationName);
        Assert.AreEqual("Benediction, 0 actions, Running", y.AutomationName);
    }

    [TestMethod]
    public void Rows_show_the_first_validation_message_as_the_warning()
    {
        var warned = new MacroValidationResult(MacroValidationError.None) { Warnings = [new MacroValidationResult(MacroValidationError.UnresolvedReference, "m/b", "No Look has the id.")] };
        var invalid = new MacroValidationResult(MacroValidationError.MacroCycle, "x", "Cycle.") { Warnings = [new MacroValidationResult(MacroValidationError.UnresolvedReference, "x", "later")] };
        IReadOnlyList<MacroPanelRow> rows = MacroPanelLayout.Rows(Catalog(), "", "", macro => macro.Id switch { "m" => warned, "x" => invalid, _ => MacroValidationResult.Valid }, new HashSet<string>(), Palette);

        MacroPanelRow m = rows.Single(r => r.Id == "m");
        Assert.IsTrue(m.HasWarning);
        Assert.AreEqual("No Look has the id.", m.WarningText);
        Assert.AreEqual("Cycle.", rows.Single(r => r.Id == "x").WarningText, "the error comes before the warnings");
        Assert.IsNull(rows.Single(r => r.Id == "y").WarningText);
    }

    [TestMethod]
    public void Chips_are_one_per_top_level_action_with_titles_glyphs_issues_and_popover_flags()
    {
        var validation = new MacroValidationResult(MacroValidationError.None)
        {
            Warnings =
            [
                new MacroValidationResult(MacroValidationError.UnresolvedReference, "m/b", "No Look has the id."),
                new MacroValidationResult(MacroValidationError.InvalidParameter, "m/if/then/w", "Nested."),
            ],
        };

        IReadOnlyList<MacroPanelChip> chips = MacroPanelLayout.Chips(Sample, validation, new HashSet<string> { "b" }, Palette);

        CollectionAssert.AreEqual(new[] { "a", "if", "b", "wu", "u" }, chips.Select(c => c.ActionId).ToArray());
        Assert.AreEqual("Clear All", chips[0].Title, "an empty summary leaves the name alone");
        Assert.AreEqual("Set Look: look", chips[2].Title);
        Assert.AreEqual(MacroEditorRowText.Glyph(Palette.Describe(MacroActionKinds.SetLook)!.Glyph), chips[2].Glyph);
        Assert.AreEqual(MacroEditorRowText.UnknownGlyph, chips[4].Glyph);
        Assert.AreEqual("No Look has the id.", chips[2].Issue);
        Assert.AreEqual("Nested.", chips[1].Issue, "an issue inside a branch shows on the If chip");
        Assert.IsNull(chips[0].Issue);
        Assert.IsTrue(chips[2].IsActive);
        Assert.IsFalse(chips[0].IsActive);
        Assert.IsTrue(chips.All(c => c.IsEnabled), "every sample action is enabled");

        Assert.IsTrue(chips[2].EditsInPopover);
        Assert.IsFalse(chips[1].EditsInPopover, "if");
        Assert.IsFalse(chips[3].EditsInPopover, "waitUntil");
        Assert.IsFalse(chips[4].EditsInPopover, "unsupported");
        Assert.IsEmpty(MacroActionFields.For(Sample.Actions[0]));
        Assert.IsFalse(chips[0].EditsInPopover, "a kind with no fields");
    }

    [TestMethod]
    public void The_menu_checks_member_collections_in_catalog_order_and_groups_actions_in_category_order()
    {
        MacroCatalog catalog = Catalog();
        MacroPanelRow row = MacroPanelLayout.Rows(catalog, "", "walk", _ => MacroValidationResult.Valid, new HashSet<string>(), Palette).Single();

        MacroPanelMenu menu = MacroPanelMenus.For(Sample with { RunOnStartup = true }, row, catalog, Palette, new NoReferences(), canPaste: true);

        Assert.HasCount(2, menu.AddTo);
        CollectionAssert.AreEqual(new[] { "c1:Sunday:False", "c2:Youth:True" }, menu.AddTo.Select(c => $"{c.Id}:{c.Name}:{c.IsChecked}").ToArray());
        CollectionAssert.AreEqual(menu.AddTo.ToArray(), menu.MoveTo.ToArray());
        CollectionAssert.AreEqual(row.Chips.Select(c => c.ActionId).ToArray(), menu.EditAction.Select(e => e.Chip.ActionId).ToArray(), "every action can be turned off or removed");
        Assert.IsTrue(menu.EditAction.Where(e => !e.Chip.EditsInPopover).All(e => e.Fields.Count == 0), "If, Wait Until, and unsupported actions have no in-place fields");
        MacroPanelFieldItem look = Assert.ContainsSingle(menu.EditAction.Single(e => e.Chip.ActionId == "b").Fields);
        Assert.AreEqual(MacroPanelFieldStyle.Popover, look.Style, "a reference with no listed choices opens the popover");
        CollectionAssert.AreEqual(row.Chips.ToArray(), menu.RemoveAction.ToArray());
        Assert.IsTrue(menu.CanPaste);
        Assert.IsTrue(menu.RunOnStartup);

        MacroActionCategory[] categories = menu.AddAction.Select(g => g.Category).ToArray();
        CollectionAssert.AreEqual(new[] { MacroActionCategory.Clear, MacroActionCategory.Screens, MacroActionCategory.Overlays, MacroActionCategory.Logic }, categories, "empty groups are left out");
        Assert.AreEqual("Screens", menu.AddAction[1].Title);
        Assert.IsTrue(menu.AddAction.All(g => g.Entries.Count > 0 && g.Entries.All(e => !e.IsHeader)));
        CollectionAssert.AreEqual(
            Palette.Available.Select(d => d.Kind).ToArray(),
            menu.AddAction.SelectMany(g => g.Entries).Select(e => e.Kind).ToArray(),
            "palette order inside each group");
        CollectionAssert.AreEqual(
            MacroPanelMenus.ActionGroups(Palette).Select(g => $"{g.Category}:{string.Join(",", g.Entries.Select(e => e.Kind))}").ToArray(),
            menu.AddAction.Select(g => $"{g.Category}:{string.Join(",", g.Entries.Select(e => e.Kind))}").ToArray());
    }

    [TestMethod]
    public void Property_edits_return_a_new_macro_and_keep_the_input()
    {
        Assert.AreEqual("Hello", MacroPanelEdits.Rename(Sample, "  Hello ").Name);
        Assert.AreSame(Sample, MacroPanelEdits.Rename(Sample, "   "));
        Assert.AreEqual("#ABCDEF", MacroPanelEdits.SetColor(Sample, "#abcdef").Color);
        Assert.IsNull(MacroPanelEdits.SetColor(Sample with { Color = "#123456" }, null).Color);
        Assert.ThrowsExactly<ArgumentException>(() => MacroPanelEdits.SetColor(Sample, "red"));
        Assert.AreEqual("camera", MacroPanelEdits.SetIcon(Sample, "camera").Icon);
        // The M is a pick like any other now; null, empty, and "auto" make the icon automatic (C825).
        Assert.AreEqual(MacroPanelChoices.DefaultIcon, MacroPanelEdits.SetIcon(Sample with { Icon = "camera" }, MacroPanelChoices.DefaultIcon).Icon);
        Assert.AreEqual("nucleo:star", MacroPanelEdits.SetIcon(Sample, "nucleo:star").Icon);
        Assert.IsNull(MacroPanelEdits.SetIcon(Sample with { Icon = "camera" }, null).Icon);
        Assert.IsNull(MacroPanelEdits.SetIcon(Sample with { Icon = "camera" }, "").Icon);
        Assert.IsNull(MacroPanelEdits.SetIcon(Sample with { Icon = "camera" }, MacroAutoStyle.AutoIconKey).Icon);
        Assert.IsTrue(MacroPanelEdits.SetRunOnStartup(Sample, true).RunOnStartup);

        Assert.AreEqual("Walk In", Sample.Name);
        Assert.IsNull(Sample.Color);
        Assert.IsFalse(Sample.RunOnStartup);
    }

    [TestMethod]
    public void Collection_edits_toggle_membership_and_move_to_one_collection()
    {
        MacroDefinition macro = Sample with { CollectionIds = ["c1", "c2", "c3"] };

        CollectionAssert.AreEqual(new[] { "c1", "c3" }, MacroPanelEdits.ToggleCollection(macro, "C2").CollectionIds.ToArray());
        CollectionAssert.AreEqual(new[] { "c1", "c2", "c3", "c4" }, MacroPanelEdits.ToggleCollection(macro, "c4").CollectionIds.ToArray());
        CollectionAssert.AreEqual(new[] { "c4" }, MacroPanelEdits.MoveToCollection(macro, "c4").CollectionIds.ToArray());
        CollectionAssert.AreEqual(new[] { "c1", "c2", "c3" }, macro.CollectionIds.ToArray());
    }

    [TestMethod]
    public void AppendAction_adds_a_default_action_last_with_a_unique_id()
    {
        (MacroDefinition Macro, string ActionId) appended = MacroPanelEdits.AppendAction(Sample, MacroActionKinds.Timer, Palette)!.Value;

        Assert.HasCount(Sample.Actions.Count + 1, appended.Macro.Actions);
        Assert.AreEqual(appended.ActionId, appended.Macro.Actions[^1].Id);
        Assert.IsInstanceOfType<TimerAction>(appended.Macro.Actions[^1]);
        Assert.HasCount(Sample.Actions.Count, Sample.Actions);
        Assert.IsNull(MacroPanelEdits.AppendAction(Sample, "no-such-kind", Palette));

        var clashing = new ClashingPalette(Palette, "w");
        (MacroDefinition Macro, string ActionId) unique = MacroPanelEdits.AppendAction(Sample, MacroActionKinds.ClearAll, clashing)!.Value;
        Assert.AreNotEqual("w", unique.ActionId, "an id already in the macro (inside a branch too) is replaced");
        Assert.IsTrue(MacroValidationWalkIds(unique.Macro).Distinct(StringComparer.OrdinalIgnoreCase).Count() == MacroValidationWalkIds(unique.Macro).Count);
    }

    [TestMethod]
    public void Action_edits_work_on_top_level_actions_and_ignore_unknown_or_nested_ids()
    {
        CollectionAssert.AreEqual(new[] { "a", "b", "wu", "u" }, MacroPanelEdits.RemoveAction(Sample, "IF").Actions.Select(a => a.Id).ToArray());
        Assert.AreSame(Sample, MacroPanelEdits.RemoveAction(Sample, "none"));
        Assert.AreSame(Sample, MacroPanelEdits.RemoveAction(Sample, "w"), "a branch action is not a chip");

        MacroDefinition moved = MacroPanelEdits.MoveAction(Sample, "u", 0);
        CollectionAssert.AreEqual(new[] { "u", "a", "if", "b", "wu" }, moved.Actions.Select(a => a.Id).ToArray());
        Assert.AreSame(Sample.Actions[4], moved.Actions[0], "the same instance keeps the raw JSON (I164)");
        Assert.AreSame(Sample, MacroPanelEdits.MoveAction(Sample, "none", 0));
        CollectionAssert.AreEqual(new[] { "a", "if", "wu", "u", "b" }, MacroPanelEdits.MoveAction(Sample, "b", 4).Actions.Select(a => a.Id).ToArray());

        MacroDefinition replaced = MacroPanelEdits.ReplaceAction(Sample, new SetLookAction("other") { Id = "b" });
        Assert.AreEqual("other", ((SetLookAction)replaced.Actions[2]).LookId);
        Assert.AreEqual("look", ((SetLookAction)Sample.Actions[2]).LookId);
        Assert.AreSame(Sample, MacroPanelEdits.ReplaceAction(Sample, new SetLookAction("other") { Id = "none" }));
        Assert.AreSame(Sample, MacroPanelEdits.ReplaceAction(Sample, new WaitAction(TimeSpan.FromSeconds(2)) { Id = "w" }));
    }

    [TestMethod]
    public void Choices_offer_the_default_m_digits_and_symbols_and_hex_swatches()
    {
        IReadOnlyList<MacroIconChoice> icons = MacroPanelChoices.Icons;

        Assert.AreEqual(MacroPanelChoices.DefaultIcon, icons[0].Key);
        CollectionAssert.AreEqual("1234567890".Select(c => c.ToString()).ToArray(), icons.Skip(1).Take(10).Select(i => i.Glyph).ToArray(), "digits show as text");
        CollectionAssert.IsSubsetOf(
            new[] { "camera", "mic", "lights", "stream", "bell", "home", "nucleo:music", "nucleo:video", "nucleo:church" },
            icons.Select(i => i.Key).ToArray());
        Assert.AreEqual(icons.Count, icons.Select(i => i.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.IsTrue(icons.All(i => i.Name.Length > 0));
        Assert.IsTrue(icons.Where(i => i.Set != MacroIconSet.Nucleo).All(i => i.Glyph.Length > 0), "every text and Fluent choice has a glyph");
        Assert.AreEqual(icons.Count(i => i.Set != MacroIconSet.Nucleo), icons.Where(i => i.Set != MacroIconSet.Nucleo).Select(i => i.Glyph).Distinct().Count(), "no two keys draw the same glyph");
        Assert.IsTrue(icons.Where(i => i.Set == MacroIconSet.Nucleo).All(i => i.Glyph.Length == 0 && MacroPanelChoices.NucleoStem(i.Key) is not null));
        CollectionAssert.AreEqual(MacroPanelChoices.NucleoStems.ToArray(), icons.Where(i => i.Set == MacroIconSet.Nucleo).Select(i => MacroPanelChoices.NucleoStem(i.Key)).ToArray());

        Assert.IsTrue(MacroPanelChoices.Swatches.Count >= 16);
        Assert.IsTrue(MacroPanelChoices.Swatches.All(s => System.Text.RegularExpressions.Regex.IsMatch(s, "^#[0-9A-F]{6}$")));
        Assert.AreEqual(MacroPanelChoices.Swatches.Count, MacroPanelChoices.Swatches.Distinct().Count());

        Assert.AreEqual(icons.Single(i => i.Key == "camera").Glyph, MacroPanelChoices.GlyphOf("camera"));
        Assert.AreEqual(icons[0].Glyph, MacroPanelChoices.GlyphOf(null));
        Assert.AreEqual(icons[0].Glyph, MacroPanelChoices.GlyphOf(""));
        Assert.AreEqual(icons[0].Glyph, MacroPanelChoices.GlyphOf("Media/logo.png"), "an unknown stored key still shows a glyph");
    }

    [TestMethod]
    public void RunHighlightUntil_is_start_plus_the_minimum_for_a_run_that_started_and_null_for_a_refused_run()
    {
        var started = new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
        var status = new MacroRunStatus(Guid.NewGuid(), "m", MacroTriggerKind.Midi, started, null, null, null);
        MacroRunResult Result(MacroRunOutcome outcome) => new(status.RunId, "m", "c", outcome, []);

        Assert.AreEqual(TimeSpan.FromMilliseconds(700), MacroPanelLayout.MinRunHighlight);
        Assert.AreEqual(started + MacroPanelLayout.MinRunHighlight, MacroPanelLayout.RunHighlightUntil(new MacroRunStatusChangedEventArgs(status, null)), "the start event of any trigger");
        Assert.AreEqual(started + MacroPanelLayout.MinRunHighlight, MacroPanelLayout.RunHighlightUntil(new MacroRunStatusChangedEventArgs(status, Result(MacroRunOutcome.Completed))), "an end event still counts from the start");
        Assert.IsNull(MacroPanelLayout.RunHighlightUntil(new MacroRunStatusChangedEventArgs(status, Result(MacroRunOutcome.Rejected))), "a rejected run dispatched nothing");
        Assert.IsNull(MacroPanelLayout.RunHighlightUntil(new MacroRunStatusChangedEventArgs(status, Result(MacroRunOutcome.Ignored))), "an ignored run dispatched nothing");
    }

    [TestMethod]
    public void ShowsRunHighlight_is_true_while_running_or_before_the_deadline()
    {
        var now = new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

        Assert.IsTrue(MacroPanelLayout.ShowsRunHighlight(true, null, now));
        Assert.IsTrue(MacroPanelLayout.ShowsRunHighlight(false, now.AddMilliseconds(1), now));
        Assert.IsFalse(MacroPanelLayout.ShowsRunHighlight(false, now, now), "the deadline itself has passed");
        Assert.IsFalse(MacroPanelLayout.ShowsRunHighlight(false, null, now));
    }

    [TestMethod]
    public void ResolveCollectionId_keeps_a_stored_collection_and_falls_back_to_All_Macros()
    {
        Assert.AreEqual("c1", MacroPanelLayout.ResolveCollectionId(Catalog(), "c1"));
        Assert.AreEqual("c1", MacroPanelLayout.ResolveCollectionId(Catalog(), "C1"), "the stored id, so IsStoredCollection and the flyout match");
        Assert.AreEqual(MacroPanelLayout.AllMacrosId, MacroPanelLayout.ResolveCollectionId(Catalog(), "deleted"));
        Assert.AreEqual(MacroPanelLayout.AllMacrosId, MacroPanelLayout.ResolveCollectionId(Catalog(), null));
        Assert.AreEqual(MacroPanelLayout.AllMacrosId, MacroPanelLayout.ResolveCollectionId(Catalog(), MacroPanelLayout.AllMacrosId));
    }

    [TestMethod]
    public void Rows_take_the_icon_image_path_from_the_resolver_only()
    {
        MacroCatalog catalog = Catalog();
        catalog = catalog with { Macros = new Dictionary<string, MacroDefinition>(catalog.Macros, StringComparer.OrdinalIgnoreCase) { ["z"] = catalog.Macros["z"] with { Icon = "image:logo.png" } } };

        IReadOnlyList<MacroPanelRow> rows = MacroPanelLayout.Rows(catalog, MacroPanelLayout.AllMacrosId, "", _ => MacroValidationResult.Valid, new HashSet<string>(), Palette, key => key == "image:logo.png" ? @"C:\icons\logo.png" : null);
        MacroPanelRow z = rows.Single(r => r.Id == "z");

        Assert.AreEqual(@"C:\icons\logo.png", z.IconImagePath);
        Assert.AreEqual(MacroPanelChoices.GlyphOf(null), z.IconGlyph, "the glyph under the image is the default one");
        Assert.IsNull(rows.Single(r => r.Id == "y").IconImagePath, "a glyph key has no image");
        Assert.IsTrue(Rows(MacroPanelLayout.AllMacrosId).All(r => r.IconImagePath is null), "no resolver, no image");
    }

    [TestMethod]
    public void ImageFileName_accepts_a_bare_file_name_and_rejects_untrusted_keys()
    {
        Assert.AreEqual("0f1e.png", MacroPanelChoices.ImageFileName("image:0f1e.png"));
        Assert.AreEqual("Logo.JPG", MacroPanelChoices.ImageFileName("IMAGE:Logo.JPG"), "the prefix ignores case");
        Assert.AreEqual("image:abc.bmp", MacroPanelChoices.ImageIconKey("abc.bmp"));
        Assert.AreEqual(MacroPanelChoices.GlyphOf(null), MacroPanelChoices.GlyphOf("image:abc.png"), "an image key shows the default glyph under the image");
    }

    [TestMethod]
    [DataRow(null, DisplayName = "null")]
    [DataRow("camera", DisplayName = "a glyph key")]
    [DataRow("image:", DisplayName = "empty name")]
    [DataRow("image:   ", DisplayName = "white space")]
    [DataRow("image:../secret.png", DisplayName = "parent folder")]
    [DataRow("image:..", DisplayName = "dot dot")]
    [DataRow("image:a..b.png", DisplayName = "dot dot inside")]
    [DataRow("image:sub/a.png", DisplayName = "forward slash")]
    [DataRow("image:sub\\a.png", DisplayName = "back slash")]
    [DataRow("image:C:\\x.png", DisplayName = "rooted")]
    [DataRow("image:C:x.png", DisplayName = "drive relative")]
    [DataRow("image:a<b.png", DisplayName = "invalid character")]
    [DataRow("image:a\0b.png", DisplayName = "null character")]
    public void ImageFileName_rejects(string? key)
    {
        Assert.IsNull(MacroPanelChoices.ImageFileName(key));
        if (key != "camera")
            Assert.AreEqual(MacroPanelChoices.GlyphOf(null), MacroPanelChoices.GlyphOf(key), "a rejected image key behaves like an unknown key");
        if (key is not null && key.StartsWith("image:", StringComparison.Ordinal))
            Assert.ThrowsExactly<ArgumentException>(() => MacroPanelChoices.ImageIconKey(key["image:".Length..]));
    }

    [TestMethod]
    public void AppendMediaAction_adds_an_audio_cue_or_a_media_item_with_a_unique_id()
    {
        (MacroDefinition audio, string audioId) = MacroPanelEdits.AppendMediaAction(Sample, "item-1", isAudio: true);
        (MacroDefinition video, string videoId) = MacroPanelEdits.AppendMediaAction(Sample, "item-2", isAudio: false);

        Assert.AreEqual(new AudioCueAction("item-1") { Id = audioId }, audio.Actions[^1]);
        Assert.AreEqual(new MediaItemAction("item-2") { Id = videoId }, video.Actions[^1]);
        Assert.HasCount(Sample.Actions.Count + 1, audio.Actions);
        Assert.HasCount(Sample.Actions.Count, Sample.Actions, "the input is unchanged (I172)");
        Assert.IsFalse(MacroValidationWalkIds(Sample).Contains(audioId, StringComparer.OrdinalIgnoreCase));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPanelEdits.AppendMediaAction(Sample, " ", isAudio: false));
    }

    [TestMethod]
    public void Media_rules_detect_audio_by_type_and_list_lower_case_file_types()
    {
        Assert.IsTrue(MacroPanelChoices.IsAudioMedia("audio"));
        Assert.IsTrue(MacroPanelChoices.IsAudioMedia("Audio"));
        Assert.IsFalse(MacroPanelChoices.IsAudioMedia("video"));
        Assert.IsFalse(MacroPanelChoices.IsAudioMedia("image"));
        Assert.IsFalse(MacroPanelChoices.IsAudioMedia(null));
        foreach (string type in MacroPanelChoices.MediaFileTypes.Concat(MacroPanelChoices.ImageIconExtensions))
            Assert.IsTrue(type.StartsWith('.') && type == type.ToLowerInvariant(), type);

        CollectionAssert.AreEqual(new[] { ".png", ".jpg", ".jpeg", ".bmp" }, MacroPanelChoices.ImageIconExtensions.ToArray());
        Assert.AreEqual(2 * 1024 * 1024, MacroPanelChoices.MaxImageIconBytes);
    }

    private static List<string> MacroValidationWalkIds(MacroDefinition macro) => MacroActionTree.IdList(macro.Actions);

    /// <summary>A palette whose defaults reuse one fixed id, to prove AppendAction makes it unique.</summary>
    private sealed class ClashingPalette(IActionPalette inner, string id) : IActionPalette
    {
        public IReadOnlyList<MacroActionDescriptor> Available => inner.Available;

        public MacroActionDescriptor? Describe(string kind) => inner.Describe(kind);

        public MacroAction? CreateDefault(string kind) => inner.CreateDefault(kind) is { } action ? action with { Id = id } : null;
    }

    [TestMethod]
    public void Menu_fields_use_toggles_short_picks_and_the_popover_for_text_and_long_lists()
    {
        var references = new ListedReferences(count: 3);
        IReadOnlyList<MacroPanelFieldItem> timer = MacroPanelMenus.FieldItems(new TimerAction("t1", MacroTimerVerb.Start) { Id = "t" }, references);
        MacroPanelFieldItem timerId = timer.Single(f => f.Key == "timerId");
        Assert.AreEqual(MacroPanelFieldStyle.Pick, timerId.Style);
        Assert.AreEqual("t1", timerId.Value);
        Assert.HasCount(3, timerId.Choices);
        Assert.AreEqual(MacroPanelFieldStyle.Pick, timer.Single(f => f.Key == "verb").Style, "an enum choice is a pick");

        MacroPanelFieldItem show = MacroPanelMenus.FieldItems(new StageMessageAction("Hi", false), references).Single(f => f.Key == "show");
        Assert.AreEqual(MacroPanelFieldStyle.Toggle, show.Style);
        Assert.AreEqual("false", show.Value);
        Assert.AreEqual(MacroPanelFieldStyle.Popover, MacroPanelMenus.FieldItems(new StageMessageAction("Hi", false), references).Single(f => f.Key == "text").Style);

        IReadOnlyList<MacroPanelFieldItem> many = MacroPanelMenus.FieldItems(new TimerAction("t1", MacroTimerVerb.Start), new ListedReferences(MacroPanelMenus.MaxMenuChoices + 1));
        Assert.AreEqual(MacroPanelFieldStyle.Popover, many.Single(f => f.Key == "timerId").Style, "a long list never fills a submenu");
    }

    [TestMethod]
    public void Menu_edits_set_one_field_or_the_enabled_flag_and_ignore_bad_input()
    {
        MacroDefinition macro = Sample with { Actions = [new StageMessageAction("Hi", true) { Id = "s" }, new WaitAction(TimeSpan.FromSeconds(1)) { Id = "w" }] };

        MacroDefinition hidden = MacroPanelEdits.SetField(macro, "s", "show", "false");
        Assert.IsFalse(((StageMessageAction)hidden.Actions[0]).Show);
        Assert.AreEqual("Hi", ((StageMessageAction)hidden.Actions[0]).Text, "only the one field changes");
        Assert.AreSame(macro, MacroPanelEdits.SetField(macro, "s", "show", "true"), "the same value is no edit");
        Assert.AreSame(macro, MacroPanelEdits.SetField(macro, "w", "duration", "soon"), "text that does not parse writes nothing");
        Assert.AreSame(macro, MacroPanelEdits.SetField(macro, "nope", "show", "false"));
        Assert.AreSame(macro, MacroPanelEdits.SetField(macro, "s", "nope", "false"));

        MacroDefinition off = MacroPanelEdits.SetActionEnabled(macro, "w", enabled: false);
        Assert.IsFalse(off.Actions[1].Enabled);
        Assert.AreSame(macro, MacroPanelEdits.SetActionEnabled(macro, "w", enabled: true));
        Assert.AreSame(macro, MacroPanelEdits.SetActionEnabled(macro, "nope", enabled: false));
    }

    private sealed class NoReferences : IMacroReferenceOptions
    {
        public IReadOnlyList<MacroReferenceOption> List(MacroReferenceKind kind, string? context = null) => [];

        public Task<bool> LoadAsync(MacroReferenceKind kind, string? context, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class ListedReferences(int count) : IMacroReferenceOptions
    {
        public IReadOnlyList<MacroReferenceOption> List(MacroReferenceKind kind, string? context = null) =>
            [.. Enumerable.Range(1, count).Select(i => new MacroReferenceOption("t" + i, "Timer " + i))];

        public Task<bool> LoadAsync(MacroReferenceKind kind, string? context, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
