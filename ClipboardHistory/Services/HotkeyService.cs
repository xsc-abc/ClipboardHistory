using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ClipboardHistory.Services;

public class HotkeyService : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const int HOTKEY_ID = 9000;
    private const uint MOD_ALT = 0x0001;
    private const uint VK_V = 0x56;

    private readonly IntPtr _hWnd;
    private HwndSource? _source;

    public event Action? HotkeyPressed;

    public HotkeyService(Window window)
    {
        _hWnd = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(_hWnd);
        _source?.AddHook(WndProc);

        if (!RegisterHotKey(_hWnd, HOTKEY_ID, MOD_ALT, VK_V))
        {
            // Fallback: try Alt+Shift+V
            const uint MOD_SHIFT = 0x0004;
            RegisterHotKey(_hWnd, HOTKEY_ID + 1, MOD_ALT | MOD_SHIFT, VK_V);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_HOTKEY = 0x0312;
        if (msg == WM_HOTKEY && (wParam.ToInt32() == HOTKEY_ID || wParam.ToInt32() == HOTKEY_ID + 1))
        {
            HotkeyPressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterHotKey(_hWnd, HOTKEY_ID);
        UnregisterHotKey(_hWnd, HOTKEY_ID + 1);
        if (_source != null)
        {
            _source.RemoveHook(WndProc);
            _source = null;
        }
    }
}
