using System.Runtime.InteropServices;

namespace Coreloom.App.Overlay;

/// <summary>
/// The parts of the Event Tracing for Windows API (advapi32) a real-time session needs. Struct layouts follow
/// evntrace.h/evntcons.h for 64-bit Windows; <see cref="LayoutIsValid"/> checks the sizes at runtime before anything
/// is started.
/// </summary>
internal static unsafe partial class EtwNative
{
    public const uint ErrorSuccess = 0;
    public const uint ErrorAccessDenied = 5;
    public const uint ErrorNotSupported = 50;
    public const uint ErrorInvalidParameter = 87;
    public const uint ErrorAlreadyExists = 183;
    public const uint ErrorCancelled = 1223;

    public const uint WnodeFlagTracedGuid = 0x00020000;
    public const uint EventTraceRealTimeMode = 0x00000100;
    public const uint EventTraceUseMsFlushTimer = 0x00000010;
    public const uint EventTraceNoPerProcessorBuffering = 0x10000000;
    public const uint EventTraceControlStop = 1;
    public const uint EventControlCodeEnableProvider = 1;
    public const byte TraceLevelInformation = 4;

    // evntprov.h / evntrace.h: an event-id filter handed to EnableTraceEx2 (Windows 8.1 and later).
    public const uint EventFilterTypeEventId = 0x80000200;
    public const uint EventFilterTypePid = 0x80000004;

    /// <summary>EVENT_CONTROL_CODE_CAPTURE_STATE: asks a provider to list what already exists (its "DCStart" events).</summary>
    public const uint EventControlCodeCaptureState = 2;

    /// <summary>EVENT_TRACE_CONTROL_QUERY: a session's counts (events lost among them).</summary>
    public const uint EventTraceControlQuery = 0;
    public const uint EnableTraceParametersVersion2 = 2;
    public const uint EventEnablePropertyIgnoreKeyword0 = 0x00000010;

    public const uint ProcessTraceModeRealTime = 0x00000100;
    public const uint ProcessTraceModeRawTimestamp = 0x00001000;
    public const uint ProcessTraceModeEventRecord = 0x10000000;

    /// <summary>OpenTrace's failure value on 64-bit Windows.</summary>
    public const ulong InvalidProcessTraceHandle = ulong.MaxValue;

    /// <summary>Sizes from the Windows SDK headers (x64).</summary>
    public static bool LayoutIsValid =>
        IntPtr.Size == 8
        && sizeof(EventTraceProperties) == 120
        && sizeof(EventTraceLogfile) == 448
        && sizeof(EventHeader) == 80
        && sizeof(EventRecord) == 112
        && Marshal.OffsetOf<EventRecord>(nameof(EventRecord.UserData)) == 96
        && sizeof(EventExtendedItem) == 16
        && Marshal.OffsetOf<EventTraceLogfile>(nameof(EventTraceLogfile.EventRecordCallback)) == 424
        && Marshal.OffsetOf<EventHeader>(nameof(EventHeader.ProviderId)) == 24
        && sizeof(EventFilterDescriptor) == 16
        && sizeof(EnableTraceParameters) == 48
        && Marshal.OffsetOf<EnableTraceParameters>(nameof(EnableTraceParameters.EnableFilterDesc)) == 32;

    /// <summary>EVENT_FILTER_DESCRIPTOR.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct EventFilterDescriptor
    {
        public ulong Ptr;
        public uint Size;
        public uint Type;
    }

    /// <summary>ENABLE_TRACE_PARAMETERS (version 2).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct EnableTraceParameters
    {
        public uint Version;
        public uint EnableProperty;
        public uint ControlFlags;
        public Guid SourceId;
        public EventFilterDescriptor* EnableFilterDesc;
        public uint FilterDescCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WnodeHeader
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EventTraceProperties
    {
        public WnodeHeader Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EventTraceHeader
    {
        public ushort Size;
        public ushort FieldTypeFlags;
        public uint Version;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid Guid;
        public ulong ProcessorTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EventTrace
    {
        public EventTraceHeader Header;
        public uint InstanceId;
        public uint ParentInstanceId;
        public Guid ParentGuid;
        public IntPtr MofData;
        public uint MofLength;
        public uint ClientContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TimeZoneInformation
    {
        public int Bias;
        public fixed ushort StandardName[32];
        public SystemTime StandardDate;
        public int StandardBias;
        public fixed ushort DaylightName[32];
        public SystemTime DaylightDate;
        public int DaylightBias;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SystemTime
    {
        public ushort Year;
        public ushort Month;
        public ushort DayOfWeek;
        public ushort Day;
        public ushort Hour;
        public ushort Minute;
        public ushort Second;
        public ushort Milliseconds;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TraceLogfileHeader
    {
        public uint BufferSize;
        public uint Version;
        public uint ProviderVersion;
        public uint NumberOfProcessors;
        public long EndTime;
        public uint TimerResolution;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint BuffersWritten;
        public Guid LogInstanceGuid;
        public IntPtr LoggerName;
        public IntPtr LogFileName;
        public TimeZoneInformation TimeZone;
        public long BootTime;
        public long PerfFreq;
        public long StartTime;
        public uint ReservedFlags;
        public uint BuffersLost;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EventTraceLogfile
    {
        public IntPtr LogFileName;
        public IntPtr LoggerName;
        public long CurrentTime;
        public uint BuffersRead;
        public uint ProcessTraceMode;
        public EventTrace CurrentEvent;
        public TraceLogfileHeader LogfileHeader;
        public IntPtr BufferCallback;
        public uint BufferSize;
        public uint Filled;
        public uint EventsLost;
        public IntPtr EventRecordCallback;
        public uint IsKernelTrace;
        public IntPtr Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EventDescriptor
    {
        public ushort Id;
        public byte Version;
        public byte Channel;
        public byte Level;
        public byte Opcode;
        public ushort Task;
        public ulong Keyword;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EventHeader
    {
        public ushort Size;
        public ushort HeaderType;
        public ushort Flags;
        public ushort EventProperty;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid ProviderId;
        public EventDescriptor EventDescriptor;
        public ulong ProcessorTime;
        public Guid ActivityId;
    }

    /// <summary>An EVENT_RECORD: the header, then where the event's data and its extended items are (since 1.9.6 the
    /// counter reads the present's swap chain and NVIDIA's latency markers from them).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct EventRecord
    {
        public EventHeader EventHeader;
        public uint BufferContext;
        public ushort ExtendedDataCount;
        public ushort UserDataLength;
        public IntPtr ExtendedData;
        public IntPtr UserData;
        public IntPtr UserContext;
    }

    /// <summary>EVENT_HEADER_EXTENDED_DATA_ITEM.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct EventExtendedItem
    {
        public ushort Reserved1;
        public ushort ExtType;
        public ushort Reserved2;
        public ushort DataSize;
        public ulong DataPtr;
    }

    /// <summary>EVENT_HEADER_EXT_TYPE_EVENT_SCHEMA_TL: a TraceLogging event's own metadata (its name and fields).</summary>
    public const ushort ExtTypeEventSchemaTl = 11;

    /// <summary>EVENT_HEADER_FLAG_32_BIT_HEADER: the event came from a 32-bit process (pointers are 4 bytes).</summary>
    public const ushort EventHeaderFlag32Bit = 0x0020;

    public const uint EventControlCodeDisableProvider = 0;
    public const byte TraceLevelVerbose = 5;

    [LibraryImport("advapi32.dll", EntryPoint = "StartTraceW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint StartTrace(out ulong sessionHandle, string sessionName, EventTraceProperties* properties);

    [LibraryImport("advapi32.dll", EntryPoint = "ControlTraceW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint ControlTrace(ulong sessionHandle, string? sessionName, EventTraceProperties* properties, uint controlCode);

    [LibraryImport("advapi32.dll")]
    public static partial uint EnableTraceEx2(ulong traceHandle, Guid* providerId, uint controlCode, byte level, ulong matchAnyKeyword,
        ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

    [LibraryImport("advapi32.dll", EntryPoint = "OpenTraceW", SetLastError = true)]
    public static partial ulong OpenTrace(EventTraceLogfile* logfile);

    [LibraryImport("advapi32.dll")]
    public static partial uint ProcessTrace(ulong* handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [LibraryImport("advapi32.dll")]
    public static partial uint CloseTrace(ulong traceHandle);

    /// <summary>Stops a trace session by its name (a session left running by a program that was ended or crashed); returns the status.</summary>
    public static uint StopSessionNamed(string name)
    {
        const int size = 120 + 1024;
        byte* buffer = stackalloc byte[size];
        new Span<byte>(buffer, size).Clear();
        var properties = (EventTraceProperties*)buffer;
        properties->Wnode.BufferSize = size;
        properties->LoggerNameOffset = (uint)sizeof(EventTraceProperties);
        return ControlTrace(0, name, properties, EventTraceControlStop);
    }
}
