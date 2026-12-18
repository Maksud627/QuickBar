using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using QuickBar.Models;
using QuickBar.Services;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfPoint = System.Windows.Point;

namespace QuickBar.UI;

public partial class MainPillWindow : Window
{
    private readonly AudioService _audio;
    private readonly SystemMonitorService _sysMon;
    private readonly DisplayService _display;
    private readonly SettingsService _settings;
    private readonly HotkeyService _hotkey;
    private readonly TrayService _tray;

    private readonly DispatcherTimer _statsTimer;
    private readonly DispatcherTimer _meterTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _dockKeeperTimer;

    private SystemMetrics? _latestMetrics;
    private StatsPillWindow? _statsPillWindow;
    private AudioFlyoutWindow? _audioFlyout;
    private DisplayFlyoutWindow? _displayFlyout;
    private SystemFlyoutWindow? _systemFlyout;

    private DateTime _audioFlyoutClosedUtc;
    private DateTime _displayFlyoutClosedUtc;
    private DateTime _systemFlyoutClosedUtc;

    private bool _userHidden;
    private bool _hiddenForFullscreen;
    private bool _isVerticalLayout;
    private TaskbarInfo? _currentTaskbar;

    // Manual drag state (avoids DragMove stealing window focus!)
    private bool _isPointerDown;
    private bool _isDragging;
    private WpfPoint _dragStartCursorDip;
    private double _dragStartLeft;
    private double _dragStartTop;
    private FrameworkElement? _dragCaptureElement;

    public MainPillWindow(
        AudioService audio,
        SystemMonitorService sysMon,
        DisplayService display,
        SettingsService settings,
        HotkeyService hotkey,
        TrayService tray)
    {
        InitializeComponent();

        _audio = audio;
        _sysMon = sysMon;
        _display = display;
        _settings = settings;
        _hotkey = hotkey;
        _tray = tray;

        _audio.StateChanged += () => Dispatcher.BeginInvoke(RefreshAudioUi);
        _display.KeepAwakeChanged += _ => Dispatcher.BeginInvoke(RefreshDisplayUi);
        _hotkey.MicHotkeyPressed += OnGlobalMicHotkeyPressed;

        _tray.ToggleMicRequested += () => Dispatcher.BeginInvoke(ToggleMicWithToast);
        _tray.ToggleVisibilityRequested += () => Dispatcher.BeginInvoke(ToggleBarVisibility);
        _tray.DockInTaskbarToggled += dock => Dispatcher.BeginInvoke(() =>
        {
            _settings.Current.DockInTaskbar = dock;
            _settings.Current.TaskbarDockOffset = null;
            _settings.Current.TaskbarStatsOffset = null;
            _settings.Save();
            ApplySettings();
            PositionWindow();
        });
        _tray.ResetPositionRequested += () => Dispatcher.BeginInvoke(ResetPositionToDefault);
        _tray.LockPositionToggled += locked => Dispatcher.BeginInvoke(() =>
        {
            _settings.Current.LockPosition = locked;
            _settings.Save();
            ApplySettings();
        });
        _tray.KeepAwakeToggled += () => Dispatcher.BeginInvoke(() =>
        {
            bool on = _display.ToggleKeepAwake();
            ShowToast(on ? "AWAKE ON" : "AWAKE OFF");
        });
        _tray.StartWithWindowsToggled += enable => Dispatcher.BeginInvoke(() =>
        {
            _settings.SetStartWithWindows(enable);
            UpdateTrayState();
        });
        _tray.ExitRequested += () => Dispatcher.BeginInvoke(ExitApplication);

        _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.1) };
        _statsTimer.Tick += (_, _) => UpdateSystemMetrics();

        _meterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        _meterTimer.Tick += (_, _) => UpdateMicMeter();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1150) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastPopup.IsOpen = false;
        };

        // Keeps QuickBar smoothly above Shell_TrayWnd and respects fullscreen apps
        _dockKeeperTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
        _dockKeeperTimer.Tick += (_, _) => MaintainTaskbarDockZOrder();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        WindowHelper.ApplyNoActivateToolWindow(this);

        var hwnd = new WindowInteropHelper(this).Handle;
        _hotkey.Attach(hwnd);
        ApplyHotkeySetting();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplySettings();
        PositionWindow();
        RefreshAudioUi();
        RefreshDisplayUi();
        UpdateSystemMetrics();

        _statsTimer.Start();
        _meterTimer.Start();
        _dockKeeperTimer.Start();

        // Warm up display discovery in the background so Moon Flyout opens instantly
        _ = _display.GetDisplaysAsync();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _statsTimer.Stop();
        _meterTimer.Stop();
        _toastTimer.Stop();
        _dockKeeperTimer.Stop();
        CloseAllFlyouts();
        if (_statsPillWindow != null)
        {
            try { _statsPillWindow.Close(); } catch { }
            _statsPillWindow = null;
        }
    }

    private void ApplySettings()
    {
        var s = _settings.Current;

        double opacity = Math.Clamp(s.Opacity, 0.5, 1.0);
        StatsCapsule.Opacity = opacity;
        ControlsCapsule.Opacity = opacity;

        DragGrip.Visibility = s.LockPosition ? Visibility.Collapsed : Visibility.Visible;

        CpuCol.Visibility = s.ShowSystemStats ? Visibility.Visible : Visibility.Collapsed;
        RamCol.Visibility = s.ShowSystemStats ? Visibility.Visible : Visibility.Collapsed;
        GpuCol.Visibility = (s.ShowSystemStats && s.ShowGpuStat) ? Visibility.Visible : Visibility.Collapsed;
        DiskCol.Visibility = (s.ShowSystemStats && s.ShowDiskStat) ? Visibility.Visible : Visibility.Collapsed;
        NetStatsPanel.Visibility = s.ShowNetworkStats ? Visibility.Visible : Visibility.Collapsed;

        bool anyStats = s.ShowSystemStats || s.ShowNetworkStats;
        bool useSplitStats = s.DockInTaskbar && s.SplitTaskbarPills && anyStats;

        StatsCapsule.Visibility = (anyStats && !useSplitStats) ? Visibility.Visible : Visibility.Collapsed;
        ControlsDragGrip.Visibility = (useSplitStats && !s.LockPosition) ? Visibility.Visible : Visibility.Collapsed;

        MoonButton.Visibility = s.ShowMoonButton ? Visibility.Visible : Visibility.Collapsed;

        _audio.MuteAllMicrophones = s.MuteAllMicrophones;
        _audio.PlayMuteSound = s.PlayMuteSound;

        ApplyOrientationAndSizing();
        SyncSplitStatsWindow(useSplitStats);
        ApplyHotkeySetting();
        UpdateTrayState();

        if (IsLoaded)
        {
            PositionWindow();
        }
    }

    private void SyncSplitStatsWindow(bool shouldShowSplit)
    {
        if (shouldShowSplit && _currentTaskbar.HasValue && !_userHidden && !_hiddenForFullscreen)
        {
            if (_statsPillWindow == null)
            {
                _statsPillWindow = new StatsPillWindow(_settings, OpenSystemFlyoutFromWindow);
            }

            _statsPillWindow.ApplySettingsAndTaskbar(_currentTaskbar.Value, _latestMetrics);
            if (!_statsPillWindow.IsVisible)
            {
                _statsPillWindow.Show();
                _statsPillWindow.PositionInTaskbar(_currentTaskbar.Value);
            }
            WindowHelper.EnsureTopmostAboveTaskbar(_statsPillWindow);
        }
        else if (_statsPillWindow != null && _statsPillWindow.IsVisible)
        {
            _statsPillWindow.Hide();
        }
    }

    private void ApplyOrientationAndSizing()
    {
        bool dock = _settings.Current.DockInTaskbar;
        TaskbarInfo? tb = null;
        if (dock && WindowHelper.TryGetTaskbarInfo(this, out var info))
        {
            tb = info;
        }
        _currentTaskbar = tb;

        bool vertical = tb is { IsVertical: true };
        _isVerticalLayout = vertical;

        if (vertical)
        {
            // Sleek 44px vertical capsules that sit neatly INSIDE a 48px vertical taskbar
            double capsuleWidth = Math.Clamp((tb!.Value.BoundsDip.Width) - 4, 40, 46);
            double corner = capsuleWidth / 2.0;

            RootGrid.Margin = new Thickness(1);
            StatsShadow.BlurRadius = 6;
            StatsShadow.ShadowDepth = 1;
            StatsShadow.Opacity = 0.28;
            ControlsShadow.BlurRadius = 6;
            ControlsShadow.ShadowDepth = 1;
            ControlsShadow.Opacity = 0.28;

            CapsulesPanel.Orientation = WpfOrientation.Vertical;

            StatsCapsule.Width = capsuleWidth;
            StatsCapsule.Height = double.NaN;
            StatsCapsule.CornerRadius = new CornerRadius(corner);
            StatsSheen.CornerRadius = new CornerRadius(Math.Max(1, corner - 1));
            StatsCapsule.Margin = new Thickness(0, 0, 0, 6);

            StatsInnerStack.Orientation = WpfOrientation.Vertical;
            StatsInnerStack.Margin = new Thickness(0, 9, 0, 10);

            DragGrip.Width = 8;
            DragGrip.Height = 14;
            DragGripRotate.Angle = 90;
            DragGrip.Margin = new Thickness(0, -3, 0, 2);

            SystemStatsBtn.Padding = new Thickness(0, 2, 0, 2);
            MetricsStack.Orientation = WpfOrientation.Vertical;
            CpuCol.Margin = new Thickness(0, 0, 0, 5);
            GpuCol.Margin = new Thickness(0, 0, 0, 5);
            RamCol.Margin = new Thickness(0, 0, 0, 5);
            DiskCol.Margin = new Thickness(0, 0, 0, 5);

            NetStatsPanel.Width = Math.Max(30, capsuleWidth - 8);
            NetStatsPanel.Margin = new Thickness(0, 1, 0, 0);
            NetStatsPanel.ColumnDefinitions[0].Width = new GridLength(8);
            NetDownText.FontSize = 8.0;
            NetUpText.FontSize = 8.0;
            NetDownArrow.FontSize = 8.0;
            NetUpArrow.FontSize = 8.0;

            ControlsCapsule.Width = capsuleWidth;
            ControlsCapsule.Height = double.NaN;
            ControlsCapsule.CornerRadius = new CornerRadius(corner);
            ControlsSheen.CornerRadius = new CornerRadius(Math.Max(1, corner - 1));

            ControlsInnerStack.Orientation = WpfOrientation.Vertical;
            ControlsInnerStack.Margin = new Thickness(0, 7, 0, 7);
            ControlsDragGripRotate.Angle = 90;
            ControlsDragGrip.Margin = new Thickness(0, -2, 0, 3);

            double btnSize = Math.Min(32, capsuleWidth - 8);
            MicButton.Width = MicButton.Height = btnSize;
            SpeakerButton.Width = SpeakerButton.Height = btnSize;
            MoonButton.Width = MoonButton.Height = btnSize;

            MicChevronButton.Width = 24;
            MicChevronButton.Height = 11;
            MicChevronButton.Margin = new Thickness(0, 1, 0, 4);
            AudioChevronButton.Width = 24;
            AudioChevronButton.Height = 11;
            AudioChevronButton.Margin = new Thickness(0, 1, 0, 4);

            // Rotate chevrons toward the screen (left for right-edge taskbar, right for left-edge taskbar)
            double angle = tb.Value.Edge == TaskbarEdge.Right ? -90 : 90;
            MicChevronRotate.Angle = angle;
            AudioChevronRotate.Angle = angle;
        }
        else
        {
            // Horizontal twin Liquid Glass capsules (for horizontal taskbar or Floating mode)
            double capsuleHeight = dock && tb.HasValue ? Math.Clamp(tb.Value.BoundsDip.Height - 6, 38, 46) : 46;
            double corner = capsuleHeight / 2.0;

            RootGrid.Margin = dock ? new Thickness(2) : new Thickness(10);
            StatsShadow.BlurRadius = dock ? 6 : 14;
            StatsShadow.ShadowDepth = dock ? 1 : 2;
            StatsShadow.Opacity = dock ? 0.28 : 0.40;
            ControlsShadow.BlurRadius = dock ? 6 : 14;
            ControlsShadow.ShadowDepth = dock ? 1 : 2;
            ControlsShadow.Opacity = dock ? 0.28 : 0.40;

            CapsulesPanel.Orientation = WpfOrientation.Horizontal;

            StatsCapsule.Width = double.NaN;
            StatsCapsule.Height = capsuleHeight;
            StatsCapsule.CornerRadius = new CornerRadius(corner);
            StatsSheen.CornerRadius = new CornerRadius(Math.Max(1, corner - 1));
            StatsCapsule.Margin = new Thickness(0, 0, 7, 0);

            StatsInnerStack.Orientation = WpfOrientation.Horizontal;
            StatsInnerStack.Margin = new Thickness(10, 0, 12, 0);

            DragGrip.Width = 8;
            DragGrip.Height = 16;
            DragGripRotate.Angle = 0;
            DragGrip.Margin = new Thickness(0, 0, 6, 0);

            SystemStatsBtn.Padding = new Thickness(4, 2, 4, 2);
            MetricsStack.Orientation = WpfOrientation.Horizontal;
            CpuCol.Margin = new Thickness(0, 0, 4, 0);
            GpuCol.Margin = new Thickness(0, 0, 4, 0);
            RamCol.Margin = new Thickness(0, 0, 4, 0);
            DiskCol.Margin = new Thickness(0, 0, 6, 0);

            NetStatsPanel.Width = 68;
            NetStatsPanel.Margin = new Thickness(2, 0, 0, 0);
            NetStatsPanel.ColumnDefinitions[0].Width = new GridLength(10);
            NetDownText.FontSize = 10;
            NetUpText.FontSize = 10;
            NetDownArrow.FontSize = 9.5;
            NetUpArrow.FontSize = 9.5;

            ControlsCapsule.Width = double.NaN;
            ControlsCapsule.Height = capsuleHeight;
            ControlsCapsule.CornerRadius = new CornerRadius(corner);
            ControlsSheen.CornerRadius = new CornerRadius(Math.Max(1, corner - 1));

            ControlsInnerStack.Orientation = WpfOrientation.Horizontal;
            ControlsInnerStack.Margin = new Thickness(7, 0, 7, 0);
            ControlsDragGripRotate.Angle = 0;
            ControlsDragGrip.Margin = new Thickness(0, 0, 5, 0);

            double btnSize = Math.Min(34, capsuleHeight - 10);
            MicButton.Width = MicButton.Height = btnSize;
            SpeakerButton.Width = SpeakerButton.Height = btnSize;
            MoonButton.Width = MoonButton.Height = btnSize;

            MicChevronButton.Width = 15;
            MicChevronButton.Height = 28;
            MicChevronButton.Margin = new Thickness(1, 0, 4, 0);
            AudioChevronButton.Width = 15;
            AudioChevronButton.Height = 28;
            AudioChevronButton.Margin = new Thickness(1, 0, 4, 0);

            MicChevronRotate.Angle = 0;
            AudioChevronRotate.Angle = 0;
        }

        if (_latestMetrics != null)
        {
            NetDownText.Text = _isVerticalLayout
                ? SystemMonitorService.FormatSpeedCompact(_latestMetrics.NetDownloadBytesPerSec)
                : SystemMonitorService.FormatSpeedReadable(_latestMetrics.NetDownloadBytesPerSec);
            NetUpText.Text = _isVerticalLayout
                ? SystemMonitorService.FormatSpeedCompact(_latestMetrics.NetUploadBytesPerSec)
                : SystemMonitorService.FormatSpeedReadable(_latestMetrics.NetUploadBytesPerSec);
        }
    }

    private void PositionWindow()
    {
        UpdateLayout();

        if (_settings.Current.DockInTaskbar && WindowHelper.TryGetTaskbarInfo(this, out var tb))
        {
            _currentTaskbar = tb;
            double w = ActualWidth > 0 ? ActualWidth : (tb.IsVertical ? 46 : 440);
            double h = ActualHeight > 0 ? ActualHeight : (tb.IsVertical ? 316 : 46);

            if (tb.IsVertical)
            {
                // Center horizontally inside the vertical taskbar
                double targetLeft = tb.BoundsDip.Left + (tb.BoundsDip.Width - w) / 2.0;

                double defaultTop = !tb.TrayNotifyDip.IsEmpty && tb.TrayNotifyDip.Top > tb.BoundsDip.Top + h + 20
                    ? tb.TrayNotifyDip.Top - h - 8
                    : tb.BoundsDip.Bottom - h - 140;

                double targetTop = _settings.Current.TaskbarDockOffset ?? defaultTop;
                targetTop = Math.Clamp(targetTop, tb.BoundsDip.Top + 4, Math.Max(tb.BoundsDip.Top + 4, tb.BoundsDip.Bottom - h - 4));

                Left = targetLeft;
                Top = targetTop;
            }
            else
            {
                // Center vertically inside the horizontal taskbar
                double targetTop = tb.BoundsDip.Top + (tb.BoundsDip.Height - h) / 2.0;

                double defaultLeft = !tb.TrayNotifyDip.IsEmpty && tb.TrayNotifyDip.Left > tb.BoundsDip.Left + w + 20
                    ? tb.TrayNotifyDip.Left - w - 10
                    : tb.BoundsDip.Right - w - 260;

                double targetLeft = _settings.Current.TaskbarDockOffset ?? defaultLeft;
                targetLeft = Math.Clamp(targetLeft, tb.BoundsDip.Left + 4, Math.Max(tb.BoundsDip.Left + 4, tb.BoundsDip.Right - w - 4));

                Left = targetLeft;
                Top = targetTop;
            }

            WindowHelper.EnsureTopmostAboveTaskbar(this);
            return;
        }

        // Floating pill mode
        var s = _settings.Current;
        if (s.Left.HasValue && s.Top.HasValue && IsPointVisibleOnAnyScreen(s.Left.Value, s.Top.Value))
        {
            Left = s.Left.Value;
            Top = s.Top.Value;
            SnapToWorkAreaEdges();
        }
        else
        {
            ResetFloatingPositionToDefault();
        }
    }

    private void MaintainTaskbarDockZOrder()
    {
        if (_userHidden || _isDragging || _statsPillWindow?.IsDragging == true) return;
        if (!_settings.Current.DockInTaskbar) return;

        if (!WindowHelper.TryGetTaskbarInfo(this, out var tb)) return;

        bool fullscreen = WindowHelper.IsFullscreenAppCoveringTaskbar(tb);
        if (fullscreen)
        {
            if (!_hiddenForFullscreen && Visibility == Visibility.Visible)
            {
                _hiddenForFullscreen = true;
                CloseAllFlyouts();
                Hide();
                _statsPillWindow?.Hide();
            }
            return;
        }

        bool anyStats = _settings.Current.ShowSystemStats || _settings.Current.ShowNetworkStats;
        bool useSplitStats = _settings.Current.DockInTaskbar && _settings.Current.SplitTaskbarPills && anyStats;

        if (_hiddenForFullscreen)
        {
            _hiddenForFullscreen = false;
            Show();
            SyncSplitStatsWindow(useSplitStats);
        }

        // If the taskbar or tray notification area resized/moved, re-dock smoothly
        if (_currentTaskbar == null ||
            _currentTaskbar.Value.BoundsDip != tb.BoundsDip ||
            _currentTaskbar.Value.TrayNotifyDip != tb.TrayNotifyDip)
        {
            ApplyOrientationAndSizing();
            PositionWindow();
            SyncSplitStatsWindow(useSplitStats);
            return;
        }

        // Keep both pills cleanly above Shell_TrayWnd (only if no QuickBar flyout is active)
        if (_audioFlyout == null && _displayFlyout == null && _systemFlyout == null)
        {
            WindowHelper.EnsureTopmostAboveTaskbar(this);
            if (_statsPillWindow != null && _statsPillWindow.IsVisible)
            {
                WindowHelper.EnsureTopmostAboveTaskbar(_statsPillWindow);
            }
        }
    }

    private void ApplyHotkeySetting()
    {
        var s = _settings.Current;
        if (s.HotkeyEnabled && s.HotkeyKey != 0)
        {
            _hotkey.RegisterMicHotkey(s.HotkeyModifiers, s.HotkeyKey);
        }
        else
        {
            _hotkey.Unregister();
        }
    }

    private void ResetPositionToDefault()
    {
        _settings.Current.TaskbarDockOffset = null;
        _settings.Current.TaskbarStatsOffset = null;
        _settings.Current.Left = null;
        _settings.Current.Top = null;
        _settings.Save();
        PositionWindow();
        if (_statsPillWindow != null && _statsPillWindow.IsVisible && _currentTaskbar.HasValue)
        {
            _statsPillWindow.PositionInTaskbar(_currentTaskbar.Value);
        }
    }

    private void ResetFloatingPositionToDefault()
    {
        UpdateLayout();
        var wa = WindowHelper.GetPrimaryWorkAreaDip(this);

        double w = ActualWidth > 0 ? ActualWidth : 440;
        double h = ActualHeight > 0 ? ActualHeight : 66;

        Left = Math.Max(wa.Left + 4, wa.Right - w - 6);
        Top = Math.Max(wa.Top + 4, wa.Bottom - h - 4);

        SaveFloatingPosition();
    }

    private void SaveFloatingPosition()
    {
        _settings.Current.Left = Left;
        _settings.Current.Top = Top;
        _settings.Save();
    }

    private bool IsPointVisibleOnAnyScreen(double leftDip, double topDip)
    {
        var (sx, sy) = WindowHelper.GetDpiScale(this);
        var pt = new System.Drawing.Point((int)((leftDip + 40) * sx), (int)((topDip + 20) * sy));
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
        {
            if (screen.WorkingArea.Contains(pt)) return true;
        }
        return false;
    }

    private void SnapToWorkAreaEdges()
    {
        var wa = WindowHelper.GetWorkAreaDipForWindow(this);
        const double shadowMargin = 10.0;
        const double edgeGap = 10.0;
        const double snapThreshold = 26.0;

        double pillLeft = Left + shadowMargin;
        double pillTop = Top + shadowMargin;
        double pillWidth = Math.Max(40, ActualWidth - shadowMargin * 2);
        double pillHeight = Math.Max(30, ActualHeight - shadowMargin * 2);

        pillLeft = Math.Clamp(pillLeft, wa.Left + edgeGap, Math.Max(wa.Left + edgeGap, wa.Right - pillWidth - edgeGap));
        pillTop = Math.Clamp(pillTop, wa.Top + edgeGap, Math.Max(wa.Top + edgeGap, wa.Bottom - pillHeight - edgeGap));

        if (_settings.Current.SnapToEdges)
        {
            double centerTarget = wa.Left + (wa.Width - pillWidth) / 2.0;
            if (Math.Abs(pillLeft - (wa.Left + edgeGap)) <= snapThreshold)
            {
                pillLeft = wa.Left + edgeGap;
            }
            else if (Math.Abs((pillLeft + pillWidth) - (wa.Right - edgeGap)) <= snapThreshold)
            {
                pillLeft = wa.Right - pillWidth - edgeGap;
            }
            else if (Math.Abs(pillLeft - centerTarget) <= snapThreshold)
            {
                pillLeft = centerTarget;
            }

            if (Math.Abs(pillTop - (wa.Top + edgeGap)) <= snapThreshold)
            {
                pillTop = wa.Top + edgeGap;
            }
            else if (Math.Abs((pillTop + pillHeight) - (wa.Bottom - edgeGap)) <= snapThreshold)
            {
                pillTop = wa.Bottom - pillHeight - edgeGap;
            }
        }

        Left = pillLeft - shadowMargin;
        Top = pillTop - shadowMargin;
    }

    private void RefreshAudioUi()
    {
        var snap = _audio.GetSnapshot();
        string hk = HotkeyService.FormatHotkey(_settings.Current.HotkeyModifiers, _settings.Current.HotkeyKey);

        if (snap.IsMicMuted)
        {
            MicButton.Background = new SolidColorBrush(WpfColor.FromArgb(220, 220, 38, 38));
            MicButton.BorderBrush = new SolidColorBrush(WpfColor.FromArgb(215, 252, 165, 165));
            MicIcon.Data = (Geometry)FindResource("IconMicOff");
            MicLevelBar.Width = 0;
            MicButton.ToolTip = $"Microphone MUTED ({hk})\n{snap.MicName} — Click to unmute, scroll for gain";
        }
        else
        {
            MicButton.Background = new SolidColorBrush(WpfColor.FromArgb(46, 255, 255, 255));
            MicButton.BorderBrush = new SolidColorBrush(WpfColor.FromArgb(72, 255, 255, 255));
            MicIcon.Data = (Geometry)FindResource("IconMicOn");
            MicButton.ToolTip = $"Microphone LIVE ({hk})\n{snap.MicName} ({Math.Round(snap.MicVolume * 100)}%) — Click to mute, scroll for gain";
        }

        int spkPct = (int)Math.Round(snap.SpeakerVolume * 100);
        string spkIconKey = snap.IsSpeakerMuted || spkPct == 0
            ? "IconSpeakerMute"
            : (spkPct < 50 ? "IconSpeakerLow" : "IconSpeakerHigh");
        SpeakerIcon.Data = (Geometry)FindResource(spkIconKey);

        if (snap.IsSpeakerMuted)
        {
            SpeakerButton.Background = new SolidColorBrush(WpfColor.FromArgb(145, 220, 38, 38));
            SpeakerButton.BorderBrush = new SolidColorBrush(WpfColor.FromArgb(175, 252, 165, 165));
        }
        else
        {
            SpeakerButton.Background = new SolidColorBrush(WpfColor.FromArgb(46, 255, 255, 255));
            SpeakerButton.BorderBrush = new SolidColorBrush(WpfColor.FromArgb(72, 255, 255, 255));
        }

        SpeakerButton.ToolTip = snap.IsSpeakerMuted
            ? $"Speaker MUTED — {snap.SpeakerName}\nClick to unmute, scroll to adjust"
            : $"Volume {spkPct}% — {snap.SpeakerName}\nClick to mute, scroll to adjust";

        UpdateTrayState(snap.IsMicMuted);
    }

    private void UpdateMicMeter()
    {
        if (Visibility != Visibility.Visible) return;
        var snap = _audio.GetSnapshot();
        if (snap.IsMicMuted || !snap.HasMic)
        {
            MicLevelBar.Width = 0;
            return;
        }

        double scaled = Math.Clamp(Math.Sqrt(snap.MicPeakLevel) * 1.15, 0, 1);
        MicLevelBar.Width = scaled * 14.0;
    }

    private void RefreshDisplayUi()
    {
        bool awake = _display.IsKeepAwakeEnabled;
        KeepAwakeIndicator.Visibility = awake ? Visibility.Visible : Visibility.Collapsed;

        if (awake)
        {
            MoonButton.Background = new SolidColorBrush(WpfColor.FromArgb(95, 139, 92, 246));
            MoonButton.BorderBrush = new SolidColorBrush(WpfColor.FromArgb(175, 196, 181, 253));
            MoonIcon.Fill = new SolidColorBrush(WpfColor.FromRgb(254, 243, 199));
        }
        else
        {
            MoonButton.Background = new SolidColorBrush(WpfColor.FromArgb(46, 255, 255, 255));
            MoonButton.BorderBrush = new SolidColorBrush(WpfColor.FromArgb(72, 255, 255, 255));
            MoonIcon.Fill = new SolidColorBrush(WpfColor.FromRgb(255, 255, 255));
        }

        UpdateTrayState();
    }

    private void UpdateSystemMetrics()
    {
        var m = _sysMon.Sample();
        _latestMetrics = m;

        ApplyMetricVisual(CpuText, CpuBar, m.CpuPercent);
        ApplyMetricVisual(GpuText, GpuBar, m.GpuPercent);
        ApplyMetricVisual(RamText, RamBar, m.RamPercent);
        ApplyMetricVisual(DiskText, DiskBar, m.DiskActivePercent);

        NetDownText.Text = _isVerticalLayout
            ? SystemMonitorService.FormatSpeedCompact(m.NetDownloadBytesPerSec)
            : SystemMonitorService.FormatSpeedReadable(m.NetDownloadBytesPerSec);
        NetUpText.Text = _isVerticalLayout
            ? SystemMonitorService.FormatSpeedCompact(m.NetUploadBytesPerSec)
            : SystemMonitorService.FormatSpeedReadable(m.NetUploadBytesPerSec);

        string gpuExtra = m.GpuTempC.HasValue ? $" ({m.GpuTempC}°C)" : "";
        SystemStatsBtn.ToolTip =
            $"CPU: {m.CpuPercent:0.0}%  |  GPU ({m.GpuName}): {m.GpuPercent:0}%{gpuExtra}\n" +
            $"RAM: {m.RamUsedGb:F1} / {m.RamTotalGb:F1} GB ({m.RamPercent:0}%)  |  Disk I/O: {m.DiskActivePercent:0}% (R {SystemMonitorService.FormatSpeedReadable(m.DiskReadBytesPerSec)}, W {SystemMonitorService.FormatSpeedReadable(m.DiskWriteBytesPerSec)})\n" +
            $"Storage ({m.SystemDriveName}): {m.DiskUsedGb:0} / {m.DiskTotalGb:0} GB ({m.DiskSpacePercent:0}%)  |  Net ({m.ActiveAdapterName}): ↓ {SystemMonitorService.FormatSpeedReadable(m.NetDownloadBytesPerSec)}  ↑ {SystemMonitorService.FormatSpeedReadable(m.NetUploadBytesPerSec)}\n" +
            "Click for full details & QuickBar Settings";

        _statsPillWindow?.UpdateMetrics(m);
        _systemFlyout?.UpdateMetrics(m);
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
        bar.Width = Math.Max(2.0, clamped / 100.0 * 24.0);
    }

    private void UpdateTrayState(bool? micMutedOverride = null)
    {
        bool muted = micMutedOverride ?? _audio.GetSnapshot().IsMicMuted;
        string hk = HotkeyService.FormatHotkey(_settings.Current.HotkeyModifiers, _settings.Current.HotkeyKey);
        _tray.UpdateState(
            muted,
            hk,
            Visibility == Visibility.Visible,
            _settings.Current.DockInTaskbar,
            _settings.Current.LockPosition,
            _display.IsKeepAwakeEnabled,
            _settings.IsStartWithWindowsEnabled());
    }

    private void ShowToast(string text, bool isAlert = false)
    {
        ToastText.Text = text;
        ToastBadge.BorderBrush = (WpfBrush)FindResource(isAlert ? "AccentRedBrush" : "LiquidGlassBorderBrush");
        ToastText.Foreground = (WpfBrush)FindResource(isAlert ? "AccentRedBrush" : "TextPrimaryBrush");

        if (_isVerticalLayout && _currentTaskbar.HasValue)
        {
            bool rightEdge = _currentTaskbar.Value.Edge == TaskbarEdge.Right;
            ToastPopup.Placement = rightEdge
                ? System.Windows.Controls.Primitives.PlacementMode.Left
                : System.Windows.Controls.Primitives.PlacementMode.Right;
            ToastPopup.HorizontalOffset = rightEdge ? -8 : 8;
            ToastPopup.VerticalOffset = Math.Max(0, (ControlsCapsule.ActualHeight - 28) / 2.0);
        }
        else
        {
            var wa = WindowHelper.GetWorkAreaDipForWindow(this);
            bool nearTop = (Top - wa.Top) < 55;
            ToastPopup.Placement = nearTop
                ? System.Windows.Controls.Primitives.PlacementMode.Bottom
                : System.Windows.Controls.Primitives.PlacementMode.Top;
            ToastPopup.VerticalOffset = nearTop ? 8 : -8;
            ToastPopup.HorizontalOffset = Math.Max(0, (ControlsCapsule.ActualWidth - 96) / 2.0);
        }

        ToastPopup.IsOpen = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void OnGlobalMicHotkeyPressed()
    {
        Dispatcher.BeginInvoke(ToggleMicWithToast);
    }

    private void ToggleMicWithToast()
    {
        bool muted = _audio.ToggleMicMute();
        ShowToast(muted ? "MIC MUTED" : "MIC LIVE", isAlert: muted);
    }

    private void ToggleBarVisibility()
    {
        if (Visibility == Visibility.Visible)
        {
            _userHidden = true;
            CloseAllFlyouts();
            Hide();
            _statsPillWindow?.Hide();
        }
        else
        {
            _userHidden = false;
            _hiddenForFullscreen = false;
            Show();
            Topmost = true;
            bool anyStats = _settings.Current.ShowSystemStats || _settings.Current.ShowNetworkStats;
            SyncSplitStatsWindow(_settings.Current.DockInTaskbar && _settings.Current.SplitTaskbarPills && anyStats);
            if (_settings.Current.DockInTaskbar)
            {
                WindowHelper.EnsureTopmostAboveTaskbar(this);
            }
        }
        UpdateTrayState();
    }

    // --- Button Clicks & Scroll Wheels ---

    private void OnMicButtonClick(object sender, RoutedEventArgs e)
    {
        ToggleMicWithToast();
    }

    private void OnMicMouseWheel(object sender, MouseWheelEventArgs e)
    {
        float delta = e.Delta > 0 ? 0.05f : -0.05f;
        _audio.AdjustMicVolume(delta);
        var snap = _audio.GetSnapshot();
        ShowToast($"MIC {Math.Round(snap.MicVolume * 100)}%");
        e.Handled = true;
    }

    private void OnSpeakerButtonClick(object sender, RoutedEventArgs e)
    {
        bool muted = _audio.ToggleSpeakerMute();
        var snap = _audio.GetSnapshot();
        ShowToast(muted ? "SOUND MUTED" : $"VOL {Math.Round(snap.SpeakerVolume * 100)}%", isAlert: muted);
    }

    private void OnSpeakerMouseWheel(object sender, MouseWheelEventArgs e)
    {
        float delta = e.Delta > 0 ? 0.04f : -0.04f;
        _audio.AdjustSpeakerVolume(delta);
        var snap = _audio.GetSnapshot();
        ShowToast($"VOL {Math.Round(snap.SpeakerVolume * 100)}%");
        e.Handled = true;
    }

    private void OnMoonMouseWheel(object sender, MouseWheelEventArgs e)
    {
        int delta = e.Delta > 0 ? 6 : -6;
        _display.AdjustAllBrightness(delta);
        ShowToast(delta > 0 ? "BRIGHTNESS +" : "BRIGHTNESS -");
        e.Handled = true;
    }

    private void OnAudioChevronClick(object sender, RoutedEventArgs e)
    {
        if ((DateTime.UtcNow - _audioFlyoutClosedUtc).TotalMilliseconds < 250) return;
        if (_audioFlyout != null)
        {
            _audioFlyout.SafeClose();
            return;
        }

        CloseAllFlyouts();
        var flyout = new AudioFlyoutWindow(_audio);
        _audioFlyout = flyout;
        flyout.Closed += (_, _) =>
        {
            _audioFlyout = null;
            _audioFlyoutClosedUtc = DateTime.UtcNow;
        };

        var anchor = sender is FrameworkElement fe ? fe : SpeakerButton;
        ShowFlyoutAnchored(flyout, anchor);
    }

    private void OnMoonButtonClick(object sender, RoutedEventArgs e)
    {
        if ((DateTime.UtcNow - _displayFlyoutClosedUtc).TotalMilliseconds < 250) return;
        if (_displayFlyout != null)
        {
            _displayFlyout.SafeClose();
            return;
        }

        CloseAllFlyouts();
        var flyout = new DisplayFlyoutWindow(_display, () =>
        {
            Dispatcher.BeginInvoke(() => OpenSystemFlyout(ControlsCapsule));
        });
        _displayFlyout = flyout;
        flyout.Closed += (_, _) =>
        {
            _displayFlyout = null;
            _displayFlyoutClosedUtc = DateTime.UtcNow;
        };

        ShowFlyoutAnchored(flyout, MoonButton);
    }

    private void OnSystemButtonClick(object sender, RoutedEventArgs e)
    {
        var anchor = sender is FrameworkElement fe ? fe : StatsCapsule;
        OpenSystemFlyoutFromWindow(this, anchor);
    }

    private void OpenSystemFlyout(FrameworkElement anchor) => OpenSystemFlyoutFromWindow(this, anchor);

    private void OpenSystemFlyoutFromWindow(Window anchorWindow, FrameworkElement anchor)
    {
        if ((DateTime.UtcNow - _systemFlyoutClosedUtc).TotalMilliseconds < 250) return;
        if (_systemFlyout != null)
        {
            _systemFlyout.SafeClose();
            return;
        }

        CloseAllFlyouts();
        var flyout = new SystemFlyoutWindow(
            _settings,
            _latestMetrics,
            ApplySettings,
            ResetPositionToDefault,
            ExitApplication);
        _systemFlyout = flyout;
        flyout.Closed += (_, _) =>
        {
            _systemFlyout = null;
            _systemFlyoutClosedUtc = DateTime.UtcNow;
        };

        ShowFlyoutAnchored(flyout, anchorWindow, anchor);
    }

    private void ShowFlyoutAnchored(Window flyout, FrameworkElement anchorElement) =>
        ShowFlyoutAnchored(flyout, this, anchorElement);

    private void ShowFlyoutAnchored(Window flyout, Window anchorWindow, FrameworkElement anchorElement)
    {
        void Reposition()
        {
            if (!flyout.IsLoaded || !flyout.IsVisible) return;
            var anchorPt = anchorElement.TranslatePoint(
                new WpfPoint(anchorElement.ActualWidth / 2.0, anchorElement.ActualHeight / 2.0),
                anchorWindow);

            WindowHelper.PositionFlyout(
                flyout,
                anchorWindow,
                anchorPt.X,
                anchorPt.Y,
                _settings.Current.DockInTaskbar,
                _currentTaskbar?.Edge);
        }

        // Re-clamp automatically when async content (like DDC/CI monitor sliders) expands the flyout
        flyout.SizeChanged += (_, _) => Reposition();

        flyout.Opacity = 0;
        flyout.Show();
        Reposition();
        flyout.Opacity = 1;
        flyout.Activate();
    }

    private void CloseAllFlyouts()
    {
        _audioFlyout?.SafeClose();
        _displayFlyout?.SafeClose();
        _systemFlyout?.SafeClose();
    }

    // --- Manual Zero-Focus-Steal Dragging (Rail-Locked in Taskbar OR Free Floating) ---

    private void OnCapsuleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.Current.LockPosition) return;
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;

        _isPointerDown = true;
        _isDragging = false;
        _dragStartCursorDip = WindowHelper.GetCursorPositionDip(this);
        _dragStartLeft = Left;
        _dragStartTop = Top;
        _dragCaptureElement = sender as FrameworkElement;
        _dragCaptureElement?.CaptureMouse();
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
            CloseAllFlyouts();
        }

        if (_isDragging)
        {
            if (_settings.Current.DockInTaskbar && _currentTaskbar.HasValue)
            {
                var tb = _currentTaskbar.Value;
                if (tb.IsVertical)
                {
                    // Slide smoothly up/down along the vertical taskbar rail
                    double minTop = tb.BoundsDip.Top + 4;
                    double maxTop = Math.Max(minTop, tb.BoundsDip.Bottom - ActualHeight - 4);
                    Top = Math.Clamp(_dragStartTop + dy, minTop, maxTop);
                }
                else
                {
                    // Slide smoothly left/right along the horizontal taskbar rail
                    double minLeft = tb.BoundsDip.Left + 4;
                    double maxLeft = Math.Max(minLeft, tb.BoundsDip.Right - ActualWidth - 4);
                    Left = Math.Clamp(_dragStartLeft + dx, minLeft, maxLeft);
                }
            }
            else
            {
                Left = _dragStartLeft + dx;
                Top = _dragStartTop + dy;
            }
        }
    }

    private void OnCapsuleMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPointerDown) return;

        _isPointerDown = false;
        if (_dragCaptureElement?.IsMouseCaptured == true)
        {
            _dragCaptureElement.ReleaseMouseCapture();
        }
        _dragCaptureElement = null;

        if (_isDragging)
        {
            _isDragging = false;
            if (_settings.Current.DockInTaskbar && _currentTaskbar.HasValue)
            {
                _settings.Current.TaskbarDockOffset = _currentTaskbar.Value.IsVertical ? Top : Left;
                _settings.Save();
                WindowHelper.EnsureTopmostAboveTaskbar(this);
            }
            else
            {
                SnapToWorkAreaEdges();
                SaveFloatingPosition();
            }
        }
        e.Handled = true;
    }

    private void OnCapsuleMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        OpenSystemFlyout(ControlsCapsule);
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

    private void ExitApplication()
    {
        CloseAllFlyouts();
        System.Windows.Application.Current.Shutdown();
    }
}
