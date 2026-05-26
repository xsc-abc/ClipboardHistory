using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using ClipboardHistory.Models;
using System.IO;

namespace ClipboardHistory.Services;

public class ClipboardMonitorService : IDisposable
{
    private readonly DatabaseService _db;
    private readonly System.Windows.Threading.DispatcherTimer _timer;
    private string _lastHash = "";
    private bool _isMonitoring;
    private readonly string _imageFolder;

    public event Action? ClipboardUpdated;

    public ClipboardMonitorService(DatabaseService db)
    {
        _db = db;
        _imageFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClipboardHistory", "Images");
        Directory.CreateDirectory(_imageFolder);

        _timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _timer.Tick += OnTimerTick;
    }

    public void Start()
    {
        if (_isMonitoring) return;
        _isMonitoring = true;
        _timer.Start();
    }

    public void Stop()
    {
        _isMonitoring = false;
        _timer.Stop();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        try
        {
            // Check text
            if (System.Windows.Clipboard.ContainsText())
            {
                var text = System.Windows.Clipboard.GetText();
                var hash = ComputeHash(text);
                if (hash != _lastHash && !_db.Exists(hash))
                {
                    _lastHash = hash;
                    var item = new ClipboardItem
                    {
                        ContentType = "Text",
                        TextContent = text,
                        ContentHash = hash
                    };
                    _db.Insert(item);
                    ClipboardUpdated?.Invoke();
                    CleanupIfNeeded();
                }
            }
            // Check image
            else if (System.Windows.Clipboard.ContainsImage())
            {
                try
                {
                    var image = System.Windows.Clipboard.GetImage();
                    if (image != null)
                    {
                        var hash = ComputeImageHash(image);
                        if (hash != _lastHash && !_db.Exists(hash))
                        {
                            _lastHash = hash;
                            var fileName = $"{Guid.NewGuid():N}.png";
                            var filePath = Path.Combine(_imageFolder, fileName);
                            SaveBitmapSourceToPng(image, filePath);

                            var item = new ClipboardItem
                            {
                                ContentType = "Image",
                                ImagePath = filePath,
                                ContentHash = hash
                            };
                            _db.Insert(item);
                            ClipboardUpdated?.Invoke();
                            CleanupIfNeeded();
                        }
                    }
                }
                catch
                {
                    // Image clipboard access may fail transiently
                }
            }
        }
        catch
        {
            // Ignore clipboard access errors
        }
    }

    private void CleanupIfNeeded()
    {
        // Cleanup is triggered after insert - settings check would be done externally
    }

    private static string ComputeHash(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }

    private static string ComputeImageHash(BitmapSource image)
    {
        var stride = image.PixelWidth * 4;
        var pixels = new byte[stride * image.PixelHeight];
        image.CopyPixels(pixels, stride, 0);
        var hash = SHA256.HashData(pixels);
        return Convert.ToHexString(hash);
    }

    private static void SaveBitmapSourceToPng(BitmapSource source, string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Create);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        encoder.Save(fs);
    }

    public static BitmapSource? LoadImage(string imagePath)
    {
        if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
            return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(imagePath);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch { return null; }
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
    }
}

