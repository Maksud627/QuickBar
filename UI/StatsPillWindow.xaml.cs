using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using QuickBar.Models;
using QuickBar.Services;
using WpfBrush = System.Windows.Media.Brush;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfPoint = System.Windows.Point;

namespace QuickBar.UI;

public partial class StatsPillWindow : Window
{
    private readonly SettingsService _settings;
    private readonly Action<Window, FrameworkElement> _onOpenSystemFlyout;

    private TaskbarInfo? _currentTaskbar;
    private bool _isVertical = true;

    private bool _isPointerDown;
    private bool _isDragging;
    private WpfPoint _dragStartCursorDip;
    private double _dragStartLeft;
    private double _dragStartTop;

    public bool IsDragging => _isDragging;

    public StatsPillWindow(SettingsService settings, Action<Window, FrameworkElement> onOpenSystemFlyout)
    {
        InitializeComponent();
        _settings = settings;
        _onOpenSystemFlyout = onOpenSystemFlyout;
        SourceInitialized += (_, _) => WindowHelper.ApplyNoActivateToolWindow(this);
    }

    internal void ApplySettingsAndTaskbar(TaskbarInfo tb, SystemMetrics? latestMetrics)
    {
        _currentTaskbar = tb;
        _isVertical = tb.IsVertical;

        var s = _settings.Current;
        StatsCapsule.Opacity = Math.Clamp(s.Opacity, 0.5, 1.0);
        DragGrip.Visibility = s.LockPosition ? Visibility.Collapsed : Visibility.Visible;

        CpuCol.Visibility = s.ShowSystemStats ? Visibility.Visible : Visibility.Collapsed;
        RamCol.Visibility = s.ShowSystemStats ? Visibility.Visible : Visibility.Collapsed;
        GpuCol.Visibility = (s.ShowSystemStats && s.ShowGpuStat) ? Visibility.Visible : Visibility.Collapsed;
        DiskCol.Visibility = (s.ShowSystemStats && s.ShowDiskStat) ? Visibility.Visible : Visibility.Collapsed;
        NetStatsPanel.Visibility = s.ShowNetworkStats ? Visibility.Visible : Visibility.Collapsed;

        if (_isVertical)
        {
            double capsuleWidth = Math.Clamp(tb.BoundsDip.Width - 4, 40, 46);
            double corner = capsuleWidth / 2.0;

            StatsCapsule.Width = capsuleWidth;
            StatsCapsule.Height = double.NaN;
            StatsCapsule.CornerRadius = new CornerRadius(corner);
            StatsSheen.CornerRadius = new CornerRadius(Math.Max(1, corner - 1));

            StatsInnerStack.Orientation = WpfOrientation.Vertical;
            StatsInnerStack.Margin = new Thickness(0, 9, 0, 11);

            DragGrip.Width = 8;
            DragGrip.Height = 14;
            DragGripRotate.Angle = 90;
            DragGrip.Margin = new Thickness(0, -2, 0, 3);

            SystemStatsBtn.Padding = new Thickness(0, 2, 0, 2);
            MetricsStack.Orientation = WpfOrientation.Vertical;
            CpuCol.Width = GpuCol.Width = RamCol.Width = DiskCol.Width = Math.Max(36, capsuleWidth - 4);
            CpuCol.Margin = new Thickness(0, 0, 0, 7);
            GpuCol.Margin = new Thickness(0, 0, 0, 7);
            RamCol.Margin = new Thickness(0, 0, 0, 7);
            DiskCol.Margin = new Thickness(0, 0, 0, 7);

            NetStatsPanel.Margin = new Thickness(0, 2, 0, 0);
            NetDownText.FontSize = 10;
            NetUpText.FontSize = 10;
            NetDownArrow.FontSize = 10;
            NetUpArrow.FontSize = 10;
        }
        else
        {
            double capsuleHeight = Math.Clamp(tb.BoundsDip.Height - 6, 38, 46);
            double corner = capsuleHeight / 2.0;

            StatsCapsule.Width = double.NaN;
            StatsCapsule.Height = capsuleHeight;
            StatsCapsule.CornerRadius = new CornerRadius(corner);
            StatsSheen.CornerRadius = new CornerRadius(Math.Max(1, corner - 1));

            StatsInnerStack.Orientation = WpfOrientation.Horizontal;
            StatsInnerStack.Margin = new Thickness(10, 0, 12, 0);

            DragGrip.Width = 8;
            DragGrip.Height = 16;
            DragGripRotate.Angle = 0;
            DragGrip.Margin = new Thickness(0, 0, 6, 0);

            SystemStatsBtn.Padding = new Thickness(4, 2, 4, 2);
            MetricsStack.Orientation = WpfOrientation.Horizontal;
            CpuCol.Width = GpuCol.Width = RamCol.Width = DiskCol.Width = 38;
            CpuCol.Margin = new Thickness(0, 0, 4, 0);
            GpuCol.Margin = new Thickness(0, 0, 4, 0);
            RamCol.Margin = new Thickness(0, 0, 4, 0);
            DiskCol.Margin = new Thickness(0, 0, 6, 0);

            NetStatsPanel.Margin = new Thickness(4, 0, 0, 0);
            NetDownText.FontSize = 10.5;
            NetUpText.FontSize = 10.5;
            NetDownArrow.FontSize = 10.5;
            NetUpArrow.FontSize = 10.5;
        }

        if (latestMetrics != null)
        {
            UpdateMetrics(latestMetrics);
        }

        PositionInTaskbar(tb);
    }

    internal void PositionInTaskbar(TaskbarInfo tb)
    {
        _currentTaskbar = tb;
        UpdateLayout();

        double w = ActualWidth > 0 ? ActualWidth : (tb.IsVertical ? 46 : 260);
        double h = ActualHeight > 0 ? ActualHeight : (tb.IsVertical ? 190 : 46);

        if (tb.IsVertical)
        {
            // Place in UPPER section of vertical taskbar (right below the weather widget!)
            Left = tb.BoundsDip.Left + (tb.BoundsDip.Width - w) / 2.0;

            double defaultTop = tb.BoundsDip.Top + 62;
            double targetTop = _settings.Current.TaskbarStatsOffset ?? defaultTop;
            Top = Math.Clamp(targetTop, tb.BoundsDip.Top + 4, Math.Max(tb.BoundsDip.Top + 4, tb.BoundsDip.Bottom - h - 4));
        }
        else
        {
            // Place on LEFT side of horizontal taskbar (matching reference macOS bar!)
            Top = tb.BoundsDip.Top + (tb.BoundsDip.Height - h) / 2.0;

            double defaultLeft = tb.BoundsDip.Left + 12;
            double targetLeft = _settings.Current.TaskbarStatsOffset ?? defaultLeft;
            Left = Math.Clamp(targetLeft, tb.BoundsDip.Left + 4, Math.Max(tb.BoundsDip.Left + 4, tb.BoundsDip.Right - w - 4));
        }

        if (IsVisible)
        {
            WindowHelper.EnsureTopmostAboveTaskbar(this);
        }
    }

    public void UpdateMetrics(SystemMetrics m)
    {
        ApplyMetricVisual(CpuText, CpuBar, m.CpuPercent);
        ApplyMetricVisual(GpuText, GpuBar, m.GpuPercent);
        ApplyMetricVisual(RamText, RamBar, m.RamPercent);
        ApplyMetricVisual(DiskText, DiskBar, m.DiskActivePercent);

        NetDownText.Text = _isVertical
            ? SystemMonitorService.FormatSpeedCompact(m.NetDownloadBytesPerSec)
            : SystemMonitorService.FormatSpeedReadable(m.NetDownloadBytesPerSec);
        NetUpText.Text = _isVertical
            ? SystemMonitorService.FormatSpeedCompact(m.NetUploadBytesPerSec)
            : SystemMonitorService.FormatSpeedReadable(m.NetUploadBytesPerSec);

        string gpuExtra = m.GpuTempC.HasValue ? $" ({m.GpuTempC}°C)" : "";
        SystemStatsBtn.ToolTip =
            $"CPU: {m.CpuPercent:0.0}%  |  GPU ({m.GpuName}): {m.GpuPercent:0}%{gpuExtra}\n" +
            $"RAM: {m.RamUsedGb:F1} / {m.RamTotalGb:F1} GB ({m.RamPercent:0}%)  |  Disk I/O: {m.DiskActivePercent:0}% (R {SystemMonitorService.FormatSpeedReadable(m.DiskReadBytesPerSec)}, W {SystemMonitorService.FormatSpeedReadable(m.DiskWriteBytesPerSec)})\n" +
            $"Storage ({m.SystemDriveName}): {m.DiskUsedGb:0} / {m.DiskTotalGb:0} GB ({m.DiskSpacePercent:0}%)  |  Net ({m.ActiveAdapterName}): ↓ {SystemMonitorService.FormatSpeedReadable(m.NetDownloadBytesPerSec)}  ↑ {SystemMonitorService.FormatSpeedReadable(m.NetUploadBytesPerSec)}\n" +
            "Click for full details & QuickBar Settings";
    }

    private void ApplyMetricVisual(TextBlock text, Border bar, double percent)
    {
        double clamped = Math.Clamp(percent, 0, 100);
        text.Text = $"{Math.Round(clamped):0}%";

        string brushKey = clamped >= 85
            ? "MetricRedBrush"
            : clamped >= 70
                ? "MetricOrangeBrush"
                : clamped >= 40
                    ? "MetricYellowBrush"
                    : "MetricGreenBrush";

        var brush = (WpfBrush)FindResource(brushKey);
        text.Foreground = brush;
        bar.Background = brush;
        bar.Width = Math.Max(3.0, clamped / 100.0 * 30.0);
    }

    private void OnSystemButtonClick(object sender, RoutedEventArgs e)
    {
        _onOpenSystemFlyout(this, StatsCapsule);
    }

    private void OnCapsuleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.Current.LockPosition) return;
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;

        _isPointerDown = true;
        _isDragging = false;
        _dragStartCursorDip = WindowHelper.GetCursorPositionDip(this);
        _dragStartLeft = Left;
        _dragStartTop = Top;
        StatsCapsule.CaptureMouse();
        e.Handled = true;
    }

    private void OnCapsuleMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (!_isPointerDown || e.LeftButton != MouseButtonState.Pressed) return;

        var current = WindowHelper.GetCursorPositionDip(this);
        double dx = current.X - _dragStartCursorDip.X;
        double dy = current.Y - _dragStartCursorDip.Y;

        if (!_isDragging && (Math.Abs(dx) > 3 || Math.Abs(dy) > 3))
        {
            _isDragging = true;
        }

        if (_isDragging && _currentTaskbar.HasValue)
        {
            var tb = _currentTaskbar.Value;
            if (tb.IsVertical)
            {
                double minTop = tb.BoundsDip.Top + 4;
                double maxTop = Math.Max(minTop, tb.BoundsDip.Bottom - ActualHeight - 4);
                Top = Math.Clamp(_dragStartTop + dy, minTop, maxTop);
            }
            else
            {
                double minLeft = tb.BoundsDip.Left + 4;
                double maxLeft = Math.Max(minLeft, tb.BoundsDip.Right - ActualWidth - 4);
                Left = Math.Clamp(_dragStartLeft + dx, minLeft, maxLeft);
            }
        }
    }

    private void OnCapsuleMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPointerDown) return;

        _isPointerDown = false;
        if (StatsCapsule.IsMouseCaptured)
        {
            StatsCapsule.ReleaseMouseCapture();
        }

        if (_isDragging)
        {
            _isDragging = false;
            if (_currentTaskbar.HasValue)
            {
                _settings.Current.TaskbarStatsOffset = _currentTaskbar.Value.IsVertical ? Top : Left;
                _settings.Save();
                WindowHelper.EnsureTopmostAboveTaskbar(this);
            }
        }
        e.Handled = true;
    }

    private void OnCapsuleMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        _onOpenSystemFlyout(this, StatsCapsule);
        e.Handled = true;
    }

    private static bool IsInsideButton(DependencyObject? element)
    {
        while (element != null)
        {
            if (element is System.Windows.Controls.Primitives.ButtonBase) return true;
            element = VisualTreeHelper.GetParent(element);
        }
        return false;
    }
}
