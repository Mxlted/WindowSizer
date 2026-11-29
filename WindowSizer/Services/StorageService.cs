using System;
using System.IO;
using System.Text.Json;
using WindowSizer.Models;

namespace WindowSizer.Services;

public sealed class StorageService
{
    private readonly string _settingsPath;
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true
    };

    public StorageService(string? folder = null)
    {
        folder ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowSizer");
        _settingsPath = Path.Combine(folder, "settings.json");
    }

    public string SettingsPath => _settingsPath;

    public AppSettings Load()
    {
        if (!File.Exists(_settingsPath)) return AppSettings.CreateDefault();
        var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath), Options)
            ?? throw new JsonException("The settings file is empty.");
        settings.SizePresets ??= AppSettings.CreateDefault().SizePresets;
        settings.LayoutPresets ??= [];
        settings.Hotkeys ??= AppSettings.CreateDefault().Hotkeys;
        settings.SizePresets.RemoveAll(p => p is null || p.Width <= 0 || p.Height <= 0);
        settings.LayoutPresets.RemoveAll(p => p is null || string.IsNullOrWhiteSpace(p.Id) || p.Width <= 0 || p.Height <= 0);
        settings.AutoRefreshIntervalSeconds = Math.Clamp(settings.AutoRefreshIntervalSeconds, 0, 60);
        return settings;
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        var temp = _settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
            File.Move(temp, _settingsPath, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
