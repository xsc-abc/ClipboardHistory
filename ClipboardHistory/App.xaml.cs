using System.Diagnostics;
using System.Drawing;
using System.Windows;
using ClipboardHistory.Services;

namespace ClipboardHistory;

public partial class App : System.Windows.Application
{
    private MainWindow? _mainWindow;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private DatabaseService? _db;
    private ClipboardMonitorService? _monitor;
    private SettingsService? _settings;

    protected override void OnStartup(StartupEventArgs e)
    {
        // 单实例检查
        string mutexName = "ClipboardHistoryApp_{5E8F9D3A-7B1C-4A2D-9E6F-8C1D3B5A7E9F}";
        var mutex = new System.Threading.Mutex(true, mutexName, out bool createdNew);

        if (!createdNew)
        {
            // 已有实例在运行，静默退出
            Environment.Exit(0);
        }

        base.OnStartup(e);

        _db = new DatabaseService();
        _settings = new SettingsService();
        _monitor = new ClipboardMonitorService(_db);

        _mainWindow = new MainWindow(_db, _monitor, _settings);

        SetupTrayIcon();
        PerformCleanup();

        // Keep mutex alive
        _mutex = mutex;  // Keep alive until app exits
    }

    private System.Threading.Mutex? _mutex;

    private void SetupTrayIcon()
    {
        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = CreateAppIcon(),
            Text = "���贴板历史 - Alt+V 打开",
            Visible = true
        };

        var contextMenu = new System.Windows.Forms.ContextMenuStrip();
        
        var showItem = new System.Windows.Forms.ToolStripMenuItem("打开剪贴板 (Alt+V)");
        showItem.Click += (_, _) => ShowWindow();
        contextMenu.Items.Add(showItem);

        contextMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());

        var exitItem = new System.Windows.Forms.ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => ExitApplication();
        contextMenu.Items.Add(exitItem);

        _trayIcon.ContextMenuStrip = contextMenu;
        _trayIcon.DoubleClick += (_, _) => ShowWindow();
    }

    private void ShowWindow()
    {
        if (_mainWindow == null) return;
        _mainWindow.Show();
        _mainWindow.Activate();
        _mainWindow.Focus();
        _mainWindow.Topmost = true;
        _mainWindow.WindowState = WindowState.Normal;
    }

    private void PerformCleanup()
    {
        if (_settings == null || _db == null) return;
        var s = _settings.Settings;
        if (s.UseTimeLimit)
            _db.CleanupByDays(s.StorageDays);
        else
            _db.CleanupByCount(s.MaxItems);
    }

    private static Icon CreateAppIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using var g = System.Drawing.Graphics.FromImage(bitmap);
        g.Clear(System.Drawing.Color.FromArgb(100, 181, 246));
        var font = new System.Drawing.Font("Segoe UI", 14, System.Drawing.FontStyle.Bold);
        g.DrawString("C", font, System.Drawing.Brushes.White, 8, 6);
        g.DrawRectangle(new System.Drawing.Pen(System.Drawing.Color.White, 2), 6, 8, 20, 22);
        return Icon.FromHandle(bitmap.GetHicon());
    }

    private void ExitApplication()
    {
        if (_mainWindow != null) _mainWindow.Shutdown();
        if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
        if (_monitor != null) _monitor.Dispose();
        _mutex?.Dispose();
        Current.Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
        if (_monitor != null) _monitor.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}



