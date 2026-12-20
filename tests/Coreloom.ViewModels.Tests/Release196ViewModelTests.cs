using Coreloom.Core.Gaming;
using Coreloom.Core.Settings;
using Coreloom.ViewModels.Infrastructure;
using Coreloom.ViewModels.Pages;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Tests;

/// <summary>
/// 1.9.6's Gaming page: Maximum graphics card performance back and the overlay's status line. (Its Overclocking &amp;
/// Undervolting tests went with the section in 1.9.9.)
/// </summary>
public class Release196ViewModelTests
{
    [Fact]
    public void TheGamingPage_HasMaximumPerformanceBack_AndTheOverlaysStatus()
    {
        var (monitor, settings, _) = Fixture.Create();
        var context = new PageContext { Monitor = monitor, Settings = settings, Timeline = new TimelineViewModel(monitor.Engine.History), Tools = new ToolServices { Gaming = new FakeGaming() } };
        var page = new GamingViewModel(context);
        Assert.Equal(GamingTweak.MaxGpuPerformance, page.Boosts[5].Tweak);
        Assert.Equal("Maximum graphics card performance", page.Boosts[5].Title);
        Assert.DoesNotContain(page.Boosts, b => b.Title.Contains("Reflex", StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith("Off.", page.OverlaySettings.DrawStatus);
        settings.Update("Overlay", s => s.Overlay.Enabled = true);
        page.OverlaySettings.SetLiveDrawStatus("Drawing inside game.exe: no window over it, so it costs no frames.");
        Assert.Contains("Drawing inside", page.OverlaySettings.DrawStatus);
        settings.Dispose();
    }
}
