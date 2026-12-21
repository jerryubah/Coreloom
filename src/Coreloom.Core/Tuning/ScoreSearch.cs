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

    public double? PeakCelsius { get; init; }
}

/// <summary>A tuning the search measured and its score (the stabilizer looks a stepped-back tuning's score up here).</summary>
public sealed record ScorePoint(GpuTune Tune, double Score);

/// <summary>What a step's tests found: the stress test (warm-up, check or long test) and any benchmark runs after it.</summary>
public sealed record ScoreSearchStep
{
    public bool Passed { get; init; } = true;

    public string? Problem { get; init; }

    /// <summary>The test stopped for a reason that says nothing about the tuning (the card too hot, the card gone).</summary>
    public bool Inconclusive { get; init; }

    public IReadOnlyList<ScoreRun> Runs { get; init; } = [];

    public int HeldClockMHz { get; init; }
}

/// <summary>Where a search is (saved after every step, so a crash in the middle of one is found at the next start).</summary>
public sealed record ScoreSearchState
{
    /// <summary>The score to reach (0 = none: only prove the tuning).</summary>
    public int Target { get; init; }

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
}

/// <summary>
/// Finds the smallest overclock that reaches a score (since 2.0.0), and proves it. The card first warms up for
/// <see cref="WarmUpSeconds"/> and is measured three times at its own settings (with the highest power limit its
/// firmware allows: that only lets the card run its own curve further). Then the core and the memory are raised in
/// turns, <see cref="CoreStep"/> and <see cref="MemoryStep"/> at a time, each step checked with the stress test for
/// <see cref="CheckSeconds"/> and measured with one benchmark run; a step that fails stops that one, and a step that
/// doesn't make the card faster isn't kept (the memory correcting its own errors, or power holding the core back). The
/// first step whose run reaches the target with <see cref="ClimbMargin"/> to spare is measured three times; if all
/// three reach it with <see cref="ConfirmMargin"/>, it gets the long test (<see cref="ProveMinutes"/>), then three runs
/// with the card at its hottest. A long test that fails steps the tuning back one notch and tries again, at most
/// <see cref="MaxProveTries"/> times. The result is the least the card needs for the target, not the most it can take.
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

    /// <summary>A target this far above the card's score isn't tried: overclocks give a few percent.</summary>
    public const double MaxGain = 1.15;

    /// <summary>A core step that adds less compute speed than this is flat.</summary>
    public const double FlatGain = 0.003;

    /// <summary>A memory step whose bandwidth falls under the best by more than this is the memory correcting itself.</summary>
    public const double BandwidthDrop = 0.995;

    /// <param name="startProven"><paramref name="start"/> passed the long test on this card.</param>
    /// <param name="avoid">Where the PC stopped in an earlier search on this card.</param>
    public static ScoreSearchState Start(int target, GpuTuneLimits limits, GpuTune start, int proveMinutes = DefaultProveMinutes, GpuTune? avoid = null, bool startProven = false)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(start);
        var baseTune = limits.CanSetPower && limits.PowerMaxPercent > 100 ? limits.Clamp(new GpuTune { PowerPercent = limits.PowerMaxPercent }) : GpuTune.Stock;
        int coreCeiling = Math.Min(CoreCeiling, Math.Min(limits.CoreMax, GpuTuneLimits.HardCoreMax));
        int memoryCeiling = Math.Min(MemoryCeiling, Math.Min(limits.MemoryMax, GpuTuneLimits.HardMemoryMax));
        return new ScoreSearchState
        {
            Target = Math.Max(0, target),
            Phase = ScoreSearchPhase.WarmUp,
            Start = start,
            StartProven = startProven && !start.IsStock,
            Avoid = avoid is { IsStock: false } a ? a : null,
            Testing = baseTune,
            LastGood = baseTune,
            PreviousGood = baseTune,
            CoreDone = !limits.CanOffsetCore || coreCeiling < CoreStep,
            MemoryDone = !limits.CanOffsetMemory || memoryCeiling < MemoryStep,
            CoreNote = !limits.CanOffsetCore ? "the driver doesn't let Coreloom change the core clock" : null,
            MemoryNote = !limits.CanOffsetMemory ? "the driver doesn't let Coreloom change the memory clock" : null,
            CoreCeiling = Math.Max(0, coreCeiling),
            MemoryCeiling = Math.Max(0, memoryCeiling),
            ProveMinutes = Math.Clamp(proveMinutes, 5, 240),
        };
    }

    /// <summary>The long test and three runs for a tuning already chosen (Run stability test), without a target.</summary>
    public static ScoreSearchState Prove(GpuTune tune, int proveMinutes = DefaultProveMinutes)
    {
        ArgumentNullException.ThrowIfNull(tune);
        return new ScoreSearchState
        {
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

                return s with { Phase = ScoreSearchPhase.Baseline };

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
                    Points = [.. s.Points, new ScorePoint(s.Testing, median)],
                };
                if (lowest >= s.Target * ConfirmMargin)
                {
                    return s.Testing.IsStock
                        ? Done(s, GpuTune.Stock, ScoreSearchEnd.AlreadyThere,
                            $"Your card already scores {Number(median)} at its own settings, above {Number(s.Target)}: it needs no overclock.")
                        : s with { Phase = ScoreSearchPhase.Prove }; // the highest power limit alone reaches it
                }

                if (s.Target > median * MaxGain)
                {
                    return Done(s, s.Start, ScoreSearchEnd.OutOfReach,
                        $"{Number(s.Target)} is {Percent(s.Target / median - 1)} above what your card scores now ({Number(median)}). Overclocking gives a graphics card a few percent, so Coreloom didn't try. Pick a target closer to its score.");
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
                    s = StopRaising(s, $"failed its check at {Offset(s)} ({problem})") with { Testing = s.LastGood };
                    return Climb(s, limits);
                }

                var run = step.Runs[0];
                if (s.RaisingMemory)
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
                            s = s with { CoreDone = true, CoreNote = $"stopped getting faster at {GpuTune.Signed(s.CoreTried)} MHz (power or heat holds it back)", MemoryNext = true };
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
                    Points = [.. s.Points, new ScorePoint(s.Testing, run.Score)],
                };
                if (run.Score >= s.Target * ClimbMargin)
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
                    s = StopRaising(s, $"failed a benchmark run at {Offset(s)} ({problem})") with { LastGood = s.PreviousGood, Testing = s.PreviousGood };
                    return Climb(s, limits);
                }

                double median = Median(step.Runs);
                s = s with { LastGoodScore = median, Points = [.. s.Points, new ScorePoint(s.Testing, median)] };
                if (step.Runs.Min(r => r.Score) >= s.Target * ConfirmMargin)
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
                    return ProveFailed(s, step.Problem ?? "the test failed");
                }

                return s with { Phase = ScoreSearchPhase.Final };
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
                    return ProveFailed(s, $"a benchmark run right after it failed ({problem})");
                }

                var scores = step.Runs.Select(r => r.Score).ToList();
                double low = scores.Min();
                s = s with { FinalScores = scores, LastGoodScore = Median(step.Runs), Points = [.. s.Points, new ScorePoint(s.Testing, Median(step.Runs))] };
                string held = $"{s.ProveMinutes} minutes of load with every answer checked, then {Range(scores)} with the card hot";
                if (s.Target <= 0 || low >= s.Target)
                {
                    return Done(s, s.Testing, ScoreSearchEnd.Proven,
                        s.Target <= 0
                            ? $"Proven: {held}."
                            : $"Proven: {held}, all above {Number(s.Target)}.");
                }

                string stable = $"{s.ProveMinutes} minutes of load with every answer checked";
                return Done(s, s.Testing, ScoreSearchEnd.ProvenBelowTarget, s.ProveTries > 0
                    ? $"{s.Testing.Describe()} is proven stable ({stable}), but with the card hot it scored {Range(scores)}, under {Number(s.Target)}. The step above it failed the long test, so this is the most your card holds through one; it's applied."
                    : s.Topped
                        ? $"{s.Testing.Describe()} is the most Coreloom could raise your card{Why(s)}. It's proven stable ({stable}) and scored {Range(scores)} with the card hot, under {Number(s.Target)}: that's as far as your card goes, so it's applied as is."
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
        return state.End == ScoreSearchEnd.ProvenBelowTarget && !state.Topped && state.ProveTries == 0 && !(state.CoreDone && state.MemoryDone);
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

        string what = state.Target > 0 ? "The search" : "The stability test";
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
            .Where(p => p.Tune.CoreOffsetMHz <= tune.CoreOffsetMHz && p.Tune.MemoryOffsetMHz <= tune.MemoryOffsetMHz && p.Tune.MaxClockMHz == tune.MaxClockMHz)
            .OrderByDescending(p => p.Tune.CoreOffsetMHz + p.Tune.MemoryOffsetMHz / 8.0)
            .ToList();
        return under.Count > 0 ? under[0].Score : null;
    }

    /// <summary>How far through the search is, roughly (0–1), for the progress bar; <paramref name="within"/> is the current step's own progress.</summary>
    public static double Progress(ScoreSearchState state, double within)
    {
        ArgumentNullException.ThrowIfNull(state);
        within = Math.Clamp(within, 0, 1);
        bool proveOnly = state.Target <= 0;
        return state.Phase switch
        {
            ScoreSearchPhase.WarmUp => 0.05 * within,
            ScoreSearchPhase.Baseline => 0.05 + (0.04 * within),
            ScoreSearchPhase.Climb or ScoreSearchPhase.Confirm => 0.09 + (0.21 * Math.Min(1, (state.Steps + within) / 22.0)),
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

                return s with { Testing = tune, RaisingMemory = true, MemoryTried = next, MemoryNext = false };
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

                return s with { Testing = tune, RaisingMemory = false, CoreTried = next, MemoryNext = !s.MemoryDone };
            }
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
                $"Your card didn't get past {Number(s.BaseScore)}{Why(s)}, so it can't reach {Number(s.Target)} with Coreloom's steps. Coreloom put back what you had.");
        }

        // The most the card gave is proven before it's used (it's the best you can get, so it's worth having).
        return s with { Phase = ScoreSearchPhase.Prove, Testing = s.LastGood, Outcome = $"The most Coreloom found was {Number(s.LastGoodScore)} at {s.LastGood.Describe()}, under {Number(s.Target)}: proving it." };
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

    private static ScoreSearchState ProveFailed(ScoreSearchState s, string problem)
    {
        int tries = s.ProveTries + 1;
        string failed = $"{s.Testing.Describe()} failed the long test ({problem})";
        var back = Stabilizer.StepBack(s.Testing, tries - 1);
        bool nothingLeft = s.Testing.CoreOffsetMHz <= 0 && s.Testing.MemoryOffsetMHz <= 0;
        bool provenAbove = s.StartProven && AtOrUnder(back, s.Start); // the proven start holds at least this much
        if (tries >= MaxProveTries || nothingLeft || provenAbove)
        {
            string times = tries > 1 ? $" That's {tries} times." : "";
            return s.StartProven
                ? Done(s with { ProveTries = tries }, s.Start, ScoreSearchEnd.Unstable,
                    $"{failed}.{times} Coreloom put back {s.Start.Describe()}, which is proven on your card.")
                : Done(s with { ProveTries = tries }, GpuTune.Stock, ScoreSearchEnd.Unstable,
                    $"{failed}.{times} Your card doesn't hold an overclock near this through a long test, so Coreloom put it back to stock.");
        }

        return s with { Phase = ScoreSearchPhase.Prove, ProveTries = tries, Testing = back, LastGood = back, Outcome = $"{failed}; testing {back.Describe()} next." };
    }

    private static ScoreSearchState StopRaising(ScoreSearchState s, string why) => s.RaisingMemory
        ? s with { MemoryDone = true, MemoryNote = why }
        : s with { CoreDone = true, CoreNote = why, MemoryNext = true };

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
