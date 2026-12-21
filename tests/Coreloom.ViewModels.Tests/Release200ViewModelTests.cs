using Coreloom.Core.Settings;
using Coreloom.Core.Tuning;
using Coreloom.ViewModels.Pages;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Tests;

/// <summary>
/// A simulated RTX 5090 for the 2.0.0 section: compute speed follows the core offset, bandwidth the memory offset up
/// to +1,750 MHz, the stress test fails past <see cref="CoreLimit"/>, the long test past <see cref="ProveLimit"/>.
/// </summary>
internal sealed class SimulatedCard : IGpuTuningService
{
    public GpuTuneLimits Limits { get; set; } = new()
    {
        CanOffsetCore = true, CanOffsetMemory = true, CanSetPower = true, CanCapClock = true,
        CoreMin = -1000, CoreMax = 1000, MemoryMin = -2000, MemoryMax = 6000, PowerMinPercent = 67, PowerMaxPercent = 100, DefaultPowerWatts = 600,
        Fans = 3, FanMinPercent = 30, FanMaxPercent = 100,
    };

    public GpuTune Applied { get; set; } = GpuTune.Stock;

    public int CoreLimit { get; set; } = 330;

    public int ProveLimit { get; set; } = int.MaxValue;

    public double Base { get; set; } = 370_000;

    /// <summary>Long tests wait for this (to stop one in the middle); null runs them at once.</summary>
    public TaskCompletionSource? HoldLongTests { get; set; }

    public List<(GpuTune Tune, int Seconds)> Tests { get; } = [];

    public int Runs { get; private set; }

    public FaultEvent? Restart { get; set; }

    /// <summary>The benchmark throws on this run (1 = the first), as a driver failure would.</summary>
    public int ThrowOnRun { get; set; }

    private bool _hot;

    public GpuTuningStatus Status() => new()
    {
        Available = true,
        Card = "NVIDIA GeForce RTX 5090",
        Limits = Limits,
        Current = Applied,
        Curve = [.. Enumerable.Range(0, 15).Select(i => new VfPoint(700 + (i * 25), 1500 + (int)Math.Round(i * (1350 / 14.0))))],
        Temperature = 64,
        FanPercent = 48,
        CoreClock = 2850 + Applied.CoreOffsetMHz,
        PowerWatts = 571,
        MilliVolts = 1040,
    };

    public Task<(GpuTune Applied, string? Problem)> ApplyAsync(GpuTune tune, CancellationToken cancellationToken = default)
    {
        Applied = Limits.Clamp(tune);
        return Task.FromResult((Applied, (string?)null));
    }

    public void SetFanCurve(IReadOnlyList<FanPoint>? curve)
    {
    }

    public async Task<TuningTestResult> TestAsync(GpuTune tune, int seconds, IProgress<TuningTestProgress>? progress, CancellationToken cancellationToken)
    {
        await ApplyAsync(tune, cancellationToken);
        Tests.Add((Applied, seconds));
        bool longTest = seconds >= 300;
        if (longTest && HoldLongTests is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken);
        }

        _hot = longTest;
        bool passed = Applied.CoreOffsetMHz <= CoreLimit && (!longTest || Applied.CoreOffsetMHz <= ProveLimit);
        return new TuningTestResult(passed, 100, 2850 + Applied.CoreOffsetMHz, passed ? null : longTest ? "the graphics driver reset" : "a calculation came out wrong");
    }

    public Task<ScoreRun> ScoreAsync(GpuTune tune, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Applied = Limits.Clamp(tune);
        Runs++;
        if (Runs == ThrowOnRun)
        {
            throw new InvalidOperationException("Direct3D: the device stopped answering");
        }

        double core = Applied.CoreOffsetMHz;
        double memory = Applied.MemoryOffsetMHz;
        double compute = 1 + (core / 2800 * 0.9);
        double gain = memory <= 1750 ? memory : 1750 - ((memory - 1750) * 2);
        double bandwidth = 1 + (gain / 14000);
        double score = Base * Math.Pow(Math.Pow(compute, 4) * bandwidth, 0.2) * (_hot ? 0.996 : 1);
        return Task.FromResult(new ScoreRun { Score = score, ComputeRate = 105_000 * compute, BandwidthRate = 1790 * bandwidth, HeldClockMHz = 2850 + (int)core });
    }

    public event EventHandler<FaultEvent>? Fault;

    public void Raise(FaultEvent fault) => Fault?.Invoke(this, fault);

    public void Watch(DateTimeOffset since)
    {
    }

    public FaultEvent? UnexpectedRestartSince(DateTimeOffset since) => Restart is { } r && r.At >= since ? r : null;
}

public class Release200ViewModelTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 16, 0, 0, TimeSpan.Zero);

    private sealed class Clock
    {
        public DateTimeOffset Now { get; set; } = Start;
    }

    private static (TuningViewModel Tuning, SimulatedCard Card, SettingsService Settings, Clock Clock) Create(
        Action<SimulatedCard>? setup = null, Action<TuningSettings>? saved = null, SettingsService? settings = null, double? latest = null)
    {
        TuningViewModel.CrashSettle = TimeSpan.Zero;
        settings ??= Fixture.Create().Settings;
        saved?.Invoke(settings.Current.Tuning);
        var card = new SimulatedCard();
        setup?.Invoke(card);
        var clock = new Clock();
        var tuning = new TuningViewModel(settings, card, isMac: false, () => clock.Now, _ => latest);
        tuning.Refresh();
        return (tuning, card, settings, clock);
    }

    private static FaultEvent Crash(DateTimeOffset at, string? module) => new()
    {
        Source = FaultSource.ProgramCrash, At = at, Program = "SOTTR.exe", Module = module, ExceptionCode = 0xC0000005, IsGame = true, Origin = "Application Error 1000",
    };

    private static FaultEvent Reset(DateTimeOffset at, string origin = "Display 4101") => new()
    {
        Source = FaultSource.DriverReset, At = at, Program = "SOTTR.exe", Origin = origin,
    };

    [Fact]
    public async Task FindSettings_ReachesTheTarget_ProvesIt_AndBringsItBackAfterARestart()
    {
        var (tuning, card, settings, _) = Create(latest: 370_000);
        tuning.TargetText = "400,000";
        Assert.Equal(400_000, tuning.TargetScore);
        Assert.Contains("8.1 % above your card's latest score of 370,000", tuning.TargetHint);
        Assert.True(tuning.FindCommand.CanExecute(null));

        await tuning.FindCommand.ExecuteAsync(null);

        var expected = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 };
        Assert.Equal(expected, settings.Current.Tuning.Applied);
        Assert.Equal(expected, card.Applied);
        Assert.Equal("Score target", tuning.AppliedName);
        Assert.True(tuning.IsProven);
        Assert.Equal("Proven", tuning.ProofBadge);
        Assert.Contains("Passed a 60-minute stability test", tuning.ProofText);
        Assert.Contains("Proven", tuning.RunOutcome);
        Assert.False(tuning.CanProve);
        Assert.Null(settings.Current.Tuning.Search);
        Assert.Equal(ScoreSearchEnd.Proven, settings.Current.Tuning.LastSearch!.End);
        Assert.Equal(TuningEventKind.Proven, settings.Current.Tuning.History[0].Kind);
        Assert.Contains(card.Tests, t => t.Seconds == 3600 && t.Tune == expected);
        Assert.NotEmpty(tuning.RunLog);
        Assert.Contains(tuning.RunLog, line => line.Contains("no faster, not kept"));

        // Windows restarts (the card is at stock again): the proven tuning comes back.
        tuning.OnExit();
        var (again, card2, _, _) = Create(settings: settings);
        await again.InitializeAsync();
        Assert.Equal(expected, card2.Applied);
        Assert.True(again.IsProven);
        settings.Dispose();
    }

    [Fact]
    public async Task APreset_IsCheckedFor20Seconds_ButIsntBroughtBackAfterARestartUntilItsProven()
    {
        var (tuning, card, settings, _) = Create();
        var balanced = tuning.Presets.First(p => p.Id == "overclock");
        await balanced.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(balanced.Tune, card.Applied);
        Assert.Equal(20, card.Tests.Single().Seconds);
        Assert.False(tuning.IsProven);
        Assert.Equal("Not proven yet", tuning.ProofBadge);
        Assert.True(tuning.CanProve);
        Assert.Contains("Run the stability test", tuning.Message);

        tuning.OnExit();
        var (again, card2, _, _) = Create(settings: settings);
        await again.InitializeAsync();
        Assert.True(card2.Applied.IsStock);
        Assert.True(settings.Current.Tuning.Applied.IsStock);
        Assert.Contains("wasn't brought back", again.Message);

        // Proven, it comes back.
        await again.Presets.First(p => p.Id == "overclock").ApplyCommand.ExecuteAsync(null);
        await again.ProveCommand.ExecuteAsync(null);
        Assert.True(again.IsProven);
        Assert.True(again.Presets.First(p => p.Id == "overclock").IsProven);
        again.OnExit();
        var (third, card3, _, _) = Create(settings: settings);
        await third.InitializeAsync();
        Assert.Equal(balanced.Tune, card3.Applied);
        settings.Dispose();
    }

    [Fact]
    public async Task TheStabilizer_LeavesJerrysDecember12Crashes_ButStepsBackOneNotchForADriverReset()
    {
        var (tuning, card, settings, clock) = Create();
        await tuning.Presets.First(p => p.Id == "performance").ApplyCommand.ExecuteAsync(null);
        var performance = new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 };
        Assert.Equal(performance, card.Applied);
        var t = clock.Now.AddMinutes(30);

        // Three game crashes with no driver reset (1.9.8 stepped back after the second).
        for (int i = 0; i < 3; i++)
        {
            card.Raise(Crash(t.AddMinutes(i), "dxgi.dll"));
        }

        Assert.Equal(performance, card.Applied);
        Assert.Equal(3, settings.Current.Tuning.History.Count(e => e.Kind == TuningEventKind.NotTheCard));
        Assert.Equal("SOTTR.exe crashed in dxgi.dll, with +300 MHz core · +2,000 MHz memory applied: not the overclock (outside NVIDIA's graphics driver, with no driver reset). Nothing changed.", tuning.LatestEvent!.Text);
        Assert.Equal("Not the overclock", tuning.LatestEvent.Tag);

        // A driver reset: one notch, once for all of its events, and the game crash that went with it adds nothing.
        var reset = t.AddMinutes(10);
        card.Raise(Reset(reset));
        card.Raise(Reset(reset.AddSeconds(2), "nvlddmkm 153"));
        card.Raise(Crash(reset.AddSeconds(5), "SOTTR.exe"));
        Assert.Equal(new GpuTune { CoreOffsetMHz = 285, MemoryOffsetMHz = 2000 }, card.Applied);
        Assert.Equal(1, settings.Current.Tuning.StepsBack);
        Assert.Single(settings.Current.Tuning.History, e => e.Kind == TuningEventKind.StepBack);
        Assert.Equal("Stepped back", tuning.LatestEvent!.Tag);
        Assert.Contains("stepped back one notch to +285 MHz core", tuning.LatestEvent.Text);
        Assert.True(tuning.MessageIsWarning);

        // Another reset later: another notch, the memory with it this time.
        card.Raise(Reset(reset.AddMinutes(20)));
        Assert.Equal(new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1900 }, card.Applied);
        settings.Dispose();
    }

    [Fact]
    public async Task AStepBack_CanBeUndone()
    {
        var (tuning, card, settings, clock) = Create();
        await tuning.Presets.First(p => p.Id == "performance").ApplyCommand.ExecuteAsync(null);
        card.Raise(Reset(clock.Now.AddMinutes(5)));
        Assert.Equal(285, card.Applied.CoreOffsetMHz);
        var step = tuning.History.First(e => e.Kind == TuningEventKind.StepBack);
        Assert.True(step.CanUndo);

        clock.Now = clock.Now.AddMinutes(10);
        step.UndoCommand!.Execute(null);

        Assert.Equal(300, card.Applied.CoreOffsetMHz);
        Assert.Equal(0, settings.Current.Tuning.StepsBack);
        Assert.Equal(TuningEventKind.Undo, settings.Current.Tuning.History[0].Kind);
        Assert.Contains(settings.Current.Tuning.History, e => e.Kind == TuningEventKind.StepBack && e.Undone);
        Assert.DoesNotContain(tuning.History, e => e.CanUndo); // nothing left to undo
        settings.Dispose();
    }

    [Fact]
    public async Task ARestartInTheMiddleOfAGame_StepsAProvenTuningBack_AndItComesBack()
    {
        var proven = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 };
        var (tuning, card, settings, clock) = Create(
            c => c.Restart = new FaultEvent { Source = FaultSource.UnexpectedRestart, At = Start.AddMinutes(-5), StopCode = 0 },
            t =>
            {
                t.Applied = proven;
                t.AppliedName = "Score target";
                t.Card = "NVIDIA GeForce RTX 5090";
                t.AppliedAt = Start.AddHours(-2);
                t.AppliedSinceCleanExit = true;
                t.InGameSince = Start.AddMinutes(-40);
                t.InGameProgram = "SOTTR.exe";
                t.AddProof(new ProvenTuning { Tune = proven, Card = "NVIDIA GeForce RTX 5090", At = Start.AddDays(-1), Minutes = 60, Scores = [401_000, 402_000, 402_500], Target = 400_000 });
            });
        await tuning.InitializeAsync();

        var back = new GpuTune { CoreOffsetMHz = 255, MemoryOffsetMHz = 1750 };
        Assert.Equal(back, card.Applied);
        Assert.True(tuning.IsProven); // stepped back from a proven tuning
        Assert.Contains("stepped back one notch", tuning.LatestEvent!.Text);
        Assert.Contains("while SOTTR.exe was running", tuning.LatestEvent.Text);
        Assert.Null(settings.Current.Tuning.InGameSince);
        settings.Dispose();
    }

    [Fact]
    public async Task ARestartThatWasntTheCard_ChangesNothing()
    {
        var proven = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 };
        var (tuning, card, settings, _) = Create(
            c => c.Restart = new FaultEvent { Source = FaultSource.UnexpectedRestart, At = Start.AddMinutes(-5), StopCode = 0x124 },
            t =>
            {
                t.Applied = proven;
                t.Card = "NVIDIA GeForce RTX 5090";
                t.AppliedAt = Start.AddHours(-2);
                t.AppliedSinceCleanExit = true;
                t.InGameSince = Start.AddMinutes(-40);
                t.InGameProgram = "SOTTR.exe";
                t.AddProof(new ProvenTuning { Tune = proven, Card = "NVIDIA GeForce RTX 5090", At = Start.AddDays(-1), Minutes = 60 });
            });
        await tuning.InitializeAsync();
        Assert.Equal(proven, card.Applied);
        Assert.Equal(TuningEventKind.NotTheCard, settings.Current.Tuning.History[0].Kind);
        Assert.Contains("0x00000124", settings.Current.Tuning.History[0].Text);
        settings.Dispose();
    }

    [Fact]
    public async Task ASearchThePCStopped_IsEndedAtStart_AndTheNextOneStaysUnderIt()
    {
        var testing = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 };
        var (tuning, card, settings, _) = Create(
            c => c.Restart = new FaultEvent { Source = FaultSource.UnexpectedRestart, At = Start.AddMinutes(-2), StopCode = 0 },
            t =>
            {
                t.Search = ScoreSearch.Prove(testing, 60) with { Target = 400_000, Start = GpuTune.Stock };
                t.SearchAt = Start.AddMinutes(-30);
            });
        await tuning.InitializeAsync();

        Assert.True(card.Applied.IsStock);
        Assert.Null(settings.Current.Tuning.Search);
        Assert.Equal(testing, settings.Current.Tuning.CrashPoint);
        Assert.Contains("during the long test", tuning.RunOutcome);
        Assert.Equal(255, ScoreSearch.Start(400_000, card.Limits, GpuTune.Stock, avoid: settings.Current.Tuning.CrashPoint).CoreCeiling);
        settings.Dispose();
    }

    [Fact]
    public async Task ASearchCoreloomWasClosedDuring_PutsBackWhatWasThere_WithoutBlamingTheCard()
    {
        var testing = new GpuTune { CoreOffsetMHz = 240, MemoryOffsetMHz = 1500 };
        var (tuning, card, settings, _) = Create(
            c => c.Applied = testing, // the driver still has the step under test
            t =>
            {
                t.Search = ScoreSearch.Start(400_000, new SimulatedCard().Limits, GpuTune.Stock) with { Phase = ScoreSearchPhase.Climb, Testing = testing };
                t.SearchAt = Start.AddMinutes(-3);
            });
        await tuning.InitializeAsync();
        Assert.True(card.Applied.IsStock);
        Assert.Null(settings.Current.Tuning.CrashPoint);
        Assert.Contains("Coreloom closed", tuning.RunOutcome);
        settings.Dispose();
    }

    [Fact]
    public async Task StoppingASearch_PutsBackWhatYouHad()
    {
        var hold = new TaskCompletionSource();
        var (tuning, card, settings, _) = Create(c => c.HoldLongTests = hold);
        await tuning.Presets.First(p => p.Id == "undervolt").ApplyCommand.ExecuteAsync(null);
        var before = card.Applied;
        tuning.TargetText = "400000";
        var running = tuning.FindCommand.ExecuteAsync(null);
        for (int i = 0; i < 200 && !tuning.RunStep.StartsWith("Stability test", StringComparison.Ordinal); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(tuning.IsRunning);
        Assert.StartsWith("Stability test of +270 MHz core", tuning.RunStep);
        Assert.NotNull(settings.Current.Tuning.Search);
        tuning.StopCommand.Execute(null);
        await running;

        Assert.Equal(before, card.Applied);
        Assert.Null(settings.Current.Tuning.Search);
        Assert.StartsWith("Stopped.", tuning.RunOutcome);
        Assert.False(tuning.IsRunning);
        settings.Dispose();
    }

    [Fact]
    public async Task ASearchThatFails_PutsBackWhatYouHad()
    {
        var (tuning, card, settings, _) = Create(c => c.ThrowOnRun = 6); // in the climb, with a step on the card
        tuning.TargetText = "400,000";
        await tuning.FindCommand.ExecuteAsync(null);
        Assert.True(card.Applied.IsStock);
        Assert.Null(settings.Current.Tuning.Search);
        Assert.StartsWith("The search stopped: Direct3D: the device stopped answering", tuning.RunOutcome);
        Assert.False(tuning.IsRunning);
        settings.Dispose();
    }

    [Fact]
    public async Task AGraphicsStopCode_CountsEvenAfterCoreloomWasClosed()
    {
        var proven = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 };
        var (tuning, card, settings, _) = Create(
            c => c.Restart = new FaultEvent { Source = FaultSource.UnexpectedRestart, At = Start.AddMinutes(-5), StopCode = 0x116 },
            t =>
            {
                t.Applied = proven;
                t.Card = "NVIDIA GeForce RTX 5090";
                t.AppliedAt = Start.AddHours(-2);
                t.AppliedSinceCleanExit = false; // Coreloom was closed; the driver kept the tuning
                t.AddProof(new ProvenTuning { Tune = proven, Card = "NVIDIA GeForce RTX 5090", At = Start.AddDays(-1), Minutes = 60 });
            });
        await tuning.InitializeAsync();
        Assert.Equal(new GpuTune { CoreOffsetMHz = 255, MemoryOffsetMHz = 1750 }, card.Applied);
        Assert.Contains("VIDEO_TDR_FAILURE", tuning.LatestEvent!.Text);
        settings.Dispose();
    }

    [Fact]
    public async Task GameTime_IsCountedWithTheTuning_AndTheGameMarkedWhileItRuns()
    {
        var (tuning, _, settings, clock) = Create();
        await tuning.Presets.First(p => p.Id == "overclock").ApplyCommand.ExecuteAsync(null);
        Assert.Equal("No games played with these settings yet.", tuning.GameTimeText);

        for (int s = 0; s <= 600; s += 2)
        {
            clock.Now = Start.AddSeconds(s);
            tuning.GameInFront(@"C:\Games\Shadow of the Tomb Raider\SOTTR.exe");
        }

        Assert.Equal("SOTTR.exe", settings.Current.Tuning.InGameProgram);
        Assert.NotNull(settings.Current.Tuning.InGameSince);
        clock.Now = Start.AddSeconds(602);
        tuning.GameInFront(null);
        Assert.Null(settings.Current.Tuning.InGameSince);
        Assert.InRange(settings.Current.Tuning.GameMinutes, 9.9, 10.1);
        Assert.StartsWith("10 min of games with these settings, no faults of the card", tuning.GameTimeText);
        settings.Dispose();
    }

    [Fact]
    public async Task ATuningLeftBy198OnTheCard_GoesBackToStock_AndStaysAsAPreset()
    {
        const string json = """
            { "tuning": { "applied": { "coreOffsetMHz": 300, "memoryOffsetMHz": 2000, "powerPercent": 100 }, "appliedName": "Performance overclock", "appliedSinceCleanExit": true } }
            """;
        var (_, settings, _) = Fixture.Create();
        var old = SettingsStore.Deserialize(json);
        settings.Current.Tuning = old.Tuning;
        var (tuning, card, _, _) = Create(c => c.Applied = new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 }, settings: settings);
        await tuning.InitializeAsync();

        Assert.True(card.Applied.IsStock);
        Assert.Null(settings.Current.Tuning.Retired);
        Assert.Contains(tuning.CustomPresets, p => p.Name == "From Performance overclock");
        settings.Dispose();
    }

    [Fact]
    public void TheTarget_TakesDigitsOnly_AndTheHintFollowsTheLatestScore()
    {
        var (tuning, _, settings, _) = Create(latest: 370_000);
        Assert.Contains("latest GPU benchmark score is 370,000", tuning.TargetHint);
        Assert.False(tuning.FindCommand.CanExecute(null));
        tuning.TargetText = "400 000 points";
        Assert.Equal(400_000, settings.Current.Tuning.TargetScore);
        tuning.TargetText = "360,000";
        Assert.Contains("already above this", tuning.TargetHint);
        tuning.TargetText = "";
        Assert.Equal(0, tuning.TargetScore);
        tuning.TestMinutes = 120;
        Assert.Contains("120-minute stability test", tuning.FindNote);
        tuning.TestMinutes = 45; // not one of the lengths
        Assert.Equal(120, settings.Current.Tuning.TestMinutes);
        settings.Dispose();
    }

    [Fact]
    public void TheGamingPage_HasTheSectionAgain_OnWindowsOnly()
    {
        var (monitor, settings, _) = Fixture.Create();
        var context = Fixture.Context(monitor, settings);
        var page = new GamingViewModel(context);
        Assert.True(page.Tuning.IsShown == !page.IsMac);
        settings.Dispose();
    }
}
