using System;
using System.Collections.Generic;

namespace WindowSizer.Models;

public record SizePreset(
    string Id,
    string Name,
    int Width,
    int Height,
    string? Description = null);

public record LayoutPreset(
    string Id,
    string Name,
    int X,
    int Y,
    int Width,
    int Height,
    string? Hotkey = null,
    string? TargetProcessName = null);

public class AppSettings
{
    public List<SizePreset> SizePresets { get; set; } = new();
    public List<LayoutPreset> LayoutPresets { get; set; } = new();
    public string Theme { get; set; } = "Dark";
    public Dictionary<string, string> Hotkeys { get; set; } = new();
    public List<string> DisabledHotkeys { get; set; } = new();
    public int AutoRefreshIntervalSeconds { get; set; } = 2; // 0 = off
    public bool MinimizeToTrayOnClose { get; set; } = false;
    public bool StartMinimized { get; set; } = false;
    public bool RunAtStartup { get; set; } = false;
    public bool HotkeysEnabled { get; set; } = true;

    public static AppSettings CreateDefault()
    {
        return new AppSettings
        {
            Theme = "Dark",
            SizePresets = new List<SizePreset>
            {
                new(Guid.NewGuid().ToString(), "1920 × 1080 (FHD)", 1920, 1080, "Full HD"),
                new(Guid.NewGuid().ToString(), "2560 × 1440 (QHD)", 2560, 1440, "Quad HD"),
                new(Guid.NewGuid().ToString(), "1280 × 720 (HD)", 1280, 720, "HD"),
                new(Guid.NewGuid().ToString(), "800 × 600 (SVGA)", 800, 600, "SVGA"),
                new(Guid.NewGuid().ToString(), "1080 × 1920 (Portrait)", 1080, 1920, "Vertical FHD")
            },
            LayoutPresets = new List<LayoutPreset>(),
            Hotkeys = new Dictionary<string, string>
            {
                { "SnapLeft", "Ctrl+Alt+Left" },
                { "SnapRight", "Ctrl+Alt+Right" },
                { "SnapTop", "Ctrl+Alt+Up" },
                { "SnapBottom", "Ctrl+Alt+Down" },
                { "Center", "Ctrl+Alt+C" },
                { "Maximize", "Ctrl+Alt+M" }
            }
        };
    }
}
