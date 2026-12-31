using System.Collections.ObjectModel;

namespace ChurchPresenter.Data;

/// <summary>
/// A place that Windows can play sound on. IsConnected is false for a device that the setup names and that is not there now: Main then
/// plays on the Windows default, and each other output is silent, until the device is there again.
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
/// A place the app's audio comes out: Main (the sound desk), the outputs that the user added (a lobby, a click for the band), Preview
/// (headphones for checking a file without the room hearing it), and SDI and NDI (audio embedded in the video outputs).
/// Ensures: routes only name channels that exist in the app and on the device.
/// </summary>
public sealed class AudioOutput : Observable
{
    /// <summary>Set first in the initializer: the device setter trims routes against the setup.</summary>
    public required AudioSetup Setup { get; init; }
    public required string Key { get; init; }
    public required string Title { get; set { if (Set(ref field, value)) Raise(nameof(Summary)); } }
    public required string Glyph { get; init; }
    /// <summary>The start of the key of an output that the user added. The rest is never used again, so a source cannot get another output by mistake.</summary>
    const string Own = "own-";
    internal static string NewKey() => $"{Own}{Guid.NewGuid().ToString("N")[..8]}";
    public bool IsAdded => Key.StartsWith(Own, StringComparison.Ordinal);
    public bool IsMain => Key == "main";
    public bool IsPreview => Key == "preview";
    /// <summary>A source or an input can choose it. Preview plays only what the operator listens to.</summary>
    public bool TakesSources => IsMain || IsAdded;
    /// <summary>The devices this output can use, and the one it wants when that one is not connected.</summary>
    public required IReadOnlyList<AudioDevice> Devices { get; set => Set(ref field, value); }
    /// <summary>The room hears the speaker's voice later than the video, so audio can wait up to 1500 ms. Speakers far away need another delay.</summary>
    public bool HasDelay => TakesSources;
    /// <summary>SDI and NDI is off until the church turns it on; the others are always on.</summary>
    public bool CanTurnOff => Key == "sdi";

    AudioDevice _device = null!;
    public AudioDevice Device
    {
        get => _device;
        set
        {
            var was = _device;
            if (value is null || !Set(ref _device, value)) return;
            if (was is not null) KeepRoutes(was, Setup.ChannelCount);
            if (was?.Name == value.Name || !BringRoutes()) TrimRoutes();
            Raise(nameof(Summary)); Raise(nameof(DeviceChannels));
        }
    }

    // The routes that this output had on another device or with another number of channels, until the app closes. A short look at another
    // choice must not cost the work of an evening.
    readonly Dictionary<(string Device, int DeviceChannels, int AppChannels), (int App, int Device)[]> _kept = [];
    internal void KeepRoutes(AudioDevice device, int appChannels) { if (_routes.Count > 0) _kept[(device.Name, device.Channels, appChannels)] = [.. _routes]; }
    /// <summary>Takes back the routes that it had with this device and this number of channels. Returns false when it had none.</summary>
    internal bool BringRoutes()
    {
        if (!_kept.TryGetValue((Device.Name, DeviceChannels, Setup.ChannelCount), out var had)) return false;
        _routes.Clear();
        _routes.UnionWith(had);
        TrimRoutes();
        RoutesChanged?.Invoke();
        return true;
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
        // Preview had this choice before the app could play on it.
        if (IsPreview && name == "Listen on Main") name = AudioDevice.None.Name;
        if (Devices.FirstOrDefault(d => d.Name == name) is { } known) { Device = known; return; }
        if (CanTurnOff || name.Length == 0) return;
        _device = new(name, Math.Max(2, channels), IsConnected: false);
        Offer(Devices.Where(d => d.IsConnected).ToArray());
        Raise(nameof(Device)); Raise(nameof(Summary)); Raise(nameof(DeviceChannels));
    }

    /// <summary>The operator chooses a device. An output without a route gets the usual ones, or nobody would hear it.</summary>
    public void Choose(AudioDevice device)
    {
        Device = device;
        if (RouteCount == 0 && device.Channels > 0) AutoRoute();
    }

    public int DeviceChannels => Device.Channels;
    /// <summary>The sound has a device to play on. Without its device, only Main plays on the Windows default: a click for the band or a sound in the headphones must not come into the room.</summary>
    public bool HasDevice => Device != AudioDevice.None && (IsMain || Device.IsConnected);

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
            var parts = new List<string> { Device == AudioDevice.None ? IsPreview ? "No device. Choose headphones to listen before the room does" : "No device" : Device.IsConnected ? Device.Name
                : $"{Device.Name} is not connected, so {(IsMain ? "the Windows default plays" : "it is silent")}" };
            if (IsMuted) parts.Add("muted");
            if (AnyMuted || AnySolo) parts.Add("some channels are muted");
            if (AnyTone) parts.Add("a test tone plays");
            if (DelayMs > 0) parts.Add($"{DelayMs:0} ms delay");
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Routes as (app channel, device channel), both counted from 1.</summary>
    readonly HashSet<(int App, int Device)> _routes = [];
    /// <summary>Both send something to one channel, when they are on the same device.</summary>
    public bool Overlaps(AudioOutput other) => _routes.Any(r => other._routes.Any(o => o.Device == r.Device));
    public bool IsRouted(int app, int device) => _routes.Contains((app, device));
    public int RouteCount => _routes.Count;
    public IEnumerable<(int App, int Device)> Routes => _routes;
    public event Action? RoutesChanged;

    public void SetRoute(int app, int device, bool on)
    {
        if (app < 1 || device < 1 || app > Setup.ChannelCount || device > DeviceChannels) return;
        if (on ? _routes.Add((app, device)) : _routes.Remove((app, device))) RoutesChanged?.Invoke();
    }

    /// <summary>
    /// Channel 1 to device channel 1, 2 to 2, and so on, as far as both go. An added output gets all channels, so it starts again at the
    /// first pair of a smaller device: a source that plays there is heard, on all of its pairs.
    /// </summary>
    public void AutoRoute()
    {
        _routes.Clear();
        _routes.UnionWith(Usual(IsAdded, Setup.ChannelCount, DeviceChannels));
        RoutesChanged?.Invoke();
    }
    internal static IEnumerable<(int App, int Device)> Usual(bool isAdded, int channels, int deviceChannels) =>
        Enumerable.Range(1, deviceChannels == 0 ? 0 : isAdded ? channels : Math.Min(channels, deviceChannels)).Select(i => (i, (i - 1) % deviceChannels + 1));
    /// <summary>The routes are those of <see cref="AutoRoute"/>.</summary>
    public bool IsUsual => DeviceChannels > 0 && _routes.SetEquals(Usual(IsAdded, Setup.ChannelCount, DeviceChannels));
    /// <summary>New channels of the app reach an output that had the usual routes. Main keeps what the user made.</summary>
    internal void Widen(int before)
    {
        if (IsAdded && DeviceChannels > 0 && _routes.SetEquals(Usual(true, before, DeviceChannels))) AutoRoute();
    }

    public void ClearRoutes() { _routes.Clear(); RoutesChanged?.Invoke(); }
    /// <summary>Changes the routes as a step that Undo takes back.</summary>
    public void EditRoutes(string name, Action change)
    {
        var before = _routes.ToArray();
        change();
        var after = _routes.ToArray();
        if (_routes.SetEquals(before)) return;
        void Put((int, int)[] all) { _routes.Clear(); _routes.UnionWith(all); TrimRoutes(); RoutesChanged?.Invoke(); }
        UndoStack.Edit.Record($"{name} of {Title}", () => Put(after), () => Put(before));
    }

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
    public void UnmuteAll() { _mute.Clear(); _deviceMute.Clear(); RoutesChanged?.Invoke(); Raise(nameof(Summary)); }
    public void ClearSolo() { _solo.Clear(); RoutesChanged?.Invoke(); Raise(nameof(Summary)); }

    /// <summary>Ends all test tones, because nobody sees any more that they play.</summary>
    public void StopTones() { if (!AnyTone) return; _tone.Clear(); _deviceTone.Clear(); RoutesChanged?.Invoke(); Raise(nameof(Summary)); }

    void Flip(HashSet<int> set, int ch, bool on) { if (on ? set.Add(ch) : set.Remove(ch)) { RoutesChanged?.Invoke(); Raise(nameof(Summary)); } }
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
    IReadOnlyList<string> _outputs = AudioSetup.OnMain;
    /// <summary>The keys of the outputs that it plays on. A key that no output has stays, so an output that comes back has its sources again.</summary>
    public IReadOnlyList<string> Outputs { get => _outputs; set { if (!_outputs.SequenceEqual(value)) Set(ref _outputs, value.ToArray()); } }
}

/// <summary>
/// The machine's audio setup. It belongs to this computer, not to a scenario, so a scenario load keeps it.
/// Each source plays into its pair of app channels, on the outputs that it names, and the routes of each output send them to the channels
/// of its device, with its volume, mute and delay. A recording has what Main plays. SDI and NDI send nothing yet.
/// </summary>
public sealed class AudioSetup : Observable
{
    // Made on first use: a field initializer here would run before the device and channel count arrays below exist.
    static AudioSetup? _current;
    public static AudioSetup Current => _current ??= new();

    public static readonly int[] ChannelCounts = [2, 4, 8, 16];

    /// <summary>What a source plays on when nobody chose something else.</summary>
    internal static readonly string[] OnMain = ["main"];
    /// <summary>The names in libraries from before the app looked for real devices. Nobody chose them.</summary>
    static readonly string[] Samples = ["USB Audio Interface", "Speakers (Realtek)", "Headphones"];

    /// <summary>
    /// The devices that Windows has now. Until the app has looked, there are only the Windows default and None. Ensures: an output
    /// keeps the device that the user chose, also while it is not connected.
    /// </summary>
    public void SetHardware(IReadOnlyList<AudioDevice> connected)
    {
        _connected = connected;
        foreach (var o in Outputs.Where(o => !o.CanTurnOff)) o.Offer(Offers);
        foreach (var o in Outputs.Where(o => !o.Device.IsConnected && Samples.Contains(o.Device.Name)))
        {
            o.Device = o.Devices.First(d => d == (o.IsMain ? AudioDevice.Default : AudioDevice.None));
            o.Devices = o.Devices.Where(d => d.IsConnected).ToArray();
            if (o.RouteCount == 0) o.AutoRoute();
        }
    }

    IReadOnlyList<AudioDevice> _connected = [];
    AudioDevice[] Offers => [AudioDevice.Default, .. _connected, AudioDevice.None];
    /// <summary>The devices that are there now.</summary>
    public IReadOnlyList<AudioDevice> Connected => _connected;

    /// <summary>Raised when something changed that a player follows: an output, or the source that is off.</summary>
    public event Action? SoundChanged;

    /// <summary>How loud a layer is on an output that it plays on, from 0 to 1.</summary>
    public double LevelOf(string layer, AudioOutput on) => PairOf(layer) < 0 || !On(PlaysOn(layer)).Contains(on) ? 0 : LevelOf(on);
    /// <summary>The keys of the outputs that a layer plays on.</summary>
    public IReadOnlyList<string> PlaysOn(string layer) => _sources.TryGetValue(layer, out var s) ? s.Outputs : _savedPlays.GetValueOrDefault(layer) ?? OnMain;
    /// <summary>The outputs with these keys, Main first. No keys at all is Main, and an empty list is none.</summary>
    public IReadOnlyList<AudioOutput> On(IReadOnlyList<string>? keys) => Outputs.Where(o => o.TakesSources && (keys ?? OnMain).Contains(o.Key)).ToArray();
    /// <summary>The outputs in words: "Main and Lobby".</summary>
    public string NamesOf(IReadOnlyList<string>? keys) => On(keys).Select(o => o.Title).ToArray() switch { [] => "Nowhere", [var one] => one, [.. var most, var last] => $"{string.Join(", ", most)} and {last}" };
    /// <summary>The outputs that a source chose and that send its channels nowhere, so nobody hears it there.</summary>
    public IReadOnlyList<AudioOutput> Deaf(IReadOnlyList<string>? keys, int pair) =>
        On(keys).Where(o => pair >= 0 && o.HasDevice && !o.Routes.Any(r => (r.App - 1) / 2 == Math.Min(pair, PairCount - 1))).ToArray();
    /// <summary>How loud an output is, from 0 to 1.</summary>
    public static double LevelOf(AudioOutput o) => o.RouteCount == 0 ? 0 : ToneLevelOf(o);
    /// <summary>How loud the test tone is on an output. A tone on a channel of the device needs no route.</summary>
    public static double ToneLevelOf(AudioOutput o) => !o.IsOn || o.IsMuted || !o.HasDevice ? 0 : o.Volume / 100;
    /// <summary>The channel pair that a layer plays into, or -1 when it is off.</summary>
    public int PairOf(string layer) => Math.Clamp(_sources.TryGetValue(layer, out var s) ? s.Pair : _savedPairs.GetValueOrDefault(layer), -1, PairCount - 1);

    public ObservableCollection<AudioChannel> Channels { get; } = [];
    public ObservableCollection<AudioOutput> Outputs { get; } = [];
    /// <summary>The channels that Main sends to its device, so the ones that the room can hear. They are the first two while Main sends none.</summary>
    public IReadOnlyList<AudioChannel> RoomChannels =>
        Output("main").Routes.Select(r => r.App).Distinct().Order().ToArray() is { Length: > 0 } heard ? heard.Select(n => Channels[n - 1]).ToArray() : Channels.Take(2).ToArray();
    readonly Dictionary<string, AudioSource> _sources = [];
    // The stored choices of sources that no page asked for yet.
    readonly Dictionary<string, int> _savedPairs = [];
    readonly Dictionary<string, IReadOnlyList<string>> _savedPlays = [];

    /// <summary>The outputs of each source that does not play on Main alone, by its key.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Plays
    {
        get
        {
            var all = new Dictionary<string, IReadOnlyList<string>>(_savedPlays);
            foreach (var s in _sources.Values) all[s.Key] = s.Outputs;
            return all.Where(p => !p.Value.SequenceEqual(OnMain)).ToDictionary(p => p.Key, p => p.Value);
        }
    }

    /// <summary>Ensures: a source that is not in them plays on Main alone.</summary>
    public void RestorePlays(IReadOnlyDictionary<string, string[]>? plays)
    {
        _savedPlays.Clear();
        foreach (var (key, outputs) in plays ?? new Dictionary<string, string[]>()) _savedPlays[key] = outputs ?? OnMain;
        foreach (var s in _sources.Values) s.Outputs = _savedPlays.GetValueOrDefault(s.Key) ?? OnMain;
    }

    // ---- Outputs of the user ----

    /// <summary>True when the user added an output. Before that nobody has to choose where a source plays.</summary>
    public bool HasMore => Outputs.Any(o => o.IsAdded);
    /// <summary>The operator must see where a source with these outputs plays: there is a choice, or the output that it had is gone.</summary>
    public bool NeedsChoice(IReadOnlyList<string>? keys) => HasMore || On(keys).Count == 0;

    /// <summary>A new output with the usual routes. Nothing plays there until a source chooses it. Its name is free.</summary>
    public AudioOutput Add(string name, AudioDevice device, string? key = null)
    {
        var made = new AudioOutput { Setup = this, Key = key ?? AudioOutput.NewKey(), Title = FreeName(name), Glyph = "\uE7F5", Devices = Offers, Device = device };
        made.AutoRoute();
        Put(made, Outputs.Count(o => o.TakesSources));
        return made;
    }

    /// <summary>Puts an output in the list, also one that was removed. Main stays the first one.</summary>
    public void Put(AudioOutput output, int at)
    {
        if (Outputs.Contains(output)) return;
        output.Offer(Offers);
        Follow(output);
        Outputs.Insert(Math.Clamp(at, 1, Outputs.Count(o => o.TakesSources)), output);
        Raise(nameof(HasMore));
        SoundChanged?.Invoke();
    }

    /// <summary>Takes an output of the user away. What plays only there is silent, and does not come into the room.</summary>
    public void Remove(AudioOutput output)
    {
        if (!output.IsAdded || !Outputs.Remove(output)) return;
        output.PropertyChanged -= OnOutput;
        output.RoutesChanged -= OnRoutes;
        Raise(nameof(HasMore));
        SoundChanged?.Invoke();
    }

    public string FreeName(string name, AudioOutput? but = null) => Library.FreeName(name.Trim().Length > 0 ? name.Trim() : "Output", Outputs.Where(o => o != but).Select(o => o.Title));

    void Follow(AudioOutput output) { output.PropertyChanged += OnOutput; output.RoutesChanged += OnRoutes; }
    void OnOutput(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => SoundChanged?.Invoke();
    void OnRoutes() => SoundChanged?.Invoke();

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
            int before = _count;
            if (!ChannelCounts.Contains(value) || !Set(ref _count, value)) return;
            foreach (var o in Outputs) o.KeepRoutes(o.Device, before);
            while (Channels.Count < value) Channels.Add(new AudioChannel(Channels.Count + 1));
            while (Channels.Count > value) Channels.RemoveAt(Channels.Count - 1);
            foreach (var o in Outputs.Where(o => !o.BringRoutes())) { o.TrimRoutes(); if (value > before) o.Widen(before); }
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
            Devices = (AudioDevice[])[AudioDevice.Default, AudioDevice.None], Device = AudioDevice.None,
        };
        var sdi = new AudioOutput { Setup = this, Key = "sdi", Title = "SDI and NDI", Glyph = "", Devices = (AudioDevice[])[new("Video output 1", 16), new("NDI: ChurchPresenter", 8)], IsOn = false };
        sdi.Device = sdi.Devices[0];
        foreach (var o in new[] { main, preview, sdi }) 
        {
            o.AutoRoute();
            Follow(o);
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
            _sources[key] = s = new AudioSource { Key = key, Name = name, Glyph = glyph, Pair = _savedPairs.TryGetValue(key, out var saved) ? Math.Clamp(saved, -1, PairCount - 1) : pair, Outputs = _savedPlays.GetValueOrDefault(key) ?? OnMain };
            s.PropertyChanged += (_, _) => SoundChanged?.Invoke();
        }
        return s;
    }
}
