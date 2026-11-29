using System;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WindowSizer.Models;

/// <summary>A top-level window. Geometry is the visible frame in physical pixels.</summary>
public sealed partial class WindowInfo : ObservableObject
{
    public IntPtr Handle { get; init; }
    [ObservableProperty] private string _title = string.Empty;
    public string ProcessName { get; init; } = string.Empty;
    public string ExePath { get; init; } = string.Empty;
    public int ProcessId { get; init; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Geometry))] private int _x;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Geometry))] private int _y;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Geometry), nameof(Dimensions))] private int _width;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Geometry), nameof(Dimensions))] private int _height;
    [ObservableProperty] private bool _isTopmost;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StateLabel))] private bool _isMinimized;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StateLabel))] private bool _isMaximized;
    [ObservableProperty] private string _monitor = string.Empty;
    [ObservableProperty] private BitmapSource? _icon;

    public void UpdateFrom(WindowInfo current)
    {
        Title = current.Title;
        X = current.X;
        Y = current.Y;
        Width = current.Width;
        Height = current.Height;
        IsTopmost = current.IsTopmost;
        IsMinimized = current.IsMinimized;
        IsMaximized = current.IsMaximized;
        Monitor = current.Monitor;
        Icon = current.Icon;
    }

    public string Dimensions => $"{Width} × {Height}";
    public string Geometry => $"{Width} × {Height} @ {X},{Y}";

    /// <summary>Short state word for the grid; empty for a normal window.</summary>
    public string StateLabel => IsMinimized ? "Min" : IsMaximized ? "Max" : string.Empty;
}
