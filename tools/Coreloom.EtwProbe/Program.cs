using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Coreloom.App.Overlay;
using Coreloom.Core.Overlay;

string game = args[0];
var md = new StringBuilder();
void Say(string s) { Console.WriteLine(s); md.AppendLine(s); }
foreach (string api in new[] { "--d3d12", "" })
{
    foreach (bool skip in new[] { true, false })
    {
        string report = Path.GetFullPath($"scene-{(api == "" ? 11 : 12)}-{skip}.txt");
        var start = new ProcessStartInfo(game, $"--seconds 9 --vsync --scene {api} --out \"{report}\"") { UseShellExecute = false };
        using var process = Process.Start(start)!;
        await Task.Delay(3000);
        EtwGraphicsSource.SkipCapture = skip;
        using var source = new EtwGraphicsSource();
        var counts = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
        var raw = new List<string>();
        source.Seen = (provider, id, version, data) =>
        {
            string name = provider == GraphicsEvents.Direct3D12 ? "D3D12" : provider == GraphicsEvents.Direct3D11 ? "D3D11" : "DXGI";
            counts.AddOrUpdate($"{name} {id} v{version}", 1, (_, n) => n + 1);
            lock (raw) { if (raw.Count < 90) raw.Add(name == "D3D12" && id is 91 or 93 ? Resource(data) : name == "D3D12" && id is 72 or 74 ? Heap(data) : $"{name} {id} {Convert.ToHexString(data[..Math.Min(data.Length, 120)])}"); }
        };
        source.Follow(process.Id);
        for (int i = 1; i <= 4; i++)
        {
            await Task.Delay(1000);
            var s = source.Get(process.Id, (960, 540));
            Say($"{api} skipCapture={skip} after {i}s: events {source.EventsSeen}, lost {source.EventsLost()}, {(s is null ? "null" : $"out {s.Output} render {s.Render} pipelines {s.Pipelines} resources {s.Resources} " + string.Join(", ", s.Memory.Select(m => $"{m.Key} {m.Value / 1048576.0:0.0}")))}");
        }
        Say(string.Join("; ", counts.OrderBy(c => c.Key).Select(c => $"{c.Key}: {c.Value}")));
        if (!skip) foreach (string line in raw) Say("  " + line);
        Say("video memory: " + Kmt.Query(process.Id));
        process.WaitForExit();
        Say(File.Exists(report) ? File.ReadAllText(report) : "no report");
    }
}
File.WriteAllText("etw-probe.md", md.ToString());

static string Resource(ReadOnlySpan<byte> d)
{
    ulong P(ReadOnlySpan<byte> x, int o) => BitConverter.ToUInt64(x[o..]);
    uint U(ReadOnlySpan<byte> x, int o) => BitConverter.ToUInt32(x[o..]);
    return $"resource {P(d, 8):X} dim {U(d, 24)} {P(d, 28)}x{U(d, 36)} depth {U(d, 40)} mips {U(d, 44)} arr {U(d, 48)} planes {U(d, 52)} fmt {U(d, 56)} smp {U(d, 60)} q {U(d, 64)} layout {U(d, 68)} flags 0x{U(d, 72):X} heaptype {U(d, 76)} heap {P(d, 80):X} off {P(d, 88)} align {P(d, 96)} size {P(d, 104)} tiles {U(d, 112)} len {d.Length}";
}

static string Heap(ReadOnlySpan<byte> d) =>
    $"heap {BitConverter.ToUInt64(d[8..]):X} size {BitConverter.ToUInt64(d[16..])} type {BitConverter.ToUInt32(d[32..])} page {BitConverter.ToUInt32(d[36..])} pool {BitConverter.ToUInt32(d[40..])} flags 0x{BitConverter.ToUInt32(d[52..]):X} conjoined {BitConverter.ToUInt64(d[56..]):X} len {d.Length}";

internal static unsafe class Kmt
{
    [StructLayout(LayoutKind.Sequential)] struct AdapterInfo { public uint Adapter, LuidLow; public int LuidHigh; public uint Sources; public int B; }
    [StructLayout(LayoutKind.Sequential)] struct Enum2 { public uint Count; public AdapterInfo* Adapters; }
    [StructLayout(LayoutKind.Sequential)] struct VideoMemory { public IntPtr Process; public uint Adapter; public int Group; public ulong Budget, Usage, Reservation, Available; public uint Physical; }
    [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(Enum2* q);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryVideoMemoryInfo(VideoMemory* q);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, int inherit, uint pid);
    public static string Query(int pid)
    {
        var e = new Enum2();
        int hr = D3DKMTEnumAdapters2(&e);
        var list = new AdapterInfo[Math.Max(1, e.Count)];
        var text = new StringBuilder($"adapters {e.Count} (0x{hr:X8}) size {sizeof(VideoMemory)}");
        fixed (AdapterInfo* p = list)
        {
            e.Adapters = p;
            D3DKMTEnumAdapters2(&e);
        }
        foreach (uint access in new uint[] { 0x400, 0x1000 })
        {
            IntPtr h = OpenProcess(access, 0, (uint)pid);
            foreach (var a in list)
                for (int g = 0; g < 2; g++)
                {
                    var q = new VideoMemory { Process = h, Adapter = a.Adapter, Group = g };
                    int r = D3DKMTQueryVideoMemoryInfo(&q);
                    text.Append($" | access 0x{access:X} luid {a.LuidLow:X} group {g}: 0x{r:X8} budget {q.Budget >> 20} MB usage {q.Usage >> 20} MB");
                }
        }
        return text.ToString();
    }
}
