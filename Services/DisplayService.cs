using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using QuickBar.Models;

namespace QuickBar.Services;

public sealed class DisplayService : IDisposable
{
    private readonly object _sync = new();
    private List<DisplayInfo> _cachedDisplays = [];
    private bool _keepAwake;

    public bool IsKeepAwakeEnabled => _keepAwake;
    public event Action<bool>? KeepAwakeChanged;

    public IReadOnlyList<DisplayInfo> GetDisplays(bool forceRefresh = false)
    {
        lock (_sync)
        {
            if (_cachedDisplays.Count > 0 && !forceRefresh)
            {
                return _cachedDisplays.ToList();
            }
        }

        var displays = DiscoverDisplays();
        lock (_sync)
        {
            _cachedDisplays = displays;
            return _cachedDisplays.ToList();
        }
    }

    public Task<IReadOnlyList<DisplayInfo>> GetDisplaysAsync(bool forceRefresh = false)
    {
        return Task.Run(() => GetDisplays(forceRefresh));
    }

    public void SetBrightness(DisplayInfo display, int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        display.Brightness = percent;

        if (display.Backend == BrightnessBackend.WmiInternal)
        {
            SetWmiBrightness(display.WmiInstanceName, (byte)percent);
        }
        else if (display.Backend == BrightnessBackend.DdcCiExternal && display.MonitorHandle != IntPtr.Zero)
        {
            SetDdcCiBrightness(display.MonitorHandle, percent);
        }
    }

    public void AdjustAllBrightness(int delta)
    {
        Task.Run(() =>
        {
            var displays = GetDisplays();
            foreach (var d in displays.Where(x => x.SupportsBrightness))
            {
                int next = Math.Clamp(d.Brightness + delta, 0, 100);
                SetBrightness(d, next);
            }
        });
    }

    public bool ToggleKeepAwake()
    {
        SetKeepAwake(!_keepAwake);
        return _keepAwake;
    }

    public void SetKeepAwake(bool enable)
    {
        _keepAwake = enable;
        if (enable)
        {
            SetThreadExecutionState(ES_CONTINUOUS | ES_DISPLAY_REQUIRED | ES_SYSTEM_REQUIRED);
        }
        else
        {
            SetThreadExecutionState(ES_CONTINUOUS);
        }

        KeepAwakeChanged?.Invoke(_keepAwake);
    }

    public void TurnOffDisplays()
    {
        Task.Run(async () =>
        {
            // Small delay so releasing the mouse click doesn't immediately wake the monitors
            await Task.Delay(450);
            PostMessage(new IntPtr(0xFFFF), WM_SYSCOMMAND, new IntPtr(SC_MONITORPOWER), new IntPtr(2));
        });
    }

    public void OpenNightLightSettings()
    {
        LaunchUri("ms-settings:nightlight");
    }

    public void OpenDisplaySettings()
    {
        LaunchUri("ms-settings:display");
    }

    private static void LaunchUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch { }
    }

    private static List<DisplayInfo> DiscoverDisplays()
    {
        var result = new List<DisplayInfo>();
        var wmiPanels = QueryWmiBrightnessPanels();
        int wmiIndex = 0;

        var monitorHandles = new List<(IntPtr Handle, string DeviceName, bool IsPrimary)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, ref RECT rect, IntPtr data) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(hMon, ref info))
            {
                bool primary = (info.dwFlags & MONITORINFOF_PRIMARY) != 0;
                monitorHandles.Add((hMon, info.szDevice, primary));
            }
            return true;
        }, IntPtr.Zero);

        int idx = 1;
        foreach (var (hMon, deviceName, isPrimary) in monitorHandles)
        {
            string friendlyName = GetFriendlyMonitorName(deviceName) ?? $"Display {idx}";
            if (isPrimary) friendlyName += " (Primary)";

            // Try DDC/CI first for external monitors
            if (TryGetDdcCiBrightness(hMon, out int ddcBrightness, out string? physDesc))
            {
                string label = !string.IsNullOrWhiteSpace(physDesc) && !physDesc.Equals("Generic PnP Monitor", StringComparison.OrdinalIgnoreCase)
                    ? (isPrimary ? $"{physDesc} (Primary)" : physDesc)
                    : friendlyName;

                result.Add(new DisplayInfo
                {
                    Id = deviceName,
                    Name = label,
                    IsPrimary = isPrimary,
                    Backend = BrightnessBackend.DdcCiExternal,
                    Brightness = ddcBrightness,
                    MonitorHandle = hMon
                });
            }
            else if (wmiIndex < wmiPanels.Count)
            {
                var (wmiName, wmiLevel) = wmiPanels[wmiIndex++];
                result.Add(new DisplayInfo
                {
                    Id = deviceName,
                    Name = friendlyName.Contains("Display") ? (isPrimary ? "Built-in Display (Primary)" : "Built-in Display") : friendlyName,
                    IsPrimary = isPrimary,
                    Backend = BrightnessBackend.WmiInternal,
                    Brightness = wmiLevel,
                    MonitorHandle = hMon,
                    WmiInstanceName = wmiName
                });
            }
            else
            {
                result.Add(new DisplayInfo
                {
                    Id = deviceName,
                    Name = friendlyName,
                    IsPrimary = isPrimary,
                    Backend = BrightnessBackend.None,
                    Brightness = 100,
                    MonitorHandle = hMon
                });
            }

            idx++;
        }

        // If WMI had an internal panel not matched above
        if (result.Count == 0 && wmiPanels.Count > 0)
        {
            var (wmiName, wmiLevel) = wmiPanels[0];
            result.Add(new DisplayInfo
            {
                Id = wmiName,
                Name = "Built-in Display",
                IsPrimary = true,
                Backend = BrightnessBackend.WmiInternal,
                Brightness = wmiLevel,
                WmiInstanceName = wmiName
            });
        }

        return result;
    }

    private static List<(string InstanceName, int Brightness)> QueryWmiBrightnessPanels()
    {
        var list = new List<(string, int)>();
        try
        {
            var scope = new ManagementScope(@"\\.\root\WMI");
            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness"));
            foreach (ManagementObject obj in searcher.Get())
            {
                string name = obj["InstanceName"]?.ToString() ?? "";
                int level = Convert.ToInt32(obj["CurrentBrightness"] ?? 50);
                list.Add((name, Math.Clamp(level, 0, 100)));
            }
        }
        catch
        {
            // Desktop PCs without internal laptop panel won't support WmiMonitorBrightness.
        }
        return list;
    }

    private static void SetWmiBrightness(string? instanceName, byte brightness)
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\WMI");
            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM WmiMonitorBrightnessMethods"));
            foreach (ManagementObject obj in searcher.Get())
            {
                if (!string.IsNullOrEmpty(instanceName))
                {
                    string current = obj["InstanceName"]?.ToString() ?? "";
                    if (!string.Equals(current, instanceName, StringComparison.OrdinalIgnoreCase)) continue;
                }
                obj.InvokeMethod("WmiSetBrightness", [1u, brightness]);
                break;
            }
        }
        catch { }
    }

    private static bool TryGetDdcCiBrightness(IntPtr hMonitor, out int percent, out string? description)
    {
        percent = 50;
        description = null;

        try
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
            {
                return false;
            }

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
            {
                return false;
            }

            try
            {
                var pm = monitors[0];
                description = pm.szPhysicalMonitorDescription?.Trim();
                if (GetMonitorBrightness(pm.hPhysicalMonitor, out uint min, out uint current, out uint max) && max > min)
                {
                    percent = (int)Math.Round((current - min) * 100.0 / (max - min));
                    percent = Math.Clamp(percent, 0, 100);
                    return true;
                }
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
        catch { }

        return false;
    }

    private static void SetDdcCiBrightness(IntPtr hMonitor, int percent)
    {
        try
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
            {
                return;
            }

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
            {
                return;
            }

            try
            {
                foreach (var pm in monitors)
                {
                    if (GetMonitorBrightness(pm.hPhysicalMonitor, out uint min, out _, out uint max) && max > min)
                    {
                        uint target = min + (uint)Math.Round(percent / 100.0 * (max - min));
                        SetMonitorBrightness(pm.hPhysicalMonitor, target);
                    }
                    else
                    {
                        SetMonitorBrightness(pm.hPhysicalMonitor, (uint)percent);
                    }
                }
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
        catch { }
    }

    private static string? GetFriendlyMonitorName(string deviceName)
    {
        try
        {
            var dev = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (EnumDisplayDevices(deviceName, 0, ref dev, 0) && !string.IsNullOrWhiteSpace(dev.DeviceString))
            {
                return dev.DeviceString.Trim();
            }
        }
        catch { }
        return null;
    }

    public void Dispose()
    {
        if (_keepAwake)
        {
            SetKeepAwake(false);
        }
    }

    private const uint ES_CONTINUOUS = 0x80000000;
    private const uint ES_SYSTEM_REQUIRED = 0x00000001;
    private const uint ES_DISPLAY_REQUIRED = 0x00000002;
    private const uint WM_SYSCOMMAND = 0x0112;
    private const int SC_MONITORPOWER = 0xF170;
    private const uint MONITORINFOF_PRIMARY = 0x00000001;

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint esFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, [In] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);
}
