using Coreloom.Core.Overlay;

namespace Coreloom.ViewModels.Overlay;

/// <summary>
/// A made-up game for the overlay's preview in its settings: 118 FPS with 2× frame generation over 59 real frames, 1440p
/// upscaled to 4K, 12.7 GB of graphics memory. Never shown on the overlay itself.
/// </summary>
internal static class OverlaySample
{
    private const long Gb = 1L << 30;

    public const double CardMemory = 32.0 * (1L << 30);

    public const double CopiedPerSecond = 59 * 2.4 * (1 << 20);

    public static GameFrames Frames { get; } = new(
        new FrameRateStats(118, 8.5, 96, 118, 88, 18.6),
        new FrameRateStats(59, 16.9, 51, 59, 46, 23.4),
        2,
        OwnFrameSource.Reflex);

    public static GameReadings Readings { get; } = new(
        new GameProcessUsage(31, 64, (long)(7.4 * Gb)),
        new GameVideoMemory((long)(12.7 * Gb), (long)(29.6 * Gb), (long)(1.3 * Gb), (long)(31.4 * Gb)),
        new GraphicsSummary((3840, 2160), (2560, 1440), new Dictionary<GraphicsMemoryKind, long>
        {
            [GraphicsMemoryKind.Textures] = (long)(4.9 * Gb),
            [GraphicsMemoryKind.RenderTargets] = (long)(2.6 * Gb),
            [GraphicsMemoryKind.Geometry] = (long)(1.7 * Gb),
            [GraphicsMemoryKind.RayTracing] = (long)(0.9 * Gb),
            [GraphicsMemoryKind.Streamed] = (long)(1.4 * Gb),
        }, 13812, 21_400),
        new GameTechnologies(true, true, false, true, false, false));

    /// <summary>Frames of about 17 ms with a little life in them, and one slow one.</summary>
    public static int FrameTimes(Span<double> buffer)
    {
        int n = Math.Min(buffer.Length, 72);
        for (int i = 0; i < n; i++)
        {
            buffer[i] = 16.9 + (Math.Sin(i * 0.9) * 0.7) + (Math.Sin((i * 2.3) + 1) * 0.45) + (i == 41 ? 6.4 : 0);
        }

        return n;
    }
}
