using System.Text.Json;
using Coreloom.Core.Gaming;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;
using Coreloom.ViewModels.Connect;
using Coreloom.ViewModels.Infrastructure;
using Coreloom.ViewModels.Overlay;
using Coreloom.ViewModels.Pages;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Tests;

/// <summary>1.9.5: the overlay's real FPS and input latency, its exclusive-fullscreen switch, and the Reflex boost.</summary>
public class Release195ViewModelTests
{
    private sealed class FakeInsights : IFrameInsightSource
    {
        public bool IsAvailable { get; set; } = true;

        public string? Problem { get; set; }

        public Dictionary<int, FrameInsight> Insights { get; } = [];

        public FrameInsight? Get(int processId) => Insights.TryGetValue(processId, out var insight) ? insight : null;
    }

    private sealed class FakeRates : IFrameRateSource
    {
        public bool IsAvailable => true;

        public string? Problem => null;

        public Dictionary<int, FrameRateStats> Rates { get; } = [];

        public FrameRateStats? Get(int processId) => Rates.TryGetValue(processId, out var stats) ? stats : null;

        public int RecentFrameTimes(int processId, Span<double> buffer, out double newestAgeMilliseconds)
        {
            newestAgeMilliseconds = 0;
            return 0;
        }
    }

    private static string Line(OverlayGroupViewModel group) =>
        group.Label + ": " + string.Join(" ", group.Values.Select(v => v.HasUnit ? $"{v.Number} {v.Unit}" : v.Number));

    private static (GamingViewModel Page, FakeGaming Fake, SettingsService Settings) CreateGaming(Action<FakeGaming>? setup = null)
    {
        var (monitor, settings, _) = Fixture.Create();
        var fake = new FakeGaming();
        setup?.Invoke(fake);
        var context = new PageContext
        {
            Monitor = monitor,
            Settings = settings,
            Timeline = new TimelineViewModel(monitor.Engine.History),
            Tools = new ToolServices { Gaming = fake },
        };
        var page = new GamingViewModel(context) { Now = () => new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero) };
        page.Activate(monitor.Engine.LatestFrame);
        return (page, fake, settings);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (int i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition(), "Timed out waiting for the condition.");
    }

    // ---- The overlay ----------------------------------------------------------------------------------------

    [Fact]
    public void RealFps_AndInputLatency_OnTheFpsLine_FromPresentMon()
    {
        var (monitor, settings, _) = Fixture.Create();
        var overlay = Fixture.Context(monitor, settings).Overlay;
        var insights = new FakeInsights();
        insights.Insights[1234] = new FrameInsight(119.6, 59.8, RenderedFrameSource.ReflexMarkers, 2, 41.4, null);
        overlay.FrameInsights = insights;
        Assert.False(overlay.NeedsFrameInsight); // off until chosen
        settings.Update("Overlay", s => s.Overlay.Items = [OverlayCatalog.Fps, OverlayCatalog.RealFps, OverlayCatalog.InputLatency]);
        Assert.True(overlay.NeedsFrameInsight);
        Assert.True(overlay.NeedsFrameRates); // FPS itself still comes from Coreloom's own counter

        overlay.Tick(1234);
        Assert.Equal("FPS: — 60 real · 2× FG 41 ms lag", Line(overlay.Groups[0]));

        insights.Insights[1234] = new FrameInsight(144, 144, RenderedFrameSource.Presents, null, null, 18.2);
        overlay.Tick(1234);
        Assert.Equal("FPS: — 144 real 18 ms lag", Line(overlay.Groups[0]));

        overlay.Tick(99); // not measured
        Assert.Equal("FPS: — — real — ms lag", Line(overlay.Groups[0]));
        settings.Dispose();
    }

    [Fact]
    public void RealFps_WithoutFrameGeneration_IsFpsItself_AndWithIt_PresentMonsCount()
    {
        var (monitor, settings, _) = Fixture.Create();
        var overlay = Fixture.Context(monitor, settings).Overlay;
        var rates = new FakeRates();
        rates.Rates[1234] = new FrameRateStats(54.2, 18.4, 47, 54);
        var insights = new FakeInsights();
        insights.Insights[1234] = new FrameInsight(48.4, 47.9, RenderedFrameSource.ReflexMarkers, null, null, 20.1);
        overlay.FrameRates = rates;
        overlay.FrameInsights = insights;
        settings.Update("Overlay", s => s.Overlay.Items = [OverlayCatalog.Fps, OverlayCatalog.RealFps]);

        // The same frames counted twice over slightly different seconds: real FPS shows FPS's number, not 48 beside 54.
        overlay.Tick(1234);
        Assert.Equal("FPS: 54 54 real", Line(overlay.Groups[0]));

        // With frame generation PresentMon's count of the game's own frames.
        insights.Insights[1234] = new FrameInsight(49.4, 24.9, RenderedFrameSource.ReflexMarkers, 2, null, 19.7);
        overlay.Tick(1234);
        Assert.Equal("FPS: 54 25 real · 2× FG", Line(overlay.Groups[0]));
        settings.Dispose();
    }

    [Fact]
    public void InputLatency_IsTinted_AtHighLatency()
    {
        var (monitor, settings, _) = Fixture.Create();
        var overlay = Fixture.Context(monitor, settings).Overlay;
        var insights = new FakeInsights();
        overlay.FrameInsights = insights;
        settings.Update("Overlay", s => s.Overlay.Items = [OverlayCatalog.InputLatency]);
        string Color(double ms)
        {
            insights.Insights[7] = new FrameInsight(60, 60, RenderedFrameSource.Presents, null, null, ms);
            overlay.Tick(7);
            return overlay.Groups[0].Values.Single(v => v.Id == OverlayCatalog.InputLatency).Color;
        }

        Assert.Equal(settings.Current.Overlay.TextColor, Color(25));
        Assert.Equal(OverlayViewModel.WarningColor, Color(70));
        Assert.Equal(OverlayViewModel.CriticalColor, Color(120));
        settings.Dispose();
    }

    [Fact]
    public void SettingsCard_ExplainsPresentMon_OrWhyItCant_AndHasTheFullscreenSwitch()
    {
        var (monitor, settings, _) = Fixture.Create();
        var context = Fixture.Context(monitor, settings);
        var card = new OverlaySettingsViewModel(settings, context.Overlay);
        Assert.Null(card.InsightNote); // nothing chosen that needs PresentMon
        Assert.Contains(card.ItemGroups.Single(g => g.Group == OverlayGroup.FrameRate).Items, i => i.Id == OverlayCatalog.RealFps && i.Name == "Real FPS (frame generation)");
        Assert.Contains(card.ItemGroups.Single(g => g.Group == OverlayGroup.FrameRate).Items, i => i.Id == OverlayCatalog.InputLatency);

        card.ItemGroups.Single(g => g.Group == OverlayGroup.FrameRate).Items.Single(i => i.Id == OverlayCatalog.InputLatency).IsShown = true;
        Assert.Equal(OverlaySettingsViewModel.InsightExplanation, card.InsightNote);
        context.Overlay.FrameInsights = new FakeInsights { IsAvailable = false, Problem = "PresentMon isn't here." };
        card.RefreshFrameRateNote();
        Assert.Equal("PresentMon isn't here.", card.InsightNote);

        Assert.False(card.ShowOverExclusiveFullscreen);
        card.ShowOverExclusiveFullscreen = true;
        Assert.True(settings.Current.Overlay.ShowOverExclusiveFullscreen);

        var mac = new OverlaySettingsViewModel(settings, context.Overlay, mac: true);
        Assert.Null(mac.InsightNote);
        Assert.DoesNotContain(mac.ItemGroups.SelectMany(g => g.Items), i => OverlayCatalog.IsInsight(i.Id));
        settings.Dispose();
    }

    [Fact]
    public void PhoneOverlay_DoesNotOfferPresentMonReadings()
    {
        var (monitor, settings, _) = Fixture.Create();
        settings.Update("Overlay", s => s.Overlay.Items = [OverlayCatalog.Fps, OverlayCatalog.RealFps]);
        var remote = new RemoteOverlay(Fixture.Context(monitor, settings), frameRates: null);
        using var json = JsonDocument.Parse(remote.Values(monitor.Engine.LatestFrame));
        var catalog = json.RootElement.GetProperty("catalog").EnumerateArray().Select(c => c.GetProperty("id").GetString()).ToList();
        Assert.DoesNotContain(OverlayCatalog.RealFps, catalog);
        Assert.DoesNotContain(OverlayCatalog.InputLatency, catalog);
        settings.Dispose();
    }

    // ---- The Reflex boost ---------------------------------------------------------------------------------

    [Fact]
    public async Task Reflex_TakesTheOldPowerModeSwitchesPlace()
    {
        var (page, fake, settings) = CreateGaming();
        await page.RefreshCommand.ExecuteAsync(null);
        var titles = page.Boosts.Select(b => b.Title).ToList();
        Assert.DoesNotContain("Maximum graphics card performance", titles);
        Assert.Equal(5, titles.IndexOf("Reflex low latency")); // where the power mode switch was
        var reflex = page.ReflexBoost;
        Assert.Equal(GamingTweak.Reflex, reflex.Tweak);
        Assert.Equal("Latency", reflex.Category);
        Assert.Equal("NVIDIA", reflex.Tag);
        Assert.True(reflex.HasDetails);
        Assert.False(reflex.IsOn);

        reflex.IsOn = true;
        await WaitFor(() => fake.Tweaks[GamingTweak.Reflex].IsOn);
        settings.Dispose();
    }

    [Fact]
    public async Task Reflex_OneTimePowerModeCleanUp_IsRemembered()
    {
        var (page, fake, settings) = CreateGaming(f => f.HadMaxPerformance = true);
        await page.RefreshCommand.ExecuteAsync(null); // the page's first status read already did it
        Assert.True(settings.Current.Gaming.MaxGpuPerformanceRetired);
        Assert.False(fake.HadMaxPerformance);
        settings.Dispose();
    }

    [Fact]
    public async Task Reflex_Details_ListTheLibrarysReflexGames()
    {
        var (page, _, settings) = CreateGaming();
        await page.RefreshCommand.ExecuteAsync(null);
        await WaitFor(() => page.LibrarySnapshot().Count == 3);
        page.FindReflex = (folder, _) => folder switch
        {
            @"D:\Steam\steamapps\common\Cyberpunk 2077" => "DLSS Frame Generation (with Reflex)",
            @"D:\Epic\AlanWake2" => "NVIDIA Reflex",
            _ => null,
        };

        page.ReflexBoost.DetailsCommand!.Execute(null);
        Assert.True(page.Details.IsOpen);
        Assert.Equal("Reflex low latency", page.Details.Title);
        await page.ScanReflexAsync();
        var rows = page.Details.Rows;
        Assert.Equal("Driver low latency mode", rows[0].Name);
        Assert.Equal("Off", rows[0].Value);
        Assert.Contains(rows, r => r.Name == "Alan Wake 2" && r.Value == "Reflex");
        Assert.Contains(rows, r => r.Name == "Cyberpunk 2077" && r.Value == "Frame Generation + Reflex");
        Assert.DoesNotContain(rows, r => r.Name.Contains("Witcher", StringComparison.Ordinal));
        Assert.Null(page.Details.EmptyText);
        Assert.Contains("only the game can", page.Details.Note, StringComparison.Ordinal);

        page.FindReflex = (_, _) => null;
        await page.ScanReflexAsync();
        Assert.Contains("look for NVIDIA Reflex", page.Details.EmptyText, StringComparison.Ordinal);
        settings.Dispose();
    }

    [Fact]
    public void ReflexFiles_AreFound_InAGamesFolder()
    {
        string root = Path.Combine(Path.GetTempPath(), "coreloom-reflex-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "bin", "x64"));
            File.WriteAllText(Path.Combine(root, "bin", "x64", "sl.reflex.dll"), "x");
            Assert.Equal("NVIDIA Reflex", Reflex.FindIn(root));
            File.WriteAllText(Path.Combine(root, "bin", "x64", "nvngx_dlssg.dll"), "x");
            Assert.Equal("DLSS Frame Generation (with Reflex)", Reflex.FindIn(root));
            Assert.Null(Reflex.FindIn(Path.Combine(root, "missing")));
            Assert.Null(Reflex.FindIn(null));
            Assert.Equal("NVIDIA Reflex (Vulkan)", Reflex.Meaning("NVLOWLATENCYVK.DLL"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ReflexDriverSettings_AreTheControlPanelsUltraMode()
    {
        Assert.Equal(new (uint, uint)[] { (0x007BA09E, 1), (0x10835000, 1), (0x0005F543, 2) }, Reflex.UltraSettings.Select(x => (x.Setting, x.Value)).ToArray());
        Assert.True(Reflex.IsUltra(2, 1));
        Assert.False(Reflex.IsUltra(1, 1));
        Assert.False(Reflex.IsUltra(2, 0));
        Assert.Equal("Ultra", Reflex.DescribeMode(2, 1, 1));
        Assert.Equal("On", Reflex.DescribeMode(1, 0, 1));
        Assert.Equal("Off", Reflex.DescribeMode(0, 0, 0));
    }
}
