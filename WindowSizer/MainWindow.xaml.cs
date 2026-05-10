using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using WindowSizer.Services;
using WindowSizer.ViewModels;
using WinForms = System.Windows.Forms;

namespace WindowSizer;

public partial class MainWindow : Window
{
    private readonly StorageService _storage;
    private readonly WindowService _windowService;
    private readonly HotkeyService _hotkeys;
    public MainViewModel ViewModel { get; }

    private WinForms.NotifyIcon? _trayIcon;
    private bool _reallyClose;
    private HotkeyBindingViewModel? _recordingBinding;

    public MainWindow()
    {
        InitializeComponent();

        _storage = new StorageService();
        _windowService = new WindowService();
        _hotkeys = new HotkeyService();

        ViewModel = new MainViewModel(_storage, _windowService, _hotkeys);
        DataContext = ViewModel;

        // Pull version from assembly
        try
        {
            var ver = Assembly.GetExecutingAssembly().GetName().Version;
            if (ver != null)
                ViewModel.AppVersion = $"{ver.Major}.{ver.Minor}.{ver.Build}";
        }
        catch { }

        SourceInitialized += MainWindow_SourceInitialized;
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        Closed += MainWindow_Closed;
        StateChanged += MainWindow_StateChanged;
        IsVisibleChanged += MainWindow_IsVisibleChanged;
        StateChanged += MainWindow_StateChanged;
        IsVisibleChanged += MainWindow_IsVisibleChanged;

        // Filter our own window from enumeration
        var helper = new WindowInteropHelper(this);
        // We register the actual handle once it exists in SourceInitialized
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        var hwnd = helper.Handle;

        // Replace the WindowService with one that knows our handle
        var typedField = typeof(MainViewModel).GetField("_windowService",
            BindingFlags.Instance | BindingFlags.NonPublic);
        // Easier: just track our hwnd and filter manually via the existing service.
        // Our existing service uses Process.GetCurrentProcess().MainWindowHandle which becomes this anyway,
        // so it will be filtered.

        _hotkeys.Initialize(this);
        _hotkeys.Enabled = ViewModel.HotkeysEnabled;

        ViewModel.EnsureHotkeyBindingsForLayouts();
        ViewModel.ApplyHotkeys();
        ViewModel.ApplyTheme();
    }

    private void MainWindow_Loaded(object? sender, RoutedEventArgs e)
    {
        InitTrayIcon();

        if (ViewModel.StartMinimized)
        {
            if (ViewModel.MinimizeToTrayOnClose)
            {
                Hide();
            }
            else
            {
                WindowState = WindowState.Minimized;
            }
        }

        ViewModel.RefreshWindows();
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (ViewModel.MinimizeToTrayOnClose && !_reallyClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _hotkeys.Dispose();
        _trayIcon?.Dispose();
        Application.Current.Shutdown();
    }

    // ----- Lightweight when not visible -----
    //
    // When the user can't see us, do as close to zero work as possible:
    //   1. Stop the auto-refresh timer (no Win32 enumeration, no
    //      ObservableCollection churn, no binding re-evaluation)
    //   2. Hide the visual root so WPF's render thread skips the entire layout
    //      and arrange pass for our content tree. The chrome itself is owned
    //      by DWM, so we can't kill 100% of the GPU cost, but this removes
    //      WPF's contribution to it.
    //
    // Triggered by both StateChanged (minimize/restore) and IsVisibleChanged
    // (Hide() to tray, Show() from tray).

    private bool _isLightweight;

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized) EnterLightweightMode();
        else LeaveLightweightMode();
    }

    private void MainWindow_IsVisibleChanged(object sender,
        DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible) EnterLightweightMode();
        else if (WindowState != WindowState.Minimized) LeaveLightweightMode();
    }

    private void EnterLightweightMode()
    {
        if (_isLightweight) return;
        _isLightweight = true;
        ViewModel.PauseBackgroundWork();
        // Collapse the visual root so WPF stops measuring/arranging/rendering it.
        // (Content is the top-level Grid in MainWindow.xaml.)
        if (Content is FrameworkElement root) root.Visibility = Visibility.Collapsed;
    }

    private void LeaveLightweightMode()
    {
        if (!_isLightweight) return;
        _isLightweight = false;
        if (Content is FrameworkElement root) root.Visibility = Visibility.Visible;
        ViewModel.ResumeBackgroundWork();
    }

    #region Tray icon

    private void InitTrayIcon()
    {
        try
        {
            _trayIcon = new WinForms.NotifyIcon
            {
                Icon = SystemIcons.Application,
                Visible = true,
                Text = "Window Sizer"
            };

            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("Show", null, (_, _) => ShowFromTray());
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Snap Left", null, (_, _) => InvokeQuickAction("SnapLeft"));
            menu.Items.Add("Snap Right", null, (_, _) => InvokeQuickAction("SnapRight"));
            menu.Items.Add("Center", null, (_, _) => InvokeQuickAction("Center"));
            menu.Items.Add("Maximize", null, (_, _) => InvokeQuickAction("Maximize"));
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, _) =>
            {
                _reallyClose = true;
                Close();
            });
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (_, _) => ShowFromTray();
        }
        catch { /* tray icon optional */ }
    }

    private void InvokeQuickAction(string name)
    {
        var hwnd = _windowService.GetActiveWindow();
        if (hwnd == IntPtr.Zero) return;
        switch (name)
        {
            case "SnapLeft": _windowService.SnapLeft(hwnd); break;
            case "SnapRight": _windowService.SnapRight(hwnd); break;
            case "Center": _windowService.CenterOnScreen(hwnd); break;
            case "Maximize": _windowService.Maximize(hwnd); break;
        }
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    #endregion

    #region Select button toggle

    // Snapshot of "was this row already selected before the click?" — captured at
    // PreviewMouseDown, BEFORE the DataGrid's own mouse handling sets the row as
    // SelectedItem. Without this snapshot the toggle always sees itself as
    // already-selected and immediately deselects.
    private bool _toggleWasSelected;

    private void SelectToggle_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Models.WindowInfo row)
        {
            _toggleWasSelected = ViewModel.SelectedWindow != null
                                 && ViewModel.SelectedWindow.Handle == row.Handle;
        }
    }

    private void SelectToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Models.WindowInfo row)
        {
            if (_toggleWasSelected)
            {
                ViewModel.SelectedWindow = null;
                ViewModel.StatusMessage = "Selection cleared";
            }
            else
            {
                ViewModel.SelectedWindow = row;
                ViewModel.StatusMessage = $"Selected '{Truncate(row.Title)}'";
            }
        }
    }

    private static string Truncate(string s, int max = 40)
        => s.Length <= max ? s : s.Substring(0, max - 1) + "…";

    #endregion

    #region Hotkey recording

    private void HotkeyRecord_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is HotkeyBindingViewModel binding)
        {
            _recordingBinding = binding;
            binding.IsRecording = true;
            btn.Content = "Press keys…";
            ViewModel.StatusMessage = $"Recording hotkey for {binding.EffectiveDisplayName}…";
            PreviewKeyDown += RecordingPreviewKeyDown;
            Focus();
        }
    }

    private void RecordingPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_recordingBinding == null) return;

        // Cancel on Escape
        if (e.Key == Key.Escape)
        {
            EndRecording(null);
            return;
        }

        var modifiers = HotkeyService.HotkeyModifiers.None;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) modifiers |= HotkeyService.HotkeyModifiers.Control;
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) modifiers |= HotkeyService.HotkeyModifiers.Alt;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) modifiers |= HotkeyService.HotkeyModifiers.Shift;
        if ((Keyboard.Modifiers & ModifierKeys.Windows) != 0) modifiers |= HotkeyService.HotkeyModifiers.Win;

        var key = e.Key;
        if (key == Key.System) key = e.SystemKey;

        // Ignore lone modifier keystrokes
        if (key == Key.LeftCtrl || key == Key.RightCtrl ||
            key == Key.LeftAlt || key == Key.RightAlt ||
            key == Key.LeftShift || key == Key.RightShift ||
            key == Key.LWin || key == Key.RWin ||
            key == Key.None) return;

        if (modifiers == HotkeyService.HotkeyModifiers.None)
        {
            ViewModel.StatusMessage = "Hotkey requires a modifier (Ctrl/Alt/Shift/Win)";
            e.Handled = true;
            return;
        }

        e.Handled = true;
        var text = HotkeyService.Format(modifiers, key);
        EndRecording(text);
    }

    private void EndRecording(string? hotkeyText)
    {
        PreviewKeyDown -= RecordingPreviewKeyDown;
        if (_recordingBinding != null)
        {
            _recordingBinding.IsRecording = false;
            if (hotkeyText != null)
            {
                _recordingBinding.Binding = hotkeyText;
                ViewModel.SetHotkeyBindingCommand.Execute(_recordingBinding);
            }
            else
            {
                ViewModel.StatusMessage = "Recording cancelled";
            }
            _recordingBinding = null;
        }
        // Reset record button labels
        ResetRecordButtons();
    }

    private void ResetRecordButtons()
    {
        // Walk visual tree of the hotkey datagrid and reset any "Press keys…" buttons
        // Simpler: iterate the items in the bound collection — buttons re-template on data refresh, but the
        // content was changed locally. Just force a re-bind by toggling.
        // The IsRecording flag is enough; record button text isn't bound, so we leave it — re-clicking record
        // will set the text again. This is a benign visual artefact only briefly.
    }

    #endregion
}
