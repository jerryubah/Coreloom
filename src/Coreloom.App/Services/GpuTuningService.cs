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
/// <item>Driver resets (Windows' "Display" event 4101 and nvlddmkm errors) and game crashes (Application Error 1000 for
/// a library game) are reported to the stabilizer.</item>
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

    public event EventHandler<InstabilityNotice>? Instability;

    private NvmlControl? Nvml
    {
        get
        {
            if (!_opened)
            {
                _opened = true;
                _nvml = NvmlControl.Open(out _problem);
                if (_nvml is not null)
                {
                    _fans = _nvml.Fans();
                    Log.Info(LogCategory, $"NVML controls for {_nvml.Name}: core offset {Range(_nvml.CoreOffset())}, memory offset {Range(_nvml.MemoryOffset())}, power {(_nvml.Power() is { } p ? $"{p.Min / 1000}–{p.Max / 1000} W (default {p.Default / 1000} W)" : "fixed")}, {_fans.Count} fans ({_fans.Min}–{_fans.Max} %).");
                }
                else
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

        var adapter = GpuBenchmark.Adapters().FirstOrDefault(a => a.VendorId == 0x10DE && !a.IsSoftware);
        if (adapter is null)
        {
            return new TuningTestResult(false, 0, 0, "Direct3D didn't find the NVIDIA card to test.");
        }

        return await Task.Run(() => Test(adapter, seconds, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private TuningTestResult Test(GpuAdapter adapter, int seconds, IProgress<TuningTestProgress>? progress, CancellationToken cancellationToken)
    {
        int resetsBefore = Volatile.Read(ref _driverResets);
        using var load = new GpuStressLoad(adapter) { VerifySeconds = 4 };
        var clocks = new List<int>();
        var watch = Stopwatch.StartNew();
        long workAtWarm = -1;
        double warmAt = 0;
        string? failure = null;
        load.Start();
        try
        {
            while (watch.Elapsed.TotalSeconds < seconds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Thread.Sleep(500);
                double t = watch.Elapsed.TotalSeconds;
                int? clock = Nvml?.CoreClock();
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
                }

                progress?.Report(new TuningTestProgress(Math.Min(1, t / seconds), clock, Nvml?.Temperature(), _milliVolts()));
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
        }

        double elapsed = watch.Elapsed.TotalSeconds - warmAt;
        double work = workAtWarm >= 0 && elapsed > 0 ? (load.Work - workAtWarm) / elapsed : 0;
        clocks.Sort();
        int held = clocks.Count > 0 ? clocks[clocks.Count / 2] : 0;
        failure ??= load.Failure;
        Log.Info(LogCategory, $"Stability test of {_applied.Describe()} for {seconds} s: {(failure is null ? "passed" : $"failed ({failure})")}, {work:0.0} work/s, held {held} MHz.");
        return new TuningTestResult(failure is null, work, held, failure);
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
            Interlocked.Increment(ref _driverResets);
            var at = record.TimeCreated is DateTime t ? new DateTimeOffset(t) : DateTimeOffset.Now;
            Log.Warn(LogCategory, $"Driver reset seen ({record.ProviderName} {record.Id}) with {_applied.Describe()}.");
            Instability?.Invoke(this, new InstabilityNotice(InstabilityKind.DriverReset, at, ForegroundGame()));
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
            // Application Error 1000: property 0 is the program's name, 10 its path.
            string? name = record.Properties.Count > 0 ? record.Properties[0].Value as string : null;
            string? path = record.Properties.Count > 10 ? record.Properties[10].Value as string : null;
            if (path is null || !InGameOverlay.IsGame(path, SafeFolders()))
            {
                return;
            }

            var at = record.TimeCreated is DateTime t ? new DateTimeOffset(t) : DateTimeOffset.Now;
            Log.Warn(LogCategory, $"{name} crashed with {_applied.Describe()}.");
            Instability?.Invoke(this, new InstabilityNotice(InstabilityKind.GameCrash, at, name));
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

    public bool RestartedUnexpectedlySince(DateTimeOffset since)
    {
        long milliseconds = (long)Math.Max(0, (DateTimeOffset.Now - since).TotalMilliseconds);
        if (milliseconds == 0)
        {
            return false;
        }

        try
        {
            var query = new EventLogQuery("System", PathType.LogName,
                $"*[System[((Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41) or (Provider[@Name='EventLog'] and EventID=6008)) and TimeCreated[timediff(@SystemTime) <= {milliseconds}]]]");
            using var reader = new EventLogReader(query);
            using var found = reader.ReadEvent();
            return found is not null;
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException)
        {
            Log.Warn(LogCategory, "Reading the System log for an unexpected restart failed.", e);
            return false;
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

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
}
