using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.Services.Automation;

// The Macros panel view state (C825): which collection shows, the filter text, and list or grid. Machine-local, as ProPresenter keeps it per computer.
// It is NOT in ISettingsService or SharedConfig: a settings save rewrites all of Configurations/Show.json, which the macro library also writes.

/// <summary>
/// The Macros panel view state, stored as <c>MachineState/MacroPanel.json</c> (schema <c>schemas/machinestate.macropanel.schema.json</c>).
/// </summary>
/// <param name="CollectionId">The shown collection id; <see cref="MacroPanelLayout.AllMacrosId"/> (empty) for All Macros. The panel resolves it with <see cref="MacroPanelLayout.ResolveCollectionId"/>.</param>
/// <param name="Filter">The filter text.</param>
/// <param name="ViewMode"><see cref="ListMode"/> or <see cref="GridMode"/>.</param>
public sealed record MacroPanelViewState(string CollectionId, string Filter, string ViewMode)
{
    /// <summary>The stored shape version.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>The list view mode.</summary>
    public const string ListMode = "list";

    /// <summary>The grid view mode.</summary>
    public const string GridMode = "grid";

    /// <summary>The defaults: All Macros, no filter, list.</summary>
    public static MacroPanelViewState Default { get; } = new(MacroPanelLayout.AllMacrosId, string.Empty, ListMode);

    /// <summary>True for the grid view mode.</summary>
    public bool IsGrid => string.Equals(ViewMode, GridMode, StringComparison.Ordinal);

    /// <summary>The state of the panel's current values. Ensures: null text becomes empty; the view mode is one of the two names.</summary>
    public static MacroPanelViewState From(string? collectionId, string? filter, bool isGrid) =>
        new(collectionId ?? MacroPanelLayout.AllMacrosId, filter ?? string.Empty, isGrid ? GridMode : ListMode);

    /// <summary>
    /// The state to show when the saved state finishes loading after the panel opened.
    /// Ensures: each value in <paramref name="changed"/> keeps the operator's <paramref name="current"/> value; every other value comes from
    /// <paramref name="saved"/>. So a late load never undoes a click on the view toggle or a filter typed during startup.
    /// </summary>
    public static MacroPanelViewState Restore(MacroPanelViewState saved, MacroPanelViewState current, MacroPanelViewFields changed)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(current);
        return new MacroPanelViewState(
            changed.HasFlag(MacroPanelViewFields.Collection) ? current.CollectionId : saved.CollectionId,
            changed.HasFlag(MacroPanelViewFields.Filter) ? current.Filter : saved.Filter,
            changed.HasFlag(MacroPanelViewFields.ViewMode) ? current.ViewMode : saved.ViewMode);
    }
}

/// <summary>The values of <see cref="MacroPanelViewState"/> that the operator can change.</summary>
[Flags]
public enum MacroPanelViewFields
{
    /// <summary>No value.</summary>
    None = 0,

    /// <summary>The shown collection.</summary>
    Collection = 1,

    /// <summary>The filter text.</summary>
    Filter = 2,

    /// <summary>List or grid.</summary>
    ViewMode = 4,
}

/// <summary>Reads and writes <see cref="MacroPanelViewState"/>. Only the Macros panel writes it.</summary>
public interface IMacroPanelStateStore
{
    /// <summary>The state now. <see cref="MacroPanelViewState.Default"/> before the first load.</summary>
    MacroPanelViewState Current { get; }

    /// <summary>
    /// Loads <c>MachineState/MacroPanel.json</c>. Ensures: a missing file, or a file that does not read (malformed, a <c>schemaVersion</c> that is
    /// missing or above <see cref="MacroPanelViewState.CurrentSchemaVersion"/>, locked), gives <see cref="MacroPanelViewState.Default"/> and a log
    /// line; an unknown view mode reads as list; null text reads as empty. Never throws for file content or I/O. This is view state, so unlike
    /// <c>ControlSettingsStore</c> there is no read-failed lock: the next save replaces a bad file.
    /// </summary>
    Task<MacroPanelViewState> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves atomically (a temporary file, then a move) under <c>IContentDirectoryService.GetMachineStateDirectory</c>, never under the content root.
    /// Ensures: <see cref="Current"/> is the state; the next <see cref="LoadAsync"/> by a fresh instance returns an equal value; an I/O failure is
    /// logged and never thrown (the panel works on with the state in memory).
    /// </summary>
    Task SaveAsync(MacroPanelViewState state, CancellationToken cancellationToken = default);
}

/// <summary>The file-backed <see cref="IMacroPanelStateStore"/>. In DI (host <c>MacroServiceRegistration</c>).</summary>
/// <param name="directories">Gives the machine-state directory.</param>
/// <param name="logger">Diagnostics for a file that does not read or write; null means no log.</param>
public sealed class MacroPanelStateStore(
    ChurchPresenter.Services.Content.IContentDirectoryService directories,
    ILogger<MacroPanelStateStore>? logger = null) : IMacroPanelStateStore
{
    /// <summary>The file name under the machine-state directory.</summary>
    public const string FileName = "MacroPanel.json";

    private readonly ChurchPresenter.Services.Content.IContentDirectoryService _directories = directories ?? throw new ArgumentNullException(nameof(directories));
    private readonly ILogger _logger = logger ?? (ILogger)NullLogger.Instance;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile MacroPanelViewState _current = MacroPanelViewState.Default;

    /// <inheritdoc />
    public MacroPanelViewState Current => _current;

    private string FilePath => Path.Combine(_directories.GetMachineStateDirectory(), FileName);

    /// <inheritdoc />
    public async Task<MacroPanelViewState> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _current = await ReadAsync(cancellationToken).ConfigureAwait(false);
            return _current;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task SaveAsync(MacroPanelViewState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        MacroPanelViewState normal = MacroPanelStateJson.Normalize(state.CollectionId, state.Filter, state.ViewMode);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _current = normal;
            await WriteAsync(normal, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<MacroPanelViewState> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            string path = FilePath;
            if (!File.Exists(path))
                return MacroPanelViewState.Default;

            return MacroPanelStateJson.Read(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            _logger.LogWarning("MachineState/MacroPanel.json did not read ({ErrorType}); the Macros panel starts with All Macros, no filter, and the list.", ex.GetType().Name);
            return MacroPanelViewState.Default;
        }
    }

    private async Task WriteAsync(MacroPanelViewState state, CancellationToken cancellationToken)
    {
        try
        {
            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + ".tmp";
            await File.WriteAllTextAsync(temporary, MacroPanelStateJson.Write(state), cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _logger.LogWarning("MachineState/MacroPanel.json did not save ({ErrorType}); the Macros panel keeps its state for this session only.", ex.GetType().Name);
        }
    }
}

/// <summary>The stored shape of <c>MachineState/MacroPanel.json</c>: the view state plus <c>schemaVersion</c>.</summary>
internal static class MacroPanelStateJson
{
    // Source-generated metadata: no reflection, so a trimmed Release build reads and writes the file.
    private static readonly JsonSerializerOptions Options = new()
    {
        TypeInfoResolver = MacroPanelStateJsonContext.Default,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private static JsonTypeInfo<Stored> StoredInfo => (JsonTypeInfo<Stored>)Options.GetTypeInfo(typeof(Stored));

    /// <summary>The stored shape. Internal for the source generator.</summary>
    internal sealed record Stored(int SchemaVersion, string? CollectionId, string? Filter, string? ViewMode);

    /// <summary>Ensures: throws <see cref="JsonException"/> for an empty file or a missing or newer schema version; else the normalized state.</summary>
    public static MacroPanelViewState Read(string json)
    {
        Stored stored = JsonSerializer.Deserialize(json, StoredInfo) ?? throw new JsonException("The file is empty.");
        if (stored.SchemaVersion is < 1 or > MacroPanelViewState.CurrentSchemaVersion)
            throw new JsonException("The schema version is missing or newer than this app.");

        return Normalize(stored.CollectionId, stored.Filter, stored.ViewMode);
    }

    /// <summary>The file text, with <c>schemaVersion</c> first.</summary>
    public static string Write(MacroPanelViewState state) =>
        JsonSerializer.Serialize(new Stored(MacroPanelViewState.CurrentSchemaVersion, state.CollectionId, state.Filter, state.ViewMode), StoredInfo);

    /// <summary>Ensures: null text becomes empty; any view mode other than grid becomes list.</summary>
    public static MacroPanelViewState Normalize(string? collectionId, string? filter, string? viewMode) =>
        MacroPanelViewState.From(collectionId, filter, string.Equals(viewMode, MacroPanelViewState.GridMode, StringComparison.Ordinal));
}

/// <summary>Source-generated JSON metadata for <c>MachineState/MacroPanel.json</c>. The naming rule comes from <c>MacroPanelStateJson.Options</c>.</summary>
[JsonSerializable(typeof(MacroPanelStateJson.Stored))]
internal sealed partial class MacroPanelStateJsonContext : JsonSerializerContext;
