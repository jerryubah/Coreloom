using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Coreloom.App.Controls;
using Coreloom.ViewModels.Overlay;

namespace Coreloom.App.Overlay;

/// <summary>
/// Draws the overlay's readings off screen for <see cref="InGameDrawer"/>: the same template as the overlay's window and
/// its preview (OverlayContent), at the size it has on the game's screen, into premultiplied BGRA pixels; and where its
/// frame-time graph sits, which the drawer draws in at its own pace. Called on the UI thread twice a second.
/// </summary>
internal sealed class InGameRenderer
{
    private readonly Grid _root;
    private RenderTargetBitmap? _bitmap;

    public InGameRenderer(OverlayViewModel overlay)
    {
        var content = new ContentPresenter
        {
            Content = overlay,
            ContentTemplate = (DataTemplate)Application.Current.FindResource("OverlayContent"),
        };

        // As in the overlay's window: the readings with a 6 px margin around them.
        _root = new Grid { Margin = new Thickness(6), UseLayoutRounding = true, DataContext = overlay };
        TextOptions.SetTextFormattingMode(_root, TextFormattingMode.Display);
        _root.Children.Add(content);
    }

    /// <summary>The overlay at <paramref name="scale"/> pixels per unit, or null when it is empty or too big for a game's frame.</summary>
    public InGamePicture? Render(double scale, int maxWidth, int maxHeight)
    {
        _root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _root.DesiredSize;
        _root.Arrange(new Rect(size));
        _root.UpdateLayout();

        int width = (int)Math.Ceiling(size.Width * scale);
        int height = (int)Math.Ceiling(size.Height * scale);
        if (width < 2 || height < 2)
        {
            return null;
        }

        if (width > maxWidth || height > maxHeight)
        {
            scale *= Math.Min(maxWidth / (double)width, maxHeight / (double)height);
            width = Math.Min(maxWidth, (int)Math.Ceiling(size.Width * scale));
            height = Math.Min(maxHeight, (int)Math.Ceiling(size.Height * scale));
        }

        if (_bitmap is null || _bitmap.PixelWidth != width || _bitmap.PixelHeight != height || Math.Abs(_bitmap.DpiX - (96 * scale)) > 0.01)
        {
            _bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        }
        else
        {
            _bitmap.Clear();
        }

        _bitmap.Render(_root);
        byte[] pixels = new byte[width * height * 4];
        _bitmap.CopyPixels(pixels, width * 4, 0);

        (int X, int Y, int Width, int Height)? graphRect = null;
        uint color = 0xFFFFFF;
        double opacity = 1;
        double corner = 0;
        if (FindGraph(_root) is { } graph)
        {
            var bounds = graph.TransformToAncestor(_root).TransformBounds(new Rect(graph.RenderSize));
            bounds.Offset(VisualTreeHelper.GetOffset(_root)); // the margin is in the picture, but not in the transform (until 2.0.1 the graph sat 6 px too far up and left)
            int x = (int)Math.Round(bounds.X * scale);
            int y = (int)Math.Round(bounds.Y * scale);
            int w = Math.Min(width - x, (int)Math.Round(bounds.Width * scale));
            int h = Math.Min(height - y, (int)Math.Round(bounds.Height * scale));
            if (x >= 0 && y >= 0 && w > 1 && h > 1)
            {
                graphRect = (x, y, w, h);
                corner = graph.CornerRadius * scale;
                if (graph.Stroke is SolidColorBrush solid)
                {
                    color = ((uint)solid.Color.R << 16) | ((uint)solid.Color.G << 8) | solid.Color.B;
                }

                for (DependencyObject? node = graph; node is not null && !ReferenceEquals(node, _root); node = VisualTreeHelper.GetParent(node))
                {
                    if (node is UIElement element)
                    {
                        opacity *= element.Opacity;
                    }
                }
            }
        }

        return new InGamePicture(pixels, width, height, graphRect, color, opacity, scale, corner);
    }

    /// <summary>
    /// The overlay's frame-time graph, when it shows one (off screen nothing counts as IsVisible, so it goes by each
    /// element's own Visibility: collapsed branches are skipped).
    /// </summary>
    private static FrameGraph? FindGraph(DependencyObject node)
    {
        if (node is UIElement { Visibility: not Visibility.Visible })
        {
            return null;
        }

        if (node is FrameGraph { ActualWidth: > 0, ActualHeight: > 0 } graph)
        {
            return graph;
        }

        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
        {
            if (FindGraph(VisualTreeHelper.GetChild(node, i)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
