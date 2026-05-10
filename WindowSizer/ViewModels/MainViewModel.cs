using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WindowSizer.Models;
using WindowSizer.Services;

namespace WindowSizer.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly StorageService _storage;
    private readonly WindowService _windowService;
    private readonly HotkeyService _hotkeys;
    private readonly DispatcherTimer _refreshTimer;
    private bool _suppressSave;

    public MainViewModel(StorageService storage, WindowService windowService, HotkeyService hotkeys)
    {
        _storage = storage;
        _windowService = windowService;
        _hotkeys = hotkeys;

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _refreshTimer.Tick += (_, _) => RefreshWindows();

        Windows = new ObservableCollection<WindowInfo>();
        SizePresets = new ObservableCollection<SizePreset>();
        LayoutPresets = new ObservableCollection<LayoutPreset>();
        HotkeyBindings = new ObservableCollection<HotkeyBindingViewModel>();

        LoadSettings();
        RefreshWindows();
    }

    #region Properties

    public ObservableCollection<WindowInfo> Windows { get; }
    public ObservableCollection<SizePreset> SizePresets { get; }
    public ObservableCollection<LayoutPreset> LayoutPresets { get; }
    public ObservableCollection<HotkeyBindingViewModel> HotkeyBindings { get; }

    [ObservableProperty]
    private int selectedTabIndex;

    [ObservableProperty]
    private WindowInfo? selectedWindow;

    [ObservableProperty]
    private SizePreset? selectedSizePreset;

    [ObservableProperty]
    private LayoutPreset? selectedLayoutPreset;

    [ObservableProperty]
    private int targetX;

    [ObservableProperty]
    private int targetY;

    [ObservableProperty]
    private int targetWidth = 1280;

    [ObservableProperty]
    private int targetHeight = 720;

    [ObservableProperty]
    private string statusMessage = "Ready";

    [ObservableProperty]
    private string currentTheme = "Dark";

    [ObservableProperty]
    private int autoRefreshIntervalSeconds = 0;

    [ObservableProperty]
    private bool minimizeToTrayOnClose;

    [ObservableProperty]
    private bool startMinimized;

    [ObservableProperty]
    private bool runAtStartup;

    [ObservableProperty]
    private bool hotkeysEnabled = true;

    [ObservableProperty]
    private string appVersion = "1.0.0";

    [ObservableProperty]
    private string newSizePresetName = "";

    [ObservableProperty]
    private int newSizePresetWidth = 1280;

    [ObservableProperty]
    private int newSizePresetHeight = 720;

    [ObservableProperty]
    private string newLayoutPresetName = "";

    [ObservableProperty]
    private int newLayoutPresetX;

    [ObservableProperty]
    private int newLayoutPresetY;

    [ObservableProperty]
    private int newLayoutPresetWidth = 1280;

    [ObservableProperty]
    private int newLayoutPresetHeight = 720;

    [ObservableProperty]
    private string newLayoutPresetProcess = "";

    public int MonitorCount => _windowService.GetAllMonitors().Count;
    public bool HasMultipleMonitors => MonitorCount > 1;

    #endregion

    #region Persistence

    private void LoadSettings()
    {
        _suppressSave = true;
        try
        {
            var settings = _storage.Load();
            CurrentTheme = settings.Theme;
            AutoRefreshIntervalSeconds = settings.AutoRefreshIntervalSeconds;
            MinimizeToTrayOnClose = settings.MinimizeToTrayOnClose;
            StartMinimized = settings.StartMinimized;
            RunAtStartup = settings.RunAtStartup;
            HotkeysEnabled = settings.HotkeysEnabled;

            SizePresets.Clear();
            foreach (var p in settings.SizePresets) SizePresets.Add(p);

            LayoutPresets.Clear();
            foreach (var p in settings.LayoutPresets) LayoutPresets.Add(p);

            HotkeyBindings.Clear();
            foreach (var kv in settings.Hotkeys)
                HotkeyBindings.Add(new HotkeyBindingViewModel { ActionName = kv.Key, Binding = kv.Value });

            ApplyAutoRefresh();
        }
        finally
        {
            _suppressSave = false;
        }
    }

    public void SaveSettings()
    {
        if (_suppressSave) return;
        var settings = new AppSettings
        {
            Theme = CurrentTheme,
            AutoRefreshIntervalSeconds = AutoRefreshIntervalSeconds,
            MinimizeToTrayOnClose = MinimizeToTrayOnClose,
            StartMinimized = StartMinimized,
            RunAtStartup = RunAtStartup,
            HotkeysEnabled = HotkeysEnabled,
            SizePresets = SizePresets.ToList(),
            LayoutPresets = LayoutPresets.ToList(),
            Hotkeys = HotkeyBindings.ToDictionary(h => h.ActionName, h => h.Binding ?? "")
        };
        _storage.Save(settings);
    }

    partial void OnCurrentThemeChanged(string value) => SaveSettings();
    partial void OnAutoRefreshIntervalSecondsChanged(int value)
    {
        ApplyAutoRefresh();
        SaveSettings();
    }
    partial void OnMinimizeToTrayOnCloseChanged(bool value) => SaveSettings();
    partial void OnStartMinimizedChanged(bool value) => SaveSettings();
    partial void OnHotkeysEnabledChanged(bool value)
    {
        _hotkeys.Enabled = value;
        SaveSettings();
    }

    partial void OnSelectedWindowChanged(WindowInfo? value)
    {
        if (value != null)
        {
            TargetX = value.X;
            TargetY = value.Y;
            TargetWidth = value.Width;
            TargetHeight = value.Height;
        }
    }

    #endregion

    #region Auto-refresh

    private bool _backgroundPaused;

    private void ApplyAutoRefresh()
    {
        if (_backgroundPaused) { _refreshTimer.Stop(); return; }
        if (AutoRefreshIntervalSeconds > 0)
        {
            _refreshTimer.Interval = TimeSpan.FromSeconds(AutoRefreshIntervalSeconds);
            _refreshTimer.Start();
        }
        else
        {
            _refreshTimer.Stop();
        }
    }

    /// <summary>Called when the window is minimized or hidden to tray.
    /// Stops the auto-refresh timer so we do zero work when the user can't see us.</summary>
    public void PauseBackgroundWork()
    {
        _backgroundPaused = true;
        _refreshTimer.Stop();
    }

    /// <summary>Called when the window is restored or shown from tray.</summary>
    public void ResumeBackgroundWork()
    {
        _backgroundPaused = false;
        ApplyAutoRefresh();
        RefreshWindows();
    }

    #endregion

    #region Window list / actions

    [RelayCommand]
    public void RefreshWindows()
    {
        var current = _windowService.EnumerateWindows();
        var selectedHandle = SelectedWindow?.Handle ?? IntPtr.Zero;

        // Diff-update for less flicker
        var existing = Windows.ToList();
        Windows.Clear();
        foreach (var w in current.OrderBy(w => w.ProcessName).ThenBy(w => w.Title))
            Windows.Add(w);

        if (selectedHandle != IntPtr.Zero)
        {
            SelectedWindow = Windows.FirstOrDefault(w => w.Handle == selectedHandle);
        }
        StatusMessage = $"{Windows.Count} window(s)";
    }

    [RelayCommand]
    private void SelectWindow(WindowInfo window)
    {
        // Toggle: clicking the button on the already-selected window deselects it
        if (window != null && SelectedWindow != null && SelectedWindow.Handle == window.Handle)
        {
            SelectedWindow = null;
            StatusMessage = "Selection cleared";
        }
        else
        {
            SelectedWindow = window;
            if (window != null)
                StatusMessage = $"Selected '{Truncate(window.Title)}'";
        }
    }

    [RelayCommand]
    private void BringToFront(WindowInfo window)
    {
        if (window == null) return;
        _windowService.BringToFront(window.Handle);
        StatusMessage = $"Brought '{Truncate(window.Title)}' to front";
    }

    [RelayCommand]
    private void ToggleTopmost(WindowInfo window)
    {
        if (window == null) return;
        _windowService.ToggleTopmost(window.Handle);
        StatusMessage = $"Toggled topmost on '{Truncate(window.Title)}'";
        RefreshWindows();
    }

    [RelayCommand]
    private void ApplyManualResize()
    {
        if (SelectedWindow == null)
        {
            StatusMessage = "No window selected";
            return;
        }
        var ok = _windowService.ResizeAndMove(SelectedWindow.Handle, TargetX, TargetY, TargetWidth, TargetHeight);
        StatusMessage = ok
            ? $"Applied {TargetWidth}×{TargetHeight} at ({TargetX},{TargetY})"
            : "Failed to resize window";
        RefreshWindows();
    }

    [RelayCommand]
    private void CenterOnScreen()
    {
        if (SelectedWindow == null) { StatusMessage = "No window selected"; return; }
        _windowService.CenterOnScreen(SelectedWindow.Handle);
        StatusMessage = "Centered on screen";
        RefreshWindows();
    }

    [RelayCommand]
    private void SnapLeft()
    {
        if (SelectedWindow == null) { StatusMessage = "No window selected"; return; }
        _windowService.SnapLeft(SelectedWindow.Handle);
        StatusMessage = "Snapped left";
        RefreshWindows();
    }

    [RelayCommand]
    private void SnapRight()
    {
        if (SelectedWindow == null) { StatusMessage = "No window selected"; return; }
        _windowService.SnapRight(SelectedWindow.Handle);
        StatusMessage = "Snapped right";
        RefreshWindows();
    }

    [RelayCommand]
    private void SnapTop()
    {
        if (SelectedWindow == null) { StatusMessage = "No window selected"; return; }
        _windowService.SnapTop(SelectedWindow.Handle);
        StatusMessage = "Snapped top";
        RefreshWindows();
    }

    [RelayCommand]
    private void SnapBottom()
    {
        if (SelectedWindow == null) { StatusMessage = "No window selected"; return; }
        _windowService.SnapBottom(SelectedWindow.Handle);
        StatusMessage = "Snapped bottom";
        RefreshWindows();
    }

    [RelayCommand]
    private void Maximize()
    {
        if (SelectedWindow == null) { StatusMessage = "No window selected"; return; }
        _windowService.Maximize(SelectedWindow.Handle);
        StatusMessage = "Maximized";
        RefreshWindows();
    }

    [RelayCommand]
    private void Restore()
    {
        if (SelectedWindow == null) { StatusMessage = "No window selected"; return; }
        _windowService.Restore(SelectedWindow.Handle);
        StatusMessage = "Restored";
        RefreshWindows();
    }

    [RelayCommand]
    private void MoveToNextMonitor()
    {
        if (SelectedWindow == null) { StatusMessage = "No window selected"; return; }
        var monitors = _windowService.GetAllMonitors();
        if (monitors.Count < 2) return;

        // Find current monitor index based on window position
        int current = 0;
        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            if (SelectedWindow.X >= m.Left && SelectedWindow.X < m.Right)
            {
                current = i;
                break;
            }
        }
        int next = (current + 1) % monitors.Count;
        _windowService.MoveToMonitor(SelectedWindow.Handle, next);
        StatusMessage = $"Moved to monitor {next + 1}";
        RefreshWindows();
    }

    #endregion

    #region Size Presets

    [RelayCommand]
    private void AddSizePreset()
    {
        if (string.IsNullOrWhiteSpace(NewSizePresetName)) return;
        if (NewSizePresetWidth <= 0 || NewSizePresetHeight <= 0) return;

        SizePresets.Add(new SizePreset(
            Guid.NewGuid().ToString(),
            NewSizePresetName.Trim(),
            NewSizePresetWidth,
            NewSizePresetHeight));

        NewSizePresetName = "";
        SaveSettings();
        StatusMessage = "Size preset added";
    }

    [RelayCommand]
    private void DeleteSizePreset(SizePreset preset)
    {
        if (preset == null) return;
        SizePresets.Remove(preset);
        SaveSettings();
        StatusMessage = "Size preset removed";
    }

    [RelayCommand]
    private void MoveSizePresetUp(SizePreset preset)
    {
        if (preset == null) return;
        int idx = SizePresets.IndexOf(preset);
        if (idx > 0)
        {
            SizePresets.Move(idx, idx - 1);
            SaveSettings();
        }
    }

    [RelayCommand]
    private void MoveSizePresetDown(SizePreset preset)
    {
        if (preset == null) return;
        int idx = SizePresets.IndexOf(preset);
        if (idx >= 0 && idx < SizePresets.Count - 1)
        {
            SizePresets.Move(idx, idx + 1);
            SaveSettings();
        }
    }

    [RelayCommand]
    private void ApplySizePreset(SizePreset preset)
    {
        if (preset == null) return;
        if (SelectedWindow == null) { StatusMessage = "Select a window first"; return; }
        _windowService.Resize(SelectedWindow.Handle, preset.Width, preset.Height);
        StatusMessage = $"Applied {preset.Name}";
        RefreshWindows();
    }

    #endregion

    #region Layout Presets

    [RelayCommand]
    private void AddLayoutPreset()
    {
        if (string.IsNullOrWhiteSpace(NewLayoutPresetName)) return;
        LayoutPresets.Add(new LayoutPreset(
            Guid.NewGuid().ToString(),
            NewLayoutPresetName.Trim(),
            NewLayoutPresetX,
            NewLayoutPresetY,
            NewLayoutPresetWidth,
            NewLayoutPresetHeight,
            null,
            string.IsNullOrWhiteSpace(NewLayoutPresetProcess) ? null : NewLayoutPresetProcess.Trim()));

        NewLayoutPresetName = "";
        NewLayoutPresetProcess = "";
        SaveSettings();
        StatusMessage = "Layout preset added";
    }

    [RelayCommand]
    private void CaptureCurrentAsLayout()
    {
        if (SelectedWindow == null) { StatusMessage = "Select a window first"; return; }
        NewLayoutPresetX = SelectedWindow.X;
        NewLayoutPresetY = SelectedWindow.Y;
        NewLayoutPresetWidth = SelectedWindow.Width;
        NewLayoutPresetHeight = SelectedWindow.Height;
        NewLayoutPresetProcess = SelectedWindow.ProcessName;
        if (string.IsNullOrWhiteSpace(NewLayoutPresetName))
            NewLayoutPresetName = $"{SelectedWindow.ProcessName} layout";
        StatusMessage = "Captured current window dimensions";
    }

    [RelayCommand]
    private void DeleteLayoutPreset(LayoutPreset preset)
    {
        if (preset == null) return;
        LayoutPresets.Remove(preset);
        SaveSettings();
        StatusMessage = "Layout preset removed";
    }

    [RelayCommand]
    private void MoveLayoutPresetUp(LayoutPreset preset)
    {
        if (preset == null) return;
        int idx = LayoutPresets.IndexOf(preset);
        if (idx > 0) { LayoutPresets.Move(idx, idx - 1); SaveSettings(); }
    }

    [RelayCommand]
    private void MoveLayoutPresetDown(LayoutPreset preset)
    {
        if (preset == null) return;
        int idx = LayoutPresets.IndexOf(preset);
        if (idx >= 0 && idx < LayoutPresets.Count - 1) { LayoutPresets.Move(idx, idx + 1); SaveSettings(); }
    }

    [RelayCommand]
    private void ApplyLayoutPreset(LayoutPreset preset)
    {
        if (preset == null) return;

        IntPtr target = SelectedWindow?.Handle ?? IntPtr.Zero;
        if (!string.IsNullOrWhiteSpace(preset.TargetProcessName))
        {
            var found = _windowService.FindWindowByProcessName(preset.TargetProcessName);
            if (found != IntPtr.Zero) target = found;
        }
        if (target == IntPtr.Zero)
        {
            StatusMessage = "No target window";
            return;
        }
        _windowService.ResizeAndMove(target, preset.X, preset.Y, preset.Width, preset.Height);
        StatusMessage = $"Applied layout '{preset.Name}'";
        RefreshWindows();
    }

    #endregion

    #region Hotkeys

    public void ApplyHotkeys()
    {
        _hotkeys.UnregisterAll();
        if (!HotkeysEnabled) return;

        foreach (var binding in HotkeyBindings)
        {
            if (string.IsNullOrWhiteSpace(binding.Binding)) continue;
            Action? action = binding.ActionName switch
            {
                "SnapLeft" => () => InvokeOnForeground(_windowService.SnapLeft),
                "SnapRight" => () => InvokeOnForeground(_windowService.SnapRight),
                "SnapTop" => () => InvokeOnForeground(_windowService.SnapTop),
                "SnapBottom" => () => InvokeOnForeground(_windowService.SnapBottom),
                "Center" => () => InvokeOnForeground(_windowService.CenterOnScreen),
                "Maximize" => () => InvokeOnForeground(_windowService.Maximize),
                "Restore" => () => InvokeOnForeground(_windowService.Restore),
                _ => null
            };

            // Layout preset hotkeys are stored under their id
            if (action == null)
            {
                var lp = LayoutPresets.FirstOrDefault(p => p.Id == binding.ActionName);
                if (lp != null)
                {
                    var capture = lp;
                    action = () => Application.Current.Dispatcher.Invoke(() => ApplyLayoutPreset(capture));
                }
            }

            if (action != null)
                _hotkeys.Register(binding.ActionName, binding.Binding, action);
        }
    }

    private void InvokeOnForeground(Func<IntPtr, bool> op)
    {
        var hwnd = _windowService.GetActiveWindow();
        if (hwnd == IntPtr.Zero) return;
        Application.Current.Dispatcher.Invoke(() =>
        {
            op(hwnd);
            RefreshWindows();
        });
    }

    [RelayCommand]
    private void SetHotkeyBinding(HotkeyBindingViewModel binding)
    {
        if (binding == null) return;

        // Conflict detection
        var existing = HotkeyBindings.FirstOrDefault(b =>
            b != binding &&
            !string.IsNullOrWhiteSpace(b.Binding) &&
            string.Equals(b.Binding, binding.Binding, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            StatusMessage = $"⚠ Hotkey already used by '{existing.ActionName}'";
            binding.Binding = "";
            return;
        }

        SaveSettings();
        ApplyHotkeys();
        StatusMessage = $"Hotkey set for {binding.ActionName}";
    }

    [RelayCommand]
    private void ClearHotkey(HotkeyBindingViewModel binding)
    {
        if (binding == null) return;
        binding.Binding = "";
        SaveSettings();
        ApplyHotkeys();
    }

    public void EnsureHotkeyBindingsForLayouts()
    {
        // Add a binding entry for each layout preset that has a hotkey field
        foreach (var lp in LayoutPresets)
        {
            if (!HotkeyBindings.Any(b => b.ActionName == lp.Id))
            {
                HotkeyBindings.Add(new HotkeyBindingViewModel
                {
                    ActionName = lp.Id,
                    DisplayName = $"Layout: {lp.Name}",
                    Binding = lp.Hotkey ?? ""
                });
            }
        }
        // Cleanup orphaned layout-bindings
        for (int i = HotkeyBindings.Count - 1; i >= 0; i--)
        {
            var b = HotkeyBindings[i];
            if (b.IsLayoutBinding && !LayoutPresets.Any(lp => lp.Id == b.ActionName))
                HotkeyBindings.RemoveAt(i);
        }
    }

    #endregion

    #region Settings tab actions

    [RelayCommand]
    private void SetTheme(string theme)
    {
        if (string.IsNullOrEmpty(theme)) return;
        CurrentTheme = theme;
        ApplyTheme();
    }

    public void ApplyTheme()
    {
        if (Application.Current is App app)
            app.ApplyTheme(CurrentTheme);
    }

    [RelayCommand]
    private void ResetToDefaultPresets()
    {
        var defaults = AppSettings.CreateDefault();
        SizePresets.Clear();
        foreach (var p in defaults.SizePresets) SizePresets.Add(p);
        SaveSettings();
        StatusMessage = "Defaults restored";
    }

    partial void OnRunAtStartupChanged(bool value)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key == null) return;
            if (value)
            {
                var exe = Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(exe))
                    key.SetValue("WindowSizer", $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue("WindowSizer", false);
            }
            SaveSettings();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Startup setting failed: {ex.Message}";
        }
    }

    #endregion

    private static string Truncate(string s, int max = 40)
        => s.Length <= max ? s : s.Substring(0, max - 1) + "…";
}

public partial class HotkeyBindingViewModel : ObservableObject
{
    [ObservableProperty]
    private string actionName = "";

    [ObservableProperty]
    private string? displayName;

    [ObservableProperty]
    private string? binding;

    [ObservableProperty]
    private bool isRecording;

    public bool IsLayoutBinding => Guid.TryParse(ActionName, out _);

    public string EffectiveDisplayName => DisplayName ?? FriendlyName(ActionName);

    private static string FriendlyName(string action) => action switch
    {
        "SnapLeft" => "Snap Left Half",
        "SnapRight" => "Snap Right Half",
        "SnapTop" => "Snap Top Half",
        "SnapBottom" => "Snap Bottom Half",
        "Center" => "Center on Screen",
        "Maximize" => "Maximize",
        "Restore" => "Restore",
        _ => action
    };
}
