using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;
using Coreloom.Core.Telemetry;
using Coreloom.ViewModels.Infrastructure;
using Coreloom.ViewModels.Overlay;
using Coreloom.ViewModels.Pages;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Tests;

/// <summary>2.0.1: the overlay's Compact and Expanded views.</summary>
public class Release201ViewModelTests
{
    private const long Gb = 1L << 30;
    private const int Game = 4242;

    private sealed class Rates : IFrameRateSource
    {
        public bool IsAvailable => true;

        public string? Problem => null;

        public FrameRateStats? Shown { get; set; }

        public FrameRateStats? Own { get; set; }

        public FrameRateStats? Get(int processId) => processId == Game ? Shown : null;

        public FrameRateStats? GetOwn(int processId) => processId == Game ? Own : null;

        public int RecentFrameTimes(int processId, Span<double> buffer, out double newestAgeMilliseconds) => Fill(buffer, 15, out newestAgeMilliseconds);

        public int RecentOwnFrameTimes(int processId, Span<double> buffer, out double newestAgeMilliseconds) => Fill(buffer, 30, out newestAgeMilliseconds);

        private static int Fill(Span<double> buffer, double ms, out double age)
        {
            age = 1;
            buffer.Fill(ms);
            return buffer.Length;
        }
    }

    private sealed class Readings : IGameReadingsSource
    {
        public GameReadings Now { get; set; } = GameReadings.None;

        public GameReadings Get(int processId) => processId == Game ? Now : GameReadings.None;
    }

    private static GameReadings Sample(GraphicsSummary? graphics = null) => new(
        new GameProcessUsage(56.2, 42.4, (long)(7.0 * Gb)),
        new GameVideoMemory((long)(12.7 * Gb), (long)(14.0 * Gb), (long)(1.3 * Gb), (long)(14.7 * Gb)),
        graphics ?? new GraphicsSummary((3440, 1440), (2288, 960), new Dictionary<GraphicsMemoryKind, long>
        {
            [GraphicsMemoryKind.Textures] = (long)(3.2 * Gb),
            [GraphicsMemoryKind.RenderTargets] = (long)(2.1 * Gb),
            [GraphicsMemoryKind.Geometry] = (long)(1.3 * Gb),
            [GraphicsMemoryKind.RayTracing] = (long)(0.7 * Gb),
            [GraphicsMemoryKind.Streamed] = (long)(1.6 * Gb),
        }, 13_812, 20_000),
        new GameTechnologies(true, true, false, true, true, false));

    private static (OverlayViewModel Overlay, SettingsService Settings, MonitorContext Monitor, Rates Rates, Readings Game) Create(OverlayView view, Action<OverlaySettings>? change = null)
    {
        var (monitor, settings, _) = Fixture.Create(extra: p => p
            .Define(MetricIds.GpuMemoryTotal(0), MetricCategory.Gpu, MetricKind.Data, 32.0 * Gb)
            .Define(MetricIds.GpuPcieRx(0), MetricCategory.Gpu, MetricKind.Throughput, 6.6 * 1024 * 1024));
        settings.Update("Overlay", s =>
        {
            s.Overlay.View = view;
            change?.Invoke(s.Overlay);
        });
        var overlay = Fixture.Context(monitor, settings).Overlay;
        var rates = new Rates { Shown = new FrameRateStats(66, 15.2, 60, 66, 55, 22), Own = new FrameRateStats(33.1, 30.2, 31, 33, 29, 37.04) };
        var game = new Readings { Now = Sample() };
        (overlay.FrameRates, overlay.GameReadings) = (rates, game);
        overlay.OnFrame(monitor.Engine.LatestFrame);
        return (overlay, settings, monitor, rates, game);
    }

    [Fact]
    public void Compact_ShowsWhatTheGameShowsAndRenders()
    {
        var (overlay, settings, _, rates, _) = Create(OverlayView.Compact);
        var panel = overlay.Panel;
        Assert.True(overlay.IsPanel && overlay.HasContent && overlay.NeedsFrameRates);
        Assert.Empty(overlay.Groups); // no rows of hardware unless picked
        Assert.Equal("—", panel.Fps);

        overlay.Tick(Game, "game.exe");
        Assert.Equal(("66", true, "33"), (panel.Fps, panel.HasRealFps, panel.RealFps));
        Assert.Equal(("2288×960", " to 3440×1440", "DLSS 2×"), (panel.RenderText, panel.OutputText, panel.GeneratorText));
        Assert.Equal(("Real frame time", "30.2", "31"), (panel.FrameTimeLabel, panel.FrameTime, panel.Low));
        Assert.True(panel.ShowsInlineTimes && panel.ShowsEdgeGraph);
        Assert.False(panel.ShowsMarkedGraph || panel.HasTimes || panel.HasRows || panel.HasPipelines || panel.HasSuggestion || panel.HasVram);

        // The graph is of the game's own frames, and scales itself here.
        double[] times = new double[4];
        Assert.Equal(4, overlay.FrameTimes.Read(times, out _));
        Assert.Equal(30, times[0]);
        Assert.Equal(0, overlay.FrameTimes.Scale);

        // Without frame generation there is one frame rate, not the same number twice.
        rates.Own = new FrameRateStats(66, 15.2, 60, 66, 55, 22);
        overlay.Tick(Game, "game.exe");
        Assert.Equal((false, "67 %", "Frame time", "15.2"), (panel.HasRealFps, panel.GeneratorText, panel.FrameTimeLabel, panel.FrameTime));
        overlay.FrameTimes.Read(times, out _);
        Assert.Equal(15, times[0]);

        Assert.Equal(overlay.TextColor, panel.FpsColor);
        overlay.Tick(null);
        Assert.Equal(("—", "—", false), (panel.Fps, panel.FrameTime, panel.HasResolution));
        Assert.Equal(overlay.LineColor, panel.FpsColor);
        settings.Dispose();
    }

    [Fact]
    public void Expanded_ShowsTheHardwareTheGameAndItsMemory()
    {
        var (overlay, settings, _, _, game) = Create(OverlayView.Expanded);
        var panel = overlay.Panel;
        overlay.Tick(Game, "game.exe");

        Assert.Equal(["1% low 31", "0.1% low 29", "Longest, last minute 37.0 ms"], panel.Times.Select(t => $"{t.Label} {t.Number} {t.Rest}".Trim()));

        // Rows of the hardware's and the game's readings, several beside each other, without bars.
        Assert.Equal(["GPU: 3 % 38 °C 95 W", "CPU: 12 %", "RAM: 24.0 GB", "Game: 56 % CPU 42 % thread 7.00 GB"],
            overlay.Groups.Select(g => g.Label + ": " + string.Join(" ", g.Values.Select(v => $"{v.Number} {v.Unit}"))));
        var copied = Assert.Single(panel.Facts);
        Assert.Equal(("Copied per frame", "204", "KB"), (copied.Label, copied.Number, copied.Rest)); // 6.6 MB/s over 33.1 frames

        Assert.Equal(("12.7", "of 32.0 GB"), (panel.VramUsed, panel.VramOf));
        Assert.Equal(["Textures 3.2", "Render targets 2.1", "Geometry 1.3", "Ray tracing 0.7", "Streamed 1.6", "Other 3.8"], panel.MemoryKinds.Select(k => $"{k.Name} {k.Value}"));
        Assert.Equal(12.7 / 32, panel.Segments.Sum(s => s.Share), 3);
        Assert.Equal(14.0 / 32, panel.BudgetMark, 3);
        Assert.Equal(["Windows budget 14.0 GB", "Shared memory 1.3 of 14.7 GB"], panel.VideoFacts.Select(f => $"{f.Label} {f.Number} {f.Rest}"));
        Assert.Equal((13_812).ToString("N0", System.Globalization.CultureInfo.CurrentCulture), panel.Pipelines);

        // The graph's marks: 33 and 17 ms for frames of 30 ms, a quarter of room above.
        Assert.Equal(("33", "17 ms"), (panel.UpperMark, panel.LowerMark));
        Assert.Equal(1000 / 30.0 * 1.25, overlay.FrameTimes.Scale, 3);

        // A game Windows says little about (anti-cheat, Vulkan): what it holds, without a budget, kinds or pipelines.
        game.Now = new GameReadings(null, new GameVideoMemory(6 * Gb, 0, 0, 0), null, GameTechnologies.None);
        overlay.Tick(Game, "game.exe");
        Assert.Equal(("6.0", 0.0, false, false), (panel.VramUsed, panel.BudgetMark, panel.HasMemoryKinds, panel.HasPipelines));
        Assert.Equal("—", panel.VideoFacts[0].Number);
        Assert.Equal("2× frame gen", panel.GeneratorText);

        // Windows doesn't say what it holds, but its objects are known: the kinds alone, nothing left over from before.
        game.Now = new GameReadings(null, null, Sample().Graphics, GameTechnologies.None);
        overlay.Tick(Game, "game.exe");
        Assert.Equal((false, true, string.Empty, 0.0), (panel.HasVram, panel.HasVideo, panel.VramUsed, panel.BudgetMark));
        Assert.Equal(["Textures 3.2", "Render targets 2.1", "Geometry 1.3", "Ray tracing 0.7", "Streamed 1.6"], panel.MemoryKinds.Select(k => $"{k.Name} {k.Value}"));
        Assert.All(panel.VideoFacts, f => Assert.Equal("—", f.Number));
        overlay.Tick(null);
        Assert.False(panel.HasVideo || panel.HasMemoryKinds);
        settings.Dispose();
    }

    [Fact]
    public void EachView_KeepsItsReadings_AndCtrlWithTheHotkeySwitchesBetweenThem()
    {
        var (overlay, settings, _, _, _) = Create(OverlayView.Compact);
        var card = new OverlaySettingsViewModel(settings, overlay);
        Assert.Equal(OverlayView.Compact, card.SelectedView.Value);
        Assert.False(card.IsShown(OverlayCatalog.GpuTemperature));
        card.SetShown(OverlayCatalog.GpuTemperature, true); // next to the frame rate, in the small panel
        Assert.Contains(OverlayCatalog.GpuTemperature, settings.Current.Overlay.CompactItems);
        Assert.Equal("GPU", Assert.Single(overlay.Groups).Label);
        Assert.True(overlay.Panel.HasRows);

        overlay.SwitchView();
        Assert.Equal(OverlayView.Expanded, card.SelectedView.Value);
        Assert.True(card.IsShown(OverlayCatalog.Pipelines));
        card.SetShown(OverlayCatalog.Pipelines, false);
        overlay.SwitchView();
        Assert.Equal(OverlayView.Compact, settings.Current.Overlay.View);
        Assert.DoesNotContain(OverlayCatalog.Pipelines, settings.Current.Overlay.ExpandedItems);
        Assert.Contains(OverlayCatalog.GpuTemperature, settings.Current.Overlay.CompactItems);
        Assert.Equal(OverlayCatalog.Defaults(), settings.Current.Overlay.Items); // the lines as they were

        Assert.Contains("Ctrl + End", card.SwitchHint);
        Assert.False(card.IsLines);
        card.SelectedView = card.ViewOptions.Single(v => v.Value == OverlayView.Lines);
        Assert.True(card.IsLines && overlay.IsLines);
        Assert.Equal("FPS", overlay.Groups[0].Label);
        Assert.All(card.ItemGroups, g => Assert.True(g.ShowsSize));

        card.ResetCommand.Execute(null);
        Assert.Equal(OverlayCatalog.CompactDefaults(), settings.Current.Overlay.CompactItems);
        settings.Dispose();
    }

    [Fact]
    public void OnlyWhatIsShown_IsMeasured()
    {
        var (overlay, settings, _, _, _) = Create(OverlayView.Compact);
        Assert.Equal(GameNeeds.OwnFrames | GameNeeds.Technologies | GameNeeds.Graphics, overlay.GameNeeds);
        Assert.False(overlay.NeedsFrameInsight); // PresentMon only where the game needs it

        settings.Update("Overlay", s => s.Overlay.CompactItems = [OverlayCatalog.Fps, OverlayCatalog.FrameGraph]);
        Assert.Equal(GameNeeds.None, overlay.GameNeeds);
        settings.Update("Overlay", s => s.Overlay.Suggestions = true);
        Assert.True(overlay.GameNeeds.HasFlag(GameNeeds.Usage | GameNeeds.Video));
        settings.Update("Overlay", s => s.Overlay.View = OverlayView.Expanded);
        Assert.Equal(GameNeeds.Usage | GameNeeds.Video | GameNeeds.Graphics | GameNeeds.Technologies | GameNeeds.OwnFrames, overlay.GameNeeds);
        settings.Update("Overlay", s => s.Overlay.View = OverlayView.Lines);
        Assert.Equal(GameNeeds.None, overlay.GameNeeds); // the lines as they are out of the box
        settings.Dispose();
    }

    [Fact]
    public void Suggestions_AreOffUntilTurnedOn_AndWaitForAVerdictToHold()
    {
        var (overlay, settings, _, _, game) = Create(OverlayView.Expanded);
        for (int i = 0; i < 5; i++)
        {
            overlay.Tick(Game);
        }

        Assert.False(overlay.Panel.HasSuggestion);
        settings.Update("Overlay", s => s.Overlay.Suggestions = true);
        game.Now = Sample() with { Usage = new GameProcessUsage(20, 98, Gb) };
        overlay.Tick(Game);
        overlay.Tick(Game);
        Assert.False(overlay.Panel.HasSuggestion);
        overlay.Tick(Game);
        Assert.Equal((true, "CPU is the limit"), (overlay.Panel.HasSuggestion, overlay.Panel.SuggestionTitle));

        // One tick that says otherwise changes nothing; one that stays does.
        game.Now = Sample() with { Video = new GameVideoMemory(14 * Gb, 14 * Gb, Gb, 14 * Gb) };
        overlay.Tick(Game);
        Assert.Equal("CPU is the limit", overlay.Panel.SuggestionTitle);
        overlay.Tick(Game);
        overlay.Tick(Game);
        Assert.Equal("Graphics memory is the limit", overlay.Panel.SuggestionTitle);
        overlay.Tick(null);
        Assert.False(overlay.Panel.HasSuggestion);
        settings.Dispose();
    }

    [Fact]
    public void ThePreview_ShowsASampleGame_WhichTheOverlayItselfNeverDoes()
    {
        var (overlay, settings, monitor, _, _) = Create(OverlayView.Expanded);
        var card = new OverlaySettingsViewModel(settings, overlay);
        overlay.Tick(null);
        var preview = card.PreviewContent;
        Assert.NotSame(overlay, preview);
        Assert.Equal(("118", "59", "DLSS 2×"), (preview.Panel.Fps, preview.Panel.RealFps, preview.Panel.GeneratorText));
        Assert.Equal(("2560×1440", " to 3840×2160"), (preview.Panel.RenderText, preview.Panel.OutputText));
        Assert.True(preview.Panel.HasPipelines && preview.Panel.HasMemoryKinds);
        Assert.Equal("—", overlay.Panel.Fps);
        Assert.False(overlay.Panel.HasVram);
        overlay.OnFrame(monitor.Engine.LatestFrame);
        Assert.Contains(preview.Groups, g => g.Label == "GPU"); // with the real sensors

        double[] times = new double[200];
        Assert.InRange(preview.FrameTimes.Read(times, out _), 40, 200);
        Assert.Equal(0, overlay.FrameTimes.Read(times, out _));

        card.SelectedView = card.ViewOptions.Single(v => v.Value == OverlayView.Lines);
        Assert.Same(overlay, card.PreviewContent);
        settings.Dispose();
    }

    [Fact]
    public void Lines_CanShowTheNewReadingsToo()
    {
        var (overlay, settings, _, rates, _) = Create(OverlayView.Lines, s => s.Items = OverlayCatalog.Normalize(
            [OverlayCatalog.Fps, OverlayCatalog.RealFps, OverlayCatalog.Resolution, OverlayCatalog.VeryLowFps, OverlayCatalog.GameCpu, OverlayCatalog.GameVram, OverlayCatalog.Pipelines, OverlayCatalog.VramKinds]));
        overlay.Tick(Game);
        string Line(OverlayGroupViewModel g) => g.Label + ": " + string.Join(" ", g.Values.Where(v => v.IsShown).Select(v => $"{v.Number} {v.Unit}".Trim()));
        Assert.Equal(["FPS: 66 33 real · DLSS 2× 2288×960 to 3440×1440 55 0.1% low", "Game: 56 % CPU", "VRAM: 12.7 GB 13,812 pipelines"],
            overlay.Groups.Select(Line).Select(l => l.Replace((13_812).ToString("N0", System.Globalization.CultureInfo.CurrentCulture), "13,812")));

        rates.Own = null;
        overlay.Tick(Game);
        Assert.False(overlay.Groups[0].Values.Single(v => v.Id == OverlayCatalog.RealFps).IsShown);
        settings.Dispose();
    }

    [Theory]
    [InlineData(12)]
    [InlineData(14)]
    [InlineData(17)]
    [InlineData(22)]
    public void ThreeReadings_FitBesideEachOther_AtAnyTextSize(int size)
    {
        var (overlay, settings, _, _, _) = Create(OverlayView.Expanded, s => s.FontSize = size);
        var panel = overlay.Panel;
        double sides = panel.Sides.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).Sum();
        Assert.True(panel.LabelWidth + (3 * panel.ValueWidth) <= panel.Width - sides);
        Assert.True(panel.ValueWidth > overlay.FontSize * 5);
        settings.Dispose();
    }

    [Fact]
    public void TheGraph_IsTheAccent_ALittleLighterOnADarkPanel()
    {
        var (overlay, settings, _, _, _) = Create(OverlayView.Compact);
        string accent = settings.Current.Appearance.Accent;
        Assert.True(Coreloom.Core.Appearance.Rgb.Parse(overlay.GraphColor).Luma > Coreloom.Core.Appearance.Rgb.Parse(accent).Luma);
        settings.Update("Overlay", s => s.Overlay.BackgroundColor = "#FFFFFF");
        Assert.Equal(accent, overlay.GraphColor);
        settings.Update("Overlay", s => s.Overlay.View = OverlayView.Lines);
        Assert.Equal(settings.Current.Overlay.TextColor, overlay.GraphColor);
        settings.Dispose();
    }

    [Fact]
    public void AMac_KeepsItsLines()
    {
        var (monitor, settings, _) = Fixture.Create();
        settings.Update("Overlay", s => s.Overlay.View = OverlayView.Expanded); // settings from a PC
        var context = new PageContext { Monitor = monitor, Settings = settings, Timeline = new TimelineViewModel(monitor.Engine.History), Platform = Coreloom.Core.HostPlatform.MacOS };
        Assert.True(context.Overlay.IsLines);
        Assert.Equal(GameNeeds.None, context.Overlay.GameNeeds);
        context.Overlay.SwitchView();
        Assert.Equal(OverlayView.Expanded, settings.Current.Overlay.View);
        var card = new OverlaySettingsViewModel(settings, context.Overlay, mac: true);
        Assert.True(card.IsLines);
        Assert.Equal(["Graphics card", "Processor", "Memory"], card.ItemGroups.Select(g => g.Name));
        Assert.DoesNotContain(card.ItemGroups.SelectMany(g => g.Items), i => OverlayCatalog.IsInGameOnly(i.Id));
        settings.Dispose();
    }
}
