using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Overlay;
using Coreloom.ViewModels.Overlay;

namespace Coreloom.App.Overlay;

/// <summary>
/// The real frame rate with frame generation, and input latency (since 1.9.5), from Intel's PresentMon: its console
/// program ships with Coreloom (<c>PresentMon\PresentMon.exe</c>, MIT, signed by Intel) and runs only while someone needs
/// it (the overlay showing one of these readings), for one program, the game in front, with GPU tracking off. Its CSV
/// rows go to <see cref="FrameInsightTracker"/>.
/// <para>
/// It never outlives Coreloom: it runs in a job object that ends it when Coreloom ends, even after a crash, and its trace
/// session is stopped by name when it is stopped (and at startup, in case one was left behind). Like Coreloom's own
/// frame counter it injects nothing into games; it reads Windows' event tracing.
/// </para>
/// </summary>
internal sealed partial class PresentMonSource : IFrameInsightSource, IDisposable
{
    private const string LogCategory = "PresentMon";
    private const string SessionName = "Coreloom-PresentMon";

    /// <summary>A program has to stay in front this long before PresentMon is started again for it.</summary>
    private static readonly TimeSpan SwitchDelay = TimeSpan.FromSeconds(1);

    /// <summary>Without new frames for this long the readings are cleared (the game paused, minimized or closed).</summary>
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(2.5);

    /// <summary>
    /// PresentMon writes a frame once it knows when it reached the screen, from the graphics kernel's display events. A
    /// PC that doesn't send those (seen on virtual machines without a graphics card) gets no frames at all; when nothing
    /// came this long after the start while the game was drawing, PresentMon is started again without display tracking
    /// (<c>--no_track_display</c>): the frames as the game presents them, without the time each reached the screen.
    /// </summary>
    private static readonly TimeSpan NoDisplayEvents = TimeSpan.FromSeconds(4);

    private readonly FrameInsightTracker _tracker = new();

    // Since 2.1.0: the frames a game renders itself, by their frame types, for their times, lows and graph.
    private readonly FrameRateTracker _own = new(Stopwatch.Frequency);
    private double _clock = double.NaN; // this computer's clock at PresentMon's zero, in ticks
    private string? _generatedType;
    private readonly HashSet<string> _owners = [];
    private readonly object _gate = new();
    private Process? _process;
    private PresentMonCsv _csv = new();
    private int _processId;
    private int _wanted;
    private long _wantedSince;
    private long _lastRow;
    private int _errorLines;
    private long _started;
    private bool _anyRow;
    private bool _trackingDisplay;
    private bool _noDisplayEvents;
    private IntPtr _job;
    private bool _disposed;

    public PresentMonSource()
    {
        // A session left behind by an earlier Coreloom that was ended would keep collecting display events for nobody.
        try
        {
            EtwNative.StopSessionNamed(SessionName);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // not Windows
        }
    }

    /// <summary>Where Coreloom keeps PresentMon: <c>PresentMon\PresentMon.exe</c> next to Coreloom.exe.</summary>
    public static string ExecutablePath => Path.Combine(AppContext.BaseDirectory, "PresentMon", "PresentMon.exe");

    public bool IsAvailable => Problem is null;

    public string? Problem { get; private set; } = File.Exists(ExecutablePath) ? null : MissingProblem;

    private const string MissingProblem = "Input latency needs PresentMon, which isn't in this copy of Coreloom (PresentMon\\PresentMon.exe).";

    /// <summary>The program PresentMon is following (0 when none).</summary>
    public int FollowedProcessId
    {
        get
        {
            lock (_gate)
            {
                return _process is null ? 0 : _processId;
            }
        }
    }

    public FrameInsight? Get(int processId)
    {
        lock (_gate)
        {
            if (_process is null || processId != _processId || Stopwatch.GetElapsedTime(_lastRow) > Stale)
            {
                return null;
            }
        }

        return _tracker.Get(processId);
    }

    public FrameRateStats? GetOwn(int processId) => Get(processId) is { FrameGeneration: true } ? _own.Get(processId, Stopwatch.GetTimestamp()) : null;

    public int RecentOwnFrameTimes(int processId, Span<double> buffer, out double newestAgeMilliseconds) =>
        _own.RecentFrameTimes(processId, Stopwatch.GetTimestamp(), buffer, out newestAgeMilliseconds);

    /// <summary>The type of the generated frames seen last for a program ("Intel XeSS-FG"), or null.</summary>
    public string? GeneratedType(int processId)
    {
        lock (_gate)
        {
            return processId == _processId ? _generatedType : null;
        }
    }

    /// <summary>Starts measuring for <paramref name="owner"/>; PresentMon runs (for the program in front) while anyone needs it.</summary>
    public void Acquire(string owner)
    {
        lock (_gate)
        {
            _owners.Add(owner);
        }
    }

    /// <summary>Stops measuring for <paramref name="owner"/>; PresentMon is stopped when nobody needs it.</summary>
    public void Release(string owner)
    {
        bool stop;
        lock (_gate)
        {
            stop = _owners.Remove(owner) && _owners.Count == 0;
        }

        if (stop)
        {
            StopProcess("no reading needs it");
        }
    }

    /// <summary>True once PresentMon got no frames with display tracking on this PC and runs without it.</summary>
    public bool WithoutDisplayTracking
    {
        get
        {
            lock (_gate)
            {
                return _noDisplayEvents;
            }
        }
    }

    /// <summary>
    /// The program in front (null for Coreloom itself or nothing): PresentMon follows it once it has stayed in front for
    /// a moment. <paramref name="drawing"/> is whether Coreloom's own frame counter sees that program present frames
    /// (null when it isn't counting). Called about twice a second while someone needs the readings.
    /// </summary>
    public void Follow(int? processId, bool? drawing = null)
    {
        int wanted;
        lock (_gate)
        {
            if (_disposed || _owners.Count == 0 || processId is not int pid || pid <= 4)
            {
                return; // with Coreloom in front PresentMon keeps following the game
            }

            if (_process is not null && pid == _processId)
            {
                _wanted = 0;
                if (_anyRow || !_trackingDisplay || drawing == false || Stopwatch.GetElapsedTime(_started) < NoDisplayEvents)
                {
                    return;
                }

                _noDisplayEvents = true; // remembered while Coreloom runs: this PC sends no display events
                Log.Info(LogCategory, $"PresentMon wrote no frames in {NoDisplayEvents.TotalSeconds:0} s while the game was drawing: this PC sends no display events, so it now runs without display tracking.");
                wanted = pid;
            }
            else
            {
                if (pid != _wanted)
                {
                    _wanted = pid;
                    _wantedSince = Stopwatch.GetTimestamp();
                    return;
                }

                if (Stopwatch.GetElapsedTime(_wantedSince) < SwitchDelay)
                {
                    return;
                }

                wanted = pid;
                _wanted = 0;
            }
        }

        StartProcess(wanted);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _owners.Clear();
        }

        StopProcess("Coreloom is closing");
        if (_job != IntPtr.Zero)
        {
            CloseHandle(_job);
            _job = IntPtr.Zero;
        }
    }

    private void StartProcess(int processId)
    {
        StopProcess(null);
        string exe = ExecutablePath;
        if (!File.Exists(exe))
        {
            Problem = MissingProblem;
            return;
        }

        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        bool trackDisplay;
        lock (_gate)
        {
            trackDisplay = !_noDisplayEvents;
        }

        foreach (string argument in Arguments(processId, trackDisplay))
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            var process = new Process { StartInfo = info, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => OnLine(process, e.Data);
            process.ErrorDataReceived += (_, e) => OnError(e.Data);
            process.Exited += (_, _) => OnExited(process);
            lock (_gate)
            {
                _csv = new PresentMonCsv();
                _tracker.Clear();
                _own.Clear();
                _clock = double.NaN;
                _generatedType = null;
                _processId = processId;
                _lastRow = Stopwatch.GetTimestamp();
                _errorLines = 0;
                _started = Stopwatch.GetTimestamp();
                _anyRow = false;
                _trackingDisplay = trackDisplay;
                _process = process;
            }

            process.Start();
            KeepWithCoreloom(process);
            try
            {
                process.PriorityClass = ProcessPriorityClass.BelowNormal; // the game first
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // it already ended
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            Problem = null;
            Log.Info(LogCategory, $"PresentMon started for process {processId}{(trackDisplay ? "" : " (without display tracking)")}.");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            lock (_gate)
            {
                _process = null;
            }

            Problem = "PresentMon couldn't be started, so real FPS and input latency aren't measured.";
            Log.Warn(LogCategory, "Starting PresentMon failed.", e);
        }
    }

    /// <summary>
    /// PresentMon's command line for one program (see third_party/PresentMon/README.md); without display tracking on a PC
    /// that sends no display events (then there is no time on screen, PC Latency or input-to-photon latency).
    /// </summary>
    public static IReadOnlyList<string> Arguments(int processId, bool trackDisplay = true)
    {
        List<string> arguments =
        [
            "--process_id", processId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--output_stdout", "--no_console_stats",
            "--no_track_gpu", // the GPU's busy time per frame isn't shown, and tracking it is the costliest part
            "--track_frame_type", // frames made by XeSS, FSR and AMD Fluid Motion frame generation
            "--track_pc_latency", // NVIDIA Reflex games' own frame markers and PC Latency
            "--session_name", SessionName, "--stop_existing_session",
            "--terminate_on_proc_exit",
        ];
        if (!trackDisplay)
        {
            arguments.Add("--no_track_display");
        }

        return arguments;
    }

    private void StopProcess(string? reason)
    {
        Process? process;
        lock (_gate)
        {
            process = _process;
            _process = null;
            _tracker.Clear();
        }

        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(2000);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // already gone
        }
        finally
        {
            process.Dispose();
        }

        try
        {
            EtwNative.StopSessionNamed(SessionName); // ended without its own clean-up: stop its trace session
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
        }

        if (reason is not null)
        {
            Log.Info(LogCategory, $"PresentMon stopped ({reason}).");
        }
    }

    private void OnLine(Process process, string? line)
    {
        if (line is null)
        {
            return;
        }

        try
        {
            lock (_gate)
            {
                if (!ReferenceEquals(process, _process))
                {
                    return; // an earlier run's last lines
                }

                if (_csv.Read(line) is { } frame)
                {
                    _tracker.Add(frame);
                    _lastRow = Stopwatch.GetTimestamp();
                    CountOwn(frame);
                    _anyRow = true;
                }
            }
        }
        catch (Exception e)
        {
            Log.Warn(LogCategory, "A PresentMon line couldn't be read.", e);
        }
    }

    /// <summary>
    /// Counts the game's own frames (not the generated ones) on this computer's clock: PresentMon's times are its own, and
    /// its lines arrive a little late, so its zero is taken from the line that came soonest after its frame.
    /// </summary>
    private void CountOwn(PresentMonFrame frame)
    {
        double at = frame.Time * Stopwatch.Frequency;
        double zero = _lastRow - at;
        _clock = double.IsNaN(_clock) ? zero : Math.Min(_clock, zero);
        if (frame.IsGenerated)
        {
            _generatedType = frame.FrameType;
        }
        else
        {
            _own.OnPresent(frame.ProcessId, (long)(at + _clock));
        }
    }

    private void OnError(string? line)
    {
        if (string.IsNullOrWhiteSpace(line) || Interlocked.Increment(ref _errorLines) > 12)
        {
            return; // its warnings are logged, but not a flood of them
        }

        Log.Info(LogCategory, line.Trim());
    }

    private void OnExited(Process process)
    {
        int code;
        try
        {
            code = process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            return;
        }

        bool ours;
        lock (_gate)
        {
            ours = ReferenceEquals(process, _process);
            if (ours)
            {
                _process = null;
                _tracker.Clear();
            }
        }

        if (ours)
        {
            // It ends by itself when the game closes (--terminate_on_proc_exit); anything else is a problem worth logging.
            Log.Info(LogCategory, $"PresentMon ended (exit code {code}).");
        }
    }

    /// <summary>Puts PresentMon in a job object that ends it when Coreloom ends, however Coreloom ends.</summary>
    private void KeepWithCoreloom(Process process)
    {
        try
        {
            if (_job == IntPtr.Zero)
            {
                IntPtr job = CreateJobObject(IntPtr.Zero, null);
                if (job == IntPtr.Zero)
                {
                    return;
                }

                var limits = new JobExtendedLimitInformation();
                limits.Basic.LimitFlags = JobObjectLimitKillOnJobClose;
                if (!SetInformationJobObject(job, JobObjectExtendedLimitInformationClass, ref limits, (uint)Marshal.SizeOf<JobExtendedLimitInformation>()))
                {
                    CloseHandle(job);
                    return;
                }

                _job = job;
            }

            if (!AssignProcessToJobObject(_job, process.Handle))
            {
                Log.Info(LogCategory, $"PresentMon couldn't be tied to Coreloom's lifetime (error {Marshal.GetLastPInvokeError()}); it is stopped when Coreloom closes normally.");
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // it already ended
        }
    }

    private const uint JobObjectLimitKillOnJobClose = 0x00002000;
    private const int JobObjectExtendedLimitInformationClass = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct JobBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobExtendedLimitInformation
    {
        public JobBasicLimitInformation Basic;
        public IoCounters Io;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CreateJobObject(IntPtr attributes, string? name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(IntPtr job, int infoClass, ref JobExtendedLimitInformation info, uint length);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);
}
