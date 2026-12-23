using System.Diagnostics;
using System.Runtime.InteropServices;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Overlay;
using Coreloom.ViewModels.Overlay;
using static Coreloom.App.Overlay.EtwNative;

namespace Coreloom.App.Overlay;

/// <summary>
/// Measures frame rates without touching the games: a real-time Event Tracing for Windows session listens to the
/// "present" events Windows' graphics runtime emits for every frame a program shows (DXGI for Direct3D 10, 11 and 12, and
/// Direct3D 9), the way PresentMon and the Xbox Game Bar do. Nothing is injected into games, so it is safe with
/// anti-cheat. Needs administrator rights, which Coreloom always has.
/// <para>
/// Vulkan and OpenGL games are counted when the graphics driver presents them through DXGI (NVIDIA's default on
/// recent drivers). Runs only while the overlay shows a frame-rate reading.
/// </para>
/// <para>
/// Since 1.9.5 it asks each provider for its present events only (<see cref="PresentEvents"/>: the analytic "Events"
/// keyword, and an event-id filter so Windows drops the rest before writing them). Up to 1.9.4 it asked for every
/// keyword, so the graphics runtime inside the game also wrote its object, journal and logging events on the game's own
/// threads, every frame, only for them to be thrown away here.
/// </para>
/// </summary>
internal sealed unsafe class EtwFrameRateSource : IFrameRateSource, IDisposable
{
    private const string LogCategory = "Overlay";
    private const string SessionName = "Coreloom-FrameRate";
    private const int PropertiesSize = 120 + 1024; // the struct plus room for the session name

    private readonly FrameRateTracker _tracker = new(Stopwatch.Frequency);

    // Since 1.9.8: which present calls are frames (no test presents, no presents inside presents), as PresentMon decides.
    private readonly PresentCalls _calls = new(Stopwatch.Frequency);
    private long _starts;

    // Since 2.1.0 (and 1.9.6–1.9.7): the frames the game renders itself, from the simulation starts in NVIDIA's Reflex (PC
    // Latency) markers. Listened to only while the overlay shows the real frame rate (WatchReflexMarkers).
    private readonly FrameRateTracker _own = new(Stopwatch.Frequency);
    private bool _reflexWanted;
    private volatile bool _reflexEnabled;
    private long _markers;
    private readonly EventRecordCallback _callback;
    private ulong _session;
    private Guid _sessionGuid;
    private ulong _trace = InvalidProcessTraceHandle;
    private IntPtr _loggerName;
    private Thread? _thread;
    private volatile bool _running;
    private long _events;
    private readonly HashSet<string> _owners = [];

    public EtwFrameRateSource()
    {
        _callback = OnEvent; // kept in a field: native code calls it for as long as the session runs
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void EventRecordCallback(EventRecord* record);

    public bool IsAvailable => _running;

    public string? Problem { get; private set; }

    public bool IsRunning => _running;

    /// <summary>Present events seen since the session started (for the page-shot run's overlay check).</summary>
    internal long EventsSeen => Interlocked.Read(ref _events);

    public FrameRateStats? Get(int processId) => _running ? _tracker.Get(processId, Stopwatch.GetTimestamp()) : null;

    /// <summary>Present calls seen since the session started, frames or not (the overlay check compares the two).</summary>
    internal long StartsSeen => Interlocked.Read(ref _starts);

    /// <summary>Test presents and presents inside other presents left out since the session started (the overlay check).</summary>
    internal (long Tests, long Nested, bool SeesStops) LeftOut => (_calls.TestPresents, _calls.NestedPresents, _calls.SeesStops);

    public int RecentFrameTimes(int processId, Span<double> buffer, out double newestAgeMilliseconds)
    {
        newestAgeMilliseconds = 0;
        return _running ? _tracker.RecentFrameTimes(processId, Stopwatch.GetTimestamp(), buffer, out newestAgeMilliseconds) : 0;
    }

    public FrameRateStats? GetOwn(int processId) => _running && _reflexEnabled ? _own.Get(processId, Stopwatch.GetTimestamp()) : null;

    public int RecentOwnFrameTimes(int processId, Span<double> buffer, out double newestAgeMilliseconds)
    {
        newestAgeMilliseconds = 0;
        return _running && _reflexEnabled ? _own.RecentFrameTimes(processId, Stopwatch.GetTimestamp(), buffer, out newestAgeMilliseconds) : 0;
    }

    /// <summary>Reflex simulation starts seen since the session started (the overlay check and the log).</summary>
    internal long MarkersSeen => Interlocked.Read(ref _markers);

    /// <summary>
    /// Listens to NVIDIA's Reflex markers too. A game with Reflex writes a few small events per frame while anyone
    /// listens, so they're asked for only while the real frame rate is shown.
    /// </summary>
    public void WatchReflexMarkers(bool on)
    {
        lock (_owners)
        {
            _reflexWanted = on;
            if (_running)
            {
                SetReflexProvider(on);
            }
        }
    }

    private void SetReflexProvider(bool on)
    {
        if (on == _reflexEnabled)
        {
            return;
        }

        var id = ReflexMarkers.Provider;
        uint status = on
            ? EnableTraceEx2(_session, &id, EventControlCodeEnableProvider, TraceLevelVerbose, 0, 0, 0, IntPtr.Zero)
            : EnableTraceEx2(_session, &id, EventControlCodeDisableProvider, 0, 0, 0, 0, IntPtr.Zero);
        if (status != ErrorSuccess)
        {
            Log.Warn(LogCategory, $"{(on ? "Listening" : "Stopping to listen")} to NVIDIA Reflex markers failed: {Describe(status)}.");
            return;
        }

        _reflexEnabled = on;
        if (!on)
        {
            _own.Clear();
        }
    }

    /// <summary>
    /// Starts measuring for <paramref name="owner"/> (the overlay, the Gaming page): the session runs while anyone needs
    /// it. Returns false (see <see cref="Problem"/>) when it can't run.
    /// </summary>
    public bool Acquire(string owner)
    {
        lock (_owners)
        {
            _owners.Add(owner);
            return _running || Start();
        }
    }

    /// <summary>Stops measuring for <paramref name="owner"/>; the session stops when nobody needs it any more.</summary>
    public void Release(string owner)
    {
        lock (_owners)
        {
            if (_owners.Remove(owner) && _owners.Count == 0)
            {
                Stop();
            }
        }
    }

    /// <summary>Starts the session (if it isn't running). Returns false and sets <see cref="Problem"/> when it can't.</summary>
    public bool Start()
    {
        if (_running)
        {
            return true;
        }

        if (!LayoutIsValid)
        {
            Fail("Frame rates need 64-bit Windows.");
            return false;
        }

        try
        {
            StopSession(0, SessionName); // a session left behind by a crash would block the name
            _sessionGuid = Guid.NewGuid();
            uint status = StartSession(out _session, _sessionGuid, millisecondFlush: true);
            if (status == ErrorAlreadyExists)
            {
                StopSession(0, SessionName);
                status = StartSession(out _session, _sessionGuid, millisecondFlush: true);
            }

            if (status == ErrorInvalidParameter)
            {
                status = StartSession(out _session, _sessionGuid, millisecondFlush: false); // Windows without millisecond flushing
            }

            if (status != ErrorSuccess)
            {
                Fail(status == ErrorAccessDenied
                    ? "Frame rates need administrator rights."
                    : $"Windows couldn't start frame-rate tracing ({Describe(status)}).");
                return false;
            }

            foreach (var provider in PresentEvents.Providers)
            {
                uint enabled = Enable(_session, _sessionGuid, provider, out bool filtered);
                if (enabled != ErrorSuccess)
                {
                    Log.Warn(LogCategory, $"Enabling the {provider.Name} events failed: {Describe(enabled)}.");
                }
                else if (!filtered)
                {
                    Log.Info(LogCategory, $"The {provider.Name} events are selected by keyword only (this Windows has no event-id filters).");
                }
            }

            _loggerName = Marshal.StringToHGlobalUni(SessionName);
            var logfile = new EventTraceLogfile
            {
                LoggerName = _loggerName,
                ProcessTraceMode = ProcessTraceModeRealTime | ProcessTraceModeEventRecord | ProcessTraceModeRawTimestamp,
                EventRecordCallback = Marshal.GetFunctionPointerForDelegate(_callback),
            };
            _trace = OpenTrace(&logfile);
            if (_trace == InvalidProcessTraceHandle)
            {
                int error = Marshal.GetLastPInvokeError();
                StopSession(_session, null);
                Fail($"Windows couldn't open the frame-rate events ({Describe((uint)error)}).");
                return false;
            }

            _running = true;
            Problem = null;
            Interlocked.Exchange(ref _events, 0);
            Interlocked.Exchange(ref _starts, 0);
            Interlocked.Exchange(ref _markers, 0);
            _tracker.Clear();
            _calls.Clear();
            _own.Clear();
            _reflexEnabled = false;
            if (_reflexWanted)
            {
                SetReflexProvider(true);
            }

            // Below normal: it only counts frames, and must never take a moment from the game it counts.
            _thread = new Thread(Pump) { IsBackground = true, Name = "Coreloom frame rates", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
            Log.Info(LogCategory, "Frame-rate tracing started.");
            return true;
        }
        catch (Exception ex)
        {
            Fail("Frame-rate tracing isn't available on this PC.", ex);
            return false;
        }
    }

    /// <summary>Stops the session; frame rates read as unavailable until it starts again.</summary>
    public void Stop()
    {
        if (!_running && _trace == InvalidProcessTraceHandle)
        {
            return;
        }

        _running = false;
        try
        {
            if (_trace != InvalidProcessTraceHandle)
            {
                CloseTrace(_trace);
                _trace = InvalidProcessTraceHandle;
            }

            StopSession(_session, null);
            _thread?.Join(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            Log.Warn(LogCategory, "Stopping frame-rate tracing failed.", ex);
        }
        finally
        {
            _thread = null;
            if (_loggerName != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_loggerName);
                _loggerName = IntPtr.Zero;
            }

            Log.Info(LogCategory, $"Frame-rate tracing stopped ({Interlocked.Read(ref _events)} frames from {Interlocked.Read(ref _starts)} present calls; {_calls.TestPresents} test presents and {_calls.NestedPresents} presents inside other presents left out{(_calls.SeesStops ? "" : "; no present stops seen")}).");
            _tracker.Clear();
            _own.Clear();
            _reflexEnabled = false;
        }
    }

    public void Dispose() => Stop();

    /// <summary>
    /// Asks <paramref name="provider"/> for its present events only: by keyword, and with an event-id filter where Windows
    /// has them (8.1 and later; <paramref name="filtered"/> false when it only went by keyword).
    /// </summary>
    private static uint Enable(ulong session, Guid sessionGuid, PresentProvider provider, out bool filtered)
    {
        var id = provider.Provider;
        byte[] ids = PresentEvents.EventIdFilter(provider.EventIds);
        fixed (byte* filter = ids)
        {
            var descriptor = new EventFilterDescriptor { Ptr = (ulong)filter, Size = (uint)ids.Length, Type = EventFilterTypeEventId };
            var parameters = new EnableTraceParameters
            {
                Version = EnableTraceParametersVersion2,
                EnableProperty = EventEnablePropertyIgnoreKeyword0,
                SourceId = sessionGuid,
                EnableFilterDesc = &descriptor,
                FilterDescCount = 1,
            };
            uint status = EnableTraceEx2(session, &id, EventControlCodeEnableProvider, TraceLevelInformation, provider.Keywords, provider.Keywords, 0, (IntPtr)(&parameters));
            if (status is not (ErrorInvalidParameter or ErrorNotSupported))
            {
                filtered = status == ErrorSuccess;
                return status;
            }
        }

        filtered = false;
        return EnableTraceEx2(session, &id, EventControlCodeEnableProvider, TraceLevelInformation, provider.Keywords, provider.Keywords, 0, IntPtr.Zero);
    }

    private static uint StartSession(out ulong session, Guid sessionGuid, bool millisecondFlush)
    {
        byte* buffer = stackalloc byte[PropertiesSize];
        new Span<byte>(buffer, PropertiesSize).Clear();
        var properties = (EventTraceProperties*)buffer;
        properties->Wnode.BufferSize = PropertiesSize;
        properties->Wnode.Flags = WnodeFlagTracedGuid;
        properties->Wnode.ClientContext = 1; // performance-counter timestamps
        properties->Wnode.Guid = sessionGuid;
        properties->BufferSize = 64; // KB
        properties->MinimumBuffers = 4;
        properties->MaximumBuffers = 32;
        // One set of buffers keeps events in order; flushing every 50 ms gets frames to the counter and the frame-time
        // graph promptly even when few are drawn (the graph hides the batches behind a short, adaptive delay).
        properties->LogFileMode = EventTraceRealTimeMode | EventTraceNoPerProcessorBuffering | (millisecondFlush ? EventTraceUseMsFlushTimer : 0);
        properties->FlushTimer = millisecondFlush ? 50u : 1u;
        properties->LoggerNameOffset = (uint)sizeof(EventTraceProperties);
        return EtwNative.StartTrace(out session, SessionName, properties);
    }

    private static void StopSession(ulong session, string? name)
    {
        byte* buffer = stackalloc byte[PropertiesSize];
        new Span<byte>(buffer, PropertiesSize).Clear();
        var properties = (EventTraceProperties*)buffer;
        properties->Wnode.BufferSize = PropertiesSize;
        properties->LoggerNameOffset = (uint)sizeof(EventTraceProperties);
        ControlTrace(session, name, properties, EventTraceControlStop);
    }

    private void Pump()
    {
        Coreloom.App.Services.OverheadMeters.Shared.RegisterCurrentThread("Overlay frame counter");
        try
        {
            ulong handle = _trace;
            uint status = ProcessTrace(&handle, 1, IntPtr.Zero, IntPtr.Zero);
            if (status != ErrorSuccess && status != ErrorCancelled && _running)
            {
                Fail($"Frame-rate tracing ended unexpectedly ({Describe(status)}).");
            }
        }
        catch (Exception ex)
        {
            Fail("Frame-rate tracing ended unexpectedly.", ex);
        }
        finally
        {
            _running = false;
        }
    }

    private void OnEvent(EventRecord* record)
    {
        try
        {
            ref EventHeader header = ref record->EventHeader;
            ushort id = header.EventDescriptor.Id;
            if (PresentEvents.IsPresent(header.ProviderId, id))
            {
                // The swap chain is the events' first field (a pointer: 4 bytes from 32-bit games), the flags the second.
                ulong swapChain = 0;
                uint flags = 0;
                if (record->UserData != IntPtr.Zero)
                {
                    bool narrow = (header.Flags & EventHeaderFlag32Bit) != 0;
                    int pointer = narrow ? 4 : 8;
                    if (record->UserDataLength >= pointer)
                    {
                        swapChain = narrow ? *(uint*)record->UserData : *(ulong*)record->UserData;
                    }

                    if (record->UserDataLength >= pointer + 4)
                    {
                        flags = *(uint*)((byte*)record->UserData + pointer);
                    }
                }

                Interlocked.Increment(ref _starts);
                if (_calls.Start(header.ThreadId, header.TimeStamp, PresentEvents.IsTestPresent(header.ProviderId, flags)))
                {
                    _tracker.OnPresent((int)header.ProcessId, header.TimeStamp, swapChain);
                    Interlocked.Increment(ref _events);
                }
            }
            else if (PresentEvents.IsPresentStop(header.ProviderId, id))
            {
                _calls.Stop(header.ThreadId);
            }
            else if (header.ProviderId == ReflexMarkers.Provider)
            {
                OnReflexMarker(record);
            }
        }
        catch
        {
            // Never let an exception unwind into the event-tracing thread.
        }
    }

    /// <summary>A Reflex (PCLStats) event: its simulation starts are the frames the game renders itself.</summary>
    private void OnReflexMarker(EventRecord* record)
    {
        if (record->UserData == IntPtr.Zero || record->UserDataLength < 12)
        {
            return; // init, input, flags and shutdown events carry no marker
        }

        string? name = null;
        var items = (EventExtendedItem*)record->ExtendedData;
        for (int i = 0; items != null && i < record->ExtendedDataCount; i++)
        {
            if (items[i].ExtType == ExtTypeEventSchemaTl && items[i].DataPtr != 0)
            {
                name = ReflexMarkers.EventName(new ReadOnlySpan<byte>((void*)items[i].DataPtr, items[i].DataSize));
                break;
            }
        }

        if (name is not null && !ReflexMarkers.IsMarkerEvent(name))
        {
            return;
        }

        if (ReflexMarkers.Read(new ReadOnlySpan<byte>((void*)record->UserData, record->UserDataLength)) is { Marker: ReflexMarkers.SimulationStart })
        {
            _own.OnPresent((int)record->EventHeader.ProcessId, record->EventHeader.TimeStamp);
            Interlocked.Increment(ref _markers);
        }
    }

    private void Fail(string problem, Exception? ex = null)
    {
        Problem = problem;
        _running = false;
        Log.Warn(LogCategory, problem, ex);
    }

    private static string Describe(uint status) => $"{new System.ComponentModel.Win32Exception((int)status).Message} ({status})";
}
