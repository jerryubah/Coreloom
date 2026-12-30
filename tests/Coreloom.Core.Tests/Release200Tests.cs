using Coreloom.Core.Settings;
using Coreloom.Core.Tuning;

namespace Coreloom.Core.Tests;

/// <summary>
/// 2.0.0: Overclocking &amp; Undervolting back, with a stabilizer that only reacts to the card, a score target that
/// finds the smallest overclock reaching a GPU benchmark score and proves it, and older versions' tunings retired.
/// </summary>
public class Release200Tests
{
    private static readonly DateTimeOffset Dec12 = new(2026, 12, 12, 18, 19, 0, TimeSpan.Zero); // 13:19 in Delaware

    private static readonly GpuTuneLimits Rtx5090 = new()
    {
        CanOffsetCore = true, CanOffsetMemory = true, CanSetPower = true, CanCapClock = true,
        CoreMin = -1000, CoreMax = 1000, MemoryMin = -2000, MemoryMax = 6000,
        PowerMinPercent = 67, PowerMaxPercent = 100, DefaultPowerWatts = 600, Fans = 3,
    };

    // ---- Whose fault it was ---------------------------------------------------------------------------------------

    private static FaultEvent Crash(string? module, uint? code = 0xC0000005, DateTimeOffset? at = null, bool game = true) => new()
    {
        Source = FaultSource.ProgramCrash,
        At = at ?? Dec12,
        Program = "SOTTR.exe",
        Module = module,
        ExceptionCode = code,
        IsGame = game,
    };

    [Theory]
    [InlineData("nvwgf2umx.dll")] // Direct3D 11/12
    [InlineData("nvd3dumx.dll")] // Direct3D 9
    [InlineData("nvoglv64.dll")] // OpenGL and Vulkan
    [InlineData("nvgpucomp64.dll")] // the shader compiler
    [InlineData(@"C:\WINDOWS\System32\DriverStore\FileRepository\nv_dispig.inf_amd64_x\nvwgf2umx.dll")]
    [InlineData("NVWGF2UMX.DLL")]
    public void AGameCrashingInsideNvidiasDriver_IsTheCard(string module)
    {
        var verdict = CardFaults.Judge(Crash(module));
        Assert.Equal(FaultVerdict.Card, verdict.Verdict);
        Assert.Contains("inside NVIDIA's graphics driver", verdict.Reason);
    }

    [Theory]
    [InlineData("SOTTR.exe")] // the game's own code
    [InlineData("dxgi.dll")] // ReShade installs itself as dxgi.dll in the game's folder
    [InlineData("CoreloomOverlay64.dll")] // 1.9.6's in-game overlay
    [InlineData("ntdll.dll")]
    [InlineData("nvngx_dlssg.dll")] // DLSS ships with the game
    [InlineData(null)]
    public void AGameCrashingAnywhereElse_IsNotTheCard(string? module)
    {
        var verdict = CardFaults.Judge(Crash(module));
        Assert.Equal(FaultVerdict.NotTheCard, verdict.Verdict);
        Assert.Contains("no driver reset", verdict.Reason);
    }

    [Fact]
    public void ALostGraphicsDevice_OrACrashNextToADriverReset_IsTheCard()
    {
        Assert.Equal(FaultVerdict.Card, CardFaults.Judge(Crash("SOTTR.exe", 0x887A0006)).Verdict); // DXGI_ERROR_DEVICE_HUNG
        Assert.Equal(FaultVerdict.Card, CardFaults.Judge(Crash("SOTTR.exe", 0x887A0005)).Verdict); // DXGI_ERROR_DEVICE_REMOVED
        Assert.Equal(FaultVerdict.Card, CardFaults.Judge(Crash("SOTTR.exe"), [Dec12.AddSeconds(-40)]).Verdict);
        Assert.Equal(FaultVerdict.NotTheCard, CardFaults.Judge(Crash("SOTTR.exe"), [Dec12.AddMinutes(-3)]).Verdict);
        Assert.Equal(FaultVerdict.NotTheCard, CardFaults.Judge(Crash("nvwgf2umx.dll", game: false)).Verdict); // not a game in the library
        Assert.Equal(FaultVerdict.Card, CardFaults.Judge(new FaultEvent { Source = FaultSource.DriverReset, At = Dec12, Program = "SOTTR.exe" }).Verdict);
    }

    [Fact]
    public void ARestart_IsTheCardWithAGraphicsStopCode_OrAFreezeInTheMiddleOfAGame()
    {
        FaultEvent Restart(uint? stop, bool load) => new() { Source = FaultSource.UnexpectedRestart, At = Dec12, StopCode = stop, DuringLoad = load, Program = load ? "SOTTR.exe" : null };
        Assert.Equal(FaultVerdict.Card, CardFaults.Judge(Restart(0x116, false)).Verdict); // VIDEO_TDR_FAILURE, whenever
        Assert.Contains("VIDEO_TDR_FAILURE", CardFaults.Judge(Restart(0x116, false)).Reason);
        Assert.Equal(FaultVerdict.Card, CardFaults.Judge(Restart(0, true)).Verdict); // froze or reset mid-game
        Assert.Contains("while SOTTR.exe was running", CardFaults.Judge(Restart(0, true)).Reason);
        Assert.Equal(FaultVerdict.NotTheCard, CardFaults.Judge(Restart(0, false)).Verdict); // a power cut at the desktop
        Assert.Equal(FaultVerdict.NotTheCard, CardFaults.Judge(Restart(0x124, true)).Verdict); // WHEA: a hardware error elsewhere
        Assert.Equal(FaultVerdict.NotTheCard, CardFaults.Judge(Restart(null, false)).Verdict); // EventLog 6008 alone
    }

    [Fact]
    public void ADriverResetsEvents_AreOneReset()
    {
        // "Display" 4101 and nvlddmkm 153 for the same reset: 1.9.8 counted them twice (two steps back).
        Assert.True(CardFaults.SameReset(Dec12.AddSeconds(2), Dec12));
        Assert.True(CardFaults.SameReset(Dec12, Dec12.AddSeconds(2)));
        Assert.False(CardFaults.SameReset(Dec12.AddMinutes(5), Dec12));
        Assert.False(CardFaults.SameReset(Dec12, null));
    }

    [Fact]
    public void JerrysDecember12Crashes_WouldNotHaveSteppedTheTuningBack()
    {
        // Three Shadow of the Tomb Raider crashes in three minutes with the Performance overclock, three minutes before
        // 1.9.6's in-game overlay was reported for crashing games; no driver reset was logged. 1.9.8 stepped back after
        // the second; 2.0.0 marks each as not the overclock, whichever module it was in.
        foreach (string? module in new[] { "CoreloomOverlay64.dll", "dxgi.dll", "SOTTR.exe", null })
        {
            for (int minute = 0; minute < 3; minute++)
            {
                var crash = Crash(module, at: Dec12.AddMinutes(minute));
                Assert.Equal(FaultVerdict.NotTheCard, CardFaults.Judge(crash, driverResets: []).Verdict);
            }
        }
    }

    // ---- The score target -------------------------------------------------------------------------------------------

    /// <summary>
    /// A simulated RTX 5090: compute speed follows the core offset, bandwidth the memory offset up to where the memory
    /// starts correcting itself, checks fail past the core limit, the long test past <paramref name="ProveLimit"/>.
    /// </summary>
    private sealed record Card(double Base = 370_000, int CoreLimit = 270, int MemoryBest = 1750, bool OffsetsWork = true, int ProveLimit = int.MaxValue, double HotLoss = 0.004, bool PowerHeld = false)
    {
        public bool Holds(GpuTune t) => !OffsetsWork || t.CoreOffsetMHz <= CoreLimit;

        public ScoreRun Run(GpuTune t, bool hot = false)
        {
            double core = OffsetsWork ? t.CoreOffsetMHz : 0;
            double memory = OffsetsWork ? t.MemoryOffsetMHz : 0;
            double compute = PowerHeld ? 1 + (Math.Min(core, 60) / 2800 * 0.9) : 1 + (core / 2800 * 0.9);
            double gain = memory <= MemoryBest ? memory : MemoryBest - ((memory - MemoryBest) * 2);
            double bandwidth = 1 + (gain / 14000);
            double factor = Math.Pow(Math.Pow(compute, 4) * bandwidth, 0.2);
            return new ScoreRun { Score = Base * factor * (hot ? 1 - HotLoss : 1), ComputeRate = 105_000 * compute, BandwidthRate = 1790 * bandwidth, HeldClockMHz = 2850 + (int)core };
        }
    }

    /// <summary>Runs a search to its end the way the page does, against the simulated card.</summary>
    private static (ScoreSearchState State, List<GpuTune> Checked) RunSearch(ScoreSearchState state, Card card, GpuTuneLimits? limits = null)
    {
        limits ??= Rtx5090;
        var checkedTunes = new List<GpuTune>();
        for (int guard = 0; state.Phase != ScoreSearchPhase.Done && guard < 200; guard++)
        {
            var t = state.Testing;
            ScoreSearchStep step = state.Phase switch
            {
                ScoreSearchPhase.WarmUp => new ScoreSearchStep { Passed = true },
                ScoreSearchPhase.Climb => card.Holds(t)
                    ? new ScoreSearchStep { Runs = [card.Run(t)] }
                    : new ScoreSearchStep { Passed = false, Problem = "a calculation came out wrong" },
                ScoreSearchPhase.Prove => t.CoreOffsetMHz <= card.ProveLimit
                    ? new ScoreSearchStep { Passed = true }
                    : new ScoreSearchStep { Passed = false, Problem = "the graphics driver reset" },
                ScoreSearchPhase.Final => new ScoreSearchStep { Runs = [card.Run(t, hot: true), card.Run(t, hot: true), card.Run(t, hot: true)] },
                _ => new ScoreSearchStep { Runs = [card.Run(t), card.Run(t), card.Run(t)] },
            };
            if (state.Phase == ScoreSearchPhase.Climb)
            {
                checkedTunes.Add(t);
            }

            state = ScoreSearch.Next(state, step, limits);
        }

        return (state, checkedTunes);
    }

    [Fact]
    public void TheSearch_FindsTheSmallestStepsThatReachTheTarget_RaisingCoreAndMemoryInTurns_AndProvesThem()
    {
        var (state, checkedTunes) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new Card());

        Assert.Equal(ScoreSearchEnd.Proven, state.End);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 }, state.Result);
        Assert.All(state.FinalScores, s => Assert.True(s >= 400_000, $"{s} under the target"));
        Assert.Contains("Proven", state.Outcome);
        Assert.Contains("60 minutes", state.Outcome);

        // Core and memory took turns; the memory step that got slower (+2,000) wasn't kept, and nothing went past the card's limit.
        Assert.Equal(new GpuTune { CoreOffsetMHz = 30 }, checkedTunes[0]);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 30, MemoryOffsetMHz = 250 }, checkedTunes[1]);
        Assert.Contains(checkedTunes, t => t.MemoryOffsetMHz == 2000);
        Assert.DoesNotContain(checkedTunes, t => t.CoreOffsetMHz > 270);
        Assert.True(state.MemoryDone);
        Assert.Contains("stopped getting faster", state.MemoryNote);
    }

    [Fact]
    public void ALowerTarget_StopsAtLess()
    {
        var (state, _) = RunSearch(ScoreSearch.Start(380_000, Rtx5090, GpuTune.Stock), new Card());
        Assert.Equal(ScoreSearchEnd.Proven, state.End);
        Assert.True(state.Result.CoreOffsetMHz <= 120, state.Result.Describe());
        Assert.True(state.Result.MemoryOffsetMHz <= 750, state.Result.Describe());
    }

    [Fact]
    public void ACardThatAlreadyScoresTheTarget_NeedsNoOverclock()
    {
        var (state, checkedTunes) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new Card(Base: 410_000));
        Assert.Equal(ScoreSearchEnd.AlreadyThere, state.End);
        Assert.True(state.Result.IsStock);
        Assert.Empty(checkedTunes);
        Assert.Contains("needs no overclock", state.Outcome);
    }

    [Fact]
    public void ATargetFarAboveTheCard_IsNotTried()
    {
        var (state, checkedTunes) = RunSearch(ScoreSearch.Start(500_000, Rtx5090, GpuTune.Stock), new Card());
        Assert.Equal(ScoreSearchEnd.OutOfReach, state.End);
        Assert.Empty(checkedTunes);
        Assert.Contains("35 % above", state.Outcome);
        Assert.Contains("didn't try", state.Outcome);
    }

    [Fact]
    public void ACardThatFailsEarly_ProvesTheMostItHeld_AndSaysWhyItsUnderTheTarget()
    {
        var (state, checkedTunes) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new Card(CoreLimit: 150));
        Assert.Equal(ScoreSearchEnd.ProvenBelowTarget, state.End); // the best it gives, proven: nothing unproven is left applied
        Assert.Equal(new GpuTune { CoreOffsetMHz = 150, MemoryOffsetMHz = 1750 }, state.Result);
        Assert.True(state.Topped);
        Assert.Equal(3, state.FinalScores.Count);
        Assert.Contains("is the most Coreloom could raise your card", state.Outcome);
        Assert.Contains("failed its check at +180 MHz core", state.Outcome);
        Assert.Contains("as far as your card goes", state.Outcome);
        Assert.Equal(180, checkedTunes.Max(t => t.CoreOffsetMHz));
        Assert.False(ScoreSearch.CanStepUp(state));
    }

    [Fact]
    public void OffsetsThatChangeNothing_AreReported_AndNothingIsKept()
    {
        var (state, checkedTunes) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new Card(OffsetsWork: false));
        Assert.Equal(ScoreSearchEnd.NoEffect, state.End);
        Assert.True(state.Result.IsStock);
        Assert.Contains("didn't make your card any faster", state.Outcome);
        Assert.True(checkedTunes.Count <= 4, string.Join(", ", checkedTunes.Select(t => t.Describe())));
    }

    [Fact]
    public void ACoreHeldBackByPower_StopsRisingThere_AndTheMemoryCarriesOn()
    {
        var (state, _) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new Card(PowerHeld: true));
        Assert.True(state.CoreDone);
        Assert.Contains("power or heat holds it back", state.CoreNote);
        Assert.Equal(60, state.Result.CoreOffsetMHz); // the steps past +60 added nothing, so they weren't kept
        Assert.Equal(ScoreSearchEnd.ProvenBelowTarget, state.End);
        Assert.True(state.Topped);
    }

    [Fact]
    public void ALongTestThatFails_StepsBackOneNotch_AndProvesThatInstead()
    {
        var (state, _) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new Card(ProveLimit: 255));
        Assert.Equal(ScoreSearchEnd.Proven, state.End);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 255, MemoryOffsetMHz = 1750 }, state.Result);
        Assert.Equal(1, state.ProveTries);
    }

    [Fact]
    public void ALongTestThatKeepsFailing_EndsAtStock()
    {
        var (state, _) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new Card(ProveLimit: 0));
        Assert.Equal(ScoreSearchEnd.Unstable, state.End);
        Assert.True(state.Result.IsStock);
        Assert.Equal(ScoreSearch.MaxProveTries, state.ProveTries);
        Assert.Contains("3 times", state.Outcome);
    }

    [Fact]
    public void ProvenButUnderTheTargetWhenHot_SaysSo_AndOneStepMoreCarriesOn()
    {
        var card = new Card(HotLoss: 0.02);
        var (state, _) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), card);
        Assert.Equal(ScoreSearchEnd.ProvenBelowTarget, state.End);
        Assert.Contains("under 400,000", state.Outcome);

        Assert.True(ScoreSearch.CanStepUp(state));
        var up = ScoreSearch.StepUp(state, Rtx5090);
        Assert.Equal(state.Result, up.Start); // what's put back if it's stopped: the proven result, not what was there before the first search
        Assert.True(up.StartProven);
        var (more, checkedTunes) = RunSearch(up, card);
        Assert.Equal(300, checkedTunes[0].CoreOffsetMHz); // one more core step, past the card's limit
        Assert.Equal(ScoreSearchEnd.ProvenBelowTarget, more.End);
        Assert.Equal(state.Result, more.Result); // the proven result stays
        Assert.Empty(more.FinalScores); // nothing new was measured, so no new proof
        Assert.Contains("One step more didn't work", more.Outcome);
        Assert.Contains("failed its check at +300 MHz core", more.Outcome);
        Assert.False(ScoreSearch.CanStepUp(more));
    }

    [Fact]
    public void OneStepMore_IsntOffered_WhenTheStepAboveFailedTheLongTest()
    {
        // +270 reached the target and failed the long test; +255 held but scores under the target hot.
        var (state, _) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new Card(ProveLimit: 255, HotLoss: 0.03));
        Assert.Equal(ScoreSearchEnd.ProvenBelowTarget, state.End);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 255, MemoryOffsetMHz = 1750 }, state.Result);
        Assert.Equal(1, state.ProveTries);
        Assert.Contains("The step above it failed the long test", state.Outcome);
        Assert.DoesNotContain("one step more", state.Outcome, StringComparison.OrdinalIgnoreCase);
        Assert.False(ScoreSearch.CanStepUp(state)); // 1.9.8-style creep back up to what failed isn't offered
    }

    [Fact]
    public void ASearchFromAProvenTuning_PutsItBack_WhenTheLongTestKeepsFailing()
    {
        var proven = new GpuTune { CoreOffsetMHz = 240, MemoryOffsetMHz = 1500 };
        var (state, _) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, proven, startProven: true), new Card(ProveLimit: 0));
        Assert.Equal(ScoreSearchEnd.Unstable, state.End);
        Assert.Equal(proven, state.Result); // not stock: the proven tuning holds
        Assert.Contains("Coreloom put back +240 MHz core and +1,500 MHz memory, which is proven on your card", state.Outcome);

        // A stepped-back candidate the proven start already covers isn't tested at all.
        var (quick, _) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 }, startProven: true), new Card(ProveLimit: 0));
        Assert.Equal(1, quick.ProveTries);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 }, quick.Result);
    }

    [Fact]
    public void ALongTestStoppedForHeat_PutsBackWhatYouHad()
    {
        var had = new GpuTune { CoreOffsetMHz = 100 };
        var state = ScoreSearch.Start(400_000, Rtx5090, had) with { Phase = ScoreSearchPhase.Prove, Testing = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 } };
        var hot = new ScoreSearchStep { Passed = false, Inconclusive = true, Problem = "the card stayed at 95 °C, so Coreloom stopped the test; check its fans and airflow" };
        var stopped = ScoreSearch.Next(state, hot, Rtx5090);
        Assert.Equal(ScoreSearchEnd.Stopped, stopped.End);
        Assert.Equal(had, stopped.Result);
        Assert.Contains("Nothing was proven; Coreloom put back what you had", stopped.Outcome);

        var final = ScoreSearch.Next(state with { Phase = ScoreSearchPhase.Final }, new ScoreSearchStep { Runs = [new ScoreRun { Passed = false, Inconclusive = true, Problem = "Direct3D didn't find the NVIDIA card" }] }, Rtx5090);
        Assert.Equal(had, final.Result);
    }

    [Fact]
    public void TheStabilityTestAlone_ProvesWhatsApplied_WithoutATarget()
    {
        var tune = new GpuTune { CoreOffsetMHz = 195, MemoryOffsetMHz = 1000 };
        var (state, checkedTunes) = RunSearch(ScoreSearch.Prove(tune, 30), new Card());
        Assert.Equal(ScoreSearchEnd.Proven, state.End);
        Assert.Equal(tune, state.Result);
        Assert.Empty(checkedTunes);
        Assert.StartsWith("Proven: 30 minutes", state.Outcome);
        Assert.Equal(3, state.FinalScores.Count);
    }

    [Fact]
    public void AStepThatCantBeMeasured_StopsTheSearch_WithoutBlamingTheCard()
    {
        var state = ScoreSearch.Start(400_000, Rtx5090, new GpuTune { CoreOffsetMHz = 100 });
        state = ScoreSearch.Next(state, new ScoreSearchStep { Passed = false, Inconclusive = true, Problem = "the card stayed at 95 °C" }, Rtx5090);
        Assert.Equal(ScoreSearchEnd.Stopped, state.End);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 100 }, state.Result); // what you had

        var warm = ScoreSearch.Next(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new ScoreSearchStep(), Rtx5090);
        var stopped = ScoreSearch.Next(warm, new ScoreSearchStep { Runs = [new ScoreRun { Passed = false, Inconclusive = true, Problem = "Direct3D didn't find the NVIDIA card" }] }, Rtx5090);
        Assert.Equal(ScoreSearchEnd.Stopped, stopped.End);
    }

    [Fact]
    public void ThePCStoppingDuringASearch_EndsItAtStock_AndTheNextSearchStaysUnderThatPoint()
    {
        var card = new Card();
        var state = ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock);
        while (state.Phase != ScoreSearchPhase.Prove)
        {
            var (next, _) = RunOne(state, card);
            state = next;
        }

        var crashPoint = ScoreSearch.CrashPoint(state);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 }, crashPoint);
        var ended = ScoreSearch.AfterInterruption(state, pcStopped: true);
        Assert.Equal(ScoreSearchEnd.Unstable, ended.End);
        Assert.True(ended.Result.IsStock); // what was there before (the page puts back a proven one if that's on)
        Assert.Contains("during the long test", ended.Outcome);
        Assert.Contains("won't go that high", ended.Outcome);

        // The next search tries nothing at or above that point in both clocks: +270 with less memory is fine, +240 with +1,750 too.
        var again = ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock, avoid: crashPoint);
        Assert.Equal(crashPoint, again.Avoid);
        Assert.Equal(ScoreSearch.CoreCeiling, again.CoreCeiling); // the ceilings stay: only the point itself is avoided
        var (avoided, checkedTunes) = RunSearch(again, new Card(CoreLimit: 330));
        Assert.DoesNotContain(checkedTunes, t => t.CoreOffsetMHz >= 270 && t.MemoryOffsetMHz >= 1750);
        Assert.Contains(checkedTunes, t => t == new GpuTune { CoreOffsetMHz = 240, MemoryOffsetMHz = 1750 });
        Assert.Contains("where the PC stopped in an earlier search", avoided.CoreNote);

        var closed = ScoreSearch.AfterInterruption(state, pcStopped: false);
        Assert.Equal(ScoreSearchEnd.Stopped, closed.End);
        Assert.True(closed.Result.IsStock); // what was applied before
        Assert.Contains("Coreloom closed", closed.Outcome);
    }

    private static (ScoreSearchState, ScoreSearchStep) RunOne(ScoreSearchState state, Card card)
    {
        var t = state.Testing;
        ScoreSearchStep step = state.Phase switch
        {
            ScoreSearchPhase.WarmUp or ScoreSearchPhase.Prove => new ScoreSearchStep(),
            ScoreSearchPhase.Climb => card.Holds(t) ? new ScoreSearchStep { Runs = [card.Run(t)] } : new ScoreSearchStep { Passed = false },
            _ => new ScoreSearchStep { Runs = [card.Run(t), card.Run(t), card.Run(t)] },
        };
        return (ScoreSearch.Next(state, step, Rtx5090), step);
    }

    [Fact]
    public void AStepBacksScore_IsLookedUpInTheSearchesPoints()
    {
        var (state, _) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new Card());
        double at = ScoreSearch.ScoreAt(state.Points, new GpuTune { CoreOffsetMHz = 255, MemoryOffsetMHz = 1750 })!.Value;
        var below = state.Points.Last(p => p.Tune == new GpuTune { CoreOffsetMHz = 240, MemoryOffsetMHz = 1750 });
        Assert.Equal(below.Score, at); // the nearest step measured under +255
        Assert.Null(ScoreSearch.ScoreAt([], GpuTune.Stock));
        Assert.Equal(1.0, ScoreSearch.Progress(state, 0.5));
    }

    [Fact]
    public void ASearch_SurvivesTheSettingsFile()
    {
        var (state, _) = RunSearch(ScoreSearch.Start(400_000, Rtx5090, GpuTune.Stock), new Card());
        var settings = new AppSettings();
        settings.Tuning.LastSearch = state;
        settings.Tuning.AddProof(new ProvenTuning { Tune = state.Result, Card = "NVIDIA GeForce RTX 5090", At = Dec12, Minutes = 60, Scores = [.. state.FinalScores], Target = 400_000 });
        settings.Tuning.AddEvent(Dec12, "Stepped back", TuningEventKind.StepBack, state.Result, state.Result with { CoreOffsetMHz = 255 });
        var read = SettingsStore.Deserialize(SettingsStore.Serialize(settings));

        Assert.Equal(state.Result, read.Tuning.LastSearch!.Result);
        Assert.Equal(state.Points.Count, read.Tuning.LastSearch.Points.Count);
        Assert.Equal(ScoreSearchEnd.Proven, read.Tuning.LastSearch.End);
        Assert.NotNull(read.Tuning.ProofOf(state.Result, "NVIDIA GeForce RTX 5090"));
        Assert.Null(read.Tuning.ProofOf(state.Result, "NVIDIA GeForce RTX 4090"));
        Assert.Equal(TuningEventKind.StepBack, read.Tuning.History[0].Kind);
        Assert.Equal(255, read.Tuning.History[0].After!.CoreOffsetMHz);
    }

    [Fact]
    public void TheActivityLog_StaysInTimeOrder_AndScoresReadAsOneNumberWhenTheyMatch()
    {
        var t = new TuningSettings();
        t.AddEvent(Dec12.AddHours(2), "the newest");
        t.AddEvent(Dec12, "the oldest");
        t.AddEvent(Dec12.AddHours(1), "in between"); // a restart judged at the next start carries the restart's own time
        Assert.Equal(["the newest", "in between", "the oldest"], t.History.Select(e => e.Text));

        Assert.Equal("403,623", ScoreSearch.Range([403_623.2, 403_622.9, 403_623]));
        Assert.Equal("401,200–403,900", ScoreSearch.Range([403_900, 401_200, 402_000]));
        Assert.Equal("", ScoreSearch.Range([]));
    }

    [Fact]
    public void AVerdict_SaysWhatHappened_AndWhyItWasntTheCard()
    {
        var notCard = CardFaults.Judge(Crash("dxgi.dll"));
        Assert.Equal("SOTTR.exe crashed in dxgi.dll", notCard.What);
        Assert.Equal("outside NVIDIA's graphics driver, with no driver reset", notCard.Why);
        var card = CardFaults.Judge(Crash("nvwgf2umx.dll"));
        Assert.Equal("SOTTR.exe crashed inside NVIDIA's graphics driver (nvwgf2umx.dll)", card.What);
        Assert.Null(card.Why);
        var restart = CardFaults.Judge(new FaultEvent { Source = FaultSource.UnexpectedRestart, At = Dec12, StopCode = 0 });
        Assert.Equal("The PC restarted unexpectedly", restart.What);
        Assert.Equal("no game or test was running", restart.Why);
    }

    [Theory]
    [InlineData("nvlddmkm", true)]
    [InlineData("NVLDDMKM", true)]
    [InlineData("NVIDIA Windows Kernel Mode Driver, Version 581.57", true)]
    [InlineData("", true)] // not said: counted, to be safe
    [InlineData("amdkmdag", false)] // the Ryzen's built-in Radeon graphics
    [InlineData("igfx", false)]
    public void ADisplayDriverReset_CountsOnlyForNvidiasDriver(string driver, bool nvidia) =>
        Assert.Equal(nvidia, CardFaults.IsNvidiaDriver(driver));

    [Fact]
    public void WhatsOnTheCardForATest_AndWhereThePCStopped_SurviveTheSettingsFile_AndAnOlderScanIsDropped()
    {
        var settings = new AppSettings();
        settings.Tuning.UnderTest = new TuningUnderTest { Tune = new GpuTune { CoreOffsetMHz = 150, MaxClockMHz = 2600 }, At = Dec12, What = "the automatic undervolt" };
        settings.Tuning.CrashPoint = new TuningCrashPoint { Tune = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 }, Card = "NVIDIA GeForce RTX 5090", At = Dec12 };
        settings.Tuning.Scan = new TuningScanState();
        string json = SettingsStore.Serialize(settings);
        var read = SettingsStore.Deserialize(json).Tuning;
        Assert.Equal(settings.Tuning.UnderTest, read.UnderTest);
        Assert.Equal(settings.Tuning.CrashPoint, read.CrashPoint);
        Assert.Null(read.Scan); // 1.9.6–1.9.8 would act on one after going back to them

        // Saved to disk before the swap: the file reads back whole.
        string dir = Path.Combine(Path.GetTempPath(), "coreloom-save-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(dir, "settings.json"));
        store.Save(settings);
        store.Save(settings); // over an existing file
        Assert.Equal(settings.Tuning.UnderTest, SettingsStore.Deserialize(File.ReadAllText(store.FilePath)).Tuning.UnderTest);
        Assert.False(File.Exists(store.FilePath + ".tmp"));
        Directory.Delete(dir, recursive: true);
    }

    // ---- Older versions' tunings ------------------------------------------------------------------------------------

    [Fact]
    public void ATuningLeftBy198_IsRetired_AndKeptAsAPreset()
    {
        // What 1.9.8 saved for Jerry's Performance overclock.
        const string json = """
            { "tuning": { "applied": { "coreOffsetMHz": 300, "memoryOffsetMHz": 2000, "powerPercent": 100, "maxClockMHz": 0 },
              "appliedName": "Performance overclock", "applyAtStartup": true, "stabilizer": true, "gameCrashes": 1, "stepsBack": 0,
              "appliedSinceCleanExit": true, "history": [ { "at": "2026-12-12T18:19:00Z", "text": "SOTTR.exe crashed" } ] } }
            """;
        var t = SettingsStore.Deserialize(json).Tuning;

        Assert.True(t.Applied.IsStock);
        Assert.Null(t.AppliedName);
        Assert.False(t.AppliedSinceCleanExit);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 }, t.Retired);
        var preset = Assert.Single(t.CustomPresets);
        Assert.Equal("From Performance overclock", preset.Name);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 }, preset.Tune);
        Assert.Contains("only brings back settings that passed its stability test", t.History[0].Text);
        Assert.Equal("SOTTR.exe crashed", t.History[1].Text);
        Assert.Equal(TuningSettings.CurrentRevision, t.Revision);
        Assert.True(t.Stabilizer && t.ApplyAtStartup);

        // Read again (2.0.0's own file): nothing more happens.
        var again = SettingsStore.Deserialize(SettingsStore.Serialize(new AppSettings { Tuning = t })).Tuning;
        Assert.Null(again.Retired);
        Assert.Single(again.CustomPresets);
        Assert.DoesNotContain("\"retired\"", SettingsStore.Serialize(new AppSettings { Tuning = t }));
    }

    [Fact]
    public void ANewSettingsFile_HasNothingToRetire()
    {
        var t = SettingsStore.Deserialize("{}").Tuning;
        Assert.Null(t.Retired);
        Assert.Empty(t.CustomPresets);
        Assert.Empty(t.History);
        Assert.Equal(TuningSettings.CurrentRevision, t.Revision);
        Assert.Equal(60, t.TestMinutes);
        Assert.Equal(0, t.TargetScore);
    }

    [Fact]
    public void AFileFrom199_WithoutATuningSection_IsFine()
    {
        var settings = SettingsStore.Deserialize("""{ "monitoring": { "cpuCooler": "Liquid" } }""");
        Assert.True(settings.Tuning.Applied.IsStock);
        Assert.Null(settings.Tuning.Retired);
    }
}
