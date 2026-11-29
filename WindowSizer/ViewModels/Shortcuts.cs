using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WindowSizer.Models;
using WindowSizer.Services;

namespace WindowSizer.ViewModels;

public partial class MainViewModel
{
    public void EnsureHotkeyBindings(Dictionary<string, string>? saved = null, List<string>? disabled = null)
    {
        var actions = SnapZone.All.Select(z => (Key: z.Id, Label: z.Label))
            .Concat([("Center", "Center"), ("Maximize", "Maximize"), ("Restore", "Restore"), ("NextMonitor", "Next display"), ("Undo", "Undo placement")])
            .Concat(LayoutPresets.Select(p => (p.Id, $"Layout · {p.Name}"))).ToList();
        foreach (var key in HotkeyBindings.Where(b => !actions.Any(a => a.Item1 == b.ActionName)).ToList()) HotkeyBindings.Remove(key);
        foreach (var (key, label) in actions)
        {
            if (HotkeyBindings.Any(b => b.ActionName == key)) continue;
            var legacy = LayoutPresets.FirstOrDefault(p => p.Id == key)?.Hotkey;
            var item = new HotkeyBindingViewModel
            {
                ActionName = key, EffectiveDisplayName = label,
                Binding = saved?.GetValueOrDefault(key) ?? legacy ?? "", Enabled = disabled?.Contains(key) != true
            };
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(item.Enabled)) { ApplyHotkeys(); SaveSettings(); }
            };
            HotkeyBindings.Add(item);
        }
    }

    public void ApplyHotkeys()
    {
        if (!_hotkeys.IsReady) return;
        _hotkeys.UnregisterAll();
        foreach (var b in HotkeyBindings)
        {
            if (string.IsNullOrEmpty(b.Binding)) { b.State = "Unassigned"; continue; }
            if (!HotkeysEnabled || !b.Enabled) { b.State = "Off"; continue; }
            b.State = _hotkeys.Register(b.ActionName, b.Binding, () =>
            {
                if (b.ActionName == "Undo") { UndoPlacement(); return; }
                var hwnd = _windowService.ForegroundTarget();
                if (hwnd != IntPtr.Zero) RunAction(b.ActionName, _windowService.DescribeWindow(hwnd));
            }) ?? "Active";
        }
    }

    public void AssignShortcut(HotkeyBindingViewModel item, string text)
    {
        var other = HotkeyBindings.FirstOrDefault(b => b != item && string.Equals(b.Binding, text, StringComparison.OrdinalIgnoreCase));
        if (other != null) StatusMessage = $"That shortcut is already assigned to {other.EffectiveDisplayName}.";
        else
        {
            item.Binding = text;
            StatusMessage = $"Saved shortcut for {item.EffectiveDisplayName}.";
            SaveSettings();
        }
        ApplyHotkeys();
        if (other == null && item.State is not ("Active" or "Off")) StatusMessage = $"{text} · {item.State}";
    }

    [RelayCommand]
    private void ClearHotkey(HotkeyBindingViewModel? binding)
    {
        if (binding == null) return;
        binding.Binding = "";
        ApplyHotkeys();
        SaveSettings();
    }
}

public sealed partial class HotkeyBindingViewModel : ObservableObject
{
    public required string ActionName { get; init; }
    public required string EffectiveDisplayName { get; init; }
    [ObservableProperty] private string binding = "";
    [ObservableProperty] private string state = "";
    [ObservableProperty] private bool enabled = true;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RecordLabel))] private bool isRecording;
    public string RecordLabel => IsRecording ? "Press keys…" : "Record";
}
