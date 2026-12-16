using System.Text.Json.Serialization;

namespace ChurchPresenter.Models.Settings;

/// <summary>
/// Stored as <c>MachineState/ContentRootBinding.json</c> under local app data.
/// Holds the machine-specific content root. A stored path is the live root even when it equals
/// the first-install Documents starter. Null/missing means first-install discovery.
/// </summary>
[Portability(PortabilityClass.MachineBinding)]
public sealed class ContentRootBinding
{
    [JsonPropertyName("contentRootPath")]
    public string? ContentRootPath { get; set; }

    [JsonPropertyName("isDefault")]
    public bool IsDefault { get; set; } = true;

    [JsonPropertyName("lastValidatedAt")]
    public string? LastValidatedAt { get; set; }
}

/// <summary>
/// Stored as <c>MachineState/OutputBinding.json</c> under local app data.
/// Holds the machine-specific monitor selection which is meaningless on a different machine.
/// </summary>
[Portability(PortabilityClass.MachineBinding)]
public sealed class OutputBinding
{
    /// <summary>
    /// Legacy field preserved for migration. Promoted to <see cref="AudienceMonitorIds"/> by
    /// <c>MachineStateService.Normalize()</c> when <see cref="AudienceMonitorIds"/> is empty.
    /// </summary>
    [JsonPropertyName("monitorIds")]
    public List<string>? LegacyMonitorIds { get; set; }

    /// <summary>Monitor index strings assigned to audience (fullscreen) output on this machine.</summary>
    [JsonPropertyName("audienceMonitorIds")]
    public List<string> AudienceMonitorIds { get; set; } = new();

    /// <summary>Monitor index strings assigned to stage (operator) output on this machine.</summary>
    [JsonPropertyName("stageMonitorIds")]
    public List<string> StageMonitorIds { get; set; } = new();

    /// <summary>Which display fills which slot of which configured screen on this machine (I147).</summary>
    /// <remarks>
    /// Machine-local only: portable files carry screens and arrangements, never display keys (I144, I147).
    /// Ensures: a <see cref="ScreenDisplayBinding.DisplayKey"/> appears at most once in the list.
    /// Supersedes <see cref="AudienceMonitorIds"/> and <see cref="StageMonitorIds"/> once
    /// <c>IScreenConfigurationService.LoadAsync</c> has seeded the bindings (Gap: C151).
    /// </remarks>
    [JsonPropertyName("screenDisplays")]
    public List<ScreenDisplayBinding> ScreenDisplays { get; set; } = new();

    /// <summary>Identifier of the currently selected title-bar Look preset.</summary>
    [JsonPropertyName("activeLookId")]
    public string ActiveLookId { get; set; } = OutputLookIds.Default;

    /// <summary>
    /// Legacy field preserved for migration from earlier builds. Writable Looks now live in
    /// <c>Configurations/Output.json</c> so support files can travel between machines.
    /// </summary>
    [JsonPropertyName("looks")]
    public List<OutputLookDefinition> Looks { get; set; } = new();

    [JsonPropertyName("lastValidatedAt")]
    public string? LastValidatedAt { get; set; }
}

/// <summary>One display assigned to one slot of one configured screen, on this machine only.</summary>
/// <remarks>Ensures: the record is never written to a portable file (I147).</remarks>
public sealed class ScreenDisplayBinding
{
    /// <summary>Id of the configured screen (<c>LogicalScreenDefinition.Id</c>).</summary>
    [JsonPropertyName("screenId")]
    public string ScreenId { get; set; } = string.Empty;

    /// <summary>Zero-based slot inside the screen arrangement.</summary>
    [JsonPropertyName("slot")]
    public int Slot { get; set; }

    /// <summary>Stable per-monitor key (<c>MonitorInfoDto.DeviceKey</c>).</summary>
    [JsonPropertyName("displayKey")]
    public string DisplayKey { get; set; } = string.Empty;

    /// <summary>Display name when last seen, shown while the display is disconnected.</summary>
    [JsonPropertyName("lastKnownName")]
    public string? LastKnownName { get; set; }
}

/// <summary>
/// Stored as <c>MachineState/RecentFiles.json</c> under local app data.
/// Tracks recently opened presentation paths on this machine.
/// </summary>
[Portability(PortabilityClass.MachineBinding)]
public sealed class RecentFilesState
{
    [JsonPropertyName("maxRecentFiles")]
    public int MaxRecentFiles { get; set; } = 10;

    [JsonPropertyName("entries")]
    public List<PresentationRefDto> Entries { get; set; } = new();

    /// <summary>Recent choices of each picker on this machine, newest first, keyed by picker id such as <c>look-theme:audience</c>. See <c>RecentPicks</c>.</summary>
    [JsonPropertyName("pickers")]
    public Dictionary<string, List<string>> Pickers { get; set; } = new();
}

/// <summary>
/// Stored as <c>MachineState/Updates.json</c> under local app data.
/// Tracks update check state for this machine.
/// </summary>
[Portability(PortabilityClass.MachineBinding)]
public sealed class UpdatesState
{
    [JsonPropertyName("autoCheck")]
    public bool AutoCheck { get; set; } = true;

    [JsonPropertyName("lastCheckedAt")]
    public string? LastCheckedAt { get; set; }
}

/// <summary>
/// Stored as <c>MachineState/DeviceBindings.json</c>. Holds concrete device selections for this computer only.
/// </summary>
[Portability(PortabilityClass.MachineBinding)]
public sealed class DeviceBindingsState
{
    /// <summary>
    /// The removed Main device field, read only for the one-time move into <see cref="AudioOutputDevices"/>["main"] (I180).
    /// Never written: <c>AudioOutputSettingsService.LoadAsync</c> moves it and sets it to null.
    /// </summary>
    [JsonPropertyName("mainAudioOutputDeviceId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyMainAudioOutputDeviceId { get; set; }

    /// <summary>
    /// Windows audio render device id per audio output id (<c>main</c>, <c>output-…</c>). A missing key or a null value means
    /// the Windows default device. Machine-local: a device id means nothing on another computer (I144, I180).
    /// </summary>
    [JsonPropertyName("audioOutputDevices")]
    public Dictionary<string, string?> AudioOutputDevices { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Windows audio render device id for operator inspector and preview audio; null means the Windows default device.</summary>
    [JsonPropertyName("inspectorAudioOutputDeviceId")]
    public string? InspectorAudioOutputDeviceId { get; set; }

    /// <summary>Configured video inputs: logical id and name plus the capture device bound on this computer (I103, I104, I144).</summary>
    [JsonPropertyName("videoInputs")]
    public List<VideoInputBinding> VideoInputs { get; set; } = new();

    [JsonPropertyName("communicationDeviceBindings")]
    public Dictionary<string, string> CommunicationDeviceBindings { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// One configured video input. <see cref="InputId"/> is the logical id that portable documents carry;
/// <see cref="DeviceId"/> is the machine-local capture device and never leaves this computer (I103, I144).
/// </summary>
public sealed class VideoInputBinding
{
    /// <summary>Stable logical id: "input-" plus 32 hex digits. Never a device id.</summary>
    [JsonPropertyName("inputId")]
    public string InputId { get; set; } = string.Empty;

    /// <summary>Operator-facing name; also the portable display name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Windows capture device id on this computer; null means no device is chosen yet.</summary>
    [JsonPropertyName("deviceId")]
    public string? DeviceId { get; set; }
}

/// <summary>
/// Stored as <c>MachineState/Credentials.json</c>. Keeps integration credential presence local to this machine.
/// </summary>
[Portability(PortabilityClass.MachineBinding)]
public sealed class CredentialsState
{
    [JsonPropertyName("credentialRefsByIntegration")]
    public Dictionary<string, string> CredentialRefsByIntegration { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("lastValidatedAt")]
    public string? LastValidatedAt { get; set; }
}

/// <summary>
/// Stored as <c>MachineState/Caches.json</c>. Tracks machine-local caches and relink hints.
/// </summary>
[Portability(PortabilityClass.Cache)]
public sealed class CacheState
{
    [JsonPropertyName("mediaSearchRoots")]
    public List<string> MediaSearchRoots { get; set; } = new();

    [JsonPropertyName("folderRepositoryPath")]
    public string? FolderRepositoryPath { get; set; }

    /// <summary>When true, missing media is relinked from <see cref="MediaSearchRoots"/> at startup (REQ-ADM-017).</summary>
    [JsonPropertyName("autoRelinkMissingMedia")]
    public bool AutoRelinkMissingMedia { get; set; } = true;

    [JsonPropertyName("thumbnailCacheVersion")]
    public string? ThumbnailCacheVersion { get; set; }

    [JsonPropertyName("recentRelinkHints")]
    public List<string> RecentRelinkHints { get; set; } = new();
}

/// <summary>
/// Stored as <c>MachineState/Diagnostics.json</c>. Captures local hardware and host diagnostics.
/// </summary>
[Portability(PortabilityClass.MachineBinding)]
public sealed class DiagnosticsState
{
    [JsonPropertyName("lastSnapshotAt")]
    public string? LastSnapshotAt { get; set; }

    [JsonPropertyName("lastKnownMonitorIds")]
    public List<string> LastKnownMonitorIds { get; set; } = new();

    [JsonPropertyName("lastMessages")]
    public List<string> LastMessages { get; set; } = new();
}

/// <summary>
/// A snapshot of detected settings health issues, stored as <c>MachineState/SettingsHealth.json</c>.
/// Drives the warning badges on the settings hub and inline hints on individual pages.
/// </summary>
[Portability(PortabilityClass.Cache)]
public sealed class SettingsHealthSnapshot
{
    [JsonPropertyName("generatedAt")]
    public string GeneratedAt { get; set; } = "";

    [JsonPropertyName("issues")]
    public List<SettingsHealthIssue> Issues { get; set; } = new();
}

/// <summary>
/// One detected health issue for a settings area. Severity drives badge color.
/// </summary>
public sealed class SettingsHealthIssue
{
    /// <summary>Settings area tag: "output", "show", "editor", "reflow", "appearance", "libraryManagement".</summary>
    [JsonPropertyName("area")]
    public string Area { get; set; } = "";

    /// <summary>"error", "warning", or "info".</summary>
    [JsonPropertyName("severity")]
    public string Severity { get; set; } = "warning";

    [JsonPropertyName("code")]
    public string Code { get; set; } = "";

    [JsonPropertyName("message")]
    public string Message { get; set; } = "";

    /// <summary>Optional name of the specific setting that has the issue.</summary>
    [JsonPropertyName("setting")]
    public string? Setting { get; set; }

    /// <summary>Whether the app fell back to a safe neutral state.</summary>
    [JsonPropertyName("degradedGracefully")]
    public bool DegradedGracefully { get; set; }
}

/// <summary>
/// Written to <c>%LocalAppData%/ChurchPresenter/Migration/LastRun.json</c>
/// to make the migration engine idempotent and resumable.
/// </summary>
public sealed class MigrationLastRun
{
    [JsonPropertyName("runAt")]
    public string RunAt { get; set; } = "";

    [JsonPropertyName("succeeded")]
    public bool Succeeded { get; set; }

    [JsonPropertyName("fromSchemaVersion")]
    public int FromSchemaVersion { get; set; }

    [JsonPropertyName("toSchemaVersion")]
    public int ToSchemaVersion { get; set; } = 1;

    [JsonPropertyName("completedSteps")]
    public List<string> CompletedSteps { get; set; } = new();

    [JsonPropertyName("errorMessage")]
    public string? ErrorMessage { get; set; }
}