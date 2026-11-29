using System.Windows;
using System.Windows.Media;
using WindowSizer.Models;
using static WindowSizer.Services.NativeMethods;

namespace WindowSizer.Controls;

public sealed class ZonePreview : FrameworkElement
{
    public static readonly DependencyProperty ZoneProperty = DependencyProperty.Register(
        nameof(Zone), typeof(SnapZone), typeof(ZonePreview), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public SnapZone? Zone { get => (SnapZone?)GetValue(ZoneProperty); set => SetValue(ZoneProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        if (Zone is null || ActualWidth < 8 || ActualHeight < 8) return;
        var outline = (Brush)FindResource("ForegroundSecondary");
        var fill = (Brush)FindResource("Accent");
        dc.DrawRoundedRectangle(null, new Pen(outline, 1.25), new Rect(1, 1, ActualWidth - 2, ActualHeight - 2), 3, 3);
        var bounds = Zone.Bounds(new RECT(3, 3, (int)ActualWidth - 3, (int)ActualHeight - 3));
        dc.DrawRoundedRectangle(fill, null, new Rect(bounds.Left, bounds.Top, bounds.Width, bounds.Height), 1, 1);
    }
}
