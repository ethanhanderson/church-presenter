using System.Text.Json.Serialization;
using Windows.Devices.Enumeration;

namespace ChurchPresenter.Data;

public enum VideoSource
{
    /// <summary>A camera or a capture card that Windows shows as a camera.</summary>
    Device,
    /// <summary>A picture that the app makes and that moves. It needs no device, so a layer can be set up without the camera.</summary>
    TestPicture,
}

/// <summary>
/// A live picture from outside the app. It is an item of the media bin, so a layer, a slide action and an object of a slide can show it.
/// Windows opens the device only while something shows the input. The picture has no sound of its own; <see cref="Sound"/> names an audio input that is on with it.
/// </summary>
public sealed class VideoInput : Observable, IBinContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "", _device = "", _deviceName = "", _scale = "Fill";
    bool _foreground;
    int _delay;
    VideoSource _source;
    IReadOnlyList<FilterUse> _filters = [];
    public string Name { get => _name; set => Set(ref _name, value); }
    public VideoSource Source { get => _source; set => Set(ref _source, value); }
    /// <summary>The id that Windows gives the device; empty when only the name is known, as after a move to another computer.</summary>
    public string Device { get => _device; set => Set(ref _device, value); }
    public string DeviceName { get => _deviceName; set => Set(ref _deviceName, value); }
    /// <summary>How the picture sits on the screen: Fill crops it, Fit leaves bars, Stretch changes its shape.</summary>
    public string Scale { get => _scale; set => Set(ref _scale, value); }
    /// <summary>The longest delay in milliseconds. The app keeps each picture until it is due, so a longer one costs graphics memory.</summary>
    public const int MaxDelay = 500;
    /// <summary>Milliseconds that the picture waits, so that it comes with the sound or with a slower camera. A change needs no new player.</summary>
    public int DelayMs { get => _delay; set => Set(ref _delay, value); }
    /// <summary>It takes the words off the screens as it comes on; else it plays under them.</summary>
    public bool Foreground { get => _foreground; set => Set(ref _foreground, value); }
    /// <summary>The name of the audio input that is on while this one shows on a layer; empty for none. A preview does not turn it on.</summary>
    [SkipEmpty] public string Sound { get; set => Set(ref field, value ?? ""); } = "";
    public Guid? FolderId { get; set => Set(ref field, value); }
    public Transition? Transition { get; set => Set(ref field, value); }
    [SkipEmpty] public IReadOnlyList<FilterUse> Filters { get => _filters; set { if (_filters.SequenceEqual(value ?? [])) return; _filters = value?.ToArray() ?? []; Raise(nameof(Filters)); } }

    /// <summary>What it is, for the line under its name.</summary>
    [JsonIgnore] public string Line => Source == VideoSource.TestPicture ? "Test picture" : DeviceName.Length > 0 ? DeviceName : "No camera chosen";
    /// <summary>What a player of it depends on. Another value needs another player.</summary>
    [JsonIgnore] public (VideoSource, string, string) From => (Source, Device, DeviceName);
    public override string ToString() => Name;
}

/// <summary>The video inputs of the open library.</summary>
public static class VideoInputs
{
    public static List<VideoInput> All { get; } = [];
    /// <summary>The input of a new library. No camera is on until the user chooses one.</summary>
    public static List<VideoInput> Samples() => [new() { Name = "Test picture", Source = VideoSource.TestPicture }];
    /// <summary>A name that no other item of the bins has.</summary>
    public static string FreeName(string name, VideoInput? but = null) => Library.FreeName(name, MediaBin.Items.Where(i => i.Id != but?.Id).Select(i => i.Name).Concat(All.Where(i => i != but).Select(i => i.Name)));
    public static VideoInput From(VideoDevice device) => new() { Name = FreeName(device.Name), Device = device.Id, DeviceName = device.Name };
}

public sealed record VideoDevice(string Id, string Name) { public override string ToString() => Name; }

/// <summary>The cameras and capture cards that Windows knows. To list them turns none of them on.</summary>
public static class VideoDevices
{
    public static async Task<IReadOnlyList<VideoDevice>> ListAsync() =>
        (await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture).AsTask().ConfigureAwait(false)).Where(d => d.IsEnabled).Select(d => new VideoDevice(d.Id, d.Name)).ToArray();

    /// <summary>The device of an input: the same one, or else the first one with its name, because another socket gives another id.</summary>
    public static VideoDevice? Match(IReadOnlyList<VideoDevice> all, VideoInput input) =>
        all.FirstOrDefault(d => input.Device.Length > 0 && d.Id.Equals(input.Device, StringComparison.OrdinalIgnoreCase))
        ?? (input.DeviceName.Length == 0 ? null : all.FirstOrDefault(d => d.Name.Equals(input.DeviceName, StringComparison.OrdinalIgnoreCase)) ?? all.FirstOrDefault(d => d.Name.Contains(input.DeviceName, StringComparison.OrdinalIgnoreCase)));
}
