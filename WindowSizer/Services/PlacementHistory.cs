using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Linq;
using WindowSizer.Models;
using static WindowSizer.Services.NativeMethods;

namespace WindowSizer.Services;

internal sealed class PlacementHistory
{
    private const int Limit = 32;
    private readonly List<Entry> _entries = [];
    public bool CanUndo => _entries.Count > 0;
    private sealed record Entry(IntPtr Handle, int ProcessId, uint ThreadId, string Title, WindowPlacement Placement, RECT? VisibleBounds, IntPtr Monitor);

    public bool Apply(WindowInfo target, Func<IntPtr, bool> action, WindowService windows)
    {
        if (!windows.Matches(target.Handle, target.ProcessId)) return false;
        using var dpi = PhysicalPixelScope.Enter();
        var thread = GetWindowThreadProcessId(target.Handle, out _);
        var before = Capture(target.Handle);
        if (before is null) return false;
        RECT? visible = before.Value.ShowCommand == SW_SHOWNORMAL ? windows.GetVisibleBounds(target.Handle) : null;
        var monitor = MonitorFromWindow(target.Handle, MONITOR_DEFAULTTONEAREST);
        bool succeeded = action(target.Handle);
        if (!windows.Matches(target.Handle, target.ProcessId)) return false;
        var after = Capture(target.Handle);
        if (!succeeded)
        {
            if (after.HasValue && !after.Value.Equals(before.Value)) SetWindowPlacement(target.Handle, before.Value);
            return false;
        }
        if (after.HasValue && after.Value.Equals(before.Value)) return true;
        if (_entries.Count == Limit) _entries.RemoveAt(0);
        _entries.Add(new Entry(target.Handle, target.ProcessId, thread, target.Title, before.Value, visible, monitor));
        return true;
    }

    public string Undo(WindowService windows)
    {
        using var dpi = PhysicalPixelScope.Enter();
        while (_entries.Count > 0)
        {
            var entry = _entries[^1];
            if (GetWindowThreadProcessId(entry.Handle, out int pid) != entry.ThreadId || pid != entry.ProcessId)
            {
                _entries.RemoveAt(_entries.Count - 1);
                continue;
            }
            if (!windows.CanManageWindow(entry.Handle) || !SetWindowPlacement(entry.Handle, entry.Placement))
                return $"Windows could not restore “{entry.Title}”.";
            // A per-monitor-aware app may resize itself on WM_DPICHANGED as it returns to its original display.
            // Preserve its original visible pixels when that display is still attached.
            if (entry.VisibleBounds is { } bounds && windows.EnumerateMonitorWorkAreas().Any(m => m.handle == entry.Monitor) &&
                !windows.GetVisibleBounds(entry.Handle).Equals(bounds) &&
                !windows.MoveAndResize(entry.Handle, bounds.Left, bounds.Top, bounds.Width, bounds.Height))
                return $"Windows could not restore the size of “{entry.Title}”.";
            _entries.RemoveAt(_entries.Count - 1);
            return $"Undid placement of “{entry.Title}”.";
        }
        return "No open window has a placement to undo.";
    }

    private static WindowPlacement? Capture(IntPtr hwnd)
    {
        var placement = new WindowPlacement { Length = (uint)Marshal.SizeOf<WindowPlacement>() };
        return GetWindowPlacement(hwnd, ref placement) ? placement : null;
    }
}
