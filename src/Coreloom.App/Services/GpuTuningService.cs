using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using Coreloom.App.Interop;
using Coreloom.Core.Benchmarks;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Overlay;
using Coreloom.Core.Tuning;
using Coreloom.Hardware.Gpu;
using Coreloom.ViewModels.Services;

namespace Coreloom.App.Services;

/// <summary>
/// Overclocking, undervolting and fan curves on Windows (since 1.9.6), through NVIDIA's NVML (see
/// <see cref="NvmlControl"/>) and, for showing the curve, NVAPI's curve read. Safety, in order of the ways a tuning could
/// go wrong:
/// <list type="bullet">
/// <item>Nothing sets a voltage, and the power limit and offsets stay inside the ranges the card's firmware reports
/// (and Coreloom's own narrower ones, <see cref="GpuTuneLimits"/>).</item>
/// <item>An undervolt's cap goes on before its offset and comes off after it, so the card never runs the raised curve
/// uncapped; if the cap can't be set, the offset isn't set either.</item>
/// <item>Fans follow the curve only while Coreloom runs, never under the curve's safety floors, and go back to the
/// card's own control when Coreloom closes, crashes or can't read the temperature.</item>
/// <item>Stress tests stop when the card's core stays at 95 °C (<see cref="StressGuard"/>), and keep the PC from
/// sleeping while they run.</item>
/// <item>Driver resets (Windows' "Display" event 4101 and nvlddmkm errors) and game crashes (Application Error 1000 for
/// a library game, with the module it crashed in and its exception code) are reported to the page, which judges them
/// (<see cref="CardFaults"/>, since 2.0.0); so is an unexpected restart's stop code.</item>
/// </list>
/// </summary>
internal sealed class GpuTuningService : IGpuTuningService, IDisposable
{
    private const string LogCategory = "Tuning";
    private readonly object _gate = new();
    private readonly Func<double?> _milliVolts;
    private readonly Func<IEnumerable<string>> _libraryFolders;
    private NvmlControl? _nvml;
    private string? _problem;
    private bool _opened;
    private int _openTries;
    private long _openedAt;
    private IReadOnlyList<VfPoint>? _curve;
    private GpuTune _applied = GpuTune.Stock;
    private System.Threading.Timer? _fanTimer;
    private IReadOnlyList<FanPoint>? _fanCurve;
    private int? _lastFan;
    private bool _fansManual;
    private int _fanReadFailures;
    private (int Count, int Min, int Max) _fans;
    private EventLogWatcher? _systemWatcher;
    private EventLogWatcher? _appWatcher;
    private int _driverResets;
    private bool _disposed;

    public GpuTuningService(Func<double?> milliVolts, Func<IEnumerable<string>> libraryFolders)
    {
        _milliVolts = milliVolts;
        _libraryFolders = libraryFolders;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => FansToCard();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => FansToCard();
    }

    public event EventHandler<FaultEvent>? Fault;

    private NvmlControl? Nvml
    {
        get
        {
            // Right after Windows starts the driver may not answer yet: a failed open is tried again a few times.
            bool retry = _nvml is null && _opened && _openTries < 6 && Environment.TickCount64 - _openedAt >= 10_000;
            if (!_opened || retry)
            {
                _opened = true;
                _openTries++;
                _openedAt = Environment.TickCount64;
                _nvml = NvmlControl.Open(out _problem);
                if (_nvml is not null)
                {
                    _fans = _nvml.Fans();
                    Log.Info(LogCategory, $"NVML controls for {_nvml.Name}: core offset {Range(_nvml.CoreOffset())}, memory offset {Range(_nvml.MemoryOffset())}, power {(_nvml.Power() is { } p ? $"{p.Min / 1000}–{p.Max / 1000} W (default {p.Default / 1000} W)" : "fixed")}, {_fans.Count} fans ({_fans.Min}–{_fans.Max} %).");
                }
                else if (!retry)
                {
                    Log.Info(LogCategory, _problem ?? "No NVIDIA card.");
                }
            }

            return _nvml;
        }
    }

    private static string Range((int Offset, int Min, int Max)? r) => r is { } v ? $"{v.Offset} ({v.Min}..{v.Max})" : "not available";

    public GpuTuningStatus Status()
    {
        lock (_gate)
        {
            var nvml = Nvml;
            if (nvml is null)
            {
                return new GpuTuningStatus { Problem = _problem };
            }

            var core = nvml.CoreOffset();
            var memory = nvml.MemoryOffset();
            var power = nvml.Power();
            var limits = new GpuTuneLimits
            {
                CanOffsetCore = core is not null,
                CanOffsetMemory = memory is not null,
                CanSetPower = power is { } pw && pw.Max > pw.Min,
                CanCapClock = nvml.CanCap && core is not null,
                CoreMin = core?.Min ?? 0,
                CoreMax = core?.Max ?? 0,
                MemoryMin = (memory?.Min ?? 0) / 2,
                MemoryMax = (memory?.Max ?? 0) / 2,
                PowerMinPercent = power is { } a ? (int)Math.Ceiling(a.Min * 100.0 / a.Default) : 100,
                PowerMaxPercent = power is { } b ? (int)Math.Floor(b.Max * 100.0 / b.Default) : 100,
                DefaultPowerWatts = power is { } c ? c.Default / 1000.0 : 0,
                Fans = _fans.Count,
                FanMinPercent = _fans.Min,
                FanMaxPercent = _fans.Max,
            };
            var current = new GpuTune
            {
                CoreOffsetMHz = core?.Offset ?? 0,
                MemoryOffsetMHz = (memory?.Offset ?? 0) / 2,
                PowerPercent = power is { } d ? (int)Math.Round(d.Current * 100.0 / d.Default) : 100,
                MaxClockMHz = _applied.MaxClockMHz,
            };
            if (_curve is null)
            {
                // The driver's table includes the offset in force: take it back out for the stock curve.
                int offset = current.CoreOffsetMHz;
                _curve = [.. NvApi.ReadCurve().Select(p => p with { MHz = p.MHz - offset })];
                Log.Info(LogCategory, _curve.Count > 0
                    ? $"Voltage/frequency curve read: {_curve.Count} points, {_curve[0].MilliVolts}–{_curve[^1].MilliVolts} mV, up to {_curve[^1].MHz} MHz at stock."
                    : "The driver didn't give the voltage/frequency curve; the curve editor isn't shown.");
            }

            return new GpuTuningStatus
            {
                Available = limits.CanTune,
                Problem = limits.CanTune ? null : "The NVIDIA driver doesn't allow clock or power changes on this card (most laptops don't).",
                Card = nvml.Name,
                Limits = limits,
                Current = current,
                Curve = _curve,
                Temperature = nvml.Temperature(),
                FanPercent = nvml.FanPercent(),
                CoreClock = nvml.CoreClock(),
                MemoryClock = nvml.MemoryClock(),
                PowerWatts = nvml.PowerWatts(),
                MilliVolts = _milliVolts(),
            };
        }
    }

    public Task<(GpuTune Applied, string? Problem)> ApplyAsync(GpuTune tune, CancellationToken cancellationToken = default) =>
        Task.Run(() => Apply(tune), cancellationToken);

    private (GpuTune Applied, string? Problem) Apply(GpuTune wanted)
    {
        lock (_gate)
        {
            var nvml = Nvml;
            if (nvml is null)
            {
                return (GpuTune.Stock, _problem);
            }

            var limits = Status().Limits;
            var tune = limits.Clamp(wanted);
            var problems = new List<string>();

            if (limits.CanSetPower && nvml.Power() is { } power)
            {
                uint mw = (uint)Math.Clamp(power.Default * tune.PowerPercent / 100.0, power.Min, power.Max);
                if (Math.Abs((double)mw - power.Current) > 500 && nvml.SetPowerLimit(mw) is int r and not NvmlControl.Success)
                {
                    problems.Add($"Power limit: {NvmlControl.Describe(r)}");
                }
            }

            if (tune.MaxClockMHz > 0)
            {
                // Cap first: the raised curve never runs uncapped.
                int capped = nvml.Cap(tune.MaxClockMHz);
                if (capped != NvmlControl.Success)
                {
                    problems.Add($"Clock cap: {NvmlControl.Describe(capped)}, so the undervolt's offset wasn't applied either");
                    tune = tune with { CoreOffsetMHz = Math.Min(0, tune.CoreOffsetMHz), MaxClockMHz = 0 };
                }

                SetOffsets(nvml, tune, problems);
            }
            else
            {
                SetOffsets(nvml, tune, problems);
                if (_applied.MaxClockMHz > 0 || wanted.IsStock)
                {
                    int reset = nvml.Cap(0); // the cap comes off after the offset is down
                    if (reset != NvmlControl.Success && _applied.MaxClockMHz > 0)
                    {
                        problems.Add($"Removing the clock cap: {NvmlControl.Describe(reset)}");
                    }
                }
            }

            var read = Status().Current;
            _applied = new GpuTune
            {
                CoreOffsetMHz = read.CoreOffsetMHz,
                MemoryOffsetMHz = read.MemoryOffsetMHz,
                PowerPercent = read.PowerPercent,
                MaxClockMHz = tune.MaxClockMHz,
            };
            Log.Info(LogCategory, $"Applied {wanted.Describe()}: the driver reports {_applied.Describe()}{(problems.Count > 0 ? $" ({string.Join("; ", problems)})" : "")}.");
            return (_applied, problems.Count > 0 ? string.Join(". ", problems) + "." : null);
        }
    }

    private static void SetOffsets(NvmlControl nvml, GpuTune tune, List<string> problems)
    {
        if (nvml.CoreOffset() is { } core && core.Offset != tune.CoreOffsetMHz && nvml.SetCoreOffset(tune.CoreOffsetMHz) is int c and not NvmlControl.Success)
        {
            problems.Add($"Core offset: {NvmlControl.Describe(c)}");
        }

        if (nvml.MemoryOffset() is { } memory && memory.Offset != tune.MemoryOffsetMHz * 2 && nvml.SetMemoryOffset(tune.MemoryOffsetMHz * 2) is int m and not NvmlControl.Success)
        {
            problems.Add($"Memory offset: {NvmlControl.Describe(m)}");
        }
    }

    // ---- Stability test ------------------------------------------------------------------------------------------------

    public async Task<TuningTestResult> TestAsync(GpuTune tune, int seconds, IProgress<TuningTestProgress>? progress, CancellationToken cancellationToken)
    {
        var (applied, problem) = await ApplyAsync(tune, cancellationToken).ConfigureAwait(false);
        if (problem is not null && applied.IsStock && !tune.IsStock)
        {
            return new TuningTestResult(false, 0, 0, problem);
        }

        var adapter = NvidiaAdapter();
        if (adapter is null)
        {
            return new TuningTestResult(false, 0, 0, "Direct3D didn't find the NVIDIA card to test.", Inconclusive: true);
        }

        return await Task.Run(() => Test(adapter, seconds, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private static GpuAdapter? NvidiaAdapter() => GpuBenchmark.Adapters().FirstOrDefault(a => a.VendorId == 0x10DE && !a.IsSoftware);

    private TuningTestResult Test(GpuAdapter adapter, int seconds, IProgress<TuningTestProgress>? progress, CancellationToken cancellationToken)
    {
        int resetsBefore = Volatile.Read(ref _driverResets);
        using var load = new GpuStressLoad(adapter) { VerifySeconds = 4 };
        var clocks = new List<int>();
        var guard = new StressGuard();
        var watch = Stopwatch.StartNew();
        double wattSum = 0;
        int wattCount = 0;
        long workAtWarm = -1;
        double warmAt = 0;
        double peak = double.NaN;
        string? failure = null;
        bool inconclusive = false;
        int ticks = 0;
        KeepAwake(true); // a long test runs with nobody at the keyboard: the PC mustn't sleep in the middle of it
        load.Start();
        try
        {
            while (watch.Elapsed.TotalSeconds < seconds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Thread.Sleep(500);
                double t = watch.Elapsed.TotalSeconds;
                int? clock = Nvml?.CoreClock();
                double? celsius = Nvml?.Temperature();
                if (celsius is double hot)
                {
                    peak = double.IsNaN(peak) ? hot : Math.Max(peak, hot);
                }

                if (++ticks % 2 == 0 && guard.Check(double.NaN, celsius ?? double.NaN) == StressStopReason.GraphicsTooHot)
                {
                    failure = $"the card stayed at {StressGuard.GraphicsLimit:0} °C, so Coreloom stopped the test; check its fans and airflow";
                    inconclusive = true;
                    break;
                }

                if (t >= seconds / 3.0)
                {
                    if (workAtWarm < 0)
                    {
                        workAtWarm = load.Work;
                        warmAt = t;
                    }

                    if (clock is int c)
                    {
                        clocks.Add(c);
                    }

                    if (Nvml?.PowerWatts() is double w && w > 0)
                    {
                        wattSum += w;
                        wattCount++;
                    }
                }

                progress?.Report(new TuningTestProgress(Math.Min(1, t / seconds), clock, celsius, _milliVolts()));
                if (load.Errors > 0 || load.Failure is not null)
                {
                    failure = load.Failure ?? "a calculation came out wrong";
                    break;
                }

                if (Volatile.Read(ref _driverResets) != resetsBefore)
                {
                    failure = "the graphics driver reset";
                    break;
                }
            }
        }
        finally
        {
            load.Stop();
            if (failure is null && !cancellationToken.IsCancellationRequested)
            {
                Settle(cancellationToken); // a reset at the very end is logged a moment later
                if (Volatile.Read(ref _driverResets) != resetsBefore)
                {
                    failure = "the graphics driver reset";
                }
            }

            KeepAwake(false);
        }

        double elapsed = watch.Elapsed.TotalSeconds - warmAt;
        double work = workAtWarm >= 0 && elapsed > 0 ? (load.Work - workAtWarm) / elapsed : 0;
        clocks.Sort();
        int held = clocks.Count > 0 ? clocks[clocks.Count / 2] : 0;
        double? watts = wattCount > 0 ? wattSum / wattCount : null;
        failure ??= load.Failure;
        Log.Info(LogCategory, $"Stability test of {_applied.Describe()} for {seconds} s: {(failure is null ? "passed" : inconclusive ? $"stopped ({failure})" : $"failed ({failure})")}, {work:0.0} work/s, held {held} MHz at {(watts is double average ? $"{average:0} W" : "? W")}, peak {(double.IsNaN(peak) ? "?" : $"{peak:0} °C")}.");
        return new TuningTestResult(failure is null, work, held, failure, inconclusive, double.IsNaN(peak) ? null : peak, watts);
    }

    // ---- Benchmark runs (the score target, 2.0.0) -----------------------------------------------------------------------

    public async Task<ScoreRun> ScoreAsync(GpuTune tune, CancellationToken cancellationToken)
    {
        var (applied, problem) = await ApplyAsync(tune, cancellationToken).ConfigureAwait(false);
        if (problem is not null && applied.IsStock && !tune.IsStock)
        {
            return new ScoreRun { Passed = false, Inconclusive = true, Problem = problem };
        }

        var adapter = NvidiaAdapter();
        if (adapter is null)
        {
            return new ScoreRun { Passed = false, Inconclusive = true, Problem = "Direct3D didn't find the NVIDIA card to measure" };
        }

        int resetsBefore = Volatile.Read(ref _driverResets);
        var clocks = new List<int>();
        var watts = new List<double>();
        double peak = double.NaN;
        var options = new GpuBenchmarkOptions();
        using var sampler = new System.Threading.Timer(_ =>
        {
            lock (clocks)
            {
                if (Nvml?.CoreClock() is int mhz)
                {
                    clocks.Add(mhz);
                }

                if (Nvml?.PowerWatts() is double w && w > 0)
                {
                    watts.Add(w);
                }

                if (Nvml?.Temperature() is double c)
                {
                    peak = double.IsNaN(peak) ? c : Math.Max(peak, c);
                }
            }
        }, null, 1000, 500);
        try
        {
            // Exactly the Benchmarking page's run (same tests, same lengths), so the score is the one people compare. It
            // runs on one thread start to end: Windows' keep-awake request belongs to the thread that made it.
            var scores = await Task.Run(() =>
            {
                KeepAwake(true);
                try
                {
                    var result = GpuBenchmark.RunAsync(options, adapter, null, cancellationToken).GetAwaiter().GetResult();
                    Settle(cancellationToken); // a reset at the very end is logged a moment later
                    return result;
                }
                finally
                {
                    KeepAwake(false);
                }
            }, cancellationToken).ConfigureAwait(false);
            if (Volatile.Read(ref _driverResets) != resetsBefore)
            {
                return new ScoreRun { Passed = false, Problem = "the graphics driver reset during the run" };
            }

            int held;
            int highest;
            double? power;
            double? hottest;
            lock (clocks)
            {
                clocks.Sort();
                held = clocks.Count > 0 ? clocks[clocks.Count / 2] : 0;
                highest = clocks.Count > 0 ? clocks[^1] : 0;
                power = watts.Count > 0 ? watts.Average() : null;
                hottest = double.IsNaN(peak) ? null : peak;
            }

            double Rate(string id) => scores.Tests.FirstOrDefault(t => t.Id == id)?.Rate ?? 0;
            Log.Info(LogCategory, $"Benchmark run with {_applied.Describe()}: {scores.Score:N0} (compute {Rate("compute"):0} GFLOPS, bandwidth {Rate("bandwidth"):0} GB/s), held {held} MHz (highest {highest}) at {(power is double p ? $"{p:0} W" : "? W")}.");
            return new ScoreRun
            {
                Score = scores.Score,
                ComputeRate = Rate("compute"),
                BandwidthRate = Rate("bandwidth"),
                HeldClockMHz = held,
                PeakClockMHz = highest,
                PeakCelsius = hottest,
                Watts = power,
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            // A device lost in the middle of a run is the card failing with the tuning.
            Log.Warn(LogCategory, $"Benchmark run with {_applied.Describe()} failed.", e);
            return new ScoreRun { Passed = false, Problem = $"the benchmark failed: {e.Message}" };
        }
    }

    /// <summary>
    /// After a test or run that passed: a couple of seconds for a driver reset at its very end to reach the event log,
    /// so it's counted against the tuning that caused it rather than missed.
    /// </summary>
    private static void Settle(CancellationToken cancellationToken) => cancellationToken.WaitHandle.WaitOne(SettleTime);

    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    /// <summary>Keeps Windows from sleeping while a test runs (the thread's request ends with the test).</summary>
    private static void KeepAwake(bool on)
    {
        const uint continuous = 0x80000000, systemRequired = 0x00000001;
        _ = SetThreadExecutionState(on ? continuous | systemRequired : continuous);
    }

    // ---- Fans --------------------------------------------------------------------------------------------------------------

    public void SetFanCurve(IReadOnlyList<FanPoint>? curve)
    {
        lock (_gate)
        {
            _fanCurve = curve is null ? null : FanCurves.Normalize(curve, _fans.Min, _fans.Max);
            _lastFan = null;
            _fanReadFailures = 0;
            if (_fanCurve is null || Nvml is null || _fans.Count == 0)
            {
                _fanTimer?.Dispose();
                _fanTimer = null;
                FansToCardLocked();
                return;
            }

            _fanTimer ??= new System.Threading.Timer(_ => FanTick(), null, 0, 1000);
            Log.Info(LogCategory, $"Fan curve on: {string.Join(", ", _fanCurve.Select(p => $"{p.Celsius} °C {p.Percent} %"))}.");
        }
    }

    private void FanTick()
    {
        lock (_gate)
        {
            if (_fanCurve is not { } curve || _nvml is not { } nvml || _disposed)
            {
                return;
            }

            if (nvml.Temperature() is not double celsius)
            {
                if (++_fanReadFailures >= 3)
                {
                    Log.Warn(LogCategory, "The card's temperature can't be read: its fans go back to its own control.");
                    _fanCurve = null;
                    FansToCardLocked();
                }

                return;
            }

            _fanReadFailures = 0;
            int percent = Math.Clamp(FanCurves.Next(curve, celsius, _lastFan), _fans.Min, _fans.Max);
            if (percent == _lastFan)
            {
                return;
            }

            for (int fan = 0; fan < _fans.Count; fan++)
            {
                int result = nvml.SetFan(fan, percent);
                if (result != NvmlControl.Success)
                {
                    Log.Warn(LogCategory, $"Setting the fans failed ({NvmlControl.Describe(result)}): they go back to the card's own control.");
                    _fanCurve = null;
                    FansToCardLocked();
                    return;
                }
            }

            _fansManual = true;
            _lastFan = percent;
        }
    }

    private void FansToCard()
    {
        try
        {
            lock (_gate)
            {
                FansToCardLocked();
            }
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
        }
    }

    private void FansToCardLocked()
    {
        if (!_fansManual || _nvml is not { } nvml)
        {
            return;
        }

        for (int fan = 0; fan < _fans.Count; fan++)
        {
            nvml.DefaultFan(fan);
        }

        _fansManual = false;
        Log.Info(LogCategory, "Fans back to the card's own control.");
    }

    // ---- Driver resets and crashes ----------------------------------------------------------------------------------------

    public void Watch(DateTimeOffset since)
    {
        _ = since; // only new events are watched: crashes before Coreloom started are found by the restart check
        if (_systemWatcher is not null || _disposed)
        {
            return;
        }

        try
        {
            _systemWatcher = new EventLogWatcher(new EventLogQuery("System", PathType.LogName,
                "*[System[(Provider[@Name='Display'] and EventID=4101) or (Provider[@Name='nvlddmkm'] and (EventID=13 or EventID=14 or EventID=153))]]"));
            _systemWatcher.EventRecordWritten += (_, e) => OnSystemEvent(e.EventRecord);
            _systemWatcher.Enabled = true;
            _appWatcher = new EventLogWatcher(new EventLogQuery("Application", PathType.LogName,
                "*[System[Provider[@Name='Application Error'] and EventID=1000]]"));
            _appWatcher.EventRecordWritten += (_, e) => OnApplicationEvent(e.EventRecord);
            _appWatcher.Enabled = true;
            Log.Info(LogCategory, "Watching for driver resets and game crashes.");
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Warn(LogCategory, "Watching the event logs for driver resets failed; the stabilizer only sees crashes at the next start.", e);
        }
    }

    private void OnSystemEvent(EventRecord? record)
    {
        if (record is null)
        {
            return;
        }

        using (record)
        {
            string origin = $"{record.ProviderName} {record.Id}";
            if (record.Id == 4101 && Property(record, 0) is string driver && !CardFaults.IsNvidiaDriver(driver))
            {
                // "Display driver %1 stopped responding": another graphics driver (a processor's built-in graphics, say).
                Log.Info(LogCategory, $"A reset of another graphics driver ({driver}, {origin}): not the NVIDIA card's, so the tuning isn't charged.");
                return;
            }

            Interlocked.Increment(ref _driverResets);
            var at = record.TimeCreated is DateTime t ? new DateTimeOffset(t) : DateTimeOffset.Now;
            Log.Warn(LogCategory, $"Driver reset seen ({origin}) with {_applied.Describe()}.");
            Fault?.Invoke(this, new FaultEvent { Source = FaultSource.DriverReset, At = at, Program = ForegroundGame(), Origin = origin });
        }
    }

    private void OnApplicationEvent(EventRecord? record)
    {
        if (record is null)
        {
            return;
        }

        using (record)
        {
            // Application Error 1000: 0 the program's name, 3 the module it crashed in, 6 the exception code, 10 the program's path.
            string? name = Property(record, 0) as string;
            string? module = Property(record, 3) as string;
            uint? code = Code(Property(record, 6));
            string? path = Property(record, 10) as string;
            if (path is null || !InGameOverlay.IsGame(path, SafeFolders()))
            {
                return;
            }

            var at = record.TimeCreated is DateTime t ? new DateTimeOffset(t) : DateTimeOffset.Now;
            Log.Warn(LogCategory, $"{name} crashed in {module ?? "?"} ({(code is uint c ? $"0x{c:X8}" : "no code")}) with {_applied.Describe()}.");
            Fault?.Invoke(this, new FaultEvent
            {
                Source = FaultSource.ProgramCrash,
                At = at,
                Program = name,
                Module = module,
                ExceptionCode = code,
                IsGame = true,
                Origin = "Application Error 1000",
            });
        }
    }

    private IEnumerable<string> SafeFolders()
    {
        try
        {
            return _libraryFolders().ToList();
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            return [];
        }
    }

    private static string? ForegroundGame()
    {
        try
        {
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out uint pid) == 0)
            {
                return null;
            }

            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName + ".exe";
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    public FaultEvent? UnexpectedRestartSince(DateTimeOffset since)
    {
        long milliseconds = (long)Math.Max(0, (DateTimeOffset.Now - since).TotalMilliseconds);
        if (milliseconds == 0)
        {
            return null;
        }

        try
        {
            // A tuning stays on the card only until the first restart after it was applied, so only that restart can be
            // its doing (Kernel-Power 41 and EventLog 6008 are written as Windows starts again after it).
            var firstStart = FirstStartSince(milliseconds);
            var query = new EventLogQuery("System", PathType.LogName,
                $"*[System[((Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41) or (Provider[@Name='EventLog'] and EventID=6008)) and TimeCreated[timediff(@SystemTime) <= {milliseconds}]]]");
            using var reader = new EventLogReader(query);
            FaultEvent? found = null;
            for (var record = reader.ReadEvent(); record is not null; record = reader.ReadEvent())
            {
                using (record)
                {
                    var at = record.TimeCreated is DateTime t ? new DateTimeOffset(t) : DateTimeOffset.Now;
                    if (firstStart is { } started && at > started + TimeSpan.FromMinutes(10))
                    {
                        continue; // a later restart: the card was back at stock by then
                    }

                    bool kernelPower = record.Id == 41;
                    // Kernel-Power 41's first value is the stop code (0 after a power cut, a hard reset or a freeze).
                    uint? stop = kernelPower ? Code(Property(record, 0), decimalText: true) : null;
                    if (found is null || (kernelPower && found.StopCode is null))
                    {
                        found = new FaultEvent { Source = FaultSource.UnexpectedRestart, At = at, StopCode = stop, Origin = $"{record.ProviderName} {record.Id}" };
                    }
                }
            }

            if (found is not null)
            {
                Log.Warn(LogCategory, $"Windows restarted unexpectedly ({found.Origin}{(found.StopCode is uint c ? $", stop code 0x{c:X}" : "")}).");
            }

            return found;
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException)
        {
            Log.Warn(LogCategory, "Reading the System log for an unexpected restart failed.", e);
            return null;
        }
    }

    /// <summary>When Windows first started after a moment (Kernel-General 12), or null when that isn't known.</summary>
    private static DateTimeOffset? FirstStartSince(long milliseconds)
    {
        try
        {
            var query = new EventLogQuery("System", PathType.LogName,
                $"*[System[Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12 and TimeCreated[timediff(@SystemTime) <= {milliseconds}]]]");
            using var reader = new EventLogReader(query);
            DateTimeOffset? first = null;
            for (var record = reader.ReadEvent(); record is not null; record = reader.ReadEvent())
            {
                using (record)
                {
                    if (record.TimeCreated is DateTime t && (first is null || new DateTimeOffset(t) < first))
                    {
                        first = new DateTimeOffset(t);
                    }
                }
            }

            return first;
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException)
        {
            return null; // not known: every unexpected restart since then counts
        }
    }

    private static object? Property(EventRecord record, int index)
    {
        try
        {
            return record.Properties.Count > index ? record.Properties[index].Value : null;
        }
        catch (EventLogException)
        {
            return null;
        }
    }

    /// <summary>
    /// An exception or stop code, whether the event gives it as a number or as text: Application Error writes hex
    /// ("c0000005"); Kernel-Power's stop code is a decimal number (<paramref name="decimalText"/>; "0x…" is hex either way).
    /// </summary>
    internal static uint? Code(object? value, bool decimalText = false)
    {
        switch (value)
        {
            case uint u:
                return u;
            case int i:
                return unchecked((uint)i);
            case ulong ul:
                return unchecked((uint)ul);
            case long l:
                return unchecked((uint)l);
            case ushort us:
                return us;
            case string text:
            {
                string t = text.Trim();
                var invariant = System.Globalization.CultureInfo.InvariantCulture;
                if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    return uint.TryParse(t[2..], System.Globalization.NumberStyles.HexNumber, invariant, out uint hex) ? hex : null;
                }

                if (decimalText)
                {
                    return uint.TryParse(t, System.Globalization.NumberStyles.None, invariant, out uint dec) ? dec : null;
                }

                return uint.TryParse(t, System.Globalization.NumberStyles.HexNumber, invariant, out uint parsed) ? parsed : null;
            }

            default:
                return null;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _fanTimer?.Dispose();
            _fanTimer = null;
            FansToCardLocked();
        }

        _systemWatcher?.Dispose();
        _appWatcher?.Dispose();
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
}
