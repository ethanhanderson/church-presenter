using System.Collections.ObjectModel;

namespace ChurchPresenter.Data;

/// <summary>
/// A place that Windows can play sound on. IsConnected is false for a device that the setup names and that is not there now: the
/// sound then comes from the Windows default, and goes back when the device is there again.
/// </summary>
public sealed record AudioDevice(string Name, int Channels, bool IsConnected = true)
{
    /// <summary>The device that Windows uses for sound now. It follows the choice in the Windows settings.</summary>
    public static AudioDevice Default { get; } = new("Windows default", 2);
    /// <summary>No sound at all.</summary>
    public static AudioDevice None { get; } = new("None", 0);
    public override string ToString() => IsConnected ? Name : $"{Name} (not connected)";
    /// <summary>The channel count in the format that Windows keeps for a device. A WAVEFORMATEX has it in the bytes 2 and 3.</summary>
    internal static int ChannelsIn(object? format) => format is byte[] { Length: >= 4 } wave && BitConverter.ToUInt16(wave, 2) is > 0 and var n ? n : 2;
}

/// <summary>
/// One of the app's internal audio channels. Sources play into channels; each output sends channels to its device
/// channels. The operator can rename a channel, for example "Click" or "Tracks".
/// </summary>
public sealed class AudioChannel : Observable
{
    public AudioChannel(int number) { Number = number; _name = $"Channel {number}"; }
    public int Number { get; }
    string _name;
    public string Name { get => _name; set => Set(ref _name, value.Trim().Length > 0 ? value.Trim() : $"Channel {Number}"); }
}

/// <summary>
/// A place the app's audio comes out: Main (the sound desk), Preview (headphones for checking a file without the
/// room hearing it), and SDI and NDI (audio embedded in the video outputs).
/// Ensures: routes only name channels that exist in the app and on the device.
/// </summary>
public sealed class AudioOutput : Observable
{
    /// <summary>Set first in the initializer: the device setter trims routes against the setup.</summary>
    public required AudioSetup Setup { get; init; }
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Glyph { get; init; }
    /// <summary>The devices this output can use, and the one it wants when that one is not connected. Preview also offers "Listen on Main".</summary>
    public required IReadOnlyList<AudioDevice> Devices { get; set => Set(ref field, value); }
    /// <summary>Main only: the room hears the speaker's voice later than the video, so audio can wait up to 1500 ms.</summary>
    public bool HasDelay => Key == "main";
    /// <summary>SDI and NDI is off until the church turns it on; Main and Preview are always on.</summary>
    public bool CanTurnOff => Key == "sdi";

    AudioDevice _device = null!;
    public AudioDevice Device
    {
        get => _device;
        set { if (value is not null && Set(ref _device, value)) { TrimRoutes(); Raise(nameof(Summary)); Raise(nameof(DeviceChannels)); } }
    }
    /// <summary>
    /// Offers the devices that are there now. Ensures: the output still wants the device it had, connected or not, with its routes.
    /// </summary>
    internal void Offer(IReadOnlyList<AudioDevice> devices)
    {
        var wanted = devices.FirstOrDefault(d => d.Name == Device.Name) ?? Device with { IsConnected = false };
        Devices = wanted.IsConnected ? devices : (AudioDevice[])[.. devices.Where(d => d != AudioDevice.None), wanted, .. devices.Where(d => d == AudioDevice.None)];
        Device = wanted;
    }

    /// <summary>
    /// Takes the device that a library names. A device that is not there stays the choice of the output, with as many channels as the
    /// library routes to it. A video output is no device of Windows, so it keeps the one it has.
    /// </summary>
    internal void Want(string name, int channels)
    {
        if (Devices.FirstOrDefault(d => d.Name == name) is { } known) { Device = known; return; }
        if (CanTurnOff || name.Length == 0) return;
        _device = new(name, Math.Max(2, channels), IsConnected: false);
        Offer(Devices.Where(d => d.IsConnected).ToArray());
        Raise(nameof(Device)); Raise(nameof(Summary)); Raise(nameof(DeviceChannels));
    }

    /// <summary>"Listen on Main" has no channels of its own: Preview then follows Main's routing.</summary>
    public int DeviceChannels => Device.Channels;
    public bool FollowsMain => Key == "preview" && Device.Channels == 0;

    double _volume = 100;
    public double Volume { get => _volume; set { if (Set(ref _volume, Math.Clamp(Math.Round(value), 0, 100))) Raise(nameof(Summary)); } }
    bool _muted;
    /// <summary>Session state: the app always starts unmuted, so a muted desk feed never surprises the next service.</summary>
    public bool IsMuted { get => _muted; set { if (Set(ref _muted, value)) Raise(nameof(Summary)); } }
    double _delay;
    public double DelayMs { get => _delay; set { if (Set(ref _delay, Math.Clamp(Math.Round(value), 0, 1500))) Raise(nameof(Summary)); } }
    bool _on = true;
    public bool IsOn { get => _on; set { if (Set(ref _on, value)) Raise(nameof(Summary)); } }

    /// <summary>Card description: the device and anything unusual. Volume at 100 and no delay are not worth reading.</summary>
    public string Summary
    {
        get
        {
            // Off shows on the switch beside it, so the description keeps naming the device.
            if (!IsOn) return Device.Name;
            var parts = new List<string> { Device.IsConnected ? Device.Name : $"{Device.Name} is not connected, so the Windows default plays" };
            if (IsMuted) parts.Add("muted");
            if (DelayMs > 0) parts.Add($"{DelayMs:0} ms delay");
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Routes as (app channel, device channel), both counted from 1.</summary>
    readonly HashSet<(int App, int Device)> _routes = [];
    public bool IsRouted(int app, int device) => _routes.Contains((app, device));
    public int RouteCount => _routes.Count;
    public IEnumerable<(int App, int Device)> Routes => _routes;
    public event Action? RoutesChanged;

    public void SetRoute(int app, int device, bool on)
    {
        if (app < 1 || device < 1 || app > Setup.ChannelCount || device > DeviceChannels) return;
        if (on ? _routes.Add((app, device)) : _routes.Remove((app, device))) RoutesChanged?.Invoke();
    }

    /// <summary>Channel 1 to device channel 1, 2 to 2, and so on, as far as both go.</summary>
    public void AutoRoute()
    {
        _routes.Clear();
        for (int i = 1; i <= Math.Min(Setup.ChannelCount, DeviceChannels); i++) _routes.Add((i, i));
        RoutesChanged?.Invoke();
    }

    public void ClearRoutes() { _routes.Clear(); RoutesChanged?.Invoke(); }

    /// <summary>Drops routes to channels that no longer exist after a device or channel count change.</summary>
    public void TrimRoutes()
    {
        // All three, so no short circuit.
        if (_routes.RemoveWhere(r => r.App > Setup.ChannelCount || r.Device > DeviceChannels) + _deviceMute.RemoveWhere(d => d > DeviceChannels) + _deviceTone.RemoveWhere(d => d > DeviceChannels) > 0) RoutesChanged?.Invoke();
    }

    // Mute, solo and tone per app channel are troubleshooting aids, so they are session state like the output mute.
    readonly HashSet<int> _mute = [], _solo = [], _tone = [];
    // The same for the channels of the device: a mute takes one speaker away for all sounds, and a tone finds the cable of a channel without a route.
    readonly HashSet<int> _deviceMute = [], _deviceTone = [];
    public bool IsDeviceMuted(int ch) => _deviceMute.Contains(ch);
    public bool IsDeviceTone(int ch) => _deviceTone.Contains(ch);
    public void SetDeviceMuted(int ch, bool on) => Flip(_deviceMute, ch, on);
    public void SetDeviceTone(int ch, bool on) => Flip(_deviceTone, ch, on);
    public bool IsChannelMuted(int ch) => _mute.Contains(ch);
    public bool IsChannelSolo(int ch) => _solo.Contains(ch);
    public bool IsChannelTone(int ch) => _tone.Contains(ch);
    public void SetChannelMuted(int ch, bool on) => Flip(_mute, ch, on);
    public void SetChannelSolo(int ch, bool on) => Flip(_solo, ch, on);
    public void SetChannelTone(int ch, bool on) => Flip(_tone, ch, on);
    /// <summary>False for a channel with mute, and for one without solo while another one has it.</summary>
    public bool IsHeard(int ch) => !_mute.Contains(ch) && (_solo.Count == 0 || _solo.Contains(ch));
    public bool AnyTone => _tone.Count + _deviceTone.Count > 0;
    public bool AnyMuted => _mute.Count + _deviceMute.Count > 0;
    public bool AnySolo => _solo.Count > 0;
    public void UnmuteAll() { _mute.Clear(); _deviceMute.Clear(); RoutesChanged?.Invoke(); }
    public void ClearSolo() { _solo.Clear(); RoutesChanged?.Invoke(); }

    void Flip(HashSet<int> set, int ch, bool on) { if (on ? set.Add(ch) : set.Remove(ch)) RoutesChanged?.Invoke(); }
}

/// <summary>
/// Something in the show that plays sound: the audio bin and playlists, and every layer that plays video with audio.
/// It plays into a pair of app channels, so a church can send backing tracks and video sound to separate desk faders.
/// </summary>
public sealed class AudioSource : Observable
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    public required string Glyph { get; init; }
    int _pair;
    /// <summary>0 for channels 1–2, 1 for 3–4, and so on. -1 is Off: the cue still plays, and no one hears it.</summary>
    public int Pair { get => _pair; set => Set(ref _pair, value); }
}

/// <summary>
/// The machine's audio setup. It belongs to this computer, not to a scenario, so a scenario load keeps it.
/// Each source plays into its pair of app channels, and the routes of Main send them to the channels of its device, with its volume, mute
/// and delay. Preview, SDI and NDI send nothing yet: only the test sound plays on Preview.
/// </summary>
public sealed class AudioSetup : Observable
{
    // Made on first use: a field initializer here would run before the device and channel count arrays below exist.
    static AudioSetup? _current;
    public static AudioSetup Current => _current ??= new();

    public static readonly int[] ChannelCounts = [2, 4, 8, 16];

    static readonly AudioDevice ListenOnMain = new("Listen on Main", 0);
    /// <summary>The names in libraries from before the app looked for real devices. Nobody chose them.</summary>
    static readonly string[] Samples = ["USB Audio Interface", "Speakers (Realtek)", "Headphones"];

    /// <summary>
    /// The devices that Windows has now. Until the app has looked, there are only the Windows default and None. Ensures: an output
    /// keeps the device that the user chose, also while it is not connected.
    /// </summary>
    public void SetHardware(IReadOnlyList<AudioDevice> connected)
    {
        Output("main").Offer((AudioDevice[])[AudioDevice.Default, .. connected, AudioDevice.None]);
        Output("preview").Offer((AudioDevice[])[ListenOnMain, AudioDevice.Default, .. connected]);
        foreach (var o in Outputs.Where(o => !o.Device.IsConnected && Samples.Contains(o.Device.Name)))
        {
            o.Device = o.Devices.First(d => d.Name == AudioDevice.Default.Name);
            o.Devices = o.Devices.Where(d => d.IsConnected).ToArray();
            if (o.RouteCount == 0) o.AutoRoute();
        }
    }

    /// <summary>Raised when something changed that a player follows: an output, or the source that is off.</summary>
    public event Action? SoundChanged;

    /// <summary>How loud a layer is on Main, from 0 to 1.</summary>
    public double LevelOf(string layer) => PairOf(layer) < 0 ? 0 : LevelOf(Output("main"));
    /// <summary>How loud an output is, from 0 to 1.</summary>
    public static double LevelOf(AudioOutput o) => o.RouteCount == 0 ? 0 : ToneLevelOf(o);
    /// <summary>How loud the test tone is on an output. A tone on a channel of the device needs no route.</summary>
    public static double ToneLevelOf(AudioOutput o) => !o.IsOn || o.IsMuted || o.Device == AudioDevice.None ? 0 : o.Volume / 100;
    /// <summary>The channel pair that a layer plays into, or -1 when it is off.</summary>
    public int PairOf(string layer) => Math.Clamp(_sources.TryGetValue(layer, out var s) ? s.Pair : _savedPairs.GetValueOrDefault(layer), -1, PairCount - 1);

    public ObservableCollection<AudioChannel> Channels { get; } = [];
    public ObservableCollection<AudioOutput> Outputs { get; } = [];
    readonly Dictionary<string, AudioSource> _sources = [];
    // The stored choices of sources that no page asked for yet.
    readonly Dictionary<string, int> _savedPairs = [];

    /// <summary>The channel pair of each source, by its key.</summary>
    public IReadOnlyDictionary<string, int> Pairs
    {
        get
        {
            var all = new Dictionary<string, int>(_savedPairs);
            foreach (var s in _sources.Values) all[s.Key] = s.Pair;
            return all;
        }
    }

    /// <summary>Ensures: the pairs are the saved ones, and a source that is not in them plays into the first pair again.</summary>
    public void RestorePairs(IReadOnlyDictionary<string, int> pairs)
    {
        _savedPairs.Clear();
        foreach (var (key, pair) in pairs) _savedPairs[key] = pair;
        foreach (var s in _sources.Values) s.Pair = Math.Clamp(pairs.GetValueOrDefault(s.Key), -1, PairCount - 1);
    }

    int _count;
    /// <summary>How many internal channels the app mixes. Two is plain stereo; more lets sources reach separate desk channels.</summary>
    public int ChannelCount
    {
        get => _count;
        set
        {
            if (!ChannelCounts.Contains(value) || !Set(ref _count, value)) return;
            while (Channels.Count < value) Channels.Add(new AudioChannel(Channels.Count + 1));
            while (Channels.Count > value) Channels.RemoveAt(Channels.Count - 1);
            foreach (var o in Outputs) o.TrimRoutes();
            foreach (var s in _sources.Values) if (s.Pair >= PairCount) s.Pair = PairCount - 1;
            Raise(nameof(PairNames));
        }
    }

    public int PairCount => Math.Max(1, ChannelCount / 2);
    /// <summary>The choices for a source: Off, then each channel pair by its channel names.</summary>
    public IReadOnlyList<string> PairNames =>
        (string[])["Off", .. Enumerable.Range(0, PairCount).Select(PairName)];

    /// <summary>"Channels 1 and 2" while both have their default names, else the names: "Click and Tracks".</summary>
    string PairName(int i)
    {
        AudioChannel a = Channels[2 * i], b = Channels[2 * i + 1];
        bool plain = a.Name == $"Channel {a.Number}" && b.Name == $"Channel {b.Number}";
        return plain ? $"Channels {a.Number} and {b.Number}" : $"{a.Name} and {b.Name}";
    }

    /// <summary>
    /// Seconds one audio bin song takes to fade into the next, and to fade in at a cue and out at a clear.
    /// The audio panel sets it, as ProPresenter's audio bin does.
    /// </summary>
    double _transition = 2;
    public double TransitionSeconds { get => _transition; set => Set(ref _transition, Math.Clamp(Math.Round(value, 1), 0, 10)); }

    AudioSetup()
    {
        ChannelCount = 4;
        var main = new AudioOutput { Setup = this, Key = "main", Title = "Main", Glyph = "", Devices = (AudioDevice[])[AudioDevice.Default, AudioDevice.None], Device = AudioDevice.Default };
        var preview = new AudioOutput
        {
            Setup = this, Key = "preview", Title = "Preview", Glyph = "",
            Devices = (AudioDevice[])[ListenOnMain, AudioDevice.Default], Device = ListenOnMain,
        };
        var sdi = new AudioOutput { Setup = this, Key = "sdi", Title = "SDI and NDI", Glyph = "", Devices = (AudioDevice[])[new("Video output 1", 16), new("NDI: ChurchPresenter", 8)], IsOn = false };
        sdi.Device = sdi.Devices[0];
        foreach (var o in new[] { main, preview, sdi }) 
        {
            o.AutoRoute();
            o.PropertyChanged += (_, _) => SoundChanged?.Invoke();
            o.RoutesChanged += () => SoundChanged?.Invoke();
            Outputs.Add(o);
        }
    }

    public AudioOutput Output(string key) => Outputs.First(o => o.Key == key);

    /// <summary>
    /// The audio bin plus each layer that plays video with sound. Layers come and go, so the list is built on demand
    /// and a layer keeps its channel choice while it exists.
    /// </summary>
    public IReadOnlyList<AudioSource> Sources(IEnumerable<Layer> layers)
    {
        var list = new List<AudioSource> { Source("audio", "Audio bin and playlists", "", 0) };
        foreach (var l in layers.Where(l => l.Kind is LayerKind.Media or LayerKind.Slide or LayerKind.Video))
            list.Add(Source(l.Key, l.Kind == LayerKind.Slide ? $"{l.Name} layer videos" : $"{l.Name} layer", l.Kind == LayerKind.Video ? l.Glyph : "", 0));
        return list;
    }

    AudioSource Source(string key, string name, string glyph, int pair)
    {
        if (!_sources.TryGetValue(key, out var s))
        {
            _sources[key] = s = new AudioSource { Key = key, Name = name, Glyph = glyph, Pair = _savedPairs.TryGetValue(key, out var saved) ? Math.Clamp(saved, -1, PairCount - 1) : pair };
            s.PropertyChanged += (_, _) => SoundChanged?.Invoke();
        }
        return s;
    }
}
