namespace QuickBar.Models;

public enum BrightnessBackend
{
    None,
    WmiInternal,
    DdcCiExternal
}

public sealed class DisplayInfo
{
    public required string Id { get; init; }
    public required string Name { get; set; }
    public bool IsPrimary { get; init; }
    public BrightnessBackend Backend { get; init; }
    public int Brightness { get; set; } = 50; // 0..100
    public bool SupportsBrightness => Backend != BrightnessBackend.None;
    internal IntPtr MonitorHandle { get; init; }
    internal string? WmiInstanceName { get; init; }
}
