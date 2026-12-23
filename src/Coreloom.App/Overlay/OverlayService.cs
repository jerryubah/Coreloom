using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Coreloom.App.Views;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;
using Coreloom.ViewModels;
using Coreloom.ViewModels.Overlay;
using Coreloom.ViewModels.Services;

namespace Coreloom.App.Overlay;

/// <summary>
/// Runs the in-game overlay: shows its window over the program in front when it is on, keeps it in its corner of that
/// program's screen, measures frame rates only while a frame-rate reading is shown, and listens for the hotkey (which
/// turns the overlay on and off, also from inside games).
/// <para>
/// It stays out of the game's way: the window is drawn on the processor (never queuing work on the graphics card), the
/// frame-time graph draws from its own low-priority thread, it only claims the top of the screen again when another
/// window has actually covered it, and while a program other than Coreloom is in front Coreloom runs at below-normal
/// priority, so its own work (sensors, the overlay) always gives way to the game's threads.
/// </para>
/// <para>
/// Since 1.9.5 it never fights a game for the top: a window that keeps putting itself back on top gets the top twice a
/// minute at most, then the overlay stays under it (<see cref="TopmostGuard"/>); and while a game runs in exclusive
/// fullscreen (Windows' QUNS_RUNNING_D3D_FULL_SCREEN) the overlay steps aside, unless the user asked for it there
/// (<see cref="OverlaySettings.ShowOverExclusiveFullscreen"/>), because a window over such a game can throw it out of
/// fullscreen or crash it. Up to 1.9.4 it claimed the top every half second it found itself covered.
/// </para>
/// <para>
/// Its place is one of nine on the screen plus a fine-tuning offset, for all games or per game; Shift + the hotkey (or
/// *Move on screen*) lets it be dragged and resized, and where it is dropped is saved. Its size follows the screen it is
/// on when auto-scaling is on.
/// </para>
/// </summary>
internal sealed partial class OverlayService : IDisposable
{
    private const string LogCategory = "Overlay";
    private const string FrameRateOwner = "overlay";

    /// <summary>PresentMon's second reason to run: a game that may generate frames without Reflex markers.</summary>
    private const string RealFpsOwner = "overlay real fps";
    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint MonitorDefaultToPrimary = 1;
    private const uint GwHwndPrev = 3;
    private const int GwlExStyle = -20;
    private const long WsExTopmost = 0x00000008;
    private const int QunsRunningD3DFullScreen = 3;

    private readonly ShellViewModel _shell;
    private readonly SettingsService _settings;
    private readonly Dispatcher _dispatcher;
    private readonly OverlayViewModel _overlay;
    private readonly OverlaySettingsViewModel _card;
    private readonly EtwFrameRateSource _frameRates;
    private readonly PresentMonSource _insights;
    private readonly GameReadingsSource _game;
    private readonly GlobalHotkey _hotkey;
    private readonly DispatcherTimer _timer;
    private readonly int _ownProcessId = Environment.ProcessId;
    private readonly TopmostGuard _guard = new();
    private OverlayWindow? _window;
    private int _lastProgramId;
    private string? _lastProgram;
    private IntPtr _lastForeground;
    private bool _countingFrames;
    private bool _hiddenForFullscreen;
    private InGameDrawer? _inGame;
    private InGameRenderer? _renderer;
    private bool _drawingInside;
    private string? _insideLogged;
    private string? _yieldLogged;
    private string? _fullscreenLogged;
    private bool _disposed;

    /// <summary>For the page-shot run's overlay check: times the top was claimed again, and times the overlay stayed under a window.</summary>
    internal int Claims { get; private set; }

    internal int Yields { get; private set; }

    /// <summary>How the hotkey listens ("raw input", "keyboard hook" or null).</summary>
    internal string? HotkeyMethod => _hotkey.Method;

    /// <summary>For the overlay check: what draws the overlay inside games (null until it was first needed).</summary>
    internal InGameDrawer? InGame => _inGame;

    /// <summary>For the overlay check: the overlay is drawn inside the game in front right now (its window is hidden).</summary>
    internal bool DrawingInside => _drawingInside;

    public OverlayService(ShellViewModel shell, SettingsService settings, Dispatcher dispatcher, EtwFrameRateSource frameRates, PresentMonSource insights)
    {
        _frameRates = frameRates;
        _insights = insights;
        _shell = shell;
        _settings = settings;
        _dispatcher = dispatcher;
        _overlay = shell.Overlay;
        _card = shell.Gaming.OverlaySettings;
        _overlay.FrameRates = _frameRates;
        _overlay.FrameInsights = _insights;
        _game = new GameReadingsSource(() => _libraryFolders, _insights.GeneratedType);
        _overlay.GameReadings = _game;
        _hotkey = new GlobalHotkey(() => _dispatcher.BeginInvoke(Toggle), () => _dispatcher.BeginInvoke(ToggleMoving), () => _dispatcher.BeginInvoke(SwitchView));
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => Tick();

        settings.Changed += OnSettingsChanged;
        _overlay.PropertyChanged += OnOverlayChanged;
        _card.PropertyChanged += OnCardChanged;
    }

    public void Start() => Apply();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
        _overlay.PropertyChanged -= OnOverlayChanged;
        _card.PropertyChanged -= OnCardChanged;
        _timer.Stop();
        Yield(false);
        _hotkey.Dispose();
        _frameRates.Release(FrameRateOwner);
        _insights.Release(FrameRateOwner);
        _insights.Release(RealFpsOwner);
        _game.Dispose();
        _inGame?.Dispose();
        _inGame = null;
        _window?.Close();
        _window = null;
    }

    private OverlaySettings Options => _settings.Current.Overlay;

    private void OnSettingsChanged(string section)
    {
        if (section is "Overlay" or "All")
        {
            Apply();
        }
    }

    private void OnOverlayChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(OverlayViewModel.HasContent) or nameof(OverlayViewModel.NeedsFrameRates) or nameof(OverlayViewModel.NeedsFrameInsight) or nameof(OverlayViewModel.View))
        {
            Apply();
        }
        else if (e.PropertyName is nameof(OverlayViewModel.IsMoving))
        {
            _window?.SetMovable(_overlay.IsMoving);
            Log.Info(LogCategory, _overlay.IsMoving ? "Overlay can be moved and resized." : "Overlay placed.");
            Place();
        }
    }

    /// <summary>Shift + the hotkey: lets the overlay be dragged and resized (turning it on if it's off), or finishes.</summary>
    private void ToggleMoving()
    {
        if (_disposed)
        {
            return;
        }

        if (!Options.Enabled)
        {
            _settings.Update("Overlay", s =>
            {
                s.Overlay.Enabled = true;
                s.Overlay.HasBeenEnabled = true;
            });
        }

        _overlay.IsMoving = !_overlay.IsMoving;
    }

    /// <summary>Ctrl + the hotkey: Compact ↔ Expanded (only while the overlay is up).</summary>
    private void SwitchView()
    {
        if (!_disposed && Options.Enabled)
        {
            _overlay.SwitchView();
        }
    }

    /// <summary>Saves where the overlay was dropped or resized: the nearest of the nine places and the offset from it.</summary>
    private void SaveAdjusted()
    {
        var window = _window;
        if (window is null || !GetWindowRect(window.Handle, out var rect))
        {
            _overlay.CommitScale();
            return;
        }

        IntPtr monitor = MonitorFromWindow(window.Handle, MonitorDefaultToPrimary);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            _overlay.CommitScale();
            return;
        }

        double scale = GetDpiForMonitor(monitor, 0, out uint dpiX, out _) == 0 && dpiX > 0 ? dpiX / 96.0 : 1;
        var screen = info.Monitor;
        int margin = (int)Math.Round(Options.EdgeMargin * scale);
        var (position, dx, dy) = OverlayPlacements.FromDrop(screen.Left, screen.Top, screen.Right - screen.Left, screen.Bottom - screen.Top,
            rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top, margin);
        _overlay.SavePlacement(position, (int)Math.Round(dx / scale), (int)Math.Round(dy / scale));
    }

    private void OnCardChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(OverlaySettingsViewModel.IsCapturingHotkey) or "" or null)
        {
            _hotkey.Paused = _card.IsCapturingHotkey; // typing a new hotkey mustn't flip the overlay
        }
    }

    /// <summary>The hotkey: turns the overlay on or off (and saves it, so the switch on the Graphics page follows).</summary>
    private void Toggle()
    {
        if (!_disposed)
        {
            _settings.Update("Overlay", s => s.Overlay.Enabled = !s.Overlay.Enabled);
        }
    }

    private void Apply()
    {
        if (_disposed)
        {
            return;
        }

        var options = Options;
        var hotkey = options.ActiveHotkey; // none until the overlay has been turned on once
        _hotkey.Set(hotkey.Key, hotkey.Modifiers);

        bool on = options.Enabled;
        // Input latency counts frames too: whether the game is drawing tells PresentMon's silence apart from a paused game.
        if (on && (_overlay.NeedsFrameRates || _overlay.NeedsFrameInsight))
        {
            _countingFrames = _frameRates.Acquire(FrameRateOwner);
            if (!_countingFrames)
            {
                Log.Warn(LogCategory, $"Frame rates unavailable: {_frameRates.Problem}");
            }
        }
        else
        {
            _frameRates.Release(FrameRateOwner);
            _countingFrames = false;
        }

        // The real frame rate: the game's Reflex markers, listened to only while it is shown.
        _frameRates.WatchReflexMarkers(on && _overlay.GameNeeds.HasFlag(GameNeeds.OwnFrames));
        _libraryFolders = [.. LibraryFolders()];

        // Input latency: PresentMon (PC Latency, input to photon), only while that reading is shown.
        if (on && _overlay.NeedsFrameInsight)
        {
            _insights.Acquire(FrameRateOwner);
        }
        else
        {
            _insights.Release(FrameRateOwner);
        }

        _card.RefreshFrameRateNote();

        if (on && _overlay.HasContent)
        {
            if (options.DrawInsideGames && _inGame is null && OperatingSystem.IsWindows())
            {
                _inGame = new InGameDrawer(_overlay.FrameTimes, LibraryFolders, RememberCrash);
            }

            if (_window is null)
            {
                _window = new OverlayWindow(_overlay);
                _window.SizeChanged += (_, _) => Place();
                _window.Adjusted += (_, _) => SaveAdjusted();
                _window.SetMovable(_overlay.IsMoving);
            }

            if (_drawingInside)
            {
                // Drawn inside the game in front: Tick decides (showing the window now would put it over the game).
            }
            else if (StepsAsideNow())
            {
                // An exclusive-fullscreen game is in front: showing a window now would cover it. Tick shows the overlay
                // once it isn't.
                _hiddenForFullscreen = true;
            }
            else if (!_window.IsVisible)
            {
                _window.Show();
                _guard.Reset();
                Log.Info(LogCategory, "Overlay shown.");
            }

            Tick();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
            _hiddenForFullscreen = false;
            if (_window is { IsVisible: true })
            {
                _window.Hide();
                Log.Info(LogCategory, "Overlay hidden.");
            }

            _overlay.Tick(null);
            _overlay.IsMoving = false;
            _game.Follow(null, GameNeeds.None, null, drawing: false);
            _insights.Release(RealFpsOwner);
            _inGame?.Follow(null, IntPtr.Zero, options, wanted: false); // nothing drawn inside any game
            _drawingInside = false;
            _card.SetLiveDrawStatus(null);
            Yield(false);
        }
    }

    private void Tick()
    {
        if (_disposed || _window is null)
        {
            return;
        }

        try
        {
            TickCore(_window);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or ExternalException)
        {
            // Never let the overlay's own housekeeping take Coreloom down (or put a dialog over a game).
            Log.Warn(LogCategory, "The overlay's update failed; it tries again on the next one.", e);
        }
    }

    private void TickCore(OverlayWindow window)
    {
        IntPtr foreground = GetForegroundWindow();
        int? processId = null;
        if (foreground != IntPtr.Zero && GetWindowThreadProcessId(foreground, out uint pid) != 0 && pid != _ownProcessId)
        {
            processId = (int)pid; // Coreloom itself isn't a game: no frame rate while it is in front
        }

        if (foreground != _lastForeground)
        {
            _lastForeground = foreground;
            _guard.Reset(); // a new window in front: it gets its own claims
            _overlay.RefreshHz = foreground == IntPtr.Zero ? 0 : Interop.DisplayInfo.RefreshRateAt(foreground);
        }

        string? program = processId is int id ? ProgramName(id) : null;
        _insights.Follow(processId, _countingFrames && processId is int drawingId ? _frameRates.Get(drawingId) is { FramesInLastSecond: > 0 } : null);
        FollowGame(processId, foreground);
        _overlay.Tick(processId, program);
        LogFrameRate(processId, program);
        if (processId is not null)
        {
            // The program the overlay is over: its own place is used when places are kept per game. With Coreloom itself in
            // front the last program stays, so moving the overlay from Coreloom saves it for the game played last.
            _overlay.CurrentGame = program;
        }

        Yield(processId is not null);

        // Drawn inside the game in front (since 1.9.6): no window over it at all, also in exclusive fullscreen.
        if (DrawInside(window, foreground, processId, program))
        {
            return;
        }

        // An exclusive-fullscreen game in front: step aside (a window over it can throw it out of fullscreen or crash it),
        // and come back once it isn't in front any more.
        if (processId is not null && StepsAsideNow())
        {
            if (window.IsVisible)
            {
                window.Hide();
            }

            _hiddenForFullscreen = true;
            if (_fullscreenLogged != program)
            {
                _fullscreenLogged = program;
                Log.Info(LogCategory, $"Overlay steps aside: {program ?? "the program in front"} runs in exclusive fullscreen (it shows again over borderless and windowed games, or with \"Show over exclusive fullscreen\" on).");
            }

            return;
        }

        if (_hiddenForFullscreen)
        {
            _hiddenForFullscreen = false;
            if (!window.IsVisible)
            {
                window.Show();
                _guard.Reset();
            }
        }

        Place();

        // Other topmost windows (some games, launchers) can end up above it: claim the top again, but only then, so the
        // window order the game is composed with isn't touched for nothing, and never more than twice a minute against
        // the same window, so a game that keeps itself on top isn't fought every half second.
        IntPtr above = CoveringWindow(window.Handle);
        if (above != IntPtr.Zero)
        {
            if (_guard.Covered(above, DateTimeOffset.UtcNow) == TopmostAction.Claim)
            {
                Claims++;
                SetWindowPos(window.Handle, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
            }
            else if (++Yields > 0 && _yieldLogged != program)
            {
                _yieldLogged = program;
                Log.Info(LogCategory, $"Overlay stays under {program ?? "the window in front"}: it keeps putting itself on top, and taking turns with it would disturb the game.");
            }
        }
    }

    /// <summary>The library's game folders, as of the last change of settings (read on another thread).</summary>
    private volatile IReadOnlyList<string> _libraryFolders = [];

    /// <summary>
    /// Has the game in front measured for the readings shown, and PresentMon run for the real frame rate where only it can
    /// tell: a game that ships FSR or XeSS frame generation, or an AMD card (whose driver can generate frames in any game),
    /// as long as the game's own Reflex markers haven't answered.
    /// </summary>
    private void FollowGame(int? processId, IntPtr foreground)
    {
        var needs = _overlay.GameNeeds;
        bool drawing = processId is int id && _countingFrames && _frameRates.Get(id) is { FramesInLastSecond: >= 10 };
        (int, int)? window = needs.HasFlag(GameNeeds.Graphics) && processId is not null && GetClientRect(foreground, out var rect) && rect.Right > 0 && rect.Bottom > 0
            ? (rect.Right, rect.Bottom)
            : null;
        _game.Follow(processId, needs, window, drawing);

        if (processId is not int game || !drawing)
        {
            return; // keeps what it was doing for the last game
        }

        if (game != _realFpsGame)
        {
            (_realFpsGame, _hasMarkers, _drawingSince) = (game, false, Stopwatch.GetTimestamp());
        }

        // Once a game's markers were heard they are what counts, also while a loading screen has none.
        _hasMarkers |= _frameRates.GetOwn(game) is not null;
        var ships = _game.Get(game).Technologies;
        bool asksPresentMon = needs.HasFlag(GameNeeds.OwnFrames) && !_hasMarkers && Stopwatch.GetElapsedTime(_drawingSince) > MarkerWait
            && (ships.FsrFrames || ships.XessFrames || HasAmdCard());
        if (asksPresentMon)
        {
            _insights.Acquire(RealFpsOwner);
        }
        else
        {
            _insights.Release(RealFpsOwner);
        }
    }

    /// <summary>How long a game gets to say its real frame rate itself before PresentMon is asked.</summary>
    private static readonly TimeSpan MarkerWait = TimeSpan.FromSeconds(5);

    private int _realFpsGame;
    private bool _hasMarkers;
    private long _drawingSince;

    private bool HasAmdCard() => _shell.Gpu.GpuName is { } name && (name.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || name.Contains("AMD", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Has the overlay drawn inside the game in front when it qualifies (<see cref="InGameOverlay.Judge"/>) and the DLL
    /// reports drawing in its frames; then hides the overlay's window and returns true. Otherwise the window does the job
    /// (also while the DLL starts, so the readings never vanish). Also sets the line under "In-game overlay" on the
    /// Gaming page.
    /// </summary>
    private bool DrawInside(OverlayWindow window, IntPtr foreground, int? processId, string? program)
    {
        var drawer = _inGame;
        if (drawer is null || !Options.DrawInsideGames)
        {
            drawer?.Follow(null, IntPtr.Zero, Options, wanted: false);
            _card.SetLiveDrawStatus(null);
            return LeaveInside(window);
        }

        // Being moved: the window takes the drags.
        var verdict = drawer.Follow(processId, foreground, Options, wanted: !_overlay.IsMoving);
        _card.SetLiveDrawStatus(processId is null || program is null || verdict == InGameVerdict.NotAGame || _overlay.IsMoving
            ? null
            : InGameOverlay.Describe(verdict, program));

        if (verdict is not (InGameVerdict.Inside or InGameVerdict.Starting) || !PublishPicture(drawer, foreground))
        {
            drawer.Publish(null, default, visible: false, FrameGraphModel.MaxRedrawRate);
            return LeaveInside(window);
        }

        if (verdict != InGameVerdict.Inside)
        {
            return LeaveInside(window);
        }

        if (!_drawingInside)
        {
            _drawingInside = true;
            if (_insideLogged != program)
            {
                _insideLogged = program;
                var report = processId is int id ? drawer.Report(id) : null;
                Log.Info(LogCategory, $"Overlay drawn inside {program} (Direct3D {report?.Api}, {report?.BackWidth}x{report?.BackHeight}); its window is hidden, so nothing sits over the game.");
            }
        }

        if (window.IsVisible)
        {
            window.Hide();
        }

        return true;
    }

    /// <summary>Not (or no longer) drawn inside: the window shows again on this tick, unless a fullscreen game says otherwise.</summary>
    private bool LeaveInside(OverlayWindow window)
    {
        if (_drawingInside)
        {
            _drawingInside = false;
            _hiddenForFullscreen = !window.IsVisible; // the check below shows it again when it may
        }

        return false;
    }

    /// <summary>
    /// Draws the overlay's picture for the game in front at the size it has on that screen (in the game's frame pixels)
    /// and hands it to the drawer with its place in the frame: one of nine places plus the offset, as for the window.
    /// </summary>
    private bool PublishPicture(InGameDrawer drawer, IntPtr foreground)
    {
        IntPtr monitor = MonitorFromWindow(foreground, MonitorDefaultToPrimary);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            return false;
        }

        double dpi = GetDpiForMonitor(monitor, 0, out uint dpiX, out _) == 0 && dpiX > 0 ? dpiX / 96.0 : 1;
        var screen = info.Monitor;
        int screenWidth = screen.Right - screen.Left, screenHeight = screen.Bottom - screen.Top;
        _overlay.ScreenScale = OverlayPlacements.ScreenScale(screenHeight / dpi);

        // The game's frame can be a different size from its window (a lower render size it lets Windows stretch): the
        // overlay keeps the size it has on screen.
        (int Width, int Height) client = GetClientRect(foreground, out var rect) && rect.Right > 0 && rect.Bottom > 0
            ? (rect.Right, rect.Bottom)
            : (screenWidth, screenHeight);
        var frame = drawer.FrameSize ?? client;
        double scale = Math.Clamp(dpi * frame.Height / (double)client.Height, 0.5, 6);

        _renderer ??= new InGameRenderer(_overlay);
        var picture = _renderer.Render(scale, Math.Min(InGameDrawer.MaxWidth, frame.Width), Math.Min(InGameDrawer.MaxHeight, frame.Height));
        if (picture is null)
        {
            return false;
        }

        var (position, offsetX, offsetY) = _overlay.Placement;
        var place = OverlayPlacements.Locate(0, 0, frame.Width, frame.Height, picture.Width, picture.Height, position,
            (int)Math.Round(Options.EdgeMargin * scale), (int)Math.Round(offsetX * scale), (int)Math.Round(offsetY * scale));
        drawer.Publish(picture, place, visible: true, FrameGraphModel.MaxRedrawRate);
        return true;
    }

    /// <summary>The install folders of the library's games (not a custom game added from a broad folder such as Desktop).</summary>
    private IEnumerable<string> LibraryFolders() => _shell.Gaming.LibrarySnapshot()
        .Where(g => g.Store != Coreloom.Core.Gaming.GameStore.Custom || !Coreloom.Core.Gaming.CustomGames.IsBroadFolder(g.InstallPath))
        .Select(g => g.InstallPath)
        .OfType<string>();

    /// <summary>A game closed unexpectedly with the overlay drawn inside it: it gets the overlay's own window from now on.</summary>
    /// <summary>
    /// A game closed unexpectedly with the overlay inside it: that game gets the window from now on, and drawing inside
    /// games is turned off altogether (1.9.7), so one crash never becomes a second one in another game.
    /// </summary>
    private void RememberCrash(string program) => _dispatcher.BeginInvoke(() =>
    {
        Log.Warn(LogCategory, $"{program} closed unexpectedly with the overlay drawn inside it: drawing inside games is now off (Customize › Draw inside games), and {program} always gets the overlay's own window.");
        _settings.Update("Overlay", s =>
        {
            if (!s.Overlay.WindowOnlyGames.Contains(program, StringComparer.OrdinalIgnoreCase))
            {
                s.Overlay.WindowOnlyGames.Add(program);
            }

            s.Overlay.DrawInsideGames = false;
        });
    });

    /// <summary>
    /// An exclusive-fullscreen Direct3D program is in front (and the overlay isn't asked to show over one): Windows'
    /// QUNS_RUNNING_D3D_FULL_SCREEN, the state that also holds back its notifications.
    /// </summary>
    private bool StepsAsideNow()
    {
        if (Options.ShowOverExclusiveFullscreen)
        {
            return false;
        }

        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero || GetWindowThreadProcessId(foreground, out uint pid) == 0 || pid == _ownProcessId)
        {
            return false;
        }

        return SHQueryUserNotificationState(out int state) == 0 && state == QunsRunningD3DFullScreen;
    }

    /// <summary>
    /// While a program other than Coreloom is in front (and the overlay is up), Coreloom runs below normal priority, so
    /// the game's threads always come first; back to normal when Coreloom is in front or the overlay is off (unless
    /// lighter monitoring still asks for it).
    /// </summary>
    private static void Yield(bool yield) => Coreloom.App.Services.ProcessPriority.GiveWay("overlay", yield);

    /// <summary>A visible topmost window of another program above the overlay and overlapping it, or zero.</summary>
    private IntPtr CoveringWindow(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var mine))
        {
            return IntPtr.Zero;
        }

        IntPtr above = GetWindow(hwnd, GwHwndPrev);
        for (int i = 0; above != IntPtr.Zero && i < 64; i++, above = GetWindow(above, GwHwndPrev))
        {
            if (!IsWindowVisible(above) || (GetWindowLongPtr(above, GwlExStyle) & WsExTopmost) == 0)
            {
                continue;
            }

            if (GetWindowThreadProcessId(above, out uint pid) != 0 && pid == _ownProcessId)
            {
                continue; // Coreloom's own (the graph's window sits just above the overlay)
            }

            if (GetWindowRect(above, out var other)
                && other.Left < mine.Right && mine.Left < other.Right && other.Top < mine.Bottom && mine.Top < other.Bottom)
            {
                return above;
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>"Cyberpunk2077.exe" for a process (remembered for the last one asked about).</summary>
    private long _realLoggedAt;

    /// <summary>
    /// While the overlay counts frames, every 15 s: the game in front's FPS and how the present calls were counted since the
    /// last line (frames, test presents and presents inside other presents left out), so a wrong reading can be traced
    /// from the log (1.9.8).
    /// </summary>
    private void LogFrameRate(int? processId, string? program)
    {
        if (processId is not int id || !_countingFrames || Stopwatch.GetElapsedTime(_realLoggedAt) < TimeSpan.FromSeconds(15))
        {
            return;
        }

        var shown = _frameRates.Get(id);
        if (shown is null)
        {
            return; // not drawing
        }

        _realLoggedAt = Stopwatch.GetTimestamp();
        long calls = _frameRates.StartsSeen, frames = _frameRates.EventsSeen;
        var (tests, nested, stops) = _frameRates.LeftOut;
        if (calls < _loggedCalls || frames < _loggedFrames || tests < _loggedTests || nested < _loggedNested)
        {
            (_loggedCalls, _loggedFrames, _loggedTests, _loggedNested) = (0, 0, 0, 0); // the session started again
        }

        string real = _frameRates.GetOwn(id) is { } own ? FormattableString.Invariant($"; the game renders {own.Fps:0.0} itself (Reflex markers)") : string.Empty;
        string ending = stops ? "." : "; no present stops seen, so presents inside others can't be told apart.";
        Log.Info(LogCategory, FormattableString.Invariant(
            $"FPS in {program ?? "the program in front"}: {shown.Value.Fps:0.0} ({shown.Value.FrameTimeMilliseconds:0.0} ms){real}, main swap chain. Since the last line, all programs: {frames - _loggedFrames} frames from {calls - _loggedCalls} present calls; {tests - _loggedTests} test presents and {nested - _loggedNested} presents inside other presents left out{ending}"));
        (_loggedCalls, _loggedFrames, _loggedTests, _loggedNested) = (calls, frames, tests, nested);
    }

    private long _loggedCalls, _loggedFrames, _loggedTests, _loggedNested;

    private string? ProgramName(int processId)
    {
        if (processId == _lastProgramId)
        {
            return _lastProgram;
        }

        string? name = null;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            name = process.ProcessName + ".exe";
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // gone already, or not ours to look at
        }

        _lastProgramId = processId;
        _lastProgram = name;
        return name;
    }

    /// <summary>
    /// Puts the overlay in its place on the screen of the window in front: one of nine places plus the offset (for the
    /// game in front when places are kept per game), never off the screen. Also tells the overlay how big that screen
    /// is, for auto-scaling. Not while it is being dragged or resized.
    /// </summary>
    private void Place()
    {
        var window = _window;
        if (window is null || !window.IsVisible || window.IsAdjusting)
        {
            return;
        }

        IntPtr hwnd = window.Handle;
        IntPtr foreground = GetForegroundWindow();
        IntPtr monitor = MonitorFromWindow(foreground != IntPtr.Zero && !_overlay.IsMoving ? foreground : hwnd, MonitorDefaultToPrimary);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info) || !GetWindowRect(hwnd, out var rect))
        {
            return;
        }

        double scale = GetDpiForMonitor(monitor, 0, out uint dpiX, out _) == 0 && dpiX > 0 ? dpiX / 96.0 : 1;
        var screen = info.Monitor;
        _overlay.ScreenScale = OverlayPlacements.ScreenScale((screen.Bottom - screen.Top) / scale);

        var (position, offsetX, offsetY) = _overlay.Placement;
        var (x, y) = OverlayPlacements.Locate(screen.Left, screen.Top, screen.Right - screen.Left, screen.Bottom - screen.Top,
            rect.Right - rect.Left, rect.Bottom - rect.Top, position, (int)Math.Round(Options.EdgeMargin * scale),
            (int)Math.Round(offsetX * scale), (int)Math.Round(offsetY * scale));

        if (x != rect.Left || y != rect.Top)
        {
            SetWindowPos(hwnd, HwndTopmost, x, y, 0, 0, SwpNoSize | SwpNoActivate);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(IntPtr hwnd, out NativeRect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetWindow(IntPtr hwnd, uint command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr hwnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(IntPtr hwnd, int index);

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);
}
