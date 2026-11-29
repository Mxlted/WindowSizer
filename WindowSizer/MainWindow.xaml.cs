using System;
using System.Drawing;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WindowSizer.Models;
using WindowSizer.Services;
using WindowSizer.ViewModels;
using WinForms = System.Windows.Forms;

namespace WindowSizer;

public partial class MainWindow : Window
{
    private readonly WindowService _windows = new();
    private readonly HotkeyService _hotkeys = new();
    public MainViewModel ViewModel { get; }
    private WinForms.NotifyIcon? _tray;
    private Icon? _icon;
    private bool _exiting;
    private HotkeyBindingViewModel? _recording;
    private WindowInfo? _trayTarget;

    public MainWindow(StorageService storage)
    {
        InitializeComponent();
        ViewModel = new MainViewModel(storage, _windows, _hotkeys);
        DataContext = ViewModel;
        ViewModel.AppVersion = Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
        ViewModel.ApplyTheme();

        SourceInitialized += (_, _) => { _hotkeys.Initialize(this); ViewModel.ApplyHotkeys(); };
        Loaded += async (_, _) =>
        {
            CreateTray();
            if (ViewModel.StartMinimized)
            {
                if (ViewModel.MinimizeToTrayOnClose && _tray != null) Hide();
                else WindowState = WindowState.Minimized;
            }
            await ViewModel.RefreshWindows();
        };
        StateChanged += (_, _) => UpdateVisibility();
        IsVisibleChanged += (_, _) => UpdateVisibility();
        Deactivated += (_, _) => CancelRecording();
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModel.SelectedTabIndex) && ViewModel.SelectedTabIndex != 2) CancelRecording();
        };
        PreviewKeyDown += OnKeyDown;
        Closing += (_, e) =>
        {
            if (ViewModel.MinimizeToTrayOnClose && _tray != null && !_exiting) { e.Cancel = true; Hide(); }
        };
        Closed += (_, _) =>
        {
            ViewModel.PauseBackgroundWork();
            _hotkeys.Dispose();
            if (_tray != null) { _tray.Visible = false; _tray.ContextMenuStrip?.Dispose(); _tray.Dispose(); }
            _icon?.Dispose();
            Application.Current.Shutdown();
        };
    }

    private void UpdateVisibility()
    {
        if (IsVisible && WindowState != WindowState.Minimized) ViewModel.ResumeBackgroundWork();
        else ViewModel.PauseBackgroundWork();
    }

    private void CreateTray()
    {
        var menu = new WinForms.ContextMenuStrip();
        try
        {
            if (Environment.ProcessPath is { } path) _icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            menu.Items.Add("Open WindowSizer", null, (_, _) => ShowFromTray());
            menu.Items.Add(new WinForms.ToolStripSeparator());
            foreach (var (label, id) in new[] { ("Snap left", "SnapLeft"), ("Snap right", "SnapRight"), ("Center", "Center"), ("Maximize", "Maximize") })
                menu.Items.Add(label, null, (_, _) => ViewModel.RunAction(id, _trayTarget));
            menu.Opening += (_, _) =>
            {
                var h = _windows.ForegroundTarget();
                _trayTarget = h != IntPtr.Zero ? _windows.DescribeWindow(h) : ViewModel.SelectedWindow;
                for (int i = 2; i < 6; i++)
                {
                    menu.Items[i].Enabled = _trayTarget != null;
                    menu.Items[i].ToolTipText = _trayTarget?.Title ?? "Select a window in WindowSizer.";
                }
            };
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, _) => { _exiting = true; Close(); });
            _tray = new WinForms.NotifyIcon { Icon = _icon ?? SystemIcons.Application, Text = "WindowSizer", ContextMenuStrip = menu, Visible = true };
            _tray.DoubleClick += (_, _) => ShowFromTray();
        }
        catch (Exception ex) { menu.Dispose(); ViewModel.StatusMessage = $"Tray icon unavailable. {ex.Message}"; }
    }

    internal void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void HotkeyRecord_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HotkeyBindingViewModel item }) return;
        CancelRecording();
        _recording = item;
        item.IsRecording = true;
        _hotkeys.UnregisterAll();
        ViewModel.StatusMessage = $"Press a shortcut for {item.EffectiveDisplayName}. Escape cancels.";
    }

    private void CancelRecording()
    {
        if (_recording == null) return;
        _recording.IsRecording = false;
        _recording = null;
        ViewModel.ApplyHotkeys();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_recording is null)
        {
            if (key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            { ViewModel.SelectedTabIndex = 0; Workspace.FocusSearch(); e.Handled = true; }
            else if (key == Key.F5) { _ = ViewModel.RefreshWindows(); e.Handled = true; }
            return;
        }
        e.Handled = true;
        if (key == Key.Escape) { CancelRecording(); ViewModel.StatusMessage = "Recording cancelled."; return; }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None) return;
        if (Keyboard.Modifiers == ModifierKeys.None) { ViewModel.StatusMessage = "Include Ctrl, Alt, Shift or the Windows key."; return; }

        var mods = HotkeyService.HotkeyModifiers.None;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) mods |= HotkeyService.HotkeyModifiers.Control;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= HotkeyService.HotkeyModifiers.Alt;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= HotkeyService.HotkeyModifiers.Shift;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= HotkeyService.HotkeyModifiers.Win;
        var item = _recording;
        item.IsRecording = false;
        _recording = null;
        ViewModel.AssignShortcut(item, HotkeyService.Format(mods, key));
    }
}
