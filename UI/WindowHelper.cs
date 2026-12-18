using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace QuickBar.UI;

internal enum TaskbarEdge
{
    Bottom,
    Top,
    Left,
    Right
}

internal readonly record struct TaskbarInfo(
    IntPtr Handle,
    Rect BoundsDip,
    Rect TrayNotifyDip,
    Rect ScreenBoundsDip,
    TaskbarEdge Edge,
    bool IsVertical);

internal static class WindowHelper
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;

    public static void ApplyNoActivateToolWindow(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int style = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }

    public static void ApplyToolWindow(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int style = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, style | WS_EX_TOOLWINDOW);
    }

    public static void EnsureTopmostAboveTaskbar(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    public static bool TryGetTaskbarInfo(Visual visual, out TaskbarInfo info)
    {
        info = default;
        IntPtr tbHwnd = FindWindow("Shell_TrayWnd", null);
        if (tbHwnd == IntPtr.Zero || !GetWindowRect(tbHwnd, out var tbRect))
        {
            return false;
        }

        var (sx, sy) = GetDpiScale(visual);
        var tbDip = new Rect(
            tbRect.Left / sx,
            tbRect.Top / sy,
            Math.Max(1, (tbRect.Right - tbRect.Left) / sx),
            Math.Max(1, (tbRect.Bottom - tbRect.Top) / sy));

        var centerPx = new System.Drawing.Point((tbRect.Left + tbRect.Right) / 2, (tbRect.Top + tbRect.Bottom) / 2);
        var screen = Forms.Screen.FromPoint(centerPx);
        var sb = screen.Bounds;
        var screenDip = new Rect(sb.Left / sx, sb.Top / sy, sb.Width / sx, sb.Height / sy);

        bool isVertical = tbDip.Height > tbDip.Width;
        TaskbarEdge edge;
        if (isVertical)
        {
            edge = (tbDip.Left + tbDip.Width / 2.0) < (screenDip.Left + screenDip.Width / 2.0)
                ? TaskbarEdge.Left
                : TaskbarEdge.Right;
        }
        else
        {
            edge = (tbDip.Top + tbDip.Height / 2.0) < (screenDip.Top + screenDip.Height / 2.0)
                ? TaskbarEdge.Top
                : TaskbarEdge.Bottom;
        }

        Rect trayDip = Rect.Empty;
        IntPtr trayHwnd = FindWindowEx(tbHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
        if (trayHwnd != IntPtr.Zero && GetWindowRect(trayHwnd, out var trayRect))
        {
            trayDip = new Rect(
                trayRect.Left / sx,
                trayRect.Top / sy,
                Math.Max(0, (trayRect.Right - trayRect.Left) / sx),
                Math.Max(0, (trayRect.Bottom - trayRect.Top) / sy));
        }

        info = new TaskbarInfo(tbHwnd, tbDip, trayDip, screenDip, edge, isVertical);
        return true;
    }

    public static bool IsFullscreenAppCoveringTaskbar(TaskbarInfo tb)
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == tb.Handle) return false;

        // Ignore desktop shell windows
        var sb = new System.Text.StringBuilder(64);
        GetClassName(fg, sb, sb.Capacity);
        string cls = sb.ToString();
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
        {
            return false;
        }

        if (!GetWindowRect(fg, out var fgRect)) return false;

        var centerPx = new System.Drawing.Point((fgRect.Left + fgRect.Right) / 2, (fgRect.Top + fgRect.Bottom) / 2);
        var screen = Forms.Screen.FromPoint(centerPx).Bounds;

        bool coversScreen =
            fgRect.Left <= screen.Left &&
            fgRect.Top <= screen.Top &&
            fgRect.Right >= screen.Right &&
            fgRect.Bottom >= screen.Bottom;

        return coversScreen;
    }

    public static (double ScaleX, double ScaleY) GetDpiScale(Visual visual)
    {
        var source = PresentationSource.FromVisual(visual);
        if (source?.CompositionTarget != null)
        {
            var m = source.CompositionTarget.TransformToDevice;
            return (m.M11, m.M22);
        }
        return (1.0, 1.0);
    }

    public static Rect GetWorkAreaDipForWindow(Window window)
    {
        var (scaleX, scaleY) = GetDpiScale(window);
        int centerX = (int)Math.Round((window.Left + Math.Max(window.ActualWidth, 48) / 2.0) * scaleX);
        int centerY = (int)Math.Round((window.Top + Math.Max(window.ActualHeight, 48) / 2.0) * scaleY);

        var screen = Forms.Screen.FromPoint(new System.Drawing.Point(centerX, centerY));
        var wa = screen.WorkingArea;
        return new Rect(wa.Left / scaleX, wa.Top / scaleY, wa.Width / scaleX, wa.Height / scaleY);
    }

    public static Rect GetPrimaryWorkAreaDip(Visual visual)
    {
        var (scaleX, scaleY) = GetDpiScale(visual);
        var wa = Forms.Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1920, 1040);
        return new Rect(wa.Left / scaleX, wa.Top / scaleY, wa.Width / scaleX, wa.Height / scaleY);
    }

    public static System.Windows.Point GetCursorPositionDip(Visual visual)
    {
        var (scaleX, scaleY) = GetDpiScale(visual);
        if (GetCursorPos(out var pt))
        {
            return new System.Windows.Point(pt.X / scaleX, pt.Y / scaleY);
        }
        return new System.Windows.Point(0, 0);
    }

    public static void PositionFlyout(
        Window flyout,
        Window anchorPill,
        double anchorCenterXOffset,
        double anchorCenterYOffset,
        bool dockedInTaskbar,
        TaskbarEdge? taskbarEdge = null)
    {
        flyout.UpdateLayout();
        var workArea = GetWorkAreaDipForWindow(anchorPill);

        double fw = flyout.ActualWidth > 0 ? flyout.ActualWidth : flyout.Width;
        double fh = flyout.ActualHeight > 0 ? flyout.ActualHeight : flyout.Height;
        if (double.IsNaN(fw) || fw <= 0) fw = 320;
        if (double.IsNaN(fh) || fh <= 0) fh = 280;

        double left;
        double top;

        if (dockedInTaskbar && taskbarEdge == TaskbarEdge.Right)
        {
            // Open smoothly to the LEFT of the right-edge vertical taskbar
            left = workArea.Right - fw - 4;
            double targetCenterY = anchorPill.Top + anchorCenterYOffset;
            top = Math.Clamp(targetCenterY - fh / 2.0, workArea.Top + 6, Math.Max(workArea.Top + 6, workArea.Bottom - fh - 6));
        }
        else if (dockedInTaskbar && taskbarEdge == TaskbarEdge.Left)
        {
            // Open smoothly to the RIGHT of the left-edge vertical taskbar
            left = workArea.Left + 4;
            double targetCenterY = anchorPill.Top + anchorCenterYOffset;
            top = Math.Clamp(targetCenterY - fh / 2.0, workArea.Top + 6, Math.Max(workArea.Top + 6, workArea.Bottom - fh - 6));
        }
        else
        {
            double targetCenterX = anchorPill.Left + anchorCenterXOffset;
            left = Math.Clamp(targetCenterX - fw / 2.0, workArea.Left + 6, Math.Max(workArea.Left + 6, workArea.Right - fw - 6));

            double pillCenterY = anchorPill.Top + anchorPill.ActualHeight / 2.0;
            double workCenterY = workArea.Top + workArea.Height / 2.0;

            if (pillCenterY >= workCenterY)
            {
                top = anchorPill.Top - fh - 6;
                if (top < workArea.Top + 6)
                {
                    top = anchorPill.Top + anchorPill.ActualHeight + 6;
                }
            }
            else
            {
                top = anchorPill.Top + anchorPill.ActualHeight + 6;
                if (top + fh > workArea.Bottom - 6)
                {
                    top = anchorPill.Top - fh - 6;
                }
            }

            top = Math.Clamp(top, workArea.Top + 6, Math.Max(workArea.Top + 6, workArea.Bottom - fh - 6));
        }

        flyout.Left = left;
        flyout.Top = top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hWndParent, IntPtr hWndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);
}
