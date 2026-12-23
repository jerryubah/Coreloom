using System.Diagnostics;
using System.Runtime.InteropServices;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Overlay;
using static Coreloom.App.Overlay.EtwNative;

namespace Coreloom.App.Overlay;

/// <summary>
/// What the game in front keeps on the graphics card: the resolution it renders at and shows, its memory by kind and
/// its pipelines, from the events Windows' own Direct3D runtimes write about the objects a program makes
/// (<see cref="GraphicsEvents"/>). Nothing goes into the game: it is a real-time Event Tracing for Windows session, like
/// the frame counter's, so it is as safe with anti-cheat.
/// <para>
/// It costs the game next to nothing: Windows writes these events only for that one program (a process filter) and only
/// when it makes or releases an object, never while it draws. When Coreloom starts following a game, the runtime lists
/// what the game already has once, which is a short burst on a thread of its own. It runs only while the overlay shows
/// one of these readings, and only for a program that has been drawing in front for a moment.
/// </para>
/// </summary>
internal sealed unsafe class EtwGraphicsSource : IDisposable
{
    private const string LogCategory = "Overlay";
    private const string SessionName = "Coreloom-Graphics";
    private const int PropertiesSize = 120 + 1024;

    private readonly EventRecordCallback _callback;
    private readonly object _gate = new();
    private readonly GraphicsObjects _objects = new();
    private ulong _session;
    private Guid _sessionGuid;
    private ulong _trace = InvalidProcessTraceHandle;
    private IntPtr _loggerName;
    private Thread? _thread;
    private volatile bool _running;
    private volatile int _processId;
    private long _started;
    private long _events;
    private bool _logged;
    private bool _failed;

    public EtwGraphicsSource()
    {
        _callback = OnEvent;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void EventRecordCallback(EventRecord* record);

    /// <summary>The program followed now (0 for none).</summary>
    public int ProcessId => _processId;

    /// <summary>Events read since it started following this program (the overlay check).</summary>
    internal long EventsSeen => Interlocked.Read(ref _events);

    /// <summary>The sums for a program, or null while it isn't followed or has said nothing yet.</summary>
    public GraphicsSummary? Get(int processId, (int Width, int Height)? window = null)
    {
        if (!_running || processId != _processId)
        {
            return null;
        }

        var summary = _objects.Summarize(window);
        if (summary is not null && !_logged && Stopwatch.GetElapsedTime(_started) > TimeSpan.FromSeconds(3))
        {
            _logged = true;
            string memory = string.Join(", ", summary.Memory.OrderBy(m => m.Key).Select(m => FormattableString.Invariant($"{m.Key} {m.Value / 1048576.0:0} MB")));
            Log.Info(LogCategory, $"Graphics objects of process {processId}: {summary.Resources} textures and buffers, {summary.Pipelines} pipelines, shows {Text(summary.Output)}, renders {Text(summary.Render)}; {memory} ({EventsSeen} events, {EventsLost()} lost).");
        }

        return summary;
    }

    private static string Text((int Width, int Height)? size) => size is { } s ? $"{s.Width}x{s.Height}" : "unknown";

    /// <summary>Follows a program (null to stop). Called with the program in front once it has been drawing for a moment.</summary>
    public void Follow(int? processId)
    {
        lock (_gate)
        {
            int wanted = processId ?? 0;
            if (wanted == _processId && (wanted == 0 || _running))
            {
                return;
            }

            if (wanted == 0)
            {
                Stop();
                return;
            }

            if (_failed)
            {
                return;
            }

            if (_running)
            {
                Enable(EventControlCodeDisableProvider, 0);
            }
            else if (!Start())
            {
                _failed = true; // said once in the log; the other readings go on without it
                return;
            }

            _objects.Clear();
            Interlocked.Exchange(ref _events, 0);
            _logged = false;
            _started = Stopwatch.GetTimestamp();
            _processId = wanted;
            Enable(EventControlCodeEnableProvider, wanted);
#if PROBE
            if (SkipCapture) { return; }
#endif
            Enable(EventControlCodeCaptureState, wanted);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Stop();
        }
    }

    private void Enable(uint code, int processId)
    {
        foreach (var provider in GraphicsEvents.Providers)
        {
            uint status = Control(provider, code, processId);
            if (status != ErrorSuccess && code != EventControlCodeDisableProvider)
            {
                Log.Warn(LogCategory, $"Asking {provider.Name} about the game's graphics objects failed: {new System.ComponentModel.Win32Exception((int)status).Message} ({status}, step {code}).");
            }
        }
    }

    private uint Control(GraphicsProvider provider, uint code, int processId)
    {
        var id = provider.Provider;
        if (code == EventControlCodeDisableProvider)
        {
            return EnableTraceEx2(_session, &id, code, 0, 0, 0, 0, IntPtr.Zero);
        }

        byte[] ids = PresentEvents.EventIdFilter(provider.EventIds);
        byte[] process = GraphicsEvents.ProcessFilter(processId);
        fixed (byte* idFilter = ids, processFilter = process)
        {
            var descriptors = stackalloc EventFilterDescriptor[2];
            descriptors[0] = new EventFilterDescriptor { Ptr = (ulong)processFilter, Size = (uint)process.Length, Type = EventFilterTypePid };
            descriptors[1] = new EventFilterDescriptor { Ptr = (ulong)idFilter, Size = (uint)ids.Length, Type = EventFilterTypeEventId };
            var parameters = new EnableTraceParameters
            {
                Version = EnableTraceParametersVersion2,
                EnableProperty = EventEnablePropertyIgnoreKeyword0,
                SourceId = _sessionGuid,
                EnableFilterDesc = descriptors,
                FilterDescCount = 2,
            };
            return EnableTraceEx2(_session, &id, code, TraceLevelInformation, provider.AnyKeywords, provider.AllKeywords, 0, (IntPtr)(&parameters));
        }
    }

    private bool Start()
    {
        if (!LayoutIsValid)
        {
            return false;
        }

        try
        {
            StopSessionNamed(SessionName); // one left behind by a crash would block the name
            _sessionGuid = Guid.NewGuid();
            byte* buffer = stackalloc byte[PropertiesSize];
            new Span<byte>(buffer, PropertiesSize).Clear();
            var properties = (EventTraceProperties*)buffer;
            properties->Wnode.BufferSize = PropertiesSize;
            properties->Wnode.Flags = WnodeFlagTracedGuid;
            properties->Wnode.ClientContext = 1;
            properties->Wnode.Guid = _sessionGuid;
            // Room for the one-time list: a big game has tens of thousands of objects, about 200 bytes each.
            properties->BufferSize = 256; // KB
            properties->MinimumBuffers = 4;
            properties->MaximumBuffers = 96;
            properties->LogFileMode = EventTraceRealTimeMode | EventTraceNoPerProcessorBuffering;
            properties->FlushTimer = 1;
            properties->LoggerNameOffset = (uint)sizeof(EventTraceProperties);
            uint status = StartTrace(out _session, SessionName, properties);
            if (status != ErrorSuccess)
            {
                Log.Warn(LogCategory, $"Reading the game's graphics objects isn't available: {new System.ComponentModel.Win32Exception((int)status).Message} ({status}).");
                return false;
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
                StopSessionNamed(SessionName);
                return false;
            }

            _running = true;
            _thread = new Thread(Pump) { IsBackground = true, Name = "Coreloom graphics objects", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or ThreadStateException or OutOfMemoryException)
        {
            Log.Warn(LogCategory, "Reading the game's graphics objects isn't available on this PC.", e);
            return false;
        }
    }

    private void Stop()
    {
        _processId = 0;
        if (!_running && _trace == InvalidProcessTraceHandle)
        {
            return;
        }

        _running = false;
        if (_trace != InvalidProcessTraceHandle)
        {
            CloseTrace(_trace);
            _trace = InvalidProcessTraceHandle;
        }

        StopSessionNamed(SessionName);
        _thread?.Join(TimeSpan.FromSeconds(2));
        _thread = null;
        if (_loggerName != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_loggerName);
            _loggerName = IntPtr.Zero;
        }

        _objects.Clear();
    }

    /// <summary>Events Windows had to drop because they came faster than they were read (the sums would be short).</summary>
    internal uint EventsLost()
    {
        byte* buffer = stackalloc byte[PropertiesSize];
        new Span<byte>(buffer, PropertiesSize).Clear();
        var properties = (EventTraceProperties*)buffer;
        properties->Wnode.BufferSize = PropertiesSize;
        properties->LoggerNameOffset = (uint)sizeof(EventTraceProperties);
        return ControlTrace(_session, null, properties, EventTraceControlQuery) == ErrorSuccess ? properties->EventsLost : 0;
    }

    private void Pump()
    {
        try
        {
            ulong handle = _trace;
            ProcessTrace(&handle, 1, IntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception e)
        {
            Log.Warn(LogCategory, "Reading the game's graphics objects stopped.", e);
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
            if (header.ProcessId != (uint)_processId || record->UserData == IntPtr.Zero)
            {
                return; // the session's own header event, or a program followed before
            }

            Interlocked.Increment(ref _events);
            GraphicsEvents.Read(header.ProviderId, header.EventDescriptor.Id, new ReadOnlySpan<byte>((void*)record->UserData, record->UserDataLength),
                (header.Flags & EventHeaderFlag32Bit) != 0, _objects);
            Seen?.Invoke(header.ProviderId, header.EventDescriptor.Id, header.EventDescriptor.Version, new ReadOnlySpan<byte>((void*)record->UserData, record->UserDataLength));
        }
        catch
        {
            // Never let an exception unwind into the event-tracing thread.
        }
    }

#if PROBE
    public static bool SkipCapture;
#endif

    internal delegate void SeenHandler(Guid provider, ushort id, byte version, ReadOnlySpan<byte> data);

    /// <summary>For checks: every event as it comes.</summary>
    internal SeenHandler? Seen { get; set; }
}
