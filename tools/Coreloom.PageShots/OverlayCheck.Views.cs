using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Coreloom.App.Overlay;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;
using Coreloom.ViewModels;
using Coreloom.ViewModels.Overlay;

namespace Coreloom.PageShots;

/// <summary>
/// 2.1.0: the Compact and Expanded views over a real (small) Direct3D game that makes the objects a game makes (the
/// probe's --scene): what the panel says next to what the game itself says, with pictures of the screen, the hotkey
/// that switches between them, both drawn inside the game, and what reading all of it costs the game.
/// </summary>
internal static partial class OverlayCheck
{
    private static async Task ViewsAsync(string probe, string output, StringBuilder md)
    {
        GameReadingsSource.SettleTime = TimeSpan.FromSeconds(3);
        InGameDrawer.SettleTime = TimeSpan.FromSeconds(3);
        md.AppendLine("## Compact and Expanded over a game (2.1.0)");
        md.AppendLine();
        string game = CopyAsGame(probe);
        foreach (string file in new[] { "nvngx_dlss.dll", "nvngx_dlssg.dll" }) // empty: only the names are looked at
        {
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(game)!, file), string.Empty);
        }

        var data = new SampleData();
        var shell = SampleSettings.Shell(data, new SampleReleases(none: true));
        var settings = data.Settings;
        settings.Update("Overlay", s =>
        {
            s.Overlay.Enabled = true;
            s.Overlay.HasBeenEnabled = true;
            s.Overlay.Hotkey = OverlayHotkey.Default;
            s.Overlay.Revision = OverlaySettings.CurrentRevision;
            s.Overlay.View = OverlayView.Expanded;
            s.Overlay.Suggestions = true;
            s.Overlay.Position = OverlayPosition.TopLeft;
        });
        using var frameRates = new EtwFrameRateSource();
        using var insights = new PresentMonSource();
        var service = new OverlayService(shell, settings, Dispatcher.CurrentDispatcher, frameRates, insights);
        service.Start();
        await Pump(shell, data, 1);
        AllowSetForegroundWindow(-1);
        md.AppendLine("The sensors beside it are sample readings (this machine has no graphics card); everything about the game is measured. "
            + "The game puts empty files named like DLSS's in its folder, so the frame generation is called DLSS here.");
        md.AppendLine();

        foreach (string api in new[] { "12", "11" })
        {
            settings.Update("Overlay", s =>
            {
                s.Overlay.View = OverlayView.Expanded;
                s.Overlay.DrawInsideGames = false;
            });
            string file = Path.Combine(output, $"probe-views-d3d{api}.txt");
            var run = RunProbeAsync(game, $"--seconds 46 --vsync --pcl fg --scene{(api == "12" ? " --d3d12" : "")}", file);
            await Pump(shell, data, 14);
            md.AppendLine($"### Direct3D {api}");
            md.AppendLine();
            foreach (string line in Panel(shell.Overlay))
            {
                md.AppendLine($"- {line}");
            }

            Shoot(output, $"overlay-game-d3d{api}-expanded.png");

            SendKeys(0x11, 0x23); // Ctrl + End, let go at once as a macro key does
            await Pump(shell, data, 3);
            md.AppendLine($"- Ctrl + End: the view is now **{shell.Overlay.View}**; overlay still on: {settings.Current.Overlay.Enabled}.");
            Shoot(output, $"overlay-game-d3d{api}-compact.png");

            settings.Update("Overlay", s => s.Overlay.DrawInsideGames = true);
            for (int i = 0; i < 20 && !service.DrawingInside; i++)
            {
                await Pump(shell, data, 0.5);
            }

            await Pump(shell, data, 2);
            md.AppendLine($"- Drawn inside the game, Compact: **{service.DrawingInside}**; FPS {shell.Overlay.Panel.Fps}, real {shell.Overlay.Panel.RealFps}.");
            Shoot(output, $"overlay-inside-d3d{api}-compact.png");
            SendKeys(0x11, 0x23);
            await Pump(shell, data, 3);
            md.AppendLine($"- Drawn inside the game, {shell.Overlay.View}: **{service.DrawingInside}**.");
            Shoot(output, $"overlay-inside-d3d{api}-expanded.png");

            var result = await run;
            md.AppendLine($"- The game itself: {Get(result, "fps_mean")} FPS shown, every other frame its own; {string.Join(", ", result.Where(r => r.Key.StartsWith("scene", StringComparison.Ordinal)).Select(r => $"{r.Key[6..]} {r.Value}"))}"
                + $"{(result.TryGetValue("error", out string? error) ? $"; error: {error}" : "")}; longest frame {Get(result, "longest_ms")} ms.");
            md.AppendLine();
            await Pump(shell, data, 1);
        }

        await ViewsCostAsync(game, output, md, shell, data);
        await CrowdAsync(game, output, md, shell, data);
        service.Dispose();
        md.AppendLine();
    }

    /// <summary>What the panel says, one line per part.</summary>
    private static IEnumerable<string> Panel(OverlayViewModel overlay)
    {
        var p = overlay.Panel;
        yield return $"**{p.Fps}** FPS, **{p.RealFps}** real FPS; {p.RenderText}{p.OutputText}; {p.GeneratorText}";
        yield return $"{p.FrameTimeLabel} {p.FrameTime} ms; graph marks {p.UpperMark} and {p.LowerMark}; " + string.Join(", ", p.Times.Select(t => $"{t.Label} {t.Number} {t.Rest}".TrimEnd()));
        yield return string.Join("; ", overlay.Groups.Select(g => g.Label + " " + string.Join(", ", g.Values.Where(v => v.IsShown).Select(v => $"{v.Number} {v.Unit}".Trim())))) + "; "
            + string.Join(", ", p.Facts.Select(f => $"{f.Label} {f.Number} {f.Rest}".TrimEnd()));
        yield return $"VRAM {p.VramUsed} {p.VramOf}; " + string.Join(", ", p.MemoryKinds.Select(k => $"{k.Name} {k.Value}"));
        yield return string.Join(", ", p.VideoFacts.Select(f => $"{f.Label} {f.Number} {f.Rest}".TrimEnd())) + $"; pipelines {p.Pipelines}";
        yield return p.HasSuggestion ? $"Suggestion: {p.SuggestionTitle}. {p.SuggestionTip}" : "No suggestion";
    }

    /// <summary>
    /// The game presenting as fast as it can: with nothing, with the readings of the Expanded view measured (no overlay
    /// on screen), and with the whole Expanded view over it. Also its longest frame, which is where the one-time listing
    /// of the game's objects would show.
    /// </summary>
    private static async Task ViewsCostAsync(string game, string output, StringBuilder md, ShellViewModel shell, SampleData data)
    {
        var settings = data.Settings;
        string[] ways = ["nothing", "measuring only", "Compact on screen", "Expanded on screen"];
        var fps = ways.ToDictionary(w => w, _ => new List<double>());
        var longest = ways.ToDictionary(w => w, _ => new List<double>());
        for (int round = 0; round < Rounds; round++)
        {
            foreach (string way in ways)
            {
                settings.Update("Overlay", s =>
                {
                    s.Overlay.Enabled = way.EndsWith("on screen", StringComparison.Ordinal);
                    s.Overlay.DrawInsideGames = false;
                    s.Overlay.View = way == "Compact on screen" ? OverlayView.Compact : OverlayView.Expanded;
                });
                await Pump(shell, data, 0.5);
                using var counter = way == "measuring only" ? new EtwFrameRateSource() : null;
                using var readings = way == "measuring only" ? new GameReadingsSource(() => [], _ => null) : null;
                counter?.Acquire("cost");
                counter?.WatchReflexMarkers(true);
                var run = RunProbeAsync(game, "--seconds 9 --d3d12 --scene", Path.Combine(output, $"probe-views-cost-{Array.IndexOf(ways, way)}-{round}.txt"));
                for (int i = 0; i < 18; i++)
                {
                    await Pump(shell, data, 0.5);
                    if (readings is not null && FindProbe() is int pid and > 0)
                    {
                        readings.Follow(pid, GameNeeds.Usage | GameNeeds.Video | GameNeeds.Graphics | GameNeeds.Technologies | GameNeeds.OwnFrames, (960, 540), drawing: true);
                    }
                }

                var result = await run;
                if (double.TryParse(Get(result, "fps_mean"), NumberStyles.Float, CultureInfo.InvariantCulture, out double mean))
                {
                    fps[way].Add(mean);
                }

                if (double.TryParse(Get(result, "longest_ms"), NumberStyles.Float, CultureInfo.InvariantCulture, out double ms))
                {
                    longest[way].Add(ms);
                }
            }
        }

        md.AppendLine("### What it costs the game");
        md.AppendLine();
        md.AppendLine($"Direct3D 12 on WARP, presenting as fast as it can for 9 s, {Rounds} rounds in turn.");
        md.AppendLine();
        md.AppendLine("| The overlay | Game FPS (median) | Each round | Time it adds to each frame | Longest frame in each round (ms) |");
        md.AppendLine("|---|---|---|---|---|");
        double baseline = Median(fps["nothing"]);
        foreach (string way in ways)
        {
            double median = Median(fps[way]);
            string added = way == "nothing" || baseline <= 0 || median <= 0 ? "—" : $"{(1e6 / median) - (1e6 / baseline):0} µs";
            md.AppendLine($"| {way} | {median:0.0} | {string.Join(", ", fps[way].Select(v => v.ToString("0", CultureInfo.InvariantCulture)))} | {added} | {string.Join(", ", longest[way].Select(v => v.ToString("0.0", CultureInfo.InvariantCulture)))} |");
        }

        md.AppendLine();
    }

    /// <summary>
    /// A game with 40,000 textures that makes and releases one every frame: whether Windows' list of them arrives whole,
    /// how long it takes, and whether the game hitches while it is made.
    /// </summary>
    private static async Task CrowdAsync(string game, string output, StringBuilder md, ShellViewModel shell, SampleData data)
    {
        data.Settings.Update("Overlay", s => s.Overlay.Enabled = false);
        md.AppendLine("### A game with 40,000 textures");
        md.AppendLine();
        foreach (bool measured in new[] { false, true, false, true, false, true })
        {
            string file = Path.Combine(output, $"probe-views-crowd-{(measured ? "measured" : "alone")}.txt");
            using var graphics = measured ? new EtwGraphicsSource() : null;
            var run = RunProbeAsync(game, "--seconds 12 --d3d12 --scene --objects 40000 --vsync", file);
            int pid = 0;
            for (int i = 0; i < 40 && pid == 0; i++)
            {
                await Pump(shell, data, 0.25);
                pid = FindProbe();
            }

            await Pump(shell, data, 6);
            string said = string.Empty;
            if (graphics is not null)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                graphics.Follow(pid);
                double first = 0;
                for (int i = 0; i < 40 && watch.Elapsed.TotalSeconds < 5; i++)
                {
                    await Pump(shell, data, 0.1);
                    if (first == 0 && graphics.Get(pid)?.Resources >= 40_000)
                    {
                        first = watch.Elapsed.TotalSeconds;
                    }
                }

                var summary = graphics.Get(pid);
                said = $"; Coreloom knows {summary?.Resources ?? 0} textures and buffers and {summary?.Pipelines ?? 0} pipelines, all of them after {(first > 0 ? first.ToString("0.0", CultureInfo.InvariantCulture) + " s" : "never")}, {graphics.EventsSeen} events, {graphics.EventsLost()} lost";
            }

            var result = await run;
            md.AppendLine($"- {(measured ? "Followed" : "Alone")}: {Get(result, "fps_mean")} FPS with vsync, longest frame {Get(result, "longest_ms")} ms, {Get(result, "frames_over_50ms")} frames over 50 ms{said}{(result.TryGetValue("error", out string? error) ? $"; error: {error}" : "")}.");
        }

        md.AppendLine();
    }

    private static void Shoot(string output, string name) => ScreenCapture.Save(new Int32Rect(0, 0, 1024, 768), Path.Combine(output, name));

    /// <summary>A key pressed with another held.</summary>
    private static unsafe void SendKeys(ushort held, ushort key)
    {
        byte* inputs = stackalloc byte[160];
        new Span<byte>(inputs, 160).Clear();
        (ushort Key, uint Flags)[] steps = [(held, 0), (key, 0), (key, 2), (held, 2)];
        for (int i = 0; i < steps.Length; i++)
        {
            *(uint*)(inputs + (i * 40)) = 1; // INPUT_KEYBOARD
            *(ushort*)(inputs + (i * 40) + 8) = steps[i].Key;
            *(uint*)(inputs + (i * 40) + 12) = steps[i].Flags;
        }

        SendInput(4, inputs, 40);
    }
}
