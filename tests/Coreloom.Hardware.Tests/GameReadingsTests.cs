using System.Diagnostics;
using Coreloom.Hardware.Gaming;

namespace Coreloom.Hardware.Tests;

/// <summary>2.0.1: what the overlay's views read about the game in front, on this Windows with this program as the "game".</summary>
public class GameReadingsTests
{
    [Fact]
    public void ThisProgramsUse_IsMeasured_WithItsBusiestThread()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");

        var sampler = new GameProcessSampler();
        Assert.Null(sampler.Sample(Environment.ProcessId)); // nothing to compare with yet

        using var stop = new CancellationTokenSource();
        var busy = new Thread(() =>
        {
            double x = 1;
            while (!stop.IsCancellationRequested)
            {
                x = Math.Sqrt(x + 1);
            }
        }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        busy.Start();
        Thread.Sleep(1200);
        var read = sampler.Sample(Environment.ProcessId);
        stop.Cancel();
        busy.Join();

        Assert.NotNull(read);
        var use = read.Value;
        Assert.InRange(use.BusiestThread, 50, 100);
        Assert.InRange(use.Cpu, 100.0 / Environment.ProcessorCount * 0.4, 100);
        using var self = Process.GetCurrentProcess();
        Assert.InRange(use.MemoryBytes, self.WorkingSet64 / 10, self.WorkingSet64 * 3);
        Assert.Null(sampler.Sample(int.MaxValue - 3)); // no such program
    }

    [Fact]
    public void GraphicsMemory_ReadsWithoutFailing_AlsoWhereThereIsNone()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");

        using var reader = new GameVideoMemoryReader();
        for (int i = 0; i < 3; i++)
        {
            if (reader.Read(Environment.ProcessId) is { } memory) // null when this program holds none, as here
            {
                Assert.True(memory.Used > 0);
                Assert.True(memory.Budget >= 0 && memory.SharedUsed >= 0 && memory.SharedBudget >= 0);
            }

            Assert.Null(reader.Read(int.MaxValue - 3));
        }
    }
}
