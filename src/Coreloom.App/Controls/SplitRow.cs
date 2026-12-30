using System.Windows;
using System.Windows.Controls;

namespace Coreloom.App.Controls;

/// <summary>
/// Two groups on one line, the first at the left edge and the second at the right, so the line ends flush with what's under
/// it. When they don't fit beside each other, the second goes below the first, at the left. (A wrapping row leaves whatever
/// is over at its right end, and drops single buttons onto a line of their own.)
/// </summary>
public sealed class SplitRow : Panel
{
    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(SplitRow),
        new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private bool _stacked;

    /// <summary>The gap between the groups, beside or below each other.</summary>
    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0;
        double height = 0;
        int shown = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (child.DesiredSize.Width > 0)
            {
                width += child.DesiredSize.Width + (shown++ > 0 ? Spacing : 0);
                height = Math.Max(height, child.DesiredSize.Height);
            }
        }

        _stacked = width > availableSize.Width + 0.5;
        if (!_stacked)
        {
            return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, height);
        }

        // Each on its own line, wrapping inside itself when even that is too narrow.
        height = 0;
        shown = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            if (child.DesiredSize.Width > 0)
            {
                height += child.DesiredSize.Height + (shown++ > 0 ? Spacing : 0);
            }
        }

        return new Size(availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        bool first = true;
        foreach (UIElement child in InternalChildren)
        {
            Size size = child.DesiredSize;
            if (_stacked)
            {
                child.Arrange(new Rect(0, y, finalSize.Width, size.Height));
                y += size.Width > 0 ? size.Height + Spacing : 0;
            }
            else
            {
                child.Arrange(new Rect(first ? 0 : Math.Max(0, finalSize.Width - size.Width), finalSize.Height - size.Height, size.Width, size.Height));
                first = false;
            }
        }

        return finalSize;
    }
}
