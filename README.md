# WindowSizer

Place Windows desktop apps at an exact size and position. Pick a window, enter its visible dimensions in physical pixels, or snap it into a half, corner, or third of its display. Undo a placement to get back to the previous position or maximized state.

**[Download WindowSizer for Windows x64](https://github.com/Mxlted/WindowSizer/releases/latest/download/WindowSizer.exe)** · [All releases](https://github.com/Mxlted/WindowSizer/releases)

The download is a single self-contained executable for Windows 10 and 11. The .NET desktop runtime is included. You can compare its SHA-256 with `SHA256SUMS.txt` on the release page. The Windows executable is unsigned. Starting with v1.1.0, GitHub also records which workflow built each release executable.

![WindowSizer workspace showing sample windows, the geometry editor, and visual snap zones](docs/workspace.png)

## Arrange a window

1. Select the app under **Open windows**. Use **Ctrl+F** to find a window by title, process, or display. **F5** refreshes the list.
2. Enter X, Y, width, and height, then choose **Apply geometry**. Negative positions work for displays above or to the left of the primary display. Some apps enforce their own minimum size.
3. Choose one of the 13 **Snap zones** to fill part of the current display's work area. The wide thirds pair with a narrow third, and all zones leave room for the taskbar.
4. Use **Undo placement** to walk back up to 32 changes during the session. **Next display** moves a window to another monitor and preserves its maximized state.

You can also center a window, bring it forward, or pin it on top. The list omits the taskbar, hidden windows, and apps on other virtual desktops.

## Presets and shortcuts

- **Size presets** change dimensions while keeping the window's position. Apply one from the main workspace. Use **Presets** to add, reorder, or remove saved sizes.
- **Layout presets** store position and dimensions together. **Capture selected** fills in the geometry for you. An optional process name lets the preset find a matching open app.
- **Global hotkeys** work on the foreground app. Each snap zone, layout preset, and placement action can have a shortcut. The Hotkeys tab shows when Windows has already assigned a combination to another app. Turn a shortcut off to release it while keeping the binding.
- **Defaults** include Ctrl+Alt+Arrow for the four halves, Ctrl+Alt+C to center, and Ctrl+Alt+M to maximize.
- **Settings** include Dark, Light, and OLED themes, refresh frequency, optional startup, and minimize to tray. List updates pause while the app is hidden or minimized.

## Settings and upgrades

Exit the previous version, replace `WindowSizer.exe`, and open it again. The default profile uses `%LocalAppData%\WindowSizer\settings.json` and reads existing v1.0 presets, layout IDs, shortcuts, and preferences. New installations refresh every two seconds. An existing refresh setting of Off is respected.

To keep a separate profile beside the executable, run `WindowSizer.exe --portable` from a writable folder. It uses `WindowSizerData\settings.json` there. Opening the same profile again brings its existing window forward.

## Build and verify

On Windows with the .NET 10 SDK, run these commands from the repository root.

```powershell
dotnet test WindowSizer.sln -c Release
dotnet run --project WindowSizer
dotnet publish WindowSizer/WindowSizer.csproj -c Release -p:PublishProfile=Standalone -o publish
```

To check a downloaded release locally, compare the first command's output with the release checksum. With GitHub CLI installed, the second command verifies its build provenance.

```powershell
Get-FileHash .\WindowSizer.exe -Algorithm SHA256
gh attestation verify .\WindowSizer.exe --repo Mxlted/WindowSizer
```

WindowSizer is also available as a module in [PowerDesk](https://github.com/Mxlted/PowerDesk). See the [MIT license](LICENSE) for reuse terms.
