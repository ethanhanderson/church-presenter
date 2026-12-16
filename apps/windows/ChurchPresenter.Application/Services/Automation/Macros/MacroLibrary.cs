using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>Why a library edit was refused.</summary>
public enum MacroLibraryError
{
    /// <summary>No error.</summary>
    None,

    /// <summary>No macro or collection has the id.</summary>
    NotFound,

    /// <summary>The id has no non-white-space character, or is already used by another macro or by an unreadable macro.</summary>
    InvalidId,

    /// <summary>The macro has a validation error (<see cref="IMacroValidator.Validate"/>: cycle, depth, size, duplicate action id, schema id rules, trigger shape). Warnings never refuse a save.</summary>
    Invalid,

    /// <summary>The save to <c>Configurations/Show.json</c> failed; nothing changed in memory.</summary>
    IoFailed,
}

/// <summary>Result of a library edit.</summary>
/// <param name="Error">None on success.</param>
/// <param name="Catalog">The catalog after the edit (unchanged on error).</param>
/// <param name="Validation">The validation result of a macro save or import: the error when <paramref name="Error"/> is Invalid, and the warnings for the editor either way.</param>
public sealed record MacroLibraryResult(MacroLibraryError Error, MacroCatalog Catalog, MacroValidationResult? Validation = null)
{
    /// <summary>Whether the edit was applied.</summary>
    public bool Succeeded => Error == MacroLibraryError.None;
}

/// <summary>
/// Owns stored macros and collections. The only macro type that writes configuration (I167). Gap: C801.
/// Ensures: every edit loads <c>ISharedConfigService</c>, applies, saves, then raises <see cref="Changed"/>; a failed save
/// changes nothing in memory. Ensures: reading legacy schema version 1 records upgrades them in memory with
/// <see cref="MacroLegacyUpgrade.Upgrade"/>; the next save writes version 2.
/// Ensures: an element that does not read (see <see cref="MacroDefinitionJsonConverter"/>) is kept in
/// <see cref="MacroCatalog.Unreadable"/>; every save writes its raw JSON back unchanged at its original position; it never runs.
/// Ensures: unknown extra fields on a known action kind are dropped on save (accepted limit, C801).
/// </summary>
public interface IMacroLibraryService
{
    /// <summary>The current catalog. <see cref="MacroCatalog.Empty"/> before the first load.</summary>
    MacroCatalog Current { get; }

    /// <summary>Raised after an edit is saved or after the file changes on disk and is reloaded.</summary>
    event EventHandler<MacroCatalog>? Changed;

    /// <summary>Loads (or reloads) from <c>ISharedConfigService</c>.</summary>
    Task<MacroCatalog> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts or replaces a macro by id.
    /// Ensures: refuses an id with no non-white-space character, or the id of an unreadable macro (InvalidId).
    /// Ensures: checks structure only, with <see cref="IMacroValidator.Validate"/> against the catalog with the macro in it:
    /// cycle, depth, <see cref="MacroLimits.MaxExpandedActions"/>, unique non-empty action ids, the schema id rules for ids that
    /// are present (so the saved file stays schema-valid), trigger shape (Invalid on an error).
    /// Reference existence, empty reference ids, and <see cref="IMacroActionHandler.ValidateShape"/> findings are warnings in
    /// <see cref="MacroLibraryResult.Validation"/> and do not refuse the save, so every <c>IActionPalette.CreateDefault</c> action saves.
    /// Ensures: collection ids that do not exist are dropped.
    /// </summary>
    Task<MacroLibraryResult> SaveMacroAsync(MacroDefinition macro, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a macro (or an unreadable macro with that id). Ensures: removes its id from every collection. References from
    /// slides, cues, other macros, and hardware maps stay and are not rewritten: a top-level run of the id is Rejected with
    /// UnknownMacroId; a <see cref="RunMacroAction"/> or <see cref="StopMacroAction"/> step to it fails with UnknownReference.
    /// </summary>
    Task<MacroLibraryResult> DeleteMacroAsync(string macroId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Copies a macro. Ensures: the copy's id is a new GUID string, its name is "{name} copy", <see cref="MacroDefinition.RunOnStartup"/>
    /// is false and <see cref="MacroDefinition.EventTriggers"/> is empty (so the copy never fires by itself); action ids and the rest are kept.
    /// </summary>
    Task<MacroLibraryResult> DuplicateMacroAsync(string macroId, CancellationToken cancellationToken = default);

    /// <summary>Inserts or replaces a collection. Ensures: ids in <see cref="MacroCollection.Order"/> that do not exist are dropped; order is kept.</summary>
    Task<MacroLibraryResult> SaveCollectionAsync(MacroCollection collection, CancellationToken cancellationToken = default);

    /// <summary>Deletes a collection. Its macros stay; the collection id is removed from the stored <c>collectionIds</c> of each member macro (an unreadable macro is left untouched).</summary>
    Task<MacroLibraryResult> DeleteCollectionAsync(string collectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the macros, the macros they run (<see cref="RunMacroAction"/>, transitively), and the collections any of them are in,
    /// as one JSON document in the stored shape.
    /// </summary>
    Task ExportAsync(IReadOnlyList<string> macroIds, Stream destination, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads an exported document and saves it in ONE library write (atomic), so the order of macros in the document does not matter.
    /// Ensures: a macro whose id already exists gets a new GUID id, and <see cref="RunMacroAction"/> and <see cref="StopMacroAction"/>
    /// ids inside the import that name a re-id'd macro are rewritten to the new id. A referenced id that is not in the import stays as
    /// is, so it may bind to an existing macro with that id. A collection whose id already exists gets a new id; imported
    /// <see cref="MacroDefinition.CollectionIds"/> and <see cref="MacroCollection.Order"/> follow the rewrite.
    /// Ensures: nothing is saved when any macro fails to read or has a validation error.
    /// </summary>
    Task<MacroLibraryResult> ImportAsync(Stream source, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads and writes macros and collections in <c>Show.json</c> through <see cref="ISharedConfigService"/> (I167). One gate serializes every load and edit.
/// Saving a macro that is already stored MERGES: unknown top-level properties of the stored object survive (C801); the legacy keys of a version 1 object are dropped.
/// </summary>
public sealed class MacroLibraryService(ISharedConfigService sharedConfig, IMacroValidator validator) : IMacroLibraryService
{
    private readonly ISharedConfigService _config = sharedConfig ?? throw new ArgumentNullException(nameof(sharedConfig));
    private readonly IMacroValidator _validator = validator ?? throw new ArgumentNullException(nameof(validator));
    private readonly SemaphoreSlim _gate = new(1, 1);
    private MacroCatalog _current = MacroCatalog.Empty;
    private readonly object _raiseGate = new();
    private long _version;
    private long _raisedVersion;
    private string? _signature;
    private MacroCatalog? _pending;

    /// <inheritdoc />
    public MacroCatalog Current => Volatile.Read(ref _current);

    /// <inheritdoc />
    public event EventHandler<MacroCatalog>? Changed;

    /// <inheritdoc />
    public async Task<MacroCatalog> LoadAsync(CancellationToken cancellationToken = default)
    {
        MacroCatalog catalog;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _config.LoadAsync(cancellationToken).ConfigureAwait(false);
            catalog = Publish(MacroLibrarySnapshot.Read(_config.Show));
        }
        finally
        {
            _gate.Release();
        }

        RaisePending();
        return catalog;
    }

    /// <inheritdoc />
    public Task<MacroLibraryResult> SaveMacroAsync(MacroDefinition macro, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(macro);
        return EditAsync(snapshot => ApplyMacro(snapshot, macro), cancellationToken);
    }

    /// <inheritdoc />
    public Task<MacroLibraryResult> DeleteMacroAsync(string macroId, CancellationToken cancellationToken = default) =>
        EditAsync(snapshot => snapshot.WithoutMacro(macroId) is { } next ? LibraryEdit.Apply(next) : LibraryEdit.Refuse(MacroLibraryError.NotFound), cancellationToken);

    /// <inheritdoc />
    public Task<MacroLibraryResult> DuplicateMacroAsync(string macroId, CancellationToken cancellationToken = default) =>
        EditAsync(snapshot => snapshot.FindMacro(macroId) is { } source ? ApplyMacro(snapshot, Copy(source)) : LibraryEdit.Refuse(MacroLibraryError.NotFound), cancellationToken);

    /// <inheritdoc />
    public Task<MacroLibraryResult> SaveCollectionAsync(MacroCollection collection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collection);
        return EditAsync(snapshot => string.IsNullOrWhiteSpace(collection.Id)
            ? LibraryEdit.Refuse(MacroLibraryError.InvalidId)
            : LibraryEdit.Apply(snapshot.WithCollection(collection with { Order = snapshot.ExistingMacroIds(collection.Order) })), cancellationToken);
    }

    /// <inheritdoc />
    public Task<MacroLibraryResult> DeleteCollectionAsync(string collectionId, CancellationToken cancellationToken = default) =>
        EditAsync(snapshot => snapshot.WithoutCollection(collectionId) is { } next ? LibraryEdit.Apply(next) : LibraryEdit.Refuse(MacroLibraryError.NotFound), cancellationToken);

    /// <inheritdoc />
    public async Task ExportAsync(IReadOnlyList<string> macroIds, Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(macroIds);
        ArgumentNullException.ThrowIfNull(destination);
        MacroCatalog catalog = await RefreshAsync(cancellationToken).ConfigureAwait(false);
        await MacroExportDocument.WriteAsync(catalog, macroIds, destination, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<MacroLibraryResult> ImportAsync(Stream source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        MacroImportDocument document;
        try
        {
            document = await MacroImportDocument.ReadAsync(source, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException or ArgumentException)
        {
            return new MacroLibraryResult(MacroLibraryError.Invalid, Current, new MacroValidationResult(MacroValidationError.InvalidParameter, "import", ex.Message));
        }

        return await EditAsync(snapshot => ApplyImport(snapshot, document), cancellationToken).ConfigureAwait(false);
    }

    private static MacroDefinition Copy(MacroDefinition source) =>
        source with
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = $"{source.Name} copy",
            RunOnStartup = false,
            EventTriggers = [],
        };

    private LibraryEdit ApplyMacro(MacroLibrarySnapshot snapshot, MacroDefinition macro)
    {
        if (string.IsNullOrWhiteSpace(macro.Id) || snapshot.IsUnreadableId(macro.Id))
            return LibraryEdit.Refuse(MacroLibraryError.InvalidId);

        MacroDefinition clean = macro with { CollectionIds = snapshot.ExistingCollectionIds(macro.CollectionIds) };
        MacroLibrarySnapshot next = snapshot.WithMacro(clean);
        MacroValidationResult validation = _validator.Validate(clean.Id, next.ToCatalog(Current.Version + 1));
        return validation.IsValid ? LibraryEdit.Apply(next, validation) : LibraryEdit.Refuse(MacroLibraryError.Invalid, validation);
    }

    private LibraryEdit ApplyImport(MacroLibrarySnapshot snapshot, MacroImportDocument document)
    {
        MacroImportPlan? plan = MacroImportPlan.Build(snapshot, document, out MacroValidationResult? problem);
        if (plan is null)
            return LibraryEdit.Refuse(problem is { Path: "id" } ? MacroLibraryError.InvalidId : MacroLibraryError.Invalid, problem);

        MacroLibrarySnapshot next = snapshot.WithImported(plan.Macros, plan.Collections);
        MacroCatalog catalog = next.ToCatalog(Current.Version + 1);
        List<MacroValidationResult> warnings = [];
        foreach (MacroDefinition macro in plan.Macros)
        {
            MacroValidationResult validation = _validator.Validate(macro.Id, catalog);
            if (!validation.IsValid)
                return LibraryEdit.Refuse(MacroLibraryError.Invalid, validation);

            warnings.AddRange(validation.Warnings);
        }

        return LibraryEdit.Apply(next, new MacroValidationResult(MacroValidationError.None) { Warnings = warnings });
    }

    private async Task<MacroLibraryResult> EditAsync(Func<MacroLibrarySnapshot, LibraryEdit> edit, CancellationToken cancellationToken)
    {
        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await EditLockedAsync(edit, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }
        finally
        {
            RaisePending();
        }
    }

    // Runs with the gate held. The reload publishes what is on disk when it differs from the catalog last published, so Current is never stale after an edit call.
    private async Task<MacroLibraryResult> EditLockedAsync(Func<MacroLibrarySnapshot, LibraryEdit> edit, CancellationToken cancellationToken)
    {
        await _config.LoadAsync(cancellationToken).ConfigureAwait(false);
        MacroLibrarySnapshot before = MacroLibrarySnapshot.Read(_config.Show);
        PublishIfChanged(before);
        LibraryEdit outcome = edit(before);
        if (outcome.Next is null)
            return new MacroLibraryResult(outcome.Error, Current, outcome.Validation);

        if (!await WriteAsync(before, outcome.Next, cancellationToken).ConfigureAwait(false))
            return new MacroLibraryResult(MacroLibraryError.IoFailed, Current, outcome.Validation);

        return new MacroLibraryResult(MacroLibraryError.None, Publish(outcome.Next), outcome.Validation);
    }

    // Reloads and returns the catalog (publishing it first when the stored lists changed).
    private async Task<MacroCatalog> RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await _config.LoadAsync(cancellationToken).ConfigureAwait(false);
                PublishIfChanged(MacroLibrarySnapshot.Read(_config.Show));
                return Current;
            }
            finally
            {
                _gate.Release();
            }
        }
        finally
        {
            RaisePending();
        }
    }

    // Writes the new lists and saves. On any failure the old lists go back, so memory is unchanged.
    private async Task<bool> WriteAsync(MacroLibrarySnapshot before, MacroLibrarySnapshot next, CancellationToken cancellationToken)
    {
        bool saved = false;
        _config.UpdateShow(next.WriteTo);
        try
        {
            ConfigSaveResult result = await _config.TrySaveAsync(cancellationToken).ConfigureAwait(false);
            saved = !result.FailedFiles.Contains("Show", StringComparer.Ordinal);
        }
        catch (OperationCanceledException)
        {
            _config.UpdateShow(before.WriteTo);
            await ResyncAsync().ConfigureAwait(false);
            throw;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning($"Macro library save failed: {ex.Message}");
        }

        if (!saved)
            _config.UpdateShow(before.WriteTo);

        return saved;
    }

    // After a cancelled save the disk may hold either state; read it back, best effort.
    private async Task ResyncAsync()
    {
        try
        {
            await _config.LoadAsync(CancellationToken.None).ConfigureAwait(false);
            PublishIfChanged(MacroLibrarySnapshot.Read(_config.Show));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Trace.TraceWarning($"Macro library could not resync after a cancelled save: {ex.Message}");
        }
    }

    private void PublishIfChanged(MacroLibrarySnapshot snapshot)
    {
        if (!string.Equals(snapshot.Signature(), _signature, StringComparison.Ordinal))
            Publish(snapshot);
    }

    private MacroCatalog Publish(MacroLibrarySnapshot snapshot)
    {
        MacroCatalog catalog = snapshot.ToCatalog(++_version);
        _signature = snapshot.Signature();
        Volatile.Write(ref _current, catalog);
        Interlocked.Exchange(ref _pending, catalog);
        return catalog;
    }

    // Raises Changed once for the newest published catalog, and never for one older than a catalog already raised.
    private void RaisePending()
    {
        MacroCatalog? catalog = Interlocked.Exchange(ref _pending, null);
        if (catalog is null)
            return;

        lock (_raiseGate)
        {
            if (catalog.Version <= _raisedVersion)
                return;

            _raisedVersion = catalog.Version;
            Changed?.Invoke(this, catalog);
        }
    }
}

/// <summary>What one edit decided: the next snapshot to write, or a refusal.</summary>
internal sealed record LibraryEdit(MacroLibrarySnapshot? Next, MacroLibraryError Error, MacroValidationResult? Validation)
{
    public static LibraryEdit Apply(MacroLibrarySnapshot next, MacroValidationResult? validation = null) => new(next, MacroLibraryError.None, validation);

    public static LibraryEdit Refuse(MacroLibraryError error, MacroValidationResult? validation = null) => new(null, error, validation);
}

/// <summary>One stored macro element: the raw object, and what it read as.</summary>
internal sealed record MacroSlot(JsonObject Raw, MacroDefinition? Macro, UnreadableMacro? Unreadable)
{
    // Properties the version 2 converter writes, and the legacy properties it replaces. Everything else is kept on a merge.
    private static readonly string[] OwnedKeys =
    [
        "schemaVersion", "id", "name", "collectionIds", "color", "icon", "actions", "runOnStartup", "retrigger", "eventTriggers",
        "commandIds", "commands", "collectionId", "iconKey", "accentColor",
    ];

    public string? Id => Macro?.Id ?? Unreadable?.Id;

    public static MacroSlot Read(JsonObject raw)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(raw.ToJsonString());
            return new MacroSlot(raw, MacroDefinitionJson.Read(document.RootElement), null);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException or ArgumentException)
        {
            return new MacroSlot(raw, null, new UnreadableMacro(LibraryJson.StringOf(raw["id"]), raw.ToJsonString(), ex.Message));
        }
    }

    /// <summary>The slot for a saved macro. Starts from <paramref name="existing"/> so unknown top-level properties survive.</summary>
    public static MacroSlot From(MacroDefinition macro, JsonObject? existing)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream))
            MacroDefinitionJson.Write(writer, macro);

        JsonObject written = JsonNode.Parse(stream.ToArray())!.AsObject();
        return new MacroSlot(LibraryJson.Merge(existing, written, OwnedKeys), macro, null);
    }
}

/// <summary>One stored collection element: the raw object, and what it read as (null when it has no id).</summary>
internal sealed record CollectionSlot(JsonObject Raw, MacroCollection? Collection)
{
    private static readonly string[] OwnedKeys = ["id", "name", "order", "hardwareEnabled"];

    public static CollectionSlot Read(JsonObject raw)
    {
        string? id = LibraryJson.StringOf(raw["id"]);
        if (id is null)
            return new CollectionSlot(raw, null);

        MacroCollection collection = new()
        {
            Id = id,
            Name = LibraryJson.StringOf(raw["name"]) ?? string.Empty,
            Order = raw["order"] is JsonArray order ? [.. order.Select(LibraryJson.StringOf).OfType<string>()] : [],
            HardwareEnabled = raw["hardwareEnabled"] is not JsonValue flag || !flag.TryGetValue(out bool value) || value,
        };
        return new CollectionSlot(raw, collection);
    }

    public static CollectionSlot From(MacroCollection collection, JsonObject? existing)
    {
        JsonObject written = new()
        {
            ["id"] = collection.Id,
            ["name"] = collection.Name,
            ["order"] = new JsonArray([.. collection.Order.Select(id => (JsonNode?)JsonValue.Create(id))]),
            ["hardwareEnabled"] = collection.HardwareEnabled,
        };
        return new CollectionSlot(LibraryJson.Merge(existing, written, OwnedKeys), collection);
    }
}

/// <summary>Small JSON helpers of the library.</summary>
internal static class LibraryJson
{
    public static string? StringOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    /// <summary>A copy of <paramref name="existing"/> without the owned keys, then every property of <paramref name="written"/>.</summary>
    public static JsonObject Merge(JsonObject? existing, JsonObject written, IEnumerable<string> ownedKeys)
    {
        JsonObject result = existing is null ? new JsonObject() : (JsonObject)existing.DeepClone();
        foreach (string key in ownedKeys)
            result.Remove(key);

        foreach (KeyValuePair<string, JsonNode?> property in written.ToList())
        {
            written.Remove(property.Key);
            result[property.Key] = property.Value;
        }

        return result;
    }

    public static bool SameId(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}

/// <summary>The stored lists as slots, in file order. Immutable: an edit builds a new one.</summary>
internal sealed class MacroLibrarySnapshot(IReadOnlyList<MacroSlot> macros, IReadOnlyList<CollectionSlot> collections)
{
    public IReadOnlyList<MacroSlot> Macros { get; } = macros;

    public IReadOnlyList<CollectionSlot> Collections { get; } = collections;

    public static MacroLibrarySnapshot Read(ShowConfig show) =>
        new([.. (show.Macros ?? []).OfType<JsonObject>().Select(MacroSlot.Read)], [.. (show.MacroCollections ?? []).OfType<JsonObject>().Select(CollectionSlot.Read)]);

    public void WriteTo(ShowConfig show)
    {
        show.Macros = [.. Macros.Select(slot => slot.Raw)];
        show.MacroCollections = [.. Collections.Select(slot => slot.Raw)];
    }

    public MacroCatalog ToCatalog(long version)
    {
        Dictionary<string, MacroDefinition> macros = new(StringComparer.OrdinalIgnoreCase);
        foreach (MacroSlot slot in Macros.Where(slot => slot.Macro is not null))
            macros.TryAdd(slot.Macro!.Id, slot.Macro);

        return new MacroCatalog(macros, [.. Collections.Select(slot => slot.Collection).OfType<MacroCollection>()], version)
        {
            Unreadable = [.. Macros.Select(slot => slot.Unreadable).OfType<UnreadableMacro>()],
        };
    }

    public string Signature() =>
        string.Join('\u0001', Macros.Select(slot => slot.Raw.ToJsonString())) + '\u0002' + string.Join('\u0001', Collections.Select(slot => slot.Raw.ToJsonString()));

    public bool IsUnreadableId(string id) => Macros.Any(slot => slot.Unreadable is not null && LibraryJson.SameId(slot.Id, id));

    public MacroDefinition? FindMacro(string id) => Macros.FirstOrDefault(slot => slot.Macro is not null && LibraryJson.SameId(slot.Id, id))?.Macro;

    public IReadOnlyList<string> ExistingCollectionIds(IReadOnlyList<string> ids) =>
        [.. ids.Where(id => Collections.Any(slot => LibraryJson.SameId(slot.Collection?.Id, id)))];

    public IReadOnlyList<string> ExistingMacroIds(IReadOnlyList<string> ids) =>
        [.. ids.Where(id => Macros.Any(slot => LibraryJson.SameId(slot.Id, id)))];

    public MacroLibrarySnapshot WithMacro(MacroDefinition macro)
    {
        List<MacroSlot> slots = [.. Macros];
        int index = slots.FindIndex(slot => slot.Macro is not null && LibraryJson.SameId(slot.Id, macro.Id));
        if (index < 0)
            slots.Add(MacroSlot.From(macro, null));
        else
            slots[index] = MacroSlot.From(macro, slots[index].Raw);

        return new MacroLibrarySnapshot(slots, Collections);
    }

    public MacroLibrarySnapshot WithImported(IReadOnlyList<MacroDefinition> macros, IReadOnlyList<MacroCollection> collections) =>
        new([.. Macros, .. macros.Select(macro => MacroSlot.From(macro, null))], [.. Collections, .. collections.Select(collection => CollectionSlot.From(collection, null))]);

    /// <summary>Without the macro (readable or not) and its id removed from every collection order. Null when no macro has the id.</summary>
    public MacroLibrarySnapshot? WithoutMacro(string id)
    {
        int index = Macros.ToList().FindIndex(slot => LibraryJson.SameId(slot.Id, id));
        if (index < 0)
            return null;

        return new MacroLibrarySnapshot([.. Macros.Where((_, position) => position != index)], [.. Collections.Select(slot => WithoutOrderId(slot, id))]);
    }

    public MacroLibrarySnapshot WithCollection(MacroCollection collection)
    {
        List<CollectionSlot> slots = [.. Collections];
        int index = slots.FindIndex(slot => LibraryJson.SameId(slot.Collection?.Id, collection.Id));
        if (index < 0)
            slots.Add(CollectionSlot.From(collection, null));
        else
            slots[index] = CollectionSlot.From(collection, slots[index].Raw);

        return new MacroLibrarySnapshot(Macros, slots);
    }

    public MacroLibrarySnapshot? WithoutCollection(string id)
    {
        int index = Collections.ToList().FindIndex(slot => LibraryJson.SameId(slot.Collection?.Id, id));
        return index < 0 ? null : new MacroLibrarySnapshot([.. Macros.Select(slot => WithoutCollectionId(slot, id))], [.. Collections.Where((_, position) => position != index)]);
    }

    private static MacroSlot WithoutCollectionId(MacroSlot slot, string id)
    {
        MacroDefinition? macro = slot.Macro;
        if (macro is null || !macro.CollectionIds.Any(entry => LibraryJson.SameId(entry, id)))
            return slot;

        return MacroSlot.From(macro with { CollectionIds = [.. macro.CollectionIds.Where(entry => !LibraryJson.SameId(entry, id))] }, slot.Raw);
    }

    private static CollectionSlot WithoutOrderId(CollectionSlot slot, string id)
    {
        MacroCollection? collection = slot.Collection;
        if (collection is null || !collection.Order.Any(entry => LibraryJson.SameId(entry, id)))
            return slot;

        return CollectionSlot.From(collection with { Order = [.. collection.Order.Where(entry => !LibraryJson.SameId(entry, id))] }, slot.Raw);
    }
}

/// <summary>Writes the export document: <c>{"macros": [...], "macroCollections": [...]}</c> in the stored shape.</summary>
internal static class MacroExportDocument
{
    public static async Task WriteAsync(MacroCatalog catalog, IReadOnlyList<string> macroIds, Stream destination, CancellationToken cancellationToken)
    {
        List<MacroDefinition> macros = Closure(catalog, macroIds);
        HashSet<string> collectionIds = new(macros.SelectMany(macro => macro.CollectionIds), StringComparer.OrdinalIgnoreCase);
        await using Utf8JsonWriter writer = new(destination, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteStartArray("macros");
        foreach (MacroDefinition macro in macros)
            MacroDefinitionJson.Write(writer, macro);

        writer.WriteEndArray();
        writer.WriteStartArray("macroCollections");
        foreach (MacroCollection collection in catalog.Collections.Where(collection => collectionIds.Contains(collection.Id)))
            CollectionSlot.From(collection, null).Raw.WriteTo(writer);

        writer.WriteEndArray();
        writer.WriteEndObject();
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static List<MacroDefinition> Closure(MacroCatalog catalog, IReadOnlyList<string> macroIds)
    {
        List<MacroDefinition> result = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (string id in macroIds)
            Visit(catalog, id, seen, result);

        return result;
    }

    private static void Visit(MacroCatalog catalog, string id, HashSet<string> seen, List<MacroDefinition> result)
    {
        MacroDefinition? macro = MacroValidationWalk.Find(catalog, id);
        if (macro is null || !seen.Add(macro.Id))
            return;

        result.Add(macro);
        foreach (string target in RunTargets(macro.Actions))
            Visit(catalog, target, seen, result);
    }

    private static IEnumerable<string> RunTargets(IReadOnlyList<MacroAction>? actions)
    {
        foreach (MacroAction action in actions ?? [])
        {
            if (action is RunMacroAction run)
                yield return run.MacroId;

            if (action is IfAction branch)
            {
                foreach (string target in RunTargets(branch.Then).Concat(RunTargets(branch.Else)))
                    yield return target;
            }
        }
    }
}

/// <summary>An export document read into macros and collections. Throws <see cref="JsonException"/> when anything does not read.</summary>
internal sealed record MacroImportDocument(IReadOnlyList<MacroDefinition> Macros, IReadOnlyList<MacroCollection> Collections)
{
    public static async Task<MacroImportDocument> ReadAsync(Stream source, CancellationToken cancellationToken)
    {
        using JsonDocument document = await JsonDocument.ParseAsync(source, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("The import document must be a JSON object.");

        List<MacroDefinition> macros = [];
        if (document.RootElement.TryGetProperty("macros", out JsonElement macroArray))
            macros.AddRange(macroArray.EnumerateArray().Select(MacroDefinitionJson.Read));

        List<MacroCollection> collections = [];
        if (document.RootElement.TryGetProperty("macroCollections", out JsonElement collectionArray))
            collections.AddRange(collectionArray.EnumerateArray().Select(ReadCollection));

        return new MacroImportDocument(macros, collections);
    }

    private static MacroCollection ReadCollection(JsonElement element) =>
        CollectionSlot.Read(JsonNode.Parse(element.GetRawText()) as JsonObject ?? throw new JsonException("A collection must be a JSON object.")).Collection
        ?? throw new JsonException("A collection has no id.");
}

/// <summary>The imported macros and collections after id clashes are rewritten.</summary>
internal sealed class MacroImportPlan
{
    private MacroImportPlan(IReadOnlyList<MacroDefinition> macros, IReadOnlyList<MacroCollection> collections)
    {
        Macros = macros;
        Collections = collections;
    }

    public IReadOnlyList<MacroDefinition> Macros { get; }

    public IReadOnlyList<MacroCollection> Collections { get; }

    /// <summary>Returns null and a problem when the document repeats an id or holds an id with only white space.</summary>
    public static MacroImportPlan? Build(MacroLibrarySnapshot snapshot, MacroImportDocument document, out MacroValidationResult? problem)
    {
        problem = Check(document);
        if (problem is not null)
            return null;

        Dictionary<string, string> macroMap = Remap(document.Macros.Select(macro => macro.Id), snapshot.Macros.Select(slot => slot.Id));
        Dictionary<string, string> collectionMap = Remap(document.Collections.Select(collection => collection.Id), snapshot.Collections.Select(slot => slot.Collection?.Id));
        HashSet<string> collectionIds = new(snapshot.Collections.Select(slot => slot.Collection?.Id).OfType<string>().Concat(document.Collections.Select(collection => Map(collection.Id, collectionMap))), StringComparer.OrdinalIgnoreCase);
        HashSet<string> macroIds = new(snapshot.Macros.Select(slot => slot.Id).OfType<string>().Concat(document.Macros.Select(macro => Map(macro.Id, macroMap))), StringComparer.OrdinalIgnoreCase);

        List<MacroDefinition> macros = [.. document.Macros.Select(macro => macro with
        {
            Id = Map(macro.Id, macroMap),
            CollectionIds = [.. macro.CollectionIds.Select(id => Map(id, collectionMap)).Where(collectionIds.Contains)],
            Actions = RewriteList(macro.Actions, macroMap),
        })];
        List<MacroCollection> collections = [.. document.Collections.Select(collection => collection with
        {
            Id = Map(collection.Id, collectionMap),
            Order = [.. collection.Order.Select(id => Map(id, macroMap)).Where(macroIds.Contains)],
        })];
        return new MacroImportPlan(macros, collections);
    }

    private static MacroValidationResult? Check(MacroImportDocument document)
    {
        if (document.Macros.Any(macro => string.IsNullOrWhiteSpace(macro.Id)) || document.Collections.Any(collection => string.IsNullOrWhiteSpace(collection.Id)))
            return new MacroValidationResult(MacroValidationError.InvalidParameter, "id", "An imported id has no non-white-space character.");

        bool repeated = document.Macros.GroupBy(macro => macro.Id, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1)
            || document.Collections.GroupBy(collection => collection.Id, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1);
        return repeated ? new MacroValidationResult(MacroValidationError.InvalidParameter, "import", "The import repeats an id.") : null;
    }

    // Old id to new id, only for ids that clash with an existing id.
    private static Dictionary<string, string> Remap(IEnumerable<string> imported, IEnumerable<string?> existing)
    {
        HashSet<string> used = new(existing.OfType<string>(), StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
        foreach (string id in imported.Where(used.Contains))
            map[id] = Guid.NewGuid().ToString("N");

        return map;
    }

    private static string Map(string id, Dictionary<string, string> map) => map.TryGetValue(id, out string? replacement) ? replacement : id;

    private static List<MacroAction> RewriteList(IReadOnlyList<MacroAction> actions, Dictionary<string, string> map) =>
        [.. actions.Select(action => Rewrite(action, map))];

    private static MacroAction Rewrite(MacroAction action, Dictionary<string, string> map) => action switch
    {
        RunMacroAction run => run with { MacroId = Map(run.MacroId, map) },
        StopMacroAction stop => stop with { MacroId = stop.MacroId is null ? null : Map(stop.MacroId, map) },
        IfAction branch => branch with { Then = RewriteList(branch.Then, map), Else = branch.Else is null ? null : RewriteList(branch.Else, map) },
        _ => action,
    };
}
