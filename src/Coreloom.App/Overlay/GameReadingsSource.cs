using System.Diagnostics;
using Coreloom.App.Interop;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Overlay;
using Coreloom.Hardware.Gaming;
using Coreloom.ViewModels.Overlay;

namespace Coreloom.App.Overlay;

/// <summary>
/// What the overlay's Compact and Expanded views show about the game in front besides its frames (since 2.0.1): its use
/// of the processor and memory, its graphics memory and Windows' budget for it, its graphics objects (resolution, what
/// fills the memory, pipelines), and what it ships for upscaling and frame generation.
/// <para>
/// All of it is read from outside: Windows' process list, the graphics kernel, Windows' own Direct3D events and the names
/// of the files in the game's folder. Nothing goes into the game. It is read once a second on a thread that runs below
/// normal priority, only what the readings shown need, and only while the overlay shows them.
/// </para>
/// </summary>
internal sealed class GameReadingsSource : IGameReadingsSource, IDisposable
{
    private const string LogCategory = "Overlay";

    /// <summary>How long a program has to have been drawing in front before its graphics objects are asked for: past its launcher and splash screen.</summary>
    internal static TimeSpan SettleTime { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>With another program in front, the game's objects are still followed this long, so coming back shows them at once.</summary>
    private static readonly TimeSpan KeepTime = TimeSpan.FromMinutes(3);

    private readonly Func<IEnumerable<string>> _libraryFolders;
    private readonly Func<int, string?> _generatedType;
    private readonly GameProcessSampler _usage = new();
    private readonly GameVideoMemoryReader _video = new();
    private readonly EtwGraphicsSource _graphics = new();
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEvent _stop = new(false);
    private Thread? _thread;
    private volatile Published _published = new(0, GameReadings.None);
    private int _processId;
    private GameNeeds _needs;
    private (int Width, int Height)? _window;
    private long _drawingSince;
    private long _leftAt;
    private bool _disposed;

    private sealed record Published(int ProcessId, GameReadings Readings);

    /// <param name="libraryFolders">The library's game folders (called on the reading thread).</param>
    /// <param name="generatedType">PresentMon's name for a program's generated frames, or null.</param>
    public GameReadingsSource(Func<IEnumerable<string>> libraryFolders, Func<int, string?> generatedType)
    {
        _libraryFolders = libraryFolders;
        _generatedType = generatedType;
    }

    /// <summary>For the overlay check.</summary>
    internal EtwGraphicsSource Graphics => _graphics;

    public GameReadings Get(int processId) => _published is { } p && p.ProcessId == processId ? p.Readings : GameReadings.None;

    /// <summary>
    /// The program in front (null for Coreloom itself), what is needed about it, its window's size in pixels and whether
    /// it is drawing frames. Called twice a second while the overlay is up; with nothing needed the reading stops.
    /// </summary>
    public void Follow(int? processId, GameNeeds needs, (int Width, int Height)? window, bool drawing)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            int wanted = processId is int id && needs != GameNeeds.None ? id : 0;
            if (wanted != _processId)
            {
                _processId = wanted;
                _drawingSince = 0;
                _leftAt = Stopwatch.GetTimestamp();
                _wake.Set();
            }

            if (wanted != 0 && drawing)
            {
                _drawingSince = _drawingSince == 0 ? Stopwatch.GetTimestamp() : _drawingSince;
            }

            _needs = needs;
            _window = window;
            if (wanted != 0 && _thread is null)
            {
                _thread = new Thread(Run) { IsBackground = true, Name = "Coreloom game readings", Priority = ThreadPriority.BelowNormal };
                _thread.Start();
            }
        }
    }

    public void Dispose()
    {
        Thread? thread;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            thread = _thread;
        }

        _stop.Set();
        thread?.Join(TimeSpan.FromSeconds(3));
        _graphics.Dispose();
        _video.Dispose();
        _stop.Dispose();
        _wake.Dispose();
    }

    private void Run()
    {
        Coreloom.App.Services.OverheadMeters.Shared.RegisterCurrentThread("Overlay game readings");
        var waits = new WaitHandle[] { _stop, _wake };
        int technologiesOf = 0;
        var technologies = GameTechnologies.None;
        bool failed = false;
        while (WaitHandle.WaitAny(waits, 1000) != 0)
        {
            try
            {
                int processId;
                GameNeeds needs;
                (int, int)? window;
                long drawingSince, leftAt;
                lock (_gate)
                {
                    (processId, needs, window, drawingSince, leftAt) = (_processId, _needs, _window, _drawingSince, _leftAt);
                }

                bool drawing = drawingSince != 0 && Stopwatch.GetElapsedTime(drawingSince) >= SettleTime;
                if (!needs.HasFlag(GameNeeds.Graphics) || (processId != _graphics.ProcessId && !drawing && Stopwatch.GetElapsedTime(leftAt) > KeepTime))
                {
                    _graphics.Follow(null);
                }
                else if (processId != 0 && drawing)
                {
                    _graphics.Follow(processId);
                }

                if (processId == 0)
                {
                    _published = new Published(0, GameReadings.None);
                    continue;
                }

                if (needs.HasFlag(GameNeeds.Technologies) && technologiesOf != processId && drawingSince != 0)
                {
                    technologiesOf = processId;
                    technologies = Technologies(processId);
                }

                _published = new Published(processId, new GameReadings(
                    needs.HasFlag(GameNeeds.Usage) ? _usage.Sample(processId) : null,
                    needs.HasFlag(GameNeeds.Video) && drawingSince != 0 ? _video.Read(processId) : null,
                    _graphics.Get(processId, window),
                    technologiesOf == processId ? technologies : GameTechnologies.None,
                    _generatedType(processId)));
            }
            catch (Exception e)
            {
                if (!failed)
                {
                    failed = true; // once: the overlay goes on with what it has
                    Log.Warn(LogCategory, "Reading about the game in front failed.", e);
                }
            }
        }
    }

    private GameTechnologies Technologies(int processId)
    {
        string? program = GamingNative.ProgramPath(processId);
        string? folder = GameFiles.RootOf(program, _libraryFolders());
        var found = GameFiles.FindIn(folder);
        if (found != GameTechnologies.None)
        {
            string names = string.Join(", ", new[]
            {
                found.Dlss ? "DLSS" : null, found.DlssFrames ? "DLSS Frame Generation" : null, found.Fsr ? "FSR" : null, found.FsrFrames ? "FSR frame generation" : null,
                found.Xess ? "XeSS" : null, found.XessFrames ? "XeSS frame generation" : null,
            }.OfType<string>());
            Log.Info(LogCategory, $"{System.IO.Path.GetFileName(program)} ships {names}.");
        }

        return found;
    }
}
