using Coreloom.Core.Gaming;
using Coreloom.Core.Settings;
using Coreloom.ViewModels.Infrastructure;
using Coreloom.ViewModels.Pages;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Tests;

/// <summary>
/// 1.9.6's Gaming page: Reflex gone and the overlay's status line. (Maximum graphics card performance, back in 1.9.6,
/// left with the Ultimate Performance plan in 2.1.0.)
/// </summary>
public class Release196ViewModelTests
{
    [Fact]
    public void TheGamingPage_HasNoReflexBoost_AndTheOverlaysStatus()
    {
        var (monitor, settings, _) = Fixture.Create();
        var context = new PageContext { Monitor = monitor, Settings = settings, Timeline = new TimelineViewModel(monitor.Engine.History), Tools = new ToolServices { Gaming = new FakeGaming() } };
        var page = new GamingViewModel(context);
        Assert.DoesNotContain(page.Boosts, b => b.Title.Contains("Reflex", StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith("Off.", page.OverlaySettings.DrawStatus);
        settings.Update("Overlay", s => s.Overlay.Enabled = true);
        page.OverlaySettings.SetLiveDrawStatus("Drawing inside game.exe: no window over it, so it costs no frames.");
        Assert.Contains("Drawing inside", page.OverlaySettings.DrawStatus);
        settings.Dispose();
    }
}
