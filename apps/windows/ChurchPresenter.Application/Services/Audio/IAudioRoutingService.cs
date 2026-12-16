using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.Services.Audio;

/// <summary>
/// Owns the audio routing (I180) and keeps it in Configurations/Audio.json through <see cref="Settings.ISharedConfigService"/>.
/// Routing is configuration, not a cue: the host reads it when it builds or re-applies a player and never sends a take through
/// it (takes go only through <c>ICueDispatcher</c>, I9). Output volume, mute and routes apply live to playing players; the cue
/// volume of a player still freezes at take (I10). A Look change never calls this (I101).
/// </summary>
public interface IAudioRoutingService
{
    /// <summary>Ensures: the last loaded or saved routing; never null; the default routing before <see cref="LoadAsync"/>.</summary>
    AudioRoutingDefinition Current { get; }

    /// <summary>Why the stored Audio.json is not used (the default routing runs and edits are refused), or null.</summary>
    string? Diagnostic { get; }

    /// <summary>Ensures: raised after <see cref="Current"/> or the mute set changes (after the save succeeds), outside any lock.</summary>
    event EventHandler? Changed;

    /// <summary>
    /// Requires: <see cref="Settings.ISharedConfigService.LoadAsync"/> ran first.
    /// Ensures: <see cref="Current"/> comes from Audio.json. When no Audio.json was loaded (document Version 0), the routing is
    /// the default, except that an old Output.json <c>layerStack.audioEnabled: false</c> sets the audio bin off; the result is
    /// saved once, which writes Audio.json and rewrites Output.json without <c>audioEnabled</c> (one-time migration).
    /// An Audio.json that does not convert sets <see cref="Diagnostic"/>, keeps the file, and uses the default routing.
    /// Raises <see cref="Changed"/> when <see cref="Current"/> changes.
    /// </summary>
    Task LoadAsync(CancellationToken ct = default);

    /// <summary>
    /// Requires: <paramref name="edit"/> is one of the pure <see cref="AudioRoutingEdits"/> methods applied to its argument.
    /// Ensures: edits run one at a time; on success the routing is saved, then <see cref="Current"/> changes and
    /// <see cref="Changed"/> is raised. A refused edit, a save failure (IoFailed text, routing unchanged), or a stored file with a
    /// <see cref="Diagnostic"/> returns an error and changes nothing.
    /// </summary>
    Task<AudioRoutingResult> ApplyEditAsync(Func<AudioRoutingDefinition, AudioRoutingResult> edit, CancellationToken ct = default);

    /// <summary>Ensures: true when the output is muted. Mute is session state: never stored, cleared at app start (I180).</summary>
    bool IsMuted(AudioOutputId output);

    /// <summary>Ensures: sets the session mute of the output and raises <see cref="Changed"/> when the value changes; an unknown output is ignored.</summary>
    void SetMuted(AudioOutputId output, bool muted);

    /// <summary>Ensures: <see cref="AudioRouteResolver.Resolve"/> on <see cref="Current"/> and the current mute set.</summary>
    ResolvedAudioRoute Resolve(LayerId layer);
}
