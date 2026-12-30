using System.Windows;
using System.Windows.Media;

namespace Coreloom.App.Controls;

/// <summary>
/// A thin meter under a number (the tuning presets' score and power, since 2.1.0): a rounded track, filled up to
/// <see cref="Value"/> in one color, with a small mark across it at <see cref="Mark"/> (the score target).
/// </summary>
public sealed class MeterBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(MeterBar), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>0 … 1 along the track, or NaN for no mark.</summary>
    public static readonly DependencyProperty MarkProperty = DependencyProperty.Register(
        nameof(Mark), typeof(double), typeof(MeterBar), new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(MeterBar), new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(MeterBar), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MarkBrushProperty = DependencyProperty.Register(
        nameof(MarkBrush), typeof(Brush), typeof(MeterBar), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Thickness = 4;
    private const double MarkHeight = 10;

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Mark
    {
        get => (double)GetValue(MarkProperty);
        set => SetValue(MarkProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush Track
    {
        get => (Brush)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public Brush MarkBrush
    {
        get => (Brush)GetValue(MarkBrushProperty);
        set => SetValue(MarkBrushProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 60 : availableSize.Width, MarkHeight);

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        if (width < Thickness)
        {
            return;
        }

        double y = (ActualHeight - Thickness) / 2;
        const double Round = Thickness / 2;
        dc.DrawRoundedRectangle(Track, null, new Rect(0, y, width, Thickness), Round, Round);
        double value = double.IsFinite(Value) ? Math.Clamp(Value, 0, 1) : 0;
        if (value > 0)
        {
            dc.DrawRoundedRectangle(Fill, null, new Rect(0, y, Math.Max(Thickness, width * value), Thickness), Round, Round);
        }

        if (double.IsFinite(Mark))
        {
            double x = Math.Clamp(width * Math.Clamp(Mark, 0, 1), 1, width - 1);
            dc.DrawRoundedRectangle(MarkBrush, null, new Rect(x - 1, (ActualHeight - MarkHeight) / 2, 2, MarkHeight), 1, 1);
        }
    }
}
