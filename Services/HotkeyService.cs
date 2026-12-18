using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace QuickBar.Services;

public sealed class HotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HotkeyIdMicToggle = 0x5142;

    private HwndSource? _source;
    private IntPtr _hwnd;
    private bool _registered;

    public event Action? MicHotkeyPressed;

    public void Attach(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);
    }

    public bool RegisterMicHotkey(uint modifiers, uint virtualKey)
    {
        Unregister();

        if (_hwnd == IntPtr.Zero || virtualKey == 0)
        {
            return false;
        }

        // MOD_NOREPEAT (0x4000) prevents rapid mute/unmute flickering if held down
        _registered = RegisterHotKey(_hwnd, HotkeyIdMicToggle, modifiers | 0x4000, virtualKey);
        return _registered;
    }

    public void Unregister()
    {
        if (_registered && _hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, HotkeyIdMicToggle);
            _registered = false;
        }
    }

    public static string FormatHotkey(uint modifiers, uint virtualKey)
    {
        if (virtualKey == 0) return "None";

        var parts = new List<string>();
        if ((modifiers & 2) != 0) parts.Add("Ctrl");
        if ((modifiers & 4) != 0) parts.Add("Shift");
        if ((modifiers & 1) != 0) parts.Add("Alt");
        if ((modifiers & 8) != 0) parts.Add("Win");

        var wpfKey = KeyInterop.KeyFromVirtualKey((int)virtualKey);
        parts.Add(FormatKeyName(wpfKey));
        return string.Join(" + ", parts);
    }

    private static string FormatKeyName(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        Key.OemTilde => "`",
        Key.OemMinus => "-",
        Key.OemPlus => "=",
        Key.Space => "Space",
        Key.Pause => "Pause",
        _ => key.ToString()
    };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyIdMicToggle)
        {
            MicHotkeyPressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        _source?.RemoveHook(WndProc);
        _source = null;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
