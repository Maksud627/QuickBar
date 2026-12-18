using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using QuickBar.Models;

namespace QuickBar.Services;

public sealed class SystemMonitorService : IDisposable
{
    private ulong _prevIdleTime;
    private ulong _prevKernelTime;
    private ulong _prevUserTime;
    private bool _hasCpuBaseline;

    private long _prevRxBytes;
    private long _prevTxBytes;
    private DateTime _prevNetSampleUtc;
    private bool _hasNetBaseline;

    // NVML (NVIDIA GPU direct native telemetry - <0.2ms per call)
    private bool _nvmlInitialized;
    private IntPtr _nvmlDevice;
    private string _gpuName = "GPU";

    // Windows PDH fallback for AMD/Intel GPUs
    private IntPtr _pdhQuery;
    private IntPtr _pdhGpuCounter;
    private bool _pdhReady;

    // Windows PDH live Disk Active Time % + Read/Write B/s (matches Task Manager)
    private IntPtr _pdhDiskQuery;
    private IntPtr _pdhDiskIdleCounter;
    private IntPtr _pdhDiskReadCounter;
    private IntPtr _pdhDiskWriteCounter;
    private bool _pdhDiskReady;

    // Cache disk capacity polling (refresh every 10s)
    private DateTime _lastDiskSampleUtc = DateTime.MinValue;
    private double _cachedDiskPct;
    private string _cachedSystemDrive = "C:";
    private double _cachedDiskUsedGb;
    private double _cachedDiskTotalGb;
    private List<DiskDriveMetric> _cachedDrives = [];

    public SystemMonitorService()
    {
        TryInitNvml();
        if (!_nvmlInitialized)
        {
            TryInitPdhGpu();
        }
        TryInitPdhDisk();
    }

    public SystemMetrics Sample()
    {
        double cpu = SampleCpuPercent();
        var (gpuPct, gpuTemp, vramUsed, vramTotal) = SampleGpu();
        var (ramPct, ramUsedGb, ramTotalGb) = SampleMemory();
        var (diskActivePct, diskReadBps, diskWriteBps) = SampleDiskActivity();
        SampleDisksIfDue();
        var (dlBps, ulBps, adapter) = SampleNetwork();

        return new SystemMetrics(
            cpu,
            gpuPct,
            _gpuName,
            gpuTemp,
            vramUsed,
            vramTotal,
            ramPct,
            ramUsedGb,
            ramTotalGb,
            diskActivePct,
            diskReadBps,
            diskWriteBps,
            _cachedDiskPct,
            _cachedSystemDrive,
            _cachedDiskUsedGb,
            _cachedDiskTotalGb,
            _cachedDrives,
            dlBps,
            ulBps,
            adapter);
    }

    private void TryInitNvml()
    {
        try
        {
            if (nvmlInit_v2() != 0) return;

            if (nvmlDeviceGetHandleByIndex_v2(0, out var dev) == 0 && dev != IntPtr.Zero)
            {
                _nvmlDevice = dev;
                _nvmlInitialized = true;

                var nameBuf = new byte[96];
                if (nvmlDeviceGetName(dev, nameBuf, (uint)nameBuf.Length) == 0)
                {
                    int nul = Array.IndexOf(nameBuf, (byte)0);
                    string raw = Encoding.ASCII.GetString(nameBuf, 0, nul >= 0 ? nul : nameBuf.Length).Trim();
                    if (!string.IsNullOrEmpty(raw))
                    {
                        _gpuName = raw;
                    }
                }
            }
            else
            {
                nvmlShutdown();
            }
        }
        catch
        {
            _nvmlInitialized = false;
        }
    }

    private void TryInitPdhGpu()
    {
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _pdhQuery) == 0)
            {
                if (PdhAddEnglishCounter(_pdhQuery, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _pdhGpuCounter) == 0)
                {
                    PdhCollectQueryData(_pdhQuery);
                    _pdhReady = true;
                }
            }
        }
        catch
        {
            _pdhReady = false;
        }
    }

    private (double Percent, int? TempC, double? VramUsedGb, double? VramTotalGb) SampleGpu()
    {
        if (_nvmlInitialized && _nvmlDevice != IntPtr.Zero)
        {
            try
            {
                double pct = 0;
                if (nvmlDeviceGetUtilizationRates(_nvmlDevice, out var util) == 0)
                {
                    pct = Math.Clamp(util.gpu, 0, 100);
                }

                int? temp = null;
                if (nvmlDeviceGetTemperature(_nvmlDevice, 0, out uint tempVal) == 0)
                {
                    temp = (int)tempVal;
                }

                double? vramUsed = null;
                double? vramTotal = null;
                if (nvmlDeviceGetMemoryInfo(_nvmlDevice, out var mem) == 0 && mem.total > 0)
                {
                    const double gb = 1024.0 * 1024.0 * 1024.0;
                    vramUsed = mem.used / gb;
                    vramTotal = mem.total / gb;
                }

                return (pct, temp, vramUsed, vramTotal);
            }
            catch { }
        }

        if (_pdhReady && _pdhQuery != IntPtr.Zero && _pdhGpuCounter != IntPtr.Zero)
        {
            try
            {
                if (PdhCollectQueryData(_pdhQuery) == 0)
                {
                    uint bufSize = 0;
                    uint itemCount = 0;
                    PdhGetFormattedCounterArray(_pdhGpuCounter, PDH_FMT_DOUBLE, ref bufSize, ref itemCount, IntPtr.Zero);
                    if (bufSize > 0 && itemCount > 0)
                    {
                        IntPtr buffer = Marshal.AllocHGlobal((int)bufSize);
                        try
                        {
                            if (PdhGetFormattedCounterArray(_pdhGpuCounter, PDH_FMT_DOUBLE, ref bufSize, ref itemCount, buffer) == 0)
                            {
                                double sum = 0;
                                int structSize = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
                                for (uint i = 0; i < itemCount; i++)
                                {
                                    var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM>(buffer + (int)(i * structSize));
                                    if (item.FmtValue.CStatus == 0 && !double.IsNaN(item.FmtValue.doubleValue))
                                    {
                                        sum += item.FmtValue.doubleValue;
                                    }
                                }
                                return (Math.Clamp(sum, 0, 100), null, null, null);
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(buffer);
                        }
                    }
                }
            }
            catch { }
        }

        return (0, null, null, null);
    }

    private void TryInitPdhDisk()
    {
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _pdhDiskQuery) == 0)
            {
                bool okIdle = PdhAddEnglishCounter(_pdhDiskQuery, @"\PhysicalDisk(_Total)\% Idle Time", IntPtr.Zero, out _pdhDiskIdleCounter) == 0;
                PdhAddEnglishCounter(_pdhDiskQuery, @"\PhysicalDisk(_Total)\Disk Read Bytes/sec", IntPtr.Zero, out _pdhDiskReadCounter);
                PdhAddEnglishCounter(_pdhDiskQuery, @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", IntPtr.Zero, out _pdhDiskWriteCounter);
                if (okIdle)
                {
                    PdhCollectQueryData(_pdhDiskQuery);
                    _pdhDiskReady = true;
                }
            }
        }
        catch
        {
            _pdhDiskReady = false;
        }
    }

    private (double ActivePercent, double ReadBps, double WriteBps) SampleDiskActivity()
    {
        if (!_pdhDiskReady || _pdhDiskQuery == IntPtr.Zero)
        {
            return (0, 0, 0);
        }

        try
        {
            if (PdhCollectQueryData(_pdhDiskQuery) != 0)
            {
                return (0, 0, 0);
            }

            double activePct = 0;
            if (_pdhDiskIdleCounter != IntPtr.Zero &&
                PdhGetFormattedCounterValue(_pdhDiskIdleCounter, PDH_FMT_DOUBLE, out _, out var idleVal) == 0 &&
                idleVal.CStatus == 0 && !double.IsNaN(idleVal.doubleValue))
            {
                activePct = Math.Clamp(100.0 - idleVal.doubleValue, 0, 100);
            }

            double readBps = 0;
            if (_pdhDiskReadCounter != IntPtr.Zero &&
                PdhGetFormattedCounterValue(_pdhDiskReadCounter, PDH_FMT_DOUBLE, out _, out var readVal) == 0 &&
                readVal.CStatus == 0 && !double.IsNaN(readVal.doubleValue))
            {
                readBps = Math.Max(0, readVal.doubleValue);
            }

            double writeBps = 0;
            if (_pdhDiskWriteCounter != IntPtr.Zero &&
                PdhGetFormattedCounterValue(_pdhDiskWriteCounter, PDH_FMT_DOUBLE, out _, out var writeVal) == 0 &&
                writeVal.CStatus == 0 && !double.IsNaN(writeVal.doubleValue))
            {
                writeBps = Math.Max(0, writeVal.doubleValue);
            }

            return (activePct, readBps, writeBps);
        }
        catch
        {
            return (0, 0, 0);
        }
    }

    private void SampleDisksIfDue()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastDiskSampleUtc).TotalSeconds < 4.0 && _cachedDrives.Count > 0)
        {
            return;
        }
        _lastDiskSampleUtc = now;

        const double bytesPerGb = 1024.0 * 1024.0 * 1024.0;
        var drives = new List<DiskDriveMetric>();
        string sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";

        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize <= 0) continue;

                double totalGb = d.TotalSize / bytesPerGb;
                double freeGb = d.AvailableFreeSpace / bytesPerGb;
                double usedGb = Math.Max(0, totalGb - freeGb);
                double pct = Math.Clamp(usedGb / totalGb * 100.0, 0, 100);
                string label = d.Name.TrimEnd('\\');

                drives.Add(new DiskDriveMetric(label, pct, usedGb, totalGb));

                if (string.Equals(d.Name, sysRoot, StringComparison.OrdinalIgnoreCase))
                {
                    _cachedSystemDrive = label;
                    _cachedDiskPct = pct;
                    _cachedDiskUsedGb = usedGb;
                    _cachedDiskTotalGb = totalGb;
                }
            }
        }
        catch { }

        if (drives.Count > 0 && _cachedDiskTotalGb <= 0)
        {
            var first = drives[0];
            _cachedSystemDrive = first.Name;
            _cachedDiskPct = first.UsedPercent;
            _cachedDiskUsedGb = first.UsedGb;
            _cachedDiskTotalGb = first.TotalGb;
        }

        _cachedDrives = drives;
    }

    private double SampleCpuPercent()
    {
        if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
        {
            return 0;
        }

        ulong idle = FileTimeToUInt64(idleFt);
        ulong kernel = FileTimeToUInt64(kernelFt);
        ulong user = FileTimeToUInt64(userFt);

        if (!_hasCpuBaseline)
        {
            _prevIdleTime = idle;
            _prevKernelTime = kernel;
            _prevUserTime = user;
            _hasCpuBaseline = true;
            return 0;
        }

        ulong idleDiff = idle >= _prevIdleTime ? idle - _prevIdleTime : 0;
        ulong kernelDiff = kernel >= _prevKernelTime ? kernel - _prevKernelTime : 0;
        ulong userDiff = user >= _prevUserTime ? user - _prevUserTime : 0;

        _prevIdleTime = idle;
        _prevKernelTime = kernel;
        _prevUserTime = user;

        ulong total = kernelDiff + userDiff;
        if (total == 0) return 0;

        double usage = (double)(total - idleDiff) * 100.0 / total;
        return Math.Clamp(usage, 0, 100);
    }

    private static (double Percent, double UsedGb, double TotalGb) SampleMemory()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
        {
            return (0, 0, 0);
        }

        const double bytesPerGb = 1024.0 * 1024.0 * 1024.0;
        double totalGb = mem.ullTotalPhys / bytesPerGb;
        double availGb = mem.ullAvailPhys / bytesPerGb;
        double usedGb = Math.Max(0, totalGb - availGb);
        double pct = usedGb / totalGb * 100.0;

        return (Math.Clamp(pct, 0, 100), usedGb, totalGb);
    }

    private (double DownloadBps, double UploadBps, string AdapterName) SampleNetwork()
    {
        long totalRx = 0;
        long totalTx = 0;
        string activeAdapter = "No Network";
        long maxTraffic = -1;

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;

                var stats = nic.GetIPStatistics();
                long rx = stats.BytesReceived;
                long tx = stats.BytesSent;
                totalRx += rx;
                totalTx += tx;

                if (rx + tx > maxTraffic)
                {
                    maxTraffic = rx + tx;
                    activeAdapter = nic.Name;
                }
            }
        }
        catch { }

        var now = DateTime.UtcNow;
        if (!_hasNetBaseline)
        {
            _prevRxBytes = totalRx;
            _prevTxBytes = totalTx;
            _prevNetSampleUtc = now;
            _hasNetBaseline = true;
            return (0, 0, activeAdapter);
        }

        double elapsed = Math.Max(0.1, (now - _prevNetSampleUtc).TotalSeconds);
        double dl = totalRx >= _prevRxBytes ? (totalRx - _prevRxBytes) / elapsed : 0;
        double ul = totalTx >= _prevTxBytes ? (totalTx - _prevTxBytes) / elapsed : 0;

        _prevRxBytes = totalRx;
        _prevTxBytes = totalTx;
        _prevNetSampleUtc = now;

        return (dl, ul, activeAdapter);
    }

    public static string FormatSpeedReadable(double bytesPerSec)
    {
        if (bytesPerSec >= 1024 * 1024)
        {
            double mb = bytesPerSec / (1024.0 * 1024.0);
            return mb >= 100 ? $"{mb:0} MB/s" : $"{mb:0.0} MB/s";
        }
        if (bytesPerSec >= 1024)
        {
            double kb = bytesPerSec / 1024.0;
            return kb >= 10 ? $"{kb:0} KB/s" : $"{kb:0.0} KB/s";
        }
        return $"{bytesPerSec:0} B/s";
    }

    public static string FormatSpeedCompact(double bytesPerSec)
    {
        if (bytesPerSec >= 1024 * 1024)
        {
            double mb = bytesPerSec / (1024.0 * 1024.0);
            return mb >= 10 ? $"{mb:0}M" : $"{mb:0.0}M";
        }
        if (bytesPerSec >= 1024)
        {
            double kb = bytesPerSec / 1024.0;
            return kb >= 10 ? $"{kb:0}K" : $"{kb:0.0}K";
        }
        return $"{bytesPerSec:0}B";
    }

    public void Dispose()
    {
        if (_nvmlInitialized)
        {
            try { nvmlShutdown(); } catch { }
            _nvmlInitialized = false;
            _nvmlDevice = IntPtr.Zero;
        }

        if (_pdhQuery != IntPtr.Zero)
        {
            try { PdhCloseQuery(_pdhQuery); } catch { }
            _pdhQuery = IntPtr.Zero;
            _pdhReady = false;
        }

        if (_pdhDiskQuery != IntPtr.Zero)
        {
            try { PdhCloseQuery(_pdhDiskQuery); } catch { }
            _pdhDiskQuery = IntPtr.Zero;
            _pdhDiskReady = false;
        }
    }

    private static ulong FileTimeToUInt64(FILETIME ft) =>
        ((ulong)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;

    private const uint PDH_FMT_DOUBLE = 0x00000200;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public int dwLowDateTime;
        public int dwHighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct nvmlUtilization_t
    {
        public uint gpu;
        public uint memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct nvmlMemory_t
    {
        public ulong total;
        public ulong free;
        public ulong used;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE
    {
        public uint CStatus;
        public double doubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE_ITEM
    {
        public IntPtr szName;
        public PDH_FMT_COUNTERVALUE FmtValue;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlInit_v2();

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlShutdown();

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetName(IntPtr device, [Out] byte[] name, uint length);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out nvmlUtilization_t utilization);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensorType, out uint temp);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out nvmlMemory_t memory);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, out uint lpdwType, out PDH_FMT_COUNTERVALUE pValue);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArray(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, ref uint lpdwBufferCount, IntPtr itemBuffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr hQuery);
}
