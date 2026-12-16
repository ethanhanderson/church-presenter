using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

// The helpers behind MacroPanel.cs (C825, I173). Internal: the public contract is MacroPanel.cs.

/// <summary>Shared rules of the panel layout, edits, and service. Pure.</summary>
internal static class MacroPanelRules
{
    /// <summary>The stored collection with the id (case-insensitive), or null for All Macros and an unknown id.</summary>
    public static MacroCollection? StoredCollection(MacroCatalog catalog, string? collectionId) =>
        string.IsNullOrEmpty(collectionId)
            ? null
            : catalog.Collections.FirstOrDefault(collection => string.Equals(collection.Id, collectionId, StringComparison.OrdinalIgnoreCase));

    /// <summary>The index of the top-level action with the id (case-insensitive), or -1. Actions inside If branches do not count.</summary>
    public static int TopLevelIndex(MacroDefinition macro, string? actionId)
    {
        for (int i = 0; i < macro.Actions.Count; i++)
        {
            if (string.Equals(macro.Actions[i].Id, actionId, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    /// <summary>The action, with a new GUID string id when its id is already in the macro (I172).</summary>
    public static MacroAction WithUniqueId(MacroDefinition macro, MacroAction action)
    {
        HashSet<string> taken = MacroActionTree.IdList(macro.Actions).ToHashSet(StringComparer.OrdinalIgnoreCase);
        MacroAction result = action;
        while (MacroActionTree.IdList([result]).Any(taken.Contains))
            result = MacroActionTree.WithFreshIds(result);

        return result;
    }

    /// <summary>
    /// True for a bare file name: not empty or white space, not rooted, no <c>/</c> or <c>\</c>, no <c>..</c>, and no character that is not valid in a file name.
    /// Each test is its own predicate, so the rule stays readable and under the complexity limit (I132).
    /// </summary>
    public static bool IsBareFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && !HasSeparator(name) && !name.Contains("..", StringComparison.Ordinal)
        && !Path.IsPathRooted(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private static bool HasSeparator(string name) => name.Contains('/') || name.Contains('\\');

    /// <summary>True for <c>#RRGGBB</c> (hex digits in either case).</summary>
    public static bool IsHexColor(string color) =>
        color.Length == 7 && color[0] == '#' && !color.AsSpan(1).ContainsAnyExcept("0123456789abcdefABCDEF");

    /// <summary>
    /// The validator messages keyed by the top-level action they fall under (an issue inside an If branch shows on the If chip).
    /// The error comes first, then the warnings; the first message per action wins.
    /// </summary>
    public static IReadOnlyDictionary<string, string> TopLevelIssues(MacroDefinition macro, MacroValidationResult validation) =>
        MacroEditorRowText.Issues(validation, path => TopLevelIdOf(macro, path));

    /// <summary>The id of the top-level action a validator path (<c>{macroId}/{actionId}/…</c>) starts in, or null.</summary>
    public static string? TopLevelIdOf(MacroDefinition macro, string? path)
    {
        string prefix = macro.Id + "/";
        if (path is null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        string first = path[prefix.Length..].Split('/')[0];
        int index = TopLevelIndex(macro, first);
        return index < 0 ? null : macro.Actions[index].Id;
    }

    /// <summary>One panel row.</summary>
    public static MacroPanelRow Row(MacroDefinition macro, MacroValidationResult validation, bool isRunning, IActionPalette palette, string? iconImagePath = null)
    {
        string? warning = FirstMessage(validation);
        string color = string.IsNullOrWhiteSpace(macro.Color) ? MacroPanelChoices.DefaultColor : macro.Color;
        string icon = MacroAutoStyle.ResolvedIcon(macro);
        string glyph = MacroPanelChoices.GlyphOf(icon);
        return new MacroPanelRow(
            macro.Id,
            macro.Name,
            color,
            glyph,
            iconImagePath,
            MacroPanelChoices.NucleoStem(icon),
            MacroPanelLayout.Chips(macro, validation, new HashSet<string>(), palette),
            warning is not null,
            warning,
            macro.RunOnStartup,
            macro.EventTriggers.Count > 0,
            isRunning,
            AutomationName(macro, isRunning, warning));
    }

    /// <summary>One chip of a top-level action.</summary>
    public static MacroPanelChip Chip(MacroAction action, string? issue, bool isActive, IActionPalette palette)
    {
        MacroActionDescriptor? descriptor = palette.Describe(action.Kind);
        string name = descriptor?.DisplayName ?? action.Kind;
        string summary = MacroEditorRowText.Summary(action, descriptor, palette);
        string title = summary.Length == 0 ? name : $"{name}: {summary}";
        string glyph = descriptor is null ? MacroEditorRowText.UnknownGlyph : MacroEditorRowText.Glyph(descriptor.Glyph);
        return new MacroPanelChip(action.Id, action.Kind, glyph, title, issue, EditsInPopover(action, descriptor), isActive, action.Enabled);
    }

    /// <summary>If, WaitUntil, unsupported actions, and kinds with no fields open the full editor instead.</summary>
    public static bool EditsInPopover(MacroAction action, MacroActionDescriptor? descriptor) =>
        descriptor is not null
        && action is not (IfAction or WaitUntilAction or UnsupportedMacroAction)
        && MacroActionFields.For(action).Count > 0;

    /// <summary>The first validation message: the error when invalid, else the first warning; null when there is none.</summary>
    public static string? FirstMessage(MacroValidationResult validation)
    {
        MacroValidationResult? first = validation.IsValid ? validation.Warnings.FirstOrDefault() : validation;
        return first is null ? null : first.Message ?? first.Error.ToString();
    }

    /// <summary>
    /// I173: an edit is refused only when it ADDS an error, so a macro that is already invalid can still be edited and repaired.
    /// Ensures: true when the draft is invalid and the stored macro is valid or has a different error (Error or Path).
    /// </summary>
    public static bool AddsError(MacroValidationResult stored, MacroValidationResult draft) =>
        !draft.IsValid
        && (stored.IsValid || stored.Error != draft.Error || !string.Equals(stored.Path, draft.Path, StringComparison.OrdinalIgnoreCase));

    /// <summary>The validation of the stored macro against the catalog with the stored macro in place; valid when there is none.</summary>
    public static MacroValidationResult ValidateStored(IMacroValidator validator, MacroCatalog catalog, MacroDefinition? stored)
    {
        if (stored is null)
            return MacroValidationResult.Valid;

        var macros = new Dictionary<string, MacroDefinition>(catalog.Macros, StringComparer.OrdinalIgnoreCase) { [stored.Id] = stored };
        return validator.Validate(stored.Id, catalog with { Macros = macros });
    }

    /// <summary>The panel result of a library write.</summary>
    public static MacroPanelEditResult FromLibrary(MacroLibraryResult result, string? id, string verb) => result.Error switch
    {
        MacroLibraryError.None => new MacroPanelEditResult(MacroPanelEditOutcome.Saved, id, null),
        MacroLibraryError.NotFound => new MacroPanelEditResult(MacroPanelEditOutcome.NotFound, id, MacroEditorStatus.Failure(result, verb)),
        MacroLibraryError.Invalid => new MacroPanelEditResult(MacroPanelEditOutcome.Invalid, id, MacroEditorStatus.Failure(result, verb)),
        _ => new MacroPanelEditResult(MacroPanelEditOutcome.Failed, id, MacroEditorStatus.Failure(result, verb)),
    };

    public static MacroPanelEditResult NotFound(string? id) => new(MacroPanelEditOutcome.NotFound, id, "It is no longer in the library.");

    public static MacroPanelEditResult Invalid(string? id, MacroValidationResult validation) =>
        new(MacroPanelEditOutcome.Invalid, id, $"Not saved: {MacroEditorStatus.ValidationError(validation)}");

    /// <summary>The id of the copy a duplicate added: a new id whose macro is named "{source name} copy", else any new id.</summary>
    public static string? NewMacroId(IReadOnlyCollection<string> before, MacroCatalog after, string sourceId)
    {
        HashSet<string> old = before.ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<MacroDefinition> added = [.. after.Macros.Values.Where(macro => !old.Contains(macro.Id))];
        string? expected = MacroValidationWalk.Find(after, sourceId) is { } source ? $"{source.Name} copy" : null;
        return (added.FirstOrDefault(macro => string.Equals(macro.Name, expected, StringComparison.Ordinal)) ?? added.FirstOrDefault())?.Id;
    }

    /// <summary>
    /// The full current member list of a stored collection with the macro moved to <paramref name="index"/> (past the end: last).
    /// Returns null when the collection is not stored or the macro is not a member.
    /// </summary>
    public static IReadOnlyList<string>? MovedOrder(MacroCatalog catalog, string collectionId, string macroId, int index)
    {
        if (StoredCollection(catalog, collectionId) is not { } collection)
            return null;

        List<string> order = [.. MacroCatalogOrder.MembersOf(catalog, collection.Id).Select(macro => macro.Id)];
        int from = order.FindIndex(id => string.Equals(id, macroId, StringComparison.OrdinalIgnoreCase));
        if (from < 0)
            return null;

        string moved = order[from];
        order.RemoveAt(from);
        order.Insert(Math.Min(index, order.Count), moved);
        return order;
    }

    /// <summary>Value equality of two collections; <see cref="MacroCollection.Order"/> compares by its items.</summary>
    public static bool SameCollection(MacroCollection left, MacroCollection right) =>
        string.Equals(left.Id, right.Id, StringComparison.Ordinal) && string.Equals(left.Name, right.Name, StringComparison.Ordinal)
        && left.HardwareEnabled == right.HardwareEnabled && left.Order.SequenceEqual(right.Order, StringComparer.Ordinal);

    private static string AutomationName(MacroDefinition macro, bool isRunning, string? warning)
    {
        string name = string.IsNullOrWhiteSpace(macro.Name) ? "Macro" : macro.Name;
        string count = macro.Actions.Count == 1 ? "1 action" : $"{macro.Actions.Count} actions";
        string state = isRunning ? "Running" : string.Empty;
        string issue = warning is null ? string.Empty : $"Warning: {warning}";
        return string.Join(", ", new[] { name, count, state, issue }.Where(part => part.Length > 0));
    }
}

/// <summary>The icon and color tables of <see cref="MacroPanelChoices"/>.</summary>
internal static class MacroPanelPalettes
{
    /// <summary>
    /// The Nucleo UI outline icons that the app interface draws (host <c>Assets/Icons/Nucleo/{stem}.svg</c>, the inspector icons).
    /// The picker does not offer them, so a macro tile never looks like a command; a key that names one still draws it (C825).
    /// Declared before <see cref="Icons"/>, which reads the Nucleo tables while the type initializes.
    /// </summary>
    public static IReadOnlyList<string> InterfaceNucleoStems { get; } =
    [
        "align-2-distribute-horizontal",
        "align-2-distribute-vertical",
        "align-bottom",
        "align-horizontal",
        "align-left",
        "align-right",
        "align-tidy-up",
        "align-top",
        "align-vertical",
        "angle",
        "animation-obj",
        "arrow-down-to-line",
        "arrow-up-to-line",
        "arrows-opposite-direction-x",
        "arrows-to-line-y",
        "aspect-ratio-square",
        "border",
        "border-width",
        "bullet-list",
        "bullseye",
        "chart-pie",
        "circles-four",
        "corner-radius",
        "corner-radius-bottom-right",
        "corner-radius-individual",
        "corner-radius-top-left",
        "corner-radius-top-right",
        "droplet",
        "expand",
        "eye",
        "eye-slash",
        "fill",
        "flip-horizontal",
        "flip-vertical",
        "gradient",
        "image",
        "letter-spacing",
        "line-height",
        "material-2",
        "ordered-list",
        "rotate-obj-clockwise",
        "sliders",
        "square-dotted",
        "star",
        "text-align-center",
        "text-align-justify",
        "text-align-left",
        "text-align-right",
        "text-skip-ink",
        "text-skip-ink-off",
        "text-strikethrough",
        "text-underline",
        "text-underline-dotted",
        "text-underline-solid",
        "text-underline-wavy",
    ];

    /// <summary>
    /// The Nucleo UI outline icons made for macro tiles (host <c>Assets/Icons/Nucleo/Macro/{stem}.svg</c>), with their names, grouped by
    /// theme in grid order: sound, playback, video and screens, light and stage, church and people, time, messages, places and nature, then
    /// everything else.
    /// Ensures: no stem is also in <see cref="InterfaceNucleoStems"/>.
    /// </summary>
    public static IReadOnlyList<(string Stem, string Name)> MacroNucleoIcons { get; } =
    [
        new("music-note", "Music note"),
        new("music-note-2", "Notes"),
        new("music", "Music"),
        new("music-album", "Album art"),
        new("music-playlist", "Music playlist"),
        new("playlist", "Playlist"),
        new("microphone", "Microphone"),
        new("microphone-2", "Studio microphone"),
        new("microphone-3", "Podcast microphone"),
        new("headphones", "Headphones"),
        new("headphones-2", "Headphones (closed)"),
        new("earphones", "Earphones"),
        new("speaker", "Speaker"),
        new("volume-up", "Volume"),
        new("waveform-lines", "Waveform"),
        new("album", "Album"),
        new("radio", "Radio"),
        new("podcast", "Podcast"),
        new("equalizer", "Equalizer"),
        new("ear-sound", "Listen"),
        new("media-play", "Play"),
        new("media-pause", "Pause"),
        new("media-stop", "Stop"),
        new("media-next", "Next"),
        new("media-previous", "Previous"),
        new("media-fast-forward", "Fast forward"),
        new("media-record", "Record"),
        new("repeat", "Repeat"),
        new("shuffle", "Shuffle"),
        new("video", "Video"),
        new("video-2", "Video camera"),
        new("film", "Film"),
        new("film-play", "Play film"),
        new("clapperboard", "Clapperboard"),
        new("camera", "Camera"),
        new("camera-2", "Photo camera"),
        new("live", "Live"),
        new("cloud-streaming", "Cloud stream"),
        new("presentation-screen", "Screen"),
        new("presentation-screen-play", "Play on screen"),
        new("slideshow", "Slideshow"),
        new("layers-stacked", "Layers"),
        new("tv", "TV"),
        new("monitor", "Monitor"),
        new("monitor-video", "Video call"),
        new("screen-sharing", "Screen share"),
        new("images", "Images"),
        new("photo", "Photo"),
        new("photo-frame", "Picture frame"),
        new("lightbulb", "Lightbulb"),
        new("light-spark", "Spark"),
        new("light-switch", "Light switch"),
        new("area-light", "Stage light"),
        new("sun", "Sun"),
        new("sunrise", "Sunrise"),
        new("sunset", "Sunset"),
        new("moon", "Moon"),
        new("moon-stars", "Night"),
        new("sparkle", "Sparkle"),
        new("stars", "Stars"),
        new("star-2", "Star"),
        new("fireworks", "Fireworks"),
        new("fire", "Fire"),
        new("flame", "Flame"),
        new("bolt-lightning", "Lightning"),
        new("bolt", "Bolt"),
        new("stage", "Stage"),
        new("lectern", "Lectern"),
        new("chair", "Chair"),
        new("magic-wand", "Magic wand"),
        new("wand-sparkle", "Sparkle wand"),
        new("magic-hat", "Magic hat"),
        new("church", "Church"),
        new("church-2", "Chapel"),
        new("candle", "Candle"),
        new("users", "Small group"),
        new("user-group", "Team"),
        new("people", "Congregation"),
        new("user", "Person"),
        new("user-voice", "Speaker voice"),
        new("hand-wave", "Wave"),
        new("hands-heart", "Care"),
        new("heart-hand", "Giving"),
        new("handshake", "Handshake"),
        new("heart", "Heart"),
        new("hearts", "Love"),
        new("child", "Child"),
        new("baby-carriage", "Nursery"),
        new("crown", "Crown"),
        new("gift", "Gift"),
        new("cake", "Cake"),
        new("party", "Party"),
        new("coffee", "Coffee"),
        new("cup-togo", "Coffee to go"),
        new("wine-glass", "Communion cup"),
        new("pizza-slice", "Pizza"),
        new("clock", "Clock"),
        new("alarm-clock", "Alarm"),
        new("timer", "Timer"),
        new("stopwatch", "Stopwatch"),
        new("hourglass", "Hourglass"),
        new("calendar", "Calendar"),
        new("calendar-event", "Event"),
        new("calendar-heart", "Special day"),
        new("calendar-star", "Highlight day"),
        new("bell", "Bell"),
        new("bell-on", "Ringing bell"),
        new("megaphone", "Megaphone"),
        new("message", "Message"),
        new("chat-bubble-quote", "Quote"),
        new("chats", "Chats"),
        new("chat-bubble-heart", "Encouragement"),
        new("phone", "Phone"),
        new("mailbox", "Mailbox"),
        new("envelope", "Mail"),
        new("flag", "Flag"),
        new("flag-2", "Banner"),
        new("flag-checkered", "Finish flag"),
        new("trophy", "Trophy"),
        new("award", "Award"),
        new("medal", "Medal"),
        new("target", "Target"),
        new("rocket", "Rocket"),
        new("globe", "Globe"),
        new("earth", "Earth"),
        new("map-pin", "Map pin"),
        new("location", "Location"),
        new("house", "House"),
        new("door-open", "Open door"),
        new("key", "Key"),
        new("lock", "Lock"),
        new("shield-check", "Protected"),
        new("umbrella", "Umbrella"),
        new("cloud", "Cloud"),
        new("rainbow", "Rainbow"),
        new("leaf", "Leaf"),
        new("tree", "Tree"),
        new("flower", "Flower"),
        new("snowflake", "Snowflake"),
        new("water-wave", "Water"),
        new("wind", "Wind"),
        new("book-open", "Open book"),
        new("book", "Book"),
        new("books", "Books"),
        new("bookmark", "Bookmark"),
        new("scroll", "Scroll"),
        new("notebook", "Notebook"),
        new("palette", "Palette"),
        new("paintbrush", "Paintbrush"),
        new("brush", "Brush"),
        new("puzzle-piece", "Puzzle piece"),
        new("dice", "Dice"),
        new("gamepad", "Gamepad"),
        new("ticket", "Ticket"),
        new("car", "Car"),
        new("bus", "Bus"),
        new("signal", "Signal"),
        new("wifi", "Wi-Fi"),
        new("antenna", "Antenna"),
        new("satellite-dish", "Satellite"),
        new("plug", "Plug"),
        new("gauge", "Gauge"),
        new("toggle", "Toggle"),
        new("face-smile", "Smile"),
        new("face-grin", "Grin"),
        new("face-laughing", "Laugh"),
        new("thumbs-up", "Thumbs up"),
        new("branch-out", "Branch"),
        new("brackets-curly", "Variable"),
    ];

    /// <summary>
    /// The icon grid: the default M and the digits (text), then the Segoe Fluent Icons glyphs, then the macro Nucleo icons.
    /// Requires: no Fluent choice draws a glyph that the app interface uses (checked by a test against the host sources), each code point
    /// is in SegoeIcons.ttf, and no two keys share a glyph. A key keeps its glyph for as long as it exists, so a stored key never changes
    /// what it draws.
    /// </summary>
    public static IReadOnlyList<MacroIconChoice> Icons { get; } =
    [
        new(MacroPanelChoices.DefaultIcon, "M", "Macro", MacroIconSet.Text),
        .. "1234567890".Select(digit => new MacroIconChoice(digit.ToString(), digit.ToString(), $"Number {digit}", MacroIconSet.Text)),
        new("camera", "\uE722", "Camera"),
        new("mic", "\uE720", "Microphone"),
        new("lights", "\uEA80", "Lights"),
        new("stream", "\uE93E", "Stream"),
        new("bell", "\uEA8F", "Bell"),
        new("home", "\uE80F", "Home"),
        new("repeat", "\uE8EE", "Repeat"),
        new("shuffle", "\uE8B1", "Shuffle"),
        new("projector", "\uE95D", "Projector"),
        new("brightness", "\uE706", "Brightness"),
        new("comment", "\uE90A", "Comment"),
        new("pin", "\uE718", "Pin"),
        new("heart", "\uEB51", "Heart"),
        new("like", "\uE8E1", "Like"),
        new("equalizer", "\uE9E9", "Equalizer"),
        new("keyboard", "\uE765", "Keyboard"),
        new("gamepad", "\uE7FC", "Game controller"),
        new("phone", "\uE717", "Phone"),
        new("tag", "\uE8EC", "Tag"),
        new("car", "\uE804", "Car"),
        new("headset", "\uE95B", "Headset"),
        new("volume-loud", "\uE995", "Loud"),
        new("disc", "\uE958", "Disc"),
        new("antenna", "\uE88A", "Antenna"),
        new("wifi", "\uE701", "Wireless"),
        new("remote", "\uE951", "Remote"),
        new("mouse", "\uE962", "Mouse"),
        new("chip", "\uE950", "Chip"),
        new("printer", "\uE749", "Printer"),
        new("siren", "\uE781", "Siren"),
        new("thermometer", "\uE9CA", "Temperature"),
        new("waves", "\uEDA8", "Waves"),
        new("dislike", "\uE8E0", "Dislike"),
        new("chat", "\uE8F2", "Chat"),
        new("group", "\uE902", "Group"),
        new("run", "\uE805", "Run"),
        new("heartbeat", "\uE95E", "Heartbeat"),
        new("graduation", "\uE7BE", "Graduation"),
        new("gift-bag", "\uE719", "Bag"),
        new("cart", "\uE7BF", "Cart"),
        new("world", "\uE909", "World"),
        new("city", "\uEC06", "City"),
        new("bank", "\uE825", "Bank"),
        new("tower", "\uEC05", "Tower"),
        new("airplane", "\uE709", "Airplane"),
        new("train", "\uE7C0", "Train"),
        new("ship", "\uE7E3", "Ship"),
        new("traffic-light", "\uEF31", "Traffic light"),
        new("mail-open", "\uE8C3", "Open mail"),
        new("at", "\uE910", "Mention"),
        new("attach", "\uE723", "Attach"),
        new("briefcase", "\uE821", "Briefcase"),
        new("checklist", "\uE9D5", "Checklist"),
        new("chart", "\uE9D2", "Chart"),
        new("pie-chart", "\uEB05", "Pie chart"),
        new("trend", "\uEAFC", "Trend"),
        new("database", "\uEE94", "Database"),
        new("wrench", "\uE90F", "Wrench"),
        new("tools", "\uEC7A", "Tools"),
        new("gears", "\uE9F5", "Gears"),
        new("broom", "\uEA99", "Broom"),
        new("bug", "\uEBE8", "Bug"),
        new("shield", "\uEA18", "Shield"),
        new("fingerprint", "\uE928", "Fingerprint"),
        new("pencil", "\uEB7E", "Pencil"),
        new("pen", "\uEDFB", "Pen"),
        new("eyedropper", "\uEF3C", "Eyedropper"),
        new("clock-face", "\uED5A", "Clock face"),
        .. MacroNucleoIcons.Select(icon => new MacroIconChoice(MacroPanelChoices.NucleoIconPrefix + icon.Stem, string.Empty, icon.Name, MacroIconSet.Nucleo)),
    ];

    /// <summary>
    /// Fluent keys that older builds offered and the picker no longer does, most because the app interface uses their glyphs.
    /// A macro that stores one still draws it (<see cref="GlyphsByKey"/>); the picker selects nothing for it.
    /// </summary>
    public static IReadOnlyList<MacroIconChoice> RetiredIcons { get; } =
    [
        new("music", "\uEC4F", "Music"),
        new("video", "\uE714", "Video"),
        new("timer", "\uE916", "Timer"),
        new("message", "\uE8BD", "Message"),
        new("look", "\uE890", "Look"),
        new("clear", "\uE894", "Clear"),
        new("play", "\uE768", "Play"),
        new("stop", "\uE71A", "Stop"),
        new("power", "\uE7E8", "Power"),
        new("star", "\uE734", "Star"),
        new("pause", "\uE769", "Pause"),
        new("previous", "\uE892", "Previous"),
        new("next", "\uE893", "Next"),
        new("record", "\uE7C8", "Record"),
        new("volume", "\uE767", "Volume"),
        new("mute", "\uE74F", "Mute"),
        new("audio", "\uE8D6", "Audio"),
        new("slideshow", "\uE786", "Slides"),
        new("picture", "\uEB9F", "Picture"),
        new("monitor", "\uE7F4", "Screen"),
        new("globe", "\uE774", "Globe"),
        new("link", "\uE71B", "Link"),
        new("clock", "\uE823", "Clock"),
        new("calendar", "\uE787", "Calendar"),
        new("megaphone", "\uE789", "Megaphone"),
        new("mail", "\uE715", "Mail"),
        new("flag", "\uE7C1", "Flag"),
        new("lightning", "\uE945", "Lightning"),
        new("people", "\uE716", "People"),
        new("person", "\uE77B", "Person"),
        new("settings", "\uE713", "Settings"),
        new("layers", "\uE81E", "Layers"),
        new("eraser", "\uE75C", "Eraser"),
        new("delete", "\uE74D", "Delete"),
        new("refresh", "\uE72C", "Refresh"),
        new("sync", "\uE895", "Sync"),
        new("lock", "\uE72E", "Lock"),
        new("unlock", "\uE785", "Unlock"),
        new("warning", "\uE7BA", "Warning"),
        new("info", "\uE946", "Info"),
        new("help", "\uE897", "Help"),
        new("check", "\uE73E", "Check"),
        new("cancel", "\uE711", "Cancel"),
        new("add", "\uE710", "Add"),
        new("up", "\uE74A", "Up"),
        new("down", "\uE74B", "Down"),
        new("back", "\uE72B", "Back"),
        new("forward", "\uE72A", "Forward"),
        new("fullscreen", "\uE740", "Full screen"),
        new("code", "\uE943", "Code"),
        new("branch", "\uE8AB", "Branch"),
        new("devices", "\uE772", "Devices"),
        new("download", "\uE896", "Download"),
        new("upload", "\uE898", "Upload"),
        new("save", "\uE74E", "Save"),
        new("folder", "\uE8B7", "Folder"),
        new("list", "\uE8FD", "List"),
        new("playlist", "\uE90B", "Playlist"),
        new("edit", "\uE70F", "Edit"),
        new("color", "\uE790", "Color"),
        new("font", "\uE8D2", "Font"),
        new("prop", "\uE7C3", "Prop"),
    ];

    /// <summary>The glyph of each icon key that draws a glyph: the offered and the retired ones (case-insensitive).</summary>
    public static IReadOnlyDictionary<string, string> GlyphsByKey { get; } =
        Icons.Where(icon => icon.Set != MacroIconSet.Nucleo).Concat(RetiredIcons)
            .ToDictionary(icon => icon.Key, icon => icon.Glyph, StringComparer.OrdinalIgnoreCase);

    /// <summary>Four rows of eight related hues (light to dark: red, orange, yellow, green, teal, blue, purple, pink), then the standard row.</summary>
    public static IReadOnlyList<string> Swatches { get; } =
    [
        "#F4A6A6", "#F7C59F", "#F9E79F", "#A9DFBF", "#A3E4D7", "#AED6F1", "#D2B4DE", "#F5B7D1",
        "#E74C3C", "#E67E22", "#F1C40F", "#2ECC71", "#1ABC9C", "#3498DB", "#9B59B6", "#E84393",
        "#C0392B", "#D35400", "#D4AC0D", "#27AE60", "#16A085", "#2874A6", "#8E44AD", "#C2185B",
        "#7B241C", "#873600", "#7D6608", "#145A32", "#0E6251", "#1A3A6B", "#4A235A", "#880E4F",
        "#FFFFFF", "#D9D9D9", "#A6A6A6", "#737373", "#404040", "#262626", "#000000", MacroPanelChoices.DefaultColor,
    ];
}

/// <summary>
/// The popover editor of one top-level action over one <see cref="IMacroEditorSession"/> (I172, I173).
/// Apply changes the draft only; CommitAsync saves under the panel rule; Dispose discards an unsaved draft.
/// </summary>
internal sealed class MacroActionPopoverSession : IMacroActionPopoverSession
{
    private readonly IMacroEditorSession _session;
    private readonly IMacroValidator _validator;
    private readonly IMacroLibraryService _library;
    private int _disposed;

    public MacroActionPopoverSession(IMacroEditorSession session, string actionId, IMacroValidator validator, IMacroLibraryService library)
    {
        _session = session;
        _validator = validator;
        _library = library;
        MacroId = session.Draft.Id;
        ActionId = session.Draft.Actions[MacroPanelRules.TopLevelIndex(session.Draft, actionId)].Id;
        _session.Changed += OnSessionChanged;
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public string MacroId { get; }

    /// <inheritdoc />
    public string ActionId { get; }

    /// <inheritdoc />
    public MacroAction? Action
    {
        get
        {
            MacroDefinition draft = _session.Draft;
            int index = MacroPanelRules.TopLevelIndex(draft, ActionId);
            return index < 0 ? null : draft.Actions[index];
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<MacroFieldSpec<MacroAction>> Fields => Action is { } action ? MacroActionFields.For(action) : [];

    /// <inheritdoc />
    public string? Issue => MacroPanelRules.TopLevelIssues(_session.Draft, _session.Validation).GetValueOrDefault(ActionId);

    /// <inheritdoc />
    public bool HasConflict => _session.Conflict != MacroEditorConflict.None;

    /// <inheritdoc />
    public void Apply(MacroAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!string.Equals(action.Id, ActionId, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"The popover edits the action '{ActionId}' only.", nameof(action));

        _session.Update(macro => MacroPanelEdits.ReplaceAction(macro, action));
    }

    /// <inheritdoc />
    public async Task<MacroPanelEditResult> CommitAsync(CancellationToken cancellationToken = default)
    {
        if (HasConflict)
            return new MacroPanelEditResult(MacroPanelEditOutcome.Failed, MacroId, MacroEditorStatus.ConflictText(_session.Conflict));

        if (!_session.IsDirty)
            return new MacroPanelEditResult(MacroPanelEditOutcome.Unchanged, MacroId, null);

        MacroValidationResult stored = MacroPanelRules.ValidateStored(_validator, _library.Current, _session.Stored);
        if (MacroPanelRules.AddsError(stored, _session.Validation))
            return MacroPanelRules.Invalid(MacroId, _session.Validation);

        return MacroPanelRules.FromLibrary(await _session.SaveAsync(cancellationToken).ConfigureAwait(false), MacroId, "save");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _session.Changed -= OnSessionChanged;
        _session.Dispose();
    }

    private void OnSessionChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
