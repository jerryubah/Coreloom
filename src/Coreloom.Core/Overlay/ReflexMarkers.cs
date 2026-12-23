using System.Text;

namespace Coreloom.Core.Overlay;

/// <summary>
/// NVIDIA's PC Latency ("PCLStats", "Reflex stats") markers, read by Coreloom's own frame counter since 1.9.6 to count
/// the frames a game renders itself. Every game with NVIDIA Reflex writes them (DLSS Frame Generation needs Reflex, so
/// every DLSS FG game does): TraceLogging events named "PCLStatsEvent" or "ReflexStatsEvent" from the provider
/// 0D216F06-82A6-4D49-BC4F-8F38AE56EFAB, each with a Marker (UInt32) and a FrameID (UInt64). A
/// <see cref="SimulationStart"/> marks the start of each frame the game itself makes; frames made by frame generation
/// have none. So the game's real frame rate is the rate of simulation starts, and the present rate divided by it is the
/// frame generation factor, without depending on how a present is matched to its markers (which 1.9.5's PresentMon path
/// relied on, and which missed DLSS FG's out-of-band presents).
/// </summary>
public static class ReflexMarkers
{
    /// <summary>The provider NVIDIA's PCLStats header defines ("PCLStatsTraceLoggingProvider").</summary>
    public static readonly Guid Provider = new("0D216F06-82A6-4D49-BC4F-8F38AE56EFAB");

    public const uint SimulationStart = 0;
    public const uint SimulationEnd = 1;
    public const uint RenderSubmitStart = 2;
    public const uint RenderSubmitEnd = 3;
    public const uint PresentStart = 4;
    public const uint PresentEnd = 5;
    public const uint Ping = 8;
    public const uint OutOfBandPresentStart = 11;

    /// <summary>The marker events' names (the PCLStats and Reflex SDK spellings).</summary>
    public static bool IsMarkerEvent(string? name) => name is "PCLStatsEvent" or "ReflexStatsEvent" or "PCLStatsEventV2" or "ReflexStatsEventV2";

    /// <summary>
    /// The event name in a TraceLogging event's metadata (the EVENT_SCHEMA_TL extended item): a UInt16 size, extension
    /// bytes (each with the high bit set while more follow), then the name as zero-terminated UTF-8. Null when it isn't
    /// readable.
    /// </summary>
    public static string? EventName(ReadOnlySpan<byte> metadata)
    {
        if (metadata.Length < 3)
        {
            return null;
        }

        int size = metadata[0] | (metadata[1] << 8);
        if (size < 3 || size > metadata.Length)
        {
            size = metadata.Length;
        }

        int i = 2;
        while (i < size && (metadata[i] & 0x80) != 0)
        {
            i++; // a chained extension byte
        }

        i++; // the last extension byte
        if (i >= size)
        {
            return null;
        }

        int end = metadata[i..size].IndexOf((byte)0);
        if (end <= 0)
        {
            return null;
        }

        return Encoding.UTF8.GetString(metadata.Slice(i, end));
    }

    /// <summary>
    /// The marker and frame id in a marker event's data (Marker UInt32, then FrameID UInt64, little-endian), or null
    /// when the data is too short.
    /// </summary>
    public static (uint Marker, ulong FrameId)? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12)
        {
            return null;
        }

        uint marker = BitConverter.ToUInt32(data[..4]);
        ulong frame = BitConverter.ToUInt64(data.Slice(4, 8));
        return (marker, frame);
    }

    /// <summary>
    /// The frame generation factor from the present rate and the rate of the game's own frames: none (null) below
    /// 1.4×, else the nearest whole factor, at least 2 (2× DLSS/FSR FG, 3× and 4× multi frame generation).
    /// </summary>
    public static int? Factor(double presentedFps, double renderedFps)
    {
        if (presentedFps <= 0 || renderedFps <= 0)
        {
            return null;
        }

        double ratio = presentedFps / renderedFps;
        return ratio < FrameInsightTracker.FrameGenerationThreshold ? null : Math.Clamp((int)Math.Round(ratio), 2, 8);
    }
}
