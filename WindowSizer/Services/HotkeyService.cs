using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using static WindowSizer.Services.NativeMethods;

namespace WindowSizer.Services;

public class HotkeyService : IDisposable
{
    [Flags]
    public enum HotkeyModifiers : uint
    {
        None = 0x0000,
        Alt = 0x0001,
        Control = 0x0002,
        Shift = 0x0004,
        Win = 0x0008,
        NoRepeat = 0x4000
    }

    private readonly Dictionary<int, Action> _handlers = new();
    private readonly Dictionary<string, int> _idsByName = new();
    private int _nextId = 1;
    private HwndSource? _source;
    private IntPtr _hwnd;
    private bool _disposed;

    public bool IsReady => _hwnd != IntPtr.Zero && !_disposed;

    public void Initialize(Window window)
    {
        var helper = new WindowInteropHelper(window);
        _hwnd = helper.EnsureHandle();
        _source = HwndSource.FromHwnd(_hwnd);
        _source?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_handlers.TryGetValue(id, out var handler))
            {
                try { handler(); } catch { }
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public string? Register(string name, string text, Action handler)
    {
        if (!TryParse(text, out var modifiers, out var key)) return "Invalid shortcut";
        Unregister(name);
        int id = _nextId++;
        if (!RegisterHotKey(_hwnd, id, (uint)modifiers | MOD_NOREPEAT, (uint)KeyInterop.VirtualKeyFromKey(key)))
            return Marshal.GetLastWin32Error() switch
            {
                ERROR_HOTKEY_ALREADY_REGISTERED => "Already in use",
                ERROR_INVALID_PARAMETER => "Invalid shortcut",
                var code => $"Windows error {code}"
            };
        _handlers[id] = handler;
        _idsByName[name] = id;
        return null;
    }

    public void Unregister(string name)
    {
        if (_idsByName.TryGetValue(name, out int id))
        {
            UnregisterHotKey(_hwnd, id);
            _handlers.Remove(id);
            _idsByName.Remove(name);
        }
    }

    public void UnregisterAll()
    {
        foreach (var id in _handlers.Keys)
            UnregisterHotKey(_hwnd, id);
        _handlers.Clear();
        _idsByName.Clear();
        _nextId = 1;
    }

    public static bool TryParse(string text, out HotkeyModifiers modifiers, out Key key)
    {
        modifiers = HotkeyModifiers.None;
        key = Key.None;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (string.Equals(p, "Ctrl", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p, "Control", StringComparison.OrdinalIgnoreCase))
                modifiers |= HotkeyModifiers.Control;
            else if (string.Equals(p, "Alt", StringComparison.OrdinalIgnoreCase))
                modifiers |= HotkeyModifiers.Alt;
            else if (string.Equals(p, "Shift", StringComparison.OrdinalIgnoreCase))
                modifiers |= HotkeyModifiers.Shift;
            else if (string.Equals(p, "Win", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(p, "Windows", StringComparison.OrdinalIgnoreCase))
                modifiers |= HotkeyModifiers.Win;
            else
            {
                if (key != Key.None || !Enum.TryParse<Key>(p, true, out key) || !Enum.IsDefined(key))
                {
                    return false;
                }
            }
        }
        return modifiers != HotkeyModifiers.None && key is not (Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or
            Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) && KeyInterop.VirtualKeyFromKey(key) != 0;
    }

    public static string Format(HotkeyModifiers modifiers, Key key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        if (key != Key.None) parts.Add(key.ToString());
        return string.Join("+", parts);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnregisterAll();
        _source?.RemoveHook(WndProc);
    }
}
