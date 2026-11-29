using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WindowSizer.Models;
using WindowSizer.Services;

namespace WindowSizer.ViewModels;

public partial class MainViewModel
{
    private readonly PlacementHistory _history = new();
    private Task? _refreshTask;
    private bool _refreshAgain;
    private (string X, string Y, string Width, string Height) _editorBaseline;

    public ICollectionView WindowList { get; }
    [ObservableProperty] private string searchText = "";
    [ObservableProperty] private string targetX = "0";
    [ObservableProperty] private string targetY = "0";
    [ObservableProperty] private string targetWidth = "1280";
    [ObservableProperty] private string targetHeight = "720";
    public bool HasSelection => SelectedWindow != null;
    public bool CanEditGeometry => SelectedWindow is { IsMinimized: false };
    public bool HasNoResults => WindowList.IsEmpty;
    public string WindowCount => $"{WindowList.Cast<WindowInfo>().Count()} of {Windows.Count}";
    public bool CanUndo => _history.CanUndo;

    public static bool MatchesSearch(WindowInfo window, string query)
    {
        query = query.Trim();
        return window.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               window.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               window.Monitor.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    partial void OnSearchTextChanged(string value)
    {
        WindowList.Refresh();
        if (SelectedWindow != null && !MatchesSearch(SelectedWindow, value)) SelectedWindow = null;
        NotifyList();
    }

    partial void OnSelectedWindowChanged(WindowInfo? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(CanEditGeometry));
        if (value != null) SyncEditor(value);
    }

    private void SyncEditor(WindowInfo w)
    {
        (TargetX, TargetY, TargetWidth, TargetHeight) = (w.X.ToString(), w.Y.ToString(), w.Width.ToString(), w.Height.ToString());
        _editorBaseline = (TargetX, TargetY, TargetWidth, TargetHeight);
    }

    private void NotifyList()
    {
        OnPropertyChanged(nameof(WindowCount));
        OnPropertyChanged(nameof(HasNoResults));
    }

    [RelayCommand]
    public Task RefreshWindows()
    {
        if (_backgroundPaused) return Task.CompletedTask;
        if (_refreshTask is { IsCompleted: false })
        {
            _refreshAgain = true;
            return _refreshTask;
        }
        return _refreshTask = RefreshCoreAsync();
    }

    private async Task RefreshCoreAsync()
    {
        do
        {
            _refreshAgain = false;
            try
            {
                var snapshot = await Task.Run(_windowService.EnumerateWindows);
                if (!_backgroundPaused) MergeWindows(snapshot);
            }
            catch (Exception ex) { StatusMessage = $"Could not refresh the window list. {ex.Message}"; }
        } while (_refreshAgain && !_backgroundPaused);
    }

    internal void MergeWindows(List<WindowInfo> current)
    {
        var incoming = current.ToDictionary(w => w.Handle);
        var selected = SelectedWindow;
        var draft = (TargetX, TargetY, TargetWidth, TargetHeight);
        var baseline = _editorBaseline;
        bool editorUnchanged = baseline == draft;
        bool refilter = false;
        for (int i = Windows.Count - 1; i >= 0; i--)
        {
            var row = Windows[i];
            if (!incoming.TryGetValue(row.Handle, out var fresh) || fresh.ProcessId != row.ProcessId)
            {
                Windows.RemoveAt(i);
                continue;
            }
            refilter |= row.Title != fresh.Title || row.Monitor != fresh.Monitor;
            row.UpdateFrom(fresh);
            incoming.Remove(row.Handle);
        }
        foreach (var row in incoming.Values) Windows.Add(row);
        if (refilter) WindowList.Refresh();
        if (selected != null && Windows.Contains(selected) && MatchesSearch(selected, SearchText))
        {
            if (!ReferenceEquals(SelectedWindow, selected))
            {
                SelectedWindow = selected;
                if (!editorUnchanged)
                {
                    (TargetX, TargetY, TargetWidth, TargetHeight) = draft;
                    _editorBaseline = baseline;
                }
            }
            if (editorUnchanged) SyncEditor(selected);
        }
        else if (selected != null) SelectedWindow = null;
        OnPropertyChanged(nameof(CanEditGeometry));
        OnPropertyChanged(nameof(HasMultipleMonitors));
        NotifyList();
    }

    [RelayCommand]
    private void ClearSelection() => SelectedWindow = null;

    [RelayCommand]
    private void ApplyManualResize()
    {
        if (!CanEditGeometry) return;
        if (!int.TryParse(TargetX, out var x) || !int.TryParse(TargetY, out var y) ||
            !int.TryParse(TargetWidth, out var w) || !int.TryParse(TargetHeight, out var h) || !WindowSizerLogic.ValidGeometry(x, y, w, h))
        {
            StatusMessage = "Enter whole pixel values. Width and height must be at least 50."; return;
        }
        Place(SelectedWindow, handle => _windowService.MoveAndResize(handle, x, y, w, h), $"Applied {w} × {h} at {x}, {y}",
            new NativeMethods.RECT(x, y, x + w, y + h));
    }

    [RelayCommand]
    private void Snap(SnapZone? zone)
    {
        if (zone != null) Place(SelectedWindow, h => _windowService.Snap(h, zone), zone.Label);
    }

    [RelayCommand]
    private void WindowAction(string action) => RunAction(action, SelectedWindow);

    public void RunAction(string action, WindowInfo? target)
    {
        if (action == "Undo") { UndoPlacement(); return; }
        if (target is null) { StatusMessage = "Select an open window first."; return; }
        if (SnapZone.All.FirstOrDefault(z => z.Id == action) is { } zone)
        {
            Place(target, h => _windowService.Snap(h, zone), zone.Label);
            return;
        }
        switch (action)
        {
            case "Center": Place(target, _windowService.Center, "Centered"); break;
            case "Maximize": Place(target, _windowService.Maximize, "Maximized"); break;
            case "Restore": Place(target, _windowService.Restore, "Restored"); break;
            case "NextMonitor": Place(target, _windowService.MoveToNextMonitor, "Moved to next display"); break;
            case "Pin":
            case "Front":
                bool ok = _windowService.Matches(target.Handle, target.ProcessId) &&
                    (action == "Front" ? _windowService.BringToFront(target.Handle) : _windowService.SetTopmost(target.Handle, !target.IsTopmost));
                StatusMessage = ok ? (action == "Front" ? "Brought window to front." : target.IsTopmost ? "Window unpinned." : "Window pinned on top.")
                    : "Windows could not change this window.";
                _ = RefreshWindows();
                break;
            default:
                if (LayoutPresets.FirstOrDefault(p => p.Id == action) is { } layout)
                    Place(target, h => _windowService.MoveAndResize(h, layout.X, layout.Y, layout.Width, layout.Height), layout.Name);
                break;
        }
    }

    private void Place(WindowInfo? target, Func<IntPtr, bool> action, string description, NativeMethods.RECT? requested = null)
    {
        if (target == null) { StatusMessage = "Select an open window first."; return; }
        if (_history.Apply(target, action, _windowService))
        {
            StatusMessage = $"{description} · {target.Title}";
            if (SelectedWindow?.Handle == target.Handle && _windowService.DescribeWindow(target.Handle) is { } actual)
            {
                SelectedWindow.UpdateFrom(actual);
                SyncEditor(actual);
                if (requested is { } desired && (actual.X, actual.Y, actual.Width, actual.Height) !=
                    (desired.Left, desired.Top, desired.Width, desired.Height))
                    StatusMessage = $"Window accepted {actual.Width} × {actual.Height} at {actual.X}, {actual.Y}.";
            }
        }
        else StatusMessage = "Windows could not place this window. It may have closed or may restrict resizing.";
        UndoPlacementCommand.NotifyCanExecuteChanged();
        _ = RefreshWindows();
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void UndoPlacement()
    {
        StatusMessage = _history.Undo(_windowService);
        UndoPlacementCommand.NotifyCanExecuteChanged();
        _ = RefreshWindows();
    }
}
