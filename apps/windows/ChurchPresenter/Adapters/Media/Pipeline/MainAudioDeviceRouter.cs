#nullable enable

using ChurchPresenter.Services.Media;

using Microsoft.Extensions.Logging;

using Windows.Devices.Enumeration;
using Windows.Media.Playback;

namespace ChurchPresenter.Adapters.Media.Pipeline;

/// <summary>
/// Applies the machine-local Main audio output device to every <see cref="MediaPlayer"/> the pipeline builds (I144).
/// The adapters are created by the slot registry, not by DI, so this static router holds the one shared settings reference.
/// Ensures: a null id or a device that no longer exists leaves the Windows default; the failure is logged once per id.
/// Ensures: a changed choice applies to live players and to players created later. Nothing here reads a Look (I101).
/// </summary>
internal static class MainAudioDeviceRouter
{
    private static readonly object Gate = new();
    private static readonly List<WeakReference<MediaPlayer>> Players = [];
    private static readonly HashSet<string> WarnedIds = new(StringComparer.OrdinalIgnoreCase);
    private static IAudioOutputSettingsService? _settings;
    private static ILogger? _logger;

    /// <summary>Requires: called once at startup. Ensures: later <c>Changed</c> events re-apply the device to all live players.</summary>
    internal static void Initialize(IAudioOutputSettingsService settings, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (Gate)
        {
            if (_settings is not null)
                return;

            _settings = settings;
            _logger = logger;
        }

        settings.Changed += (_, _) => ApplyToAll();
    }

    /// <summary>Ensures: the player follows the Main device now and after every later change.</summary>
    internal static void Attach(MediaPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        lock (Gate)
        {
            Players.RemoveAll(static weak => !weak.TryGetTarget(out _));
            Players.Add(new WeakReference<MediaPlayer>(player));
        }

        _ = ApplyAsync(player);
    }

    /// <summary>Ensures: every live player gets the current Main device; used after the settings load, which raises no event.</summary>
    internal static void ApplyToAll()
    {
        List<MediaPlayer> live = [];
        lock (Gate)
        {
            foreach (WeakReference<MediaPlayer> weak in Players)
            {
                if (weak.TryGetTarget(out MediaPlayer? player))
                    live.Add(player);
            }
        }

        foreach (MediaPlayer player in live)
            _ = ApplyAsync(player);
    }

    private static async Task ApplyAsync(MediaPlayer player)
    {
        try
        {
            DeviceInformation? device = await ResolveMainDeviceAsync().ConfigureAwait(false);
            // A null device resets the player to the Windows default, so a switch back to "Windows default" takes effect.
            player.AudioDevice = device;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "The Main audio device could not be applied to a media player.");
        }
    }

    private static async Task<DeviceInformation?> ResolveMainDeviceAsync()
    {
        string? id = ReadMainDeviceId();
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
    private static string? ReadMainDeviceId()
    {
        try
        {
            return _settings?.Current.MainDeviceId;
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "The Main audio device choice is not available yet; using the Windows default.");
            return null;
        }
    }

    private static void WarnOnce(string id, Exception ex)
    {
        bool first;
        lock (Gate)
            first = WarnedIds.Add(id);

        if (first)
            _logger?.LogWarning(ex, "The chosen Main audio device is not present; using the Windows default.");
    }
}
