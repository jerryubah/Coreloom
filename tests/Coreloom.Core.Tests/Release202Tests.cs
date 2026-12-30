using Coreloom.Core.Dashboard;
using Coreloom.Core.Gaming;
using Coreloom.Core.Settings;
using Coreloom.Core.Tuning;

namespace Coreloom.Core.Tests;

/// <summary>
/// 2.0.2: every preset finds settings that reach the score target on the user's own card (two undervolts, the smallest
/// overclock, the most the card holds), the two power boosts gone from the Gaming page, and card grids whose rows are
/// all full.
/// </summary>
public class Release202Tests
{
    private static readonly DateTimeOffset Dec29 = new(2026, 12, 29, 17, 50, 0, TimeSpan.Zero);
    private const string Card5090 = "NVIDIA GeForce RTX 5090";

    private static readonly GpuTuneLimits Rtx5090 = new()
    {
        CanOffsetCore = true, CanOffsetMemory = true, CanSetPower = true, CanCapClock = true,
        CoreMin = -1000, CoreMax = 1000, MemoryMin = -2000, MemoryMax = 6000,
        PowerMinPercent = 67, PowerMaxPercent = 100, DefaultPowerWatts = 600, Fans = 3,
    };

    /// <summary>
    /// A simulated card with a power limit: a clock costs its voltage squared, a core offset gives the same clock at a
    /// lower voltage, so at a lower limit the clock falls and an offset brings part of it back. The memory adds speed of
    /// its own up to where it starts correcting itself. Memory and heat behave like the 2.0.0 tests' card.
    /// </summary>
    private sealed record PoweredCard(double Base = 372_500, double WattsAtPeak = 590, int Peak = 2850, int CoreLimit = 330, int ProveLimit = int.MaxValue, int MemoryBest = 2000, double MemoryGain = 0.085, double HotLoss = 0.004)
    {
        public double Clock(GpuTune t)
        {
            double limit = 600 * t.PowerPercent / 100.0;
            double ceiling = Math.Min(Peak + t.CoreOffsetMHz, t.MaxClockMHz > 0 ? t.MaxClockMHz : int.MaxValue);
            for (double mhz = ceiling; mhz > 600; mhz -= 5)
            {
                if (Watts(mhz, t) <= limit)
                {
                    return mhz;
                }
            }

            return 600;
        }

        /// <summary>Power at a clock: the voltage follows the stock curve at that clock less the offset.</summary>
        private double Watts(double mhz, GpuTune t)
        {
            double volts = 0.66 + ((mhz - t.CoreOffsetMHz - 1600) / (Peak - 1600.0) * 0.39);
            double at = volts / 1.05;
            return (WattsAtPeak * 0.88 * mhz / Peak * at * at) + (WattsAtPeak * 0.12);
        }

        public double Watts(GpuTune t) => Watts(Clock(t), t);

        public ScoreRun Run(GpuTune t, bool hot = false)
        {
            double compute = Clock(t) / Peak;
            double memory = Math.Min(t.MemoryOffsetMHz, MemoryBest) / 750.0;
            double bandwidth = 1 + (Math.Min(t.MemoryOffsetMHz, MemoryBest) / 14000.0);
            double score = Base * Math.Pow(compute, 0.6) * (1 + (MemoryGain * Math.Min(1, memory)) + (0.012 * Math.Max(0, memory - 1)));
            return new ScoreRun
            {
                Score = score * (hot ? 1 - HotLoss : 1), ComputeRate = 118_000 * compute, BandwidthRate = 1790 * bandwidth,
                HeldClockMHz = (int)Clock(t), PeakClockMHz = Math.Min(Peak + t.CoreOffsetMHz, t.MaxClockMHz > 0 ? t.MaxClockMHz : int.MaxValue), Watts = Watts(t) * 0.9,
            };
        }
    }

    private static (ScoreSearchState State, List<GpuTune> Steps, int LongTests) Search(ScoreSearchState state, PoweredCard card, GpuTuneLimits? limits = null)
    {
        limits ??= Rtx5090;
        var steps = new List<GpuTune>();
        int longTests = 0;
        for (int guard = 0; state.Phase != ScoreSearchPhase.Done && guard < 300; guard++)
        {
            var t = state.Testing;
            bool holds = t.CoreOffsetMHz <= card.CoreLimit;
            ScoreSearchStep step;
            switch (state.Phase)
            {
                case ScoreSearchPhase.WarmUp:
                    step = new ScoreSearchStep { Watts = card.Watts(t) };
                    break;
                case ScoreSearchPhase.Climb:
                    steps.Add(t);
                    step = holds ? new ScoreSearchStep { Runs = [card.Run(t)] } : new ScoreSearchStep { Passed = false, Problem = "a calculation came out wrong" };
                    break;
                case ScoreSearchPhase.Prove:
                    longTests++;
                    step = t.CoreOffsetMHz <= card.ProveLimit ? new ScoreSearchStep { Watts = card.Watts(t) } : new ScoreSearchStep { Passed = false, Problem = "the graphics driver reset" };
                    break;
                default:
                    bool hot = state.Phase == ScoreSearchPhase.Final;
                    step = new ScoreSearchStep { Runs = [card.Run(t, hot), card.Run(t, hot), card.Run(t, hot)] };
                    break;
            }

            state = ScoreSearch.Next(state, step, limits);
        }

        Assert.Equal(ScoreSearchPhase.Done, state.Phase);
        return (state, steps, longTests);
    }

    private static ScoreSearchState Start(TuningGoal goal, int target = 400_000, GpuTune? start = null, bool startProven = false, GpuTune? seed = null, GpuTune? avoid = null, string card = Card5090, GpuTuneLimits? limits = null) =>
        ScoreSearch.Start(TuningGoals.Plan(goal, card, limits ?? Rtx5090), target, limits ?? Rtx5090, start ?? GpuTune.Stock, 30, avoid, startProven, seed);

    // ---- The presets ----------------------------------------------------------------------------------------------

    [Fact]
    public void EveryPreset_ReachesTheSameTarget_AndTheUndervoltsDoItOnLessPower()
    {
        var card = new PoweredCard();
        var results = TuningGoals.All.ToDictionary(g => g.Goal, g => Search(Start(g.Goal), card).State);

        Assert.All(results, r =>
        {
            Assert.Equal(ScoreSearchEnd.Proven, r.Value.End);
            Assert.All(r.Value.FinalScores, score => Assert.True(score >= 400_000, $"{r.Key}: {score:0} with {r.Value.Result.Describe()}"));
            Assert.Equal(card.Watts(GpuTune.Stock), r.Value.BaseWatts);
        });

        var quiet = results[TuningGoal.Quiet];
        var efficient = results[TuningGoal.Efficient];
        var balanced = results[TuningGoal.Balanced];
        var performance = results[TuningGoal.Performance];
        Assert.True(quiet.Result.PowerPercent <= 85, quiet.Result.Describe());
        Assert.InRange(efficient.Result.PowerPercent, 85, 95);
        Assert.True(quiet.LoadWatts < efficient.LoadWatts, $"{quiet.LoadWatts:0} W against {efficient.LoadWatts:0} W");
        Assert.True(efficient.LoadWatts < 600 * 0.96 && efficient.LoadWatts < balanced.LoadWatts, $"{efficient.LoadWatts:0} W against {balanced.LoadWatts:0} W");
        Assert.All([quiet, efficient], s =>
        {
            Assert.Equal(card.Peak, s.BasePeakClock);
            Assert.True(s.Result.IsUndervolt && s.Result.MaxClockMHz >= card.Peak, s.Result.Describe()); // capped at the clock the card used itself
            Assert.Contains("less than at stock", s.Outcome);
        });
        Assert.True(efficient.Result.CoreOffsetMHz <= 150 && efficient.Result.MemoryOffsetMHz <= 1000, efficient.Result.Describe()); // the gentle one
        Assert.True(quiet.Result.CoreOffsetMHz <= 210, quiet.Result.Describe());

        Assert.Equal(100, balanced.Result.PowerPercent);
        Assert.Equal(0, balanced.Result.MaxClockMHz);
        Assert.True(balanced.Result.MemoryOffsetMHz <= 750 && balanced.Result.CoreOffsetMHz <= 90, balanced.Result.Describe()); // the smallest that does
        Assert.True(performance.FinalScores.Min() > balanced.FinalScores.Max(), "Performance goes on past the target");
        Assert.True(performance.Result.CoreOffsetMHz > balanced.Result.CoreOffsetMHz);
    }

    [Fact]
    public void AnUndervolt_StartsLow_AndGetsMorePowerOnlyOnceItsOffsetsAreSpent()
    {
        var (state, steps, _) = Search(Start(TuningGoal.Quiet), new PoweredCard());
        Assert.Equal(new GpuTune { PowerPercent = 70, MaxClockMHz = 2850 }, steps[0]); // the budget itself is measured first
        Assert.Equal(new GpuTune { PowerPercent = 70, MaxClockMHz = 2850, CoreOffsetMHz = 30 }, steps[1]);
        for (int i = 1; i < steps.Count; i++)
        {
            Assert.InRange(steps[i].PowerPercent - steps[i - 1].PowerPercent, 0, TuningGoals.PowerStep);
            if (steps[i].PowerPercent > steps[i - 1].PowerPercent)
            {
                Assert.Equal(steps[i - 1].MaxClockMHz + TuningGoals.CapStep, steps[i].MaxClockMHz);
            }
        }

        Assert.Equal(state.Result.PowerPercent, steps.Max(t => t.PowerPercent)); // it stopped at the first limit that did it
        Assert.DoesNotContain(steps, t => t.PowerPercent > 90);
    }

    [Fact]
    public void AnUndervolt_StartsFromTheMemoryTheCardHasProven()
    {
        var proven = new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 };
        var (quiet, steps, _) = Search(Start(TuningGoal.Quiet, seed: proven), new PoweredCard());
        var (_, without, _) = Search(Start(TuningGoal.Quiet), new PoweredCard());
        Assert.Equal(new GpuTune { PowerPercent = 70, MaxClockMHz = 2850, MemoryOffsetMHz = 2000 }, steps[0]);
        Assert.Equal(ScoreSearchEnd.Proven, quiet.End);
        Assert.True(steps.Count < without.Count, $"{steps.Count} steps against {without.Count}");

        // Efficient goes no further than its own ceiling, and a point the PC stopped at isn't started from.
        var (_, efficient, _) = Search(Start(TuningGoal.Efficient, seed: proven), new PoweredCard());
        Assert.Equal(1000, efficient[0].MemoryOffsetMHz);
        var (_, avoided, _) = Search(Start(TuningGoal.Quiet, seed: proven, avoid: new GpuTune { MemoryOffsetMHz = 1500 }), new PoweredCard());
        Assert.Equal(0, avoided[0].MemoryOffsetMHz);
        Assert.DoesNotContain(avoided, t => t.MemoryOffsetMHz >= 1500);
    }

    [Fact]
    public void AnUndervoltThatCantReachTheTarget_SaysHowCloseItGot()
    {
        // Memory that gives little: at 90 % power this card stays under 400,000.
        var card = new PoweredCard(MemoryGain: 0.03);
        var (state, steps, _) = Search(Start(TuningGoal.Quiet), card);
        Assert.Equal(ScoreSearchEnd.ProvenBelowTarget, state.End);
        Assert.Equal(90, state.Result.PowerPercent);
        Assert.StartsWith("At 90 % power your card gets close, not there:", state.Outcome);
        Assert.Contains("under 400,000", state.Outcome);
        Assert.False(ScoreSearch.CanStepUp(state)); // it's the most this preset may use
        Assert.DoesNotContain(steps, t => t.PowerPercent > 90);
    }

    [Fact]
    public void ALongTestThatFails_GivesOffsetBack_AndMeasuresTheScoreAgainBeforeTheNextOne()
    {
        // The offsets the climb ends at pass their short checks and fail the long test.
        var (first, _, _) = Search(Start(TuningGoal.Quiet), new PoweredCard());
        var (state, _, longTests) = Search(Start(TuningGoal.Quiet), new PoweredCard(ProveLimit: first.Result.CoreOffsetMHz - 15));
        Assert.Equal(ScoreSearchEnd.Proven, state.End);
        Assert.Equal(first.Result.CoreOffsetMHz - 15, state.Result.CoreOffsetMHz);
        Assert.Equal(1, state.ProveTries);
        Assert.Equal(2, longTests);
        Assert.All(state.FinalScores, s => Assert.True(s >= 400_000)); // still the target, with a little more power if it took that
        Assert.True(state.Result.PowerPercent >= first.Result.PowerPercent);
    }

    [Fact]
    public void AnUndervoltThatNeverHoldsALongTest_EndsWithTheProvenSettingsYouHad()
    {
        var had = new GpuTune { MemoryOffsetMHz = 750 };
        var (state, _, longTests) = Search(Start(TuningGoal.Quiet, start: had, startProven: true), new PoweredCard(ProveLimit: -1));
        Assert.Equal(ScoreSearchEnd.Unstable, state.End);
        Assert.Equal(had, state.Result);
        Assert.Equal(ScoreSearch.MaxProveTries, longTests);
        Assert.Contains("which is proven on your card", state.Outcome);
    }

    [Fact]
    public void ANewPowerLimitThatFailsItsCheck_StepsTheOffsetsBack_AndEndsAfterAFewTries()
    {
        var state = Start(TuningGoal.Quiet, seed: new GpuTune { MemoryOffsetMHz = 2000 });
        var card = new PoweredCard();
        state = ScoreSearch.Next(state, new ScoreSearchStep { Watts = 590 }, Rtx5090);
        state = ScoreSearch.Next(state, new ScoreSearchStep { Runs = [card.Run(GpuTune.Stock), card.Run(GpuTune.Stock), card.Run(GpuTune.Stock)] }, Rtx5090);
        Assert.True(state.RaisingPower);
        var failed = new ScoreSearchStep { Passed = false, Problem = "a calculation came out wrong" };
        state = ScoreSearch.Next(state, failed, Rtx5090);
        Assert.Equal(1750, state.Testing.MemoryOffsetMHz);
        Assert.Equal(70, state.Testing.PowerPercent);
        for (int i = 0; i < 3 && state.Phase != ScoreSearchPhase.Done; i++)
        {
            state = ScoreSearch.Next(state, failed, Rtx5090);
        }

        Assert.Equal(ScoreSearchEnd.Unstable, state.End); // nothing held at this limit, so nothing is kept
        Assert.True(state.Result.IsStock);
        Assert.Contains("kept failing its check at 70 % power", state.Outcome);
    }

    [Fact]
    public void Performance_GoesPastTheTarget_AndTestsAStepUnderTheEdge()
    {
        var card = new PoweredCard(CoreLimit: 240);
        var (state, steps, _) = Search(Start(TuningGoal.Performance), card);
        Assert.Equal(ScoreSearchEnd.Proven, state.End);
        Assert.Equal(270, steps.Max(t => t.CoreOffsetMHz)); // the step that failed
        Assert.Equal(210, state.Result.CoreOffsetMHz); // 240 passed a 20-second check only just: the long test starts under it
        Assert.True(state.Topped);

        // It works without a target, and says so when the most the card holds is under one.
        var (free, _, _) = Search(Start(TuningGoal.Performance, target: 0), card);
        Assert.Equal(ScoreSearchEnd.Proven, free.End);
        Assert.Equal(state.Result, free.Result);
        var (under, _, _) = Search(Start(TuningGoal.Performance, target: 500_000), card);
        Assert.Equal(ScoreSearchEnd.ProvenBelowTarget, under.End);
        Assert.Contains("as far as your card goes", under.Outcome);
    }

    [Fact]
    public void Performance_UsesTheHighestPowerLimit_AndBalancedOnlyWhenItHasTo()
    {
        var limits = Rtx5090 with { PowerMaxPercent = 111 };
        var performance = Start(TuningGoal.Performance, limits: limits);
        Assert.Equal(111, performance.PowerStart);
        var (state, steps, _) = Search(performance, new PoweredCard(), limits);
        Assert.All(steps, t => Assert.Equal(111, t.PowerPercent));
        Assert.Equal(111, state.Result.PowerPercent);

        var (balanced, _, _) = Search(Start(TuningGoal.Balanced, limits: limits), new PoweredCard(), limits);
        Assert.Equal(100, balanced.Result.PowerPercent);
        var (pressed, _, _) = Search(Start(TuningGoal.Balanced, target: 420_000, limits: limits), new PoweredCard(CoreLimit: 60), limits);
        Assert.True(pressed.Result.PowerPercent > 100, pressed.Result.Describe()); // the offsets were spent, so the limit went up
    }

    [Fact]
    public void AnUndervoltAtATargetTheCardAlreadyScores_IsJustLessPower()
    {
        var (state, _, _) = Search(Start(TuningGoal.Efficient, target: 372_000), new PoweredCard());
        Assert.Equal(ScoreSearchEnd.Proven, state.End);
        Assert.Equal(85, state.Result.PowerPercent);
        Assert.True(state.FinalScores.Min() >= 372_000);
        var (balanced, steps, _) = Search(Start(TuningGoal.Balanced, target: 365_000), new PoweredCard());
        Assert.Equal(ScoreSearchEnd.AlreadyThere, balanced.End); // the smallest overclock is none
        Assert.Empty(steps);
    }

    [Fact]
    public void ACardWhosePowerLimitCantBeLowered_HasNoUndervoltPresets()
    {
        var locked = Rtx5090 with { CanSetPower = false };
        Assert.NotNull(TuningGoals.Unavailable(TuningGoal.Quiet, locked));
        Assert.NotNull(TuningGoals.Unavailable(TuningGoal.Efficient, locked));
        Assert.Null(TuningGoals.Unavailable(TuningGoal.Balanced, locked));
        Assert.Null(TuningGoals.Unavailable(TuningGoal.Quiet, Rtx5090));
        Assert.NotNull(TuningGoals.Unavailable(TuningGoal.Performance, locked with { CanOffsetCore = false, CanOffsetMemory = false }));
        Assert.Equal(100, TuningGoals.Plan(TuningGoal.Performance, Card5090, locked).PowerStart);
    }

    [Theory]
    [InlineData(Card5090, 210, 2000, 150, 1000)]
    [InlineData("NVIDIA GeForce RTX 4070 Ti SUPER", 150, 1250, 90, 1000)]
    [InlineData("NVIDIA GeForce GT 1030", 150, 1500, 90, 750)] // a card Coreloom doesn't know gets careful ceilings
    public void HowFarAnUndervoltGoes_FollowsWhatTheCardIsKnownToHold(string card, int quietCore, int quietMemory, int efficientCore, int efficientMemory)
    {
        var quiet = TuningGoals.Plan(TuningGoal.Quiet, card, Rtx5090);
        var efficient = TuningGoals.Plan(TuningGoal.Efficient, card, Rtx5090);
        Assert.Equal((quietCore, quietMemory), (quiet.CoreCeiling, quiet.MemoryCeiling));
        Assert.Equal((efficientCore, efficientMemory), (efficient.CoreCeiling, efficient.MemoryCeiling));
        Assert.Equal((70, 90, 85, 95), (quiet.PowerStart, quiet.PowerCeiling, efficient.PowerStart, efficient.PowerCeiling));
        var narrow = TuningGoals.Plan(TuningGoal.Quiet, card, Rtx5090 with { PowerMinPercent = 80 });
        Assert.Equal(80, narrow.PowerStart); // the card's firmware doesn't go lower
    }

    // ---- What was already proven ------------------------------------------------------------------------------------

    [Fact]
    public void WhatAnEarlierVersionProved_BecomesThePresetsResults()
    {
        // Jerry's settings from 2.0.1: the score target proven at +750 MHz memory, his Performance overclock proven too.
        const string json = """
            { "tuning": { "revision": 2, "targetScore": 400000, "testMinutes": 30, "card": "NVIDIA GeForce RTX 5090",
              "applied": { "memoryOffsetMHz": 750, "powerPercent": 100 }, "appliedName": "Score target",
              "proven": [
                { "tune": { "memoryOffsetMHz": 750, "powerPercent": 100 }, "card": "NVIDIA GeForce RTX 5090", "at": "2026-12-29T17:50:00Z", "minutes": 30, "scores": [ 404100, 403476, 405759 ], "target": 400000 },
                { "tune": { "coreOffsetMHz": 300, "memoryOffsetMHz": 2000, "powerPercent": 100 }, "card": "NVIDIA GeForce RTX 5090", "at": "2026-12-28T17:50:00Z", "minutes": 30, "scores": [ 418000, 417500, 418200 ], "target": 0 } ] } }
            """;
        var t = SettingsStore.Deserialize(json).Tuning;
        var balanced = t.FoundFor(TuningGoal.Balanced, Card5090)!;
        Assert.Equal(new GpuTune { MemoryOffsetMHz = 750 }, balanced.Tune);
        Assert.Equal(403_476, balanced.Score);
        Assert.Equal(400_000, balanced.Target);
        Assert.Equal(30, balanced.Minutes);
        Assert.Equal(0, balanced.Watts); // not measured then
        Assert.True(balanced.Reaches(400_000));
        Assert.False(balanced.Reaches(410_000));
        Assert.Equal("Balanced overclock", t.AppliedName);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 }, t.FoundFor(TuningGoal.Performance, Card5090)!.Tune);
        Assert.Null(t.FoundFor(TuningGoal.Quiet, Card5090));
        Assert.Null(t.FoundFor(TuningGoal.Balanced, "NVIDIA GeForce RTX 4090"));

        // Reading it again changes nothing, and a preset that has found something keeps it.
        t.KeepFound(new FoundTuning { Goal = TuningGoal.Balanced, Card = Card5090, Tune = new GpuTune { MemoryOffsetMHz = 1000 }, Target = 405_000, Score = 406_000 });
        var again = SettingsStore.Deserialize(SettingsStore.Serialize(new AppSettings { Tuning = t })).Tuning;
        Assert.Equal(2, again.Found.Count);
        Assert.Equal(1000, again.FoundFor(TuningGoal.Balanced, Card5090)!.Tune.MemoryOffsetMHz);
        Assert.Equal(300, again.FoundFor(TuningGoal.Performance, Card5090)!.Tune.CoreOffsetMHz);
    }

    [Fact]
    public void AProvenOverclockUnderTheTarget_IsntPerformance()
    {
        var settings = new AppSettings();
        settings.Tuning.TargetScore = 420_000;
        settings.Tuning.AddProof(new ProvenTuning { Tune = new GpuTune { CoreOffsetMHz = 100 }, Card = Card5090, At = Dec29, Minutes = 60, Scores = [390_000, 391_000, 392_000] });
        var read = SettingsStore.Deserialize(SettingsStore.Serialize(settings)).Tuning;
        Assert.Empty(read.Found);
        Assert.NotNull(read.ProofOf(new GpuTune { CoreOffsetMHz = 100 }, Card5090));
    }

    [Fact]
    public void AProof_StaysWhileAPresetUsesIt()
    {
        var t = new TuningSettings();
        var kept = new GpuTune { CoreOffsetMHz = 15, PowerPercent = 80, MaxClockMHz = 2850 };
        t.AddProof(new ProvenTuning { Tune = kept, Card = Card5090, At = Dec29, Goal = TuningGoal.Quiet, Scores = [401_000], Watts = 480, StockWatts = 590, StockScore = 372_500 });
        t.KeepFound(FoundTuning.From(TuningGoal.Quiet, t.Proven[0], 400_000));
        for (int i = 2; i < 30; i++)
        {
            t.AddProof(new ProvenTuning { Tune = new GpuTune { CoreOffsetMHz = i * 15 }, Card = Card5090, At = Dec29.AddHours(i) });
        }

        Assert.Equal(12, t.Proven.Count);
        Assert.NotNull(t.ProofOf(kept, Card5090));
        var found = t.FoundFor(TuningGoal.Quiet, Card5090)!;
        Assert.Equal((480.0, 590.0, 372_500.0, 401_000.0), (found.Watts, found.StockWatts, found.StockScore, found.Score));
    }

    [Fact]
    public void ASearchFrom201_ReadsAsBalanced_AndItsStabilityTestAsATest()
    {
        const string json = """
            { "tuning": { "revision": 2, "search": { "target": 400000, "phase": "Climb", "testing": { "coreOffsetMHz": 60, "powerPercent": 100 } } } }
            """;
        var search = SettingsStore.Deserialize(json).Tuning.Search!;
        Assert.Equal(TuningGoal.Balanced, search.Goal);
        Assert.False(search.IsTestOnly);
        Assert.StartsWith("The search stopped", ScoreSearch.AfterInterruption(search, pcStopped: false).Outcome);
        Assert.StartsWith("The stability test stopped", ScoreSearch.AfterInterruption(search with { Target = 0 }, pcStopped: false).Outcome);
        Assert.True(ScoreSearch.Prove(new GpuTune { CoreOffsetMHz = 60 }).IsTestOnly);
        Assert.False(Start(TuningGoal.Performance, target: 0).IsTestOnly);

        var (state, _, _) = Search(Start(TuningGoal.Quiet), new PoweredCard());
        var settings = new AppSettings();
        settings.Tuning.LastSearch = state;
        var read = SettingsStore.Deserialize(SettingsStore.Serialize(settings)).Tuning.LastSearch!;
        Assert.Equal((state.Goal, state.LoadWatts, state.BaseWatts, state.Result), (read.Goal, read.LoadWatts, read.BaseWatts, read.Result));
        Assert.Equal(state.Points, read.Points);
    }

    // ---- The boosts that left -------------------------------------------------------------------------------------------

    [Fact]
    public void ThePlanBeforeUltimatePerformance_ComesBack_OnlyWhenCoreloomSwitchedIt()
    {
        var made = Guid.NewGuid();
        var own = Guid.NewGuid();
        PowerPlan Plan(Guid id, string name, bool active = false) => new(id, name, active);
        List<PowerPlan> on = [Plan(PowerPlans.Balanced, "Balanced"), Plan(own, "My plan"), Plan(made, "Ultimate Performance", active: true)];

        Assert.Equal(own, PowerBoosts.PlanToRestore(on, own.ToString(), made.ToString())!.Id);
        Assert.Equal(PowerPlans.Balanced, PowerBoosts.PlanToRestore(on, null, made.ToString())!.Id); // made here, nothing remembered
        Assert.Equal(PowerPlans.Balanced, PowerBoosts.PlanToRestore(on, Guid.NewGuid().ToString(), made.ToString())!.Id); // the old plan is gone
        Assert.Null(PowerBoosts.PlanToRestore(on, null, null)); // the user's own choice
        List<PowerPlan> off = [Plan(own, "My plan", active: true), Plan(made, "Ultimate Performance")];
        Assert.Null(PowerBoosts.PlanToRestore(off, PowerPlans.Balanced.ToString(), made.ToString())); // switched back already
        Assert.Null(PowerBoosts.PlanToRestore([Plan(made, "Ultimate Performance", active: true)], null, made.ToString())); // nothing to go back to
    }

    [Theory]
    [InlineData(10, 5, 5)]
    [InlineData(10, 6, 5)]
    [InlineData(10, 4, 2)]
    [InlineData(10, 3, 2)]
    [InlineData(10, 1, 1)]
    [InlineData(4, 3, 2)]
    [InlineData(4, 4, 4)]
    [InlineData(0, 3, 3)]
    public void AnEvenGrid_FillsEveryRow(int items, int fit, int columns) => Assert.Equal(columns, CardColumns.Even(items, fit));

    [Theory]
    [InlineData(1339, 460, 460)]   // the banner in a wide window: the dial keeps to its room, the values get the rest
    [InlineData(710, 460, 341)]    // a small window: two halves, as before
    [InlineData(1339, double.PositiveInfinity, 655.5)]
    public void ALeadColumn_TakesOnlyWhatItNeeds(double width, double lead, double expected) => Assert.Equal(expected, CardColumns.LeadColumn(width, 28, lead));
}
