using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;
using Windows.Media.Playback;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// The sound devices of this computer. Windows tells when one comes or goes, and <see cref="AudioSetup"/> then offers the new list.
/// UI thread, but for the events of the watcher.
/// </summary>
static class SoundDevices
{
    /// <summary>The format that Windows mixes in for the device. Its channel count is what the device has now.</summary>
    const string Format = "{f19f064d-082c-4e27-bc73-6882a1bb8e4c} 0";
    static readonly Dictionary<string, DeviceInformation> _found = [];
    static readonly Dictionary<string, DeviceInformation> _byName = [];
    static DeviceWatcher? _watcher;
    static bool _complete;

    public static void Start()
    {
        if (_watcher is not null) return;
        var queue = DispatcherQueue.GetForCurrentThread();
        var watcher = _watcher = DeviceInformation.CreateWatcher(MediaDevice.GetAudioRenderSelector(), new[] { Format });
        void On(Action change) => queue.TryEnqueue(() => { change(); if (_complete) Offer(); });
        watcher.Added += (_, d) => On(() => _found[d.Id] = d);
        watcher.Removed += (_, d) => On(() => _found.Remove(d.Id));
        watcher.Updated += (_, u) => On(() => { if (_found.TryGetValue(u.Id, out var d)) d.Update(u); });
        watcher.EnumerationCompleted += (_, _) => On(() => _complete = true);
        watcher.Start();
    }

    static void Offer()
    {
        _byName.Clear();
        // Two devices can have the same name. The second one gets a number, because the library keeps the name.
        foreach (var d in _found.Values.OrderBy(d => d.Name, StringComparer.CurrentCulture).ThenBy(d => d.Id, StringComparer.Ordinal))
        {
            var name = d.Name;
            for (int n = 2; _byName.ContainsKey(name); n++) name = $"{d.Name} ({n})";
            _byName[name] = d;
        }
        AudioSetup.Current.SetHardware(_byName.Select(d => new AudioDevice(d.Key, Channels(d.Value))).ToArray());
    }

    /// <summary>A WAVEFORMATEX has its channel count in the bytes 2 and 3.</summary>
    static int Channels(DeviceInformation d) => d.Properties.GetValueOrDefault(Format) is byte[] { Length: >= 4 } wave && BitConverter.ToUInt16(wave, 2) is > 0 and var n ? n : 2;

    /// <summary>
    /// Sends a player to the device of an output. A device that is not there, and None, give the Windows default: what is heard follows
    /// from the level.
    /// </summary>
    public static void Send(MediaPlayer player, AudioOutput output)
    {
        var device = _byName.GetValueOrDefault(output.Device.Name);
        if (player.AudioDevice?.Id != device?.Id) player.AudioDevice = device;
    }
}
