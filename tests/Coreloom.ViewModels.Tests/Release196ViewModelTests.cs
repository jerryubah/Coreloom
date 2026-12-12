using Coreloom.Core.Gaming;
using Coreloom.Core.Settings;
using Coreloom.Core.Tuning;
using Coreloom.ViewModels.Infrastructure;
using Coreloom.ViewModels.Pages;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Tests;

/// <summary>A graphics card for the tuning section: an RTX 5090 whose driver allows everything, and a scripted stress test.</summary>
internal sealed class FakeTuning : IGpuTuningService
{
    public GpuTuneLimits Limits { get; set; } = new()
    {
        CanOffsetCore = true, CanOffsetMemory = true, CanSetPower = true, CanCapClock = true,
        CoreMin = -1000, CoreMax = 1000, MemoryMin = -2000, MemoryMax = 6000, PowerMinPercent = 70, PowerMaxPercent = 104, DefaultPowerWatts = 575,
        Fans = 2, FanMinPercent = 30, FanMaxPercent = 100,
    };

    public bool Available { get; set; } = true;

    public GpuTune Applied { get; private set; } = GpuTune.Stock;

    public List<GpuTune> Tests { get; } = [];

    public Func<GpuTune, TuningTestResult> TestResult { get; set; } = _ => new TuningTestResult(true, 100, 2790, null);

    public IReadOnlyList<FanPoint>? FanCurve { get; private set; }

    public bool Restarted { get; set; }

    public GpuTuningStatus Status() => Available
        ? new GpuTuningStatus
        {
            Available = true,
            Card = "NVIDIA GeForce RTX 5090",
            Limits = Limits,
            Current = Applied,
            Curve = [.. Enumerable.Range(0, 15).Select(i => new VfPoint(700 + (i * 25), 1500 + (int)Math.Round(i * (1350 / 14.0))))],
            Temperature = 61,
            FanPercent = 42,
            CoreClock = 2790,
            PowerWatts = 455,
            MilliVolts = 1040,
        }
        : new GpuTuningStatus { Problem = "No NVIDIA graphics driver was found." };

    public Task<(GpuTune Applied, string? Problem)> ApplyAsync(GpuTune tune, CancellationToken cancellationToken = default)
    {
        Applied = Limits.Clamp(tune);
        return Task.FromResult((Applied, (string?)null));
    }

    public void SetFanCurve(IReadOnlyList<FanPoint>? curve) => FanCurve = curve;

    public async Task<TuningTestResult> TestAsync(GpuTune tune, int seconds, IProgress<TuningTestProgress>? progress, CancellationToken cancellationToken)
    {
        await ApplyAsync(tune, cancellationToken);
        Tests.Add(Applied);
        return TestResult(Applied);
    }

    public event EventHandler<InstabilityNotice>? Instability;

    public void Raise(InstabilityKind kind, DateTimeOffset at, string? where = null) => Instability?.Invoke(this, new InstabilityNotice(kind, at, where));

    public void Watch(DateTimeOffset since)
    {
    }

    public bool RestartedUnexpectedlySince(DateTimeOffset since) => Restarted;
}

public class Release196ViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 20, 0, 0, TimeSpan.Zero);

    private static (TuningViewModel Tuning, FakeTuning Card, SettingsService Settings) Create(Action<FakeTuning>? setup = null, Action<TuningSettings>? saved = null, bool mac = false)
    {
        var (_, settings, _) = Fixture.Create();
        saved?.Invoke(settings.Current.Tuning);
        var card = new FakeTuning();
        setup?.Invoke(card);
        var tuning = new TuningViewModel(settings, card, mac, () => Now);
        tuning.Refresh();
        return (tuning, card, settings);
    }

    [Fact]
    public void TheSection_ShowsTheCardsPresets_AndStock()
    {
        var (tuning, _, settings) = Create();
        Assert.True(tuning.IsShown);
        Assert.True(tuning.IsAvailable);
        Assert.Equal("Presets for the RTX 5090", tuning.PresetsTitle);
        Assert.Equal(["Stock", "Efficient undervolt", "Quiet undervolt", "Balanced overclock", "Performance overclock"], tuning.Presets.Select(p => p.Name));
        Assert.True(tuning.Presets[0].IsApplied);
        Assert.Equal(104, tuning.Presets[4].Tune.PowerPercent); // "the highest power limit the firmware allows", not more
        Assert.Equal("Stock", tuning.AppliedName);
        Assert.Contains("2,790 MHz", tuning.LiveText);
        Assert.Contains("1.040 V", tuning.LiveText);
        settings.Dispose();
    }

    [Fact]
    public async Task APreset_IsCheckedOnTheCard_ThenKept()
    {
        var (tuning, card, settings) = Create();
        var undervolt = tuning.Presets.First(p => p.Id == "undervolt");
        await undervolt.ApplyCommand.ExecuteAsync(null);

        Assert.Single(card.Tests);
        Assert.Equal(undervolt.Tune, settings.Current.Tuning.Applied);
        Assert.Equal("Efficient undervolt", tuning.AppliedName);
        Assert.True(undervolt.IsApplied);
        Assert.False(tuning.Presets[0].IsApplied);
        Assert.True(settings.Current.Tuning.AppliedSinceCleanExit);
        Assert.False(tuning.MessageIsWarning);
        settings.Dispose();
    }

    [Fact]
    public async Task APresetThatFailsTheCheck_PutsThePreviousTuningBack()
    {
        var (tuning, card, settings) = Create(c => c.TestResult = t => new TuningTestResult(t.CoreOffsetMHz <= 200, 100, 2800, "a calculation came out wrong"));
        await tuning.Presets.First(p => p.Id == "overclock").ApplyCommand.ExecuteAsync(null);
        Assert.Equal(195, settings.Current.Tuning.Applied.CoreOffsetMHz);

        await tuning.Presets.First(p => p.Id == "performance").ApplyCommand.ExecuteAsync(null);
        Assert.Equal(195, card.Applied.CoreOffsetMHz);
        Assert.Equal("Balanced overclock", tuning.AppliedName);
        Assert.True(tuning.MessageIsWarning);
        Assert.Contains("didn't hold", tuning.Message);
        Assert.Contains("failed the check", tuning.History[0].Text);
        settings.Dispose();
    }

    [Fact]
    public async Task TheStabilizer_StepsBackAfterADriverReset_AndAfterTheSecondGameCrash()
    {
        var (tuning, card, settings) = Create();
        await tuning.Presets.First(p => p.Id == "undervolt").ApplyCommand.ExecuteAsync(null);
        int core = card.Applied.CoreOffsetMHz;

        card.Raise(InstabilityKind.DriverReset, Now.AddMinutes(5), "Cyberpunk2077.exe");
        await Task.Delay(50);
        Assert.Equal(core - 30, card.Applied.CoreOffsetMHz);
        Assert.Equal(core - 30, settings.Current.Tuning.Applied.CoreOffsetMHz);
        Assert.Contains("stepped back", tuning.History[0].Text);
        Assert.True(tuning.MessageIsWarning);

        // 1.9.8: the card shows only the latest entry; the rest are in the activity log.
        Assert.Same(tuning.History[0], tuning.LatestEvent);
        Assert.False(tuning.IsActivityLogOpen);
        tuning.OpenActivityLogCommand.Execute(null);
        Assert.True(tuning.IsActivityLogOpen);
        tuning.CloseActivityLogCommand.Execute(null);
        Assert.False(tuning.IsActivityLogOpen);

        card.Raise(InstabilityKind.DriverReset, Now.AddMinutes(5), "Cyberpunk2077.exe"); // the same event again: not counted twice
        await Task.Delay(50);
        Assert.Equal(core - 30, card.Applied.CoreOffsetMHz);

        card.Raise(InstabilityKind.GameCrash, Now.AddMinutes(9), "Game.exe");
        await Task.Delay(50);
        Assert.Equal(core - 30, card.Applied.CoreOffsetMHz); // one game crash: noted only
        card.Raise(InstabilityKind.GameCrash, Now.AddMinutes(12), "Game.exe");
        await Task.Delay(50);
        Assert.Equal(core - 45, card.Applied.CoreOffsetMHz);
        settings.Dispose();
    }

    [Fact]
    public async Task AtStart_TheTuningGoesBackOn_UnlessThePCCrashedWithIt()
    {
        var tune = new GpuTune { CoreOffsetMHz = 225, MaxClockMHz = 2700 };
        void Saved(TuningSettings t)
        {
            t.Applied = tune;
            t.AppliedName = "Efficient undervolt";
            t.Card = "NVIDIA GeForce RTX 5090";
            t.AppliedAt = Now.AddDays(-1);
            t.AppliedSinceCleanExit = true;
        }

        var (normal, card, s1) = Create(saved: Saved);
        await normal.InitializeAsync();
        Assert.Equal(tune, card.Applied);
        s1.Dispose();

        var (stabilized, crashedCard, s2) = Create(c => c.Restarted = true, Saved);
        await stabilized.InitializeAsync();
        Assert.Equal(195, crashedCard.Applied.CoreOffsetMHz);
        Assert.Contains("restarted unexpectedly", stabilized.History[0].Text);
        s2.Dispose();

        var (careful, untouched, s3) = Create(c => c.Restarted = true, t => { Saved(t); t.Stabilizer = false; });
        await careful.InitializeAsync();
        Assert.True(untouched.Applied.IsStock);
        Assert.True(careful.MessageIsWarning);
        s3.Dispose();
    }

    [Fact]
    public async Task AScanThePCCrashedDuring_EndsAtTheNextStart()
    {
        var scan = TuningScan.Next(TuningScan.Start(TuningScanKind.Overclock, new FakeTuning().Limits), true, 100, 2800, new FakeTuning().Limits);
        var (tuning, card, settings) = Create(saved: t => t.Scan = scan);
        await tuning.InitializeAsync();
        Assert.Null(settings.Current.Tuning.Scan);
        Assert.True(tuning.HasScanOutcome);
        Assert.Contains("stopped", tuning.ScanOutcome);
        Assert.True(card.Applied.CoreOffsetMHz < scan.Testing.CoreOffsetMHz);
        settings.Dispose();
    }

    [Fact]
    public async Task TheAutomaticUndervolt_KeepsTheLastStepThatHeld()
    {
        var (tuning, card, settings) = Create(c => c.TestResult = t => new TuningTestResult(t.CoreOffsetMHz <= 150, 100, 2790, t.CoreOffsetMHz <= 150 ? null : "the graphics driver reset"));
        await tuning.StartUndervoltCommand.ExecuteAsync(null);

        Assert.False(tuning.IsScanning);
        Assert.Null(settings.Current.Tuning.Scan);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 135, MaxClockMHz = 2790 }, settings.Current.Tuning.Applied);
        Assert.Equal("Automatic undervolt", tuning.AppliedName);
        Assert.Contains("lower voltage", tuning.ScanOutcome);
        Assert.Contains(tuning.ScanLog, line => line.StartsWith("Failed", StringComparison.Ordinal));
        Assert.True(card.Tests.Count >= 7);
        settings.Dispose();
    }

    [Fact]
    public void TheCurvesPoint_AndTheFanPoints_AreDragged()
    {
        var (tuning, card, settings) = Create();
        tuning.IsEditorOpen = true;
        Assert.True(tuning.HasCurve);
        tuning.MoveCurveHandle(900, 2700);
        Assert.True(tuning.DraftCapOn);
        Assert.Equal(2700, tuning.DraftCap);
        Assert.True(tuning.DraftCore > 0);
        Assert.Equal(2700, tuning.CurveHandle!.Value.MHz);
        Assert.Contains("Reaches 2,700 MHz", tuning.CurveSummary);
        Assert.True(card.Applied.IsStock); // nothing on the card until Apply and check

        tuning.FanCurveEnabled = true;
        Assert.NotNull(card.FanCurve);
        tuning.MoveFanPoint(0, 33, 5);
        Assert.Equal(30, tuning.FanPoints[0].Percent); // the card's lowest speed
        Assert.Equal(33, tuning.FanPoints[0].Celsius);
        Assert.Equal(tuning.FanPoints, settings.Current.Tuning.FanCurve);
        Assert.Equal(tuning.FanPoints, card.FanCurve);
        tuning.OnExit();
        Assert.Null(card.FanCurve); // back to the card's own fan control
        settings.Dispose();
    }

    [Fact]
    public void YourOwnPresets_AreSaved_AndDeleted()
    {
        var (tuning, _, settings) = Create();
        tuning.IsEditorOpen = true;
        tuning.DraftCore = 165;
        tuning.DraftMemory = 1200;
        tuning.NewPresetName = "Forum 5090 result";
        tuning.SavePresetCommand.Execute(null);
        var mine = Assert.Single(tuning.CustomPresets);
        Assert.Equal("Forum 5090 result", mine.Name);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 165, MemoryOffsetMHz = 1200 }, mine.Tune);
        mine.DeleteCommand.Execute(null);
        Assert.Empty(tuning.CustomPresets);
        Assert.Empty(settings.Current.Tuning.CustomPresets);
        settings.Dispose();
    }

    [Fact]
    public void WithoutAnNvidiaCard_OrOnAMac_TheSectionSaysSo()
    {
        var (none, _, s1) = Create(c => c.Available = false);
        Assert.False(none.IsAvailable);
        Assert.Contains("NVIDIA", none.Problem);
        s1.Dispose();
        var (mac, _, s2) = Create(mac: true);
        Assert.False(mac.IsShown);
        s2.Dispose();
    }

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
        Assert.True(page.Tuning.IsShown);
        settings.Dispose();
    }
    [Fact]
    public void Preset_text_keeps_each_number_with_its_unit()
    {
        const string nb = "\u00A0";
        Assert.Equal($"Holds 2,700{nb}MHz at about 0.90{nb}V and 85{nb}% power, 575{nb}W at 80{nb}°C",
            TuningPresetViewModel.KeepUnits("Holds 2,700 MHz at about 0.90 V and 85 % power, 575 W at 80 °C"));
        Assert.Equal("5 Very quiet cards", TuningPresetViewModel.KeepUnits("5 Very quiet cards"));
        Assert.Equal($"+225{nb}MHz core · capped at 2,700{nb}MHz",
            TuningPresetViewModel.KeepUnits(new GpuTune { CoreOffsetMHz = 225, MaxClockMHz = 2700 }.Describe()));
    }
}
