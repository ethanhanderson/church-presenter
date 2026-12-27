using System.Diagnostics;
using System.Runtime.InteropServices;
using ChurchPresenter.Data;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// The samples of a microphone, a line in or a capture card, through WASAPI in shared mode, so other apps can use the device too. The device
/// is on from here until Dispose. It never records what the computer plays.
/// </summary>
sealed unsafe class MicrophoneFeed : ILiveSource
{
    /// <summary>The user or Windows refused the microphone. To ask again and again does not help.</summary>
    public const string Refused = "Windows does not let ChurchPresenter use the microphone. Turn it on in Windows Settings, Privacy & security, Microphone";

    /// <summary>100 ns units: Windows keeps this much sound while the thread of the app is late.</summary>
    const long Buffer = 2_000_000;

    nint _device, _client, _capture;
    readonly int _all, _first;
    float[] _packet = [];

    public int Rate { get; }
    public int Channels { get; }

    public MicrophoneFeed(AudioInput input) : this(DeviceOf(input), input) { }

    static SoundInputDevice DeviceOf(AudioInput input) =>
        input.Device.Length == 0 && input.DeviceName.Length == 0 ? throw new InputFeed.Problem("no device is chosen")
        : SoundInputDevices.Match(SoundInputDevices.ListAsync().GetAwaiter().GetResult(), input) ?? throw new InputFeed.Problem($"{input.DeviceName} is not connected");

    internal MicrophoneFeed(SoundInputDevice device, AudioInput input)
    {
        nint format = 0;
        try
        {
            _device = Endpoint(device.Id);
            nint made = 0;
            fixed (Guid* id = &AudioClient) Check(((delegate* unmanaged<nint, Guid*, uint, nint, nint*, int>)SoundEngine.Method(_device, 3))(_device, id, 23, 0, &made));
            _client = made;
            Check(((delegate* unmanaged<nint, nint*, int>)SoundEngine.Method(_client, 8))(_client, &format));
            var wave = (Wave*)format;
            if (wave->Bits != 32 || wave->Tag != 3 && !(wave->Tag == 0xFFFE && wave->Kind == Float)) throw new InputFeed.Problem($"{device.Name} sends a format that the app cannot read");
            (Rate, _all) = ((int)wave->Rate, wave->Channels);
            if (input.Channel > _all) throw new InputFeed.Problem($"{device.Name} has only {_all} {(_all == 1 ? "channel" : "channels")}");
            _first = Math.Max(1, input.Channel) - 1;
            Channels = input.Mono || _first + 1 == _all ? 1 : 2;
            Check(((delegate* unmanaged<nint, int, uint, long, long, nint, nint, int>)SoundEngine.Method(_client, 3))(_client, 0, 0, Buffer, 0, format, 0));
            nint capture = 0;
            fixed (Guid* id = &CaptureClient) Check(((delegate* unmanaged<nint, Guid*, nint*, int>)SoundEngine.Method(_client, 14))(_client, id, &capture));
            _capture = capture;
            Check(((delegate* unmanaged<nint, int>)SoundEngine.Method(_client, 10))(_client));
        }
        catch { Dispose(); throw; }
        finally { Marshal.FreeCoTaskMem(format); }
    }

    /// <summary>The device by the id that Windows lists it with. That id has the one of the sound system between two # signs.</summary>
    internal static string EndpointId(string id) => id.Split('#') is { Length: >= 3 } parts ? parts[2] : id;

    /// <summary>Finds a device and does not turn it on. The caller releases it.</summary>
    internal static nint Endpoint(string id)
    {
        nint all = 0, device = 0;
        fixed (Guid* kind = &Enumerator) fixed (Guid* what = &EnumeratorFace) Check(CoCreateInstance(kind, 0, 23, what, &all));
        try
        {
            fixed (char* name = EndpointId(id)) Check(((delegate* unmanaged<nint, char*, nint*, int>)SoundEngine.Method(all, 5))(all, name, &device));
            return device;
        }
        finally { Marshal.Release(all); }
    }

    public ReadOnlySpan<float> Take(out double end)
    {
        end = 0;
        uint waits = 0;
        Check(((delegate* unmanaged<nint, uint*, int>)SoundEngine.Method(_capture, 5))(_capture, &waits));
        if (waits == 0) return default;
        const uint Silent = 2, NoTime = 4;
        float* data;
        uint count, flags;
        ulong place, time;
        int result = ((delegate* unmanaged<nint, float**, uint*, uint*, ulong*, ulong*, int>)SoundEngine.Method(_capture, 3))(_capture, &data, &count, &flags, &place, &time);
        Check(result);
        // Windows says "empty" with a success code, and then there is nothing to give back.
        if (result != 0 || count == 0) return default;
        if (_packet.Length < count * Channels) _packet = new float[count * Channels];
        var to = _packet.AsSpan(0, (int)count * Channels);
        if ((flags & Silent) != 0) to.Clear();
        else for (int i = 0; i < count; i++) for (int c = 0; c < Channels; c++) to[i * Channels + c] = data[i * _all + _first + c];
        Check(((delegate* unmanaged<nint, uint, int>)SoundEngine.Method(_capture, 4))(_capture, count));
        // Windows gives the time of the first sample, in 100 ns of the clock that the app uses too.
        double now = FrameClock.Now;
        end = (flags & NoTime) != 0 ? now : now - (Stopwatch.GetTimestamp() * (1e7 / Stopwatch.Frequency) - time) / 1e7 + count / (double)Rate;
        return to;
    }

    public void Dispose()
    {
        if (_client != 0) ((delegate* unmanaged<nint, int>)SoundEngine.Method(_client, 11))(_client);
        foreach (nint thing in (ReadOnlySpan<nint>)[_capture, _client, _device]) if (thing != 0) Marshal.Release(thing);
        (_capture, _client, _device) = (0, 0, 0);
    }

    static void Check(int result)
    {
        if (result < 0) throw new InputFeed.Problem((uint)result switch
        {
            0x80070005 => Refused,
            0x88890004 or 0x88890026 or 0x80070490 => "the device went away, or its settings in Windows changed",
            0x8889000A => "another app has the device for itself",
            0x88890010 => "the sound service of Windows does not run",
            _ => $"the device gives the error 0x{result:X8}",
        });
    }

    static readonly Guid Enumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), EnumeratorFace = new("A95664D2-9614-4F35-A746-DE8DB63617E6"),
        AudioClient = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), CaptureClient = new("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), Float = new("00000003-0000-0010-8000-00AA00389B71");

    /// <summary>WAVEFORMATEXTENSIBLE.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Wave { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort Align, Bits, Extra, ValidBits; public uint Mask; public Guid Kind; }

    [DllImport("ole32.dll")] static extern int CoCreateInstance(Guid* kind, nint outer, uint context, Guid* face, nint* made);
}
