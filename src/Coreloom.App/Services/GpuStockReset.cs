using Coreloom.App.Interop;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Settings;
using Coreloom.ViewModels.Services;

namespace Coreloom.App.Services;

/// <summary>
/// Coreloom 1.9.9 removed Overclocking &amp; Undervolting. The driver keeps a tuning (clock offsets, a clock cap, a
/// power limit) and fans set by hand until Windows restarts, so a PC updated from 1.9.6–1.9.8 could keep running a
/// tuning nothing in Coreloom shows any more. The first 1.9.9 start that finds one in the settings puts the card back
/// to stock once: offsets to zero, the cap off, the card's default power limit and its fans back under its own
/// control. Only what Coreloom itself applied is undone (an overclock from another tool is left alone when Coreloom's
/// saved tuning was stock), and then the old section is dropped from the settings.
/// </summary>
internal static class GpuStockReset
{
    private const string LogCategory = "Tuning";

    /// <summary>Runs the reset off the UI thread when the settings say 1.9.6–1.9.8 tuned the card, then forgets the old section.</summary>
    public static void RunOnce(SettingsService settings)
    {
        if (settings.Current.Tuning is not { } retired)
        {
            return;
        }

        if (!retired.NeedsStockReset)
        {
            settings.Update("Tuning", s => s.Tuning = null);
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                Reset(retired);
            }
            catch (Exception ex)
            {
                Log.Warn(LogCategory, "Putting the graphics card back to stock failed.", ex);
            }

            settings.Update("Tuning", s => s.Tuning = null);
        });
    }

    private static void Reset(RetiredTuning retired)
    {
        var nvml = NvmlControl.Open(out string? problem);
        if (nvml is null)
        {
            Log.Info(LogCategory, $"Overclocking & Undervolting was removed in 1.9.9; the saved tuning ({retired.Applied}) wasn't reset: {problem}");
            return;
        }

        var results = new List<string>();
        if (retired.Applied is { IsStock: false } tune)
        {
            if (tune.CoreOffsetMHz != 0)
            {
                results.Add($"core offset {NvmlControl.Describe(nvml.SetCoreOffset(0))}");
            }

            if (tune.MemoryOffsetMHz != 0)
            {
                results.Add($"memory offset {NvmlControl.Describe(nvml.SetMemoryOffset(0))}");
            }

            if (tune.MaxClockMHz > 0)
            {
                results.Add($"clock cap {NvmlControl.Describe(nvml.Cap(0))}");
            }

            if (tune.PowerPercent != 100 && nvml.Power() is { } power && power.Current != power.Default)
            {
                results.Add($"power limit {NvmlControl.Describe(nvml.SetPowerLimit(power.Default))}");
            }
        }

        if (retired.FanCurveEnabled)
        {
            var fans = nvml.Fans();
            for (int fan = 0; fan < fans.Count; fan++)
            {
                nvml.DefaultFan(fan);
            }

            results.Add($"{fans.Count} fans back to the card's own control");
        }

        Log.Info(LogCategory, $"Overclocking & Undervolting was removed in 1.9.9: {nvml.Name} put back to stock from {retired.Applied} ({string.Join(", ", results)}).");
    }
}
