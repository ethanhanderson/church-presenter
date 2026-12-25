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
    const int Format = 87, Buffers = 3, WaitableFlag = 64; // B8G8R8A8

    sealed class ReadyHandle : WaitHandle { public ReadyHandle(IntPtr handle) => SafeWaitHandle = new SafeWaitHandle(handle, ownsHandle: true); }

    readonly IDxgiSwapChain2 _native;
    readonly ReadyHandle _ready;
    CanvasSwapChain _chain;
    readonly CanvasDevice _device;

    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>Requires: the window has no other swap chain. A window of 0 makes a chain for a panel; see <see cref="Share"/>. The size is in pixels.</summary>
    /// <param name="clear">For a panel: the picture can have parts that show what is behind the page.</param>
    public WaitableSwapChain(CanvasDevice device, IntPtr window, int width, int height, bool clear = false)
    {
        const int renderTarget = 0x20, flipSequential = 3, flipDiscard = 4, stretch = 0, premultiplied = 1, ignoreAlpha = 3, noWindowChanges = 1, noAltEnter = 2;
        _device = device;
        (Width, Height) = (width, height);
        var access = ComObject<IDxgiAccess>(((IWinRTObject)device).NativeObject.ThisPtr);
        var dxgi = (IDxgiDevice)access.GetInterface(typeof(IDxgiDevice).GUID);
        dxgi.GetAdapter(out var adapter);
        var factory = (IDxgiFactory2)((IDxgiObject)adapter).GetParent(typeof(IDxgiFactory2).GUID);
        var want = new Description { Width = width, Height = height, Format = Format, Samples = 1, Usage = renderTarget, Buffers = Buffers, Scaling = stretch, Effect = window == 0 ? flipSequential : flipDiscard, Alpha = clear ? premultiplied : ignoreAlpha, Flags = WaitableFlag };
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
        _native.SetMaximumFrameLatency(1);
        _ready = new ReadyHandle(_native.GetFrameLatencyWaitableObject());
        _chain = Wrap();
        foreach (var o in new object[] { factory, adapter, dxgi, access }) Marshal.ReleaseComObject(o);
    }

    /// <summary>Waits until the display needs a picture. Returns false when it did not in this time, for example while it sleeps.</summary>
    public bool Wait(int milliseconds) => _ready.WaitOne(milliseconds);

    public CanvasDrawingSession Draw() => _chain.CreateDrawingSession(Microsoft.UI.Colors.Black);

    /// <summary>Shows the picture for this many refreshes of the display, 1 to 4.</summary>
    public void Present(int refreshes) => _chain.Present(refreshes);

    public void Resize(int width, int height)
    {
        // Win2D's own resize would drop the wait. The buffers change only when nothing holds them.
        _chain.Dispose();
        _device.Trim();
        _native.ResizeBuffers(0, width, height, 0, WaitableFlag);
        (Width, Height) = (width, height);
        _chain = Wrap();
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
        _chain.Dispose();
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

    // ---- The native interfaces: only the methods in use have their real form, and each one before them keeps its place ----

    [StructLayout(LayoutKind.Sequential)]
    struct Description { public int Width, Height, Format, Stereo, Samples, Quality, Usage, Buffers, Scaling, Effect, Alpha, Flags; }

    [StructLayout(LayoutKind.Sequential)]
    struct Transform { public float M11, M12, M21, M22, M31, M32; }

    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDxgiAccess { [return: MarshalAs(UnmanagedType.IUnknown)] object GetInterface(in Guid id); }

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
        void Present(); void GetBuffer(); void SetFullscreenState(); void GetFullscreenState(); void GetDesc(); void ResizeBuffers(int count, int width, int height, int format, int flags); void ResizeTarget(); void GetContainingOutput(); void GetFrameStatistics(); void GetLastPresentCount();
        void GetDesc1(); void GetFullscreenDesc(); void GetHwnd(); void GetCoreWindow(); void Present1(); void IsTemporaryMonoSupported(); void GetRestrictToOutput(); void SetBackgroundColor(); void GetBackgroundColor(); void SetRotation(); void GetRotation();
        void SetSourceSize(); void GetSourceSize(); void SetMaximumFrameLatency(int frames); void GetMaximumFrameLatency();
        [PreserveSig] IntPtr GetFrameLatencyWaitableObject();
        void SetMatrixTransform(in Transform matrix);
    }
}
