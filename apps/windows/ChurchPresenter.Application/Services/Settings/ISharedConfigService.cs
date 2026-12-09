
namespace ChurchPresenter.Services.Settings;

/// <summary>
/// Reads and writes portable per-tab configuration files stored under
/// <c>Configurations/</c> in the managed content root.
/// These files travel with the content root and transfer cleanly to other machines.
/// </summary>
public interface ISharedConfigService
{
    /// <summary>Gets the current portable output configuration.</summary>
    OutputConfig Output { get; }

    /// <summary>Gets the current show configuration.</summary>
    ShowConfig Show { get; }

    /// <summary>Gets the current stage-screen configuration.</summary>
    StageConfig Stage { get; }

    /// <summary>Gets the current editor configuration.</summary>
    EditorConfig Editor { get; }

    /// <summary>Gets the current reflow configuration.</summary>
    ReflowConfig Reflow { get; }

    /// <summary>Gets the current appearance configuration.</summary>
    AppearanceConfig Appearance { get; }

    /// <summary>Gets the current library management configuration.</summary>
    LibraryManagementConfig LibraryManagement { get; }

    /// <summary>Gets portable shared production support configuration.</summary>
    SupportConfig Support { get; }

    /// <summary>Gets the audio routing document (Configurations/Audio.json). Version 0 means no file was loaded (I161).</summary>
    Backend.Audio.AudioRoutingDocument Audio { get; }

    /// <summary>
    /// Why the last <see cref="LoadAsync"/> could not use Configurations/Output.json, or null. A missing file gives null
    /// (defaults are normal). A file that exists but is not valid JSON, or cannot be read, gives a reason and <see cref="Output"/>
    /// holds defaults. Other records load as before.
    /// </summary>
    string? OutputLoadError => null;

    /// <summary>
    /// Why the last <see cref="LoadAsync"/> could not use Configurations/Audio.json, or null. A missing file gives null (the
    /// migration then builds it). A file that exists but is not valid JSON, or cannot be read, gives a reason and
    /// <see cref="Audio"/> has Version 0; the audio routing service then never overwrites the file (I161).
    /// </summary>
    string? AudioLoadError => null;

    /// <summary>
    /// Loads all portable configuration files from disk, falling back to defaults when missing or invalid.
    /// Ensures: reads <c>Configurations/{Name}.json</c> per record; a missing or invalid file gives that record's defaults and
    /// does not change the others; the Configurations folder takes no library parameter, so switching library never reloads it (I65).
    /// </summary>
    Task LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists all portable configuration files to disk.
    /// Ensures: writes every record to <c>Configurations/{Name}.json</c> and the Configurations manifest; the next
    /// <see cref="LoadAsync"/> by a fresh instance returns equal values (I67); never writes MachineState (I50).
    /// Ensures (target): only <see cref="PortabilityClass.PortableShow"/> records live here; Appearance and Editor (UserUi)
    /// move out (I66). Each write is atomic. Gap: C304, C329.
    /// </summary>
    Task SaveAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists like <see cref="SaveAsync"/> and reports which files could not be written.
    /// Ensures: every record is attempted even after one fails; a write failure is logged and listed in
    /// <see cref="ConfigSaveResult.FailedFiles"/> (names without the .json suffix, for example "Output"), never thrown.
    /// A directory failure still throws. The default body calls <see cref="SaveAsync"/> and reports success when it does not throw. <see cref="SaveAsync"/> keeps its old behavior (it ignores the result).
    /// </summary>
    async Task<ConfigSaveResult> TrySaveAsync(CancellationToken cancellationToken = default)
    {
        // Default for an implementation that has no per-file result: a throw from SaveAsync is the only failure it can report.
        await SaveAsync(cancellationToken).ConfigureAwait(false);
        return new ConfigSaveResult([]);
    }

    /// <summary>Applies a mutator to the output configuration.</summary>
    void UpdateOutput(Action<OutputConfig> mutator);

    /// <summary>Applies a mutator to the show configuration.</summary>
    void UpdateShow(Action<ShowConfig> mutator);

    /// <summary>Applies a mutator to the stage-screen configuration.</summary>
    void UpdateStage(Action<StageConfig> mutator);

    /// <summary>Applies a mutator to the editor configuration.</summary>
    void UpdateEditor(Action<EditorConfig> mutator);

    /// <summary>Applies a mutator to the reflow configuration.</summary>
    void UpdateReflow(Action<ReflowConfig> mutator);

    /// <summary>Applies a mutator to the appearance configuration.</summary>
    void UpdateAppearance(Action<AppearanceConfig> mutator);

    /// <summary>Applies a mutator to the library management configuration.</summary>
    void UpdateLibraryManagement(Action<LibraryManagementConfig> mutator);

    /// <summary>Applies a mutator to the shared support configuration.</summary>
    void UpdateSupport(Action<SupportConfig> mutator);

    /// <summary>Replaces the audio routing document. Only <c>IAudioRoutingService</c> calls this (I161).</summary>
    void UpdateAudio(Backend.Audio.AudioRoutingDocument document);
}

/// <summary>Result of <see cref="ISharedConfigService.TrySaveAsync"/>.</summary>
/// <param name="FailedFiles">Names of the config files that could not be written (for example "Output"). Empty on success.</param>
public sealed record ConfigSaveResult(IReadOnlyList<string> FailedFiles)
{
    /// <summary>Whether every file was written.</summary>
    public bool Succeeded => FailedFiles.Count == 0;

    /// <summary>Whether Output.json, the file that holds the layer stack, could not be written.</summary>
    public bool OutputFailed => FailedFiles.Contains("Output", StringComparer.Ordinal);
}
