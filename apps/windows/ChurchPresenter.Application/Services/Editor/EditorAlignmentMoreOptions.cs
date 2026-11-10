using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Position inspector "more alignment" flyout. The trigger stays openable whenever Position
/// is visible; commands grey out by selection. List order is tidy-up (2+ alignable layers),
/// then distribute vertical and horizontal (3+).
/// </summary>
public static class EditorAlignmentMoreOptions
{
    public const int TidyUpMinimumSelection = 2;
    public const int DistributeMinimumSelection = 3;

    public const string TidyUpIconKind = "AlignTidyUp";
    public const string DistributeVerticalIconKind = "Align2DistributeVertical";
    public const string DistributeHorizontalIconKind = "Align2DistributeHorizontal";

    public const string TidyUpAutomationId = "InspectorTidyUp";
    public const string DistributeVerticalAutomationId = "InspectorDistributeVertical";
    public const string DistributeHorizontalAutomationId = "InspectorDistributeHorizontal";

    public const string TidyUpText = "Tidy up";
    public const string DistributeVerticalText = "Distribute vertical spacing";
    public const string DistributeHorizontalText = "Distribute horizontal spacing";

    public const string TidyUpAcceleratorText = "Ctrl+Alt+Shift+T";
    public const string DistributeVerticalAcceleratorText = "Alt+Shift+V";
    public const string DistributeHorizontalAcceleratorText = "Alt+Shift+H";

    public const string AlignLeftAcceleratorText = "Alt+Shift+Left";
    public const string AlignCenterAcceleratorText = "Alt+Shift+C";
    public const string AlignRightAcceleratorText = "Alt+Shift+Right";
    public const string AlignTopAcceleratorText = "Alt+Shift+Up";
    public const string AlignMiddleAcceleratorText = "Alt+Shift+M";
    public const string AlignBottomAcceleratorText = "Alt+Shift+Down";

    /// <summary>Align-direction accelerators keyed by direction name, for spec binding and collision checks.</summary>
    public static IReadOnlyDictionary<string, string> AlignAccelerators { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Left"] = AlignLeftAcceleratorText,
            ["Center"] = AlignCenterAcceleratorText,
            ["Right"] = AlignRightAcceleratorText,
            ["Top"] = AlignTopAcceleratorText,
            ["Middle"] = AlignMiddleAcceleratorText,
            ["Bottom"] = AlignBottomAcceleratorText,
        };

    /// <summary>Flyout rows in list order. Items stay in the menu when disabled; they are never hidden.</summary>
    public static IReadOnlyList<EditorAlignmentMoreMenuDefinition> Catalog { get; } =
    [
        new(
            TidyUpAutomationId,
            TidyUpText,
            TidyUpIconKind,
            TidyUpAcceleratorText,
            TidyUpMinimumSelection),
        new(
            DistributeVerticalAutomationId,
            DistributeVerticalText,
            DistributeVerticalIconKind,
            DistributeVerticalAcceleratorText,
            DistributeMinimumSelection),
        new(
            DistributeHorizontalAutomationId,
            DistributeHorizontalText,
            DistributeHorizontalIconKind,
            DistributeHorizontalAcceleratorText,
            DistributeMinimumSelection),
    ];

    public static bool CanTidyUp(int selectedLayerCount) =>
        selectedLayerCount >= TidyUpMinimumSelection;

    public static bool CanDistribute(int selectedLayerCount) =>
        selectedLayerCount >= DistributeMinimumSelection;

    /// <summary>
    /// Icon kind for the flyout trigger: first catalog option the current selection can run.
    /// Falls back to tidy-up when none are enabled so a single-layer selection still shows
    /// the menu's first command.
    /// </summary>
    public static string FirstAvailableIconKind(int selectedLayerCount) =>
        Resolve(selectedLayerCount).TriggerIconKind;

    /// <summary>
    /// Resolves trigger icon, always-present menu rows, and enabled flags.
    /// Negative counts are treated as empty. Without a slide, every command is disabled.
    /// The trigger itself stays enabled so the operator can still open the menu.
    /// </summary>
    public static EditorAlignmentMoreState Resolve(int alignableLayerCount, bool hasSlide = true)
    {
        int count = hasSlide ? Math.Max(0, alignableLayerCount) : 0;
        var items = new EditorAlignmentMoreMenuItem[Catalog.Count];
        string triggerIconKind = Catalog[0].IconKind;
        bool choseTriggerIcon = false;

        for (int i = 0; i < Catalog.Count; i++)
        {
            EditorAlignmentMoreMenuDefinition definition = Catalog[i];
            bool enabled = count >= definition.MinimumSelection;
            items[i] = new EditorAlignmentMoreMenuItem(
                definition.AutomationId,
                definition.Text,
                definition.IconKind,
                definition.KeyboardAcceleratorText,
                enabled);

            if (enabled && !choseTriggerIcon)
            {
                triggerIconKind = definition.IconKind;
                choseTriggerIcon = true;
            }
        }

        return new EditorAlignmentMoreState(triggerIconKind, items, count);
    }

    /// <summary>
    /// Layers the more-menu and alignment commands actually operate on: selected ids that
    /// exist on the slide, unique and in selection order. Missing, blank, and duplicate ids
    /// are skipped. Hidden and locked layers still count when they are selected.
    /// </summary>
    public static IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> CollectAlignableGeometry(
        IReadOnlyList<string>? selectedLayerIds,
        IEnumerable<SlideLayer>? layers)
    {
        if (selectedLayerIds is null || selectedLayerIds.Count == 0 || layers is null)
            return Array.Empty<(string, double, double, double, double)>();

        var byId = new Dictionary<string, SlideLayer>(StringComparer.OrdinalIgnoreCase);
        foreach (SlideLayer layer in layers)
        {
            if (string.IsNullOrWhiteSpace(layer.Id))
                continue;

            byId.TryAdd(layer.Id, layer);
        }

        var results = new List<(string, double, double, double, double)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in selectedLayerIds)
        {
            if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
                continue;

            if (!byId.TryGetValue(id, out SlideLayer? layer))
                continue;

            LayerTransformModel transform = layer.Transform;
            results.Add((layer.Id, transform.X, transform.Y, transform.Width, transform.Height));
        }

        return results;
    }
}

/// <summary>Static definition of one more-alignment flyout row.</summary>
public sealed record EditorAlignmentMoreMenuDefinition(
    string AutomationId,
    string Text,
    string IconKind,
    string KeyboardAcceleratorText,
    int MinimumSelection);

/// <summary>Resolved flyout row for the current selection.</summary>
public sealed record EditorAlignmentMoreMenuItem(
    string AutomationId,
    string Text,
    string IconKind,
    string KeyboardAcceleratorText,
    bool IsEnabled);

/// <summary>Trigger icon plus the always-present more-alignment menu.</summary>
public sealed record EditorAlignmentMoreState(
    string TriggerIconKind,
    IReadOnlyList<EditorAlignmentMoreMenuItem> Items,
    int AlignableLayerCount)
{
    /// <summary>The more-alignment button stays clickable so the operator can inspect disabled commands.</summary>
    public bool TriggerIsEnabled => true;

    public bool CanTidyUp =>
        Items.Any(item =>
            string.Equals(item.AutomationId, EditorAlignmentMoreOptions.TidyUpAutomationId, StringComparison.Ordinal)
            && item.IsEnabled);

    public bool CanDistribute =>
        Items.Where(item =>
                string.Equals(item.AutomationId, EditorAlignmentMoreOptions.DistributeVerticalAutomationId, StringComparison.Ordinal)
                || string.Equals(item.AutomationId, EditorAlignmentMoreOptions.DistributeHorizontalAutomationId, StringComparison.Ordinal))
            .All(item => item.IsEnabled)
        && Items.Any(item =>
            string.Equals(item.AutomationId, EditorAlignmentMoreOptions.DistributeVerticalAutomationId, StringComparison.Ordinal));
}
