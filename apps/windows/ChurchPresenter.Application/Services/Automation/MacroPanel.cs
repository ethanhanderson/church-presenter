using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

// The Show page Macros panel: the main place to run, create, and change macros (ProPresenter parity, C825).
// The full macro editor (MacroEditorDialog) stays for logic actions, conditions, event triggers, import, and export.
// Every panel change reaches the library through IMacroPanelService, which uses one IMacroEditorSession per change (I172, I173).

/// <summary>One action of a panel row, shown as an icon chip under the macro name.</summary>
/// <param name="ActionId">The action id (top-level actions only; an If shows one chip for the whole branch tree).</param>
/// <param name="Kind">The action kind (<c>MacroActionKinds</c>).</param>
/// <param name="Glyph">The Segoe Fluent glyph (<see cref="MacroEditorRowText.Glyph"/> of the descriptor glyph key).</param>
/// <param name="Title">The tooltip and menu text, for example "Timer: Service Start, Start".</param>
/// <param name="Issue">The validation warning or error for this action, or null.</param>
/// <param name="EditsInPopover">True when the action edits in the panel popover; false for If, WaitUntil, and unsupported actions (they open the full editor).</param>
/// <param name="IsActive">True while a run is on this action.</param>
/// <param name="IsEnabled">The action's <see cref="MacroAction.Enabled"/>; a disabled action is kept and skipped at run time, so its chip shows dimmed.</param>
public sealed record MacroPanelChip(string ActionId, string Kind, string Glyph, string Title, string? Issue, bool EditsInPopover, bool IsActive, bool IsEnabled);

/// <summary>One macro in the panel list or grid, ready to show.</summary>
/// <param name="Id">The macro id.</param>
/// <param name="Name">The macro name.</param>
/// <param name="Color">The tile color as <c>#RRGGBB</c>; <see cref="MacroPanelChoices.DefaultColor"/> when the macro has none.</param>
/// <param name="IconGlyph">The tile glyph of the resolved icon (<see cref="MacroAutoStyle.ResolvedIcon"/>, <see cref="MacroPanelChoices.GlyphOf"/>); the default glyph for an image or Nucleo icon, shown when it does not load.</param>
/// <param name="IconImagePath">The absolute path of the custom icon image (<see cref="MacroPanelChoices.ImageFileName"/>), or null when the icon is not an image key or the file is missing. A string, not an image (I2): the view makes the bitmap.</param>
/// <param name="IconNucleo">The Nucleo file stem of the resolved icon (<see cref="MacroPanelChoices.NucleoStem"/>), or null when the icon is not a Nucleo key. A string (I2): the view draws it.</param>
/// <param name="Chips">The top-level actions in run order.</param>
/// <param name="HasWarning">True when the validator reports any error or warning for the macro (the yellow triangle).</param>
/// <param name="WarningText">The first validation message, or null.</param>
/// <param name="RunOnStartup">True shows the power badge.</param>
/// <param name="HasEventTriggers">True shows the trigger badge.</param>
/// <param name="IsRunning">True while the macro has an active run.</param>
/// <param name="AutomationName">The screen reader name: name, action count, state, and warning.</param>
public sealed record MacroPanelRow(
    string Id,
    string Name,
    string Color,
    string IconGlyph,
    string? IconImagePath,
    string? IconNucleo,
    IReadOnlyList<MacroPanelChip> Chips,
    bool HasWarning,
    string? WarningText,
    bool RunOnStartup,
    bool HasEventTriggers,
    bool IsRunning,
    string AutomationName);

/// <summary>One collection in the panel's collection flyout.</summary>
/// <param name="Id">The collection id; <see cref="MacroPanelLayout.AllMacrosId"/> for the "All Macros" entry.</param>
/// <param name="Name">The collection name.</param>
/// <param name="Count">The number of macros in it.</param>
/// <param name="HardwareEnabled">The collection's MIDI index-map switch (<see cref="MacroCollection.HardwareEnabled"/>); true for All Macros.</param>
/// <param name="IsBuiltIn">True for All Macros: no rename, duplicate, or delete.</param>
public sealed record MacroPanelCollection(string Id, string Name, int Count, bool HardwareEnabled, bool IsBuiltIn);

/// <summary>Builds the panel's rows and collection entries. Pure.</summary>
public static class MacroPanelLayout
{
    /// <summary>The id of the built-in "All Macros" entry. Never stored in the catalog (the panel view state stores it as the shown collection).</summary>
    public const string AllMacrosId = "";

    /// <summary>The shortest time a row shows the run outline after a run starts, so an instant macro still flashes.</summary>
    public static readonly TimeSpan MinRunHighlight = TimeSpan.FromMilliseconds(700);

    /// <summary>
    /// The end of the minimum run outline that a run status event asks for.
    /// Ensures: <c>StartedAt + MinRunHighlight</c> for an event of a run that started (<see cref="MacroRunStatusChangedEventArgs.Result"/> null,
    /// or a result that is not Rejected or Ignored); null for a Rejected or Ignored run, which dispatched nothing.
    /// </summary>
    public static DateTimeOffset? RunHighlightUntil(MacroRunStatusChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        bool refused = change.Result?.Outcome is MacroRunOutcome.Rejected or MacroRunOutcome.Ignored;
        return refused ? null : change.Status.StartedAt + MinRunHighlight;
    }

    /// <summary>Ensures: true while the macro has an active run, or before <paramref name="highlightUntil"/>.</summary>
    public static bool ShowsRunHighlight(bool isRunning, DateTimeOffset? highlightUntil, DateTimeOffset now) =>
        isRunning || (highlightUntil is { } until && now < until);

    /// <summary>
    /// The collection to show for a saved or requested id.
    /// Ensures: the stored collection's own id (case-insensitive match); <see cref="AllMacrosId"/> for null, empty, or an id that is no longer stored.
    /// </summary>
    public static string ResolveCollectionId(MacroCatalog catalog, string? collectionId)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return MacroPanelRules.StoredCollection(catalog, collectionId)?.Id ?? AllMacrosId;
    }

    /// <summary>
    /// The collection entries: All Macros first, then the stored collections in catalog order.
    /// Ensures: counts are members per <see cref="MacroCatalogOrder.MembersOf"/>; All Macros counts every readable macro.
    /// </summary>
    public static IReadOnlyList<MacroPanelCollection> Collections(MacroCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return
        [
            new MacroPanelCollection(AllMacrosId, "All Macros", catalog.Macros.Count, true, true),
            .. catalog.Collections.Select(collection =>
                new MacroPanelCollection(collection.Id, collection.Name, MacroCatalogOrder.MembersOf(catalog, collection.Id).Count, collection.HardwareEnabled, false)),
        ];
    }

    /// <summary>
    /// The rows of one collection, filtered.
    /// Requires: <paramref name="validation"/> returns the validator result of one stored macro against <paramref name="catalog"/>.
    /// Ensures: collection order per <see cref="MacroCatalogOrder.MembersOf"/> (catalog order for All Macros); an unknown collection id shows All Macros;
    /// <paramref name="filter"/> keeps a macro when its name contains the trimmed text (ordinal, ignore case), and an empty filter keeps every macro;
    /// <c>IsRunning</c> is true for ids in <paramref name="runningIds"/>; chips per <see cref="Chips"/>;
    /// <c>IconImagePath</c> is <paramref name="iconImagePath"/> of the stored icon key (null when no resolver is given), so the rules never touch the disk.
    /// </summary>
    public static IReadOnlyList<MacroPanelRow> Rows(
        MacroCatalog catalog,
        string collectionId,
        string filter,
        Func<MacroDefinition, MacroValidationResult> validation,
        IReadOnlySet<string> runningIds,
        IActionPalette palette,
        Func<string?, string?>? iconImagePath = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(validation);
        ArgumentNullException.ThrowIfNull(runningIds);
        ArgumentNullException.ThrowIfNull(palette);
        string text = filter?.Trim() ?? string.Empty;
        return MacroCatalogOrder.MembersOf(catalog, MacroPanelRules.StoredCollection(catalog, collectionId)?.Id)
            .Where(macro => text.Length == 0 || macro.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Select(macro => MacroPanelRules.Row(macro, validation(macro), runningIds.Contains(macro.Id), palette, iconImagePath?.Invoke(macro.Icon)))
            .ToArray();
    }

    /// <summary>
    /// The position of a macro in a stored collection's member order (the drop slot of a row drag).
    /// Ensures: the index per <see cref="MacroCatalogOrder.MembersOf"/>, so a filtered list still maps to the full order; −1 for All Macros, an unknown collection, or a macro that is not a member.
    /// </summary>
    public static int MemberIndex(MacroCatalog catalog, string collectionId, string macroId)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (MacroPanelRules.StoredCollection(catalog, collectionId) is not { } collection)
            return -1;

        return MacroCatalogOrder.MembersOf(catalog, collection.Id).ToList().FindIndex(macro => string.Equals(macro.Id, macroId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The chips of one macro: one per top-level action, in order.
    /// Ensures: the title is the descriptor name, then ": " and <see cref="MacroEditorRowText.Summary"/> when the summary is not empty;
    /// <c>EditsInPopover</c> is false for <c>if</c>, <c>waitUntil</c>, and <see cref="UnsupportedMacroAction"/>, and for kinds with no fields.
    /// </summary>
    public static IReadOnlyList<MacroPanelChip> Chips(MacroDefinition macro, MacroValidationResult validation, IReadOnlySet<string> activeActionIds, IActionPalette palette)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(validation);
        ArgumentNullException.ThrowIfNull(activeActionIds);
        ArgumentNullException.ThrowIfNull(palette);
        IReadOnlyDictionary<string, string> issues = MacroPanelRules.TopLevelIssues(macro, validation);
        return macro.Actions.Select(action => MacroPanelRules.Chip(action, issues.GetValueOrDefault(action.Id), activeActionIds.Contains(action.Id), palette)).ToArray();
    }
}

/// <summary>A palette group in the Add Action submenu and the Action Palette flyout.</summary>
/// <param name="Category">The group.</param>
/// <param name="Title">The group title ("Clear", "Screens", ...).</param>
/// <param name="Entries">The action kinds in the group, in palette order.</param>
public sealed record MacroPanelActionGroup(MacroActionCategory Category, string Title, IReadOnlyList<MacroPaletteEntry> Entries);

/// <summary>A collection choice in the Add To and Move To submenus.</summary>
/// <param name="Id">The collection id.</param>
/// <param name="Name">The collection name.</param>
/// <param name="IsChecked">True when the macro is in the collection.</param>
public sealed record MacroPanelCollectionChoice(string Id, string Name, bool IsChecked);

/// <summary>The macro context menu, ready to build a <c>MenuFlyout</c> from (ProPresenter order, C825).</summary>
/// <param name="AddTo">Every stored collection, checked when the macro is a member (toggles membership).</param>
/// <param name="MoveTo">Every stored collection, checked when the macro is a member (moves the macro to that one collection only).</param>
/// <param name="AddAction">The palette groups (<see cref="IActionPalette.Available"/>).</param>
/// <param name="EditAction">One submenu per chip, in chip order: its fields to edit in place, then Turn On or Off and Remove; empty hides the item.</param>
/// <param name="RemoveAction">Every chip ("Remove Action: …"); empty hides the item.</param>
/// <param name="CanPaste">True when the panel clipboard holds a macro.</param>
/// <param name="RunOnStartup">The check state of "Trigger on Startup".</param>
public sealed record MacroPanelMenu(
    IReadOnlyList<MacroPanelCollectionChoice> AddTo,
    IReadOnlyList<MacroPanelCollectionChoice> MoveTo,
    IReadOnlyList<MacroPanelActionGroup> AddAction,
    IReadOnlyList<MacroPanelActionMenu> EditAction,
    IReadOnlyList<MacroPanelChip> RemoveAction,
    bool CanPaste,
    bool RunOnStartup);

/// <summary>How the context menu edits one field of an action in place.</summary>
public enum MacroPanelFieldStyle
{
    /// <summary>A check item (<see cref="MacroFieldKind.Toggle"/>).</summary>
    Toggle,

    /// <summary>A submenu of radio items, one per choice (a choice or reference field with a short list).</summary>
    Pick,

    /// <summary>An item that opens the action popover at this action (text, number, and long or empty lists).</summary>
    Popover,
}

/// <summary>One field in an action's submenu under Edit Action.</summary>
/// <param name="Key">The field key (<see cref="MacroFieldSpec{T}.Key"/>), passed back to <see cref="MacroPanelEdits.SetField"/>.</param>
/// <param name="Label">The field label.</param>
/// <param name="Style">How the menu shows the field.</param>
/// <param name="Value">The stored value (<see cref="MacroFieldSpec{T}.Read"/>): "true"/"false" for a toggle, the choice id for a pick.</param>
/// <param name="Display">The current value in words (<see cref="MacroFieldDisplay.Text{T}"/>), shown beside a popover item.</param>
/// <param name="Choices">The radio items of a <see cref="MacroPanelFieldStyle.Pick"/>; empty for the other styles.</param>
public sealed record MacroPanelFieldItem(string Key, string Label, MacroPanelFieldStyle Style, string Value, string Display, IReadOnlyList<MacroReferenceOption> Choices);

/// <summary>One action's submenu under Edit Action.</summary>
/// <param name="Chip">The action chip (title, glyph, enabled state).</param>
/// <param name="Fields">The visible fields in table order; empty when the action does not edit in the popover (If, Wait Until, unsupported).</param>
public sealed record MacroPanelActionMenu(MacroPanelChip Chip, IReadOnlyList<MacroPanelFieldItem> Fields);

/// <summary>
/// The panel's background context menu: a right-click on the panel where no macro, chip, or text box is under the pointer (C825).
/// It holds the panel-wide commands; the macro menu (<see cref="MacroPanelMenu"/>) holds the commands of one macro.
/// </summary>
/// <param name="Collections">All Macros, then every stored collection; the shown one is checked (radio items).</param>
/// <param name="IsGrid">True when the grid shows (the View radio items).</param>
/// <param name="CanPaste">True when the panel clipboard holds a macro.</param>
/// <param name="HasFilter">True when filter text is set; Clear Filter shows only then.</param>
public sealed record MacroPanelBackgroundMenu(IReadOnlyList<MacroPanelCollectionChoice> Collections, bool IsGrid, bool CanPaste, bool HasFilter);

/// <summary>Builds the context menu model. Pure.</summary>
public static class MacroPanelMenus
{
    /// <summary>
    /// The background menu. Ensures: collections as <see cref="MacroPanelLayout.Collections"/> lists them, exactly one checked (the resolved
    /// <paramref name="collectionId"/>, so an unknown id checks All Macros); <see cref="MacroPanelBackgroundMenu.HasFilter"/> ignores white space.
    /// </summary>
    public static MacroPanelBackgroundMenu ForBackground(MacroCatalog catalog, string? collectionId, string? filter, bool isGrid, bool canPaste)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        string shown = MacroPanelLayout.ResolveCollectionId(catalog, collectionId);
        IReadOnlyList<MacroPanelCollectionChoice> collections =
        [
            .. MacroPanelLayout.Collections(catalog).Select(entry =>
                new MacroPanelCollectionChoice(entry.Id, entry.Name, string.Equals(entry.Id, shown, StringComparison.OrdinalIgnoreCase))),
        ];
        return new MacroPanelBackgroundMenu(collections, isGrid, canPaste, !string.IsNullOrWhiteSpace(filter));
    }

    /// <summary>A pick with more choices than this edits in the popover instead, so a submenu never grows past the screen.</summary>
    public const int MaxMenuChoices = 20;

    /// <summary>
    /// The menu of one macro.
    /// Ensures: collections in catalog order; groups in <see cref="MacroActionCategory"/> order with empty groups left out; chips from <paramref name="row"/>;
    /// one <see cref="MacroPanelActionMenu"/> per chip whose action is still in <paramref name="macro"/>.
    /// </summary>
    public static MacroPanelMenu For(MacroDefinition macro, MacroPanelRow row, MacroCatalog catalog, IActionPalette palette, IMacroReferenceOptions references, bool canPaste)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(references);
        IReadOnlyList<MacroPanelCollectionChoice> choices =
        [
            .. catalog.Collections.Select(collection =>
                new MacroPanelCollectionChoice(collection.Id, collection.Name, macro.CollectionIds.Contains(collection.Id, StringComparer.OrdinalIgnoreCase))),
        ];
        IReadOnlyList<MacroPanelActionMenu> edits =
        [
            .. row.Chips
                .Select(chip => (chip, action: macro.Actions.FirstOrDefault(a => string.Equals(a.Id, chip.ActionId, StringComparison.OrdinalIgnoreCase))))
                .Where(pair => pair.action is not null)
                .Select(pair => new MacroPanelActionMenu(pair.chip, pair.chip.EditsInPopover ? FieldItems(pair.action!, references) : [])),
        ];
        return new MacroPanelMenu(choices, choices, ActionGroups(palette), edits, row.Chips, canPaste, macro.RunOnStartup);
    }

    /// <summary>
    /// The in-place fields of one action. Ensures: hidden and read-only fields are left out; a toggle is <see cref="MacroPanelFieldStyle.Toggle"/>;
    /// a choice or reference with 1 to <see cref="MaxMenuChoices"/> choices is <see cref="MacroPanelFieldStyle.Pick"/>; every other field is
    /// <see cref="MacroPanelFieldStyle.Popover"/>.
    /// </summary>
    public static IReadOnlyList<MacroPanelFieldItem> FieldItems(MacroAction action, IMacroReferenceOptions references)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(references);
        return
        [
            .. MacroActionFields.For(action)
                .Where(spec => spec.Kind != MacroFieldKind.ReadOnly && MacroFieldEditing.IsVisible(spec, action))
                .Select(spec => FieldItem(spec, action, references)),
        ];
    }

    private static MacroPanelFieldItem FieldItem(MacroFieldSpec<MacroAction> spec, MacroAction action, IMacroReferenceOptions references)
    {
        string value = spec.Read(action);
        string display = MacroFieldDisplay.Text(spec, action);
        if (spec.Kind == MacroFieldKind.Toggle)
            return new MacroPanelFieldItem(spec.Key, spec.Label, MacroPanelFieldStyle.Toggle, value, display, []);

        IReadOnlyList<MacroReferenceOption> choices = MacroFieldEditing.IsPicker(spec.Kind)
            ? MacroFieldEditing.Choices(spec, references, spec.Context?.Invoke(action))
            : [];
        return choices.Count is > 0 and <= MaxMenuChoices
            ? new MacroPanelFieldItem(spec.Key, spec.Label, MacroPanelFieldStyle.Pick, value, display, choices)
            : new MacroPanelFieldItem(spec.Key, spec.Label, MacroPanelFieldStyle.Popover, value, display, []);
    }

    /// <summary>The palette groups for the Add Action submenu and the Action Palette flyout. Ensures: same groups and order as <see cref="For"/>.</summary>
    public static IReadOnlyList<MacroPanelActionGroup> ActionGroups(IActionPalette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        return
        [
            .. palette.Available.GroupBy(descriptor => descriptor.Category).OrderBy(group => group.Key).Select(group =>
                new MacroPanelActionGroup(group.Key, group.Key.ToString(), [.. MacroEditorTransfer.PaletteEntries([.. group]).Where(entry => !entry.IsHeader)])),
        ];
    }
}

/// <summary>
/// The pure edits behind the panel's quick commands. Each returns a new macro and keeps the input unchanged (I172).
/// The action edits delegate to <see cref="MacroDraftEdits"/> (top-level slot), which keeps action ids unique across the whole macro.
/// Membership is <see cref="MacroDefinition.CollectionIds"/> only; <see cref="MacroCollection.Order"/> only orders members (<see cref="MacroCatalogOrder.MembersOf"/>).
/// </summary>
public static class MacroPanelEdits
{
    /// <summary>Ensures: the trimmed name; an empty name returns the macro unchanged.</summary>
    public static MacroDefinition Rename(MacroDefinition macro, string name)
    {
        ArgumentNullException.ThrowIfNull(macro);
        string trimmed = name?.Trim() ?? string.Empty;
        return trimmed.Length == 0 ? macro : macro with { Name = trimmed };
    }

    /// <summary>Requires: <paramref name="color"/> is <c>#RRGGBB</c> or null. Ensures: the color in upper case; null clears it.</summary>
    public static MacroDefinition SetColor(MacroDefinition macro, string? color)
    {
        ArgumentNullException.ThrowIfNull(macro);
        if (color is not null && !MacroPanelRules.IsHexColor(color))
            throw new ArgumentException("The color must be #RRGGBB.", nameof(color));

        return macro with { Color = color?.ToUpperInvariant() };
    }

    /// <summary>
    /// Ensures: the icon key as given (a glyph key such as <see cref="MacroPanelChoices.DefaultIcon"/>, a <c>nucleo:</c> key, or an
    /// <c>image:</c> key, <see cref="MacroPanelChoices.ImageIconKey"/>); null, empty, and <see cref="MacroAutoStyle.AutoIconKey"/>
    /// clear it, which makes the icon automatic (<see cref="MacroAutoStyle.IconFor"/>).
    /// </summary>
    public static MacroDefinition SetIcon(MacroDefinition macro, string? icon)
    {
        ArgumentNullException.ThrowIfNull(macro);
        return macro with { Icon = MacroAutoStyle.IsAutoIcon(icon) ? null : icon };
    }

    /// <summary>Ensures: <see cref="MacroDefinition.RunOnStartup"/> set.</summary>
    public static MacroDefinition SetRunOnStartup(MacroDefinition macro, bool value)
    {
        ArgumentNullException.ThrowIfNull(macro);
        return macro with { RunOnStartup = value };
    }

    /// <summary>Add To: adds the collection when absent, else removes it. Ensures: order of the other ids kept; a new id goes last.</summary>
    public static MacroDefinition ToggleCollection(MacroDefinition macro, string collectionId)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(collectionId);
        bool member = macro.CollectionIds.Contains(collectionId, StringComparer.OrdinalIgnoreCase);
        return macro with
        {
            CollectionIds = member
                ? [.. macro.CollectionIds.Where(id => !string.Equals(id, collectionId, StringComparison.OrdinalIgnoreCase))]
                : [.. macro.CollectionIds, collectionId],
        };
    }

    /// <summary>Move To: the macro is in <paramref name="collectionId"/> only.</summary>
    public static MacroDefinition MoveToCollection(MacroDefinition macro, string collectionId)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(collectionId);
        return macro with { CollectionIds = [collectionId] };
    }

    /// <summary>
    /// Appends <c>IActionPalette.CreateDefault(kind)</c> at the end of the top-level actions, with an id unique in the macro.
    /// Ensures: null when the kind is unknown; else the new macro and the new action id (the panel opens its popover).
    /// </summary>
    public static (MacroDefinition Macro, string ActionId)? AppendAction(MacroDefinition macro, string kind, IActionPalette palette)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(palette);
        if (palette.CreateDefault(kind) is not { } created)
            return null;

        MacroAction action = MacroPanelRules.WithUniqueId(macro, created);
        return (MacroDraftEdits.Insert(macro, MacroActionSlot.TopLevel, macro.Actions.Count, action), action.Id);
    }

    /// <summary>
    /// Add Media Action › From Explorer: appends an action that plays an imported media library item, at the end of the top-level actions.
    /// Requires: <paramref name="mediaItemId"/> is a media library item id (not blank). Ensures: an <see cref="AudioCueAction"/> when
    /// <paramref name="isAudio"/>, else a <see cref="MediaItemAction"/> (both reference media library item ids); a new id unique in the macro.
    /// </summary>
    public static (MacroDefinition Macro, string ActionId) AppendMediaAction(MacroDefinition macro, string mediaItemId, bool isAudio)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentException.ThrowIfNullOrWhiteSpace(mediaItemId);
        string id = Guid.NewGuid().ToString("N");
        MacroAction created = isAudio ? new AudioCueAction(mediaItemId) { Id = id } : new MediaItemAction(mediaItemId) { Id = id };
        MacroAction action = MacroPanelRules.WithUniqueId(macro, created);
        return (MacroDraftEdits.Insert(macro, MacroActionSlot.TopLevel, macro.Actions.Count, action), action.Id);
    }

    /// <summary>Removes the top-level action. Ensures: an unknown id returns the macro unchanged.</summary>
    public static MacroDefinition RemoveAction(MacroDefinition macro, string actionId)
    {
        ArgumentNullException.ThrowIfNull(macro);
        return MacroPanelRules.TopLevelIndex(macro, actionId) < 0 ? macro : MacroDraftEdits.Remove(macro, actionId);
    }

    /// <summary>
    /// Moves a top-level action to <paramref name="index"/> (chip drag). Requires: 0 ≤ index ≤ count − 1.
    /// Ensures: the same action instance (unknown actions keep their raw JSON, I164); an unknown id returns the macro unchanged.
    /// </summary>
    public static MacroDefinition MoveAction(MacroDefinition macro, string actionId, int index)
    {
        ArgumentNullException.ThrowIfNull(macro);
        return MacroPanelRules.TopLevelIndex(macro, actionId) < 0 ? macro : MacroDraftEdits.Move(macro, actionId, MacroActionSlot.TopLevel, index);
    }

    /// <summary>
    /// Sets one field of a top-level action through the field table (the context menu's in-place edits).
    /// Ensures: an unknown action or field, a read-only field, text that does not parse, or the same value returns the macro unchanged.
    /// </summary>
    public static MacroDefinition SetField(MacroDefinition macro, string actionId, string fieldKey, string value)
    {
        ArgumentNullException.ThrowIfNull(macro);
        MacroAction? action = macro.Actions.FirstOrDefault(a => string.Equals(a.Id, actionId, StringComparison.OrdinalIgnoreCase));
        MacroFieldSpec<MacroAction>? spec = action is null ? null : MacroActionFields.For(action).FirstOrDefault(f => string.Equals(f.Key, fieldKey, StringComparison.Ordinal));
        MacroDefinition result = macro;
        if (spec is not null)
            MacroFieldEditing.Commit(spec, action, next => result = ReplaceAction(macro, next), value ?? string.Empty);

        return result;
    }

    /// <summary>Turns a top-level action on or off (a disabled action is kept and skipped at run time). Ensures: an unknown id returns the macro unchanged.</summary>
    public static MacroDefinition SetActionEnabled(MacroDefinition macro, string actionId, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(macro);
        MacroAction? action = macro.Actions.FirstOrDefault(a => string.Equals(a.Id, actionId, StringComparison.OrdinalIgnoreCase));
        return action is null || action.Enabled == enabled ? macro : ReplaceAction(macro, action with { Enabled = enabled });
    }

    /// <summary>Replaces one top-level action by id (popover field commits). Ensures: an unknown id returns the macro unchanged.</summary>
    public static MacroDefinition ReplaceAction(MacroDefinition macro, MacroAction action)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(action);
        return MacroPanelRules.TopLevelIndex(macro, action.Id) < 0 ? macro : MacroDraftEdits.Replace(macro, action);
    }
}

/// <summary>An icon choice in the Change Icon picker.</summary>
/// <param name="Key">The stored <see cref="MacroDefinition.Icon"/> value.</param>
/// <param name="Glyph">The Segoe Fluent glyph, or the digit text for the number icons.</param>
/// <param name="Name">The accessible name.</param>
/// <param name="Set">Where the icon comes from; a <see cref="MacroIconSet.Nucleo"/> choice has an empty glyph, and the view draws <see cref="MacroPanelChoices.NucleoStem"/> of its key.</param>
public sealed record MacroIconChoice(string Key, string Glyph, string Name, MacroIconSet Set = MacroIconSet.Fluent);

/// <summary>The icon families of the icon grid; the pickers show the Fluent and Nucleo families as two grids with no titles.</summary>
public enum MacroIconSet
{
    /// <summary>The default M and the digits, drawn as text.</summary>
    Text,

    /// <summary>Segoe Fluent Icons glyphs (the WinUI system icon font).</summary>
    Fluent,

    /// <summary>The Nucleo UI outline icons made for macro tiles (<see cref="MacroPanelChoices.NucleoStems"/>).</summary>
    Nucleo,
}

/// <summary>The tile icons and colors the panel offers. Pure.</summary>
public static class MacroPanelChoices
{
    /// <summary>The icon key of the default "M" tile.</summary>
    public const string DefaultIcon = "macro";

    /// <summary>The tile color of a macro with no color (#RRGGBB).</summary>
    public const string DefaultColor = "#2D5DA8";

    /// <summary>
    /// The icon grid: the default M and the digits 1–9 and 0, then the Segoe Fluent glyphs, then the macro Nucleo icons (<see cref="MacroIconChoice.Set"/>).
    /// Ensures: no choice draws an icon that the app interface uses, so a macro tile never looks like a command (C825).
    /// </summary>
    public static IReadOnlyList<MacroIconChoice> Icons => MacroPanelPalettes.Icons;

    /// <summary>The swatch grid (rows of related hues) and the standard row; every entry is <c>#RRGGBB</c>.</summary>
    public static IReadOnlyList<string> Swatches => MacroPanelPalettes.Swatches;

    /// <summary>The prefix of a Nucleo icon key: <c>nucleo:{stem}</c>, with a stem of <see cref="NucleoStems"/> or <see cref="InterfaceNucleoStems"/>.</summary>
    public const string NucleoIconPrefix = "nucleo:";

    /// <summary>The file stems of the Nucleo icons the picker offers (host <c>Assets/Icons/Nucleo/Macro/{stem}.svg</c>).</summary>
    public static IReadOnlyList<string> NucleoStems { get; } = [.. MacroPanelPalettes.MacroNucleoIcons.Select(icon => icon.Stem)];

    /// <summary>
    /// The file stems of the Nucleo icons the app interface draws (host <c>Assets/Icons/Nucleo/{stem}.svg</c>). Older builds offered them,
    /// so a stored key still draws one, but the picker does not offer them. Ensures: disjoint from <see cref="NucleoStems"/>.
    /// </summary>
    public static IReadOnlyList<string> InterfaceNucleoStems => MacroPanelPalettes.InterfaceNucleoStems;

    /// <summary>The Fluent keys that older builds offered and the picker no longer does; each still draws its glyph (<see cref="GlyphOf"/>).</summary>
    public static IReadOnlyList<MacroIconChoice> RetiredIcons => MacroPanelPalettes.RetiredIcons;

    /// <summary>
    /// The Nucleo file stem of a <c>nucleo:</c> key. Macro JSON comes from import and hand edits, so the key is never trusted.
    /// Ensures: the stem when it is one of <see cref="NucleoStems"/> or <see cref="InterfaceNucleoStems"/> (the prefix and the stem match
    /// ignore case); else null, which shows the default glyph.
    /// </summary>
    public static string? NucleoStem(string? iconKey) =>
        iconKey is not null && iconKey.StartsWith(NucleoIconPrefix, StringComparison.OrdinalIgnoreCase)
            ? NucleoStems.Concat(InterfaceNucleoStems).FirstOrDefault(stem => string.Equals(stem, iconKey[NucleoIconPrefix.Length..], StringComparison.OrdinalIgnoreCase))
            : null;

    /// <summary>Ensures: true when <paramref name="stem"/> is one of <see cref="NucleoStems"/> (its file is in the <c>Macro</c> folder); false for an interface stem.</summary>
    public static bool IsMacroNucleoStem(string? stem) =>
        stem is not null && NucleoStems.Contains(stem, StringComparer.OrdinalIgnoreCase);

    /// <summary>The prefix of a custom image icon key: <c>image:{fileName}</c>.</summary>
    public const string ImageIconPrefix = "image:";

    /// <summary>The one folder of custom icon files, under the content root's <c>Configurations/</c> folder (C825).</summary>
    public const string IconFolderName = "MacroIcons";

    /// <summary>The largest icon image Import Icon accepts, in bytes (2 MB).</summary>
    public const long MaxImageIconBytes = 2 * 1024 * 1024;

    /// <summary>The image types Import Icon accepts (lower case, with the dot).</summary>
    public static IReadOnlyList<string> ImageIconExtensions { get; } = [".png", ".jpg", ".jpeg", ".bmp"];

    /// <summary>The file types Add Media Action › From Explorer offers (lower case, with the dot); the Media panel's Add Media picker uses this list too.</summary>
    public static IReadOnlyList<string> MediaFileTypes { get; } =
    [
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp",
        ".mp4", ".mov", ".avi", ".mkv", ".webm", ".wmv",
        ".mp3", ".wav", ".aac", ".m4a", ".flac",
    ];

    /// <summary>Ensures: the glyph of a known glyph key, offered or retired (<see cref="RetiredIcons"/>); the default glyph for null, empty, an <c>image:</c> or <c>nucleo:</c> key, or an unknown key (an unknown stored key is kept, I164).</summary>
    public static string GlyphOf(string? iconKey) =>
        iconKey is not null && MacroPanelPalettes.GlyphsByKey.TryGetValue(iconKey, out string? glyph) ? glyph : MacroPanelPalettes.Icons[0].Glyph;

    /// <summary>
    /// The stored key of a custom image icon. Requires: <paramref name="fileName"/> passes <see cref="ImageFileName"/> (else <see cref="ArgumentException"/>).
    /// </summary>
    public static string ImageIconKey(string fileName)
    {
        string key = ImageIconPrefix + fileName;
        return ImageFileName(key) is null ? throw new ArgumentException("The icon file name must be a bare file name.", nameof(fileName)) : key;
    }

    /// <summary>
    /// The icon file name of an <c>image:</c> key. Macro JSON comes from import and hand edits, so the key is never trusted.
    /// Ensures: the bare file name after the prefix (the prefix match ignores case); null for a key that is not an image key, or whose name is empty,
    /// white space, rooted, holds <c>/</c>, <c>\</c>, <c>..</c>, or a character that is not valid in a file name.
    /// A null result behaves like an unknown icon key (the default glyph).
    /// </summary>
    public static string? ImageFileName(string? iconKey)
    {
        if (iconKey is null || !iconKey.StartsWith(ImageIconPrefix, StringComparison.OrdinalIgnoreCase))
            return null;

        string name = iconKey[ImageIconPrefix.Length..];
        return MacroPanelRules.IsBareFileName(name) ? name : null;
    }

    /// <summary>Ensures: true for a media library item type of <c>audio</c> (<c>MediaLibraryItem.Type</c>, ignore case).</summary>
    public static bool IsAudioMedia(string? mediaType) => string.Equals(mediaType, "audio", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Why a panel change did not save.</summary>
public enum MacroPanelEditOutcome
{
    /// <summary>Saved.</summary>
    Saved,

    /// <summary>The edit changed nothing; nothing was written.</summary>
    Unchanged,

    /// <summary>The macro is no longer in the library.</summary>
    NotFound,

    /// <summary>The validator reports an error for the edited draft; nothing was written (I173).</summary>
    Invalid,

    /// <summary>The library refused the write (read-failed Show.json, I/O, or a version conflict).</summary>
    Failed,
}

/// <summary>The result of one panel change.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="MacroId">The id of the changed or new macro, or null.</param>
/// <param name="Message">A plain message for the panel's status line, or null on success.</param>
/// <param name="ActionId">The id of the action the change added (<see cref="IMacroPanelService.AddMediaActionAsync"/>), so the panel can open its popover; else null.</param>
public sealed record MacroPanelEditResult(MacroPanelEditOutcome Outcome, string? MacroId, string? Message, string? ActionId = null);

/// <summary>
/// The popover editor of one action. Holds one <see cref="IMacroEditorSession"/> (I172).
/// Field edits change the draft; <see cref="CommitAsync"/> saves when the draft validates; <c>Dispose</c> discards an unsaved draft (I173).
/// </summary>
public interface IMacroActionPopoverSession : IDisposable
{
    /// <summary>The macro id.</summary>
    string MacroId { get; }

    /// <summary>The action id.</summary>
    string ActionId { get; }

    /// <summary>The draft action, or null when it no longer exists (removed by another change).</summary>
    MacroAction? Action { get; }

    /// <summary>The field specs of the action (<see cref="MacroActionFields.For"/>).</summary>
    IReadOnlyList<MacroFieldSpec<MacroAction>> Fields { get; }

    /// <summary>The validation message for this action in the draft, or null.</summary>
    string? Issue { get; }

    /// <summary>True when a stored change arrived under an unsaved draft (<see cref="MacroEditorConflict"/>).</summary>
    bool HasConflict { get; }

    /// <summary>Raised after each draft change, validation change, and library change. May be raised off the UI thread.</summary>
    event EventHandler? Changed;

    /// <summary>Applies an edit to the action in the draft. Ensures: the draft changes only; nothing is written.</summary>
    void Apply(MacroAction action);

    /// <summary>
    /// Saves the draft when it adds no validation error (the rule of <see cref="IMacroPanelService.EditAsync"/>) and has no conflict.
    /// Ensures: <see cref="MacroPanelEditOutcome.Invalid"/> writes nothing and keeps the draft; Saved keeps the session open for more edits.
    /// </summary>
    Task<MacroPanelEditResult> CommitAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Every change the Macros panel makes (I173). Each macro change opens an <see cref="IMacroEditorSession"/>, applies one pure edit, and saves only a draft
/// that validates; collection changes go through <see cref="IMacroLibraryService"/>. Runs start the stored macro with <c>MacroTriggerKind.ShowControls</c>.
/// </summary>
public interface IMacroPanelService
{
    /// <summary>
    /// Applies one pure edit to the stored macro and saves it.
    /// Ensures: Unchanged when the edit returns an equal macro; NotFound when the id is absent; Invalid (nothing written) only when the edit adds an error:
    /// the draft is invalid and the stored macro is valid or has a different error (Error and Path). The library still refuses to save any invalid
    /// macro (<see cref="IMacroLibraryService.SaveMacroAsync"/>), so a stored macro that is already invalid (for example a runMacro chain past the
    /// nesting limit) changes only through an edit that makes it valid; any other edit returns Invalid with the library's message.
    /// The session opens without the media refresh (one refresh per popover open is enough, C817).
    /// </summary>
    Task<MacroPanelEditResult> EditAsync(string macroId, Func<MacroDefinition, MacroDefinition> edit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a macro named "Macro" in the collection (none for All Macros) and saves it, with the generated color
    /// (<see cref="MacroAutoStyle.ColorFor"/>) and an automatic icon. Ensures: Saved with the new id (the panel starts an inline rename).
    /// </summary>
    Task<MacroPanelEditResult> CreateAsync(string collectionId, CancellationToken cancellationToken = default);

    /// <summary>Duplicates the macro (<see cref="IMacroLibraryService.DuplicateMacroAsync"/>). Ensures: Saved with the copy's id.</summary>
    Task<MacroPanelEditResult> DuplicateAsync(string macroId, CancellationToken cancellationToken = default);

    /// <summary>Deletes the macro. The host asks first when another macro, a slide action, a MIDI binding, or an open editor references it.</summary>
    Task<MacroPanelEditResult> DeleteAsync(string macroId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a copy of <paramref name="copied"/> with new macro and action ids into the collection (Paste).
    /// Ensures: the copy's collection ids are the target collection only (none for All Macros); RunOnStartup off and no event triggers, as Duplicate.
    /// </summary>
    Task<MacroPanelEditResult> PasteAsync(MacroDefinition copied, string collectionId, CancellationToken cancellationToken = default);

    /// <summary>Opens the popover session of one action. Ensures: refreshes media first (<see cref="IMacroEditorService.OpenAsync"/>); null when the macro or the action is absent.</summary>
    Task<IMacroActionPopoverSession?> OpenActionAsync(string macroId, string actionId, CancellationToken cancellationToken = default);

    /// <summary>Starts the stored macro (never a draft, I172). Ensures: returns the run handle; a missing macro is Rejected by the engine.</summary>
    MacroRunHandle Run(string macroId);

    /// <summary>Creates a collection with the trimmed name ("Collection" when empty). Ensures: Saved with the new collection id.</summary>
    Task<MacroPanelEditResult> CreateCollectionAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Renames a collection. Ensures: an empty name changes nothing.</summary>
    Task<MacroPanelEditResult> RenameCollectionAsync(string collectionId, string name, CancellationToken cancellationToken = default);

    /// <summary>Copies a collection: a new collection named "{name} Copy" with the same members in the same order (the macros are shared, not copied).</summary>
    Task<MacroPanelEditResult> DuplicateCollectionAsync(string collectionId, CancellationToken cancellationToken = default);

    /// <summary>Deletes a collection. Ensures: its macros stay in the library.</summary>
    Task<MacroPanelEditResult> DeleteCollectionAsync(string collectionId, CancellationToken cancellationToken = default);

    /// <summary>Sets <see cref="MacroCollection.HardwareEnabled"/>.</summary>
    Task<MacroPanelEditResult> SetHardwareEnabledAsync(string collectionId, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a macro inside a collection's order (row drag). Requires: a stored collection; 0 ≤ index.
    /// Ensures: writes <see cref="MacroCollection.Order"/> as the full current member list with the move applied; an index past the end moves it last; membership is unchanged.
    /// </summary>
    Task<MacroPanelEditResult> ReorderAsync(string collectionId, string macroId, int index, CancellationToken cancellationToken = default);

    /// <summary>
    /// Add Media Action › From Explorer: imports the file into the media library (<c>IMediaLibraryService.AddRootItemAsync</c>, a copy in <c>Media/Files/</c>),
    /// then appends <see cref="MacroPanelEdits.AppendMediaAction"/> through <see cref="EditAsync"/> (I173: a draft that adds an error is not saved).
    /// Ensures: NotFound, with no import, when the macro is absent; Failed with a plain message when the import throws or returns no item;
    /// an <see cref="AudioCueAction"/> for an item of type audio (<see cref="MacroPanelChoices.IsAudioMedia"/>), else a <see cref="MediaItemAction"/>;
    /// Saved carries the new action id in <see cref="MacroPanelEditResult.ActionId"/>. An imported item stays in the media library when the edit does not save.
    /// </summary>
    Task<MacroPanelEditResult> AddMediaActionAsync(string macroId, string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Import Icon: copies an image into <c>Configurations/MacroIcons/</c> as <c>{guid}{ext}</c> and sets <c>image:{guid}{ext}</c> as the icon through <see cref="EditAsync"/>.
    /// Ensures, in this order: NotFound when the macro is absent; Invalid with a plain message for a type not in <see cref="MacroPanelChoices.ImageIconExtensions"/>,
    /// a missing file, or a file larger than <see cref="MacroPanelChoices.MaxImageIconBytes"/>; Failed when the copy fails. Nothing is copied before these checks pass,
    /// and the copy is deleted when the edit does not save. The old icon file stays (an orphan file is harmless, C825).
    /// </summary>
    Task<MacroPanelEditResult> ImportIconAsync(string macroId, string sourcePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// The absolute path of a custom icon file, for <see cref="MacroPanelLayout.Rows"/>.
    /// Ensures: null when <see cref="MacroPanelChoices.ImageFileName"/> rejects the key or the file does not exist; never throws.
    /// </summary>
    string? IconImagePath(string? iconKey);
}

/// <summary>The panel service over the editor sessions, the library, the run engine, the media library, and the icon folder.</summary>
/// <param name="editors">Popover sessions (with the media refresh).</param>
/// <param name="validator">Quick-edit sessions are built in this assembly without the media refresh.</param>
/// <param name="library">Collection writes and the catalog.</param>
/// <param name="automation">Runs.</param>
/// <param name="media">Add Media Action imports (<see cref="ChurchPresenter.Services.Media.IMediaLibraryService.AddRootItemAsync"/>).</param>
/// <param name="directories">The content root (<c>Configurations/MacroIcons/</c>).</param>
public sealed partial class MacroPanelService(
    IMacroEditorService editors,
    IMacroValidator validator,
    IMacroLibraryService library,
    IMacroAutomationService automation,
    ChurchPresenter.Services.Media.IMediaLibraryService media,
    ChurchPresenter.Services.Content.IContentDirectoryService directories) : IMacroPanelService
{
    private readonly IMacroEditorService _editors = editors ?? throw new ArgumentNullException(nameof(editors));
    private readonly IMacroValidator _validator = validator ?? throw new ArgumentNullException(nameof(validator));
    private readonly IMacroLibraryService _library = library ?? throw new ArgumentNullException(nameof(library));
    private readonly IMacroAutomationService _automation = automation ?? throw new ArgumentNullException(nameof(automation));
    private readonly ChurchPresenter.Services.Media.IMediaLibraryService _media = media ?? throw new ArgumentNullException(nameof(media));
    private readonly ChurchPresenter.Services.Content.IContentDirectoryService _directories = directories ?? throw new ArgumentNullException(nameof(directories));

    /// <inheritdoc />
    public async Task<MacroPanelEditResult> EditAsync(string macroId, Func<MacroDefinition, MacroDefinition> edit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (MacroValidationWalk.Find(_library.Current, macroId) is not { } stored)
            return MacroPanelRules.NotFound(macroId);

        // A quick edit needs no media refresh: the popover open already refreshed it (C817).
        using var session = new MacroEditorSession(_library, _validator, _automation, stored, stored);
        MacroValidationResult before = session.Validation;
        session.Update(edit);
        if (!session.IsDirty)
            return new MacroPanelEditResult(MacroPanelEditOutcome.Unchanged, stored.Id, null);

        if (MacroPanelRules.AddsError(before, session.Validation))
            return MacroPanelRules.Invalid(stored.Id, session.Validation);

        return MacroPanelRules.FromLibrary(await session.SaveAsync(cancellationToken).ConfigureAwait(false), stored.Id, "save");
    }

    /// <inheritdoc />
    public Task<MacroPanelEditResult> CreateAsync(string collectionId, CancellationToken cancellationToken = default)
    {
        string? stored = MacroPanelRules.StoredCollection(_library.Current, collectionId)?.Id;
        string id = Guid.NewGuid().ToString("N");
        // The color generator sets the color once, here; the icon stays automatic (null) and follows the actions.
        var draft = new MacroDefinition
        {
            Id = id,
            Name = "Macro",
            Color = MacroAutoStyle.ColorFor(_library.Current, id),
            CollectionIds = stored is null ? [] : [stored],
        };
        return SaveNewAsync(draft, "create", cancellationToken);
    }

    /// <inheritdoc />
    public async Task<MacroPanelEditResult> DuplicateAsync(string macroId, CancellationToken cancellationToken = default)
    {
        IReadOnlyCollection<string> before = [.. _library.Current.Macros.Keys];
        MacroLibraryResult result = await _library.DuplicateMacroAsync(macroId, cancellationToken).ConfigureAwait(false);
        string? copyId = result.Succeeded ? MacroPanelRules.NewMacroId(before, result.Catalog, macroId) : null;
        return MacroPanelRules.FromLibrary(result, copyId ?? macroId, "duplicate");
    }

    /// <inheritdoc />
    public async Task<MacroPanelEditResult> DeleteAsync(string macroId, CancellationToken cancellationToken = default) =>
        MacroPanelRules.FromLibrary(await _library.DeleteMacroAsync(macroId, cancellationToken).ConfigureAwait(false), macroId, "delete");

    /// <inheritdoc />
    public Task<MacroPanelEditResult> PasteAsync(MacroDefinition copied, string collectionId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(copied);
        string? stored = MacroPanelRules.StoredCollection(_library.Current, collectionId)?.Id;
        MacroDefinition copy = copied with
        {
            Id = Guid.NewGuid().ToString("N"),
            Actions = [.. copied.Actions.Select(MacroActionTree.WithFreshIds)],
            CollectionIds = stored is null ? [] : [stored],
            RunOnStartup = false,
            EventTriggers = [],
        };
        return SaveNewAsync(copy, "paste", cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IMacroActionPopoverSession?> OpenActionAsync(string macroId, string actionId, CancellationToken cancellationToken = default)
    {
        IMacroEditorSession? session = await _editors.OpenAsync(macroId, cancellationToken).ConfigureAwait(false);
        if (session is null)
            return null;

        if (MacroPanelRules.TopLevelIndex(session.Draft, actionId) < 0)
        {
            session.Dispose();
            return null;
        }

        return new MacroActionPopoverSession(session, actionId, _validator, _library);
    }

    /// <inheritdoc />
    public MacroRunHandle Run(string macroId) => _automation.Start(new MacroRunRequest(macroId, MacroTriggerKind.ShowControls));

    /// <inheritdoc />
    public async Task<MacroPanelEditResult> CreateCollectionAsync(string name, CancellationToken cancellationToken = default)
    {
        string trimmed = name?.Trim() ?? string.Empty;
        var collection = new MacroCollection { Id = Guid.NewGuid().ToString("N"), Name = trimmed.Length == 0 ? "Collection" : trimmed };
        return MacroPanelRules.FromLibrary(await _library.SaveCollectionAsync(collection, cancellationToken).ConfigureAwait(false), collection.Id, "create the collection");
    }

    /// <inheritdoc />
    public Task<MacroPanelEditResult> RenameCollectionAsync(string collectionId, string name, CancellationToken cancellationToken = default)
    {
        string trimmed = name?.Trim() ?? string.Empty;
        return trimmed.Length == 0
            ? Task.FromResult(new MacroPanelEditResult(MacroPanelEditOutcome.Unchanged, collectionId, null))
            : SaveCollectionAsync(collectionId, collection => collection with { Name = trimmed }, "rename the collection", cancellationToken);
    }

    /// <inheritdoc />
    public async Task<MacroPanelEditResult> DuplicateCollectionAsync(string collectionId, CancellationToken cancellationToken = default)
    {
        MacroCatalog catalog = _library.Current;
        if (MacroPanelRules.StoredCollection(catalog, collectionId) is not { } source)
            return MacroPanelRules.NotFound(collectionId);

        IReadOnlyList<string> members = [.. MacroCatalogOrder.MembersOf(catalog, source.Id).Select(macro => macro.Id)];
        var copy = source with { Id = Guid.NewGuid().ToString("N"), Name = $"{source.Name} Copy", Order = members };
        MacroLibraryResult saved = await _library.SaveCollectionAsync(copy, cancellationToken).ConfigureAwait(false);
        if (!saved.Succeeded)
            return MacroPanelRules.FromLibrary(saved, copy.Id, "duplicate the collection");

        // Membership is CollectionIds (not Order), so each member joins the copy through its own editor session (I172).
        int failed = await JoinAsync(members, copy.Id, cancellationToken).ConfigureAwait(false);
        return failed == 0
            ? new MacroPanelEditResult(MacroPanelEditOutcome.Saved, copy.Id, null)
            : new MacroPanelEditResult(MacroPanelEditOutcome.Failed, copy.Id, $"The collection was copied, but {failed} of {members.Count} macros could not join it.");
    }

    /// <inheritdoc />
    public async Task<MacroPanelEditResult> DeleteCollectionAsync(string collectionId, CancellationToken cancellationToken = default)
    {
        if (MacroPanelRules.StoredCollection(_library.Current, collectionId) is null)
            return MacroPanelRules.NotFound(collectionId);

        return MacroPanelRules.FromLibrary(await _library.DeleteCollectionAsync(collectionId, cancellationToken).ConfigureAwait(false), collectionId, "delete the collection");
    }

    /// <inheritdoc />
    public Task<MacroPanelEditResult> SetHardwareEnabledAsync(string collectionId, bool enabled, CancellationToken cancellationToken = default) =>
        SaveCollectionAsync(collectionId, collection => collection with { HardwareEnabled = enabled }, "change the collection", cancellationToken);

    /// <inheritdoc />
    public Task<MacroPanelEditResult> ReorderAsync(string collectionId, string macroId, int index, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (MacroPanelRules.MovedOrder(_library.Current, collectionId, macroId, index) is not { } order)
            return Task.FromResult(MacroPanelRules.NotFound(macroId));

        return SaveCollectionAsync(collectionId, collection => collection with { Order = order }, "reorder", cancellationToken);
    }

    private async Task<MacroPanelEditResult> SaveNewAsync(MacroDefinition draft, string verb, CancellationToken cancellationToken)
    {
        using var session = new MacroEditorSession(_library, _validator, _automation, null, draft);
        return MacroPanelRules.FromLibrary(await session.SaveAsync(cancellationToken).ConfigureAwait(false), draft.Id, verb);
    }

    // Unchanged when the edit gives an equal collection; Order is compared by its items.
    private async Task<MacroPanelEditResult> SaveCollectionAsync(string collectionId, Func<MacroCollection, MacroCollection> edit, string verb, CancellationToken cancellationToken)
    {
        if (MacroPanelRules.StoredCollection(_library.Current, collectionId) is not { } stored)
            return MacroPanelRules.NotFound(collectionId);

        MacroCollection next = edit(stored);
        if (MacroPanelRules.SameCollection(stored, next))
            return new MacroPanelEditResult(MacroPanelEditOutcome.Unchanged, stored.Id, null);

        return MacroPanelRules.FromLibrary(await _library.SaveCollectionAsync(next, cancellationToken).ConfigureAwait(false), stored.Id, verb);
    }

    private async Task<int> JoinAsync(IReadOnlyList<string> macroIds, string collectionId, CancellationToken cancellationToken)
    {
        int failed = 0;
        foreach (string id in macroIds)
        {
            MacroPanelEditResult joined = await EditAsync(id, macro => MacroPanelEdits.ToggleCollection(macro, collectionId), cancellationToken).ConfigureAwait(false);
            if (joined.Outcome != MacroPanelEditOutcome.Saved)
                failed++;
        }

        return failed;
    }
}
