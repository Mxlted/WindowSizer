using System.Collections.Generic;
using static WindowSizer.Services.NativeMethods;

namespace WindowSizer.Models;

public sealed record SnapZone(string Id, string Label, int Column, int Row, int Columns, int Rows, int Span = 1)
{
    public static IReadOnlyList<SnapZone> Halves { get; } =
    [
        new("SnapLeft", "Left half", 0, 0, 2, 1), new("SnapRight", "Right half", 1, 0, 2, 1),
        new("SnapTop", "Top half", 0, 0, 1, 2), new("SnapBottom", "Bottom half", 0, 1, 1, 2)
    ];
    public static IReadOnlyList<SnapZone> Corners { get; } =
    [
        new("TopLeft", "Top left", 0, 0, 2, 2), new("TopRight", "Top right", 1, 0, 2, 2),
        new("BottomLeft", "Bottom left", 0, 1, 2, 2), new("BottomRight", "Bottom right", 1, 1, 2, 2)
    ];
    public static IReadOnlyList<SnapZone> Thirds { get; } =
    [
        new("LeftThird", "Left third", 0, 0, 3, 1), new("MiddleThird", "Middle third", 1, 0, 3, 1),
        new("RightThird", "Right third", 2, 0, 3, 1), new("LeftWide", "Left ⅔", 0, 0, 3, 1, 2),
        new("RightWide", "Right ⅔", 1, 0, 3, 1, 2)
    ];

    public static IReadOnlyList<SnapZone> All { get; } = [.. Halves, .. Corners, .. Thirds];

    // Calculate shared edges from the same origin so odd widths tile without gaps.
    internal RECT Bounds(RECT area) => new(
        area.Left + (int)((long)area.Width * Column / Columns),
        area.Top + (int)((long)area.Height * Row / Rows),
        area.Left + (int)((long)area.Width * (Column + Span) / Columns),
        area.Top + (int)((long)area.Height * (Row + 1) / Rows));
}
