using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Coreloom.App.Views;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;
using Coreloom.ViewModels.Overlay;
using Coreloom.ViewModels.Pages;
using Path = System.IO.Path;

namespace Coreloom.PageShots;

/// <summary>
/// 2.0.1: the overlay's views over a drawn landscape, with the sample game its settings preview uses, and the settings
/// card for each view.
/// </summary>
internal static class OverlayPictures
{
    public static async Task RunAsync(string output)
    {
        var data = new SampleData();
        var gaming = data.Page(c => new GamingViewModel(c));
        var card = gaming.OverlaySettings;
        void Set(Action<OverlaySettings> change) => data.Settings.Update("Overlay", s => change(s.Overlay));
        void Tick()
        {
            gaming.Refresh(data);
            card.Preview.Tick(null);
        }

        async Task ShootView(string name, double width, double height, Action<OverlaySettings> change, bool bright = false)
        {
            Set(s =>
            {
                s.View = OverlayView.Compact;
                s.CompactItems = OverlayCatalog.CompactDefaults();
                s.ExpandedItems = OverlayCatalog.ExpandedDefaults();
                s.Items = OverlayCatalog.Defaults();
                s.Suggestions = false;
                s.ShowHeader = true;
                change(s);
            });
            await Program.ShootAsync(Path.Combine(output, name), Scene(card.PreviewContent, width, height, bright), height, Tick, width);
        }

        await ShootView("overlay-view-compact.png", 420, 300, _ => { });
        await ShootView("overlay-view-expanded.png", 420, 640, s => s.View = OverlayView.Expanded);
        await ShootView("overlay-view-expanded-suggestions.png", 420, 720, s =>
        {
            s.View = OverlayView.Expanded;
            s.Suggestions = true;
        });
        await ShootView("overlay-view-expanded-bright.png", 420, 640, s => s.View = OverlayView.Expanded, bright: true);
        await ShootView("overlay-view-lines.png", 420, 300, s => s.View = OverlayView.Lines);
        await ShootView("overlay-view-compact-more.png", 420, 420, s =>
        {
            s.CompactItems = OverlayCatalog.Normalize([.. s.CompactItems, OverlayCatalog.GpuLoad, OverlayCatalog.GpuTemperature, OverlayCatalog.GpuPower, OverlayCatalog.CpuLoad, OverlayCatalog.CpuTemperature, OverlayCatalog.Ram, OverlayCatalog.GameVram]);
            s.Suggestions = true;
        });

        foreach (var view in new[] { OverlayView.Compact, OverlayView.Expanded, OverlayView.Lines })
        {
            Set(s =>
            {
                s.View = view;
                s.CompactItems = OverlayCatalog.CompactDefaults();
                s.Suggestions = false;
            });
            card.OpenCommand.Execute(null);
            await Program.ShootAsync(Path.Combine(output, $"overlay-settings-{view.ToString().ToLowerInvariant()}.png"), new GamingPage { DataContext = gaming }, 1900, Tick);
            card.CloseCommand.Execute(null);
        }

        data.Settings.Dispose();
        await ShootBothAsync(output);
    }

    /// <summary>Expanded and Compact beside each other over the landscape, for the website and the README (1440 × 960 points at 2×).</summary>
    private static async Task ShootBothAsync(string output)
    {
        const double Width = 1440, Height = 960;
        var pages = new List<(SampleData Data, GamingViewModel Gaming)>();
        foreach (var view in new[] { OverlayView.Expanded, OverlayView.Compact })
        {
            var data = new SampleData();
            var gaming = data.Page(c => new GamingViewModel(c));
            data.Settings.Update("Overlay", s => (s.Overlay.View, s.Overlay.FontSize) = (view, 20));
            pages.Add((data, gaming));
        }

        var scene = Scene(pages[0].Gaming.OverlaySettings.PreviewContent, Width, Height, bright: false);
        var expanded = (FrameworkElement)scene.Children[^1];
        expanded.Margin = new Thickness(240, 0, 0, 0);
        expanded.VerticalAlignment = VerticalAlignment.Center;
        var compact = Panel(pages[1].Gaming.OverlaySettings.PreviewContent);
        compact.Margin = new Thickness(0, 55, 240, 0);
        compact.HorizontalAlignment = HorizontalAlignment.Right;
        scene.Children.Add(compact);
        TextOptions.SetTextFormattingMode(scene, TextFormattingMode.Ideal); // drawn at 2×, where text needn't sit on whole points
        await Program.ShootAsync(Path.Combine(output, "windows-overlay-views.png"), scene, Height, () =>
        {
            foreach (var (data, gaming) in pages)
            {
                gaming.Refresh(data);
                gaming.OverlaySettings.Preview.Tick(null);
            }
        }, Width, dpi: 192);
        foreach (var (data, _) in pages)
        {
            data.Settings.Dispose();
        }
    }

    private static ContentControl Panel(OverlayViewModel overlay) => new()
    {
        Content = overlay,
        ContentTemplate = (DataTemplate)Application.Current.FindResource("OverlayContent"),
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(20),
        Focusable = false,
    };

    /// <summary>The overlay as it is, 20 px from the corner of a dusk landscape.</summary>
    private static Grid Scene(OverlayViewModel overlay, double width, double height, bool bright)
    {
        var scene = new Grid { Width = width, Height = height, ClipToBounds = true };
        scene.Background = new LinearGradientBrush(
        [
            new GradientStop(Color.FromRgb(0x24, 0x3B, 0x63), 0),
            new GradientStop(Color.FromRgb(0x8A, 0x6E, 0x92), 0.45),
            new GradientStop(Color.FromRgb(0xE8, 0xA9, 0x7C), 0.68),
            new GradientStop(Color.FromRgb(0x5B, 0x4A, 0x52), 1),
        ], new Point(0, 0), new Point(0, 1));
        if (bright)
        {
            // Snow under a white sky: as bright as a game gets.
            scene.Background = new LinearGradientBrush(Color.FromRgb(0xDD, 0xE8, 0xF4), Color.FromRgb(0xFF, 0xFF, 0xFF), 90);
        }
        else
        {
            scene.Children.Add(Ridge(width, height, 0.62, 0.10, 5, Color.FromRgb(0x6B, 0x5A, 0x7C)));
            scene.Children.Add(Ridge(width, height, 0.74, 0.08, 9, Color.FromRgb(0x3E, 0x3B, 0x56)));
            scene.Children.Add(Ridge(width, height, 0.88, 0.05, 14, Color.FromRgb(0x1D, 0x22, 0x33)));
        }

        scene.Children.Add(Panel(overlay));
        return scene;
    }

    private static Polygon Ridge(double width, double height, double level, double rise, int seed, Color color)
    {
        var points = new PointCollection { new(0, height) };
        for (int i = 0; i <= 24; i++)
        {
            double t = i / 24.0;
            double y = level - (rise * ((Math.Sin((t * 7.1) + seed) * 0.6) + (Math.Sin((t * 17.3) + (seed * 2)) * 0.3)));
            points.Add(new Point(t * width, y * height));
        }

        points.Add(new Point(width, height));
        return new Polygon { Points = points, Fill = new SolidColorBrush(color) };
    }
}
