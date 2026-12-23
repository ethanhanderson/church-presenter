using System.Collections.ObjectModel;

namespace ChurchPresenter.Data;

/// <summary>A Windows sound device the prototype offers. The names and channel counts are dummy data.</summary>
public sealed record AudioDevice(string Name, int Channels)
{
    public override string ToString() => Name;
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
    /// <summary>The devices this output can use. Preview also offers "Listen on Main".</summary>
    public required IReadOnlyList<AudioDevice> Devices { get; init; }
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
            var parts = new List<string> { Device.Name };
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
        if (_routes.RemoveWhere(r => r.App > Setup.ChannelCount || r.Device > DeviceChannels) > 0) RoutesChanged?.Invoke();
    }

    // Mute, solo and tone per app channel are troubleshooting aids, so they are session state like the output mute.
    readonly HashSet<int> _mute = [], _solo = [], _tone = [];
    public bool IsChannelMuted(int ch) => _mute.Contains(ch);
    public bool IsChannelSolo(int ch) => _solo.Contains(ch);
    public bool IsChannelTone(int ch) => _tone.Contains(ch);
    public void SetChannelMuted(int ch, bool on) => Flip(_mute, ch, on);
    public void SetChannelSolo(int ch, bool on) => Flip(_solo, ch, on);
    public void SetChannelTone(int ch, bool on) => Flip(_tone, ch, on);
    public bool AnyMuted => _mute.Count > 0;
    public bool AnySolo => _solo.Count > 0;
    public void UnmuteAll() { _mute.Clear(); RoutesChanged?.Invoke(); }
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
/// The prototype plays no sound: these settings show the controls and keep their values.
/// </summary>
public sealed class AudioSetup : Observable
{
    // Made on first use: a field initializer here would run before the device and channel count arrays below exist.
    static AudioSetup? _current;
    public static AudioSetup Current => _current ??= new();

    public static readonly int[] ChannelCounts = [2, 4, 8, 16];

    static readonly AudioDevice[] Hardware =
    [
        new("Windows default", 2), new("USB Audio Interface", 8), new("Speakers (Realtek)", 2), new("Headphones", 2), new("None", 0),
    ];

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
        var main = new AudioOutput { Setup = this, Key = "main", Title = "Main", Glyph = "", Devices = Hardware, Device = Hardware[1] };
        var preview = new AudioOutput
        {
            Setup = this, Key = "preview", Title = "Preview", Glyph = "",
            Devices = (AudioDevice[])[new AudioDevice("Listen on Main", 0), .. Hardware.Where(d => d.Channels > 0)],
        };
        preview.Device = preview.Devices[0];
        var sdi = new AudioOutput { Setup = this, Key = "sdi", Title = "SDI and NDI", Glyph = "", Devices = (AudioDevice[])[new("Video output 1", 16), new("NDI: ChurchPresenter", 8)], IsOn = false };
        sdi.Device = sdi.Devices[0];
        foreach (var o in new[] { main, preview, sdi }) { o.AutoRoute(); Outputs.Add(o); }
    }

    public AudioOutput Output(string key) => Outputs.First(o => o.Key == key);

    /// <summary>
    /// The audio bin plus each layer that plays video with sound. Layers come and go, so the list is built on demand
    /// and a layer keeps its channel choice while it exists.
    /// </summary>
    public IReadOnlyList<AudioSource> Sources(IEnumerable<Layer> layers)
    {
        var list = new List<AudioSource> { Source("audio", "Audio bin and playlists", "", 0) };
        foreach (var l in layers.Where(l => l.Kind is LayerKind.Media or LayerKind.Slide or LayerKind.Announcements or LayerKind.Video))
            list.Add(Source(l.Key, l.Kind == LayerKind.Slide ? $"{l.Name} layer videos" : $"{l.Name} layer", l.Kind == LayerKind.Video ? l.Glyph : "", 0));
        return list;
    }

    AudioSource Source(string key, string name, string glyph, int pair)
    {
        if (!_sources.TryGetValue(key, out var s))
            _sources[key] = s = new AudioSource { Key = key, Name = name, Glyph = glyph, Pair = _savedPairs.TryGetValue(key, out var saved) ? Math.Clamp(saved, -1, PairCount - 1) : pair };
        return s;
    }
}
