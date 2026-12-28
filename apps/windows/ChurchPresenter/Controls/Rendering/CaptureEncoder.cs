using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;
using Windows.Graphics.DirectX;
using WinRT;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>What an encoder makes. The bits are for each second.</summary>
sealed record CaptureFormat(int Width, int Height, int Rate, int VideoBits, bool IsHevc, int SoundBits)
{
    /// <summary>Samples of the sound in a second, on two channels.</summary>
    public const int SoundRate = 48000;
    /// <summary>Seconds between two pictures that a player can start with. The large video services ask for 2.</summary>
    public const int KeyEvery = 2;
}

/// <summary>
/// Turns pictures and sound into an MP4 with the encoders of Windows, on the graphics card when it has one. H.264 goes into a fragmented
/// MP4: it plays up to its last fragment, also when the app or the computer stops in the middle, and it can be sent while it grows. Windows
/// makes no such file with HEVC, so that one can be read only after <see cref="Finish"/>. Requires: one thread, that is not the UI thread;
/// the times only go up. Ensures: a caller never waits for the encoder. When the encoder is too slow, a picture is left out, and the sound
/// stays whole.
/// </summary>
sealed unsafe class CaptureEncoder : IDisposable
{
    /// <summary>Pictures that can wait for the encoder. It keeps some of them to look back.</summary>
    const int Pictures = 12;
    /// <summary>One picture of the pool. The encoder has it while another one than this class holds the sample or its buffer.</summary>
    sealed class Slot(CanvasRenderTarget target) { public readonly CanvasRenderTarget Target = target; public nint Sample, Buffer; }

    readonly CanvasDevice _device;
    readonly CaptureFormat _format;
    readonly List<Slot> _slots = [];
    nint _writer, _manager;
    int _picture, _sound;

    /// <summary>Pictures that the encoder was too slow for.</summary>
    public long Lost { get; private set; }
    /// <summary>The graphics card does the work.</summary>
    public bool IsOnCard { get; private set; }

    /// <param name="to">Takes the file. It must be able to seek. A fragmented MP4 only grows, but for one number near its start at the end.</param>
    /// <exception cref="InputFeed.Problem">This computer cannot make the format.</exception>
    public CaptureEncoder(CanvasDevice device, CaptureFormat format, Stream to)
    {
        (_device, _format) = (device, format);
        Check(MFStartup(0x20070, 0));
        int result = 0;
        // A computer without an encoder on its graphics card uses the one of Windows.
        foreach (bool card in (ReadOnlySpan<bool>)[true, false])
        {
            try { Open(to, card); IsOnCard = card; return; }
            catch (COMException e) { result = e.HResult; Close(); }
        }
        throw new InputFeed.Problem(format.IsHevc ? "this computer cannot make HEVC video. Choose H.264" : $"this computer cannot make the video (0x{result:X8})");
    }

    void Open(Stream to, bool card)
    {
        nint attributes = 0, bytes = 0, picture = 0, raw = 0, sound = 0, pcm = 0, tune = 0;
        // The adapter gives .NET streams the face that Windows writes to.
        var target = to.AsRandomAccessStream();
        nint face = MarshalInspectable<object>.FromManaged(target);
        try
        {
            Check(MFCreateMFByteStreamOnStreamEx(face, &bytes));
            Check(MFCreateAttributes(&attributes, 5));
            Set(attributes, ContainerType, _format.IsHevc ? WholeMp4 : FragmentedMp4);
            Set(attributes, HardwareTransforms, card ? 1u : 0);
            Set(attributes, NoThrottle, 1);
            if (card) { MakeManager(); SetThing(attributes, DeviceManager, _manager); }
            nint writer = 0;
            Check(MFCreateSinkWriterFromURL(0, bytes, attributes, &writer));
            _writer = writer;

            picture = Type(Video, _format.IsHevc ? Hevc : H264);
            Set(picture, AverageBits, (uint)_format.VideoBits);
            Set(picture, Profile, _format.IsHevc ? 1u : 100);
            Set(picture, KeySpacing, (uint)(_format.Rate * CaptureFormat.KeyEvery));
            Set(picture, Range, 2);
            raw = Type(Video, Argb32);
            Set(raw, Range, 1);
            Set(raw, Stride, (uint)(_format.Width * 4));
            foreach (nint t in (ReadOnlySpan<nint>)[picture, raw])
            {
                Set(t, FrameSize, Pair(_format.Width, _format.Height));
                Set(t, FrameRate, Pair(_format.Rate, 1));
                Set(t, PixelShape, Pair(1, 1));
                Set(t, Interlace, 2);
                // The colors of HD television: matrix, primaries and curve of BT.709.
                Set(t, Matrix, 1);
                Set(t, Primaries, 2);
                Set(t, Curve, 5);
            }
            sound = Type(Audio, Aac);
            pcm = Type(Audio, Pcm);
            foreach (nint t in (ReadOnlySpan<nint>)[sound, pcm])
            {
                Set(t, SampleBits, 16);
                Set(t, SampleRate, CaptureFormat.SoundRate);
                Set(t, Channels, 2);
            }
            Set(sound, BytesPerSecond, (uint)_format.SoundBits / 8);
            Set(pcm, BytesPerSecond, CaptureFormat.SoundRate * 4);
            Set(pcm, BlockAlign, 4);
            Check(MFCreateAttributes(&tune, 4));
            // The same number of bits each second, because a stream has no room for more.
            Set(tune, RateControl, 0);
            Set(tune, MeanBits, (uint)_format.VideoBits);
            Set(tune, GroupSize, (uint)(_format.Rate * CaptureFormat.KeyEvery));
            Set(tune, BetweenPictures, 0);

            uint number;
            Check(((delegate* unmanaged<nint, nint, uint*, int>)Method(_writer, 3))(_writer, picture, &number));
            _picture = (int)number;
            Check(((delegate* unmanaged<nint, nint, uint*, int>)Method(_writer, 3))(_writer, sound, &number));
            _sound = (int)number;
            Check(((delegate* unmanaged<nint, int, nint, nint, int>)Method(_writer, 4))(_writer, _picture, raw, tune));
            Check(((delegate* unmanaged<nint, int, nint, nint, int>)Method(_writer, 4))(_writer, _sound, pcm, 0));
            Check(((delegate* unmanaged<nint, int>)Method(_writer, 5))(_writer));
        }
        finally { foreach (nint thing in (ReadOnlySpan<nint>)[attributes, bytes, picture, raw, sound, pcm, tune, face]) Release(thing); }
    }

    /// <summary>Gives the encoder the graphics device of the pictures, so that no picture goes through the memory of the computer.</summary>
    void MakeManager()
    {
        nint access = Query(((IWinRTObject)_device).NativeObject.ThisPtr, Access), d3d = 0, threads = 0;
        try
        {
            fixed (Guid* id = &D3dDevice) Check(((delegate* unmanaged<nint, Guid*, nint*, int>)Method(access, 3))(access, id, &d3d));
            threads = Query(d3d, Multithread);
            ((delegate* unmanaged<nint, int, int>)Method(threads, 5))(threads, 1);
            uint token;
            nint manager = 0;
            Check(MFCreateDXGIDeviceManager(&token, &manager));
            _manager = manager;
            Check(((delegate* unmanaged<nint, nint, uint, int>)Method(_manager, 7))(_manager, d3d, token));
        }
        finally { Release(access); Release(d3d); Release(threads); }
    }

    // ---- What goes in ----

    /// <summary>Paints the next picture and gives it to the encoder. False when the encoder still has all of them.</summary>
    public bool Add(double time, Action<CanvasDrawingSession> paint)
    {
        if (Free() is not { } slot) { Lost++; return false; }
        using (var session = slot.Target.CreateDrawingSession()) paint(session);
        Time(slot.Sample, time, 1.0 / _format.Rate);
        Check(((delegate* unmanaged<nint, int, nint, int>)Method(_writer, 6))(_writer, _picture, slot.Sample));
        return true;
    }

    Slot? Free()
    {
        foreach (var s in _slots) if (Holds(s.Sample) == 1 && Holds(s.Buffer) == 2) return s;
        if (_slots.Count == Pictures) return null;
        var slot = new Slot(new(_device, _format.Width, _format.Height, 96, DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Premultiplied));
        nint access = Query(((IWinRTObject)slot.Target).NativeObject.ThisPtr, Access), texture = 0;
        try
        {
            fixed (Guid* id = &Texture) Check(((delegate* unmanaged<nint, Guid*, nint*, int>)Method(access, 3))(access, id, &texture));
            nint buffer = 0, sample = 0;
            fixed (Guid* id = &Texture) Check(MFCreateDXGISurfaceBuffer(id, texture, 0, 0, &buffer));
            slot.Buffer = buffer;
            Check(((delegate* unmanaged<nint, uint, int>)Method(buffer, 6))(buffer, (uint)(_format.Width * _format.Height * 4)));
            Check(MFCreateSample(&sample));
            slot.Sample = sample;
            Check(((delegate* unmanaged<nint, nint, int>)Method(sample, 42))(sample, buffer));
        }
        finally { Release(access); Release(texture); }
        _slots.Add(slot);
        return slot;
        static int Holds(nint thing) { Marshal.AddRef(thing); return Marshal.Release(thing); }
    }

    /// <summary>Gives the encoder the next samples of the sound, left and right in turn.</summary>
    public void Add(double time, ReadOnlySpan<float> sound)
    {
        nint buffer = 0, sample = 0;
        try
        {
            Check(MFCreateMemoryBuffer((uint)sound.Length * 2, &buffer));
            short* to;
            Check(((delegate* unmanaged<nint, short**, uint*, uint*, int>)Method(buffer, 3))(buffer, &to, null, null));
            for (int i = 0; i < sound.Length; i++) to[i] = (short)Math.Round(Math.Clamp(sound[i], -1, 1) * short.MaxValue);
            Check(((delegate* unmanaged<nint, int>)Method(buffer, 4))(buffer));
            Check(((delegate* unmanaged<nint, uint, int>)Method(buffer, 6))(buffer, (uint)sound.Length * 2));
            Check(MFCreateSample(&sample));
            Check(((delegate* unmanaged<nint, nint, int>)Method(sample, 42))(sample, buffer));
            Time(sample, time, sound.Length / 2 / (double)CaptureFormat.SoundRate);
            Check(((delegate* unmanaged<nint, int, nint, int>)Method(_writer, 6))(_writer, _sound, sample));
        }
        finally { Release(buffer); Release(sample); }
    }

    static void Time(nint sample, double time, double lasts)
    {
        Check(((delegate* unmanaged<nint, long, int>)Method(sample, 36))(sample, (long)Math.Round(time * 1e7)));
        Check(((delegate* unmanaged<nint, long, int>)Method(sample, 38))(sample, (long)Math.Round(lasts * 1e7)));
    }

    /// <summary>Writes what the encoder still has, and the end of the file. Nothing can be added after it.</summary>
    public void Finish() => Check(((delegate* unmanaged<nint, int>)Method(_writer, 11))(_writer));

    public void Dispose()
    {
        Close();
        foreach (var s in _slots) { Release(s.Sample); Release(s.Buffer); s.Target.Dispose(); }
        _slots.Clear();
        _ = MFShutdown();
    }

    void Close() { Release(_writer); Release(_manager); (_writer, _manager) = (0, 0); }

    // ---- Media Foundation ----

    static nint Type(Guid major, Guid sub)
    {
        nint type = 0;
        Check(MFCreateMediaType(&type));
        Set(type, MajorType, major);
        Set(type, SubType, sub);
        return type;
    }

    static ulong Pair(int high, int low) => (ulong)(uint)high << 32 | (uint)low;
    static nint Method(nint thing, int number) => SoundEngine.Method(thing, number);
    static void Set(nint on, Guid key, uint value) => Check(((delegate* unmanaged<nint, Guid*, uint, int>)Method(on, 21))(on, &key, value));
    static void Set(nint on, Guid key, ulong value) => Check(((delegate* unmanaged<nint, Guid*, ulong, int>)Method(on, 22))(on, &key, value));
    static void Set(nint on, Guid key, Guid value) => Check(((delegate* unmanaged<nint, Guid*, Guid*, int>)Method(on, 24))(on, &key, &value));
    static void SetThing(nint on, Guid key, nint thing) => Check(((delegate* unmanaged<nint, Guid*, nint, int>)Method(on, 27))(on, &key, thing));
    static nint Query(nint thing, Guid face) { Check(Marshal.QueryInterface(thing, in face, out nint found)); return found; }
    static void Release(nint thing) { if (thing != 0) Marshal.Release(thing); }
    static void Check(int result) { if (result < 0) throw new COMException($"Media Foundation gives 0x{result:X8}", result); }

    static readonly Guid Access = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), D3dDevice = new("DB6F6DDB-AC77-4E88-8253-819DF9BBF140"),
        Multithread = new("9B7E4E00-342C-4106-A19F-4F2704F689F0"), Texture = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C"),
        ContainerType = new("150FF23F-4ABC-478B-AC4F-E1916FBA1CCA"), FragmentedMp4 = new("9BA876F1-419F-4B77-A1E0-35959D9D4004"), WholeMp4 = new("DC6CD05D-B9D0-40EF-BD35-FA622C1AB28A"),
        HardwareTransforms = new("A634A91C-822B-41B9-A494-4DE4643612B0"), NoThrottle = new("08B845D8-2B74-4AFE-9D53-BE16D2D5AE4F"), DeviceManager = new("EC822DA2-E1E9-4B29-A0D8-563C719F5269"),
        MajorType = new("48EBA18E-F8C9-4687-BF11-0A74C9F96A8F"), SubType = new("F7E34C9A-42E8-4714-B74B-CB29D72C35E5"),
        Video = new("73646976-0000-0010-8000-00AA00389B71"), Audio = new("73647561-0000-0010-8000-00AA00389B71"),
        H264 = new("34363248-0000-0010-8000-00AA00389B71"), Hevc = new("43564548-0000-0010-8000-00AA00389B71"), Argb32 = new("00000015-0000-0010-8000-00AA00389B71"),
        Pcm = new("00000001-0000-0010-8000-00AA00389B71"), Aac = new("00001610-0000-0010-8000-00AA00389B71"),
        AverageBits = new("20332624-FB0D-4D9E-BD0D-CBF6786C102E"), Profile = new("AD76A80B-2D5C-4E0B-B375-64E520137036"), KeySpacing = new("C16EB52B-73A1-476F-8D62-839D6A020652"),
        FrameSize = new("1652C33D-D6B2-4012-B834-72030849A37D"), FrameRate = new("C459A2E8-3D2C-4E44-B132-FEE5156C7BB0"), PixelShape = new("C6376A1E-8D0A-4027-BE45-6D9A0AD39BB6"),
        Interlace = new("E2724BB8-E676-4806-B4B2-A8D6EFB44CCD"), Stride = new("644B4E48-1E02-4516-B0EB-C01CA9D49AC6"),
        Matrix = new("3E23D450-2C75-4D25-A00E-B91670D12327"), Primaries = new("DBFBE4D7-0740-4EE0-8192-850AB0E21935"), Curve = new("5FB0FCE9-BE5C-4935-A811-EC838F8EED93"), Range = new("C21B8EE5-B956-4071-8DAF-325EDF5CAB11"),
        Channels = new("37E48BF5-645E-4C5B-89DE-ADA9E29B696A"), SampleRate = new("5FAEEAE7-0290-4C31-9E8A-C534F68D9DBA"), SampleBits = new("F2DEB57F-40FA-4764-AA33-ED4F2D1FF669"),
        BytesPerSecond = new("1AAB75C8-CFEF-451C-AB95-AC034B8E1731"), BlockAlign = new("322DE230-9EEB-43BD-AB7A-FF412251541D"),
        RateControl = new("1C0608E9-370C-4710-8A58-CB6181C42423"), MeanBits = new("F7222374-2144-4815-B550-A37F8E12EE52"), GroupSize = new("95F31B26-95A4-41AA-9303-246A7FC6EEF1"), BetweenPictures = new("8D390AAC-DC5C-4200-B57F-814D04BABAB2");

    [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(nint* made, uint size);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(nint* made);
    [DllImport("mfplat.dll")] static extern int MFCreateSample(nint* made);
    [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(uint size, nint* made);
    [DllImport("mfplat.dll")] static extern int MFCreateDXGISurfaceBuffer(Guid* face, nint texture, uint sub, int bottomUp, nint* made);
    [DllImport("mfplat.dll")] static extern int MFCreateDXGIDeviceManager(uint* token, nint* made);
    [DllImport("mfplat.dll")] static extern int MFCreateMFByteStreamOnStreamEx(nint stream, nint* made);
    [DllImport("mfreadwrite.dll")] static extern int MFCreateSinkWriterFromURL(nint url, nint stream, nint attributes, nint* made);
}
