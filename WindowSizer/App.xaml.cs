using System;
using System.Windows;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using WindowSizer.Services;
using System.Windows.Media;

namespace WindowSizer;

public partial class App : Application
{
    private MainWindow? _mainWindow;

    internal static bool IsPortable { get; private set; }
    private Mutex? _instance;
    private EventWaitHandle? _show;
    private RegisteredWaitHandle? _showWait;
    private bool _ownsInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        IsPortable = e.Args.Contains("--portable", StringComparer.OrdinalIgnoreCase);
        var storage = new StorageService(IsPortable ? Path.Combine(AppContext.BaseDirectory, "WindowSizerData") : null);
        var profile = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(storage.SettingsPath).ToUpperInvariant())));
        var key = @"Local\WindowSizer." + profile;
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, key + ".Show");
        _instance = new Mutex(true, key, out _ownsInstance);
        if (!_ownsInstance) { _show.Set(); Shutdown(); return; }

        _mainWindow = new MainWindow(storage);
        MainWindow = _mainWindow;
        _showWait = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) =>
        {
            if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(() => _mainWindow.ShowFromTray());
        }, null, Timeout.Infinite, false);
        _mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _show?.Dispose();
        if (_ownsInstance) _instance?.ReleaseMutex();
        _instance?.Dispose();
        base.OnExit(e);
    }

    public void ApplyTheme(string theme)
    {
        var rd = Resources;
        switch (theme?.ToLowerInvariant())
        {
            case "light":
                Set("WindowBackground", "#f5f6f8");
                Set("CardBackground", "#ffffff");
                Set("CardBorder", "#e2e5eb");
                Set("Foreground", "#13141a");
                Set("ForegroundSecondary", "#5b6070");
                Set("ForegroundMuted", "#8c91a0");
                Set("Accent", "#2563eb");
                Set("AccentHover", "#3b82f6");
                Set("AccentForeground", "#ffffff");
                Set("Danger", "#dc2626");
                Set("DangerHover", "#ef4444");
                Set("Success", "#10b981");
                Set("ButtonBackground", "#eef0f4");
                Set("ButtonBackgroundHover", "#e2e5eb");
                Set("InputBackground", "#ffffff");
                Set("InputBorder", "#d8dbe2");
                Set("GridRowAlt", "#f7f8fa");
                Set("GridRowHover", "#eef0f4");
                Set("TabActive", "#ffffff");
                Set("TabInactiveText", "#5b6070");
                break;

            case "oled":
                Set("WindowBackground", "#000000");
                Set("CardBackground", "#0a0a0a");
                Set("CardBorder", "#1c1c1c");
                Set("Foreground", "#ededed");
                Set("ForegroundSecondary", "#7a7a7a");
                Set("ForegroundMuted", "#4a4a4a");
                Set("Accent", "#3b82f6");
                Set("AccentHover", "#60a5fa");
                Set("AccentForeground", "#ffffff");
                Set("Danger", "#dc2626");
                Set("DangerHover", "#ef4444");
                Set("Success", "#10b981");
                Set("ButtonBackground", "#0f0f0f");
                Set("ButtonBackgroundHover", "#1a1a1a");
                Set("InputBackground", "#000000");
                Set("InputBorder", "#1c1c1c");
                Set("GridRowAlt", "#080808");
                Set("GridRowHover", "#141414");
                Set("TabActive", "#0a0a0a");
                Set("TabInactiveText", "#7a7a7a");
                break;

            case "dark":
            default:
                Set("WindowBackground", "#0f1117");
                Set("CardBackground", "#1a1d27");
                Set("CardBorder", "#2a2e3a");
                Set("Foreground", "#e6e8ee");
                Set("ForegroundSecondary", "#8b8f9d");
                Set("ForegroundMuted", "#5a5e6b");
                Set("Accent", "#3b82f6");
                Set("AccentHover", "#60a5fa");
                Set("AccentForeground", "#ffffff");
                Set("Danger", "#dc2626");
                Set("DangerHover", "#ef4444");
                Set("Success", "#10b981");
                Set("ButtonBackground", "#262a36");
                Set("ButtonBackgroundHover", "#323744");
                Set("InputBackground", "#11141c");
                Set("InputBorder", "#2a2e3a");
                Set("GridRowAlt", "#161922");
                Set("GridRowHover", "#212532");
                Set("TabActive", "#1a1d27");
                Set("TabInactiveText", "#8b8f9d");
                break;
        }

        void Set(string key, string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex)!;
            rd[key] = new SolidColorBrush(color);
        }
    }
}
