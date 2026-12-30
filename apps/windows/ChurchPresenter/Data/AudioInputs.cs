using System.Text.Json.Serialization;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace ChurchPresenter.Data;

public enum SoundSource
{
    /// <summary>A microphone, a line in, or the sound of a capture card.</summary>
    Device,
    /// <summary>A beep each second that the app makes. It needs no device, so the way to the speakers can be checked without a microphone.</summary>
    TestSound,
}

/// <summary>
/// Live sound from outside the app. It plays into a pair of app channels, as every source does, and the routes of its outputs send it on. Windows
/// opens the device only while the operator has the input on, while a video input that shows has it as its sound, or while its settings
/// page shows the level. Ensures: nothing turns it on by itself, because a microphone near its own speakers can whistle. The app starts
/// with every input off.
/// </summary>
public sealed class AudioInput : Observable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "", _device = "", _deviceName = "";
    SoundSource _source;
    double _volume = 1;
    int _delay, _channel = 1, _pair;
    bool _mono, _on, _muted;
    public string Name { get => _name; set => Set(ref _name, value); }
    public SoundSource Source { get => _source; set => Set(ref _source, value); }
    /// <summary>The id that Windows gives the device; empty when only the name is known, as after a move to another computer.</summary>
    public string Device { get => _device; set => Set(ref _device, value); }
    public string DeviceName { get => _deviceName; set => Set(ref _deviceName, value); }
    /// <summary>The first channel of the device that it takes, from 1. The next one is the right side.</summary>
    public int Channel { get => _channel; set => Set(ref _channel, value); }
    /// <summary>It takes only that one channel, and plays it on both sides. A microphone on a sound card with two sockets needs this.</summary>
    public bool Mono { get => _mono; set => Set(ref _mono, value); }
    /// <summary>From 0 to 1.</summary>
    public double Volume { get => _volume; set => Set(ref _volume, value); }
    /// <summary>The longest delay in milliseconds.</summary>
    public const int MaxDelay = 1500;
    /// <summary>Milliseconds that the sound waits, so that it comes with a slower picture. The delay of the output comes on top.</summary>
    public int DelayMs { get => _delay; set => Set(ref _delay, value); }
    /// <summary>The app channels that it plays into: 0 for channels 1 and 2, 1 for 3 and 4, and -1 for none.</summary>
    public int Pair { get => _pair; set => Set(ref _pair, value); }

    IReadOnlyList<string>? _outputs;
    /// <summary>The keys of the audio outputs that it plays on; null for Main alone.</summary>
    public IReadOnlyList<string>? Outputs { get => _outputs; set => Set(ref _outputs, value is null || value.SequenceEqual(AudioSetup.OnMain) ? null : value); }

    /// <summary>The operator has it on. Only <see cref="LiveState.TurnInput"/> changes it.</summary>
    [JsonIgnore] public bool IsOn { get => _on; internal set => Set(ref _on, value); }
    /// <summary>It is on, and nobody hears it. Only <see cref="LiveState.MuteInput"/> changes it.</summary>
    [JsonIgnore] public bool IsMuted { get => _muted; internal set => Set(ref _muted, value); }

    /// <summary>What it is, for the line under its name.</summary>
    [JsonIgnore] public string Line => Source == SoundSource.TestSound ? "Test sound" : DeviceName.Length > 0 ? DeviceName : "No device chosen";
    /// <summary>What a capture of it depends on. Another value needs another capture.</summary>
    [JsonIgnore] public (SoundSource, string, string, int, bool) From => (Source, Device, DeviceName, Channel, Mono);
    /// <summary>What it is and what is unusual, for its card.</summary>
    [JsonIgnore] public string Summary => string.Join(" · ", new[] { Line, DelayMs > 0 ? $"{DelayMs} ms delay" : "", Pair < 0 ? "plays on no channel" : Outputs is null ? "" : AudioSetup.Current.On(Outputs) is [] ? "plays nowhere" : $"on {AudioSetup.Current.NamesOf(Outputs)}" }.Where(t => t.Length > 0));
    public override string ToString() => Name;
}

/// <summary>The audio inputs of the open library.</summary>
public static class AudioInputs
{
    public static List<AudioInput> All { get; } = [];
    public static AudioInput? Find(string name) => name.Length == 0 ? null : All.Find(i => i.Name == name) ?? All.Find(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    /// <summary>The video inputs that have this one as their sound.</summary>
    public static IReadOnlyList<VideoInput> With(AudioInput input) => VideoInputs.All.Where(v => v.Sound.Length > 0 && Find(v.Sound) == input).ToArray();
    public static AudioInput From(SoundInputDevice device) => new() { Name = Library.FreeName(device.Name, All.Select(i => i.Name)), Device = device.Id, DeviceName = device.Name, Mono = device.Channels == 1 };
}

public sealed record SoundInputDevice(string Id, string Name, int Channels) { public override string ToString() => Name; }

/// <summary>The microphones, line inputs and capture cards that Windows knows. To list them turns none of them on.</summary>
public static class SoundInputDevices
{
    /// <summary>The format that Windows records in from the device.</summary>
    const string Format = "{f19f064d-082c-4e27-bc73-6882a1bb8e4c} 0";

    public static async Task<IReadOnlyList<SoundInputDevice>> ListAsync() =>
        (await DeviceInformation.FindAllAsync(MediaDevice.GetAudioCaptureSelector(), new[] { Format }).AsTask().ConfigureAwait(false)).Where(d => d.IsEnabled)
            .Select(d => new SoundInputDevice(d.Id, d.Name, AudioDevice.ChannelsIn(d.Properties.GetValueOrDefault(Format)))).ToArray();

    /// <summary>The device of an input: the same one, or else the first one with its name, because another socket gives another id.</summary>
    public static SoundInputDevice? Match(IReadOnlyList<SoundInputDevice> all, AudioInput input) =>
        all.FirstOrDefault(d => input.Device.Length > 0 && d.Id.Equals(input.Device, StringComparison.OrdinalIgnoreCase))
        ?? (input.DeviceName.Length == 0 ? null : all.FirstOrDefault(d => d.Name.Equals(input.DeviceName, StringComparison.OrdinalIgnoreCase)) ?? all.FirstOrDefault(d => d.Name.Contains(input.DeviceName, StringComparison.OrdinalIgnoreCase)));
}
