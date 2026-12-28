using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;
using Microsoft.Win32.SafeHandles;
using WinRT;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// The pictures of one window or of one XAML panel: Win2D draws them, and Windows shows them one after the other. It says when the
/// display took a picture and needs the next one, which Win2D's own swap chain cannot do. A window has no XAML, so its pictures go to
/// the display by the shortest way, and each display keeps its own speed. Requires: one thread makes, uses and disposes it.
/// </summary>
sealed partial class WaitableSwapChain : IDisposable
{
    const int Format8 = 87, Format10 = 24, Buffers = 3, WaitableFlag = 64; // B8G8R8A8 and R10G10B10A2, both in the colors of a normal display.

    sealed class ReadyHandle : WaitHandle { public ReadyHandle(IntPtr handle) => SafeWaitHandle = new SafeWaitHandle(handle, ownsHandle: true); }

    readonly IDxgiSwapChain2 _native;
    readonly ReadyHandle _ready;
    CanvasSwapChain? _chain;
    TenBits? _ten;
    readonly CanvasDevice _device;

    public int Width { get; private set; }
    public int Height { get; private set; }
    /// <summary>The bits of each color in the pictures: 8 or 10. Windows makes 8 of them for a display that has no more.</summary>
    public int Bits { get; private set; } = 8;

    /// <summary>Requires: the window has no other swap chain. A window of 0 makes a chain for a panel; see <see cref="Share"/>. The size is in pixels.</summary>
    /// <param name="clear">For a panel: the picture can have parts that show what is behind the page.</param>
    public WaitableSwapChain(CanvasDevice device, IntPtr window, int width, int height, bool clear = false)
    {
        const int renderTarget = 0x20, flipSequential = 3, flipDiscard = 4, stretch = 0, premultiplied = 1, ignoreAlpha = 3, noWindowChanges = 1, noAltEnter = 2;
        _device = device;
        (Width, Height) = (width, height);
        var access = ComObject<IDxgiAccess>(((IWinRTObject)device).NativeObject.ThisPtr);
        var native = access.GetPointer(typeof(IDxgiDevice).GUID);
        var dxgi = (IDxgiDevice)Marshal.GetUniqueObjectForIUnknown(native);
        Marshal.Release(native);
        dxgi.GetAdapter(out var adapter);
        var factory = (IDxgiFactory2)((IDxgiObject)adapter).GetParent(typeof(IDxgiFactory2).GUID);
        var want = new Description { Width = width, Height = height, Format = Format8, Samples = 1, Usage = renderTarget, Buffers = Buffers, Scaling = stretch, Effect = window == 0 ? flipSequential : flipDiscard, Alpha = clear ? premultiplied : ignoreAlpha, Flags = WaitableFlag };
        object made;
        if (window == 0)
        {
            factory.CreateSwapChainForComposition(dxgi, ref want, null, out made);
            // When the graphics card has too much to do, the outputs come first.
            dxgi.SetGPUThreadPriority(-7);
        }
        else
        {
            factory.CreateSwapChainForHwnd(dxgi, window, ref want, IntPtr.Zero, null, out made);
            // DXGI must not watch the keys of the window, or Alt+Enter would change the display.
            factory.MakeWindowAssociation(window, noWindowChanges | noAltEnter);
        }
        _native = (IDxgiSwapChain2)made;
        // Windows has room for two pictures that wait. The chain keeps one place for itself, so normally only one waits and a click shows soon.
        _native.SetMaximumFrameLatency(2);
        _ready = new ReadyHandle(_native.GetFrameLatencyWaitableObject());
        _ready.WaitOne(1000);
        _chain = Wrap();
        foreach (var o in new object[] { factory, adapter, dxgi, access }) Marshal.ReleaseComObject(o);
    }

    /// <summary>Two pictures wait for the display and not one, so this one shows one picture later.</summary>
    public bool IsAhead { get; private set; }

    /// <summary>Waits until the display needs a picture. Returns false when it did not in this time, for example while it sleeps.</summary>
    /// <param name="ahead">Have one more picture ready from now on. The thread can then stop for longer, and the display goes on.</param>
    public bool Wait(int milliseconds, bool ahead = false)
    {
        if (ahead && !IsAhead) return IsAhead = true;
        if (!ahead && IsAhead)
        {
            // The display takes one of the two, and nothing replaces it.
            if (!_ready.WaitOne(milliseconds)) return false;
            IsAhead = false;
        }
        return _ready.WaitOne(milliseconds);
    }

    public CanvasDrawingSession Draw() => _chain?.CreateDrawingSession(Microsoft.UI.Colors.Black) ?? _ten!.Draw();

    /// <summary>Shows the picture for this many refreshes of the display, 1 to 4.</summary>
    public void Present(int refreshes)
    {
        if (_chain is not null) { _chain.Present(refreshes); return; }
        using (_device.Lock()) { _ten!.Copy(); _native.Present(refreshes, 0); }
    }

    /// <summary>Gives the pictures another size or depth. Ensures: Bits is 8 when the graphics card cannot do 10.</summary>
    public void Resize(int width, int height, int bits = 8)
    {
        if (bits > 8)
        {
            try { Change(width, height, bits); return; }
            catch (Exception e) when (e is not OutOfMemoryException && !_device.IsDeviceLost(e.HResult)) { App.LogCrash("An output stays at 8 bits", e); }
        }
        Change(width, height, 8);
    }

    void Change(int width, int height, int bits)
    {
        // Win2D's own resize would drop the wait. The buffers change only when nothing holds them.
        _chain?.Dispose();
        _ten?.Dispose();
        (_chain, _ten) = (null, null);
        _device.Trim();
        _native.ResizeBuffers(0, width, height, bits > 8 ? Format10 : Format8, WaitableFlag);
        (Width, Height, Bits) = (width, height, bits);
        if (bits > 8) _ten = new TenBits(_device, _native, width, height); else _chain = Wrap();
    }

    // ---- When the pictures came on the display ----

    /// <summary>What Windows knows about the last picture that it gave to the display.</summary>
    /// <param name="Picture">The number of the picture; the first Present of the chain is 1.</param>
    /// <param name="At">The refresh at which it came, in seconds of the clock of Stopwatch.</param>
    public readonly record struct Shown(uint Picture, double At);

    /// <summary>The number of the last picture that Present gave to Windows.</summary>
    public uint Presented => _native.GetLastPresentCount(out var count) == 0 ? count : 0;

    uint _refresh;
    long _refreshAt;
    double _period;

    /// <summary>
    /// The last picture that came on the display, or null when Windows does not know. It costs a few microseconds and never waits.
    /// Windows gives the time of its newest refresh, and the pictures by their refresh, so the length of a refresh gives the time.
    /// </summary>
    /// <param name="period">Seconds of a refresh, for the first call.</param>
    public Shown? LastShown(double period)
    {
        if (_native.GetFrameStatistics(out var s) != 0 || s.SyncTime == 0) { _refresh = 0; return null; }
        uint steps = s.SyncRefresh - _refresh;
        if (_refresh != 0 && steps is > 0 and < 10_000) _period = (double)(s.SyncTime - _refreshAt) / System.Diagnostics.Stopwatch.Frequency / steps;
        else if (_period == 0) _period = period;
        if (steps != 0) (_refresh, _refreshAt) = (s.SyncRefresh, s.SyncTime);
        return new(s.PresentCount, (double)s.SyncTime / System.Diagnostics.Stopwatch.Frequency - (int)(s.SyncRefresh - s.PresentRefresh) * _period);
    }

    /// <summary>The chain for the panel that shows it. The caller releases the pointer.</summary>
    public IntPtr Share() => Marshal.GetIUnknownForObject(_native);

    /// <summary>Pixels for each unit of the panel. A panel shows one pixel as one unit when nobody says this.</summary>
    public void Scale(double x, double y) => _native.SetMatrixTransform(new() { M11 = (float)(1 / x), M22 = (float)(1 / y) });

    CanvasSwapChain Wrap()
    {
        var win2d = ComObject<ICanvasFactoryNative>(ActivationFactory.Get("Microsoft.Graphics.Canvas.CanvasDevice").ThisPtr);
        var device = Query(((IWinRTObject)_device).NativeObject.ThisPtr, new("A27F0B5D-EC2C-4D4F-948F-0AA1E95E33E6"));
        var native = Marshal.GetIUnknownForObject(_native);
        try
        {
            win2d.GetOrCreate(device, native, 96, out var wrapped);
            try { return MarshalInspectable<CanvasSwapChain>.FromAbi(wrapped); }
            finally { Marshal.Release(wrapped); }
        }
        finally { Marshal.Release(native); Marshal.Release(device); }
    }

    public void Dispose()
    {
        _chain?.Dispose();
        _ten?.Dispose();
        _ready.Dispose();
        // The window can have a new swap chain only when this one is gone, and the garbage collector would take too long.
        Marshal.FinalReleaseComObject(_native);
    }

    static T ComObject<T>(IntPtr from) where T : class
    {
        var p = Query(from, typeof(T).GUID);
        // Unique: a wrapper that another thread made cannot be used here.
        try { return (T)Marshal.GetUniqueObjectForIUnknown(p); } finally { Marshal.Release(p); }
    }

    static IntPtr Query(IntPtr from, Guid id) { Marshal.ThrowExceptionForHR(Marshal.QueryInterface(from, in id, out var p)); return p; }

    /// <summary>
    /// Direct2D, and so Win2D, cannot draw on a buffer with 10 bits. So the picture is drawn with 16 bits, and Direct3D copies it to
    /// the buffer pixel by pixel. Requires: the thread of the chain; Copy also needs the lock of the device, which Direct2D uses too.
    /// </summary>
    sealed unsafe class TenBits : IDisposable
    {
        const string Corners = "float4 main(uint i : SV_VertexID) : SV_Position { return float4(i == 1 ? 3 : -1, i == 2 ? -3 : 1, 0, 1); }";
        const string Same = "Texture2D from; float4 main(float4 at : SV_Position) : SV_Target { return float4(from.Load(int3(at.xy, 0)).rgb, 1); }";

        readonly CanvasDevice _device;
        readonly CanvasRenderTarget _picture;
        nint _context, _from, _to, _vertex, _pixel;

        public TenBits(CanvasDevice device, IDxgiSwapChain2 chain, int width, int height)
        {
            _device = device;
            _picture = new CanvasRenderTarget(device, width, height, 96, Windows.Graphics.DirectX.DirectXPixelFormat.R16G16B16A16UIntNormalized, CanvasAlphaMode.Premultiplied);
            Guid deviceId = new("DB6F6DDB-AC77-4E88-8253-819DF9BBF140"), textureId = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");
            nint d3d = 0, picture = 0, buffer = 0;
            try
            {
                d3d = Native(device, deviceId);
                picture = Native(_picture, textureId);
                buffer = chain.GetBuffer(0, textureId);
                nint made;
                Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Method(d3d, 7))(d3d, picture, null, &made)); // CreateShaderResourceView
                _from = made;
                Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Method(d3d, 9))(d3d, buffer, null, &made)); // CreateRenderTargetView
                _to = made;
                _vertex = Shader(d3d, 12, Corners, "vs_4_0"); // CreateVertexShader
                _pixel = Shader(d3d, 15, Same, "ps_4_0"); // CreatePixelShader
                ((delegate* unmanaged[Stdcall]<nint, nint*, void>)Method(d3d, 40))(d3d, &made); // GetImmediateContext
                _context = made;
            }
            catch { Dispose(); throw; }
            finally { foreach (var p in new[] { d3d, picture, buffer }) if (p != 0) Marshal.Release(p); }
        }

        public CanvasDrawingSession Draw()
        {
            var ds = _picture.CreateDrawingSession();
            ds.Clear(Microsoft.UI.Colors.Black);
            return ds;
        }

        public void Copy()
        {
            nint c = _context, from = _from, to = _to, none = 0;
            var whole = stackalloc float[] { 0, 0, _picture.SizeInPixels.Width, _picture.SizeInPixels.Height, 0, 1 };
            ((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Method(c, 33))(c, 1, &to, 0); // OMSetRenderTargets
            ((delegate* unmanaged[Stdcall]<nint, nint, float*, uint, void>)Method(c, 35))(c, 0, null, uint.MaxValue); // OMSetBlendState
            ((delegate* unmanaged[Stdcall]<nint, nint, void>)Method(c, 43))(c, 0); // RSSetState
            ((delegate* unmanaged[Stdcall]<nint, uint, float*, void>)Method(c, 44))(c, 1, whole); // RSSetViewports
            ((delegate* unmanaged[Stdcall]<nint, nint, void>)Method(c, 17))(c, 0); // IASetInputLayout
            ((delegate* unmanaged[Stdcall]<nint, int, void>)Method(c, 24))(c, 4); // IASetPrimitiveTopology, a list of triangles
            ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Method(c, 11))(c, _vertex, null, 0); // VSSetShader
            ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Method(c, 23))(c, 0, null, 0); // GSSetShader
            ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Method(c, 9))(c, _pixel, null, 0); // PSSetShader
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Method(c, 8))(c, 0, 1, &from); // PSSetShaderResources
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, void>)Method(c, 13))(c, 3, 0); // Draw
            // Direct2D draws on the picture next, so nothing may read it then.
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Method(c, 8))(c, 0, 1, &none);
            ((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Method(c, 33))(c, 0, null, 0);
        }

        /// <summary>Also gives back the buffer: the chain can change its buffers only when nothing holds them.</summary>
        public void Dispose()
        {
            foreach (ref var p in new Span<nint>([_from, _to, _vertex, _pixel])) if (p != 0) Marshal.Release(p);
            if (_context != 0) using (_device.Lock()) { ((delegate* unmanaged[Stdcall]<nint, void>)Method(_context, 111))(_context); Marshal.Release(_context); } // Flush
            (_context, _from, _to, _vertex, _pixel) = (0, 0, 0, 0, 0);
            _picture.Dispose();
        }

        static void* Method(nint o, int number) => (*(void***)o)[number];

        static nint Native(object of, Guid id)
        {
            var access = ComObject<IDxgiAccess>(((IWinRTObject)of).NativeObject.ThisPtr);
            try { return access.GetPointer(id); } finally { Marshal.ReleaseComObject(access); }
        }

        static nint Shader(nint d3d, int create, string code, string kind)
        {
            var text = System.Text.Encoding.ASCII.GetBytes(code);
            Marshal.ThrowExceptionForHR(D3DCompile(text, text.Length, null, 0, 0, "main", kind, 0, 0, out var made, out var messages));
            if (messages != 0) Marshal.Release(messages);
            try
            {
                nint shader;
                var bytes = ((delegate* unmanaged[Stdcall]<nint, void*>)Method(made, 3))(made);
                var size = ((delegate* unmanaged[Stdcall]<nint, nuint>)Method(made, 4))(made);
                Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, void*, nuint, nint, nint*, int>)Method(d3d, create))(d3d, bytes, size, 0, &shader));
                return shader;
            }
            finally { Marshal.Release(made); }
        }

        [DllImport("d3dcompiler_47.dll")]
        static extern int D3DCompile(byte[] source, nint length, [MarshalAs(UnmanagedType.LPStr)] string? name, nint defines, nint include, [MarshalAs(UnmanagedType.LPStr)] string entry, [MarshalAs(UnmanagedType.LPStr)] string kind, uint flags, uint effects, out nint code, out nint messages);
    }

    // ---- The native interfaces: only the methods in use have their real form, and each one before them keeps its place ----

    [StructLayout(LayoutKind.Sequential)]
    struct Description { public int Width, Height, Format, Stereo, Samples, Quality, Usage, Buffers, Scaling, Effect, Alpha, Flags; }

    [StructLayout(LayoutKind.Sequential)]
    struct Statistics { public uint PresentCount, PresentRefresh, SyncRefresh; public long SyncTime, GpuTime; }

    [StructLayout(LayoutKind.Sequential)]
    struct Transform { public float M11, M12, M21, M22, M31, M32; }

    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDxgiAccess { IntPtr GetPointer(in Guid id); }

    [ComImport, Guid("695C440D-04B3-4EDD-BFD9-63E51E9F7202"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICanvasFactoryNative { void GetIids(); void GetRuntimeClassName(); void GetTrustLevel(); void GetOrCreate(IntPtr device, IntPtr resource, float dpi, out IntPtr wrapper); }

    [ComImport, Guid("AEC22FB8-76F3-4639-9BE0-28EB43A67A2E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDxgiObject { void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); [return: MarshalAs(UnmanagedType.IUnknown)] object GetParent(in Guid id); }

    [ComImport, Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDxgiDevice { void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent(); void GetAdapter([MarshalAs(UnmanagedType.IUnknown)] out object adapter); void CreateSurface(); void QueryResourceResidency(); void SetGPUThreadPriority(int priority); }

    [ComImport, Guid("50C83A1C-E072-4C48-87B0-3630FA36A6D0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDxgiFactory2
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        void EnumAdapters(); void MakeWindowAssociation(IntPtr window, int flags); void GetWindowAssociation(); void CreateSwapChain(); void CreateSoftwareAdapter();
        void EnumAdapters1(); void IsCurrent();
        void IsWindowedStereoEnabled();
        void CreateSwapChainForHwnd([MarshalAs(UnmanagedType.IUnknown)] object device, IntPtr window, ref Description want, IntPtr fullScreen, [MarshalAs(UnmanagedType.IUnknown)] object? output, [MarshalAs(UnmanagedType.IUnknown)] out object chain);
        void CreateSwapChainForCoreWindow(); void GetSharedResourceAdapterLuid(); void RegisterStereoStatusWindow(); void RegisterStereoStatusEvent(); void UnregisterStereoStatus();
        void RegisterOcclusionStatusWindow(); void RegisterOcclusionStatusEvent(); void UnregisterOcclusionStatus();
        void CreateSwapChainForComposition([MarshalAs(UnmanagedType.IUnknown)] object device, ref Description want, [MarshalAs(UnmanagedType.IUnknown)] object? output, [MarshalAs(UnmanagedType.IUnknown)] out object chain);
    }

    [ComImport, Guid("A8BE2AC4-199F-4946-B331-79599FB98DE7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDxgiSwapChain2
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent(); void GetDevice();
        void Present(int refreshes, int flags); IntPtr GetBuffer(int number, in Guid id); void SetFullscreenState(); void GetFullscreenState(); void GetDesc(); void ResizeBuffers(int count, int width, int height, int format, int flags); void ResizeTarget(); void GetContainingOutput(); [PreserveSig] int GetFrameStatistics(out Statistics now); [PreserveSig] int GetLastPresentCount(out uint count);
        void GetDesc1(); void GetFullscreenDesc(); void GetHwnd(); void GetCoreWindow(); void Present1(); void IsTemporaryMonoSupported(); void GetRestrictToOutput(); void SetBackgroundColor(); void GetBackgroundColor(); void SetRotation(); void GetRotation();
        void SetSourceSize(); void GetSourceSize(); void SetMaximumFrameLatency(int frames); void GetMaximumFrameLatency();
        [PreserveSig] IntPtr GetFrameLatencyWaitableObject();
        void SetMatrixTransform(in Transform matrix);
    }
}
