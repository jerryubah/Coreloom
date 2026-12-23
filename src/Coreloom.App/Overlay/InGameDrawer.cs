using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;
using Coreloom.Hardware.Native;
using Coreloom.ViewModels.Overlay;

namespace Coreloom.App.Overlay;

/// <summary>One picture of the overlay for a game's frame: premultiplied BGRA, and where its frame-time graph goes.</summary>
internal sealed record InGamePicture(byte[] Pixels, int Width, int Height, (int X, int Y, int Width, int Height)? Graph, uint GraphColor, double GraphOpacity, double Scale, double GraphCorner = 0);

/// <summary>
/// Draws the overlay inside the game in front (since 1.9.6) through Coreloom's overlay DLL (native/overlay): decides
/// whether the game qualifies (<see cref="InGameOverlay.Judge"/>), loads the DLL into it, and hands it the overlay's
/// picture through shared memory ("Local\CoreloomOverlay.&lt;pid&gt;"), with the frame-time graph drawn in at its own
/// pace on a below-normal thread. The DLL draws the picture into each frame the game presents; the overlay's window
/// stays hidden meanwhile, so nothing sits over the game.
/// <para>
/// The DLL is loaded with a message hook on the game's window thread (the way Windows itself offers), or else with a
/// remote LoadLibrary; it pins itself and stays in the game until the game ends, idle whenever Coreloom isn't asking it to
/// draw. It's loaded from a copy in Coreloom's local data folder, so an update can always replace Coreloom's own file.
/// A game that crashes with the overlay inside goes on the overlay's own-window list.
/// </para>
/// </summary>
internal sealed unsafe class InGameDrawer : IDisposable
{
    private const string LogCategory = "Overlay";
    private const uint Magic = 0x564F4C43;
    private const uint Version = 1;
    private const int HeaderSize = 128;
    public const int MaxWidth = 2048;
    public const int MaxHeight = 1536;
    private const long MappingSize = HeaderSize + ((long)MaxWidth * MaxHeight * 4);
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DrawTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan NoFramesTimeout = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();
    private readonly Dictionary<int, Session> _sessions = [];
    private readonly Dictionary<int, (InGameVerdict Verdict, long At)> _verdicts = [];
    private readonly Dictionary<int, Task<Session?>> _loading = [];
    private readonly HashSet<int> _explained = [];
    private readonly IFrameTimeFeed _feed;
    private readonly Func<IEnumerable<string>> _libraryFolders;
    private readonly Action<string> _crashed;
    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEvent _stop = new(false);
    private Session? _active;
    private InGamePicture? _picture;
    private int _pictureVersion;
    private (int X, int Y) _place;
    private bool _visible;
    private int _graphRate = 60;
    private bool _disposed;

    public InGameDrawer(IFrameTimeFeed feed, Func<IEnumerable<string>> libraryFolders, Action<string> crashed)
    {
        _feed = feed;
        _libraryFolders = libraryFolders;
        _crashed = crashed;
        DllPath = PrepareDll();
        _thread = new Thread(Run) { IsBackground = true, Name = "Coreloom in-game overlay", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>The copy of the overlay DLL that's loaded into games, or null when this build has none.</summary>
    public string? DllPath { get; }

    /// <summary>For the overlay check: the DLL's own report for a game (state, API, frames drawn, error).</summary>
    public (int State, int Api, int FramesDrawn, uint Error, int BackWidth, int BackHeight)? Report(int processId)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(processId, out var session))
            {
                return null;
            }

            var h = session.Header;
            return (h->State, (int)h->Api, h->FramesDrawn, h->Error, (int)h->BackWidth, (int)h->BackHeight);
        }
    }

    /// <summary>
    /// Called with the program in front about twice a second (on the UI thread). Returns the verdict for it, Inside only
    /// once the DLL reports it is drawing in that game's frames.
    /// </summary>
    public InGameVerdict Follow(int? processId, IntPtr window, OverlaySettings options, bool wanted)
    {
        Sweep(options);
        if (processId is not int pid || !wanted)
        {
            Activate(null);
            return InGameVerdict.NotAGame;
        }

        if (DllPath is null)
        {
            Activate(null);
            return InGameVerdict.Failed;
        }

        lock (_gate)
        {
            if (_sessions.TryGetValue(pid, out var known))
            {
                var verdict = known.Verdict();
                Activate(verdict is InGameVerdict.Inside or InGameVerdict.Starting ? known : null);
                if (verdict == InGameVerdict.Failed && !known.FailureLogged)
                {
                    known.FailureLogged = true;
                    Log.Warn(LogCategory, $"The overlay couldn't draw inside {known.Program} (state {known.Header->State}, error 0x{known.Header->Error:X8}); it uses its own window there.");
                }

                return verdict;
            }
        }

        if (_loading.TryGetValue(pid, out var loading))
        {
            if (!loading.IsCompleted)
            {
                Activate(null);
                return InGameVerdict.Starting;
            }

            _loading.Remove(pid);
            if (loading.Result is not { } loaded)
            {
                _verdicts[pid] = (InGameVerdict.Failed, Stopwatch.GetTimestamp());
                Activate(null);
                return InGameVerdict.Failed;
            }

            lock (_gate)
            {
                _sessions[pid] = loaded;
            }

            Activate(loaded); // the picture goes in now: the DLL reports drawing after its first frame with it
            return InGameVerdict.Starting;
        }

        // A judgement lasts a few seconds (a game loads its graphics modules a moment after its window appears).
        if (_verdicts.TryGetValue(pid, out var cached) && Stopwatch.GetElapsedTime(cached.At) < TimeSpan.FromSeconds(cached.Verdict == InGameVerdict.NotDirectX ? 5 : 60))
        {
            Activate(null);
            return cached.Verdict;
        }

        // Never while a game starts (1.9.7): its launcher, splash and first graphics set-up come and go then, and some
        // anti-cheat loads late. Judged, and loaded into, only once the process has run for a minute.
        if (!HasRunLongEnough(pid))
        {
            Activate(null);
            return InGameVerdict.Starting;
        }

        var (path, is64, modules, beside) = Inspect(pid);
        var judged = InGameOverlay.Judge(path, is64, modules, beside, SafeLibraryFolders(), options);
        _verdicts[pid] = (judged, Stopwatch.GetTimestamp());
        if (judged != InGameVerdict.Inside)
        {
            Activate(null);
            if (judged is (InGameVerdict.AntiCheat or InGameVerdict.ThirtyTwoBit) && _explained.Add(pid))
            {
                Log.Info(LogCategory, $"The overlay stays its own window over {InGameOverlay.FileName(path ?? "?")}: {judged}.");
            }

            return judged;
        }

        // Loading waits on the game (its window thread, or a thread in it), so it runs off the UI thread.
        string program = path!;
        _loading[pid] = Task.Run(() => Load(pid, program, window));
        Activate(null);
        return InGameVerdict.Starting; // the overlay's window stays until the DLL says it draws
    }

    /// <summary>How long a game runs before the overlay may go inside it (1.9.7; the Windows check shortens it).</summary>
    public static TimeSpan SettleTime { get; set; } = TimeSpan.FromSeconds(60);

    private readonly Dictionary<int, DateTime> _started = [];

    /// <summary>Whether the process has run for <see cref="SettleTime"/> (false when its start can't be read).</summary>
    private bool HasRunLongEnough(int pid)
    {
        if (!_started.TryGetValue(pid, out var started))
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                started = process.StartTime.ToUniversalTime();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
                return false;
            }

            if (_started.Count > 256)
            {
                _started.Clear();
            }

            _started[pid] = started;
        }

        return DateTime.UtcNow - started >= SettleTime;
    }

    /// <summary>The overlay's picture for the active game, where it goes in the game's frame, and whether it shows.</summary>
    public void Publish(InGamePicture? picture, (int X, int Y) place, bool visible, int graphRate)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(picture, _picture))
            {
                _picture = picture;
                _pictureVersion++;
            }

            _place = place;
            _visible = visible;
            _graphRate = graphRate;
        }

        _wake.Set();
    }

    /// <summary>The active game's frame size as the DLL last saw it, or null before its first frame.</summary>
    public (int Width, int Height)? FrameSize
    {
        get
        {
            lock (_gate)
            {
                return _active is { } s && s.Header->BackWidth > 0 ? ((int)s.Header->BackWidth, (int)s.Header->BackHeight) : null;
            }
        }
    }

    private void Activate(Session? session)
    {
        lock (_gate)
        {
            if (ReferenceEquals(session, _active))
            {
                return;
            }

            _active?.Hide(); // the game that left the front: draw nothing in it

            _active = session;
            if (session is not null)
            {
                session.WaitingSince = Stopwatch.GetTimestamp(); // back in front: its first drawn frame is awaited afresh
            }
            _pictureVersion++; // write the picture into the new one
        }

        _wake.Set();
    }

    private IEnumerable<string> SafeLibraryFolders()
    {
        try
        {
            return _libraryFolders().ToList();
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            return [];
        }
    }

    // ---- The program in front -------------------------------------------------------------------------------------

    /// <summary>The program's path, whether it's 64-bit, its loaded modules and what's in its folder and the one above.</summary>
    private static (string? Path, bool Is64Bit, IReadOnlyCollection<string> Modules, IReadOnlyCollection<string> Beside) Inspect(int processId)
    {
        string? path = null;
        bool is64 = false;
        IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, (uint)processId);
        if (process != IntPtr.Zero)
        {
            try
            {
                char* buffer = stackalloc char[1024];
                int size = 1024;
                if (QueryFullProcessImageNameW(process, 0, buffer, ref size))
                {
                    path = new string(buffer, 0, size);
                }

                is64 = IsWow64Process2(process, out ushort processMachine, out _) && processMachine == 0; // not running under WOW64
            }
            finally
            {
                CloseHandle(process);
            }
        }

        var modules = new List<string>();
        IntPtr snapshot = CreateToolhelp32Snapshot(Th32csSnapModule | Th32csSnapModule32, (uint)processId);
        if (snapshot != new IntPtr(-1))
        {
            try
            {
                var entry = new ModuleEntry32 { Size = (uint)sizeof(ModuleEntry32) };
                for (bool more = Module32FirstW(snapshot, ref entry); more && modules.Count < 2000; more = Module32NextW(snapshot, ref entry))
                {
                    modules.Add(new string(entry.ModuleName));
                }
            }
            finally
            {
                CloseHandle(snapshot);
            }
        }

        var beside = new List<string>();
        try
        {
            if (path is not null && Path.GetDirectoryName(path) is { } folder)
            {
                foreach (string dir in new[] { folder, Path.GetDirectoryName(folder) }.OfType<string>())
                {
                    beside.AddRange(Directory.EnumerateFileSystemEntries(dir).Take(400).Select(Path.GetFileName).OfType<string>());
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        return (path, is64, modules, beside);
    }

    // ---- Loading the DLL into a game ------------------------------------------------------------------------------

    /// <summary>
    /// A copy of the overlay DLL named by its contents in Coreloom's local data folder (so the installed file is never
    /// held open by a game and an update can replace it), or the installed file when copying fails; null without one.
    /// </summary>
    private static string? PrepareDll()
    {
        string source = Path.Combine(AppContext.BaseDirectory, "CoreloomOverlay64.dll");
        if (!File.Exists(source))
        {
            Log.Info(LogCategory, "This build has no in-game overlay DLL: the overlay is its own window over games.");
            return null;
        }

        try
        {
            byte[] bytes = File.ReadAllBytes(source);
            string hash = Convert.ToHexString(SHA256.HashData(bytes))[..12].ToLowerInvariant();
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Coreloom", "Overlay");
            Directory.CreateDirectory(folder);
            string copy = Path.Combine(folder, $"CoreloomOverlay64-{hash}.dll");
            if (!File.Exists(copy))
            {
                File.WriteAllBytes(copy + ".tmp", bytes);
                File.Move(copy + ".tmp", copy, overwrite: true);
            }

            foreach (string old in Directory.EnumerateFiles(folder, "CoreloomOverlay64-*.dll").Where(f => !string.Equals(f, copy, StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    File.Delete(old); // fails while a running game still has it: tried again next start
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }

            return copy;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn(LogCategory, "Copying the in-game overlay DLL failed; the installed file is used.", e);
            return source;
        }
    }

    private Session? Load(int processId, string path, IntPtr window)
    {
        var session = Session.Create(processId, InGameOverlay.FileName(path));
        if (session is null)
        {
            Log.Warn(LogCategory, $"The in-game overlay's shared memory for {InGameOverlay.FileName(path)} couldn't be made.");
            return null;
        }

        string method = HookInto(processId, window, session) ? "a window hook" : RemoteLoad(processId) ? "LoadLibrary" : "";
        if (method.Length == 0)
        {
            Log.Warn(LogCategory, $"Loading the overlay into {session.Program} failed; it uses the overlay's own window.");
            session.Dispose();
            return null;
        }

        Log.Info(LogCategory, $"Overlay DLL loaded into {session.Program} (process {processId}) with {method}.");
        return session;
    }

    /// <summary>Has Windows load the DLL into the game with a message hook on its window's thread, then removes the hook.</summary>
    private bool HookInto(int processId, IntPtr window, Session session)
    {
        uint owner = 0;
        uint thread = window != IntPtr.Zero ? GetWindowThreadProcessId(window, out owner) : 0;
        if (thread == 0 || owner != processId)
        {
            return false;
        }

        IntPtr module = LoadLibraryExW(DllPath!, IntPtr.Zero, 0);
        if (module == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            IntPtr procedure = GetProcAddress(module, "CoreloomOverlayHook");
            if (procedure == IntPtr.Zero)
            {
                return false;
            }

            IntPtr hook = SetWindowsHookExW(WhGetMessage, procedure, module, thread);
            if (hook == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                var started = Stopwatch.GetTimestamp();
                while (session.Header->DllVersion == 0 && Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(3))
                {
                    PostThreadMessageW(thread, 0, IntPtr.Zero, IntPtr.Zero); // WM_NULL: the hook runs, and the DLL with it
                    Thread.Sleep(50);
                }

                return session.Header->DllVersion != 0;
            }
            finally
            {
                UnhookWindowsHookEx(hook); // the DLL pinned itself: it stays
            }
        }
        finally
        {
            FreeLibrary(module);
        }
    }

    /// <summary>Loads the DLL with a thread in the game that calls LoadLibraryW (when the hook didn't take).</summary>
    private bool RemoteLoad(int processId)
    {
        IntPtr process = OpenProcess(ProcessCreateThread | ProcessQueryInformation | ProcessVmOperation | ProcessVmWrite | ProcessVmRead, false, (uint)processId);
        if (process == IntPtr.Zero)
        {
            return false;
        }

        IntPtr memory = IntPtr.Zero;
        try
        {
            byte[] name = System.Text.Encoding.Unicode.GetBytes(DllPath! + "\0");
            memory = VirtualAllocEx(process, IntPtr.Zero, (nuint)name.Length, MemCommit | MemReserve, PageReadWrite);
            if (memory == IntPtr.Zero || !WriteProcessMemory(process, memory, name, (nuint)name.Length, out _))
            {
                return false;
            }

            IntPtr loadLibrary = GetProcAddress(GetModuleHandleW("kernel32.dll"), "LoadLibraryW");
            IntPtr thread = CreateRemoteThread(process, IntPtr.Zero, 0, loadLibrary, memory, 0, out _);
            if (thread == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                return WaitForSingleObject(thread, 5000) == 0 && GetExitCodeThread(thread, out uint loaded) && loaded != 0;
            }
            finally
            {
                CloseHandle(thread);
            }
        }
        finally
        {
            if (memory != IntPtr.Zero)
            {
                VirtualFreeEx(process, memory, 0, MemRelease);
            }

            CloseHandle(process);
        }
    }

    /// <summary>Forgets games that ended; one that crashed with the overlay drawn inside it gets the overlay's own window from now on.</summary>
    private void Sweep(OverlaySettings options)
    {
        List<Session>? ended = null;
        lock (_gate)
        {
            foreach (var session in _sessions.Values)
            {
                if (session.HasExited(out uint exitCode))
                {
                    (ended ??= []).Add(session);
                    if (session.Header->FramesDrawn > 0 && InGameOverlay.IsCrash(exitCode))
                    {
                        session.Crashed = true;
                    }
                }
            }

            foreach (var session in ended ?? [])
            {
                _sessions.Remove(session.ProcessId);
                _verdicts.Remove(session.ProcessId);
                if (ReferenceEquals(_active, session))
                {
                    _active = null;
                }
            }
        }

        foreach (var session in ended ?? [])
        {
            if (session.Crashed && !options.WindowOnlyGames.Contains(session.Program, StringComparer.OrdinalIgnoreCase))
            {
                Log.Warn(LogCategory, $"{session.Program} closed unexpectedly while the overlay was drawn inside it; from now on it gets the overlay's own window.");
                _crashed(session.Program);
            }

            lock (_gate)
            {
                session.Dispose(); // under the lock: the drawing thread may be about to write to it
            }
        }

        foreach (var (pid, loading) in _loading.Where(l => l.Value.IsCompleted).ToList())
        {
            var loaded = loading.Result;
            if (loaded is null || loaded.HasExited(out _))
            {
                _loading.Remove(pid); // a game that ended before it was followed again
                loaded?.Dispose();
            }
        }

        if (_verdicts.Count > 64)
        {
            _verdicts.Clear();
            _explained.Clear();
        }
    }

    // ---- Writing the picture --------------------------------------------------------------------------------------

    private void Run()
    {
        Coreloom.App.Services.OverheadMeters.Shared.RegisterCurrentThread("Overlay in game");
        try
        {
            using var timer = new PreciseTimer(_stop, _wake);
            var model = new FrameGraphModel();
            var raster = new FrameGraphRaster();
            uint[] graph = [];
            byte[] frame = [];
            long last = Stopwatch.GetTimestamp();
            long next = last;
            int written = -1;
            Session? writtenTo = null;
            bool graphActive = false;
            while (true)
            {
                int rate;
                lock (_gate)
                {
                    rate = _graphRate;
                }

                long now = Stopwatch.GetTimestamp();
                long interval = (long)(Stopwatch.Frequency * (graphActive ? 1.0 / Math.Max(10, rate) : 0.25));
                next = next + interval > now ? next + interval : now + interval;
                if (timer.WaitUntil(next) == 0)
                {
                    return;
                }

                now = Stopwatch.GetTimestamp();
                double dt = (now - last) / (double)Stopwatch.Frequency;
                last = now;

                Session? session;
                InGamePicture? picture;
                int version;
                (int X, int Y) place;
                bool visible;
                lock (_gate)
                {
                    (session, picture, version, place, visible) = (_active, _picture, _pictureVersion, _place, _visible);
                }

                if (session is null || picture is null || !visible)
                {
                    if (session is not null)
                    {
                        lock (_gate)
                        {
                            session.Hide();
                        }
                    }

                    graphActive = false;
                    model.Clear();
                    continue;
                }

                bool changed = version != written || !ReferenceEquals(session, writtenTo);
                if (picture.Graph is { } g && g.Width > 1 && g.Height > 1)
                {
                    graphActive = model.Update(_feed.Read, _feed.TargetFrameTime, dt, _feed.Scale);
                    if (graph.Length < g.Width * g.Height)
                    {
                        graph = new uint[g.Width * g.Height];
                    }

                    raster.Draw(graph, g.Width, g.Height, model, new FrameGraphLook(picture.GraphColor, picture.GraphOpacity, picture.Scale, picture.GraphCorner));
                    changed = true;
                }
                else
                {
                    graphActive = false;
                }

                if (!changed)
                {
                    continue;
                }

                int size = picture.Width * picture.Height * 4;
                if (frame.Length < size)
                {
                    frame = new byte[size];
                }

                Buffer.BlockCopy(picture.Pixels, 0, frame, 0, size);
                if (picture.Graph is { } r && r.Width > 1 && r.Height > 1)
                {
                    Blend(frame, picture.Width, picture.Height, graph, r);
                }

                lock (_gate)
                {
                    if (!ReferenceEquals(_active, session))
                    {
                        continue; // another game came to the front meanwhile
                    }

                    session.Write(frame, picture.Width, picture.Height, place);
                }

                written = version;
                writtenTo = session;
            }
        }
        catch (Exception e)
        {
            Log.Warn(LogCategory, "The in-game overlay's thread stopped.", e);
        }
    }

    /// <summary>Lays the graph's premultiplied pixels over its place in the picture.</summary>
    private static void Blend(byte[] frame, int width, int height, uint[] graph, (int X, int Y, int Width, int Height) rect)
    {
        for (int y = 0; y < rect.Height; y++)
        {
            int ty = rect.Y + y;
            if (ty < 0 || ty >= height)
            {
                continue;
            }

            for (int x = 0; x < rect.Width; x++)
            {
                int tx = rect.X + x;
                if (tx < 0 || tx >= width)
                {
                    continue;
                }

                uint source = graph[(y * rect.Width) + x];
                uint alpha = source >> 24;
                if (alpha == 0)
                {
                    continue;
                }

                int i = ((ty * width) + tx) * 4;
                uint keep = 255 - alpha;
                frame[i] = (byte)Math.Min(255, (source & 0xFF) + ((frame[i] * keep) + 127) / 255);
                frame[i + 1] = (byte)Math.Min(255, ((source >> 8) & 0xFF) + ((frame[i + 1] * keep) + 127) / 255);
                frame[i + 2] = (byte)Math.Min(255, ((source >> 16) & 0xFF) + ((frame[i + 2] * keep) + 127) / 255);
                frame[i + 3] = (byte)Math.Min(255, alpha + ((frame[i + 3] * keep) + 127) / 255);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _stop.Set();
        _thread.Join(TimeSpan.FromSeconds(2));
        foreach (var loading in _loading.Values)
        {
            if (loading.Wait(TimeSpan.FromSeconds(1)) && loading.Result is { } late)
            {
                late.Dispose();
            }
        }

        _loading.Clear();
        lock (_gate)
        {
            foreach (var session in _sessions.Values)
            {
                session.Dispose(); // the DLLs see their memory go and draw nothing more
            }

            _sessions.Clear();
        }

        _stop.Dispose();
        _wake.Dispose();
    }

    // ---- One game ---------------------------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Header
    {
        public uint Magic;
        public uint Version;
        public int Sequence;
        public uint Visible;
        public uint Width;
        public uint Height;
        public uint Stride;
        public int Anchor;
        public int OffsetX;
        public int OffsetY;
        public fixed uint Reserved0[6];
        public int State;
        public uint Api;
        public uint BackWidth;
        public uint BackHeight;
        public uint BackFormat;
        public int FramesDrawn;
        public uint Error;
        public uint DllVersion;
        public int Heartbeat;
        public fixed uint Reserved1[7];
    }

    private sealed class Session : IDisposable
    {
        private IntPtr _mapping;
        private byte* _view;
        private IntPtr _process;
        private readonly long _loadedAt = Stopwatch.GetTimestamp();

        private Session(int processId, string program, IntPtr mapping, byte* view, IntPtr process)
        {
            ProcessId = processId;
            Program = program;
            _mapping = mapping;
            _view = view;
            _process = process;
        }

        public int ProcessId { get; }

        public string Program { get; }

        public bool Crashed { get; set; }

        public bool FailureLogged { get; set; }

        /// <summary>When it last came to the front (a <see cref="Stopwatch"/> timestamp).</summary>
        public long WaitingSince { get; set; } = Stopwatch.GetTimestamp();

        public Header* Header => (Header*)_view;

        public bool Disposed => _view == null;

        /// <summary>Draw nothing in the game's frames until the next picture.</summary>
        public void Hide()
        {
            if (_view != null)
            {
                Header->Visible = 0;
            }
        }

        public static Session? Create(int processId, string program)
        {
            if (sizeof(Header) != HeaderSize)
            {
                return null;
            }

            // Everyone (the game runs without administrator rights) may read and write it, also at low integrity.
            if (!ConvertStringSecurityDescriptorToSecurityDescriptorW("D:(A;;GA;;;WD)(A;;GA;;;SY)(A;;GA;;;BA)S:(ML;;NW;;;LW)", 1, out IntPtr descriptor, IntPtr.Zero))
            {
                return null;
            }

            try
            {
                var attributes = new SecurityAttributes { Length = sizeof(SecurityAttributes), SecurityDescriptor = descriptor };
                IntPtr mapping = CreateFileMappingW(new IntPtr(-1), ref attributes, PageReadWrite, (uint)(MappingSize >> 32), (uint)MappingSize, $@"Local\CoreloomOverlay.{processId}");
                if (mapping == IntPtr.Zero)
                {
                    return null;
                }

                var view = (byte*)MapViewOfFile(mapping, FileMapAllAccess, 0, 0, 0);
                if (view == null)
                {
                    CloseHandle(mapping);
                    return null;
                }

                var header = (Header*)view;
                header->Magic = Magic;
                header->Version = Version;
                header->Visible = 0;
                IntPtr process = OpenProcess(Synchronize | ProcessQueryLimitedInformation, false, (uint)processId);
                return new Session(processId, program, mapping, view, process);
            }
            finally
            {
                LocalFree(descriptor);
            }
        }

        /// <summary>Inside once the DLL draws in the game's frames; Failed when it reports a fault or never draws.</summary>
        public InGameVerdict Verdict()
        {
            var h = Header;
            if (h->State is 3 or 4)
            {
                return InGameVerdict.Failed;
            }

            var since = Stopwatch.GetElapsedTime(WaitingSince);
            bool presenting = h->DllVersion != 0 && unchecked(Environment.TickCount - h->Heartbeat) is >= 0 and < 1500;
            if (h->State == 2 && presenting)
            {
                return InGameVerdict.Inside;
            }

            if (h->DllVersion == 0 && Stopwatch.GetElapsedTime(_loadedAt) > ReplyTimeout)
            {
                return InGameVerdict.Failed; // the DLL never started in the game
            }

            // Frames go by and none has the overlay in it, or no frame at all came by the hooks for a long while.
            if (h->State != 2 && ((presenting && since > DrawTimeout) || since > NoFramesTimeout))
            {
                return InGameVerdict.Failed;
            }

            return InGameVerdict.Starting;
        }

        public bool HasExited(out uint exitCode)
        {
            exitCode = 0;
            return _process != IntPtr.Zero && WaitForSingleObject(_process, 0) == 0 && GetExitCodeProcess(_process, out exitCode);
        }

        /// <summary>Writes a picture with the sequence lock the DLL reads it by (odd while writing).</summary>
        public void Write(byte[] pixels, int width, int height, (int X, int Y) place)
        {
            if (_view == null || width <= 0 || height <= 0 || width > MaxWidth || height > MaxHeight)
            {
                return;
            }

            var h = Header;
            Interlocked.Increment(ref h->Sequence); // odd: writing
            h->Width = (uint)width;
            h->Height = (uint)height;
            h->Stride = (uint)(width * 4);
            h->Anchor = 0;
            h->OffsetX = place.X;
            h->OffsetY = place.Y;
            fixed (byte* source = pixels)
            {
                Buffer.MemoryCopy(source, _view + HeaderSize, (long)MaxWidth * MaxHeight * 4, (long)width * height * 4);
            }

            Interlocked.Increment(ref h->Sequence); // even: whole
            h->Visible = 1;
        }

        public void Dispose()
        {
            if (_view != null)
            {
                Header->Visible = 0;
                UnmapViewOfFile((IntPtr)_view);
                _view = null;
            }

            if (_mapping != IntPtr.Zero)
            {
                CloseHandle(_mapping);
                _mapping = IntPtr.Zero;
            }

            if (_process != IntPtr.Zero)
            {
                CloseHandle(_process);
                _process = IntPtr.Zero;
            }
        }
    }

    // ---- Windows ------------------------------------------------------------------------------------------------------

    private const uint ProcessCreateThread = 0x0002;
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint Synchronize = 0x00100000;
    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint MemRelease = 0x8000;
    private const uint PageReadWrite = 0x04;
    private const uint FileMapAllAccess = 0x000F001F;
    private const uint Th32csSnapModule = 0x00000008;
    private const uint Th32csSnapModule32 = 0x00000010;
    private const int WhGetMessage = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr SecurityDescriptor;
        public int InheritHandle;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ModuleEntry32
    {
        public uint Size;
        public uint ModuleId;
        public uint ProcessId;
        public uint GlobalUsage;
        public uint ProcessUsage;
        public IntPtr BaseAddress;
        public uint BaseSize;
        public IntPtr Module;
        public fixed char ModuleName[256];
        public fixed char ExePath[260];
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, char* name, ref int size);

    [DllImport("kernel32.dll")]
    private static extern bool IsWow64Process2(IntPtr process, out ushort processMachine, out ushort nativeMachine);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Module32FirstW(IntPtr snapshot, ref ModuleEntry32 entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Module32NextW(IntPtr snapshot, ref ModuleEntry32 entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileMappingW(IntPtr file, ref SecurityAttributes attributes, uint protect, uint sizeHigh, uint sizeLow, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr MapViewOfFile(IntPtr mapping, uint access, uint offsetHigh, uint offsetLow, nuint bytes);

    [DllImport("kernel32.dll")]
    private static extern bool UnmapViewOfFile(IntPtr view);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, uint revision, out IntPtr descriptor, IntPtr size);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);

    [DllImport("kernel32.dll")]
    private static extern bool FreeLibrary(IntPtr module);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    private static extern IntPtr GetProcAddress(IntPtr module, string name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string name);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookExW(int hookType, IntPtr procedure, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessageW(uint threadId, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, nuint size, uint type, uint protect);

    [DllImport("kernel32.dll")]
    private static extern bool VirtualFreeEx(IntPtr process, IntPtr address, nuint size, uint type);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, nuint size, out nuint written);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateRemoteThread(IntPtr process, IntPtr attributes, nuint stackSize, IntPtr start, IntPtr parameter, uint flags, out uint threadId);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll")]
    private static extern bool GetExitCodeThread(IntPtr thread, out uint exitCode);

    [DllImport("kernel32.dll")]
    private static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);
}
