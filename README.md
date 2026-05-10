# Window Sizer

*Resize, reposition, and snap any open window to exact pixel dimensions and screen coordinates - with presets, global hotkeys, and multi-monitor support.*

![Platform](https://img.shields.io/badge/platform-Windows-blue?style=flat-square)
![.NET](https://img.shields.io/badge/.NET-9.0-512BD4?style=flat-square)
![UI](https://img.shields.io/badge/UI-WPF-2D3748?style=flat-square)
![License](https://img.shields.io/badge/license-MIT-green?style=flat-square)

## Download and Run

1. Go to the [Releases](../../releases) page on GitHub.
2. Download the latest `WindowSizer.exe` from the assets.
3. Double-click to run - no installer, no setup.

The release build is **self-contained** and ships with the .NET 9 runtime embedded, so you don't need to install anything else.

> **Windows SmartScreen warning:** The build is unsigned, so SmartScreen may show a "Windows protected your PC" dialog the first time you run it. Click **More info**, then **Run anyway**.

## Features

**Window manipulation**
- Live list of every open visible window, with title, process name, position, size, and topmost status.
- Filters out tool windows, untitled windows, and your own UI from the list.
- Manual X / Y / Width / Height entry with a single Apply button.
- "Pin Top" / "Unpin" button on each row to toggle always-on-top.
- "Front" button on each row to bring a window forward.
- "Select" / "Deselect" toggle that loads the row's geometry into the manual fields.

**Quick actions on the selected window**
- Center on the current monitor.
- Snap left half, right half, top half, bottom half (monitor-aware - uses the monitor the window is currently on).
- Maximize and Restore.
- Move to next monitor (only shown when multiple monitors are detected).

**Size Presets**
- Saved width × height presets, applied with one click.
- Ships with defaults for 1920×1080, 2560×1440, 1280×720, 800×600, and 1080×1920 (portrait).
- Add, delete, and reorder presets with up/down buttons.
- Reset to defaults at any time.

**Layout Presets**
- Saved combinations of position + size, optionally bound to a target process name.
- "Capture Selected" pulls the currently-selected window's full geometry into the editor.
- When applied, a layout with a target process auto-finds that window in the foreground.
- Reorder, delete, and assign hotkeys per layout.

**Global Hotkeys**
- Bind any built-in action (snap left/right/top/bottom, center, maximize, restore) or any layout preset to a key combination.
- Inline recorder: click "Record", press the keys, hotkey is captured and saved.
- Conflict detection - refuses to bind the same combination twice.
- Master enable/disable toggle.
- Default suggestions: Ctrl+Alt+Left/Right/Up/Down for snap halves, Ctrl+Alt+C for center, Ctrl+Alt+M for maximize.

**Settings**
- Three themes: Dark, Light, OLED Dark (pure black for OLED screens). Switched at runtime, no restart.
- Auto-refresh interval for the window list: Off, 1s, 2s, or 5s.
- Minimize to system tray on close.
- Start minimized.
- Run at Windows startup (writes/removes an HKCU registry key).
- Reset to default size presets.

**System tray**
- Tray icon with context menu: Show, Snap Left, Snap Right, Center, Maximize, Exit.
- Double-click the icon to restore from tray.

**Lightweight when hidden**
- Auto-refresh timer pauses when the window is minimized or hidden to tray.
- WPF render pass for the content tree is suppressed while not visible.
- Resumes immediately on restore.

## Tabs

| Section | What It Does |
|---|---|
| Windows | Live grid of open windows with per-row actions and the manual resize / quick-action panel. |
| Presets | Manage saved size presets and full-layout presets, apply either with one click. |
| Hotkeys | Bind global keyboard shortcuts to actions and layout presets, with conflict detection. |
| Settings | Theme, auto-refresh interval, tray-on-close, start-minimized, run-at-startup, and reset-to-defaults. |

## Data Storage

All settings, presets, and hotkey bindings are stored locally in:

```
%LocalAppData%\WindowSizer\settings.json
```

Format is plain camelCase JSON, written atomically (`.tmp` → `File.Replace`) so a crash mid-save can't corrupt the file. No account, no sign-in, no telemetry, no network calls.

## Technical Details

| Area | Technology |
|---|---|
| UI framework | WPF (Windows Presentation Foundation) |
| Runtime | .NET 9 (`net9.0-windows`) |
| App pattern | MVVM with [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) (`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`) |
| Window manipulation | Direct Win32 P/Invoke to `user32.dll` (SetWindowPos, MoveWindow, EnumWindows, MonitorFromWindow, RegisterHotKey) |
| Tray icon | `System.Windows.Forms.NotifyIcon` |
| Storage | `System.Text.Json` with atomic write via `File.Replace` |
| Styling | Custom XAML control templates and themed brush dictionary, no third-party UI libraries |
| Release build | Self-contained, single-file (`PublishSingleFile=true`, `IncludeNativeLibrariesForSelfExtract=true`) |

## Project Layout

```
WindowSizer/
  App.xaml(.cs)              Application bootstrap and runtime theme switching
  MainWindow.xaml(.cs)       Main window, tab strip, tray icon, hotkey recorder
  app.manifest               UAC manifest (asInvoker)
  WindowSizer.csproj         .NET 9 WPF project file
  Models/                    Records, enums, and AppSettings schema
  Services/                  WindowService, StorageService, HotkeyService
  ViewModels/                MainViewModel - all app state and commands
  Converters/                WPF value converters used in bindings
  Resources/                 Styles.xaml - themed brushes and control templates
```

## Build from Source

### Requirements

- Windows 10 or Windows 11
- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)

### Run in Development

```powershell
cd WindowSizer
dotnet run
```

### Publish a Release Build

```powershell
cd WindowSizer
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "../publish"
```

The single-file `WindowSizer.exe` will be in the `publish/` folder at the repo root.

## License

Released under the [MIT License](LICENSE).
