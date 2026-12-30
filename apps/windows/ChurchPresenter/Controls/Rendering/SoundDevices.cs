using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;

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
        AudioSetup.Current.SetHardware(_byName.Select(d => new AudioDevice(d.Key, AudioDevice.ChannelsIn(d.Value.Properties.GetValueOrDefault(Format)))).ToArray());
    }

    /// <summary>
    /// The device of an output, by the name that Windows uses inside. Null for the Windows default, for a device that is not there, and for
    /// None: what is heard follows from the level.
    /// </summary>
    public static string? IdOf(AudioOutput output) => _byName.GetValueOrDefault(output.Device.Name)?.Id;

    /// <summary>
    /// Another output that plays on the same channels of the same device, or null. Who listens there also hears this one. The Windows default
    /// counts as the device that it is now.
    /// </summary>
    public static AudioOutput? SharedWith(AudioOutput output)
    {
        if (!output.HasDevice) return null;
        string Real(AudioOutput o) => IdOf(o) ?? MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default) ?? "";
        var here = Real(output);
        return AudioSetup.Current.Outputs.FirstOrDefault(o => o != output && !o.CanTurnOff && o.HasDevice && o.Overlaps(output) && Real(o).Equals(here, StringComparison.OrdinalIgnoreCase));
    }
}
