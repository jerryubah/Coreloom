using System.Windows;
using System.Windows.Media;
using Coreloom.ViewModels.Overlay;

namespace Coreloom.App.Controls;

/// <summary>
/// The overlay's graphics memory bar: what fills the game's memory as colored parts of the card's, on a faint track, with
/// a mark where Windows' budget for the game ends.
/// </summary>
public sealed class OverlayMemoryBar : FrameworkElement
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IReadOnlyList<OverlaySegment>), typeof(OverlayMemoryBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MarkProperty = DependencyProperty.Register(
        nameof(Mark), typeof(double), typeof(OverlayMemoryBar), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(OverlayMemoryBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MarkBrushProperty = DependencyProperty.Register(
        nameof(MarkBrush), typeof(Brush), typeof(OverlayMemoryBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<OverlaySegment>? Segments
    {
        get => (IReadOnlyList<OverlaySegment>?)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    /// <summary>Where the budget ends, as a share of the bar (0: no mark).</summary>
    public double Mark
    {
        get => (double)GetValue(MarkProperty);
        set => SetValue(MarkProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public Brush? MarkBrush
    {
        get => (Brush?)GetValue(MarkBrushProperty);
        set => SetValue(MarkBrushProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width < 2 || height < 1)
        {
            return;
        }

        // The mark stands a little taller than the bar, so it shows on the parts and on the track.
        double over = Math.Max(1, Math.Round(height * 0.3));
        var bar = new Rect(0, over, width, Math.Max(1, height - (2 * over)));
        double radius = Math.Min(bar.Height / 2, 3);
        dc.PushClip(new RectangleGeometry(bar, radius, radius));
        if (Track is not null)
        {
            dc.DrawRectangle(Track, null, bar);
        }

        double x = 0;
        foreach (var segment in Segments ?? [])
        {
            double part = Math.Max(1, segment.Share * width);
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(segment.Color));
            brush.Freeze();
            dc.DrawRectangle(brush, null, new Rect(x, bar.Y, Math.Max(0.5, part - 1), bar.Height)); // a hairline between the parts
            x += part;
        }

        dc.Pop();
        if (Mark is > 0 and < 1 && MarkBrush is not null)
        {
            dc.DrawRoundedRectangle(MarkBrush, null, new Rect(Math.Round(Mark * width) - 1, 0, 2, height), 1, 1);
        }
    }
}
