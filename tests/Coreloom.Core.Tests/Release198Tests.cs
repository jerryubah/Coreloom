using Coreloom.Core.Overlay;

namespace Coreloom.Core.Tests;

/// <summary>1.9.8: FPS counts each frame once (test presents and presents inside presents left out).</summary>
public class Release198Tests
{
    private const long Second = 10_000_000;

    [Fact]
    public void TestPresents_AreNotFrames()
    {
        // A game asks "can my window still be shown?" (DXGI_PRESENT_TEST) before every real present: 104 frames, not 208.
        var calls = new PresentCalls(Second);
        var tracker = new FrameRateTracker(Second);
        long t = 0;
        for (int i = 0; i < 208; i++)
        {
            bool test = i % 2 == 0;
            if (calls.Start(1, t, test))
            {
                tracker.OnPresent(7, t);
            }

            calls.Stop(1);
            t += test ? Second / 2000 : (Second / 104) - (Second / 2000);
        }

        Assert.Equal(104, calls.TestPresents);
        Assert.InRange(tracker.Get(7, t)!.Value.Fps, 100, 106);
    }

    [Fact]
    public void APresentInsideAnother_OnTheSameThread_IsTheSameFrame()
    {
        var calls = new PresentCalls(Second);
        // A layer (ReShade, an interop runtime, Direct3D 9 over DXGI, DXGI's multiplane path) presents inside the game's present.
        Assert.True(calls.Start(1, 0, test: false));
        Assert.False(calls.Start(1, 10, test: false));
        calls.Stop(1);
        calls.Stop(1);
        Assert.Equal(1, calls.NestedPresents);

        // The next frame counts again, and another thread's present is its own frame.
        Assert.True(calls.Start(1, 1000, test: false));
        Assert.True(calls.Start(2, 1001, test: false));
        calls.Stop(2);
        calls.Stop(1);
        Assert.True(calls.SeesStops);
    }

    [Fact]
    public void ALostStop_DoesntSwallowLaterFrames()
    {
        var calls = new PresentCalls(Second);
        Assert.True(calls.Start(1, 0, test: false));
        calls.Stop(9); // stops arrive, just not this one's
        Assert.True(calls.Start(1, Second, test: false)); // a second later: the first call's stop was lost
    }

    [Fact]
    public void WithoutStopEvents_EveryNonTestStartIsAFrame()
    {
        var calls = new PresentCalls(Second);
        int frames = 0;
        for (int i = 0; i < PresentCalls.StopsExpectedAfter * 3; i++)
        {
            frames += calls.Start(1, i * (Second / 100), test: false) ? 1 : 0;
        }

        // While stops were still expected the calls looked nested; after that every start counts again.
        Assert.False(calls.SeesStops);
        Assert.True(frames >= PresentCalls.StopsExpectedAfter * 2, $"{frames}");
    }

    [Fact]
    public void TheTestFlag_IsDxgisOnly_AndStopsAreRecognised()
    {
        Assert.True(PresentEvents.IsTestPresent(PresentEvents.DxgiProvider, 0x1));
        Assert.True(PresentEvents.IsTestPresent(PresentEvents.DxgiProvider, 0x201));
        Assert.False(PresentEvents.IsTestPresent(PresentEvents.DxgiProvider, 0x200));
        Assert.False(PresentEvents.IsTestPresent(PresentEvents.D3D9Provider, 0x1)); // D3DPRESENT_DONOTWAIT still presents
        Assert.True(PresentEvents.IsPresentStop(PresentEvents.DxgiProvider, 43));
        Assert.True(PresentEvents.IsPresentStop(PresentEvents.DxgiProvider, 56));
        Assert.True(PresentEvents.IsPresentStop(PresentEvents.D3D9Provider, 2));
        Assert.False(PresentEvents.IsPresentStop(PresentEvents.DxgiProvider, 42));
        Assert.Contains((ushort)43, PresentEvents.Providers[0].EventIds);
        Assert.Contains((ushort)2, PresentEvents.Providers[1].EventIds);
    }
}
