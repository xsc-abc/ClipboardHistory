using System.Text.Json;
using ClipboardHistory.Models;
using System.IO;

namespace ClipboardHistory.Services;

public class SettingsService
{
    private readonly string _settingsPath;
    private AppSettings _settings;

    public AppSettings Settings => _settings;

    public SettingsService()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClipboardHistory");
        Directory.CreateDirectory(folder);
        _settingsPath = Path.Combine(folder, "settings.json");
        _settings = Load();
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                var json = File.ReadAllText(_settingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        var json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_settingsPath, json);
    }

    public void SetTimeLimit(int days)
    {
        _settings.UseTimeLimit = true;
        _settings.StorageDays = Math.Clamp(days, 1, 30);
        Save();
    }

    public void SetCountLimit(int maxCount)
    {
        _settings.UseTimeLimit = false;
        _settings.MaxItems = Math.Clamp(maxCount, 10, 1000);
        Save();
    }
}

