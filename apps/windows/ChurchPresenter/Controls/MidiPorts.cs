using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Windows.Devices.Enumeration;
using Windows.Devices.Midi;

namespace ChurchPresenter.Controls;

/// <summary>
/// The MIDI devices of this computer. It follows the list of Windows and opens only what is chosen in <see cref="Midi"/>. UI thread, but
/// for the events of the watchers and of the ports, which come on threads of Windows.
/// </summary>
static class MidiPorts
{
    /// <summary>The inputs or the outputs.</summary>
    sealed class Side(bool isInput)
    {
        public readonly bool IsInput = isInput;
        /// <summary>The devices by their Windows id.</summary>
        public readonly Dictionary<string, string> Found = [];
        /// <summary>The open ports by the name of the device. An output is read by the thread that ends a key press.</summary>
        public readonly ConcurrentDictionary<string, (string Id, IDisposable Port)> Open = [];
        public readonly HashSet<string> Opening = [];
        public readonly Dictionary<string, string> Problems = [];
        public DeviceWatcher? Watcher;
        public bool IsListed;

        /// <summary>The names, with a number after the second device of one name, because the library keeps the name.</summary>
        public Dictionary<string, string> ByName()
        {
            var names = new Dictionary<string, string>();
            foreach (var (id, given) in Found.OrderBy(f => f.Value, StringComparer.CurrentCulture).ThenBy(f => f.Key, StringComparer.Ordinal))
            {
                var name = given;
                for (int n = 2; names.ContainsKey(name); n++) name = $"{given} ({n})";
                names[name] = id;
            }
            return names;
        }
    }

    static Side[] _sides = [];
    static DispatcherQueue? _queue;
    static readonly ConcurrentQueue<(byte[] Raw, string Device, long At)> _heard = new();
    static int _asked;

    /// <summary>Follows the devices of Windows. To list them opens none.</summary>
    public static void Start()
    {
        if (_queue is not null) return;
        var queue = _queue = DispatcherQueue.GetForCurrentThread();
        _sides = [new(true), new(false)];
        foreach (var side in _sides)
        {
            var watcher = side.Watcher = DeviceInformation.CreateWatcher(side.IsInput ? MidiInPort.GetDeviceSelector() : MidiOutPort.GetDeviceSelector());
            void On(Action change) => queue.TryEnqueue(() => { if (side.Watcher != watcher) return; change(); Follow(); });
            watcher.Added += (_, d) => On(() => side.Found[d.Id] = d.Name);
            watcher.Removed += (_, d) => On(() => side.Found.Remove(d.Id));
            watcher.Updated += (_, _) => { };
            watcher.EnumerationCompleted += (_, _) => On(() => side.IsListed = true);
            watcher.Start();
        }
        Midi.Out = Send;
        Midi.Changed += Follow;
    }

    public static void Stop()
    {
        if (_queue is null) return;
        Midi.Changed -= Follow;
        Midi.Out = null;
        foreach (var side in _sides)
        {
            var watcher = side.Watcher!;
            side.Watcher = null;
            if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
            foreach (var name in side.Open.Keys) Close(side, name);
        }
        (_sides, _queue) = ([], null);
        _heard.Clear();
        Midi.SetHardware(null);
    }

    static bool _following;

    /// <summary>Opens what is chosen and there, closes everything else, and tells <see cref="Midi"/> how it stands.</summary>
    static void Follow()
    {
        if (_following || _sides.Any(s => !s.IsListed)) return;
        _following = true;
        try
        {
            var all = new List<MidiDevice>();
            foreach (var side in _sides)
            {
                var names = side.ByName();
                foreach (var (name, port) in side.Open) if (names.GetValueOrDefault(name) != port.Id || !Midi.IsChosen(name, side.IsInput)) Close(side, name);
                foreach (var (name, id) in names)
                {
                    bool wanted = Midi.IsChosen(name, side.IsInput);
                    if (!wanted) side.Problems.Remove(name);
                    else if (!side.Open.ContainsKey(name) && !side.Problems.ContainsKey(name) && side.Opening.Add(name)) _ = OpenAsync(side, name, id);
                    all.Add(new(name, side.IsInput, side.Open.ContainsKey(name), side.Problems.GetValueOrDefault(name, "")));
                }
                foreach (var name in side.Problems.Keys.Where(n => !names.ContainsKey(n)).ToList()) side.Problems.Remove(name);
            }
            Midi.SetHardware(all);
        }
        finally { _following = false; }
    }

    static async Task OpenAsync(Side side, string name, string id)
    {
        IDisposable? port = null;
        try
        {
            if (!side.IsInput) port = await MidiOutPort.FromIdAsync(id) as IDisposable;
            else if (await MidiInPort.FromIdAsync(id) is { } input)
            {
                port = input;
                input.MessageReceived += (_, e) => Hear(e.Message.RawData.ToArray(), name);
            }
        }
        catch (Exception x) when (x is COMException or UnauthorizedAccessException or FileNotFoundException) { }
        side.Opening.Remove(name);
        // The choice or the device can have changed in the meantime.
        if (side.Watcher is null || side.ByName().GetValueOrDefault(name) != id || !Midi.IsChosen(name, side.IsInput)) { port?.Dispose(); Follow(); return; }
        if (port is null) side.Problems[name] = "Windows did not open it. Another app can have it. Turn it off and on here to try again.";
        else side.Open[name] = (id, port);
        Follow();
    }

    static void Close(Side side, string name)
    {
        if (!side.Open.TryRemove(name, out var port)) return;
        try { port.Port.Dispose(); } catch (COMException) { }
    }

    /// <summary>Takes a message on the thread of the device. A knob can send hundreds in a second, so the UI thread gets them in one go.</summary>
    static void Hear(byte[] raw, string device)
    {
        // A clock and the sign of life of a device come all the time and start nothing.
        if (raw.Length < 2 || raw[0] >= 0xF0) return;
        _heard.Enqueue((raw, device, Environment.TickCount64));
        if (Interlocked.Exchange(ref _asked, 1) == 0 && _queue?.TryEnqueue(DispatcherQueuePriority.High, Bring) != true) _asked = 0;
    }

    static void Bring()
    {
        _asked = 0;
        var all = new List<(byte[] Raw, string Device, long At)>();
        while (_heard.TryDequeue(out var m)) all.Add(m);
        foreach (var m in Midi.Thin(all)) Midi.Take(m.Raw, m.Device, m.At);
    }

    static bool Send(string name, byte[] raw)
    {
        if (_sides.FirstOrDefault(s => !s.IsInput) is not { } side || !side.Open.TryGetValue(name, out var port)) return false;
        // The device can go while the message is on its way.
        try { ((IMidiOutPort)port.Port).SendBuffer(raw.AsBuffer()); return true; }
        catch (Exception x) when (x is COMException or ObjectDisposedException or InvalidOperationException or ArgumentException) { return false; }
    }
}
