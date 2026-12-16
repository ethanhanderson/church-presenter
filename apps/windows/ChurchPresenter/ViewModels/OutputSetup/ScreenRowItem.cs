#nullable enable

using System.Collections.ObjectModel;

using ChurchPresenter.Backend.Output;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Output.Screens;

using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.ViewModels;

/// <summary>One choice of a monitor ComboBox.</summary>
/// <remarks>Ensures: value equality over every field, so a rebuilt list that did not change compares equal and an open list stays open.</remarks>
/// <param name="Key">Monitor <c>StableKey</c>, or null for "None".</param>
/// <param name="Label">Whole text of the choice; the UI Automation name.</param>
/// <param name="Title">Monitor name, or "None".</param>
/// <param name="Note">Status such as "Used by Main" or "Disconnected"; empty for none.</param>
/// <param name="Number">Display number drawn inside the monitor picture, such as "2"; empty for None and for a disconnected monitor.</param>
public sealed record SlotOption(string? Key, string Label, string Title, string Note = "", string Number = "")
{
    /// <summary>True when <see cref="Note"/> shows.</summary>
    public bool HasNote => Note.Length > 0;

    /// <summary>True for the "None" choice, which draws an empty outline.</summary>
    public bool IsNone => Key is null;

    /// <summary>True for a monitor choice, which draws a monitor outline.</summary>
    public bool IsMonitor => Key is not null;

    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>One monitor row of a screen editor (one slot of the arrangement).</summary>
public sealed partial class ScreenSlotRow : ObservableObject
{
    /// <summary>Creates a row.</summary>
    public ScreenSlotRow(string screenId, int slot)
    {
        ScreenId = screenId;
        Slot = slot;
        AutomationId = $"ScreenSlot_{screenId}_{slot}";
    }

    /// <summary>Owning screen id.</summary>
    public string ScreenId { get; }

    /// <summary>Zero-based slot.</summary>
    public int Slot { get; }

    /// <summary>UI Automation id of the monitor list.</summary>
    public string AutomationId { get; }

    /// <summary>The key of the monitor that fills the slot now; null when free.</summary>
    public string? CurrentKey { get; private set; }

    [ObservableProperty]
    public partial string Label { get; set; } = "Monitor";

    [ObservableProperty]
    public partial IReadOnlyList<SlotOption> Options { get; set; } = Array.Empty<SlotOption>();

    [ObservableProperty]
    public partial SlotOption? Selected { get; set; }

    /// <summary>Updates the row in place. A list that did not change keeps its instance, so an open list stays open.</summary>
    public void Update(string label, IReadOnlyList<SlotOption> options, string? currentKey)
    {
        Label = label;
        CurrentKey = currentKey;
        if (!Options.SequenceEqual(options))
            Options = options;

        Selected = Options.FirstOrDefault(option => option.Key == currentKey) ?? Options.FirstOrDefault();

        // Records compare by value, so a rebuilt list can keep an equal Selected. The ComboBox clears its choice when the list changes, so notify again.
        OnPropertyChanged(nameof(Selected));
    }
}

/// <summary>
/// One screen of the Screens page: its summary row, and the state of its editor.
/// Ensures: instances are reused across reloads (matched by <see cref="Id"/>), so expansion and focus survive a monitor change.
/// </summary>
public sealed partial class ScreenRowItem : ObservableObject
{
    private static readonly ArrangementChoice[] AudienceChoices =
        [ArrangementChoice.Single, ArrangementChoice.Mirror, ArrangementChoice.Grouped, ArrangementChoice.EdgeBlend];

    private static readonly ArrangementChoice[] StageChoices = [ArrangementChoice.Single, ArrangementChoice.Mirror];

    private readonly Action<ScreenRowItem> _onExpanded;

    /// <summary>Creates a row for a screen id.</summary>
    public ScreenRowItem(string id, OutputScreenKind kind, Action<ScreenRowItem> onExpanded)
    {
        Id = id;
        Kind = kind;
        _onExpanded = onExpanded;
        Glyph = kind == OutputScreenKind.Stage ? "" : "";
        ArrangementChoices = kind == OutputScreenKind.Stage ? StageChoices : AudienceChoices;
        ArrangementTypes = ArrangementChoices.Select(choice => choice.Type).ToList();
    }

    /// <summary>Stable screen id (I20).</summary>
    public string Id { get; }

    /// <summary>Audience or Stage.</summary>
    public OutputScreenKind Kind { get; }

    /// <summary>Header icon glyph.</summary>
    public string Glyph { get; }

    /// <summary>Arrangement types this kind of screen allows, in list order.</summary>
    public IReadOnlyList<ScreenArrangementType> ArrangementTypes { get; }

    /// <summary>Choices of <see cref="ArrangementTypes"/>, each with a picture and a description.</summary>
    public IReadOnlyList<ArrangementChoice> ArrangementChoices { get; }

    /// <summary>Output cell width in pixels.</summary>
    public int CellWidth { get; private set; } = 1920;

    /// <summary>Slot rows of the editor.</summary>
    public ObservableCollection<ScreenSlotRow> Slots { get; } = new();

    /// <summary>UI Automation id of the expander.</summary>
    public string ExpanderAutomationId => $"ScreenExpander_{Id}";

    /// <summary>UI Automation id of the name box.</summary>
    public string NameAutomationId => $"ScreenName_{Id}";

    /// <summary>UI Automation id of the arrangement choice.</summary>
    public string ArrangementAutomationId => $"ScreenArrangement_{Id}";

    /// <summary>UI Automation id of the rows box.</summary>
    public string RowsAutomationId => $"ScreenRows_{Id}";

    /// <summary>UI Automation id of the columns box.</summary>
    public string ColumnsAutomationId => $"ScreenColumns_{Id}";

    /// <summary>UI Automation id of the overlap box.</summary>
    public string OverlapAutomationId => $"ScreenOverlap_{Id}";

    /// <summary>UI Automation id of the Edge blend projector count box (the Grouped columns box keeps <see cref="ColumnsAutomationId"/>).</summary>
    public string ProjectorsAutomationId => $"ScreenProjectors_{Id}";

    /// <summary>UI Automation id of the header's More options button.</summary>
    public string MoreAutomationId => $"ScreenMore_{Id}";

    /// <summary>UI Automation id of the Rename menu item.</summary>
    public string RenameAutomationId => $"RenameScreen_{Id}";

    /// <summary>UI Automation id of the Delete menu item.</summary>
    public string DeleteAutomationId => $"DeleteScreen_{Id}";

    /// <summary>UI Automation name of the More options button.</summary>
    public string MoreAutomationName => $"More options for {Name}";

    /// <summary>True when the screen cannot be deleted, so the menu shows the reason instead of Delete.</summary>
    public bool CannotDelete => !CanDelete;

    /// <summary>Text of the Grouped layout row, such as "4 monitors in 2 rows".</summary>
    [ObservableProperty]
    public partial string LayoutDescription { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MoreAutomationName))]
    public partial string Name { get; set; } = "Screen";

    [ObservableProperty]
    public partial ScreenArrangement Arrangement { get; set; } = ScreenArrangement.Single;

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int ArrangementIndex { get; set; }

    [ObservableProperty]
    public partial bool ShowGrid { get; set; }

    [ObservableProperty]
    public partial bool ShowEdgeBlend { get; set; }

    [ObservableProperty]
    public partial double Rows { get; set; } = 1;

    [ObservableProperty]
    public partial double Columns { get; set; } = 1;

    [ObservableProperty]
    public partial double OverlapPx { get; set; }

    [ObservableProperty]
    public partial double MaxOverlapPx { get; set; } = 960;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CannotDelete))]
    public partial bool CanDelete { get; set; } = true;

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value)
            _onExpanded(this);
    }

    /// <summary>Makes the editor re-read every property, so a control that the user changed shows the stored value again.</summary>
    public void ResetControls() => OnPropertyChanged(string.Empty);

    /// <summary>Updates the row from the service state.</summary>
    /// <remarks>Requires: <paramref name="screen"/> has this row's id. Ensures: nothing is written to the service.</remarks>
    public void Update(ConfiguredScreen screen, ScreenListContext context, bool canDelete)
    {
        Name = screen.Name;
        Arrangement = screen.Arrangement;
        CellWidth = Math.Max(1, screen.CellWidth);
        ArrangementIndex = Math.Max(0, ArrangementTypes.ToList().IndexOf(screen.Arrangement.Type));
        ShowGrid = screen.Arrangement.Type == ScreenArrangementType.Grouped;
        ShowEdgeBlend = screen.Arrangement.Type == ScreenArrangementType.EdgeBlend;
        Rows = screen.Arrangement.Rows;
        Columns = screen.Arrangement.Columns;
        OverlapPx = screen.Arrangement.OverlapPx;
        MaxOverlapPx = Math.Max(0, CellWidth / 2);
        CanDelete = canDelete;
        Summary = ScreenSummary.Describe(screen, context.Monitors);
        LayoutDescription = ScreenSummary.LayoutText(screen.Arrangement);
        UpdateSlots(screen, context);
    }

    private void UpdateSlots(ConfiguredScreen screen, ScreenListContext context)
    {
        while (Slots.Count > screen.Slots.Count)
            Slots.RemoveAt(Slots.Count - 1);

        for (int i = 0; i < screen.Slots.Count; i++)
        {
            if (i >= Slots.Count)
                Slots.Add(new ScreenSlotRow(Id, screen.Slots[i].Slot));

            ScreenSlotAssignment slot = screen.Slots[i];
            Slots[i].Update(
                ScreenSummary.SlotLabel(screen.Arrangement, slot.Slot),
                context.OptionsFor(screen, slot),
                slot.DisplayKey);
        }
    }
}

/// <summary>Where one monitor is used now.</summary>
/// <param name="ScreenId">Screen id.</param>
/// <param name="ScreenName">Screen name.</param>
/// <param name="Slot">Zero-based slot.</param>
public sealed record SlotUsage(string ScreenId, string ScreenName, int Slot);

/// <summary>Connected monitors and monitor usage at one reload; builds the monitor list of each slot.</summary>
public sealed class ScreenListContext
{
    private readonly Dictionary<string, SlotUsage> _usage = new(StringComparer.Ordinal);

    /// <summary>Creates the context.</summary>
    public ScreenListContext(IReadOnlyList<MonitorInfoDto> monitors, IReadOnlyList<ConfiguredScreen> screens)
    {
        Monitors = monitors;
        foreach (ConfiguredScreen screen in screens)
        {
            foreach (ScreenSlotAssignment slot in screen.Slots.Where(slot => slot.DisplayKey is not null))
                _usage[slot.DisplayKey!] = new SlotUsage(screen.Id, screen.Name, slot.Slot);
        }
    }

    /// <summary>Connected monitors in stable order.</summary>
    public IReadOnlyList<MonitorInfoDto> Monitors { get; }

    /// <summary>Builds the choices of one slot: None, each connected monitor, and the assigned monitor when it is disconnected.</summary>
    public IReadOnlyList<SlotOption> OptionsFor(ConfiguredScreen screen, ScreenSlotAssignment slot)
    {
        var options = new List<SlotOption> { new(null, "None", "None") };
        foreach (MonitorInfoDto monitor in Monitors)
            options.Add(MonitorOption(monitor, screen, slot));

        if (slot.DisplayKey is not null && !slot.IsConnected)
        {
            string name = string.IsNullOrWhiteSpace(slot.DisplayName) ? "Display" : slot.DisplayName;
            options.Add(new SlotOption(slot.DisplayKey, $"{name}, disconnected", name, "Disconnected"));
        }

        return options;
    }

    private SlotOption MonitorOption(MonitorInfoDto monitor, ConfiguredScreen screen, ScreenSlotAssignment slot)
    {
        string detail = $"Display {monitor.Index + 1} · {monitor.Width}×{monitor.Height}";
        string note = UsageNote(monitor, screen, slot);
        string label = note.Length == 0 ? $"{monitor.Name}, {detail}" : $"{monitor.Name}, {detail}, {note}";
        return new SlotOption(monitor.StableKey, label, monitor.Name, note, (monitor.Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private string UsageNote(MonitorInfoDto monitor, ConfiguredScreen screen, ScreenSlotAssignment slot)
    {
        if (!_usage.TryGetValue(monitor.StableKey, out SlotUsage? usage) || (usage.ScreenId == screen.Id && usage.Slot == slot.Slot))
            return string.Empty;

        return usage.ScreenId == screen.Id ? $"At position {usage.Slot + 1}" : $"Used by {usage.ScreenName}";
    }
}

/// <summary>One choice of the arrangement picker: a type, its name, a one-line description, and which picture to draw.</summary>
/// <param name="Type">Arrangement type.</param>
/// <param name="Label">Name, such as "Edge blend".</param>
/// <param name="Description">What the arrangement does, in one short line.</param>
public sealed record ArrangementChoice(ScreenArrangementType Type, string Label, string Description)
{
    /// <summary>Single: one monitor.</summary>
    public static ArrangementChoice Single { get; } = new(ScreenArrangementType.Single, "Single", "One monitor");

    /// <summary>Mirrored: the same picture on each monitor.</summary>
    public static ArrangementChoice Mirror { get; } = new(ScreenArrangementType.Mirror, "Mirrored", "Same picture on each monitor");

    /// <summary>Grouped: a grid of monitors that shows one picture.</summary>
    public static ArrangementChoice Grouped { get; } = new(ScreenArrangementType.Grouped, "Grouped", "A grid that shows one picture");

    /// <summary>Edge blend: projectors that overlap and fade into one picture.</summary>
    public static ArrangementChoice EdgeBlend { get; } = new(ScreenArrangementType.EdgeBlend, "Edge blend", "Projectors that overlap and fade");

    /// <summary>True for the Single picture.</summary>
    public bool IsSingle => Type == ScreenArrangementType.Single;

    /// <summary>True for the Mirrored picture.</summary>
    public bool IsMirror => Type == ScreenArrangementType.Mirror;

    /// <summary>True for the Grouped picture.</summary>
    public bool IsGrouped => Type == ScreenArrangementType.Grouped;

    /// <summary>True for the Edge blend picture.</summary>
    public bool IsEdgeBlend => Type == ScreenArrangementType.EdgeBlend;

    /// <summary>UI Automation name, such as "Edge blend: Projectors that overlap and fade".</summary>
    public string AutomationName => $"{Label}: {Description}";

    /// <inheritdoc />
    public override string ToString() => AutomationName;
}

/// <summary>Operator-facing text of a screen.</summary>
public static class ScreenSummary
{
    /// <summary>Label of an arrangement type.</summary>
    public static string ArrangementLabel(ScreenArrangementType type) => type switch
    {
        ScreenArrangementType.Mirror => "Mirrored",
        ScreenArrangementType.Grouped => "Grouped",
        ScreenArrangementType.EdgeBlend => "Edge blend",
        _ => "Single",
    };

    /// <summary>Label of a slot row. Ensures: the number matches the preview tile number.</summary>
    public static string SlotLabel(ScreenArrangement arrangement, int slot) => arrangement.Type switch
    {
        ScreenArrangementType.Single => "Monitor",
        ScreenArrangementType.EdgeBlend => $"Projector {slot + 1}",
        _ => $"Monitor {slot + 1}",
    };

    /// <summary>Text of the Grouped layout row, such as "4 monitors in 2 rows".</summary>
    public static string LayoutText(ScreenArrangement arrangement)
    {
        int count = Math.Max(1, arrangement.Rows) * Math.Max(1, arrangement.Columns);
        string rows = arrangement.Rows == 1 ? "1 row" : $"{arrangement.Rows} rows";
        return $"{count} {(count == 1 ? "monitor" : "monitors")} in {rows}";
    }

    /// <summary>One line, such as "Edge blend · 2 monitors" or "Single · not assigned".</summary>
    public static string Describe(ConfiguredScreen screen, IReadOnlyList<MonitorInfoDto> monitors)
    {
        string label = ArrangementLabel(screen.Arrangement.Type);
        List<ScreenSlotAssignment> assigned = screen.Slots.Where(slot => slot.DisplayKey is not null).ToList();
        if (assigned.Count == 0)
            return $"{label} · not assigned";

        string detail = assigned.Count == 1 && assigned[0].IsConnected
            ? SingleMonitorText(assigned[0], monitors)
            : $"{assigned.Count} monitors";
        return $"{label} · {detail}";
    }

    private static string SingleMonitorText(ScreenSlotAssignment slot, IReadOnlyList<MonitorInfoDto> monitors)
    {
        MonitorInfoDto? monitor = monitors.FirstOrDefault(m => m.StableKey == slot.DisplayKey);
        return monitor is null ? "1 monitor" : $"Display {monitor.Index + 1}";
    }
}
