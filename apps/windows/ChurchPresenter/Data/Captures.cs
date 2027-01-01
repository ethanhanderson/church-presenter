using System.Text.Json.Serialization;
using Windows.Security.Credentials;

namespace ChurchPresenter.Data;

public enum CaptureTo { File, Stream }

/// <summary>H.264 plays everywhere, and a file is good up to the last second also after a power cut. HEVC gives smaller files, which are good only after a normal stop.</summary>
public enum CaptureCodec { H264, Hevc }

/// <summary>
/// A recording or a stream that a click or a macro can start: a screen, its sound, and where they go. The screen needs no display and can
/// be off. Ensures: the key of a stream is never in the library, in a backup or in the answers to an agent; see <see cref="StreamKeys"/>.
/// </summary>
public sealed class CapturePreset : Observable, IContent
{
    public static readonly int[] Heights = [720, 1080, 1440, 2160], Rates = [24, 25, 30, 50, 60], SoundRates = [96, 128, 160, 192];
    public const double LeastMbit = 1, MostMbit = 80;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "", _screen = "", _input = "", _folder = "", _server = "";
    CaptureTo _to;
    CaptureCodec _codec;
    int _height = 1080, _rate = 30, _soundKbit = 128;
    double _mbit = 6;
    bool _appSound = true;
    public string Name { get => _name; set => Set(ref _name, value); }
    public CaptureTo To { get => _to; set => Set(ref _to, value); }
    /// <summary>The key or the name of a screen. Empty is the first audience screen.</summary>
    public string Screen { get => _screen; set => Set(ref _screen, value); }
    public int Height { get => _height; set => Set(ref _height, value); }
    public int Rate { get => _rate; set => Set(ref _rate, value); }
    /// <summary>Megabits of the picture in a second.</summary>
    public double VideoMbit { get => _mbit; set => Set(ref _mbit, value); }
    public CaptureCodec Codec { get => _codec; set => Set(ref _codec, value); }
    public int SoundKbit { get => _soundKbit; set => Set(ref _soundKbit, value); }
    /// <summary>What the app plays is in it: videos, songs, and the audio inputs that the room hears.</summary>
    public bool AppSound { get => _appSound; set => Set(ref _appSound, value); }
    /// <summary>The name of an audio input that it records directly, also when the room does not hear it. Empty is none.</summary>
    public string Input { get => _input; set => Set(ref _input, value); }
    /// <summary>For a file. Empty is the folder ChurchPresenter in Videos.</summary>
    public string SaveIn { get => _folder; set => Set(ref _folder, value); }
    /// <summary>For a stream: the address without the key.</summary>
    public string Server { get => _server; set => Set(ref _server, value); }

    [JsonIgnore] public bool IsStream => To == CaptureTo.Stream;
    [JsonIgnore] public bool IsHevc => !IsStream && Codec == CaptureCodec.Hevc;
    [JsonIgnore] public string Glyph => IsStream ? "\uEC05" : "\uE7C8";
    [JsonIgnore] public string Place => SaveIn.Length > 0 ? SaveIn : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "ChurchPresenter");
    [JsonIgnore] public string Summary => $"{(IsStream ? "Stream" : "File")} · {SizeName(Height)}, {Rate} pictures a second · {VideoMbit:0.#} Mbit/s";
    /// <summary>What an hour needs on a disk, or sends.</summary>
    [JsonIgnore] public string Hour => $"{(VideoMbit * 1000 + SoundKbit) * 3600 / 8e6:0.0} GB in an hour";
    public static string SizeName(int height) => height == 2160 ? "4K" : $"{height}p";
    public override string ToString() => Name;

    /// <summary>A picture of this shape in this height. A coder takes only even sizes, and H.264 none wider than 4096.</summary>
    public (int Width, int Height) SizeFor(double shape)
    {
        double high = Math.Min(Height, 4096 / shape);
        return ((int)Math.Round(high * shape / 2) * 2, (int)Math.Round(high / 2) * 2);
    }

    /// <summary>Why it cannot start, in words that follow its name, or empty.</summary>
    public string Missing() =>
        Screen.Length > 0 && LiveState.Current.Screens.All(s => s.Key != Screen) ? "needs a screen, because its screen is deleted" :
        !IsStream ? "" : Controls.Rendering.StreamTarget.WhyNot(Server) is { Length: > 0 } why ? $"needs {why}" : StreamKeys.Has(this) ? "" : "needs its stream key";
}

/// <summary>The recordings and streams of the open library.</summary>
public static class Captures
{
    public static List<CapturePreset> All { get; } = [];
    public static CapturePreset? Find(string name) => name.Length == 0 ? null : All.Find(c => c.Name == name) ?? All.Find(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// The keys of the streams. Who has a key can send to the channel, so Windows keeps it, encrypted for this user on this computer. The app writes
/// it in no file, message or log.
/// </summary>
public static class StreamKeys
{
    const string Place = "ChurchPresenter stream";
    const int NotFound = unchecked((int)0x80070490);

    static PasswordCredential? Find(CapturePreset of)
    {
        try { return new PasswordVault().Retrieve(Place, of.Id.ToString()); }
        catch (Exception e) when (e.HResult == NotFound) { return null; }
    }

    public static bool Has(CapturePreset of) => Find(of) is not null;
    public static string Of(CapturePreset of) { if (Find(of) is not { } found) return ""; found.RetrievePassword(); return found.Password; }

    /// <summary>Keeps a key, or removes it when it is empty.</summary>
    public static void Set(CapturePreset of, string key)
    {
        var vault = new PasswordVault();
        if (Find(of) is { } old) vault.Remove(old);
        if (key.Trim().Length > 0) vault.Add(new(Place, of.Id.ToString(), key.Trim()));
    }
}

public enum CaptureState { Starting, On, Stopping, Failed }

/// <summary>One recording or stream that runs, or that failed and nobody has read why. Only <see cref="LiveState"/> changes it.</summary>
public sealed class CaptureRun(CapturePreset preset, CapturePreset settings) : Observable
{
    /// <summary>The item in the library, for its name.</summary>
    public CapturePreset Preset { get; } = preset;
    /// <summary>A copy from the start. A change of the item counts from the next start.</summary>
    public CapturePreset Settings { get; } = settings;
    public CaptureState State { get; internal set; }
    /// <summary>Seconds that are recorded or sent.</summary>
    public double Seconds { get; internal set; }
    /// <summary>What is wrong: why it failed, or what the app tries to repair. Empty when all is well.</summary>
    public string Trouble { get; internal set; } = "";
    /// <summary>The path of the file.</summary>
    public string Place { get; internal set; } = "";
    /// <summary>Pictures that the computer was too slow for.</summary>
    public long Lost { get; internal set; }

    public bool IsRunning => State != CaptureState.Failed;
    /// <summary>It failed before anything was recorded or sent.</summary>
    public bool NeverStarted => State == CaptureState.Failed && Seconds == 0;
    public string Time => TimeSpan.FromSeconds(Seconds) is var t && t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
    /// <summary>For a line under its name.</summary>
    public string Line => State switch
    {
        CaptureState.Starting => Settings.IsStream ? $"Connects…{(Trouble.Length > 0 ? $" · {Trouble}" : "")}" : "Starts…",
        CaptureState.Stopping => "Finishes…",
        CaptureState.Failed => $"{(NeverStarted ? "Did not start" : "Stopped")}: {Trouble}",
        _ => $"{(Settings.IsStream ? "Live" : "Recording")} · {Time}{(Trouble.Length > 0 ? $" · {Trouble}" : "")}",
    };
    internal void Said() { Raise(nameof(State)); Raise(nameof(Line)); Raise(nameof(Time)); Raise(nameof(Trouble)); }
}
