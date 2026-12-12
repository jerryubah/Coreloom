namespace Coreloom.Core.Gaming;

/// <summary>
/// 1.9.5's Reflex boost (Windows, NVIDIA): the driver's Ultra low latency mode in the global profile ("Low Latency Mode:
/// Ultra" in the NVIDIA Control Panel), and the library's games that ship Reflex. 1.9.6 removed the boost ("Maximum
/// graphics card performance" is back in its place): <see cref="IsCoreloomsUltra"/> tells whether the driver still holds
/// exactly what the boost wrote, so it can be put back once.
/// </summary>
public static class Reflex
{
    /// <summary>"Maximum pre-rendered frames" (NvApiDriverSettings.h PRERENDERLIMIT_ID): 1 with low latency on, 0 = the app decides (the default).</summary>
    public const uint PreRenderLimit = 0x007BA09E;

    /// <summary>"Ultra Low Latency - Enabled" (the driver's hidden setting, as NVIDIA Profile Inspector names it): 1 on, 0 off.</summary>
    public const uint UltraLowLatencyEnabled = 0x10835000;

    /// <summary>"Ultra Low Latency - CPL State": the Control Panel's Low Latency Mode, 0 Off, 1 On, 2 Ultra.</summary>
    public const uint UltraLowLatencyCplState = 0x0005F543;

    public const uint CplOff = 0;
    public const uint CplOn = 1;
    public const uint CplUltra = 2;

    /// <summary>The settings the boost writes, with their values (off restores each one's default).</summary>
    public static IReadOnlyList<(uint Setting, uint Value)> UltraSettings { get; } =
    [
        (PreRenderLimit, 1),
        (UltraLowLatencyEnabled, 1),
        (UltraLowLatencyCplState, CplUltra),
    ];

    /// <summary>On when the driver is in Ultra low latency mode (its Control Panel state says Ultra and the mode is enabled).</summary>
    public static bool IsUltra(uint? cplState, uint? enabled) => cplState == CplUltra && enabled == 1;

    /// <summary>
    /// True when the driver's three low latency settings are exactly what 1.9.5's Reflex boost wrote (pre-rendered frames 1,
    /// ultra low latency on, Control Panel state Ultra): then 1.9.6 puts the defaults back once.
    /// </summary>
    public static bool IsCoreloomsUltra(uint? preRender, uint? enabled, uint? cplState) =>
        preRender == 1 && IsUltra(cplState, enabled);

    /// <summary>"Ultra", "On" or "Off": the driver's Low Latency Mode as the Control Panel shows it.</summary>
    public static string DescribeMode(uint? cplState, uint? enabled, uint? preRender) =>
        IsUltra(cplState, enabled) ? "Ultra"
        : cplState == CplOn || preRender == 1 ? "On"
        : "Off";

    /// <summary>
    /// Files that show a game ships NVIDIA Reflex: Streamline's Reflex and PC Latency plugins, DLSS Frame Generation (which
    /// needs Reflex and turns it on with itself) and Reflex for Vulkan. Many games build Reflex in without any of them, so
    /// a game without these can still have it.
    /// </summary>
    public static IReadOnlyList<(string File, string Meaning)> Markers { get; } =
    [
        ("sl.reflex.dll", "NVIDIA Reflex"),
        ("sl.pcl.dll", "NVIDIA Reflex"),
        ("NvLowLatencyVk.dll", "NVIDIA Reflex (Vulkan)"),
        ("nvngx_dlssg.dll", "DLSS Frame Generation (with Reflex)"),
    ];

    /// <summary>What a file name says about Reflex, or null.</summary>
    public static string? Meaning(string fileName)
    {
        foreach (var (file, meaning) in Markers)
        {
            if (string.Equals(fileName, file, StringComparison.OrdinalIgnoreCase))
            {
                return meaning;
            }
        }

        return null;
    }

    /// <summary>Folders deep a game's folder is searched, and how many entries at most (a game's own files, not its whole disk).</summary>
    public const int SearchDepth = 4;

    public const int SearchLimit = 25_000;

    /// <summary>
    /// What a game's folder says about Reflex ("DLSS Frame Generation (with Reflex)" wins over "NVIDIA Reflex"), or null
    /// when none of the files is there (or the folder can't be read). Searches <see cref="SearchDepth"/> folders deep and
    /// at most <see cref="SearchLimit"/> entries.
    /// </summary>
    public static string? FindIn(string? folder, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return null;
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = SearchDepth,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
        };
        string? found = null;
        int seen = 0;
        try
        {
            foreach (string path in Directory.EnumerateFiles(folder, "*.dll", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (++seen > SearchLimit)
                {
                    break;
                }

                if (Meaning(Path.GetFileName(path)) is { } meaning)
                {
                    found = meaning;
                    if (meaning.StartsWith("DLSS", StringComparison.Ordinal))
                    {
                        break;
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // a folder that went away or can't be read: what was found so far stands
        }

        return found;
    }
}
