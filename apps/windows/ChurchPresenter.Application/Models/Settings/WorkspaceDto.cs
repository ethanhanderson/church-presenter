using System.Text.Json.Serialization;

namespace ChurchPresenter.Models.Settings;

/// <summary>
/// Persisted shell and content selection for the Windows desktop app.
/// </summary>
[Portability(PortabilityClass.UserUi)]
public sealed class WorkspaceDto
{
    /// <summary>Historical default width; reused as minimum resizable output preview width.</summary>
    public const double ShowOutputPanelMinWidthDpi = 360;

    public const double ShowOutputPanelMaxWidthDpi = 560;

    /// <summary>Default output preview column width stored in <see cref="ShowOutputPanelWidth"/> until the operator resizes.</summary>
    public const double ShowOutputPanelDefaultWidthDpi = 460;

    /// <summary>
    /// Clamps persisted output preview width into the operator range or falls back when unset/out of range legacy values.
    /// </summary>
    public static double NormalizeStoredShowOutputPanelWidth(double stored)
    {
        if (double.IsNaN(stored) || double.IsInfinity(stored) || stored <= 0)
            return ShowOutputPanelDefaultWidthDpi;

        return Math.Clamp(stored, ShowOutputPanelMinWidthDpi, ShowOutputPanelMaxWidthDpi);
    }

    [JsonPropertyName("activePage")]
    public string ActivePage { get; set; } = "show";

    [JsonPropertyName("selectedLibraryId")]
    public string? SelectedLibraryId { get; set; }

    [JsonPropertyName("selectedPlaylistId")]
    public string? SelectedPlaylistId { get; set; }

    [JsonPropertyName("selectedPresentationPath")]
    public string? SelectedPresentationPath { get; set; }

    /// <summary>Show page output preview column width in DIP (persisted workspace state).</summary>
    [JsonPropertyName("showOutputPanelWidth")]
    public double ShowOutputPanelWidth { get; set; }

    /// <summary>WinUI NavigationView default open pane length is 320 DIP. The operator can resize it between these limits (LIB-057).</summary>
    public const double ShowSidebarPaneMinLengthDpi = 240;

    public const double ShowSidebarPaneMaxLengthDpi = 480;

    public const double ShowSidebarPaneDefaultLengthDpi = 320;

    public const double ShowSidebarItemsMinHeightDpi = 160;

    public const double ShowSidebarItemsDefaultHeightDpi = 360;

    /// <summary>Clamps a stored pane length, or returns the default for an unset or bad value (LIB-057).</summary>
    public static double NormalizeStoredShowSidebarPaneLength(double stored) =>
        double.IsNaN(stored) || double.IsInfinity(stored) || stored <= 0
            ? ShowSidebarPaneDefaultLengthDpi
            : Math.Clamp(stored, ShowSidebarPaneMinLengthDpi, ShowSidebarPaneMaxLengthDpi);

    /// <summary>Clamps a stored items pane height so the pane cannot vanish (LIB-057).</summary>
    public static double NormalizeStoredShowSidebarItemsHeight(double stored) =>
        double.IsNaN(stored) || double.IsInfinity(stored) || stored <= 0
            ? ShowSidebarItemsDefaultHeightDpi
            : Math.Max(stored, ShowSidebarItemsMinHeightDpi);

    /// <summary>
    /// Open flag of the Show navigation pane. Null (an older workspace file) reads as open. Machine-local UI preference (LIB-057).
    /// Older files may still carry <c>showSidebarWidth</c>, <c>showSidebarOutlineHeight</c>, and <c>showSidebarOutlineCollapsed</c>; they are ignored on load.
    /// </summary>
    [JsonPropertyName("showSidebarPaneOpen")]
    public bool? ShowSidebarPaneOpen { get; set; }

    /// <summary>Open pane length in DIP. 0 means the WinUI default. Machine-local UI preference (LIB-057).</summary>
    [JsonPropertyName("showSidebarPaneLength")]
    public double ShowSidebarPaneLength { get; set; }

    /// <summary>Height of the items pane in the navigation pane footer in DIP. 0 means the default (LIB-057).</summary>
    [JsonPropertyName("showSidebarItemsHeight")]
    public double ShowSidebarItemsHeight { get; set; }

    /// <summary>Ids of expanded playlist folders. Machine-local UI preference (LIB-055).</summary>
    [JsonPropertyName("showSidebarExpandedFolderIds")]
    public List<string> ShowSidebarExpandedFolderIds { get; set; } = new();

    /// <summary>Last active sidebar source kind: <c>library</c>, <c>playlist</c>, or <c>folder</c>.</summary>
    [JsonPropertyName("showSidebarSourceKind")]
    public string? ShowSidebarSourceKind { get; set; }

    /// <summary>Last active sidebar source id.</summary>
    [JsonPropertyName("showSidebarSourceId")]
    public string? ShowSidebarSourceId { get; set; }

    /// <summary>Last selected items-pane row id in the active source.</summary>
    [JsonPropertyName("showSidebarRowId")]
    public string? ShowSidebarRowId { get; set; }
}