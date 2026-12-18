namespace QuickBar.Models;

public sealed class AppSettings
{
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool DockInTaskbar { get; set; } = true;
    public bool SplitTaskbarPills { get; set; } = true;
    public double? TaskbarDockOffset { get; set; }
    public double? TaskbarStatsOffset { get; set; }
    public double Opacity { get; set; } = 0.96;
    public bool EnableAcrylicBlur { get; set; } = true;
    public bool LockPosition { get; set; } = false;
    public bool SnapToEdges { get; set; } = true;
    public bool ShowSystemStats { get; set; } = true;
    public bool ShowGpuStat { get; set; } = true;
    public bool ShowDiskStat { get; set; } = true;
    public bool ShowNetworkStats { get; set; } = true;
    public bool ShowMoonButton { get; set; } = true;
    public bool PlayMuteSound { get; set; } = true;
    public bool MuteAllMicrophones { get; set; } = true;

    // Global Mic Mute Hotkey (default Ctrl + Shift + M)
    // Modifiers: 1 = Alt, 2 = Ctrl, 4 = Shift, 8 = Win
    public uint HotkeyModifiers { get; set; } = 2 | 4;
    public uint HotkeyKey { get; set; } = 0x4D; // 'M'
    public bool HotkeyEnabled { get; set; } = true;
}
