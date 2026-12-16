#nullable enable

using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Audio;
using ChurchPresenter.Services.Media;

using Microsoft.Extensions.Logging;

using Windows.Devices.Enumeration;
using Windows.Media.Playback;

namespace ChurchPresenter.Adapters.Media.Pipeline;

/// <summary>
/// Applies audio routing (I180) to every <see cref="MediaPlayer"/> the pipeline builds: the device of the layer's output
/// (<see cref="IAudioOutputSettingsService"/>, machine-local, I144) and the volume cue volume × output gain
/// (<see cref="IAudioRoutingService.Resolve"/>). The adapters are created by the slot registry, not by DI, so this static
/// router holds the one shared reference to both services.
/// Ensures: a player follows routing, device, volume and mute changes while it plays (live mixer behaviour); its cue
/// volume never changes after take except through <see cref="SetCueVolume"/> from its own adapter (I10).
/// Ensures: an output with no device, or a device that no longer exists, plays on the Windows default; the failure is logged
/// once per device id. A failure never stops playback. Nothing here reads a Look (I101).
/// </summary>
internal static class AudioOutputRouter
{
    private static readonly object Gate = new();
    private static readonly List<PlayerEntry> Players = [];
    private static readonly HashSet<string> WarnedIds = new(StringComparer.OrdinalIgnoreCase);
    private static IAudioRoutingService? _routing;
    private static IAudioOutputSettingsService? _devices;
    private static ILogger? _logger;

    /// <summary>
    /// Requires: called once at startup, before <see cref="IAudioRoutingService.LoadAsync"/> and <see cref="IAudioOutputSettingsService.LoadAsync"/>.
    /// Ensures: later <c>Changed</c> events of either service re-apply routing to all live players. A second call does nothing.
    /// </summary>
    internal static void Initialize(IAudioRoutingService routing, IAudioOutputSettingsService devices, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(routing);
        ArgumentNullException.ThrowIfNull(devices);
        lock (Gate)
        {
            if (_routing is not null)
                return;

            _routing = routing;
            _devices = devices;
            _logger = logger;
        }

        routing.Changed += (_, _) => ApplyToAll();
        devices.Changed += (_, _) => ApplyToAll();
    }

    /// <summary>
    /// Requires: <paramref name="player"/> is new and plays the content of <paramref name="layer"/>.
    /// Ensures: the player is routed now (device and volume with cue volume 1) and after every later change; the router keeps
    /// only a weak reference, so a disposed adapter needs no detach.
    /// </summary>
    internal static void Attach(MediaPlayer player, LayerId layer)
    {
        ArgumentNullException.ThrowIfNull(player);
        PlayerEntry entry = new(player, layer);
        lock (Gate)
        {
            Players.RemoveAll(static item => !item.Player.TryGetTarget(out _));
            Players.Add(entry);
        }

        Apply(entry, player);
    }

    /// <summary>
    /// Requires: <paramref name="player"/> was attached. Ensures: stores the cue volume (clamped 0 to 1) and sets
    /// <c>player.Volume</c> to cue volume × the current output gain. The adapter calls this instead of setting Volume.
    /// </summary>
    internal static void SetCueVolume(MediaPlayer player, double cueVolume)
    {
        ArgumentNullException.ThrowIfNull(player);
        double cue = double.IsFinite(cueVolume) ? Math.Clamp(cueVolume, 0d, 1d) : 0d;
        PlayerEntry? entry = Find(player);
        if (entry is null)
        {
            player.Volume = cue;
            return;
        }

        entry.Cue = cue;
        Apply(entry, player);
    }

    /// <summary>Ensures: every live player gets its current device and volume; used after the settings load, which raises no event.</summary>
    internal static void ApplyToAll()
    {
        List<(PlayerEntry Entry, MediaPlayer Player)> live = [];
        lock (Gate)
        {
            foreach (PlayerEntry entry in Players)
            {
                if (entry.Player.TryGetTarget(out MediaPlayer? player))
                    live.Add((entry, player));
            }
        }

        foreach ((PlayerEntry entry, MediaPlayer player) in live)
            Apply(entry, player);
    }

    private static PlayerEntry? Find(MediaPlayer player)
    {
        lock (Gate)
        {
            foreach (PlayerEntry entry in Players)
            {
                if (entry.Player.TryGetTarget(out MediaPlayer? target) && ReferenceEquals(target, player))
                    return entry;
            }
        }

        return null;
    }

    // Never throws: a routing failure must not stop playback, so the player keeps its last volume and device.
    private static void Apply(PlayerEntry entry, MediaPlayer player)
    {
        try
        {
            ResolvedAudioRoute route = _routing?.Resolve(entry.Layer) ?? new ResolvedAudioRoute(AudioOutputId.Main, 1d);
            player.Volume = route.Output is null ? 0d : entry.Cue * Math.Clamp(route.Gain, 0d, 1d);
            if (route.Output is { } output)
                _ = ApplyDeviceAsync(entry, player, output);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Audio routing could not be applied to a media player.");
        }
    }

    private static async Task ApplyDeviceAsync(PlayerEntry entry, MediaPlayer player, AudioOutputId output)
    {
        try
        {
            string? id = ReadDeviceId(output);
            if (entry.HasDevice && string.Equals(entry.DeviceId, id, StringComparison.Ordinal))
                return;

            DeviceInformation? device = await ResolveDeviceAsync(id).ConfigureAwait(false);
            // A null device resets the player to the Windows default, so a switch back to "Windows default" takes effect.
            player.AudioDevice = device;
            entry.DeviceId = id;
            entry.HasDevice = true;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "The audio device of an output could not be applied to a media player.");
        }
    }

    private static async Task<DeviceInformation?> ResolveDeviceAsync(string? id)
    {
        if (string.IsNullOrEmpty(id))
            return null;

        try
        {
            return await DeviceInformation.CreateFromIdAsync(id).AsTask().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            WarnOnce(id, ex);
            return null;
        }
    }

    // A failed settings read must not stop playback; it means "Windows default".
    private static string? ReadDeviceId(AudioOutputId output)
    {
        try
        {
            return _devices?.Current.DeviceFor(output);
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "The audio device choice is not available yet; using the Windows default.");
            return null;
        }
    }

    private static void WarnOnce(string id, Exception ex)
    {
        bool first;
        lock (Gate)
            first = WarnedIds.Add(id);

        if (first)
            _logger?.LogWarning(ex, "The chosen audio device is not present; using the Windows default.");
    }

    private sealed class PlayerEntry(MediaPlayer player, LayerId layer)
    {
        internal WeakReference<MediaPlayer> Player { get; } = new(player);

        internal LayerId Layer { get; } = layer;

        internal double Cue { get; set; } = 1d;

        internal string? DeviceId { get; set; }

        internal bool HasDevice { get; set; }
    }
}
