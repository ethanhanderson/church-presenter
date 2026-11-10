# Remembers which monitor the operator window was on before a rebuild closes the app,
# then moves that window back after relaunch (REQ-VER-052).
# Dot-source ChurchPresenter.Paths.ps1 before this file.

Set-StrictMode -Version Latest

$script:ChurchPresenterOperatorWindowTitle = 'Church Presenter'
$script:ChurchPresenterOutputWindowTitle = 'Presentation Output'

if (-not ('ChurchPresenterAgent.WindowNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace ChurchPresenterAgent
{
    public sealed class MonitorSnapshot
    {
        public string Device { get; set; }
        public int Left { get; set; }
        public int Top { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public bool Primary { get; set; }
    }

    public sealed class WindowSnapshot
    {
        public long Handle { get; set; }
        public int ProcessId { get; set; }
        public string Title { get; set; }
        public bool Maximized { get; set; }
        public int Left { get; set; }
        public int Top { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public string MonitorDevice { get; set; }
        public int MonitorLeft { get; set; }
        public int MonitorTop { get; set; }
        public int MonitorWidth { get; set; }
        public int MonitorHeight { get; set; }
    }

    public static class WindowNative
    {
        const int MonitorDefaultToNearest = 2;
        const int SwRestore = 9;
        const int SwMaximize = 3;
        const uint SwpNoZOrder = 0x0004;
        const uint SwpShowWindow = 0x0040;
        const uint MonitorInfoPrimary = 1;

        static bool _dpiRequested;

        [DllImport("user32.dll")]
        static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoEx info);

        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        static extern bool EnumWindows(EnumWindowsProc proc, IntPtr data);

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);

        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll")]
        static extern bool IsZoomed(IntPtr hwnd);

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hwnd, int command);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, IntPtr clip, IntPtr data);
        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr data);

        [StructLayout(LayoutKind.Sequential)]
        struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MonitorInfoEx
        {
            public int Size;
            public Rect Monitor;
            public Rect Work;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Device;
        }

        public static void EnsurePerMonitorDpi()
        {
            if (_dpiRequested)
                return;

            _dpiRequested = true;
            // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4.
            // Physical pixels then match the WinUI window. Ignore failure when the host already set awareness.
            SetProcessDpiAwarenessContext(new IntPtr(-4));
        }

        public static List<MonitorSnapshot> GetMonitors()
        {
            EnsurePerMonitorDpi();
            var found = new List<MonitorSnapshot>();
            MonitorEnumProc callback = (hMonitor, hdc, clip, data) =>
            {
                var info = new MonitorInfoEx();
                info.Size = Marshal.SizeOf<MonitorInfoEx>();
                if (!GetMonitorInfo(hMonitor, ref info))
                    return true;

                found.Add(new MonitorSnapshot
                {
                    Device = info.Device ?? string.Empty,
                    Left = info.Monitor.Left,
                    Top = info.Monitor.Top,
                    Width = info.Monitor.Right - info.Monitor.Left,
                    Height = info.Monitor.Bottom - info.Monitor.Top,
                    Primary = (info.Flags & MonitorInfoPrimary) != 0
                });
                return true;
            };

            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
            GC.KeepAlive(callback);
            return found;
        }

        public static WindowSnapshot FindOperatorWindow(int processId, string operatorTitle, string outputTitle)
        {
            EnsurePerMonitorDpi();
            WindowSnapshot best = null;
            int bestArea = -1;
            EnumWindowsProc callback = (hwnd, data) =>
            {
                GetWindowThreadProcessId(hwnd, out uint owner);
                if (owner != (uint)processId || !IsWindowVisible(hwnd))
                    return true;

                var buffer = new StringBuilder(512);
                GetWindowText(hwnd, buffer, buffer.Capacity);
                string title = buffer.ToString();
                if (string.IsNullOrWhiteSpace(title))
                    return true;
                if (string.Equals(title, outputTitle, StringComparison.Ordinal))
                    return true;

                bool titleMatch = string.Equals(title, operatorTitle, StringComparison.Ordinal)
                    || title.StartsWith(operatorTitle + " ", StringComparison.Ordinal)
                    || title.StartsWith(operatorTitle + " -", StringComparison.Ordinal);
                if (!titleMatch)
                    return true;

                if (!GetWindowRect(hwnd, out Rect rect))
                    return true;

                int width = Math.Max(0, rect.Right - rect.Left);
                int height = Math.Max(0, rect.Bottom - rect.Top);
                int area = width * height;
                if (best != null && area <= bestArea)
                    return true;

                IntPtr monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
                var info = new MonitorInfoEx();
                info.Size = Marshal.SizeOf<MonitorInfoEx>();
                if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
                    return true;

                bestArea = area;
                best = new WindowSnapshot
                {
                    Handle = hwnd.ToInt64(),
                    ProcessId = processId,
                    Title = title,
                    Maximized = IsZoomed(hwnd),
                    Left = rect.Left,
                    Top = rect.Top,
                    Width = width,
                    Height = height,
                    MonitorDevice = info.Device ?? string.Empty,
                    MonitorLeft = info.Monitor.Left,
                    MonitorTop = info.Monitor.Top,
                    MonitorWidth = info.Monitor.Right - info.Monitor.Left,
                    MonitorHeight = info.Monitor.Bottom - info.Monitor.Top
                };
                return true;
            };

            EnumWindows(callback, IntPtr.Zero);
            GC.KeepAlive(callback);
            return best;
        }

        public static bool MoveOperatorWindow(
            long handle,
            int monitorLeft,
            int monitorTop,
            int monitorWidth,
            int monitorHeight,
            bool maximize,
            int windowLeft,
            int windowTop,
            int windowWidth,
            int windowHeight)
        {
            EnsurePerMonitorDpi();
            var hwnd = new IntPtr(handle);
            if (hwnd == IntPtr.Zero)
                return false;

            ShowWindow(hwnd, SwRestore);

            int x;
            int y;
            int width;
            int height;
            if (maximize)
            {
                width = Math.Min(960, Math.Max(320, monitorWidth / 2));
                height = Math.Min(640, Math.Max(240, monitorHeight / 2));
                x = monitorLeft + Math.Max(0, (monitorWidth - width) / 2);
                y = monitorTop + Math.Max(0, (monitorHeight - height) / 2);
            }
            else
            {
                width = Math.Max(320, windowWidth);
                height = Math.Max(240, windowHeight);
                x = windowLeft;
                y = windowTop;
                if (x + 80 > monitorLeft + monitorWidth)
                    x = monitorLeft + Math.Max(0, monitorWidth - width);
                if (y + 80 > monitorTop + monitorHeight)
                    y = monitorTop + Math.Max(0, monitorHeight - height);
                if (x < monitorLeft)
                    x = monitorLeft;
                if (y < monitorTop)
                    y = monitorTop;
            }

            bool moved = SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, SwpNoZOrder | SwpShowWindow);
            if (maximize)
                ShowWindow(hwnd, SwMaximize);

            return moved;
        }
    }
}
'@ -Language CSharp
}

function Get-ChurchPresenterWindowPlacementPath {
    return (Join-Path (Ensure-AgentLogsDirectory) 'window-placement.json')
}

function Save-ChurchPresenterOperatorWindowPlacement {
    param(
        [Parameter(Mandatory)]
        [int[]] $ProcessIds
    )

    $placementPath = Get-ChurchPresenterWindowPlacementPath
    $snapshot = $null
    foreach ($processId in $ProcessIds) {
        $snapshot = [ChurchPresenterAgent.WindowNative]::FindOperatorWindow(
            $processId,
            $script:ChurchPresenterOperatorWindowTitle,
            $script:ChurchPresenterOutputWindowTitle)
        if ($snapshot) { break }
    }

    if (-not $snapshot) {
        Write-Host "Operator window was not readable; keeping the previous monitor record."
        return $false
    }

    $payload = [ordered]@{
        version        = 1
        savedUtc       = (Get-Date).ToUniversalTime().ToString('o')
        monitorDevice  = $snapshot.MonitorDevice
        monitorLeft    = $snapshot.MonitorLeft
        monitorTop     = $snapshot.MonitorTop
        monitorWidth   = $snapshot.MonitorWidth
        monitorHeight  = $snapshot.MonitorHeight
        maximized      = [bool]$snapshot.Maximized
        windowLeft     = $snapshot.Left
        windowTop      = $snapshot.Top
        windowWidth    = $snapshot.Width
        windowHeight   = $snapshot.Height
    }

    $payload | ConvertTo-Json -Depth 4 | Set-Content -Path $placementPath -Encoding utf8
    $maximizedLabel = if ($payload.maximized) { 'maximized' } else { 'windowed' }
    Write-Host ("Saved operator window monitor {0} at ({1},{2}) {3}x{4} ({5})." -f `
            $payload.monitorDevice, $payload.monitorLeft, $payload.monitorTop, `
            $payload.monitorWidth, $payload.monitorHeight, $maximizedLabel)
    return $true
}

function Select-ChurchPresenterSavedMonitor {
    param(
        $Monitors,
        $Saved
    )

    $device = [string]$Saved.monitorDevice
    foreach ($monitor in @($Monitors)) {
        if ($monitor.Device -eq $device) {
            return $monitor
        }
    }

    foreach ($monitor in @($Monitors)) {
        if ($monitor.Left -eq [int]$Saved.monitorLeft -and
            $monitor.Top -eq [int]$Saved.monitorTop -and
            $monitor.Width -eq [int]$Saved.monitorWidth -and
            $monitor.Height -eq [int]$Saved.monitorHeight) {
            return $monitor
        }
    }

    $savedCenterX = [int]$Saved.monitorLeft + ([int]$Saved.monitorWidth / 2)
    $savedCenterY = [int]$Saved.monitorTop + ([int]$Saved.monitorHeight / 2)
    $best = $null
    $bestDistance = [double]::MaxValue
    foreach ($monitor in @($Monitors)) {
        $centerX = $monitor.Left + ($monitor.Width / 2)
        $centerY = $monitor.Top + ($monitor.Height / 2)
        $distance = [Math]::Pow($centerX - $savedCenterX, 2) + [Math]::Pow($centerY - $savedCenterY, 2)
        if ($distance -lt $bestDistance) {
            $bestDistance = $distance
            $best = $monitor
        }
    }

    return $best
}

function Restore-ChurchPresenterOperatorWindowPlacement {
    param(
        [Parameter(Mandatory)]
        [int] $ProcessId
    )

    $placementPath = Get-ChurchPresenterWindowPlacementPath
    if (-not (Test-Path -LiteralPath $placementPath)) {
        Write-Host "No saved operator-window monitor; leaving the window where Windows opened it."
        return 'skipped-no-file'
    }

    try {
        $saved = Get-Content -LiteralPath $placementPath -Raw | ConvertFrom-Json
    }
    catch {
        Write-Warning "Could not read '$placementPath'. Leaving the window where Windows opened it."
        return 'failed'
    }

    $monitors = @([ChurchPresenterAgent.WindowNative]::GetMonitors())
    if ($monitors.Count -eq 0) {
        Write-Warning "No monitors were enumerated. Leaving the window where Windows opened it."
        return 'failed'
    }

    $target = Select-ChurchPresenterSavedMonitor -Monitors $monitors -Saved $saved
    if (-not $target) {
        Write-Warning "Saved monitor is not connected. Leaving the window where Windows opened it."
        return 'failed'
    }

    $relativeLeft = [int]$saved.windowLeft - [int]$saved.monitorLeft
    $relativeTop = [int]$saved.windowTop - [int]$saved.monitorTop
    $windowLeft = $target.Left + $relativeLeft
    $windowTop = $target.Top + $relativeTop
    $maximize = $false
    if ($saved.PSObject.Properties['maximized']) {
        $maximize = [bool]$saved.maximized
    }

    for ($attempt = 1; $attempt -le 3; $attempt++) {
        $window = [ChurchPresenterAgent.WindowNative]::FindOperatorWindow(
            $ProcessId,
            $script:ChurchPresenterOperatorWindowTitle,
            $script:ChurchPresenterOutputWindowTitle)
        if (-not $window) {
            if ($attempt -eq 3) {
                Write-Warning "Operator window was not found after launch. Leaving placement unchanged."
                return 'not-ready'
            }

            Start-Sleep -Milliseconds 250
            continue
        }

        if ($window.MonitorDevice -eq $target.Device -and [bool]$window.Maximized -eq $maximize) {
            Write-Host ("Operator window is already on {0} at ({1},{2})." -f $target.Device, $target.Left, $target.Top)
            return 'already'
        }

        $moved = [ChurchPresenterAgent.WindowNative]::MoveOperatorWindow(
            $window.Handle,
            $target.Left,
            $target.Top,
            $target.Width,
            $target.Height,
            $maximize,
            $windowLeft,
            $windowTop,
            [int]$saved.windowWidth,
            [int]$saved.windowHeight)
        if (-not $moved) {
            Write-Warning "Could not move the operator window onto $($target.Device)."
            return 'failed'
        }

        Start-Sleep -Milliseconds 200
        $check = [ChurchPresenterAgent.WindowNative]::FindOperatorWindow(
            $ProcessId,
            $script:ChurchPresenterOperatorWindowTitle,
            $script:ChurchPresenterOutputWindowTitle)
        if ($check -and $check.MonitorDevice -eq $target.Device) {
            $state = if ($maximize) { 'maximized' } else { 'windowed' }
            Write-Host ("Restored operator window to {0} at ({1},{2}) {3}x{4} ({5})." -f `
                    $target.Device, $target.Left, $target.Top, $target.Width, $target.Height, $state)
            return 'restored'
        }
    }

    Write-Warning "Operator window did not stay on $($target.Device) after relaunch."
    return 'failed'
}
