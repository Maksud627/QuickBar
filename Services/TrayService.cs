using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace QuickBar.Services;

public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ToolStripMenuItem _micItem;
    private readonly Forms.ToolStripMenuItem _visibilityItem;
    private readonly Forms.ToolStripMenuItem _dockItem;
    private readonly Forms.ToolStripMenuItem _lockItem;
    private readonly Forms.ToolStripMenuItem _keepAwakeItem;
    private readonly Forms.ToolStripMenuItem _startupItem;

    private Icon? _liveIcon;
    private Icon? _mutedIcon;
    private bool _disposed;

    public event Action? ToggleMicRequested;
    public event Action? ToggleVisibilityRequested;
    public event Action<bool>? DockInTaskbarToggled;
    public event Action? ResetPositionRequested;
    public event Action<bool>? LockPositionToggled;
    public event Action? KeepAwakeToggled;
    public event Action<bool>? StartWithWindowsToggled;
    public event Action? ExitRequested;

    public TrayService()
    {
        _liveIcon = CreateMicIcon(muted: false);
        _mutedIcon = CreateMicIcon(muted: true);

        var menu = new Forms.ContextMenuStrip();

        _micItem = new Forms.ToolStripMenuItem("Mute Microphone");
        _micItem.Click += (_, _) => ToggleMicRequested?.Invoke();

        _visibilityItem = new Forms.ToolStripMenuItem("Hide QuickBar");
        _visibilityItem.Click += (_, _) => ToggleVisibilityRequested?.Invoke();

        _dockItem = new Forms.ToolStripMenuItem("Dock in Taskbar") { CheckOnClick = true };
        _dockItem.Click += (_, _) => DockInTaskbarToggled?.Invoke(_dockItem.Checked);

        var resetItem = new Forms.ToolStripMenuItem("Reset Position");
        resetItem.Click += (_, _) => ResetPositionRequested?.Invoke();

        _lockItem = new Forms.ToolStripMenuItem("Lock Position") { CheckOnClick = true };
        _lockItem.Click += (_, _) => LockPositionToggled?.Invoke(_lockItem.Checked);

        _keepAwakeItem = new Forms.ToolStripMenuItem("Keep Awake (Caffeine)");
        _keepAwakeItem.Click += (_, _) => KeepAwakeToggled?.Invoke();

        _startupItem = new Forms.ToolStripMenuItem("Start with Windows") { CheckOnClick = true };
        _startupItem.Click += (_, _) => StartWithWindowsToggled?.Invoke(_startupItem.Checked);

        var exitItem = new Forms.ToolStripMenuItem("Exit QuickBar");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(_micItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_visibilityItem);
        menu.Items.Add(_dockItem);
        menu.Items.Add(resetItem);
        menu.Items.Add(_lockItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_keepAwakeItem);
        menu.Items.Add(_startupItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _liveIcon,
            Text = "QuickBar — Mic Live",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                ToggleVisibilityRequested?.Invoke();
            }
            else if (e.Button == Forms.MouseButtons.Middle)
            {
                ToggleMicRequested?.Invoke();
            }
        };
    }

    public void UpdateState(bool isMicMuted, string hotkeyLabel, bool isBarVisible, bool isDockedInTaskbar, bool isLocked, bool isKeepAwake, bool isStartWithWindows)
    {
        if (_disposed) return;

        _notifyIcon.Icon = isMicMuted ? _mutedIcon : _liveIcon;
        string status = isMicMuted ? "MUTED" : "LIVE";
        string tip = $"QuickBar — Mic {status} ({hotkeyLabel})";
        _notifyIcon.Text = tip.Length > 63 ? tip[..63] : tip;

        _micItem.Text = isMicMuted
            ? $"Unmute Microphone ({hotkeyLabel})"
            : $"Mute Microphone ({hotkeyLabel})";
        _visibilityItem.Text = isBarVisible ? "Hide QuickBar" : "Show QuickBar";
        _dockItem.Checked = isDockedInTaskbar;
        _lockItem.Checked = isLocked;
        _keepAwakeItem.Checked = isKeepAwake;
        _startupItem.Checked = isStartWithWindows;
    }

    private static Icon CreateMicIcon(bool muted)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // Background badge circle
        var bgColor = muted ? Color.FromArgb(235, 220, 48, 62) : Color.FromArgb(235, 28, 34, 48);
        var borderColor = muted ? Color.FromArgb(255, 255, 110, 120) : Color.FromArgb(255, 56, 217, 150);

        using (var bgBrush = new SolidBrush(bgColor))
        {
            g.FillEllipse(bgBrush, 1, 1, 30, 30);
        }
        using (var borderPen = new Pen(borderColor, 2f))
        {
            g.DrawEllipse(borderPen, 2, 2, 28, 28);
        }

        // Microphone capsule
        var fgColor = Color.White;
        using var fgBrush = new SolidBrush(fgColor);
        using var fgPen = new Pen(fgColor, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };

        // Mic head
        using (var path = CreateRoundedRect(12, 6, 8, 12, 4))
        {
            g.FillPath(fgBrush, path);
        }
        // Mic arc
        g.DrawArc(fgPen, 9, 10, 14, 12, 0, 180);
        // Stem & base
        g.DrawLine(fgPen, 16, 22, 16, 26);
        g.DrawLine(fgPen, 12, 26, 20, 26);

        if (muted)
        {
            using var slashPen = new Pen(Color.White, 2.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(slashPen, 7, 7, 25, 25);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
    {
        var path = new GraphicsPath();
        float d = r * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _liveIcon?.Dispose();
        _mutedIcon?.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
