using System;
using System.IO;
using System.Text.Json;
using WindowSizer.Models;

namespace WindowSizer.Services;

public class StorageService
{
    private readonly string _settingsPath;
    private readonly string _settingsDir;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public StorageService()
    {
        _settingsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WindowSizer");
        _settingsPath = Path.Combine(_settingsDir, "settings.json");
    }

    public string SettingsPath => _settingsPath;

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsPath))
                return AppSettings.CreateDefault();

            var json = File.ReadAllText(_settingsPath);
            if (string.IsNullOrWhiteSpace(json))
                return AppSettings.CreateDefault();

            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            return settings ?? AppSettings.CreateDefault();
        }
        catch
        {
            return AppSettings.CreateDefault();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(_settingsDir);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var tmpPath = _settingsPath + ".tmp";
            File.WriteAllText(tmpPath, json);

            if (File.Exists(_settingsPath))
            {
                File.Replace(tmpPath, _settingsPath, null);
            }
            else
            {
                File.Move(tmpPath, _settingsPath);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
        }
    }
}
