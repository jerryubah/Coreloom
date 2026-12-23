using System.Globalization;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;

namespace Coreloom.Core.Tests;

/// <summary>1.9.5: the overlay's lighter frame counting, its topmost guard, and PresentMon's real FPS and latency.</summary>
public class Release195Tests
{
    // PresentMon 2.6.0's header for Coreloom's command line (display and input tracked, GPU not, frame types and PC Latency on).
    public const string Header =
        "Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,FrameType,TimeInSeconds,"
        + "MsBetweenSimulationStart,MsBetweenPresents,MsBetweenDisplayChange,MsInPresentAPI,MsRenderPresentLatency,MsUntilDisplayed,MsPCLatency,"
        + "CPUStartTimeInSeconds,MsBetweenAppStart,MsCPUBusy,MsCPUWait,MsAnimationError,AnimationTime,MsFlipDelay,MsAllInputToPhotonLatency,MsClickToPhotonLatency";

    public static string Row(double time, double betweenPresents, string betweenDisplay, string simulation = "NA", string frameType = "Application",
        string pcLatency = "NA", string input = "NA", int pid = 4242) =>
        string.Join(',',
            "Game.exe", pid.ToString(CultureInfo.InvariantCulture), "0x1A2B3C", "DXGI", "0", "512", "1", "Hardware: Independent Flip", frameType,
            time.ToString("0.000000", CultureInfo.InvariantCulture), simulation, betweenPresents.ToString("0.0000", CultureInfo.InvariantCulture), betweenDisplay,
            "0.2", "3.1", "4.2", pcLatency, time.ToString("0.0000", CultureInfo.InvariantCulture), "6.9", "5.0", "1.9", "NA", "0.0", "NA", input, "NA");

    private static FrameInsight? Feed(IEnumerable<string> lines)
    {
        var csv = new PresentMonCsv();
        var tracker = new FrameInsightTracker();
        foreach (string line in lines)
        {
            if (csv.Read(line) is { } frame)
            {
                tracker.Add(frame);
            }
        }

        return tracker.Get(4242);
    }

    // ---- Lighter frame counting -----------------------------------------------------------------------------

    [Fact]
    public void PresentEvents_AskOnlyForThePresentEvents()
    {
        var dxgi = PresentEvents.Providers.Single(p => p.Provider == PresentEvents.DxgiProvider);
        Assert.Equal(0x8000000000000002UL, dxgi.Keywords); // analytic + Events: not Objects (1), JournalEntries (4) or Logging
        Assert.Equal(new ushort[] { 42, 43, 55, 56 }, dxgi.EventIds); // starts and (since 1.9.8) stops
        var d3d9 = PresentEvents.Providers.Single(p => p.Provider == PresentEvents.D3D9Provider);
        Assert.Equal(new ushort[] { 1, 2 }, d3d9.EventIds);
        Assert.True(PresentEvents.IsPresent(PresentEvents.DxgiProvider, 42));
        Assert.True(PresentEvents.IsPresent(PresentEvents.DxgiProvider, 55));
        Assert.False(PresentEvents.IsPresent(PresentEvents.DxgiProvider, 43)); // Present stop
        Assert.True(PresentEvents.IsPresent(PresentEvents.D3D9Provider, 1));
        Assert.False(PresentEvents.IsPresent(Guid.NewGuid(), 42));
    }

    [Fact]
    public void EventIdFilter_HasWindowsLayout()
    {
        byte[] filter = PresentEvents.EventIdFilter([42, 55]);
        // FilterIn = TRUE, Reserved, Count = 2 (little-endian), then the ids: 4 + 2 × 2 bytes.
        Assert.Equal(new byte[] { 1, 0, 2, 0, 42, 0, 55, 0 }, filter);
        Assert.Equal(new byte[] { 1, 0, 1, 0, 0x2C, 0x01 }, PresentEvents.EventIdFilter([300]));
        Assert.Throws<ArgumentOutOfRangeException>(() => PresentEvents.EventIdFilter([]));
    }

    [Fact]
    public void GraphRedraw_IsAtMost60ASecond()
    {
        foreach (int refresh in new[] { 0, 30, 60, 75, 100, 120, 144, 165, 175, 200, 240, 280, 360, 500 })
        {
            int rate = FrameGraphModel.RedrawRate(refresh);
            Assert.InRange(rate, 30, FrameGraphModel.MaxRedrawRate);
        }
    }

    // ---- Not fighting games for the top ---------------------------------------------------------------------

    [Fact]
    public void TopmostGuard_ClaimsTwice_ThenStaysUnderAWindowThatKeepsCoveringIt()
    {
        var guard = new TopmostGuard();
        var t = new DateTimeOffset(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);
        Assert.Equal(TopmostAction.Claim, guard.Covered(100, t));
        Assert.Equal(TopmostAction.Claim, guard.Covered(100, t.AddSeconds(0.5)));
        Assert.Equal(TopmostAction.Yield, guard.Covered(100, t.AddSeconds(1)));
        Assert.Equal(100, guard.YieldingTo);
        Assert.Equal(TopmostAction.Yield, guard.Covered(100, t.AddMinutes(5))); // still the same window in front: no more turns
    }

    [Fact]
    public void TopmostGuard_ClaimsFarApart_AreFine_AndANewWindowStartsAfresh()
    {
        var guard = new TopmostGuard();
        var t = new DateTimeOffset(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);
        Assert.Equal(TopmostAction.Claim, guard.Covered(100, t));
        Assert.Equal(TopmostAction.Claim, guard.Covered(100, t.AddMinutes(2)));
        Assert.Equal(TopmostAction.Claim, guard.Covered(100, t.AddMinutes(4))); // a launcher popping up now and then
        Assert.Equal(TopmostAction.Claim, guard.Covered(200, t.AddMinutes(4)));
        guard.Covered(200, t.AddMinutes(4.01));
        Assert.Equal(TopmostAction.Yield, guard.Covered(200, t.AddMinutes(4.02)));
        guard.Reset(); // another window came to the front
        Assert.Equal(0, guard.YieldingTo);
        Assert.Equal(TopmostAction.Claim, guard.Covered(200, t.AddMinutes(4.03)));
    }

    [Fact]
    public void OverlaySettings_StepAsideForExclusiveFullscreen_ByDefault()
    {
        var settings = new OverlaySettings();
        Assert.False(settings.ShowOverExclusiveFullscreen);
        var loaded = System.Text.Json.JsonSerializer.Deserialize<OverlaySettings>("{\"Enabled\":true}")!.Normalize();
        Assert.False(loaded.ShowOverExclusiveFullscreen);
    }

    [Fact]
    public void Catalog_HasInputLatency_OnTheFpsLine_AndNoRealFps()
    {
        Assert.Equal(OverlayGroup.FrameRate, OverlayCatalog.GroupOf(OverlayCatalog.InputLatency));
        Assert.True(OverlayCatalog.IsInsight(OverlayCatalog.InputLatency));
        Assert.DoesNotContain(OverlayCatalog.InputLatency, OverlayCatalog.Defaults());
        var ids = OverlayCatalog.All.Select(i => i.Id).ToList();
        Assert.True(ids.IndexOf(OverlayCatalog.InputLatency) < ids.IndexOf(OverlayCatalog.FrameGraph));

        // 1.9.8: Real FPS is gone, and saved settings that showed it drop it.
        // Gone in 1.9.8–2.0.0, back since 2.1.0 on the corrected count, with the same name in saved settings.
        Assert.Contains(OverlayCatalog.RealFps, ids);
        Assert.False(OverlayCatalog.IsInsight(OverlayCatalog.RealFps));
        Assert.Equal([OverlayCatalog.Fps, OverlayCatalog.RealFps, OverlayCatalog.InputLatency], OverlayCatalog.Normalize([OverlayCatalog.Fps, "fps-real", OverlayCatalog.InputLatency]));
    }

    // ---- PresentMon's CSV ------------------------------------------------------------------------------------

    [Fact]
    public void Csv_ReadsColumnsByName_AndNA()
    {
        var csv = new PresentMonCsv();
        Assert.Null(csv.Read("PresentMon warning: something")); // before the header
        Assert.Null(csv.Read(Header));
        Assert.True(csv.HasHeader);
        Assert.True(csv.HasPcLatency);
        var frame = csv.Read(Row(1.5, 8.3333, "8.3400", simulation: "16.6700", pcLatency: "31.2500", input: "24.5000"));
        Assert.NotNull(frame);
        Assert.Equal(4242, frame.ProcessId);
        Assert.Equal(1.5, frame.Time, 6);
        Assert.Equal(8.3333, frame.BetweenPresents, 4);
        Assert.Equal(8.34, frame.BetweenDisplayChange!.Value, 4);
        Assert.Equal(16.67, frame.BetweenSimulationStart!.Value, 4);
        Assert.Equal(31.25, frame.PcLatency!.Value, 4);
        Assert.Equal(24.5, frame.InputToPhoton!.Value, 4);
        Assert.False(frame.IsGenerated);
        Assert.True(frame.IsDisplayed);

        var dropped = csv.Read(Row(1.51, 8.3, "NA"));
        Assert.NotNull(dropped);
        Assert.Null(dropped.BetweenDisplayChange);
        Assert.Null(dropped.BetweenSimulationStart);
        Assert.Null(dropped.PcLatency);
        Assert.False(dropped.IsDisplayed);
        Assert.True(csv.Read(Row(1.52, 8.3, "8.3", frameType: "AMD AFMF"))!.IsGenerated);
        Assert.Null(csv.Read("Game.exe,not-a-number,0x1"));
    }

    [Fact]
    public void Csv_OtherColumnOrders_AndMillisecondTimes()
    {
        var csv = new PresentMonCsv();
        csv.Read("Application,ProcessID,TimeInMs,MsBetweenPresents,MsBetweenDisplayChange");
        var frame = csv.Read("x.exe,7,2500.0,10.0,10.0");
        Assert.NotNull(frame);
        Assert.Equal(2.5, frame.Time, 6);
        Assert.Null(frame.FrameType);
        Assert.False(csv.HasPcLatency);
    }

    // ---- Real FPS and frame generation ------------------------------------------------------------------------

    [Fact]
    public void NoFrameGeneration_WithoutMarkers_RealIsEveryPresent()
    {
        var lines = new List<string> { Header };
        for (int i = 0; i < 300; i++)
        {
            lines.Add(Row(i / 144.0, 1000 / 144.0, (1000 / 144.0).ToString("0.0000", CultureInfo.InvariantCulture)));
        }

        var insight = Feed(lines)!;
        Assert.Equal(144, insight.DisplayedFps, 0);
        Assert.Equal(144, insight.RenderedFps, 0);
        Assert.Equal(RenderedFrameSource.Presents, insight.Source);
        Assert.False(insight.FrameGeneration);
        Assert.False(insight.RenderedKnown);
        Assert.Null(insight.Latency);
    }

    [Fact]
    public void DlssFrameGeneration_RealFpsFromReflexMarkers()
    {
        // 2× frame generation: 120 frames shown each second, every other one rendered by the game (it carries the Reflex
        // simulation marker, 16.7 ms apart); the generated ones carry none.
        var lines = new List<string> { Header };
        for (int i = 0; i < 240; i++)
        {
            bool own = i % 2 == 0;
            lines.Add(Row(i / 120.0, 1000 / 120.0, (1000 / 120.0).ToString("0.0000", CultureInfo.InvariantCulture),
                simulation: own ? (1000 / 60.0).ToString("0.0000", CultureInfo.InvariantCulture) : "NA",
                pcLatency: own ? "38.0000" : "NA"));
        }

        var insight = Feed(lines)!;
        Assert.Equal(120, insight.DisplayedFps, 0);
        Assert.Equal(60, insight.RenderedFps, 0);
        Assert.Equal(RenderedFrameSource.ReflexMarkers, insight.Source);
        Assert.Equal(2, insight.FrameGenerationFactor);
        Assert.True(insight.FrameGeneration);
        Assert.Equal(38, insight.PcLatency!.Value, 1);
        Assert.Equal(38, insight.Latency!.Value, 1);
    }

    [Fact]
    public void MultiFrameGeneration_4x()
    {
        var lines = new List<string> { Header };
        for (int i = 0; i < 480; i++)
        {
            lines.Add(Row(i / 240.0, 1000 / 240.0, (1000 / 240.0).ToString("0.0000", CultureInfo.InvariantCulture),
                simulation: i % 4 == 0 ? (1000 / 60.0).ToString("0.0000", CultureInfo.InvariantCulture) : "NA"));
        }

        var insight = Feed(lines)!;
        Assert.Equal(4, insight.FrameGenerationFactor);
        Assert.Equal(60, insight.RenderedFps, 0);
    }

    [Fact]
    public void ReflexGame_WithoutFrameGeneration_RealEqualsShown()
    {
        var lines = new List<string> { Header };
        for (int i = 0; i < 300; i++)
        {
            string ms = (1000 / 100.0).ToString("0.0000", CultureInfo.InvariantCulture);
            lines.Add(Row(i / 100.0, 10, ms, simulation: ms, pcLatency: "22.0000"));
        }

        var insight = Feed(lines)!;
        Assert.Equal(RenderedFrameSource.ReflexMarkers, insight.Source);
        Assert.Null(insight.FrameGenerationFactor);
        Assert.True(insight.RenderedKnown);
        Assert.Equal(100, insight.RenderedFps, 0);
    }

    [Fact]
    public void AfmfOrXess_RealFpsFromFrameTypes()
    {
        var lines = new List<string> { Header };
        for (int i = 0; i < 240; i++)
        {
            lines.Add(Row(i / 120.0, 1000 / 120.0, (1000 / 120.0).ToString("0.0000", CultureInfo.InvariantCulture),
                frameType: i % 2 == 0 ? "Application" : "AMD AFMF"));
        }

        var insight = Feed(lines)!;
        Assert.Equal(RenderedFrameSource.FrameTypes, insight.Source);
        Assert.Equal(2, insight.FrameGenerationFactor);
        Assert.InRange(insight.RenderedFps, 59, 61);
    }

    [Fact]
    public void InputLatency_FromRecentInputs_AndGoneWhenThereIsNoInput()
    {
        var lines = new List<string> { Header };
        for (int i = 0; i < 600; i++)
        {
            // input went into frames 100 and 400 only (a key press, a click)
            string input = i == 100 ? "20.0000" : i == 400 ? "30.0000" : "NA";
            lines.Add(Row(i / 100.0, 10, "10.0000", input: input));
        }

        var insight = Feed(lines)!;
        Assert.Equal(25, insight.InputLatency!.Value, 3);
        Assert.Null(insight.PcLatency);
        Assert.Equal(25, insight.Latency!.Value, 3);

        // eight seconds later with no input: no latency shown
        for (int i = 600; i < 1400; i++)
        {
            lines.Add(Row(i / 100.0, 10, "10.0000"));
        }

        Assert.Null(Feed(lines)!.InputLatency);
    }

    [Fact]
    public void Tracker_OnlyThatProgram_AndNothingFromOneFrame()
    {
        var csv = new PresentMonCsv();
        var tracker = new FrameInsightTracker();
        csv.Read(Header);
        tracker.Add(csv.Read(Row(0, 10, "10.0", pid: 1))!);
        Assert.Null(tracker.Get(1));
        tracker.Add(csv.Read(Row(0.01, 10, "10.0", pid: 1))!);
        Assert.NotNull(tracker.Get(1));
        Assert.Null(tracker.Get(2));
        Assert.Equal(0.01, tracker.Newest(1)!.Value, 6);
        tracker.Clear();
        Assert.Null(tracker.Get(1));
    }
}
