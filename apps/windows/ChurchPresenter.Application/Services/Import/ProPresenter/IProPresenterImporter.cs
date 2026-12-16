namespace ChurchPresenter.Services.Import.ProPresenter;

/// <summary>
/// ProPresenter document, bundle, library, playlist, and support-config importer (IMP-023..031, IMP-047, IMP-048).
/// Read-only: never launches ProPresenter, never needs it installed, never writes its formats or folders (I90).
/// Element mapping is delegated to <see cref="ProPresenterElementMapper.MapElement"/>.
/// </summary>
public interface IProPresenterImporter
{
    /// <summary>
    /// Requires: <paramref name="package"/> came from <see cref="ISafeZipReader.ExtractAsync"/> or a single-file source.
    /// Ensures: an unknown version reports <c>UnsupportedProPresenterVersion</c> and maps nothing for that file (IMP-023).
    /// Ensures: title, slides, text, groups and colors, arrangements, notes, basic transitions, media, playlist order, headers map (IMP-024, IMP-047).
    /// Ensures: missing arrangements give one default arrangement of all groups in file order (IMP-047).
    /// Ensures: provenance kind <c>ProPresenterImport</c> with the source file name (IMP-025).
    /// Ensures: media, look change, timer start/stop, clear layer, macro-by-name actions map to native action kinds; a name match reports <c>MacroMatchedByName</c>; others skip (IMP-048).
    /// Ensures: unmapped effects, actions, MIDI maps, vendor objects, feeds go to the report and to opaque versioned extension data; never execute (IMP-026). Gap: C532.
    /// Ensures: a library makes a new library of new presentations; a playlist makes a new playlist; ownership only on operator opt-in (IMP-028).
    /// Ensures: bins map to Media/Audio Bin cues when understood, else assets plus <c>BinStructurePartial</c> (IMP-030).
    /// Ensures: a fault on one entry reports <c>error</c> and the rest map; never throws for one bad entry (IMP-033).
    /// </summary>
    Task<ImportedDocumentSet> MapAsync(SafeExtractResult package, ImportReport report, CancellationToken ct);

    /// <summary>
    /// Ensures: Looks, screens, stage layouts, clear groups, timers, messages, props, macros, masks map to support records;
    /// monitor and device ids are dropped (I103); unmapped keys are reported (IMP-029).
    /// </summary>
    Task<ImportedSupportSet> MapSupportAsync(SafeExtractResult package, ImportReport report, CancellationToken ct);
}

/// <summary>
/// Support records mapped from a ProPresenter configuration, as native support JSON keyed by record kind (for example <c>looks</c>, <c>macros</c>).
/// The <c>.cpsupport</c> owner validates and merges them on commit.
/// </summary>
public sealed record ImportedSupportSet(IReadOnlyDictionary<string, IReadOnlyList<string>> RecordsJsonByKind);
