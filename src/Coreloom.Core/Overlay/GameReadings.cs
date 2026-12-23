namespace Coreloom.Core.Overlay;

/// <summary>How much of the processor and memory one program uses.</summary>
/// <param name="Cpu">Share of the whole processor (0–100), as Task Manager shows it.</param>
/// <param name="BusiestThread">Its busiest thread's share of one processor thread (0–100): near 100 that thread can't go faster.</param>
/// <param name="MemoryBytes">Memory only it uses (Task Manager's "Memory").</param>
public readonly record struct GameProcessUsage(double Cpu, double BusiestThread, long MemoryBytes);

/// <summary>A program's graphics memory, in bytes.</summary>
/// <param name="Used">What it holds on the graphics card.</param>
/// <param name="Budget">How much Windows lets it hold there now; past it, Windows moves things to system memory. 0 when unknown.</param>
/// <param name="SharedUsed">What it holds in system memory for the graphics card.</param>
/// <param name="SharedBudget">How much Windows lets it hold there; 0 when unknown.</param>
public readonly record struct GameVideoMemory(long Used, long Budget, long SharedUsed, long SharedBudget);

/// <summary>What Coreloom knows about the game in front, besides its frames.</summary>
/// <param name="Usage">Processor and memory, or null when not measured (yet).</param>
/// <param name="Video">Graphics memory and its budget, or null when not measured.</param>
/// <param name="Graphics">What it holds on the graphics card and the resolution it renders at, or null when not known.</param>
/// <param name="Technologies">What it ships for upscaling and frame generation.</param>
/// <param name="GeneratedType">PresentMon's name for its generated frames, or null.</param>
public sealed record GameReadings(GameProcessUsage? Usage, GameVideoMemory? Video, GraphicsSummary? Graphics, GameTechnologies Technologies, string? GeneratedType = null)
{
    public static GameReadings None { get; } = new(null, null, null, GameTechnologies.None);

    /// <summary>
    /// Graphics memory by kind, with the rest of what the game holds as <see cref="Other"/>. The kinds come from the
    /// objects it made; Windows says how much it holds altogether.
    /// </summary>
    public long Other => Video is { Used: > 0 } video && Graphics is { } graphics ? Math.Max(0, video.Used - graphics.Memory.Values.Sum()) : 0;
}

/// <summary>What the overlay asks to have measured about the game in front.</summary>
[Flags]
public enum GameNeeds
{
    None = 0,

    /// <summary>Its processor and memory use.</summary>
    Usage = 1,

    /// <summary>Its graphics memory and budget.</summary>
    Video = 2,

    /// <summary>Its graphics objects: resolution, memory by kind, pipelines.</summary>
    Graphics = 4,

    /// <summary>What it ships for upscaling and frame generation.</summary>
    Technologies = 8,

    /// <summary>The frames it renders itself.</summary>
    OwnFrames = 16,
}

/// <summary>What holds a game's frame rate back.</summary>
public enum FrameLimitKind
{
    /// <summary>Nothing measured is at its limit.</summary>
    None,
    GraphicsCard,
    Processor,
    GraphicsMemory,
    FrameCap,
    Refresh,
}

/// <summary>What the overlay's optional suggestion goes by.</summary>
public readonly record struct FrameLimitInputs(
    double? GpuLoad,
    double? CpuLoad,
    double? BusiestThread,
    GameVideoMemory? Video,
    double ShownFps,
    int FrameCap,
    int RefreshHz,
    bool Generating,
    double? RenderScale,
    GameTechnologies Technologies);

/// <summary>
/// What limits the frame rate now and what helps, for the overlay's suggestions (off unless turned on). It goes only by
/// what is measured: the graphics card's load, the game's busiest thread, its graphics memory against Windows' budget,
/// and its frame rate against its cap and the screen.
/// </summary>
public static class FrameLimits
{
    public static FrameLimitKind Judge(FrameLimitInputs i)
    {
        if (i.ShownFps <= 0 || i.GpuLoad is not double gpu)
        {
            return FrameLimitKind.None;
        }

        // Over its budget, Windows keeps moving the game's textures out and back: stutters whatever the load says.
        if (i.Video is { Budget: > 0 } video && video.Used >= video.Budget * 0.98)
        {
            return FrameLimitKind.GraphicsMemory;
        }

        if (gpu >= 94)
        {
            return FrameLimitKind.GraphicsCard;
        }

        if (i.FrameCap > 0 && Math.Abs(i.ShownFps - i.FrameCap) <= Math.Max(1.5, i.FrameCap * 0.02))
        {
            return FrameLimitKind.FrameCap;
        }

        if (i.RefreshHz > 0 && Math.Abs(i.ShownFps - i.RefreshHz) <= Math.Max(1, i.RefreshHz * 0.015))
        {
            return FrameLimitKind.Refresh;
        }

        return i.BusiestThread >= 85 || i.CpuLoad >= 92 ? FrameLimitKind.Processor : FrameLimitKind.None;
    }

    public static string Title(FrameLimitKind kind) => kind switch
    {
        FrameLimitKind.GraphicsCard => "GPU is the limit",
        FrameLimitKind.Processor => "CPU is the limit",
        FrameLimitKind.GraphicsMemory => "Graphics memory is the limit",
        FrameLimitKind.FrameCap => "The frame limit is the limit",
        FrameLimitKind.Refresh => "The screen is the limit",
        _ => "Nothing is at its limit",
    };

    /// <summary>One thing to change, in a line or two.</summary>
    public static string Tip(FrameLimitKind kind, FrameLimitInputs i)
    {
        var t = i.Technologies;
        string upscalers = string.Join(" or ", new[] { t.Dlss ? "DLSS" : null, t.Fsr ? "FSR" : null, t.Xess ? "XeSS" : null }.OfType<string>().Take(2));
        bool canGenerate = !i.Generating && (t.DlssFrames || t.FsrFrames || t.XessFrames);
        return kind switch
        {
            FrameLimitKind.GraphicsCard when i.RenderScale is < 0.98 => "Pick a faster upscaling mode, or lower ray tracing and shadows.",
            FrameLimitKind.GraphicsCard when upscalers.Length > 0 => $"Turn on {upscalers}, or lower ray tracing and shadows.",
            FrameLimitKind.GraphicsCard => "Lower the resolution, or ray tracing and shadows.",
            FrameLimitKind.Processor when canGenerate => "Lower crowds, view distance or physics. Frame generation helps here.",
            FrameLimitKind.Processor => "Lower crowds, view distance or physics. A lower resolution won't help.",
            FrameLimitKind.GraphicsMemory => "Lower texture quality; the game is past what Windows gives it.",
            FrameLimitKind.FrameCap => $"The game is held at {i.FrameCap} FPS.",
            FrameLimitKind.Refresh => "VSync or a cap holds the game at your screen's refresh rate.",
            _ => "The game may be holding its own frame rate.",
        };
    }
}
