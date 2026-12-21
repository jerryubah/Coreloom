using Coreloom.Core.Settings;
using Coreloom.Core.Tuning;

namespace Coreloom.Core.Tests;

/// <summary>1.9.6: Overclocking &amp; Undervolting's rules (presets, the curve, fan curves, the stabilizer, the scans).</summary>
public class TuningTests
{
    private static readonly GpuTuneLimits Card = new()
    {
        CanOffsetCore = true, CanOffsetMemory = true, CanSetPower = true, CanCapClock = true,
        CoreMin = -1000, CoreMax = 1000, MemoryMin = -2000, MemoryMax = 6000, PowerMinPercent = 70, PowerMaxPercent = 120, Fans = 2,
    };

    // A curve shaped like a 40/50-series card's: 700 mV at 1,500 MHz to 1,050 mV at 2,850 MHz.
    private static readonly IReadOnlyList<VfPoint> Curve = [.. Enumerable.Range(0, 15).Select(i => new VfPoint(700 + (i * 25), 1500 + (int)Math.Round(i * (1350 / 14.0))))];

    [Fact]
    public void ATuning_IsKeptInsideTheCardsRanges_AndCoreloomsOwn()
    {
        var t = Card.Clamp(new GpuTune { CoreOffsetMHz = 812, MemoryOffsetMHz = 9000, PowerPercent = 999, MaxClockMHz = 2707 });
        Assert.Equal(495, t.CoreOffsetMHz); // Coreloom's +500 ceiling, in the driver's 15 MHz steps
        Assert.Equal(GpuTuneLimits.HardMemoryMax, t.MemoryOffsetMHz);
        Assert.Equal(120, t.PowerPercent);
        Assert.Equal(2707, t.MaxClockMHz);
        Assert.Equal(195, Card.Clamp(new GpuTune { CoreOffsetMHz = 200 }).CoreOffsetMHz); // the driver's 15 MHz steps
        Assert.Equal(0, (Card with { CanCapClock = false }).Clamp(new GpuTune { MaxClockMHz = 2700 }).MaxClockMHz);
        Assert.Equal(100, (Card with { CanSetPower = false }).Clamp(new GpuTune { PowerPercent = 80 }).PowerPercent);
        Assert.Equal("Stock", GpuTune.Stock.Describe());
        Assert.Equal("+180 MHz core · capped at 2,700 MHz · +1,000 MHz memory · 90 % power",
            new GpuTune { CoreOffsetMHz = 180, MaxClockMHz = 2700, MemoryOffsetMHz = 1000, PowerPercent = 90 }.Describe());
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 5090", "RTX 5090")]
    [InlineData("NVIDIA GeForce RTX 4070 Ti SUPER", "RTX 4070 Ti")]
    [InlineData("NVIDIA GeForce RTX 4070 SUPER", "RTX 4070")]
    [InlineData("NVIDIA GeForce RTX 4060 Ti", "RTX 4060")]
    [InlineData("NVIDIA GeForce RTX 3080 Ti", "RTX 3080")]
    [InlineData("NVIDIA GeForce RTX 2070 SUPER", "RTX 20 series")]
    [InlineData("NVIDIA GeForce RTX 4090 Laptop GPU", null)]
    [InlineData("AMD Radeon RX 7900 XTX", null)]
    [InlineData("", null)]
    public void Cards_AreRecognisedForTheirPresets(string name, string? family) => Assert.Equal(family, TuningPresets.Identify(name)?.Name);

    [Fact]
    public void ACardsPresets_AreStockTwoUndervoltsAndTwoOverclocks()
    {
        var presets = TuningPresets.For("NVIDIA GeForce RTX 5090");
        Assert.Equal(["stock", "undervolt", "quiet", "overclock", "performance"], presets.Select(p => p.Id));
        Assert.True(presets[0].Tune.IsStock);
        Assert.All(presets.Where(p => p.Kind == TuningPresetKind.Undervolt), p => Assert.True(p.Tune.IsUndervolt && p.Tune.CoreOffsetMHz > 0));
        Assert.All(presets.Where(p => p.Kind == TuningPresetKind.Overclock), p => Assert.Equal(0, p.Tune.MaxClockMHz));
        Assert.Empty(TuningPresets.For("Intel Arc A770"));
        foreach (string card in new[] { "RTX 5090", "RTX 5080", "RTX 5070 Ti", "RTX 4090", "RTX 3080", "RTX 2080", "GTX 1660" })
        {
            Assert.All(TuningPresets.For(card), p => Assert.Equal(0, p.Tune.CoreOffsetMHz % GpuTuneLimits.CoreStep)); // what the card gets
        }
    }

    [Fact]
    public void TheCurve_IsRaisedByTheOffset_AndFlattenedByTheCap()
    {
        var tune = new GpuTune { CoreOffsetMHz = 225, MaxClockMHz = 2700 };
        var tuned = VfCurve.Apply(Curve, tune);
        Assert.Equal(Curve[0].MHz + 225, tuned[0].MHz);
        Assert.Equal(2700, tuned[^1].MHz);
        var top = VfCurve.TopOf(Curve, tune)!.Value;
        Assert.Equal(2700, top.MHz);
        Assert.True(top.MilliVolts <= Curve[^1].MilliVolts - 75, $"reached at {top.MilliVolts} mV");
        Assert.Equal(1500, VfCurve.ClockAt(Curve, 700));
        Assert.Equal(2850, VfCurve.ClockAt(Curve, 1050));
        Assert.Null(VfCurve.ClockAt(Curve, 600));
    }

    [Fact]
    public void DraggingThePoint_GivesTheOffsetAndCapThatPassThroughIt()
    {
        var through = VfCurve.Through(Curve, 900, 2700, new GpuTune { MemoryOffsetMHz = 500 });
        int stockAt900 = VfCurve.ClockAt(Curve, 900)!.Value;
        Assert.Equal(2700, through.MaxClockMHz);
        Assert.Equal(0, through.CoreOffsetMHz % GpuTuneLimits.CoreStep);
        Assert.InRange(stockAt900 + through.CoreOffsetMHz, 2700, 2714); // rounded up to the driver's step: reaches it at that voltage
        Assert.Equal(500, through.MemoryOffsetMHz);
        Assert.True(VfCurve.TopOf(Curve, through)!.Value.MilliVolts <= 900);
    }

    [Fact]
    public void TheDriversRawTable_IsCutToTheGraphicsCurve()
    {
        var raw = new[] { new VfPoint(0, 0), new VfPoint(700, 1500), new VfPoint(725, 1600), new VfPoint(0, 0), new VfPoint(750, 1700), new VfPoint(650, 5000) };
        Assert.Equal([new VfPoint(700, 1500), new VfPoint(725, 1600), new VfPoint(750, 1700)], VfCurve.Clean(raw));
    }

    [Fact]
    public void AFanCurve_OnlyRises_AndKeepsItsSafetyFloors()
    {
        var curve = FanCurves.Normalize([new(30, 50), new(60, 20), new(82, 10), new(90, 40)], minPercent: 30);
        Assert.Equal([new FanPoint(30, 50), new FanPoint(60, 50), new FanPoint(82, FanCurves.HotFloorPercent), new FanPoint(90, 100)], curve);
        Assert.Equal(100, FanCurves.Evaluate(curve, 88));
        Assert.Equal(50, FanCurves.Evaluate(curve, 20));
        Assert.Equal(60, FanCurves.Evaluate(FanCurves.Normalize([new(40, 40), new(60, 80)]), 50));
        Assert.Equal(FanCurves.Default.Count, FanCurves.Normalize([new(50, 50)]).Count); // one point isn't a curve
    }

    [Fact]
    public void FansSpeedUpAtOnce_ButSlowDownOnlyWhenCooler_AndGently()
    {
        var curve = FanCurves.Normalize([new(40, 30), new(70, 60), new(80, 80)]);
        Assert.Equal(60, FanCurves.Next(curve, 70, previous: 40));
        Assert.Equal(60, FanCurves.Next(curve, 69, previous: 60)); // 1 °C cooler: holds
        Assert.Equal(55, FanCurves.Next(curve, 60, previous: 60)); // well cooler: 5 points at a time
    }

    [Fact]
    public void TheStabilizer_StepsBackOneNotch_TheCoreFirst_TheMemoryEveryOtherTime_NeverUpwards()
    {
        // 2.0.0: one notch for any fault of the card (1.9.8 took two for a driver reset or a PC crash).
        var tune = new GpuTune { CoreOffsetMHz = 225, MaxClockMHz = 2700, MemoryOffsetMHz = 1000 };
        var first = Stabilizer.StepBack(tune, stepsSoFar: 0);
        Assert.Equal(210, first.CoreOffsetMHz);
        Assert.Equal(1000, first.MemoryOffsetMHz);
        Assert.Equal(2700, first.MaxClockMHz);
        var second = Stabilizer.StepBack(first, stepsSoFar: 1);
        Assert.Equal(195, second.CoreOffsetMHz);
        Assert.Equal(900, second.MemoryOffsetMHz);
        Assert.Equal(900, Stabilizer.StepBack(new GpuTune { MemoryOffsetMHz = 1000 }, 0).MemoryOffsetMHz);
        // Nothing raised left: a raised power limit goes back to 100 %, and anything at or under stock stays as it is.
        Assert.Equal(new GpuTune { PowerPercent = 100, MaxClockMHz = 2500 }, Stabilizer.StepBack(new GpuTune { PowerPercent = 104, MaxClockMHz = 2500 }, 2));
        var under = new GpuTune { MaxClockMHz = 2500, PowerPercent = 85 };
        Assert.Equal(under, Stabilizer.StepBack(under, 4)); // not up to stock's 100 % and no cap
        Assert.Equal(new GpuTune { CoreOffsetMHz = -50 }, Stabilizer.StepBack(new GpuTune { CoreOffsetMHz = -50 }, 0));
    }

    [Fact]
    public void TheAutomaticOverclock_RaisesTheCoreUntilItFails_ThenTheMemory_ThenConfirms()
    {
        var state = TuningScan.Start(TuningScanKind.Overclock, Card);
        Assert.Equal(TuningScanPhase.Core, state.Phase);
        Assert.Equal(120, state.Testing.PowerPercent);
        // The core holds up to +150 and fails at +180.
        while (state.Phase == TuningScanPhase.Core)
        {
            state = TuningScan.Next(state, passed: state.Testing.CoreOffsetMHz <= 150, work: 100, clockMHz: 2800, Card);
        }

        Assert.Equal(TuningScanPhase.Memory, state.Phase);
        Assert.Equal(135, state.LastGood.CoreOffsetMHz); // a safety step under +150
        // Memory: +250, +500, +750 pass, +1,000 does less work (correcting errors).
        double[] work = [100, 101, 101.5, 96];
        int step = 0;
        while (state.Phase == TuningScanPhase.Memory)
        {
            state = TuningScan.Next(state, passed: true, work: work[step++], clockMHz: 2800, Card);
        }

        Assert.Equal(TuningScanPhase.Confirm, state.Phase);
        Assert.Equal(750, state.Testing.MemoryOffsetMHz);
        state = TuningScan.Next(state, passed: true, 0, 0, Card);
        Assert.Equal(TuningScanPhase.Done, state.Phase);
        Assert.Equal(135, state.Result.CoreOffsetMHz);
        Assert.Equal(750, state.Result.MemoryOffsetMHz);
        Assert.Contains("holds", state.Outcome);
    }

    [Fact]
    public void TheAutomaticUndervolt_CapsTheStockClock_AndRaisesTheCurveUnderIt()
    {
        var state = TuningScan.Start(TuningScanKind.Undervolt, Card);
        Assert.Equal(TuningScanPhase.Baseline, state.Phase);
        Assert.True(state.Testing.IsStock);
        state = TuningScan.Next(state, passed: true, work: 100, clockMHz: 2782, Card);
        Assert.Equal(2775, state.Testing.MaxClockMHz);
        Assert.Equal(TuningScan.CoreStep, state.Testing.CoreOffsetMHz);
        while (state.Phase == TuningScanPhase.Core)
        {
            state = TuningScan.Next(state, passed: state.Testing.CoreOffsetMHz <= 210, 100, 2775, Card);
        }

        Assert.Equal(TuningScanPhase.Confirm, state.Phase); // no memory phase in an undervolt
        Assert.Equal(195, state.Testing.CoreOffsetMHz);
        Assert.Equal(0, state.Testing.MemoryOffsetMHz);
        state = TuningScan.Next(state, passed: true, 0, 0, Card);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 195, MaxClockMHz = 2775 }, state.Result);
    }

    [Fact]
    public void AScanThatCrashedThePC_EndsAtASafetyStepUnderTheLastPass()
    {
        var state = TuningScan.Start(TuningScanKind.Overclock, Card);
        state = TuningScan.Next(state, true, 100, 2800, Card); // +30 passed, testing +60
        state = TuningScan.Next(state, true, 100, 2800, Card); // +60 passed, testing +90
        var ended = TuningScan.AfterCrash(state, Card);
        Assert.Equal(TuningScanPhase.Done, ended.Phase);
        Assert.True(ended.Result.CoreOffsetMHz < 60);
        Assert.Contains("stopped", ended.Outcome);

        var failedAtOnce = TuningScan.Next(TuningScan.Start(TuningScanKind.Undervolt, Card), passed: false, 0, 0, Card);
        Assert.Equal(TuningScanPhase.Done, failedAtOnce.Phase);
        Assert.True(failedAtOnce.Result.IsStock);
    }

    [Fact]
    public void TuningSettings_AreTidied_AndKeepTheirHistoryShort()
    {
        var settings = new TuningSettings { FanCurve = [new(70, 10), new(40, 90)] };
        for (int i = 0; i < 50; i++)
        {
            settings.AddEvent(DateTimeOffset.UnixEpoch.AddMinutes(i), $"event {i}");
        }

        new AppSettings { Tuning = settings }.Normalize();
        Assert.Equal(50, settings.History.Count); // 2.0.0 keeps 60
        for (int i = 50; i < 80; i++)
        {
            settings.AddEvent(DateTimeOffset.UnixEpoch.AddMinutes(i), $"event {i}");
        }

        Assert.Equal(60, settings.History.Count);
        Assert.Equal("event 79", settings.History[0].Text);
        settings.AddEvent(DateTimeOffset.UnixEpoch.AddMinutes(80), "event 49");
        Assert.Equal("event 49", settings.History[0].Text);
        Assert.True(settings.FanCurve.SequenceEqual(settings.FanCurve.OrderBy(p => p.Celsius)));
        Assert.True(settings.FanCurve.Zip(settings.FanCurve.Skip(1)).All(pair => pair.Second.Percent >= pair.First.Percent));
        Assert.True(settings.Stabilizer && settings.ApplyAtStartup && !settings.FanCurveEnabled);
    }

    [Theory]
    [InlineData(5, 5, 5)]
    [InlineData(5, 4, 3)]
    [InlineData(5, 3, 3)]
    [InlineData(5, 2, 2)]
    [InlineData(7, 6, 5)]
    [InlineData(4, 4, 4)]
    [InlineData(3, 2, 2)]
    public void PresetRows_NeverLeaveOneCardAlone(int items, int columns, int expected) =>
        Assert.Equal(expected, Coreloom.Core.Dashboard.CardColumns.Balanced(items, columns));
}
