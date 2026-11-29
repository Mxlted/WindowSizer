using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace WindowSizer.Services;

/// <summary>
/// Resolves a small executable icon to a frozen WPF BitmapSource, with a bounded LRU cache keyed
/// by full path (case-insensitive). Falls back to <c>null</c> when extraction fails. Bounded so
/// long-running sessions on machines with lots of executable churn don't grow memory unboundedly.
/// </summary>
public sealed class IconService
{
    private const int MaxEntries = 512;

    // LinkedList tracks LRU order; map points entries by path so we can move them to the front.
    private readonly LinkedList<(string Key, BitmapSource? Bmp)> _lru = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, BitmapSource? Bmp)>> _map =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();
    public BitmapSource? GetIcon(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return null;

        // Normalize: strip args / quotes if a command line was passed in.
        var path = exePath;
        if (string.IsNullOrWhiteSpace(path)) return null;

        lock (_sync)
        {
            if (_map.TryGetValue(path, out var existing))
            {
                _lru.Remove(existing);
                _lru.AddFirst(existing);
                return existing.Value.Bmp;
            }
        }

        BitmapSource? bmp = null;
        try
        {
            if (File.Exists(path))
            {
                using var ico = Icon.ExtractAssociatedIcon(path);
                if (ico is not null)
                {
                    bmp = Imaging.CreateBitmapSourceFromHIcon(
                        ico.Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(16, 16));
                    bmp?.Freeze();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            // Some protected processes have no accessible icon.
        }

        lock (_sync)
        {
            // Another thread may have raced us — if so, prefer the existing entry.
            if (_map.TryGetValue(path, out var existing))
            {
                _lru.Remove(existing);
                _lru.AddFirst(existing);
                return existing.Value.Bmp;
            }
            var node = new LinkedListNode<(string, BitmapSource?)>((path, bmp));
            _lru.AddFirst(node);
            _map[path] = node;
            while (_lru.Count > MaxEntries)
            {
                var last = _lru.Last!;
                _lru.RemoveLast();
                _map.Remove(last.Value.Key);
            }
        }
        return bmp;
    }
}
