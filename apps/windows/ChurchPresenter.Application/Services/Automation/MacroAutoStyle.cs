using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

/// <summary>
/// The automatic tile icon and color of a macro (C825). Pure.
/// The icon is derived each time the macro is read: a macro whose stored icon is empty or <see cref="AutoIconKey"/> shows
/// <see cref="IconFor"/>, so the icon follows every change to its actions, whichever path wrote them. The color is chosen once,
/// when a macro is created (<see cref="ColorFor"/>), and stored like a picked color.
/// </summary>
public static class MacroAutoStyle
{
    /// <summary>The icon key of the picker's Automatic button; stored as null (<see cref="MacroPanelEdits.SetIcon"/>).</summary>
    public const string AutoIconKey = "auto";

    /// <summary>The automatic icon of a mix of actions that no one kind or category describes.</summary>
    public const string MixedIcon = MacroPanelChoices.NucleoIconPrefix + "media-play";

    // An icon describes the set when its actions carry at least this share of the weight; else a category must carry CategoryShare.
    private const double IconShare = 0.5;
    private const double CategoryShare = 0.6;

    /// <summary>The least WCAG 2 contrast of the white tile glyph on a generated color (the AA level for normal text).</summary>
    public const double MinContrast = 4.5;

    /// <summary>
    /// The colors <see cref="ColorFor"/> chooses from: the swatches of the three hue rows (not the pastel or gray rows) on which the white
    /// tile glyph has at least <see cref="MinContrast"/>. Ensures: the darkest row qualifies whole, so all eight hues are offered.
    /// </summary>
    public static IReadOnlyList<string> Colors { get; } =
        [.. MacroPanelChoices.Swatches.Skip(8).Take(24).Where(color => ContrastWithWhite(color) >= MinContrast)];

    /// <summary>The WCAG 2 contrast ratio of white on a <c>#RRGGBB</c> color.</summary>
    public static double ContrastWithWhite(string color)
    {
        ArgumentNullException.ThrowIfNull(color);
        double luminance = new[] { 1, 3, 5 }
            .Select(start => Convert.ToInt32(color.Substring(start, 2), 16) / 255.0)
            .Select(channel => channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4))
            .Zip(new[] { 0.2126, 0.7152, 0.0722 }, (channel, weight) => channel * weight)
            .Sum();
        return 1.05 / (luminance + 0.05);
    }

    /// <summary>Ensures: true for null, empty, white space, and <see cref="AutoIconKey"/> (ignore case).</summary>
    public static bool IsAutoIcon(string? iconKey) =>
        string.IsNullOrWhiteSpace(iconKey) || string.Equals(iconKey, AutoIconKey, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The icon key a stored icon stands for. Older builds stored a raw Segoe glyph such as U+E756 (the legacy <c>iconKey</c>), in the
    /// legacy shape and in macros upgraded and saved since, so this runs at read time and the stored string is kept (I164).
    /// Ensures: null for an automatic icon (<see cref="IsAutoIcon"/>) and for a single private-use character that no Fluent key draws
    /// (it would show the M); the key of the Fluent choice, offered or retired, that draws such a character; any other value unchanged.
    /// </summary>
    public static string? StoredKey(string? icon)
    {
        if (IsAutoIcon(icon))
            return null;

        if (icon!.Length != 1 || icon[0] is < '\uE000' or > '\uF8FF')
            return icon;

        return MacroPanelChoices.Icons.Where(choice => choice.Set == MacroIconSet.Fluent).Concat(MacroPanelChoices.RetiredIcons)
            .FirstOrDefault(choice => choice.Glyph == icon)?.Key;
    }

    /// <summary>Ensures: true when the macro's icon is automatic: no stored key (<see cref="StoredKey"/> is null).</summary>
    public static bool IsAuto(MacroDefinition macro)
    {
        ArgumentNullException.ThrowIfNull(macro);
        return StoredKey(macro.Icon) is null;
    }

    /// <summary>Ensures: the stored icon key (<see cref="StoredKey"/>), or <see cref="IconFor"/> when the icon is automatic.</summary>
    public static string ResolvedIcon(MacroDefinition macro)
    {
        ArgumentNullException.ThrowIfNull(macro);
        return StoredKey(macro.Icon) ?? IconFor(macro);
    }

    /// <summary>
    /// The icon key that best describes the macro's actions as a set: every action at any depth (If branches included), the turned-on
    /// ones only unless all are off. Ensures: <see cref="MacroPanelChoices.DefaultIcon"/> with no known action; else the icon of the
    /// actions that carry at least half of the weight (logic actions such as Wait and If weigh less, so they do not name a macro that
    /// mostly does something else); else the icon of a category that carries at least 60 %; else <see cref="MixedIcon"/>. Ties go to
    /// the earlier action. Every result is a key of <see cref="MacroPanelChoices.Icons"/>, which the app interface does not use.
    /// </summary>
    public static string IconFor(MacroDefinition macro)
    {
        ArgumentNullException.ThrowIfNull(macro);
        List<MacroAutoIconRule> rules = Rules(macro);
        if (rules.Count == 0)
            return MacroPanelChoices.DefaultIcon;

        double total = rules.Sum(rule => rule.Weight);
        (string icon, double iconWeight) = Heaviest(rules, rule => rule.Icon);
        if (iconWeight >= total * IconShare)
            return icon;

        (string category, double categoryWeight) = Heaviest(rules, rule => rule.Category.ToString());
        return categoryWeight >= total * CategoryShare ? CategoryIcons[Enum.Parse<MacroActionCategory>(category)] : MixedIcon;
    }

    /// <summary>
    /// The color for a new macro. Ensures: one of <see cref="Colors"/>; the one fewest other macros of <paramref name="catalog"/> use
    /// (case-insensitive), so new macros spread over the hues; ties go in a fixed order that starts at a hash of
    /// <paramref name="macroId"/>. The same catalog and id always give the same color.
    /// </summary>
    public static string ColorFor(MacroCatalog catalog, string macroId)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(macroId);
        Dictionary<string, int> used = catalog.Macros.Values
            .Where(macro => !string.Equals(macro.Id, macroId, StringComparison.OrdinalIgnoreCase) && macro.Color is not null)
            .GroupBy(macro => macro.Color!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);

        int start = (int)(Fnv(macroId) % (uint)Colors.Count);
        return Enumerable.Range(0, Colors.Count)
            .Select(step => Colors[(start + step) % Colors.Count])
            .MinBy(color => used.GetValueOrDefault(color))!;
    }

    private static List<MacroAutoIconRule> Rules(MacroDefinition macro)
    {
        List<MacroAction> all = [.. Flatten(macro.Actions)];
        List<MacroAction> on = [.. all.Where(action => action.Enabled)];
        return [.. (on.Count > 0 ? on : all).Select(action => KindRules.GetValueOrDefault(action.Kind)).OfType<MacroAutoIconRule>()];
    }

    private static IEnumerable<MacroAction> Flatten(IEnumerable<MacroAction> actions) =>
        actions.SelectMany(action => action is IfAction branch
            ? new[] { action }.Concat(Flatten(branch.Then)).Concat(Flatten(branch.Else ?? []))
            : [action]);

    // GroupBy keeps first-seen order and MaxBy returns the first maximum, so a tie goes to the earlier action.
    private static (string Key, double Weight) Heaviest(List<MacroAutoIconRule> rules, Func<MacroAutoIconRule, string> key) =>
        rules.GroupBy(key).Select(group => (group.Key, group.Sum(rule => rule.Weight))).MaxBy(pair => pair.Item2);

    // 32-bit FNV-1a over the lower-case id: string.GetHashCode changes between runs, and the color must not.
    private static uint Fnv(string text)
    {
        uint hash = 2166136261;
        foreach (char c in text.ToLowerInvariant())
            hash = (hash ^ c) * 16777619;

        return hash;
    }

    private const double Logic = 0.25;

    private static readonly Dictionary<string, MacroAutoIconRule> KindRules = new(StringComparer.Ordinal)
    {
        [MacroActionKinds.ClearLayers] = new("broom", MacroActionCategory.Clear),
        [MacroActionKinds.ClearGroup] = new("broom", MacroActionCategory.Clear),
        [MacroActionKinds.ClearAll] = new("broom", MacroActionCategory.Clear),
        [MacroActionKinds.ReleaseClear] = new("broom", MacroActionCategory.Clear),
        [MacroActionKinds.SetLook] = new(Nucleo("monitor"), MacroActionCategory.Screens),
        [MacroActionKinds.SetStageLayout] = new(Nucleo("stage"), MacroActionCategory.Screens),
        [MacroActionKinds.StageMessage] = new(Nucleo("message"), MacroActionCategory.Screens),
        [MacroActionKinds.TakeSlide] = new(Nucleo("slideshow"), MacroActionCategory.Content),
        [MacroActionKinds.TakePlaylistItem] = new(Nucleo("playlist"), MacroActionCategory.Content),
        [MacroActionKinds.NextBuild] = new(Nucleo("slideshow"), MacroActionCategory.Content),
        [MacroActionKinds.SetSlideDestination] = new(Nucleo("presentation-screen"), MacroActionCategory.Content),
        [MacroActionKinds.MediaItem] = new(Nucleo("film-play"), MacroActionCategory.Media),
        [MacroActionKinds.AudioCue] = new(Nucleo("music-note"), MacroActionCategory.Media),
        [MacroActionKinds.VideoInput] = new(Nucleo("video-2"), MacroActionCategory.Media),
        [MacroActionKinds.Timer] = new(Nucleo("timer"), MacroActionCategory.Overlays),
        [MacroActionKinds.Message] = new(Nucleo("message"), MacroActionCategory.Overlays),
        [MacroActionKinds.Prop] = new(Nucleo("photo-frame"), MacroActionCategory.Overlays),
        [MacroActionKinds.Wait] = new(Nucleo("hourglass"), MacroActionCategory.Logic, Logic),
        [MacroActionKinds.WaitUntil] = new(Nucleo("hourglass"), MacroActionCategory.Logic, Logic),
        [MacroActionKinds.If] = new(Nucleo("branch-out"), MacroActionCategory.Logic, Logic),
        [MacroActionKinds.SetVariable] = new(Nucleo("brackets-curly"), MacroActionCategory.Logic, Logic),
        [MacroActionKinds.StopMacro] = new(Nucleo("media-stop"), MacroActionCategory.Logic, Logic),
        [MacroActionKinds.RunMacro] = new(Nucleo("bolt"), MacroActionCategory.Logic, 0.5),
        [MacroActionKinds.MidiOut] = new(Nucleo("music"), MacroActionCategory.Devices),
        [MacroActionKinds.Capture] = new(Nucleo("media-record"), MacroActionCategory.Devices),
    };

    private static readonly Dictionary<MacroActionCategory, string> CategoryIcons = new()
    {
        [MacroActionCategory.Clear] = "broom",
        [MacroActionCategory.Screens] = Nucleo("monitor"),
        [MacroActionCategory.Content] = Nucleo("slideshow"),
        [MacroActionCategory.Media] = Nucleo("film-play"),
        [MacroActionCategory.Overlays] = Nucleo("layers-stacked"),
        [MacroActionCategory.Logic] = Nucleo("brackets-curly"),
        [MacroActionCategory.Devices] = Nucleo("plug"),
    };

    private static string Nucleo(string stem) => MacroPanelChoices.NucleoIconPrefix + stem;

    /// <summary>Exposed for the tests: every icon key the generator can return.</summary>
    internal static IEnumerable<string> AllIcons =>
        KindRules.Values.Select(rule => rule.Icon).Concat(CategoryIcons.Values).Append(MixedIcon).Append(MacroPanelChoices.DefaultIcon).Distinct();

    /// <summary>Exposed for the tests: the action kinds the generator knows.</summary>
    internal static IEnumerable<string> KnownKinds => KindRules.Keys;

    private sealed record MacroAutoIconRule(string Icon, MacroActionCategory Category, double Weight = 1);
}
