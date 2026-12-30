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

    /// <summary>What the card loses with heat after the long test.</summary>
    public double HotLoss { get; set; } = 0.004;

    /// <summary>How much slower the core gets with a lower power limit (0: not at all, as in the 2.0.0 tests).</summary>
    public double PowerLoss { get; set; }

    private double Watts => 590 * Math.Min(1, Applied.PowerPercent / 98.0);

    /// <summary>Long tests wait for this (to stop one in the middle); null runs them at once.</summary>
    public TaskCompletionSource? HoldLongTests { get; set; }

    public List<(GpuTune Tune, int Seconds)> Tests { get; } = [];

    public int Runs { get; private set; }

    public FaultEvent? Restart { get; set; }

    /// <summary>The benchmark throws on this run (1 = the first), as a driver failure would.</summary>
    public int ThrowOnRun { get; set; }

    /// <summary>Short tests (a preset's check, a climb step) wait for this; null runs them at once.</summary>
    public TaskCompletionSource? HoldChecks { get; set; }

    /// <summary>Applying waits for this (to have two faults arrive while one is being dealt with).</summary>
    public TaskCompletionSource? HoldApply { get; set; }

    /// <summary>The long test stops with the card at 95 °C (inconclusive).</summary>
    public bool HotLongTests { get; set; }

    /// <summary>The driver doesn't answer for this many status reads (right after Windows starts).</summary>
    public int UnavailableFor { get; set; }

    private bool _hot;
    private bool _testing;
    private bool _faultDuringTest;
    private int _statusReads;

    public GpuTuningStatus Status() => _statusReads++ < UnavailableFor ? new GpuTuningStatus { Problem = "NVML didn't answer." } : new()
    {
        Available = true,
        Card = "NVIDIA GeForce RTX 5090",
        Limits = Limits,
        Current = Applied,
        Curve = [.. Enumerable.Range(0, 15).Select(i => new VfPoint(700 + (i * 25), 1500 + (int)Math.Round(i * (1350 / 14.0))))],
        Temperature = 64,
        FanPercent = 48,
        CoreClock = 2850 + Applied.CoreOffsetMHz,
        PowerWatts = Watts,
        MilliVolts = 1040,
    };

    public Task<(GpuTune Applied, string? Problem)> ApplyAsync(GpuTune tune, CancellationToken cancellationToken = default)
    {
        if (HoldApply is { Task.IsCompleted: false } hold)
        {
            return Later();
        }

        Applied = Limits.Clamp(tune);
        return Task.FromResult((Applied, (string?)null));

        async Task<(GpuTune, string?)> Later()
        {
            await hold.Task.ConfigureAwait(false);
            Applied = Limits.Clamp(tune);
            return (Applied, null);
        }
    }

    public void SetFanCurve(IReadOnlyList<FanPoint>? curve)
    {
    }

    // Like the real service, nothing here needs the window's thread (ConfigureAwait(false)): Coreloom closing waits for a stopped test.
    public async Task<TuningTestResult> TestAsync(GpuTune tune, int seconds, IProgress<TuningTestProgress>? progress, CancellationToken cancellationToken)
    {
        await ApplyAsync(tune, cancellationToken).ConfigureAwait(false);
        Tests.Add((Applied, seconds));
        bool longTest = seconds >= 300;
        _testing = true;
        _faultDuringTest = false;
        try
        {
            if ((longTest ? HoldLongTests : HoldChecks) is { } hold)
            {
                await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _testing = false;
        }

        if (longTest && HotLongTests)
        {
            return new TuningTestResult(false, 0, 0, "the card stayed at 95 °C, so Coreloom stopped the test; check its fans and airflow", Inconclusive: true, PeakCelsius: 95);
        }

        _hot = longTest;
        bool passed = !_faultDuringTest && Applied.CoreOffsetMHz <= CoreLimit && (!longTest || Applied.CoreOffsetMHz <= ProveLimit);
        return new TuningTestResult(passed, 100, 2850 + Applied.CoreOffsetMHz, passed ? null : longTest || _faultDuringTest ? "the graphics driver reset" : "a calculation came out wrong", Watts: Watts);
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
        double compute = (1 + (core / 2800 * 0.9)) * (1 - ((100 - Applied.PowerPercent) / 100.0 * PowerLoss));
        double gain = memory <= 1750 ? memory : 1750 - ((memory - 1750) * 2);
        double bandwidth = 1 + (gain / 14000);
        double score = Base * Math.Pow(Math.Pow(compute, 4) * bandwidth, 0.2) * (_hot ? 1 - HotLoss : 1);
        return Task.FromResult(new ScoreRun { Score = score, ComputeRate = 105_000 * compute, BandwidthRate = 1790 * bandwidth, HeldClockMHz = 2850 + (int)core, Watts = Watts * 0.9 });
    }

    public event EventHandler<FaultEvent>? Fault;

    /// <summary>A fault while a test runs fails that test, as the real service's own reset count does.</summary>
    public void Raise(FaultEvent fault)
    {
        _faultDuringTest |= _testing && fault.Source == FaultSource.DriverReset;
        Fault?.Invoke(this, fault);
    }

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
        TuningViewModel.StartRetry = TimeSpan.Zero;
        settings ??= Fixture.Create().Settings;
        saved?.Invoke(settings.Current.Tuning);
        var card = new SimulatedCard();
        setup?.Invoke(card);
        var clock = new Clock();
        var tuning = new TuningViewModel(settings, card, isMac: false, () => clock.Now, _ => latest);
        tuning.Refresh();
        return (tuning, card, settings, clock);
    }

    /// <summary>One of the user's own presets with values that aren't proven (up to 2.0.1 the page had these as ready-made ones).</summary>
    private static TuningPresetViewModel Own(TuningViewModel tuning, SettingsService settings, string id)
    {
        var (name, tune) = id switch
        {
            "undervolt" => ("Efficient undervolt", new GpuTune { CoreOffsetMHz = 225, MaxClockMHz = 2700 }),
            "overclock" => ("Balanced overclock", new GpuTune { CoreOffsetMHz = 195, MemoryOffsetMHz = 1000 }),
            _ => ("Performance overclock", new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 }),
        };
        if (!tuning.CustomPresets.Any(p => p.Id == id))
        {
            settings.Current.Tuning.CustomPresets.Add(new CustomTuningPreset { Id = id, Name = name, Tune = tune });
            tuning.Reload();
        }

        return tuning.CustomPresets.First(p => p.Id == id);
    }

    /// <summary>The preset that Find settings of 2.0.0 and 2.0.1 became.</summary>
    private static TuningGoalViewModel Balanced(TuningViewModel tuning) => tuning.Goals.First(g => g.Goal == TuningGoal.Balanced);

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
        var (tuning, card, settings, _) = Create(latest: 370_000,
            saved: t => t.CrashPoint = new TuningCrashPoint { Tune = new GpuTune { CoreOffsetMHz = 60 }, Card = "NVIDIA GeForce RTX 4090", At = Start.AddDays(-9) }); // another card's
        tuning.TargetText = "400,000";
        Assert.Equal(400_000, tuning.TargetScore);
        Assert.Contains("8.1 % above your card's latest score of 370,000", tuning.TargetHint);
        Assert.True(Balanced(tuning).FindCommand.CanExecute(null));

        await Balanced(tuning).FindCommand.ExecuteAsync(null);

        var expected = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 };
        Assert.Equal(expected, settings.Current.Tuning.Applied);
        Assert.Equal(expected, card.Applied);
        Assert.Equal("Balanced overclock", tuning.AppliedName);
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
        Assert.Equal("370,000", tuning.StockScoreText); // the hint and the Stock tile agree once a search has measured it
        Assert.Equal("8.1 % above your card's stock score of 370,000.", tuning.TargetHint);
        Assert.Equal("Proven, hot", tuning.ProvenScoreCaption);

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
        var balanced = Own(tuning, settings, "overclock");
        await balanced.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(balanced.Tune, card.Applied);
        Assert.Equal(20, card.Tests.Single().Seconds);
        Assert.False(tuning.IsProven);
        Assert.Equal("Not proven yet", tuning.ProofBadge);
        Assert.True(tuning.CanProve);
        Assert.Equal("Balanced overclock is on your card and passed its 20-second check.", tuning.Message);
        Assert.Contains("Run the 60-minute stability test", tuning.ProofText);

        tuning.OnExit();
        var (again, card2, _, _) = Create(settings: settings);
        await again.InitializeAsync();
        Assert.True(card2.Applied.IsStock);
        Assert.True(settings.Current.Tuning.Applied.IsStock);
        Assert.Contains("wasn't brought back", again.Message);

        // Proven, it comes back.
        await Own(again, settings, "overclock").ApplyCommand.ExecuteAsync(null);
        await again.ProveCommand.ExecuteAsync(null);
        Assert.True(again.IsProven);
        Assert.True(Own(again, settings, "overclock").IsProven);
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
        await Own(tuning, settings, "performance").ApplyCommand.ExecuteAsync(null);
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
        Assert.Equal("SOTTR.exe crashed in dxgi.dll, with +300 MHz core and +2,000 MHz memory applied: not the overclock (outside NVIDIA's graphics driver, with no driver reset). Nothing changed.", tuning.LatestEvent!.Text);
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
        await Own(tuning, settings, "performance").ApplyCommand.ExecuteAsync(null);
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
        Assert.Equal("Search score", tuning.ProvenScoreCaption); // not measured hot itself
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
                t.UnderTest = new TuningUnderTest { Tune = testing, At = Start.AddMinutes(-30), What = "the search" };
            });
        await tuning.InitializeAsync();

        Assert.True(card.Applied.IsStock);
        Assert.Null(settings.Current.Tuning.Search);
        Assert.Null(settings.Current.Tuning.UnderTest);
        Assert.Equal(testing, settings.Current.Tuning.CrashPoint!.Tune);
        Assert.Equal("NVIDIA GeForce RTX 5090", settings.Current.Tuning.CrashPoint.Card);
        Assert.Contains("during the long test", tuning.RunOutcome);
        Assert.Contains("won't go that high", tuning.RunOutcome);
        Assert.StartsWith(tuning.RunOutcome!, tuning.Message);
        Assert.DoesNotContain(settings.Current.Tuning.History, e => e.Kind == TuningEventKind.StepBack); // nothing was stepped back

        // The next search on this card tries nothing at or above where the PC stopped, and proves the most under it.
        card.Restart = null;
        tuning.TargetText = "400,000";
        await Balanced(tuning).FindCommand.ExecuteAsync(null);
        Assert.DoesNotContain(card.Tests, t => t.Tune.CoreOffsetMHz >= 270 && t.Tune.MemoryOffsetMHz >= 1750);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 240, MemoryOffsetMHz = 1750 }, card.Applied);
        var last = settings.Current.Tuning.LastSearch!;
        Assert.Equal(ScoreSearchEnd.Proven, last.End); // the most under it still scores 400,000 hot
        Assert.True(last.Topped);
        Assert.Contains("where the PC stopped in an earlier search", last.CoreNote);
        Assert.Contains(tuning.RunLog, line => line.StartsWith("The most Coreloom found was", StringComparison.Ordinal));
        Assert.True(tuning.IsProven);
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
                t.UnderTest = new TuningUnderTest { Tune = testing, At = Start.AddMinutes(-3), What = "the search" };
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
        await Own(tuning, settings, "undervolt").ApplyCommand.ExecuteAsync(null);
        var before = card.Applied;
        tuning.TargetText = "400000";
        var running = Balanced(tuning).FindCommand.ExecuteAsync(null);
        for (int i = 0; i < 200 && !tuning.RunStep.StartsWith("Stability test", StringComparison.Ordinal); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(tuning.IsRunning);
        Assert.StartsWith("Stability test of +270 core", tuning.RunStep);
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
        await Balanced(tuning).FindCommand.ExecuteAsync(null);
        Assert.True(card.Applied.IsStock);
        Assert.Null(settings.Current.Tuning.Search);
        Assert.StartsWith("The search stopped: Direct3D: the device stopped answering", tuning.RunOutcome);
        Assert.Equal(tuning.RunOutcome, tuning.Message);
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
        await Own(tuning, settings, "overclock").ApplyCommand.ExecuteAsync(null);
        Assert.Equal("No games played with them yet.", tuning.GameTimeText);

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
        Assert.StartsWith("10 min of games since, no card faults", tuning.GameTimeText);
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

    /// <summary>Continuations wait here instead of running, like the window's thread while it closes Coreloom.</summary>
    private sealed class BusyWindowThread : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Work, object? State)> _queue = new();

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_queue)
            {
                _queue.Enqueue((d, state));
            }
        }

        public void RunAll()
        {
            while (true)
            {
                (SendOrPostCallback Work, object? State) next;
                lock (_queue)
                {
                    if (_queue.Count == 0)
                    {
                        return;
                    }

                    next = _queue.Dequeue();
                }

                next.Work(next.State);
            }
        }
    }

    private static async Task WaitFor(Func<bool> done)
    {
        for (int i = 0; i < 300 && !done(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(done());
    }

    [Fact]
    public async Task ClosingCoreloomInTheMiddleOfASearch_PutsBackWhatWasThere_BeforeItExits()
    {
        var hold = new TaskCompletionSource();
        var window = new BusyWindowThread();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(window);
        SettingsService settings;
        SimulatedCard card;
        GpuTune before;
        Task running;
        try
        {
            var created = Create(c => c.HoldLongTests = hold);
            var tuning = created.Tuning;
            (card, settings) = (created.Card, created.Settings);
            _ = Own(tuning, settings, "undervolt").ApplyCommand.ExecuteAsync(null); // the simulated card answers at once
            before = card.Applied;
            Assert.False(before.IsStock);
            tuning.TargetText = "400000";
            running = Balanced(tuning).FindCommand.ExecuteAsync(null);
            Assert.StartsWith("Stability test of +270 core", tuning.RunStep);
            Assert.Equal("370,000", tuning.StockScoreText); // measured at the start of this search
            Assert.Equal(270, card.Applied.CoreOffsetMHz); // the step under test is on the card
            Assert.Equal(270, settings.Current.Tuning.UnderTest!.Tune.CoreOffsetMHz);
            Assert.Equal(270, SettingsStore.Deserialize(File.ReadAllText(settings.FilePath)).Tuning.UnderTest!.Tune.CoreOffsetMHz); // on disk already

            tuning.OnExit(); // as Coreloom closes: the search's own clean-up can't run on the busy window thread

            Assert.Equal(before, card.Applied);
            Assert.Null(settings.Current.Tuning.UnderTest);
            Assert.Null(settings.Current.Tuning.Search);
            Assert.Contains("stopped when Coreloom closed", settings.Current.Tuning.LastSearch!.Outcome);
            Assert.Equal("Coreloom closed during the search, so it put back Efficient undervolt.", settings.Current.Tuning.History[0].Text);
            window.RunAll(); // in a test the clean-up runs afterwards too, and puts back the same
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await running;
        Assert.Equal(before, card.Applied);
        settings.Dispose();
    }

    [Fact]
    public async Task ADriverResetDuringAPresetsCheck_FailsTheCheck_AndIsntChargedToTheTuningInUse()
    {
        var proven = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 };
        var hold = new TaskCompletionSource();
        var (tuning, card, settings, clock) = Create(
            c => c.Applied = proven,
            t =>
            {
                t.Applied = proven;
                t.AppliedName = "Score target";
                t.Card = "NVIDIA GeForce RTX 5090";
                t.AppliedAt = Start.AddHours(-1);
                t.AddProof(new ProvenTuning { Tune = proven, Card = "NVIDIA GeForce RTX 5090", At = Start.AddDays(-1), Minutes = 60 });
            });
        card.HoldChecks = hold;
        var check = Own(tuning, settings, "performance").ApplyCommand.ExecuteAsync(null);
        Assert.Equal(new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 }, card.Applied); // under its check
        Assert.Equal("Testing", tuning.AppliedName);

        clock.Now = Start.AddSeconds(10);
        card.Raise(Reset(Start.AddSeconds(8)));
        hold.SetResult();
        await check;

        Assert.Equal(proven, card.Applied); // the check failed and the proven tuning is back, not a notch under it
        Assert.Equal(0, settings.Current.Tuning.StepsBack);
        Assert.DoesNotContain(settings.Current.Tuning.History, e => e.Kind == TuningEventKind.StepBack);
        Assert.Contains("didn't hold on your card (the graphics driver reset)", tuning.Message);
        Assert.Null(settings.Current.Tuning.UnderTest);
        settings.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnUndervoltCutOff_IsEndedAtStart_WithoutChargingTheTuningInUse(bool pcStopped)
    {
        var proven = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 };
        var step = new GpuTune { CoreOffsetMHz = 150, MaxClockMHz = 2600 };
        var (tuning, card, settings, _) = Create(
            c =>
            {
                if (pcStopped)
                {
                    c.Restart = new FaultEvent { Source = FaultSource.UnexpectedRestart, At = Start.AddMinutes(-5), StopCode = 0x116 };
                }
                else
                {
                    c.Applied = step; // only Coreloom stopped: the driver still has the step
                }
            },
            t =>
            {
                t.Applied = proven;
                t.AppliedName = "Score target";
                t.Card = "NVIDIA GeForce RTX 5090";
                t.AppliedAt = Start.AddHours(-2);
                t.AddProof(new ProvenTuning { Tune = proven, Card = "NVIDIA GeForce RTX 5090", At = Start.AddDays(-1), Minutes = 60 });
                t.UnderTest = new TuningUnderTest { Tune = step, At = Start.AddMinutes(-8), What = "the automatic undervolt" };
            });
        await tuning.InitializeAsync();

        Assert.Equal(proven, card.Applied); // not a notch under it: it wasn't on the card
        Assert.Equal(0, settings.Current.Tuning.StepsBack);
        Assert.Null(settings.Current.Tuning.UnderTest);
        Assert.Equal(pcStopped
                ? "Windows stopped with a graphics error (VIDEO_TDR_FAILURE) during the automatic undervolt (+150 MHz core and a 2,600 MHz cap). Nothing from it was kept."
                : "Coreloom stopped during the automatic undervolt (+150 MHz core and a 2,600 MHz cap), before it finished. Nothing from it was kept.",
            settings.Current.Tuning.History[0].Text);
        settings.Dispose();
    }

    [Fact]
    public async Task APowerCutDuringAPresetsCheck_ReadsAsOneSentence()
    {
        var (tuning, _, settings, _) = Create(
            c => c.Restart = new FaultEvent { Source = FaultSource.UnexpectedRestart, At = Start.AddMinutes(-1), StopCode = 0 },
            t => t.UnderTest = new TuningUnderTest { Tune = new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 }, At = Start.AddMinutes(-2), What = "the 20-second check of Performance overclock" });
        await tuning.InitializeAsync();
        Assert.Equal("The PC restarted unexpectedly during the 20-second check of Performance overclock (+300 MHz core and +2,000 MHz memory). Nothing from it was kept.", settings.Current.Tuning.History[0].Text);
        settings.Dispose();
    }

    [Fact]
    public async Task TwoCrashesOfOneFault_StepBackOnce()
    {
        var (tuning, card, settings, clock) = Create();
        await Own(tuning, settings, "performance").ApplyCommand.ExecuteAsync(null);
        var hold = new TaskCompletionSource();
        card.HoldApply = hold; // the first step back is still being applied when the second crash arrives
        var t = Start.AddMinutes(30);
        clock.Now = t.AddSeconds(16);
        card.Raise(Crash(t, "nvwgf2umx.dll"));
        card.Raise(Crash(t.AddSeconds(1), "nvwgf2umx.dll"));
        hold.SetResult();
        await WaitFor(() => card.Applied.CoreOffsetMHz == 285 && !settings.Current.Tuning.Applied.Equals(new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 }));
        await Task.Delay(50);

        Assert.Equal(new GpuTune { CoreOffsetMHz = 285, MemoryOffsetMHz = 2000 }, card.Applied);
        Assert.Equal(1, settings.Current.Tuning.StepsBack);
        Assert.Single(settings.Current.Tuning.History, e => e.Kind == TuningEventKind.StepBack);
        settings.Dispose();
    }

    [Fact]
    public async Task ALongTestStoppedForHeat_PutsBackWhatYouHad()
    {
        var (tuning, card, settings, _) = Create(c => c.HotLongTests = true);
        tuning.TargetText = "400,000";
        await Balanced(tuning).FindCommand.ExecuteAsync(null);
        Assert.True(card.Applied.IsStock);
        Assert.Equal(ScoreSearchEnd.Stopped, settings.Current.Tuning.LastSearch!.End);
        Assert.Contains("95 °C", tuning.RunOutcome);
        Assert.Contains("Coreloom put back what you had", tuning.RunOutcome);
        Assert.False(tuning.IsProven);
        Assert.Empty(settings.Current.Tuning.Proven);
        Assert.True(tuning.MessageIsWarning);
        settings.Dispose();
    }

    [Fact]
    public async Task AtStart_TheDriverIsAskedAgain_WhenItDoesntAnswerYet()
    {
        var proven = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 };
        var (tuning, card, settings, _) = Create(
            c => c.UnavailableFor = 4,
            t =>
            {
                t.Applied = proven;
                t.Card = "NVIDIA GeForce RTX 5090";
                t.AppliedAt = Start.AddHours(-2);
                t.AddProof(new ProvenTuning { Tune = proven, Card = "NVIDIA GeForce RTX 5090", At = Start.AddDays(-1), Minutes = 60 });
            });
        Assert.False(tuning.IsAvailable);
        await tuning.InitializeAsync();
        Assert.True(tuning.IsAvailable);
        Assert.Equal(proven, card.Applied);
        settings.Dispose();
    }

    [Fact]
    public async Task OneStepMore_IsOfferedOnlyWhenItCanHelp_AndPutsBackTheProvenResultIfItDoesnt()
    {
        var (tuning, card, settings, _) = Create(c => { c.CoreLimit = 270; c.HotLoss = 0.02; });
        tuning.TargetText = "400,000";
        await Balanced(tuning).FindCommand.ExecuteAsync(null);
        var proven = new GpuTune { CoreOffsetMHz = 270, MemoryOffsetMHz = 1750 };
        Assert.Equal(proven, card.Applied);
        Assert.Equal(ScoreSearchEnd.ProvenBelowTarget, settings.Current.Tuning.LastSearch!.End);
        Assert.True(tuning.CanStepUp);

        await tuning.StepUpCommand.ExecuteAsync(null);
        Assert.Equal(proven, card.Applied); // +300 failed its check: the proven result is back
        Assert.True(tuning.IsProven);
        Assert.Contains("One step more didn't work", tuning.RunOutcome);
        Assert.False(tuning.CanStepUp);
        Assert.Single(settings.Current.Tuning.Proven, p => p.Tune == proven);

        // Choosing something else: the search's outcome was about what it replaces.
        await tuning.ResetCommand.ExecuteAsync(null);
        Assert.Null(tuning.RunOutcome);
        Assert.Empty(tuning.RunLog);
        settings.Dispose();
    }

    [Fact]
    public void TheTarget_TakesDigitsOnly_AndTheHintFollowsTheLatestScore()
    {
        var (tuning, _, settings, _) = Create(latest: 370_000);
        Assert.Contains("latest GPU benchmark score is 370,000", tuning.TargetHint);
        Assert.False(Balanced(tuning).FindCommand.CanExecute(null));
        tuning.TargetText = "400 000 points";
        Assert.Equal(400_000, settings.Current.Tuning.TargetScore);
        tuning.TargetText = "360,000";
        Assert.Contains("already above this", tuning.TargetHint);
        tuning.TestMinutes = 120;
        Assert.Contains("120-minute stability test", Balanced(tuning).ActionHint);
        tuning.TargetText = "";
        Assert.Equal(0, tuning.TargetScore);
        Assert.Equal("Set a score target first.", Balanced(tuning).ActionHint);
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
