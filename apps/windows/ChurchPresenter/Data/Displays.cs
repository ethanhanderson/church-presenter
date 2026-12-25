using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Windows.Graphics;

namespace ChurchPresenter.Data;

/// <summary>
/// A display that is connected and part of the desktop. Id is the device path of the monitor: it stays the same after a restart and
/// after Windows gives the display another number, and it changes when the monitor goes to another connector. Bounds are pixels.
/// </summary>
public sealed record Display(string Id, string Name, int Number, RectInt32 Bounds, bool IsPrimary)
{
    /// <summary>The bits of each color that Windows sends to it now; 0 when Windows does not say.</summary>
    public int Bits { get; init; }
    public string Size => $"{Bounds.Width}×{Bounds.Height}";
    public string Label => $"Display {Number} · {Name} · {Size}";
}

/// <summary>The displays of this computer. Requires: the UI thread.</summary>
public static class Displays
{
    static DisplayAreaWatcher? _watcher;

    public static IReadOnlyList<Display> All { get; private set; } = Array.Empty<Display>();
    public static Display? Find(string id) => All.FirstOrDefault(d => d.Id == id);
    /// <summary>The display with this identity, number or name; an agent can write each of them.</summary>
    public static Display? Match(string text) => Find(text) ?? All.FirstOrDefault(d => d.Number.ToString() == text.Trim()) ?? All.FirstOrDefault(d => d.Name.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The display that has the largest part of this window.</summary>
    public static Display? Of(AppWindow window)
    {
        var area = DisplayArea.GetFromWindowId(window.Id, DisplayAreaFallback.Nearest).OuterBounds;
        return All.FirstOrDefault(d => d.Bounds.X == area.X && d.Bounds.Y == area.Y);
    }

    /// <summary>Reads the displays, and follows every change of them from now on.</summary>
    public static void Start()
    {
        if (_watcher is not null) return;
        Set(Read());
        var queue = App.Queue;
        void Again(DisplayAreaWatcher sender, DisplayArea area) => queue?.TryEnqueue(() => Set(Read()));
        _watcher = DisplayArea.CreateWatcher();
        _watcher.Added += Again;
        _watcher.Removed += Again;
        _watcher.Updated += Again;
        _watcher.Start();
    }

    /// <summary>Takes a list of displays as the ones that are connected. The tests use it to connect and disconnect displays.</summary>
    internal static void Set(IReadOnlyList<Display> now)
    {
        if (All.SequenceEqual(now)) return;
        All = now;
        LiveState.Current.NotifyDisplays();
    }

    // ---- Windows ----

    static List<Display> Read()
    {
        var monitors = Monitors();
        var found = new List<(string Gdi, DisplayArea Area)>();
        var areas = DisplayArea.FindAll();
        // By index: a foreach over this list throws InvalidCastException in C#.
        for (int i = 0; i < areas.Count; i++)
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            GetMonitorInfo(Win32Interop.GetMonitorFromDisplayId(areas[i].DisplayId), ref info);
            found.Add((info.Device ?? "", areas[i]));
        }
        static int NumberIn(string gdi) => int.TryParse(gdi.AsSpan(gdi.LastIndexOf('Y') + 1), out var n) ? n : int.MaxValue;
        // Windows can call three displays 1, 2 and 10. The operator reads 1, 2 and 3.
        return [.. found.OrderBy(f => NumberIn(f.Gdi)).Select((f, i) =>
        {
            var (path, name, bits) = monitors.GetValueOrDefault(f.Gdi, ("", "", 0));
            return new Display(path.Length > 0 ? path : f.Gdi, name.Length > 0 ? name : "Built-in or unknown display", i + 1, f.Area.OuterBounds, f.Area.IsPrimary) { Bits = bits };
        })];
    }

    /// <summary>The device path, the model name and the bits of each color of the monitor behind each GDI device name, such as \\.\DISPLAY2.</summary>
    static Dictionary<string, (string Path, string Name, int Bits)> Monitors()
    {
        var result = new Dictionary<string, (string, string, int)>();
        const uint onlyActive = 2;
        // The displays can change between the two calls, and then the second one says that the space is too small.
        for (int tries = 0; tries < 3; tries++)
        {
            if (GetDisplayConfigBufferSizes(onlyActive, out var pathCount, out var modeCount) != 0) return result;
            var paths = new PathInfo[pathCount];
            var modes = new ModeInfo[modeCount];
            if (QueryDisplayConfig(onlyActive, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0) continue;
            foreach (var p in paths.AsSpan(0, (int)pathCount))
            {
                var source = new SourceName { Header = new() { Type = 1, Size = Marshal.SizeOf<SourceName>(), Adapter = p.SourceAdapter, Id = p.SourceId } };
                var target = new TargetName { Header = new() { Type = 2, Size = Marshal.SizeOf<TargetName>(), Adapter = p.TargetAdapter, Id = p.TargetId } };
                if (DisplayConfigGetDeviceInfo(ref source) != 0 || DisplayConfigGetDeviceInfo(ref target) != 0) continue;
                var color = new ColorInfo { Header = new() { Type = 9, Size = Marshal.SizeOf<ColorInfo>(), Adapter = p.TargetAdapter, Id = p.TargetId } };
                // Two monitors that show the same picture are one display area: the first one names it.
                result.TryAdd(source.Gdi, (target.Path, target.Name, DisplayConfigGetDeviceInfo(ref color) == 0 ? color.Bits : 0));
            }
            return result;
        }
        return result;
    }

    [StructLayout(LayoutKind.Explicit, Size = 72)]
    struct PathInfo
    {
        [FieldOffset(0)] public long SourceAdapter;
        [FieldOffset(8)] public uint SourceId;
        [FieldOffset(20)] public long TargetAdapter;
        [FieldOffset(28)] public uint TargetId;
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)] struct ModeInfo { public uint Type; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Header { public int Type; public int Size; public long Adapter; public uint Id; }

    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    struct SourceName
    {
        public Header Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Gdi;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    struct TargetName
    {
        public Header Header;
        public uint Flags;
        public uint Technology;
        public ushort Maker;
        public ushort Product;
        public uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Path;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct ColorInfo { public Header Header; public uint Flags; public int Encoding, Bits; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo
    {
        public int Size;
        public RectInt32 Monitor;
        public RectInt32 Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] PathInfo[] paths, ref uint modeCount, [Out] ModeInfo[] modes, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SourceName name);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TargetName name);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref ColorInfo info);
}
