using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using ClipboardHistory.Models;
using ClipboardHistory.Services;
using ClipboardHistory.ViewModels;

namespace ClipboardHistory;

public partial class MainWindow : Window
{
    // Win32 for window management
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern System.IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(System.IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(System.IntPtr hWnd, int nCmdShow);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(System.IntPtr hWnd, out uint lpdwProcessId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    // Win32 for keyboard simulation (后备方案)
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, System.UIntPtr dwExtraInfo);

    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;
    private const byte VK_CONTROL = 0x11;
    private const byte VK_V = 0x56;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private System.IntPtr _targetHwnd = System.IntPtr.Zero;

    private readonly HotkeyService _hotkey;
    private readonly ClipboardMonitorService _monitor;
    private readonly MainViewModel _viewModel;
    private bool _isExiting;

    private enum ResizeDirection { None, N, S, E, W, NE, NW, SE, SW }
    private ResizeDirection _currentResizeDir = ResizeDirection.None;
    private System.Windows.Point _resizeStartPoint;
    private System.Windows.Rect _resizeStartRect;

    public MainWindow(DatabaseService db, ClipboardMonitorService monitor, SettingsService settings)
    {
        InitializeComponent();
        _viewModel = new MainViewModel(db, settings);
        DataContext = _viewModel;
        _monitor = monitor;
        _monitor.ClipboardUpdated += OnClipboardUpdated;
        _hotkey = new HotkeyService(this);
        _hotkey.HotkeyPressed += ToggleVisibility;
        _monitor.Start();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Hide();

    private void ToggleVisibility()
    {
        if (_isExiting) return;
        if (Visibility == Visibility.Visible)
            Hide();
        else
        {
            // 保存按 Alt+V 时正在使用的窗口句柄
            _targetHwnd = GetForegroundWindow();  // 保存目标窗口
            Show();
            _viewModel.Refresh();  // 刷新列表
        }
    }

    private void OnClipboardUpdated()
    {
        Dispatcher.Invoke(() => {
            if (Visibility == Visibility.Visible) _viewModel.Refresh();
        });
    }

    // ===== 点击即复制 + 自动粘贴 =====
    private void ItemBorder_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ClipboardItem item)
            _ = CopyAndPasteAsync(item); // fire-and-forget 异步
    }

    private async System.Threading.Tasks.Task CopyAndPasteAsync(ClipboardItem item)
    {
        try
        {
            // 1. 复制到本机剪贴板
            if (item.ContentType == "Text" && item.TextContent != null)
                System.Windows.Clipboard.SetText(item.TextContent);
            else if (item.ContentType == "Image" && item.ImagePath != null)
            {
                var img = ClipboardMonitorService.LoadImage(item.ImagePath);
                if (img != null) System.Windows.Clipboard.SetImage(img);
            }

            // 2. 用 WPF Hide 隐藏（保持 Visibility 状态同步）
            await Dispatcher.InvokeAsync(() => Hide());

            // 3. 等待焦点恢复
            await System.Threading.Tasks.Task.Delay(30);

            // 4. 强制激活目标窗口
            if (_targetHwnd != System.IntPtr.Zero)
            {
                uint curThread = GetCurrentThreadId();
                uint tgtThread = GetWindowThreadProcessId(_targetHwnd, out _);
                if (tgtThread != curThread)
                    AttachThreadInput(curThread, tgtThread, true);
                SetForegroundWindow(_targetHwnd);
                if (tgtThread != curThread)
                    AttachThreadInput(curThread, tgtThread, false);
            }

            // 5. 发送 Ctrl+V
            try
            {
                System.Windows.Forms.SendKeys.SendWait("^(v)");
            }
            catch
            {
                keybd_event(VK_CONTROL, 0, 0, System.UIntPtr.Zero);
                keybd_event(VK_V, 0, 0, System.UIntPtr.Zero);
                keybd_event(VK_V, 0, KEYEVENTF_KEYUP, System.UIntPtr.Zero);
                keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, System.UIntPtr.Zero);
            }

            // 6. 重新显示剪贴板窗口（不关闭）
            await System.Threading.Tasks.Task.Delay(10);
            await Dispatcher.InvokeAsync(() => {
                Show();
                Topmost = true;
                _viewModel.Refresh();
            });
        }
        catch
        {
            try { Dispatcher.Invoke(() => { Show(); Topmost = true; }); } catch { }
        }
    }
    private void MainContent_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        Cursor = System.Windows.Input.Cursors.Arrow;
    }

    // ===== ⋮ 按钮左键弹出菜单 =====
    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.ContextMenu != null)
        {
            btn.ContextMenu.PlacementTarget = btn;
            btn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            btn.ContextMenu.IsOpen = true;
            e.Handled = true;
        }
    }

    // ===== 窗口拖拽 =====
    private void HeaderBorder_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
        {
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized 
                    ? WindowState.Normal : WindowState.Maximized;
                return;
            }
            DragMove();
        }
    }

    // ===== 窗口缩放 =====
    private void ResizeBorder_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        if (sender is not FrameworkElement el) return;

        _currentResizeDir = (el.Tag as string) switch
        {
            "N"  => ResizeDirection.N,  "S"  => ResizeDirection.S,
            "E"  => ResizeDirection.E,  "W"  => ResizeDirection.W,
            "NE" => ResizeDirection.NE, "NW" => ResizeDirection.NW,
            "SE" => ResizeDirection.SE, "SW" => ResizeDirection.SW,
            _ => ResizeDirection.None
        };
        if (_currentResizeDir == ResizeDirection.None) return;

        _resizeStartPoint = PointToScreen(e.GetPosition(this));
        _resizeStartRect = new System.Windows.Rect(Left, Top, Width, Height);

        System.Windows.Input.Mouse.Capture((IInputElement)sender);
        PreviewMouseMove += ResizeWindow_PreviewMouseMove;
        PreviewMouseUp += ResizeWindow_PreviewMouseUp;
        e.Handled = true;
    }

    private void ResizeWindow_PreviewMouseMove(object? sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_currentResizeDir == ResizeDirection.None) return;

        var cur = PointToScreen(e.GetPosition(this));
        double dx = cur.X - _resizeStartPoint.X;
        double dy = cur.Y - _resizeStartPoint.Y;

        double l = _resizeStartRect.Left, t = _resizeStartRect.Top;
        double w = _resizeStartRect.Width, h = _resizeStartRect.Height;

        if (_currentResizeDir is ResizeDirection.E or ResizeDirection.NE or ResizeDirection.SE)
            w = Math.Max(MinWidth, _resizeStartRect.Width + dx);
        if (_currentResizeDir is ResizeDirection.W or ResizeDirection.NW or ResizeDirection.SW)
        { var nw = _resizeStartRect.Width - dx; if (nw >= MinWidth) { l = _resizeStartRect.Left + dx; w = nw; } }
        if (_currentResizeDir is ResizeDirection.S or ResizeDirection.SE or ResizeDirection.SW)
            h = Math.Max(MinHeight, _resizeStartRect.Height + dy);
        if (_currentResizeDir is ResizeDirection.N or ResizeDirection.NE or ResizeDirection.NW)
        { var nh = _resizeStartRect.Height - dy; if (nh >= MinHeight) { t = _resizeStartRect.Top + dy; h = nh; } }

        Left = l; Top = t; Width = w; Height = h;
    }

    private void ResizeWindow_PreviewMouseUp(object? sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _currentResizeDir = ResizeDirection.None;
        PreviewMouseMove -= ResizeWindow_PreviewMouseMove;
        PreviewMouseUp -= ResizeWindow_PreviewMouseUp;
        System.Windows.Input.Mouse.Capture(null);
    }

    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Minimized) { Hide(); WindowState = WindowState.Normal; }
        base.OnStateChanged(e);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { e.Cancel = true; Hide(); }

    public void Shutdown()
    {
        _isExiting = true;
        _monitor.Stop(); _hotkey.Dispose(); _monitor.Dispose();
        Close();
    }
}

