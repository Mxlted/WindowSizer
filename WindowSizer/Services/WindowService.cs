using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using WindowSizer.Models;

namespace WindowSizer.Services;

public class WindowService
{
    #region Win32 P/Invoke

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    private const int GWL_EXSTYLE = -20;
    private const int GWL_STYLE = -16;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const int WS_EX_TOPMOST = 0x00000008;

    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_FRAMECHANGED = 0x0020;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);

    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    private const int SW_RESTORE = 9;
    private const int SW_MAXIMIZE = 3;
    private const int SW_MINIMIZE = 6;
    private const int SW_SHOWNORMAL = 1;

    #endregion

    private readonly IntPtr _ownHandle;

    public WindowService(IntPtr ownHandle = default)
    {
        _ownHandle = ownHandle;
    }

    private IntPtr OwnHandle =>
        _ownHandle != IntPtr.Zero ? _ownHandle : Process.GetCurrentProcess().MainWindowHandle;

    public List<WindowInfo> EnumerateWindows()
    {
        var results = new List<WindowInfo>();
        var ownHandle = OwnHandle;

        EnumWindows((hWnd, _) =>
        {
            try
            {
                if (hWnd == ownHandle) return true;
                if (!IsWindowVisible(hWnd)) return true;

                int titleLength = GetWindowTextLength(hWnd);
                if (titleLength == 0) return true;

                var sb = new StringBuilder(titleLength + 1);
                GetWindowText(hWnd, sb, sb.Capacity);
                var title = sb.ToString();
                if (string.IsNullOrWhiteSpace(title)) return true;

                int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0 && (exStyle & WS_EX_APPWINDOW) == 0)
                    return true;

                if (!GetWindowRect(hWnd, out var rect)) return true;
                if (rect.Width <= 0 || rect.Height <= 0) return true;

                GetWindowThreadProcessId(hWnd, out uint pid);
                string processName = "Unknown";
                try
                {
                    using var proc = Process.GetProcessById((int)pid);
                    processName = proc.ProcessName;
                }
                catch { /* ignored */ }

                bool isTopmost = (exStyle & WS_EX_TOPMOST) != 0;

                results.Add(new WindowInfo(
                    hWnd,
                    title,
                    processName,
                    rect.Left,
                    rect.Top,
                    rect.Width,
                    rect.Height,
                    isTopmost));
            }
            catch { /* skip problematic windows */ }
            return true;
        }, IntPtr.Zero);

        return results;
    }

    public WindowInfo? GetWindowInfo(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return null;
        if (!IsWindowVisible(handle)) return null;
        if (!GetWindowRect(handle, out var rect)) return null;

        int titleLength = GetWindowTextLength(handle);
        var sb = new StringBuilder(titleLength + 1);
        GetWindowText(handle, sb, sb.Capacity);

        GetWindowThreadProcessId(handle, out uint pid);
        string processName = "Unknown";
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            processName = proc.ProcessName;
        }
        catch { }

        int exStyle = GetWindowLong(handle, GWL_EXSTYLE);
        bool isTopmost = (exStyle & WS_EX_TOPMOST) != 0;

        return new WindowInfo(handle, sb.ToString(), processName, rect.Left, rect.Top, rect.Width, rect.Height, isTopmost);
    }

    public IntPtr GetActiveWindow() => GetForegroundWindow();

    public bool BringToFront(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return false;
        if (IsIconic(handle)) ShowWindow(handle, SW_RESTORE);
        return SetForegroundWindow(handle);
    }

    public bool ResizeAndMove(IntPtr handle, int x, int y, int width, int height)
    {
        if (handle == IntPtr.Zero) return false;

        // Restore from minimized OR maximized — SetWindowPos on a maximized window
        // is ignored (the window snaps back to its maximized rect).
        if (IsIconic(handle) || IsZoomed(handle))
            ShowWindow(handle, SW_RESTORE);

        bool ok = SetWindowPos(handle, IntPtr.Zero, x, y, width, height,
            SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

        if (!ok)
        {
            // fallback for stubborn windows
            ok = MoveWindow(handle, x, y, width, height, true);
        }
        return ok;
    }

    public bool Resize(IntPtr handle, int width, int height)
    {
        var info = GetWindowInfo(handle);
        if (info == null) return false;
        return ResizeAndMove(handle, info.X, info.Y, width, height);
    }

    public bool Move(IntPtr handle, int x, int y)
    {
        var info = GetWindowInfo(handle);
        if (info == null) return false;
        return ResizeAndMove(handle, x, y, info.Width, info.Height);
    }

    public bool ToggleTopmost(IntPtr handle)
    {
        var info = GetWindowInfo(handle);
        if (info == null) return false;
        var insertAfter = info.IsTopMost ? HWND_NOTOPMOST : HWND_TOPMOST;
        return SetWindowPos(handle, insertAfter, 0, 0, 0, 0, 0x0001 | 0x0002 | SWP_NOACTIVATE);
    }

    public bool SetTopmost(IntPtr handle, bool topmost)
    {
        var insertAfter = topmost ? HWND_TOPMOST : HWND_NOTOPMOST;
        return SetWindowPos(handle, insertAfter, 0, 0, 0, 0, 0x0001 | 0x0002 | SWP_NOACTIVATE);
    }

    public bool Maximize(IntPtr handle) => ShowWindow(handle, SW_MAXIMIZE);
    public bool Restore(IntPtr handle) => ShowWindow(handle, SW_RESTORE);
    public bool Minimize(IntPtr handle) => ShowWindow(handle, SW_MINIMIZE);

    public RECT GetMonitorWorkArea(IntPtr handle)
    {
        var hMonitor = MonitorFromWindow(handle, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (GetMonitorInfo(hMonitor, ref info))
            return info.rcWork;
        return new RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
    }

    public bool SnapLeft(IntPtr handle)
    {
        var area = GetMonitorWorkArea(handle);
        return ResizeAndMove(handle, area.Left, area.Top, area.Width / 2, area.Height);
    }

    public bool SnapRight(IntPtr handle)
    {
        var area = GetMonitorWorkArea(handle);
        return ResizeAndMove(handle, area.Left + area.Width / 2, area.Top, area.Width / 2, area.Height);
    }

    public bool SnapTop(IntPtr handle)
    {
        var area = GetMonitorWorkArea(handle);
        return ResizeAndMove(handle, area.Left, area.Top, area.Width, area.Height / 2);
    }

    public bool SnapBottom(IntPtr handle)
    {
        var area = GetMonitorWorkArea(handle);
        return ResizeAndMove(handle, area.Left, area.Top + area.Height / 2, area.Width, area.Height / 2);
    }

    public bool CenterOnScreen(IntPtr handle)
    {
        var info = GetWindowInfo(handle);
        if (info == null) return false;
        var area = GetMonitorWorkArea(handle);
        int x = area.Left + (area.Width - info.Width) / 2;
        int y = area.Top + (area.Height - info.Height) / 2;
        return ResizeAndMove(handle, x, y, info.Width, info.Height);
    }

    public bool MoveToMonitor(IntPtr handle, int monitorIndex)
    {
        var monitors = GetAllMonitors();
        if (monitorIndex < 0 || monitorIndex >= monitors.Count) return false;
        var info = GetWindowInfo(handle);
        if (info == null) return false;
        var target = monitors[monitorIndex];
        int x = target.Left + (target.Width - info.Width) / 2;
        int y = target.Top + (target.Height - info.Height) / 2;
        return ResizeAndMove(handle, x, y, info.Width, info.Height);
    }

    public List<RECT> GetAllMonitors()
    {
        var monitors = new List<RECT>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, ref RECT rect, IntPtr data) =>
        {
            var mi = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(hMon, ref mi))
                monitors.Add(mi.rcWork);
            return true;
        }, IntPtr.Zero);
        return monitors;
    }

    public IntPtr FindWindowByProcessName(string processName)
    {
        IntPtr found = IntPtr.Zero;
        var ownHandle = OwnHandle;
        EnumWindows((hWnd, _) =>
        {
            if (hWnd == ownHandle) return true;
            if (!IsWindowVisible(hWnd)) return true;
            if (GetWindowTextLength(hWnd) == 0) return true;
            GetWindowThreadProcessId(hWnd, out uint pid);
            try
            {
                using var proc = Process.GetProcessById((int)pid);
                if (string.Equals(proc.ProcessName, processName, StringComparison.OrdinalIgnoreCase))
                {
                    found = hWnd;
                    return false;
                }
            }
            catch { }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
