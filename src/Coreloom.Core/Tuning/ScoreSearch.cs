using System.Globalization;

namespace Coreloom.Core.Tuning;

public enum ScoreSearchPhase
{
    /// <summary>The card warmed up under load at its own settings, so every score after it is a warm card's.</summary>
    WarmUp,

    /// <summary>Three benchmark runs at the card's own settings (with its highest power limit).</summary>
    Baseline,

    /// <summary>One step up (core or memory), a short check, one benchmark run.</summary>
    Climb,

    /// <summary>Three benchmark runs at the step that reached the target.</summary>
    Confirm,

    /// <summary>The long stability test.</summary>
    Prove,

    /// <summary>Three benchmark runs right after the long test, with the card at its hottest.</summary>
    Final,

    Done,
}

/// <summary>How a search ended.</summary>
public enum ScoreSearchEnd
{
    None,

    /// <summary>Passed the long test and scored the target hot.</summary>
    Proven,

    /// <summary>Passed the long test, but scored under the target hot.</summary>
    ProvenBelowTarget,

    /// <summary>The card already reaches the target at its own settings.</summary>
    AlreadyThere,

    /// <summary>The target is beyond what the card held (or past Coreloom's ceilings).</summary>
    OutOfReach,

    /// <summary>Raising the clocks didn't make the card faster (the driver didn't apply them, or power holds it back).</summary>
    NoEffect,

    /// <summary>The card failed at its own settings, or didn't hold the long test.</summary>
    Unstable,

    /// <summary>Stopped (by you, by Coreloom closing, or because the card got too hot).</summary>
    Stopped,
}

/// <summary>One run of the GPU benchmark (the Benchmarking page's, so its score is the one people compare).</summary>
public sealed record ScoreRun
{
    public bool Passed { get; init; } = true;

    public string? Problem { get; init; }

    /// <summary>The run couldn't be made for a reason that says nothing about the tuning (the card not found, stopped).</summary>
    public bool Inconclusive { get; init; }

    public double Score { get; init; }

    /// <summary>The Compute test's rate (GFLOPS): the core clock's effect.</summary>
    public double ComputeRate { get; init; }

    /// <summary>The Memory bandwidth test's rate (GB/s): the memory clock's effect.</summary>
    public double BandwidthRate { get; init; }

    public int HeldClockMHz { get; init; }

    /// <summary>The highest clock during the run (0 when not read): an undervolt is capped at the card's own (since 2.0.2).</summary>
    public int PeakClockMHz { get; init; }

    public double? PeakCelsius { get; init; }

    /// <summary>The card's average power during the run (null when not read; since 2.0.2).</summary>
    public double? Watts { get; init; }
}

/// <summary>A tuning the search measured and its score (the stabilizer looks a stepped-back tuning's score up here).</summary>
public sealed record ScorePoint(GpuTune Tune, double Score, double? Watts = null);

/// <summary>What a step's tests found: the stress test (warm-up, check or long test) and any benchmark runs after it.</summary>
public sealed record ScoreSearchStep
{
    public bool Passed { get; init; } = true;

    public string? Problem { get; init; }

    /// <summary>The test stopped for a reason that says nothing about the tuning (the card too hot, the card gone).</summary>
    public bool Inconclusive { get; init; }

    public IReadOnlyList<ScoreRun> Runs { get; init; } = [];

    public int HeldClockMHz { get; init; }

    /// <summary>The card's average power under the stress test (null when not read; since 2.0.2).</summary>
    public double? Watts { get; init; }
}

/// <summary>Where a search is (saved after every step, so a crash in the middle of one is found at the next start).</summary>
public sealed record ScoreSearchState
{
    /// <summary>The score to reach (0 = none: only prove the tuning).</summary>
    public int Target { get; init; }

    /// <summary>Which preset the search is for (since 2.0.2; before, every search was what Balanced is now).</summary>
    public TuningGoal Goal { get; init; } = TuningGoal.Balanced;

    /// <summary>The power limit an undervolt starts at, and the most the search may use (percent of the card's default).</summary>
    public int PowerStart { get; init; } = 100;

    public int PowerCeiling { get; init; } = 100;

    /// <summary>An undervolt: the clock is capped at the highest one the card used at its own settings.</summary>
    public bool CapsClock { get; init; }

    /// <summary>Offsets already proven on this card, to start from instead of zero.</summary>
    public GpuTune? Seed { get; init; }

    /// <summary>The card's average power under full load at its own settings (0 = not read).</summary>
    public double BaseWatts { get; init; }

    /// <summary>The highest clock the card used at its own settings.</summary>
    public int BasePeakClock { get; init; }

    /// <summary>The average power during the long test (0 = not read).</summary>
    public double LoadWatts { get; init; }

    /// <summary>The step under test changes the power limit (a new power budget with the offsets kept) rather than a clock.</summary>
    public bool RaisingPower { get; init; }

    /// <summary>Power steps in a row that failed their check.</summary>
    public int PowerTries { get; init; }

    /// <summary>The core stopped because power held it back, not because it failed: more power opens it again.</summary>
    public bool CoreHeld { get; init; }

    /// <summary>The core or the memory failed a check, so the last step that passed is close to the card's edge.</summary>
    public bool CoreFailed { get; init; }

    public bool MemoryFailed { get; init; }

    public ScoreSearchPhase Phase { get; init; }

    /// <summary>What was applied before the search (put back when it's stopped).</summary>
    public GpuTune Start { get; init; } = GpuTune.Stock;

    /// <summary><see cref="Start"/> passed the long test on this card: a search that fails puts it back rather than stock.</summary>
    public bool StartProven { get; init; }

    /// <summary>Where the PC stopped in an earlier search: a step at or above it in both clocks isn't tried.</summary>
    public GpuTune? Avoid { get; init; }

    public GpuTune Testing { get; init; } = GpuTune.Stock;

    /// <summary>The last step kept: it passed its check, and made the card faster.</summary>
    public GpuTune LastGood { get; init; } = GpuTune.Stock;

    /// <summary>The step kept before <see cref="LastGood"/>.</summary>
    public GpuTune PreviousGood { get; init; } = GpuTune.Stock;

    public double LastGoodScore { get; init; }

    /// <summary>The card's score at the start (median of three warm runs).</summary>
    public double BaseScore { get; init; }

    public double BaseCompute { get; init; }

    public double LastCompute { get; init; }

    public double BestBandwidth { get; init; }

    public double LastBandwidth { get; init; }

    /// <summary>The step under test raises the memory (else the core).</summary>
    public bool RaisingMemory { get; init; }

    /// <summary>The next climb step raises the memory (they take turns, so neither goes far from stock).</summary>
    public bool MemoryNext { get; init; }

    /// <summary>The highest offsets tried so far (a step that didn't add speed isn't kept, but isn't tried again).</summary>
    public int CoreTried { get; init; }

    public int MemoryTried { get; init; }

    public int FlatCoreSteps { get; init; }

    public int FlatMemorySteps { get; init; }

    public bool CoreDone { get; init; }

    public bool MemoryDone { get; init; }

    /// <summary>Why each stopped ("failed its check at +270 MHz", "stopped getting faster at +1,750 MHz").</summary>
    public string? CoreNote { get; init; }

    public string? MemoryNote { get; init; }

    public int CoreCeiling { get; init; } = ScoreSearch.CoreCeiling;

    public int MemoryCeiling { get; init; } = ScoreSearch.MemoryCeiling;

    public int Steps { get; init; }

    public int ProveMinutes { get; init; } = ScoreSearch.DefaultProveMinutes;

    public int ProveTries { get; init; }

    /// <summary>The climb had nothing left to raise: the tuning under the long test is the most the search found, not one that reached the target.</summary>
    public bool Topped { get; init; }

    public List<ScorePoint> Points { get; init; } = [];

    /// <summary>The three runs after the long test.</summary>
    public List<double> FinalScores { get; init; } = [];

    public ScoreSearchEnd End { get; init; }

    public string? Outcome { get; init; }

    /// <summary>The tuning the search ended with (or would end with now).</summary>
    public GpuTune Result => Phase == ScoreSearchPhase.Done ? Testing : LastGood;

    public bool IsUndervolt => TuningGoals.IsUndervolt(Goal);

    /// <summary>Only the long test of settings already chosen (2.0.0 and 2.0.1 saved those without a goal and without a target).</summary>
    public bool IsTestOnly => Goal == TuningGoal.None || (Goal == TuningGoal.Balanced && Target <= 0);
}

/// <summary>
/// Finds settings that reach a score (since 2.0.0), and proves them. The card first warms up for
/// <see cref="WarmUpSeconds"/> and is measured three times at its own settings. Then the core and the memory are raised
/// in turns, <see cref="CoreStep"/> and <see cref="MemoryStep"/> at a time, each step checked with the stress test for
/// <see cref="CheckSeconds"/> and measured with one benchmark run; a step that fails stops that one, and a step that
/// doesn't make the card faster isn't kept (the memory correcting its own errors, or power holding the core back). The
/// first step whose run reaches the target with <see cref="ClimbMargin"/> to spare is measured three times; if all
/// three reach it with <see cref="ConfirmMargin"/>, it gets the long test (<see cref="ProveMinutes"/>), then three runs
/// with the card at its hottest. A long test that fails steps the tuning back one notch and tries again, at most
/// <see cref="MaxProveTries"/> times.
///
/// Since 2.0.2 the search has a goal (<see cref="TuningGoal"/>). Balanced is the above: the least overclock the target
/// needs. The undervolts climb at a lower power limit, and get <see cref="TuningGoals.PowerStep"/> more of it only when
/// the offsets have nothing left to give, so what reaches the target is the least power that does. Performance doesn't
/// stop at the target: it goes on to the most the card holds.
/// </summary>
public static class ScoreSearch
{
    public const int WarmUpSeconds = 90;
    public const int CheckSeconds = 20;
    public const int CoreStep = 30;
    public const int MemoryStep = 250;

    /// <summary>Coreloom doesn't go past these looking for a score.</summary>
    public const int CoreCeiling = 300;

    public const int MemoryCeiling = 2000;

    public const int DefaultProveMinutes = 60;

    public static IReadOnlyList<int> ProveMinutes { get; } = [30, 60, 120];

    public const int MaxProveTries = 3;

    /// <summary>A single run has to beat the target by this much before the step is confirmed.</summary>
    public const double ClimbMargin = 1.01;

    /// <summary>Each of the three confirming runs has to beat the target by this much (a card that has run an hour scores a little lower).</summary>
    public const double ConfirmMargin = 1.005;

    /// <summary>
    /// The same two for an undervolt: at a lower power limit a card that has run an hour loses a little more (a hotter
    /// chip leaks more, which leaves less of the limit for its clocks).
    /// </summary>
    public const double UndervoltClimbMargin = 1.0125;

    public const double UndervoltConfirmMargin = 1.0075;

    /// <summary>A power step that keeps failing its check, with the offsets stepped back each time, ends the climb after this many.</summary>
    public const int MaxPowerTries = 3;

    /// <summary>A target this far above the card's score isn't tried: overclocks give a few percent.</summary>
    public const double MaxGain = 1.15;

    /// <summary>A core step that adds less compute speed than this is flat.</summary>
    public const double FlatGain = 0.003;

    /// <summary>A memory step whose bandwidth falls under the best by more than this is the memory correcting itself.</summary>
    public const double BandwidthDrop = 0.995;

    /// <summary>2.0.0's search: the smallest overclock that reaches the target.</summary>
    /// <param name="startProven"><paramref name="start"/> passed the long test on this card.</param>
    /// <param name="avoid">Where the PC stopped in an earlier search on this card.</param>
    public static ScoreSearchState Start(int target, GpuTuneLimits limits, GpuTune start, int proveMinutes = DefaultProveMinutes, GpuTune? avoid = null, bool startProven = false) =>
        Start(TuningGoals.Plan(TuningGoal.Balanced, null, limits), target, limits, start, proveMinutes, avoid, startProven);

    /// <param name="plan">What to search for, and how far to go on this card.</param>
    /// <param name="target">The score to reach.</param>
    /// <param name="startProven"><paramref name="start"/> passed the long test on this card.</param>
    /// <param name="avoid">Where the PC stopped in an earlier search on this card.</param>
    /// <param name="seed">Offsets proven on this card: an undervolt starts from their memory, Performance from both.</param>
    public static ScoreSearchState Start(TuningGoalPlan plan, int target, GpuTuneLimits limits, GpuTune start, int proveMinutes = DefaultProveMinutes, GpuTune? avoid = null, bool startProven = false, GpuTune? seed = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(start);
        return new ScoreSearchState
        {
            Target = Math.Max(0, target),
            Goal = plan.Goal,
            PowerStart = plan.PowerStart,
            PowerCeiling = plan.PowerCeiling,
            CapsClock = plan.CapsClock,
            Seed = seed is { IsStock: false } ? seed : null,
            Phase = ScoreSearchPhase.WarmUp,
            Start = start,
            StartProven = startProven && !start.IsStock,
            Avoid = avoid is { IsStock: false } a ? a : null,
            CoreDone = !limits.CanOffsetCore || plan.CoreCeiling < CoreStep,
            MemoryDone = !limits.CanOffsetMemory || plan.MemoryCeiling < MemoryStep,
            CoreNote = !limits.CanOffsetCore ? "the driver doesn't let Coreloom change the core clock" : null,
            MemoryNote = !limits.CanOffsetMemory ? "the driver doesn't let Coreloom change the memory clock" : null,
            CoreCeiling = plan.CoreCeiling,
            MemoryCeiling = plan.MemoryCeiling,
            ProveMinutes = Math.Clamp(proveMinutes, 5, 240),
        };
    }

    /// <summary>The long test and three runs for a tuning already chosen (Run stability test), without a target.</summary>
    public static ScoreSearchState Prove(GpuTune tune, int proveMinutes = DefaultProveMinutes)
    {
        ArgumentNullException.ThrowIfNull(tune);
        return new ScoreSearchState
        {
            Goal = TuningGoal.None,
            Phase = ScoreSearchPhase.Prove,
            Start = tune,
            Testing = tune,
            LastGood = tune,
            PreviousGood = tune,
            CoreDone = true,
            MemoryDone = true,
            ProveMinutes = Math.Clamp(proveMinutes, 5, 240),
        };
    }

    /// <summary>The next step after the one <see cref="ScoreSearchState.Phase"/> called for.</summary>
    public static ScoreSearchState Next(ScoreSearchState state, ScoreSearchStep step, GpuTuneLimits limits)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(limits);
        var s = state with { Steps = state.Steps + 1 };
        if (step.Runs.FirstOrDefault(r => r.Inconclusive) is { } unmeasured)
        {
            step = step with { Inconclusive = true, Problem = unmeasured.Problem ?? step.Problem };
        }

        switch (state.Phase)
        {
            case ScoreSearchPhase.WarmUp:
                if (step.Inconclusive)
                {
                    return Done(s, s.Start, ScoreSearchEnd.Stopped, $"The warm-up stopped: {step.Problem ?? "the card couldn't be tested"}. Coreloom didn't change anything.");
                }

                if (!step.Passed)
                {
                    return Done(s, GpuTune.Stock, ScoreSearchEnd.Unstable,
                        $"Your card didn't pass the warm-up at its own settings ({step.Problem ?? "the test failed"}), so Coreloom didn't overclock it. Check its cooling and driver first.");
                }

                return s with { Phase = ScoreSearchPhase.Baseline, BaseWatts = step.Watts is > 0 ? step.Watts.Value : 0 };

            case ScoreSearchPhase.Baseline:
            {
                if (step.Inconclusive)
                {
                    return Done(s, s.Start, ScoreSearchEnd.Stopped, $"The search stopped: {step.Problem ?? "the card couldn't be measured"}. Coreloom put back what you had.");
                }

                if (Failed(step) is { } problem)
                {
                    return Done(s, GpuTune.Stock, ScoreSearchEnd.Unstable,
                        $"The benchmark failed at your card's own settings ({problem}), so Coreloom didn't overclock it.");
                }

                double median = Median(step.Runs);
                double lowest = step.Runs.Min(r => r.Score);
                s = s with
                {
                    BaseScore = median,
                    LastGoodScore = median,
                    BaseCompute = Median(step.Runs, r => r.ComputeRate),
                    LastCompute = Median(step.Runs, r => r.ComputeRate),
                    BestBandwidth = Median(step.Runs, r => r.BandwidthRate),
                    LastBandwidth = Median(step.Runs, r => r.BandwidthRate),
                    BasePeakClock = step.Runs.Max(r => Math.Max(r.PeakClockMHz, r.HeldClockMHz)),
                    Points = [.. s.Points, new ScorePoint(s.Testing, median, Watts(step.Runs))],
                };
                if (s.Goal == TuningGoal.Balanced && lowest >= s.Target * ConfirmMargin)
                {
                    return Done(s, GpuTune.Stock, ScoreSearchEnd.AlreadyThere,
                        $"Your card already scores {Number(median)} at its own settings, above {Number(s.Target)}: it needs no overclock.");
                }

                if (s.Goal != TuningGoal.Performance && s.Target > median * MaxGain)
                {
                    return Done(s, s.Start, ScoreSearchEnd.OutOfReach,
                        $"{Number(s.Target)} is {Percent(s.Target / median - 1)} above what your card scores now ({Number(median)}). Tuning gives a graphics card a few percent, so Coreloom didn't try. Pick a target closer to its score.");
                }

                if (FirstBudget(s, limits) is { } budget)
                {
                    return budget; // an undervolt's lower power limit, or Performance's highest, measured before anything is raised
                }

                if (s.CoreDone && s.MemoryDone)
                {
                    return Done(s, s.Start, ScoreSearchEnd.NoEffect,
                        $"Your card scores {Number(median)}, and the driver doesn't let Coreloom raise its clocks, so it can't reach {Number(s.Target)}.");
                }

                return Climb(s with { Phase = ScoreSearchPhase.Climb }, limits);
            }

            case ScoreSearchPhase.Climb:
            {
                if (step.Inconclusive)
                {
                    return Done(s, s.Start, ScoreSearchEnd.Stopped, $"The search stopped: {step.Problem ?? "the card couldn't be tested"}. Coreloom put back what you had.");
                }

                if (Failed(step) is { } problem)
                {
                    if (s.RaisingPower)
                    {
                        return PowerStepFailed(s, problem, limits);
                    }

                    s = StopRaising(s, $"failed its check at {Offset(s)} ({problem})") with { Testing = s.LastGood };
                    return Climb(s, limits);
                }

                var run = step.Runs[0];
                if (s.RaisingPower)
                {
                    // A new power budget: what each clock gives from here is compared with this run.
                    s = s with
                    {
                        PowerTries = 0,
                        LastCompute = run.ComputeRate,
                        LastBandwidth = run.BandwidthRate,
                        BestBandwidth = Math.Max(s.BestBandwidth, run.BandwidthRate),
                    };
                    if (s.CoreHeld)
                    {
                        s = s with { CoreHeld = false, CoreDone = false, CoreNote = null, FlatCoreSteps = 0, CoreTried = s.Testing.CoreOffsetMHz, MemoryNext = false };
                    }
                }
                else if (s.RaisingMemory)
                {
                    if (run.BandwidthRate < s.BestBandwidth * BandwidthDrop)
                    {
                        // A faster memory clock that moves less data is correcting its own errors: the step before is the most it gives.
                        s = s with { MemoryDone = true, MemoryNote = $"stopped getting faster at {Offset(s)}", Testing = s.LastGood };
                        return NothingWorked(s, run) ?? Climb(s, limits);
                    }

                    if (s.LastBandwidth > 0 && run.BandwidthRate < s.LastBandwidth * (1 + FlatGain))
                    {
                        // No faster than the step before: not kept (a higher clock that gives nothing is only risk).
                        s = s with { FlatMemorySteps = s.FlatMemorySteps + 1, Testing = s.LastGood };
                        if (s.FlatMemorySteps >= 2)
                        {
                            s = s with { MemoryDone = true, MemoryNote = $"stopped getting faster at {GpuTune.Signed(s.MemoryTried)} MHz" };
                        }

                        return NothingWorked(s, run) ?? Climb(s, limits);
                    }

                    s = s with { FlatMemorySteps = 0, LastBandwidth = run.BandwidthRate, BestBandwidth = Math.Max(s.BestBandwidth, run.BandwidthRate) };
                }
                else
                {
                    if (s.LastCompute > 0 && run.ComputeRate < s.LastCompute * (1 + FlatGain))
                    {
                        s = s with { FlatCoreSteps = s.FlatCoreSteps + 1, Testing = s.LastGood };
                        if (s.FlatCoreSteps >= 2)
                        {
                            s = s with { CoreDone = true, CoreHeld = true, CoreNote = $"stopped getting faster at {GpuTune.Signed(s.CoreTried)} MHz (power or heat holds it back)", MemoryNext = true };
                        }

                        return NothingWorked(s, run) ?? Climb(s, limits);
                    }

                    s = s with { FlatCoreSteps = 0, LastCompute = run.ComputeRate };
                }

                s = s with
                {
                    PreviousGood = s.LastGood,
                    LastGood = s.Testing,
                    LastGoodScore = run.Score,
                    Points = [.. s.Points, new ScorePoint(s.Testing, run.Score, run.Watts)],
                };
                if (s.Goal != TuningGoal.Performance && run.Score >= s.Target * (s.IsUndervolt ? UndervoltClimbMargin : ClimbMargin))
                {
                    return s with { Phase = ScoreSearchPhase.Confirm };
                }

                return Climb(s, limits);
            }

            case ScoreSearchPhase.Confirm:
            {
                if (step.Inconclusive)
                {
                    return Done(s, s.Start, ScoreSearchEnd.Stopped, $"The search stopped: {step.Problem ?? "the card couldn't be tested"}. Coreloom put back what you had.");
                }

                if (Failed(step) is { } problem)
                {
                    // The step that reached the target failed when run again: it doesn't count.
                    if (s.RaisingPower)
                    {
                        return PowerStepFailed(s with { LastGood = s.PreviousGood }, problem, limits);
                    }

                    s = StopRaising(s, $"failed a benchmark run at {Offset(s)} ({problem})") with { LastGood = s.PreviousGood, Testing = s.PreviousGood };
                    return Climb(s, limits);
                }

                double median = Median(step.Runs);
                s = s with { LastGoodScore = median, Points = [.. s.Points, new ScorePoint(s.Testing, median, Watts(step.Runs))] };
                if (step.Runs.Min(r => r.Score) >= s.Target * (s.IsUndervolt ? UndervoltConfirmMargin : ConfirmMargin))
                {
                    return s with { Phase = ScoreSearchPhase.Prove };
                }

                return Climb(s, limits); // a lucky run: one more step
            }

            case ScoreSearchPhase.Prove:
            {
                if (step.Inconclusive)
                {
                    // Too hot, or the card couldn't be tested: nothing is proven, and the tuning under test doesn't stay.
                    return Done(s, s.Start, ScoreSearchEnd.Stopped,
                        $"The long test of {s.Testing.Describe()} stopped: {step.Problem ?? "the card couldn't be tested"}. Nothing was proven; Coreloom put back what you had.");
                }

                if (!step.Passed)
                {
                    return ProveFailed(s, step.Problem ?? "the test failed", limits);
                }

                return s with { Phase = ScoreSearchPhase.Final, LoadWatts = step.Watts is > 0 ? step.Watts.Value : 0 };
            }

            case ScoreSearchPhase.Final:
            {
                if (step.Inconclusive)
                {
                    return Done(s, s.Start, ScoreSearchEnd.Stopped,
                        $"{s.Testing.Describe()} passed the long test, but the runs after it couldn't be made ({step.Problem ?? "the card couldn't be measured"}). Nothing was proven; Coreloom put back what you had.");
                }

                if (Failed(step) is { } problem)
                {
                    return ProveFailed(s, $"a benchmark run right after it failed ({problem})", limits);
                }

                var scores = step.Runs.Select(r => r.Score).ToList();
                double low = scores.Min();
                s = s with { FinalScores = scores, LastGoodScore = Median(step.Runs), Points = [.. s.Points, new ScorePoint(s.Testing, Median(step.Runs), Watts(step.Runs))] };
                string held = $"{s.ProveMinutes} minutes of load with every answer checked, then {Range(scores)} with the card hot";
                string power = PowerSentence(s.LoadWatts, s.BaseWatts);
                if (s.Target <= 0 || low >= s.Target)
                {
                    return Done(s, s.Testing, ScoreSearchEnd.Proven,
                        s.Target <= 0
                            ? $"Proven: {held}.{power}"
                            : $"Proven: {held}, all above {Number(s.Target)}.{power}");
                }

                string stable = $"{s.ProveMinutes} minutes of load with every answer checked";
                return Done(s, s.Testing, ScoreSearchEnd.ProvenBelowTarget, s.ProveTries > 0
                    ? $"{s.Testing.Describe()} is proven stable ({stable}), but with the card hot it scored {Range(scores)}, under {Number(s.Target)}. The step above it failed the long test, so this is the most your card holds through one; it's applied."
                    : s.Topped
                        ? s.IsUndervolt
                            ? $"At {s.Testing.PowerPercent} % power your card gets close, not there: {s.Testing.Describe()} is proven stable ({stable}) and scored {Range(scores)} with the card hot, under {Number(s.Target)}{Why(s)}. It's applied as is.{power}"
                            : $"{s.Testing.Describe()} is the most Coreloom could raise your card{Why(s)}. It's proven stable ({stable}) and scored {Range(scores)} with the card hot, under {Number(s.Target)}: that's as far as your card goes, so it's applied as is."
                        : $"{s.Testing.Describe()} is proven stable ({stable}), but with the card hot it scored {Range(scores)}, under {Number(s.Target)}. Try one step more, or set a lower target.");
            }

            default:
                return state;
        }
    }

    /// <summary>One step more is worth trying: the search proved a tuning under the target that isn't the most the card holds.</summary>
    public static bool CanStepUp(ScoreSearchState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.End == ScoreSearchEnd.ProvenBelowTarget && !state.Topped && state.ProveTries == 0
            && (!(state.CoreDone && state.MemoryDone) || state.Result.PowerPercent < state.PowerCeiling);
    }

    /// <summary>
    /// From a proven result under the target (applied now): one more step up, then confirm and prove it again. If that
    /// doesn't hold, the proven result is put back.
    /// </summary>
    public static ScoreSearchState StepUp(ScoreSearchState state, GpuTuneLimits limits)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(limits);
        var from = state.Result;
        var s = state with
        {
            Phase = ScoreSearchPhase.Climb,
            Start = from,
            StartProven = !from.IsStock,
            LastGood = from,
            PreviousGood = from,
            Testing = from,
            ProveTries = 0,
            Topped = false,
            FinalScores = [],
            End = ScoreSearchEnd.None,
            Outcome = null,
        };
        return Climb(s, limits);
    }

    /// <summary>
    /// The search was under way when Coreloom stopped. If Windows restarted unexpectedly, the step under test is what the
    /// PC stopped at (it's avoided next time); otherwise Coreloom was closed or ended, which says nothing about the card.
    /// </summary>
    public static ScoreSearchState AfterInterruption(ScoreSearchState state, bool pcStopped)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Phase == ScoreSearchPhase.Done)
        {
            return state;
        }

        string what = state.IsTestOnly ? "The stability test" : "The search";
        if (!pcStopped)
        {
            return Done(state, state.Start, ScoreSearchEnd.Stopped, $"{what} stopped when Coreloom closed, before it finished. Nothing was proven.");
        }

        string at = state.Phase is ScoreSearchPhase.WarmUp or ScoreSearchPhase.Baseline
            ? "at your card's own settings"
            : $"testing {state.Testing.Describe()}";
        string during = state.Phase is ScoreSearchPhase.Prove or ScoreSearchPhase.Final ? "during the long test" : "during the search";
        return Done(state, state.Start, ScoreSearchEnd.Unstable, CrashPoint(state) is null
            ? $"The PC stopped {during}, {at}. Nothing was proven."
            : $"The PC stopped {during}, {at}. Nothing was proven, and the next search won't go that high.");
    }

    /// <summary>The tuning the PC stopped at, for the next search to stay under (null when it says nothing).</summary>
    public static GpuTune? CrashPoint(ScoreSearchState state) =>
        (state.Phase is ScoreSearchPhase.Climb or ScoreSearchPhase.Confirm or ScoreSearchPhase.Prove or ScoreSearchPhase.Final) && !state.Testing.IsStock
            ? state.Testing
            : null;

    /// <summary>The score measured for a tuning (or the closest one under it), from a search's points.</summary>
    public static double? ScoreAt(IEnumerable<ScorePoint> points, GpuTune tune)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(tune);
        var under = points
            .Where(p => p.Tune.CoreOffsetMHz <= tune.CoreOffsetMHz && p.Tune.MemoryOffsetMHz <= tune.MemoryOffsetMHz && p.Tune.MaxClockMHz == tune.MaxClockMHz && p.Tune.PowerPercent <= tune.PowerPercent)
            .OrderByDescending(p => p.Tune.CoreOffsetMHz + p.Tune.MemoryOffsetMHz / 8.0)
            .ToList();
        return under.Count > 0 ? under[0].Score : null;
    }

    /// <summary>How far through the search is, roughly (0–1), for the progress bar; <paramref name="within"/> is the current step's own progress.</summary>
    public static double Progress(ScoreSearchState state, double within)
    {
        ArgumentNullException.ThrowIfNull(state);
        within = Math.Clamp(within, 0, 1);
        bool proveOnly = state.IsTestOnly;
        return state.Phase switch
        {
            ScoreSearchPhase.WarmUp => 0.05 * within,
            ScoreSearchPhase.Baseline => 0.05 + (0.04 * within),
            ScoreSearchPhase.Climb or ScoreSearchPhase.Confirm => 0.09 + (0.21 * Math.Min(1, (state.Steps + within) / (state.Goal == TuningGoal.Balanced ? 22.0 : 28.0))),
            ScoreSearchPhase.Prove => (proveOnly ? 0 : 0.3) + ((proveOnly ? 0.94 : 0.65) * within),
            ScoreSearchPhase.Final => 0.95 + (0.05 * within),
            _ => 1,
        };
    }

    // ---- Steps ----------------------------------------------------------------------------------------------------

    /// <summary>The next climb step from <see cref="ScoreSearchState.LastGood"/> (core and memory in turns), or the end of the climb.</summary>
    private static ScoreSearchState Climb(ScoreSearchState s, GpuTuneLimits limits)
    {
        for (int tries = 0; tries < 2; tries++)
        {
            bool memory = (s.MemoryNext && !s.MemoryDone) || s.CoreDone;
            if (memory && s.MemoryDone)
            {
                break;
            }

            if (memory)
            {
                int next = Math.Max(s.LastGood.MemoryOffsetMHz, s.MemoryTried) + MemoryStep;
                if (next > s.MemoryCeiling)
                {
                    s = s with { MemoryDone = true, MemoryNote = s.MemoryNote ?? $"reached {GpuTune.Signed(s.MemoryCeiling)} MHz, as far as Coreloom goes", MemoryNext = false };
                    continue;
                }

                var tune = limits.Clamp(s.LastGood with { MemoryOffsetMHz = next });
                if (Avoided(s, tune))
                {
                    s = s with { MemoryDone = true, MemoryNote = $"stopped under {GpuTune.Signed(next)} MHz, where the PC stopped in an earlier search", MemoryNext = false };
                    continue;
                }

                return s with { Testing = tune, RaisingMemory = true, RaisingPower = false, MemoryTried = next, MemoryNext = false };
            }
            else
            {
                int next = Math.Max(s.LastGood.CoreOffsetMHz, s.CoreTried) + CoreStep;
                if (next > s.CoreCeiling)
                {
                    s = s with { CoreDone = true, CoreNote = s.CoreNote ?? $"reached {GpuTune.Signed(s.CoreCeiling)} MHz, as far as Coreloom goes", MemoryNext = true };
                    continue;
                }

                var tune = limits.Clamp(s.LastGood with { CoreOffsetMHz = next });
                if (Avoided(s, tune))
                {
                    s = s with { CoreDone = true, CoreNote = $"stopped under {GpuTune.Signed(next)} MHz, where the PC stopped in an earlier search", MemoryNext = true };
                    continue;
                }

                return s with { Testing = tune, RaisingMemory = false, RaisingPower = false, CoreTried = next, MemoryNext = !s.MemoryDone };
            }
        }

        if (MorePower(s, limits) is { } raised)
        {
            return raised;
        }

        // Nothing left to raise: the target is out of reach.
        s = s with { Topped = true };
        if (s.StartProven && s.LastGood == s.Start)
        {
            // One step more (from a proven result) didn't hold: the proven result stays.
            return Done(s, s.Start, ScoreSearchEnd.ProvenBelowTarget,
                $"One step more didn't work{Why(s)}, so {s.Start.Describe()} stays: it's proven, and the most your card holds with Coreloom's steps.");
        }

        bool nothingKept = s.Points.Count <= 1;
        if (nothingKept)
        {
            return Done(s, s.Start, ScoreSearchEnd.OutOfReach,
                $"Your card didn't get past {Number(s.BaseScore)}{Why(s)}{(s.Target > 0 ? $", so it can't reach {Number(s.Target)} with Coreloom's steps" : "")}. Coreloom put back what you had.");
        }

        if (s.Goal == TuningGoal.Performance)
        {
            // Where a clock failed its check, the step under it is close to the card's edge: the long test starts one step lower.
            var most = s.LastGood with
            {
                CoreOffsetMHz = s.CoreFailed ? Math.Max(0, s.LastGood.CoreOffsetMHz - CoreStep) : s.LastGood.CoreOffsetMHz,
                MemoryOffsetMHz = s.MemoryFailed ? Math.Max(0, s.LastGood.MemoryOffsetMHz - MemoryStep) : s.LastGood.MemoryOffsetMHz,
            };
            return s with
            {
                Phase = ScoreSearchPhase.Prove,
                Testing = most,
                LastGood = most,
                Outcome = $"The most your card gave was {Number(s.LastGoodScore)} at {s.LastGood.Describe()}{Why(s)}: proving {(most == s.LastGood ? "it" : $"{most.Describe()}, one step under its edge")}.",
            };
        }

        // The most the card gave is proven before it's used (it's the best you can get, so it's worth having).
        return s with { Phase = ScoreSearchPhase.Prove, Testing = s.LastGood, Outcome = $"The most Coreloom found was {Number(s.LastGoodScore)} at {s.LastGood.Describe()}, under {Number(s.Target)}: proving it." };
    }

    /// <summary>
    /// The first step after the baseline when the goal has its own power limit: an undervolt's lower one with the clock
    /// capped at the card's own highest, or Performance's highest one; with the offsets already proven on this card.
    /// Null when the search starts from the card's own settings (Balanced).
    /// </summary>
    private static ScoreSearchState? FirstBudget(ScoreSearchState s, GpuTuneLimits limits)
    {
        var tune = GpuTune.Stock;
        if (s.IsUndervolt)
        {
            tune = new GpuTune
            {
                PowerPercent = s.PowerStart,
                MaxClockMHz = s.CapsClock && s.BasePeakClock > 0 ? s.BasePeakClock : 0,
                MemoryOffsetMHz = SeedOffset(s.Seed?.MemoryOffsetMHz, MemoryStep, s.MemoryCeiling),
            };
        }
        else if (s.Goal == TuningGoal.Performance)
        {
            tune = new GpuTune
            {
                PowerPercent = s.PowerStart,
                CoreOffsetMHz = SeedOffset(s.Seed?.CoreOffsetMHz, CoreStep, s.CoreCeiling),
                MemoryOffsetMHz = SeedOffset(s.Seed?.MemoryOffsetMHz, MemoryStep, s.MemoryCeiling),
            };
        }

        tune = limits.Clamp(tune);
        if (Avoided(s, tune))
        {
            tune = tune with { CoreOffsetMHz = 0, MemoryOffsetMHz = 0 };
        }

        return tune.IsStock ? null : s with { Phase = ScoreSearchPhase.Climb, Testing = tune, RaisingPower = true, MemoryNext = false };
    }

    /// <summary>A proven offset in the climb's steps, no higher than the goal goes.</summary>
    private static int SeedOffset(int? proven, int step, int ceiling) => Math.Clamp((proven ?? 0) / step * step, 0, Math.Max(0, ceiling));

    /// <summary>The offsets have nothing left to give at this power limit: a little more of it, where the goal allows.</summary>
    private static ScoreSearchState? MorePower(ScoreSearchState s, GpuTuneLimits limits)
    {
        int next = Math.Min(s.LastGood.PowerPercent + TuningGoals.PowerStep, s.PowerCeiling);
        if (next <= s.LastGood.PowerPercent || s.Target <= 0)
        {
            return null;
        }

        var tune = limits.Clamp(s.LastGood with
        {
            PowerPercent = next,
            MaxClockMHz = s.LastGood.MaxClockMHz > 0 ? s.LastGood.MaxClockMHz + TuningGoals.CapStep : 0,
        });
        return tune.PowerPercent <= s.LastGood.PowerPercent ? null : s with { Phase = ScoreSearchPhase.Climb, Testing = tune, RaisingPower = true, RaisingMemory = false };
    }

    /// <summary>
    /// A new power limit failed its check with the offsets that held at the last one: they go back a step and stay under
    /// it. With no offsets to give back (or too many tries) the climb ends with what held.
    /// </summary>
    private static ScoreSearchState PowerStepFailed(ScoreSearchState s, string problem, GpuTuneLimits limits)
    {
        var t = s.Testing;
        int tries = s.PowerTries + 1;
        if (t.CoreOffsetMHz <= 0 && t.MemoryOffsetMHz <= 0)
        {
            return Done(s, s.Start.IsStock || s.StartProven ? s.Start : GpuTune.Stock, ScoreSearchEnd.Unstable,
                $"Your card didn't pass its check with {t.Describe()} ({problem}), without any clock raised. Coreloom put back {(s.Start.IsStock || !s.StartProven ? "stock" : "what you had")}.");
        }

        if (tries > MaxPowerTries)
        {
            return s.Points.Count > 1
                ? s with { Phase = ScoreSearchPhase.Prove, Topped = true, Testing = s.LastGood, RaisingPower = false, CoreDone = true, MemoryDone = true, Outcome = $"{t.Describe()} kept failing its check ({problem}): proving {s.LastGood.Describe()}, which held." }
                : Done(s, s.Start.IsStock || s.StartProven ? s.Start : GpuTune.Stock, ScoreSearchEnd.Unstable,
                    $"Your card kept failing its check at {t.PowerPercent} % power ({problem}). Coreloom put back {(s.Start.IsStock || !s.StartProven ? "stock" : "what you had")}.");
        }

        var back = t with { CoreOffsetMHz = Math.Max(0, t.CoreOffsetMHz - CoreStep), MemoryOffsetMHz = Math.Max(0, t.MemoryOffsetMHz - MemoryStep) };
        return s with
        {
            Phase = ScoreSearchPhase.Climb,
            Testing = limits.Clamp(back),
            RaisingPower = true,
            PowerTries = tries,
            CoreCeiling = back.CoreOffsetMHz,
            MemoryCeiling = back.MemoryOffsetMHz,
            CoreDone = true,
            MemoryDone = true,
            CoreHeld = false,
            CoreNote = back.CoreOffsetMHz < t.CoreOffsetMHz ? $"failed a check at {GpuTune.Signed(t.CoreOffsetMHz)} MHz" : s.CoreNote,
            MemoryNote = back.MemoryOffsetMHz < t.MemoryOffsetMHz ? $"failed a check at {GpuTune.Signed(t.MemoryOffsetMHz)} MHz" : s.MemoryNote,
        };
    }

    /// <summary>" It draws 452 W under full load, 146 W less than at stock." (empty when the power wasn't read).</summary>
    private static string PowerSentence(double watts, double stock)
    {
        if (watts <= 0)
        {
            return "";
        }

        double less = stock - watts;
        return stock <= 0 || Math.Abs(less) < 5
            ? $" It draws {Whole(watts)} W under full load."
            : $" It draws {Whole(watts)} W under full load, {Whole(Math.Abs(less))} W {(less > 0 ? "less" : "more")} than at stock.";
    }

    private static string Whole(double value) => Math.Round(value).ToString("N0", CultureInfo.InvariantCulture);

    private static double? Watts(IReadOnlyList<ScoreRun> runs)
    {
        var read = runs.Where(r => r.Watts is > 0).Select(r => r.Watts!.Value).ToList();
        return read.Count > 0 ? read.Average() : null;
    }

    /// <summary>" (the core failed its check at +270 MHz; the memory stopped getting faster at +1,750 MHz)"</summary>
    private static string Why(ScoreSearchState s)
    {
        var notes = new List<string>();
        if (s.CoreNote is { } c)
        {
            notes.Add($"the core {c}");
        }

        if (s.MemoryNote is { } m)
        {
            notes.Add($"the memory {m}");
        }

        return notes.Count > 0 ? $" ({string.Join("; ", notes)})" : "";
    }

    private static bool Avoided(ScoreSearchState s, GpuTune tune) =>
        s.Avoid is { } a && tune.CoreOffsetMHz >= a.CoreOffsetMHz && tune.MemoryOffsetMHz >= a.MemoryOffsetMHz;

    /// <summary><paramref name="tune"/> is no higher than <paramref name="other"/> in either clock.</summary>
    private static bool AtOrUnder(GpuTune tune, GpuTune other) =>
        tune.CoreOffsetMHz <= other.CoreOffsetMHz && tune.MemoryOffsetMHz <= other.MemoryOffsetMHz && tune.PowerPercent <= Math.Max(100, other.PowerPercent);

    /// <summary>Both clocks are done and no step was kept because none made the card faster: the offsets did nothing.</summary>
    private static ScoreSearchState? NothingWorked(ScoreSearchState s, ScoreRun run)
    {
        bool nothingKept = s.Points.Count <= 1;
        if (!(s.CoreDone && s.MemoryDone && nothingKept && s.CoreTried + s.MemoryTried > 0))
        {
            return null;
        }

        var tried = new List<string>();
        if (s.CoreTried > 0)
        {
            tried.Add($"{GpuTune.Signed(s.CoreTried)} MHz core");
        }

        if (s.MemoryTried > 0)
        {
            tried.Add($"{GpuTune.Signed(s.MemoryTried)} MHz memory");
        }

        return Done(s, s.Start, ScoreSearchEnd.NoEffect,
            $"Raising the clocks ({string.Join(" and ", tried)}) didn't make your card any faster: {Number(run.ComputeRate)} GFLOPS and {Number(run.BandwidthRate)} GB/s against {Number(s.BaseCompute)} GFLOPS at its own settings. The driver may not apply offsets on this card, or its power limit holds it back.");
    }

    private static ScoreSearchState ProveFailed(ScoreSearchState s, string problem, GpuTuneLimits limits)
    {
        int tries = s.ProveTries + 1;
        string failed = $"{s.Testing.Describe()} failed the long test ({problem})";
        var back = Stabilizer.StepBack(s.Testing, tries - 1);
        bool nothingLeft = s.Testing.CoreOffsetMHz <= 0 && s.Testing.MemoryOffsetMHz <= 0;
        bool provenAbove = s.StartProven && !s.IsUndervolt && AtOrUnder(back, s.Start); // the proven start holds at least this much
        if (tries >= MaxProveTries || nothingLeft || provenAbove)
        {
            string times = tries > 1 ? $" That's {tries} times." : "";
            return s.StartProven
                ? Done(s with { ProveTries = tries }, s.Start, ScoreSearchEnd.Unstable,
                    $"{failed}.{times} Coreloom put back {s.Start.Describe()}, which is proven on your card.")
                : Done(s with { ProveTries = tries }, GpuTune.Stock, ScoreSearchEnd.Unstable,
                    $"{failed}.{times} Your card doesn't hold an overclock near this through a long test, so Coreloom put it back to stock.");
        }

        if (s.Target > 0 && s.Goal != TuningGoal.Performance && back.PowerPercent < s.PowerCeiling)
        {
            // Less offset may need more power for the same score: it's measured again before the next long test.
            back = limits.Clamp(back);
            return s with
            {
                Phase = ScoreSearchPhase.Climb,
                ProveTries = tries,
                Testing = back,
                LastGood = back,
                PreviousGood = back,
                RaisingPower = true,
                Topped = false,
                CoreCeiling = back.CoreOffsetMHz,
                MemoryCeiling = back.MemoryOffsetMHz,
                CoreDone = true,
                MemoryDone = true,
                CoreHeld = false,
                CoreNote = $"failed the long test at {GpuTune.Signed(s.Testing.CoreOffsetMHz)} MHz",
                Outcome = $"{failed}; measuring {back.Describe()} next.",
            };
        }

        return s with { Phase = ScoreSearchPhase.Prove, ProveTries = tries, Testing = back, LastGood = back, Outcome = $"{failed}; testing {back.Describe()} next." };
    }

    private static ScoreSearchState StopRaising(ScoreSearchState s, string why) => s.RaisingMemory
        ? s with { MemoryDone = true, MemoryFailed = true, MemoryNote = why }
        : s with { CoreDone = true, CoreFailed = true, CoreHeld = false, CoreNote = why, MemoryNext = true };

    private static ScoreSearchState Done(ScoreSearchState s, GpuTune result, ScoreSearchEnd end, string outcome) =>
        s with { Phase = ScoreSearchPhase.Done, Testing = result, LastGood = result, End = end, Outcome = outcome };

    private static string? Failed(ScoreSearchStep step)
    {
        if (!step.Passed)
        {
            return step.Problem ?? "the check failed";
        }

        if (step.Runs.Count == 0)
        {
            return "no benchmark run";
        }

        return step.Runs.FirstOrDefault(r => !r.Passed || r.Score <= 0) is { } bad ? bad.Problem ?? "a benchmark run failed" : null;
    }

    private static string Offset(ScoreSearchState s) => s.RaisingMemory
        ? $"{GpuTune.Signed(s.Testing.MemoryOffsetMHz)} MHz memory"
        : $"{GpuTune.Signed(s.Testing.CoreOffsetMHz)} MHz core";

    private static double Median(IReadOnlyList<ScoreRun> runs) => Median(runs, r => r.Score);

    private static double Median(IReadOnlyList<ScoreRun> runs, Func<ScoreRun, double> value)
    {
        var sorted = runs.Select(value).OrderBy(v => v).ToList();
        if (sorted.Count == 0)
        {
            return 0;
        }

        int mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    public static string Number(double value) => Math.Round(value).ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>"401,200–403,900", or one number when they round the same.</summary>
    public static string Range(IReadOnlyCollection<double> scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        if (scores.Count == 0)
        {
            return "";
        }

        string low = Number(scores.Min());
        string high = Number(scores.Max());
        return low == high ? low : $"{low}–{high}";
    }

    private static string Percent(double fraction) => (fraction * 100).ToString("0", CultureInfo.InvariantCulture) + " %";
}
