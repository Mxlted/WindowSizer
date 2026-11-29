using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Data;
using System.IO;
using System.Text.Json;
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
    private bool _settingsReadable = true;
    public string SettingsPath => _storage.SettingsPath;
    [ObservableProperty] private string settingsWarning = "";

    public MainViewModel(StorageService storage, WindowService windowService, HotkeyService hotkeys)
    {
        _storage = storage;
        _windowService = windowService;
        _hotkeys = hotkeys;

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _refreshTimer.Tick += async (_, _) => await RefreshWindows();

        Windows = new ObservableCollection<WindowInfo>();
        SizePresets = new ObservableCollection<SizePreset>();
        LayoutPresets = new ObservableCollection<LayoutPreset>();
        HotkeyBindings = new ObservableCollection<HotkeyBindingViewModel>();

        WindowList = CollectionViewSource.GetDefaultView(Windows);
        WindowList.Filter = item => item is WindowInfo w && MatchesSearch(w, SearchText);
        WindowList.SortDescriptions.Add(new(nameof(WindowInfo.ProcessName), System.ComponentModel.ListSortDirection.Ascending));
        WindowList.SortDescriptions.Add(new(nameof(WindowInfo.Title), System.ComponentModel.ListSortDirection.Ascending));
        LoadSettings();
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
    private string appVersion = "";

    [ObservableProperty]
    private string newSizePresetName = "";

    [ObservableProperty]
    private string newSizePresetWidth = "1280";

    [ObservableProperty]
    private string newSizePresetHeight = "720";

    [ObservableProperty]
    private string newLayoutPresetName = "";

    [ObservableProperty]
    private string newLayoutPresetX = "0";

    [ObservableProperty]
    private string newLayoutPresetY = "0";

    [ObservableProperty]
    private string newLayoutPresetWidth = "1280";

    [ObservableProperty]
    private string newLayoutPresetHeight = "720";

    [ObservableProperty]
    private string newLayoutPresetProcess = "";

    public int MonitorCount => _windowService.EnumerateMonitorWorkAreas().Count;
    public bool HasMultipleMonitors => MonitorCount > 1;

    #endregion

    #region Persistence

    private void LoadSettings()
    {
        _suppressSave = true;
        try
        {
            AppSettings settings;
            try { settings = _storage.Load(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                _settingsReadable = false;
                SettingsWarning = StatusMessage = $"Could not read settings. Changes in this session will not replace the file. {ex.Message}";
                settings = AppSettings.CreateDefault();
            }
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
            EnsureHotkeyBindings(settings.Hotkeys, settings.DisabledHotkeys);
            SelectedSizePreset = SizePresets.FirstOrDefault();

            ApplyAutoRefresh();
        }
        finally
        {
            _suppressSave = false;
        }
    }

    public void SaveSettings()
    {
        if (_suppressSave || !_settingsReadable) return;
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
            DisabledHotkeys = HotkeyBindings.Where(h => !h.Enabled).Select(h => h.ActionName).ToList(),
            Hotkeys = HotkeyBindings.ToDictionary(h => h.ActionName, h => h.Binding ?? "")
        };
        try { _storage.Save(settings); SettingsWarning = ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SettingsWarning = StatusMessage = $"Settings could not be saved: {ex.Message}";
        }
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
        if (_suppressSave) return;
        ApplyHotkeys();
        SaveSettings();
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
        _ = RefreshWindows();
    }

    #endregion

    #region Size Presets

    [RelayCommand]
    private void AddSizePreset()
    {
        if (!int.TryParse(NewSizePresetWidth, out var width) || !int.TryParse(NewSizePresetHeight, out var height) ||
            !WindowSizerLogic.ValidGeometry(0, 0, width, height))
        {
            StatusMessage = "Enter a width and height of at least 50 pixels."; return;
        }
        if (SizePresets.Any(p => p.Width == width && p.Height == height))
        {
            StatusMessage = "A preset with those dimensions already exists."; return;
        }

        SizePresets.Add(new SizePreset(
            Guid.NewGuid().ToString(),
            string.IsNullOrWhiteSpace(NewSizePresetName) ? $"{width} × {height}" : NewSizePresetName.Trim(),
            width,
            height));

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
        Place(SelectedWindow, hwnd => _windowService.Resize(hwnd, preset.Width, preset.Height), $"Applied {preset.Name}");
    }

    #endregion

    #region Layout Presets

    [RelayCommand]
    private void AddLayoutPreset()
    {
        if (string.IsNullOrWhiteSpace(NewLayoutPresetName)) { StatusMessage = "Give the layout a name."; return; }
        if (!int.TryParse(NewLayoutPresetX, out var x) || !int.TryParse(NewLayoutPresetY, out var y) ||
            !int.TryParse(NewLayoutPresetWidth, out var width) || !int.TryParse(NewLayoutPresetHeight, out var height) ||
            !WindowSizerLogic.ValidGeometry(x, y, width, height))
        { StatusMessage = "Enter a valid layout position and dimensions of at least 50 pixels."; return; }
        LayoutPresets.Add(new LayoutPreset(
            Guid.NewGuid().ToString(),
            NewLayoutPresetName.Trim(),
            x, y, width, height,
            null,
            string.IsNullOrWhiteSpace(NewLayoutPresetProcess) ? null : NewLayoutPresetProcess.Trim()));

        EnsureHotkeyBindings();
        NewLayoutPresetName = "";
        NewLayoutPresetProcess = "";
        SaveSettings();
        StatusMessage = "Layout preset added";
    }

    [RelayCommand]
    private void CaptureCurrentAsLayout()
    {
        if (SelectedWindow == null || !_windowService.Matches(SelectedWindow.Handle, SelectedWindow.ProcessId) ||
            _windowService.DescribeWindow(SelectedWindow.Handle) is not { } current)
        { StatusMessage = "Select an open window first."; return; }
        if (current.IsMinimized) { StatusMessage = "Restore the window before capturing its layout."; return; }
        NewLayoutPresetX = current.X.ToString();
        NewLayoutPresetY = current.Y.ToString();
        NewLayoutPresetWidth = current.Width.ToString();
        NewLayoutPresetHeight = current.Height.ToString();
        NewLayoutPresetProcess = current.ProcessName;
        if (string.IsNullOrWhiteSpace(NewLayoutPresetName)) NewLayoutPresetName = $"{current.ProcessName} layout";
        StatusMessage = "Captured current window dimensions";
    }

    [RelayCommand]
    private void DeleteLayoutPreset(LayoutPreset preset)
    {
        if (preset == null) return;
        LayoutPresets.Remove(preset);
        EnsureHotkeyBindings();
        ApplyHotkeys();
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

        var target = SelectedWindow;
        if (!string.IsNullOrWhiteSpace(preset.TargetProcessName))
        {
            bool Matches(WindowInfo w) => string.Equals(w.ProcessName, preset.TargetProcessName, StringComparison.OrdinalIgnoreCase);
            if (target == null || !Matches(target) || !_windowService.Matches(target.Handle, target.ProcessId))
                target = _windowService.EnumerateWindows().FirstOrDefault(Matches);
        }
        if (target == null) { StatusMessage = string.IsNullOrWhiteSpace(preset.TargetProcessName)
            ? "Select a window first." : $"No window is open for {preset.TargetProcessName}."; return; }
        Place(target, h => _windowService.MoveAndResize(h, preset.X, preset.Y, preset.Width, preset.Height), $"Applied {preset.Name}");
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
        if (_suppressSave) return;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", true) ?? throw new IOException("The startup key is unavailable.");
            if (value)
            {
                var exe = Environment.ProcessPath ?? throw new IOException("The application path is unavailable.");
                key.SetValue("WindowSizer", $"\"{exe}\"{(App.IsPortable ? " --portable" : "")}");
            }
            else
            {
                key.DeleteValue("WindowSizer", false);
            }
            SaveSettings();
        }
        catch (Exception ex)
        {
            _suppressSave = true;
            try { RunAtStartup = !value; }
            finally { _suppressSave = false; }
            StatusMessage = $"Startup setting failed: {ex.Message}";
        }
    }

    #endregion

}
