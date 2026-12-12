namespace Coreloom.Core.Overlay;

/// <summary>Where a real frame rate came from.</summary>
public enum RealFrameSource
{
    /// <summary>Nothing to go by yet.</summary>
    None,

    /// <summary>The game's NVIDIA Reflex markers, counted by Coreloom's own frame counter (since 1.9.6).</summary>
    Reflex,

    /// <summary>PresentMon's frame types or its matched Reflex markers.</summary>
    PresentMon,

    /// <summary>No frame generation found, so every frame shown is the game's own.</summary>
    Shown,
}

/// <summary>The overlay's Real FPS: the frames the game makes itself, the frame generation factor, and the source.</summary>
public readonly record struct RealFrameRate(double? Fps, int? Factor, RealFrameSource Source)
{
    /// <summary>
    /// Works out the real frame rate. In order:
    /// <list type="number">
    /// <item>The game's Reflex markers (every DLSS Frame Generation game has them): the rate of its own frames, and the
    /// shown rate divided by it as the factor.</item>
    /// <item>PresentMon's sums when they found frame generation (FSR, XeSS, AMD Fluid Motion Frames by their frame
    /// types).</item>
    /// <item>Otherwise no frame generation was found and the real rate is the shown one.</item>
    /// </list>
    /// 1.9.5 went by PresentMon alone, which missed DLSS Frame Generation when it couldn't match the generated frames'
    /// out-of-band presents to their markers, and then showed FPS's own number as "real".
    /// </summary>
    /// <param name="shown">The game's frame rate as Coreloom counts it (every frame presented, generated ones too).</param>
    /// <param name="reflex">The rate of the game's Reflex simulation starts, or null without Reflex markers.</param>
    /// <param name="presentMon">PresentMon's sums, or null.</param>
    public static RealFrameRate From(FrameRateStats? shown, FrameRateStats? reflex, FrameInsight? presentMon)
    {
        if (reflex is { Fps: > 0 } own)
        {
            double presented = shown?.Fps ?? presentMon?.DisplayedFps ?? 0;
            int? factor = ReflexMarkers.Factor(presented, own.Fps);
            return factor is int f
                ? new RealFrameRate(own.Fps, f, RealFrameSource.Reflex)
                : new RealFrameRate(presented > 0 ? presented : own.Fps, null, RealFrameSource.Reflex);
        }

        if (presentMon is { FrameGenerationFactor: int pmFactor, RenderedFps: > 0 } insight)
        {
            return new RealFrameRate(insight.RenderedFps, pmFactor, RealFrameSource.PresentMon);
        }

        if (shown is { Fps: > 0 } counted)
        {
            return new RealFrameRate(counted.Fps, null, RealFrameSource.Shown);
        }

        return presentMon is { RenderedFps: > 0 } only
            ? new RealFrameRate(only.RenderedFps, null, RealFrameSource.PresentMon)
            : new RealFrameRate(null, null, RealFrameSource.None);
    }
}
