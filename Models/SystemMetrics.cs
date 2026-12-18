namespace QuickBar.Models;

public sealed record DiskDriveMetric(
    string Name,
    double UsedPercent,
    double UsedGb,
    double TotalGb);

public sealed record SystemMetrics(
    double CpuPercent,
    double GpuPercent,
    string GpuName,
    int? GpuTempC,
    double? GpuVramUsedGb,
    double? GpuVramTotalGb,
    double RamPercent,
    double RamUsedGb,
    double RamTotalGb,
    double DiskActivePercent,
    double DiskReadBytesPerSec,
    double DiskWriteBytesPerSec,
    double DiskSpacePercent,
    string SystemDriveName,
    double DiskUsedGb,
    double DiskTotalGb,
    IReadOnlyList<DiskDriveMetric> Drives,
    double NetDownloadBytesPerSec,
    double NetUploadBytesPerSec,
    string ActiveAdapterName);
