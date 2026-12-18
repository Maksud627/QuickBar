using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using QuickBar.Models;
using QuickBar.Services;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace QuickBar.UI;

public partial class SystemFlyoutWindow : Window
{
    private readonly SettingsService _settings;
    private readonly Action _onSettingsApplied;
    private readonly Action _onResetPosition;
    private readonly Action _onExit;

    private bool _isLoading = true;
    private bool _isRecordingHotkey;
    private bool _isClosing;

    public SystemFlyoutWindow(
        SettingsService settings,
        SystemMetrics? latestMetrics,
        Action onSettingsApplied,
        Action onResetPosition,
        Action onExit)
    {
        InitializeComponent();
        _settings = settings;
        _onSettingsApplied = onSettingsApplied;
        _onResetPosition = onResetPosition;
        _onExit = onExit;

        SourceInitialized += (_, _) => WindowHelper.ApplyToolWindow(this);

        LoadSettingsToUi();
        if (latestMetrics != null)
        {
            UpdateMetrics(latestMetrics);
        }
    }

    public void UpdateMetrics(SystemMetrics metrics)
    {
        CpuDetailText.Text = $"{Math.Round(metrics.CpuPercent):0}%";
        CpuDetailText.Foreground = GetMetricBrush(metrics.CpuPercent);

        GpuHeaderText.Text = metrics.GpuName.Length > 20 ? metrics.GpuName.Replace("NVIDIA GeForce ", "") : metrics.GpuName;
        GpuDetailText.Text = $"{Math.Round(metrics.GpuPercent):0}%";
        GpuDetailText.Foreground = GetMetricBrush(metrics.GpuPercent);

        if (metrics.GpuTempC.HasValue && metrics.GpuVramUsedGb.HasValue && metrics.GpuVramTotalGb.HasValue)
        {
            GpuExtraText.Text = $"{metrics.GpuTempC}°C  •  {metrics.GpuVramUsedGb:F1}/{metrics.GpuVramTotalGb:F1} GB";
        }
        else if (metrics.GpuTempC.HasValue)
        {
            GpuExtraText.Text = $"{metrics.GpuTempC}°C";
        }
        else
        {
            GpuExtraText.Text = "3D Engine";
        }

        RamDetailText.Text = $"{Math.Round(metrics.RamPercent):0}%";
        RamDetailText.Foreground = GetMetricBrush(metrics.RamPercent);
        RamGbText.Text = $"{metrics.RamUsedGb:F1} / {metrics.RamTotalGb:F1} GB";

        DiskHeaderText.Text = "DISK ACTIVITY";
        DiskDetailText.Text = $"{Math.Round(metrics.DiskActivePercent):0}%";
        DiskDetailText.Foreground = GetMetricBrush(metrics.DiskActivePercent);
        DiskGbText.Text = $"R {SystemMonitorService.FormatSpeedCompact(metrics.DiskReadBytesPerSec)} • W {SystemMonitorService.FormatSpeedCompact(metrics.DiskWriteBytesPerSec)}";
        DiskGbText.ToolTip = $"Storage ({metrics.SystemDriveName}): {metrics.DiskUsedGb:0} / {metrics.DiskTotalGb:0} GB ({metrics.DiskSpacePercent:0}% used)";

        AdapterNameText.Text = metrics.ActiveAdapterName;
        NetDownDetailText.Text = $"↓ {SystemMonitorService.FormatSpeedReadable(metrics.NetDownloadBytesPerSec)}";
        NetUpDetailText.Text = $"↑ {SystemMonitorService.FormatSpeedReadable(metrics.NetUploadBytesPerSec)}";
    }

    private WpfBrush GetMetricBrush(double percent)
    {
        string key = percent >= 85
            ? "MetricRedBrush"
            : percent >= 70
                ? "MetricOrangeBrush"
                : percent >= 40
                    ? "MetricYellowBrush"
                    : "MetricGreenBrush";
        return (WpfBrush)FindResource(key);
    }

    private void LoadSettingsToUi()
    {
        _isLoading = true;
        try
        {
            var s = _settings.Current;
            DockInTaskbarCheck.IsChecked = s.DockInTaskbar;
            SplitTaskbarCheck.IsChecked = s.SplitTaskbarPills;
            MuteAllMicsCheck.IsChecked = s.MuteAllMicrophones;
            MuteSoundCheck.IsChecked = s.PlayMuteSound;
            ShowSysStatsCheck.IsChecked = s.ShowSystemStats;
            ShowGpuCheck.IsChecked = s.ShowGpuStat;
            ShowDiskCheck.IsChecked = s.ShowDiskStat;
            ShowNetStatsCheck.IsChecked = s.ShowNetworkStats;
            ShowMoonBtnCheck.IsChecked = s.ShowMoonButton;
            SnapEdgesCheck.IsChecked = s.SnapToEdges;
            LockPosCheck.IsChecked = s.LockPosition;
            StartWinCheck.IsChecked = _settings.IsStartWithWindowsEnabled();

            int opPct = (int)Math.Round(s.Opacity * 100);
            OpacitySlider.Value = opPct;
            OpacityPctText.Text = $"{opPct}%";

            RefreshHotkeyText();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void RefreshHotkeyText()
    {
        if (_isRecordingHotkey)
        {
            HotkeyDisplayText.Text = "Press key combo... (Esc cancels)";
            HotkeyRecordBtn.BorderBrush = (WpfBrush)FindResource("AccentBlueBrush");
            HotkeyRecordBtn.Background = new SolidColorBrush(WpfColor.FromArgb(45, 56, 189, 248));
        }
        else
        {
            var s = _settings.Current;
            HotkeyDisplayText.Text = HotkeyService.FormatHotkey(s.HotkeyModifiers, s.HotkeyKey);
            HotkeyRecordBtn.BorderBrush = new SolidColorBrush(WpfColor.FromArgb(44, 255, 255, 255));
            HotkeyRecordBtn.Background = new SolidColorBrush(WpfColor.FromArgb(30, 255, 255, 255));
        }
    }

    private void OnRecordHotkeyClick(object sender, RoutedEventArgs e)
    {
        _isRecordingHotkey = !_isRecordingHotkey;
        RefreshHotkeyText();
    }

    private void OnResetHotkeyClick(object sender, RoutedEventArgs e)
    {
        _isRecordingHotkey = false;
        _settings.Current.HotkeyModifiers = 2 | 4;
        _settings.Current.HotkeyKey = 0x4D;
        _settings.Save();
        RefreshHotkeyText();
        _onSettingsApplied();
    }

    private void OnPreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (!_isRecordingHotkey)
        {
            if (e.Key == Key.Escape) SafeClose();
            return;
        }

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            _isRecordingHotkey = false;
            RefreshHotkeyText();
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
        {
            return;
        }

        uint mods = 0;
        var kbMods = Keyboard.Modifiers;
        if (kbMods.HasFlag(ModifierKeys.Alt)) mods |= 1;
        if (kbMods.HasFlag(ModifierKeys.Control)) mods |= 2;
        if (kbMods.HasFlag(ModifierKeys.Shift)) mods |= 4;
        if (kbMods.HasFlag(ModifierKeys.Windows)) mods |= 8;

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0) return;

        _settings.Current.HotkeyModifiers = mods;
        _settings.Current.HotkeyKey = vk;
        _settings.Save();

        _isRecordingHotkey = false;
        RefreshHotkeyText();
        _onSettingsApplied();
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        var s = _settings.Current;
        s.DockInTaskbar = DockInTaskbarCheck.IsChecked == true;
        s.SplitTaskbarPills = SplitTaskbarCheck.IsChecked == true;
        s.MuteAllMicrophones = MuteAllMicsCheck.IsChecked == true;
        s.PlayMuteSound = MuteSoundCheck.IsChecked == true;
        s.ShowSystemStats = ShowSysStatsCheck.IsChecked == true;
        s.ShowGpuStat = ShowGpuCheck.IsChecked == true;
        s.ShowDiskStat = ShowDiskCheck.IsChecked == true;
        s.ShowNetworkStats = ShowNetStatsCheck.IsChecked == true;
        s.ShowMoonButton = ShowMoonBtnCheck.IsChecked == true;
        s.SnapToEdges = SnapEdgesCheck.IsChecked == true;
        s.LockPosition = LockPosCheck.IsChecked == true;
        _settings.Save();
        _onSettingsApplied();
    }

    private void OnStartupChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        _settings.SetStartWithWindows(StartWinCheck.IsChecked == true);
        _onSettingsApplied();
    }

    private void OnOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading || OpacityPctText == null || _settings == null) return;
        int pct = (int)Math.Round(e.NewValue);
        OpacityPctText.Text = $"{pct}%";
        _settings.Current.Opacity = pct / 100.0;
        _settings.Save();
        _onSettingsApplied();
    }

    private void OnOpenTaskManagerClick(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); } catch { }
        SafeClose();
    }

    private void OnResetPositionClick(object sender, RoutedEventArgs e)
    {
        _onResetPosition();
        SafeClose();
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        SafeClose();
        _onExit();
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        SafeClose();
    }

    public void SafeClose()
    {
        if (_isClosing) return;
        _isClosing = true;
        try { Close(); } catch { }
    }
}
