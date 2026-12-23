using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coreloom.Core.Appearance;
using Coreloom.Core.Formatting;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;
using Coreloom.Core.Telemetry;
using Coreloom.ViewModels.Infrastructure;
using Coreloom.ViewModels.Pages;

namespace Coreloom.ViewModels.Overlay;

/// <summary>Frame rates of running programs (measured by the app from Windows' graphics events).</summary>
public interface IFrameRateSource
{
    /// <summary>False when frame rates can't be measured right now; <see cref="Problem"/> says why.</summary>
    bool IsAvailable { get; }

    string? Problem { get; }

    /// <summary>The frame rate of a process, or null when it isn't drawing frames.</summary>
    FrameRateStats? Get(int processId);

    /// <summary>
    /// The process's latest frame times in milliseconds, oldest first, and how long ago the newest was shown; returns how
    /// many were written.
    /// </summary>
    int RecentFrameTimes(int processId, Span<double> buffer, out double newestAgeMilliseconds);

    /// <summary>The frames a process renders itself, from its NVIDIA Reflex markers, or null when it writes none (since 2.1.0).</summary>
    FrameRateStats? GetOwn(int processId) => null;

    /// <summary>As <see cref="RecentFrameTimes"/>, for those frames.</summary>
    int RecentOwnFrameTimes(int processId, Span<double> buffer, out double newestAgeMilliseconds)
    {
        newestAgeMilliseconds = 0;
        return 0;
    }
}

/// <summary>What else Coreloom measures about the game in front (Windows, since 2.1.0): its own use, its graphics memory, its graphics objects.</summary>
public interface IGameReadingsSource
{
    /// <summary>The latest readings for a process (<see cref="GameReadings.None"/> while there are none).</summary>
    GameReadings Get(int processId);
}

/// <summary>
/// What PresentMon measures for a program (since 1.9.5): the frames it renders itself next to the ones frame generation
/// adds, and input latency. The app runs it only while a reading that needs it is shown.
/// </summary>
public interface IFrameInsightSource
{
    /// <summary>False when it can't measure (see <see cref="Problem"/>).</summary>
    bool IsAvailable { get; }

    string? Problem { get; }

    /// <summary>The latest sums for a process, or null while there are none (it hasn't drawn lately, or measuring has only just started).</summary>
    FrameInsight? Get(int processId);

    /// <summary>The frames a process renders itself, told apart by their frame types (FSR, XeSS, AMD Fluid Motion Frames), or null.</summary>
    FrameRateStats? GetOwn(int processId) => null;

    int RecentOwnFrameTimes(int processId, Span<double> buffer, out double newestAgeMilliseconds)
    {
        newestAgeMilliseconds = 0;
        return 0;
    }
}

/// <summary>Frame times for the overlay's graph (milliseconds, oldest first), read each time the graph draws.</summary>
public interface IFrameTimeFeed
{
    /// <summary>
    /// Fills <paramref name="buffer"/> with the latest frame times and returns how many (0 when no game is drawing), and
    /// how long ago the newest of them was shown, in milliseconds.
    /// </summary>
    int Read(Span<double> buffer, out double newestAgeMilliseconds);

    /// <summary>The frame time the frame limiter aims for (milliseconds), or 0 when the game in front isn't limited.</summary>
    double TargetFrameTime { get; }

    /// <summary>Milliseconds at the top of the graph, when something beside it says what they are; 0 when it scales itself.</summary>
    double Scale => 0;
}

/// <summary>One value on the overlay: "72" + "°C", tinted when it reaches a warning level.</summary>
public sealed class OverlayValueViewModel : ObservableObject
{
    private string _number = "—";
    private string _unit = string.Empty;
    private string _color = OverlaySettings.DefaultTextColor;

    public OverlayValueViewModel(string id, OverlayViewModel overlay)
    {
        Id = id;
        Overlay = overlay;
    }

    public string Id { get; }

    /// <summary>The overlay it belongs to.</summary>
    public OverlayViewModel Overlay { get; }

    /// <summary>The line it is on (templates read its text sizes from it).</summary>
    public OverlayGroupViewModel? Group { get; internal set; }

    public string Number
    {
        get => _number;
        set => SetProperty(ref _number, value);
    }

    public string Unit
    {
        get => _unit;
        set
        {
            if (SetProperty(ref _unit, value))
            {
                OnPropertyChanged(nameof(HasUnit));
            }
        }
    }

    public bool HasUnit => _unit.Length > 0;

    private bool _isShown = true;

    /// <summary>False while there is nothing to say (the real frame rate without frame generation).</summary>
    public bool IsShown
    {
        get => _isShown;
        set => SetProperty(ref _isShown, value);
    }

    /// <summary>#RRGGBB: the text color, or amber/red at warning levels.</summary>
    public string Color
    {
        get => _color;
        set => SetProperty(ref _color, value);
    }
}

/// <summary>
/// One line of the overlay: "GPU  97 %  72 °C  350 W". Each line has its own size (Compact, Standard or Expanded) on
/// top of the overlay's, and its text, graph and spacing follow it.
/// </summary>
public sealed class OverlayGroupViewModel : ObservableObject
{
    public OverlayGroupViewModel(string id, string label, IReadOnlyList<OverlayValueViewModel> values, OverlayViewModel overlay)
    {
        Id = id;
        Label = label;
        Values = values;
        Overlay = overlay;
        foreach (var value in values)
        {
            value.Group = this;
        }

        CycleSizeCommand = new RelayCommand(() => overlay.CycleGroupSize(this));
    }

    public string Id { get; }

    /// <summary>The overlay it belongs to (templates read labels on/off and the layout from it).</summary>
    public OverlayViewModel Overlay { get; }

    /// <summary>The FPS line: the frame-time graph goes with it.</summary>
    public bool IsFrameRate => Id == nameof(OverlayGroup.FrameRate);

    public string Label { get; }

    public IReadOnlyList<OverlayValueViewModel> Values { get; }

    /// <summary>This line's size relative to the rest of the overlay.</summary>
    public double Factor => Enum.TryParse<OverlayGroup>(Id, out var group) ? Overlay.GroupFactor(group) : 1;

    public double FontSize => Math.Round(Overlay.FontSize * Factor, 1);

    public double SmallFontSize => Math.Round(FontSize * 0.78, 1);

    public double HeadlineFontSize => Math.Round(FontSize * 1.3, 1);

    public double GraphWidth => Overlay.IsHorizontal ? Math.Round(FontSize * 6.5) : Math.Round(FontSize * 11.5);

    public double GraphHeight => Overlay.IsHorizontal ? Math.Round(FontSize * 1.3) : Math.Round(FontSize * 2.6);

    public string ValueSpacing => $"0,0,{Math.Round(FontSize * 0.6)},0";

    public string LabelSpacing => $"0,0,{Math.Round(FontSize * 0.7)},0";

    /// <summary>"S", "M" or "L" on the line's size button while the overlay is being moved.</summary>
    public string SizeLabel => Factor < 0.95 ? "S" : Factor > 1.05 ? "L" : "M";

    public string SizeToolTip => $"{Label} line: {(Factor < 0.95 ? "compact" : Factor > 1.05 ? "expanded" : "standard")}. Click to change its size.";

    /// <summary>Compact → Standard → Expanded → Compact.</summary>
    public IRelayCommand CycleSizeCommand { get; }

    /// <summary>The sizes changed (the overlay's scale, the screen or this line's size).</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);
}

/// <summary>
/// What the in-game overlay shows and how it looks. Sensor values follow the telemetry frames; frame rates come from
/// <see cref="FrameRates"/> for the program in front, refreshed by <see cref="Tick"/>. Readings a PC doesn't have are
/// left out rather than shown as blanks (the FPS line stays, so it doesn't jump when a game starts).
/// The same instance drives the overlay window and the preview in its settings.
/// </summary>
public sealed class OverlayViewModel : ObservableObject
{
    public const string WarningColor = "#FFB547";
    public const string CriticalColor = "#FF5C5C";

    private readonly PageContext _context;
    private readonly Dictionary<string, OverlayValueViewModel> _values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MetricViewModel> _metrics = new(StringComparer.Ordinal);
    private FrameRateStats? _frameRate;
    private FrameInsight? _insight;
    private int? _processId;
    private int _pacingCap;
    private string _layoutKey = string.Empty;
    private readonly OverlayReadings _readings;
    private double _screenScale = 1;
    private double? _liveScale;
    private bool _isMoving;
    private string? _currentGame;

    public OverlayViewModel(PageContext context)
        : this(context, sample: false)
    {
    }

    private OverlayViewModel(PageContext context, bool sample)
    {
        _context = context;
        _sample = sample;
        _readings = new OverlayReadings(context);
        Panel = new OverlayPanelViewModel(this);
        FrameTimes = new Feed(this);
        FinishMovingCommand = new RelayCommand(() => IsMoving = false);
        context.Settings.Changed += OnSettingsChanged;
        Rebuild(context.Monitor.Engine.LatestFrame);
    }

    // ---- Views (since 2.1.0) -------------------------------------------------------------------------------------

    private readonly bool _sample;
    private OverlayViewModel? _samples;

    /// <summary>The layout: lines, or the Compact or Expanded panel (Windows; a Mac always shows lines).</summary>
    public OverlayView View => _context.IsMac ? OverlayView.Lines : Options.View;

    public bool IsLines => View == OverlayView.Lines;

    public bool IsPanel => !IsLines;

    public bool IsCompact => View == OverlayView.Compact;

    public bool IsExpanded => View == OverlayView.Expanded;

    /// <summary>The Compact and Expanded views' content.</summary>
    public OverlayPanelViewModel Panel { get; }

    internal bool ShowsHeader => Options.ShowHeader;

    /// <summary>The readings the view shows.</summary>
    private List<string> Shown => Options.ItemsFor(View);

    /// <summary>Compact ↔ Expanded (Ctrl with the hotkey, also in games); from lines, Compact.</summary>
    public void SwitchView()
    {
        if (!_context.IsMac)
        {
            var next = View == OverlayView.Compact ? OverlayView.Expanded : OverlayView.Compact;
            _context.Settings.Update("Overlay", s => s.Overlay.View = next);
        }
    }

    /// <summary>
    /// The overlay as its settings show it: while no game is in front, with a sample game's frames and memory, so there is
    /// something to judge the look by. The sensors are the real ones.
    /// </summary>
    public OverlayViewModel Samples
    {
        get
        {
            if (_sample)
            {
                return this;
            }

            if (_samples is null)
            {
                _samples = new OverlayViewModel(_context, sample: true) { ScreenScale = 1 };
                _samples.Tick(null);
            }

            return _samples;
        }
    }

    // ---- Size --------------------------------------------------------------------------------------------------

    /// <summary>The screen's own scale for the overlay (1 on a 1080-line screen; see <see cref="OverlayPlacements.ScreenScale"/>), set by the app.</summary>
    public double ScreenScale
    {
        get => _screenScale;
        set
        {
            value = double.IsFinite(value) && value > 0 ? value : 1;
            if (Math.Abs(value - _screenScale) > 0.001)
            {
                _screenScale = value;
                OnPropertyChanged();
                SizesChanged();
            }
        }
    }

    /// <summary>The scale while the overlay is being resized by its corner (saved when the drag ends), else null.</summary>
    public double? LiveScale
    {
        get => _liveScale;
        set
        {
            value = value is double v && double.IsFinite(v) ? Math.Clamp(v, OverlayPlacements.MinScale / 100.0, OverlayPlacements.MaxScale / 100.0) : null;
            if (value != _liveScale)
            {
                _liveScale = value;
                SizesChanged();
            }
        }
    }

    /// <summary>The overlay's scale: its size (or the one being dragged), times the screen's when it follows the screen.</summary>
    public double Factor => (_liveScale ?? Options.SizeFactor) * (Options.AutoScale ? _screenScale : 1);

    /// <summary>The overlay's own scale (its size preset or custom scale), without the screen's.</summary>
    public double OwnScale => Options.SizeFactor;

    /// <summary>"100 %": the overlay's own size (without the screen's scale).</summary>
    public string ScaleText => $"{Math.Round((_liveScale ?? Options.SizeFactor) * 100).ToString(CultureInfo.CurrentCulture)} %";

    public double GroupFactor(OverlayGroup group) => Options.GroupFactor(group);

    /// <summary>Compact → Standard → Expanded → Compact for one line.</summary>
    internal void CycleGroupSize(OverlayGroupViewModel group)
    {
        var next = group.Factor < 0.95 ? OverlaySize.Standard : group.Factor > 1.05 ? OverlaySize.Compact : OverlaySize.Expanded;
        _context.Settings.Update("Overlay", s =>
        {
            s.Overlay.GroupSizes[group.Id] = next;
            s.Overlay.Normalize();
        });
    }

    /// <summary>Saves the scale reached by dragging the corner (as the overlay's own size).</summary>
    public void CommitScale()
    {
        if (_liveScale is not double scale)
        {
            return;
        }

        int percent = (int)Math.Round(scale * 100);
        _liveScale = null;
        _context.Settings.Update("Overlay", s =>
        {
            s.Overlay.Size = OverlaySize.Custom;
            s.Overlay.Scale = percent;
            s.Overlay.Normalize();
        });
    }

    private void SizesChanged()
    {
        OnPropertyChanged(nameof(Factor));
        OnPropertyChanged(nameof(ScaleText));
        OnPropertyChanged(nameof(FontSize));
        OnPropertyChanged(nameof(SmallFontSize));
        OnPropertyChanged(nameof(HeadlineFontSize));
        OnPropertyChanged(nameof(GraphWidth));
        OnPropertyChanged(nameof(GraphHeight));
        OnPropertyChanged(nameof(Padding));
        OnPropertyChanged(nameof(ValueSpacing));
        OnPropertyChanged(nameof(GroupSpacing));
        OnPropertyChanged(nameof(LabelSpacing));
        OnPropertyChanged(nameof(CornerRadius));
        foreach (var group in Groups)
        {
            group.Refresh();
        }
    }

    // ---- Moving --------------------------------------------------------------------------------------------------

    /// <summary>
    /// The overlay can be dragged to a new place and resized by its corner (Shift + the hotkey, or *Move on screen* in its
    /// settings); clicks reach it instead of passing through to the game.
    /// </summary>
    public bool IsMoving
    {
        get => _isMoving;
        set
        {
            if (SetProperty(ref _isMoving, value))
            {
                if (!value)
                {
                    CommitScale();
                }

                OnPropertyChanged(nameof(MovingText));
            }
        }
    }

    public IRelayCommand FinishMovingCommand { get; }

    /// <summary>The game the overlay was last over ("Cyberpunk2077.exe"), set by the app; places are kept for it when they're kept per game.</summary>
    public string? CurrentGame
    {
        get => _currentGame;
        set
        {
            if (SetProperty(ref _currentGame, OverlayPlacements.FileName(value)))
            {
                OnPropertyChanged(nameof(MovingText));
            }
        }
    }

    /// <summary>Where a move is saved: "Saved for Cyberpunk2077.exe" or "Saved for all games".</summary>
    public string MovingText => Options.PerGamePosition && _currentGame is { } game ? $"Saved for {game}" : "Saved for all games";

    /// <summary>The place to use now: the current game's own place when places are kept per game, else the one for all.</summary>
    public (OverlayPosition Position, int OffsetX, int OffsetY) Placement => Options.PlacementFor(_currentGame);

    /// <summary>Saves where the overlay was dropped (and any new scale): for the current game when places are kept per game, else for all.</summary>
    public void SavePlacement(OverlayPosition position, int offsetX, int offsetY)
    {
        string? game = Options.PerGamePosition ? _currentGame : null;
        double? scale = _liveScale;
        _liveScale = null;
        _context.Settings.Update("Overlay", s =>
        {
            var o = s.Overlay;
            if (game is not null)
            {
                o.GamePlacements.RemoveAll(p => string.Equals(p.Program, game, StringComparison.OrdinalIgnoreCase));
                o.GamePlacements.Add(new OverlayPlacement { Program = game, Position = position, OffsetX = offsetX, OffsetY = offsetY });
            }
            else
            {
                o.Position = position;
                o.OffsetX = offsetX;
                o.OffsetY = offsetY;
            }

            if (scale is double value)
            {
                o.Size = OverlaySize.Custom;
                o.Scale = (int)Math.Round(value * 100);
            }

            o.Normalize();
        });
    }

    /// <summary>The frame times of the program in front, for the graph.</summary>
    public IFrameTimeFeed FrameTimes { get; }

    /// <summary>The frame-time graph is shown (under the FPS line).</summary>
    public bool ShowGraph => Shown.Contains(OverlayCatalog.FrameGraph);

    /// <summary>The frame limiter limits the game in front (its own limit or the one for all games).</summary>
    public bool IsPacing => _pacingCap > 0;

    /// <summary>The limiter's mark next to the FPS: the limit ("116").</summary>
    public string PacingText => _pacingCap > 0 ? _pacingCap.ToString(CultureInfo.CurrentCulture) : string.Empty;

    public string PacingToolTip => _pacingCap > 0 ? $"Frame limit: {_pacingCap.ToString(CultureInfo.CurrentCulture)} FPS" : string.Empty;

    /// <summary>The FPS number is a little bigger than the other values.</summary>
    public double HeadlineFontSize => Math.Round(FontSize * 1.3, 1);

    public double GraphWidth => IsHorizontal ? Math.Round(FontSize * 6.5) : Math.Round(FontSize * 11.5);

    public double GraphHeight => IsHorizontal ? Math.Round(FontSize * 1.3) : Math.Round(FontSize * 2.6);

    /// <summary>Set by the app once frame rates can be measured.</summary>
    public IFrameRateSource? FrameRates { get; set; }

    /// <summary>Set by the app (Windows): PresentMon's input latency, and the frames other kinds of frame generation make.</summary>
    public IFrameInsightSource? FrameInsights { get; set; }

    /// <summary>Set by the app (Windows): what else is measured about the game in front.</summary>
    public IGameReadingsSource? GameReadings { get; set; }

    /// <summary>The refresh rate of the screen the game is on (set by the app; for the suggestions).</summary>
    public int RefreshHz { get; set; }

    /// <summary>What has to be measured about the game in front for the readings shown.</summary>
    public GameNeeds GameNeeds
    {
        get
        {
            var needs = GameNeeds.None;
            if (_context.IsMac)
            {
                return needs;
            }

            foreach (string id in Shown)
            {
                needs |= id switch
                {
                    OverlayCatalog.GameCpu or OverlayCatalog.BusiestThread or OverlayCatalog.GameRam => GameNeeds.Usage,
                    OverlayCatalog.GameVram or OverlayCatalog.VramBudget or OverlayCatalog.VramShared => GameNeeds.Video,
                    OverlayCatalog.VramKinds => GameNeeds.Video | GameNeeds.Graphics,
                    OverlayCatalog.Pipelines => GameNeeds.Graphics,
                    OverlayCatalog.Resolution => GameNeeds.Graphics | GameNeeds.Technologies,
                    OverlayCatalog.RealFps => GameNeeds.OwnFrames | GameNeeds.Technologies,
                    _ => GameNeeds.None,
                };
            }

            return IsPanel && Options.Suggestions ? needs | GameNeeds.Usage | GameNeeds.Video | GameNeeds.Graphics | GameNeeds.Technologies | GameNeeds.OwnFrames : needs;
        }
    }

    private OverlaySettings Options => _context.Settings.Current.Overlay;

    public ObservableCollection<OverlayGroupViewModel> Groups { get; } = [];

    public bool IsEnabled => Options.Enabled;

    public bool HasContent => IsPanel ? Shown.Count > 0 : Groups.Count > 0;

    /// <summary>Whether frames have to be counted: a frame-rate reading is shown, or one that follows the game (which is known by its frames).</summary>
    public bool NeedsFrameRates => Shown.Any(OverlayCatalog.IsFrameRate) || GameNeeds != GameNeeds.None || (!_context.IsMac && Shown.Contains(OverlayCatalog.CopiedPerFrame));

    /// <summary>Whether the overlay always needs PresentMon (input latency is shown). Real FPS needs it only in some games.</summary>
    public bool NeedsFrameInsight => Shown.Any(OverlayCatalog.IsInsight);

    /// <summary>The text size: the chosen size times the overlay's scale.</summary>
    public double FontSize => Math.Round(Options.FontSize * Factor, 1);

    /// <summary>Units, labels and the 1% low tag are a little smaller.</summary>
    public double SmallFontSize => Math.Round(FontSize * 0.78, 1);

    public string FontWeight => Options.FontWeight switch
    {
        OverlayFontWeight.Regular => "Normal",
        OverlayFontWeight.Medium => "Medium",
        OverlayFontWeight.Bold => "Bold",
        _ => "SemiBold",
    };

    public string TextColor => Options.TextColor;

    /// <summary>Names, units and what matters less: the text color, a little see-through.</summary>
    public string DimTextColor => "#A6" + Options.TextColor.TrimStart('#');

    /// <summary>Hairlines and the graph's marks.</summary>
    public string LineColor => "#24" + Options.TextColor.TrimStart('#');

    /// <summary>A part set off from the panel (the suggestion, the memory bar's empty part).</summary>
    public string InsetColor => "#17" + Options.TextColor.TrimStart('#');

    public double TextOpacity => Options.TextOpacity / 100.0;

    public string BackgroundColor => Options.BackgroundColor;

    public double BackgroundOpacity => Options.BackgroundOpacity / 100.0;

    public double CornerRadius => Math.Round(Options.CornerRadius * Factor);

    /// <summary>The graph's color: the text's on lines, Coreloom's accent on the panel, a little lighter where the panel is dark.</summary>
    public string GraphColor => !IsPanel ? Options.TextColor
        : Rgb.Parse(Options.BackgroundColor).Luma < 0.5 ? Rgb.Parse(_context.Settings.Current.Appearance.Accent).Shift(0, 0.09).ToHex()
        : _context.Settings.Current.Appearance.Accent;

    /// <summary>The panel's text gets a shadow where a bright game shows through its background.</summary>
    public bool PanelShadow => Options.TextShadow && Options.BackgroundOpacity < 90;

    /// <summary>Padding inside the background, in proportion to the text.</summary>
    public string Padding => $"{Math.Round(FontSize * 0.85)},{Math.Round(FontSize * 0.55)}";

    /// <summary>Space after each value.</summary>
    public string ValueSpacing => $"0,0,{Math.Round(FontSize * 0.6)},0";

    /// <summary>Space after each line: between lines when stacked, between groups on one line.</summary>
    public string GroupSpacing => IsHorizontal ? $"0,0,{Math.Round(FontSize * 0.7)},0" : "0,1,0,1";

    /// <summary>Space between a line's label and its values.</summary>
    public string LabelSpacing => $"0,0,{Math.Round(FontSize * 0.7)},0";

    public bool IsHorizontal => Options.Layout == OverlayLayout.Horizontal;

    public bool ShowLabels => Options.ShowLabels;

    public bool TextShadow => Options.TextShadow;

    public OverlayPosition Position => Options.Position;

    public double EdgeMargin => Options.EdgeMargin;

    /// <summary>Refreshes sensor values from a frame.</summary>
    public void OnFrame(TelemetryFrame frame)
    {
        if (LayoutKey(frame) != _layoutKey)
        {
            Rebuild(frame);
        }

        var f = _context.Settings.Formatter;
        foreach (var (id, metric) in _metrics)
        {
            metric.Update(frame, f, _context.Monitor.Engine.Catalog);
            if (_values.TryGetValue(id, out var value))
            {
                Show(value, metric);
            }
        }

        if (_values.TryGetValue(OverlayCatalog.CpuFan, out var cpuFan))
        {
            var formatted = _readings.CpuFan(frame);
            cpuFan.Number = formatted.Number;
            cpuFan.Unit = formatted.Unit;
            cpuFan.Color = Options.TextColor;
        }

        _samples?.OnFrame(frame);
    }

    /// <summary>
    /// Refreshes the frame rate of the program in front (about twice a second). <paramref name="executable"/> (its
    /// file name or path) tells whether the frame limiter limits it.
    /// </summary>
    public void Tick(int? foregroundProcessId, string? executable = null)
    {
        _processId = foregroundProcessId;
        _frameRate = foregroundProcessId is int pid ? FrameRates?.Get(pid) : null;
        _insight = foregroundProcessId is int id && (NeedsFrameInsight || GameNeeds.HasFlag(GameNeeds.OwnFrames)) ? FrameInsights?.Get(id) : null;
        _game = foregroundProcessId is int gameId && GameNeeds != GameNeeds.None ? GameReadings?.Get(gameId) ?? Coreloom.Core.Overlay.GameReadings.None : Coreloom.Core.Overlay.GameReadings.None;
        _frames = null;
        _graphOf = GraphOf.Shown;
        if (foregroundProcessId is int process && _frameRate is not null)
        {
            bool real = GameNeeds.HasFlag(GameNeeds.OwnFrames);
            _frames = GameFrames.From(_frameRate, real ? FrameRates?.GetOwn(process) : null, real ? _insight : null, real ? FrameInsights?.GetOwn(process) : null);
            if (IsPanel && _frames is { Generating: true } generated)
            {
                _graphOf = generated.Source == OwnFrameSource.Reflex ? GraphOf.Reflex : GraphOf.Typed;
            }
        }

        if (_sample && _frames is null)
        {
            (_frames, _game) = (OverlaySample.Frames, OverlaySample.Readings);
            _graphOf = GraphOf.Sample;
        }

        ShowFrameRate();
        ShowGame();

        int cap = _frameRate is not null ? _context.Settings.Current.Gaming.ActiveFrameCap(executable) : 0;
        if (cap != _pacingCap)
        {
            _pacingCap = cap;
            OnPropertyChanged(nameof(IsPacing));
            OnPropertyChanged(nameof(PacingText));
            OnPropertyChanged(nameof(PacingToolTip));
        }

        _samples?.Tick(foregroundProcessId, executable);
    }

    // ---- The game in front (since 2.1.0) -------------------------------------------------------------------------------

    private enum GraphOf
    {
        /// <summary>Every frame shown.</summary>
        Shown,

        /// <summary>The game's own, from its Reflex markers.</summary>
        Reflex,

        /// <summary>The game's own, by their frame types.</summary>
        Typed,

        /// <summary>The settings' sample game.</summary>
        Sample,
    }

    private volatile GraphOf _graphOf;
    private GameFrames? _frames;
    private GameReadings _game = Coreloom.Core.Overlay.GameReadings.None;

    /// <summary>An NVIDIA card that runs DLSS Frame Generation (RTX 40 and 50).</summary>
    private bool CardHasDlssFrames =>
        _context.Monitor.Gpus().FirstOrDefault(g => g.Slot == _context.GpuSlot).Name is { } name
        && System.Text.RegularExpressions.Regex.IsMatch(name, @"RTX\s*(40|50|60)\d\d", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>"DLSS 2×" for the game in front, or empty without frame generation.</summary>
    private string GeneratorText => _frames is { Generating: true, Factor: int factor } frames
        ? GameTechnologies.Label(_game.Technologies.Generator(frames.Source, _game.GeneratedType, _sample || CardHasDlssFrames), factor)
        : string.Empty;

    private double? Reading(string? metric) => metric is not null && _context.Monitor.Engine.LatestFrame.TryGetValue(metric, out double value) ? value : null;

    /// <summary>What crosses the bus to the graphics card, in bytes a second.</summary>
    private double? Copied => _sample && _graphOf == GraphOf.Sample ? OverlaySample.CopiedPerSecond : Reading(MetricIds.GpuPcieRx(_context.GpuSlot));

    /// <summary>Fills in the readings about the game: on their lines, or on the panel.</summary>
    private void ShowGame()
    {
        var f = _context.Settings.Formatter;
        if (_values.TryGetValue(OverlayCatalog.GameCpu, out var cpu))
        {
            Put(cpu, _game.Usage is { } u ? f.Percent(u.Cpu).Number : "—", "% CPU");
        }

        if (_values.TryGetValue(OverlayCatalog.BusiestThread, out var thread))
        {
            Put(thread, _game.Usage is { } u ? f.Percent(u.BusiestThread).Number : "—", "% thread");
            if (Options.ColorWarnings && _game.Usage is { BusiestThread: >= 95 })
            {
                thread.Color = WarningColor;
            }
        }

        if (_values.TryGetValue(OverlayCatalog.GameRam, out var ram))
        {
            var used = _game.Usage is { } u ? f.MemoryBytes(u.MemoryBytes) : FormattedValue.Unavailable;
            Put(ram, used.Number, used.Unit);
        }

        double card = Reading(MetricIds.GpuMemoryTotal(_context.GpuSlot)) ?? 0;
        if (IsPanel)
        {
            Panel.Update(_frames, _game, _insight, _sample && _graphOf == GraphOf.Sample ? OverlaySample.CardMemory : card, Copied, GeneratorText, Options.Suggestions ? Limits() : null, f);
            return;
        }

        if (_values.TryGetValue(OverlayCatalog.RealFps, out var real))
        {
            // Only while frames are generated: without, it would repeat FPS.
            real.IsShown = _frames is { Generating: true };
            Put(real, _frames is { Generating: true } g ? Math.Round(g.Own!.Value.Fps).ToString("0", CultureInfo.CurrentCulture) : "—", $"real · {GeneratorText}");
        }

        if (_values.TryGetValue(OverlayCatalog.Resolution, out var resolution))
        {
            var graphics = _game.Graphics;
            resolution.IsShown = graphics?.Output is not null;
            Put(resolution, graphics is { Output: { } o }
                ? graphics is { Render: { } r, Upscaled: true } ? $"{r.Width}×{r.Height} to {o.Width}×{o.Height}" : $"{o.Width}×{o.Height}"
                : "—", string.Empty);
        }

        if (_values.TryGetValue(OverlayCatalog.VeryLowFps, out var veryLow))
        {
            Put(veryLow, _frameRate is { VeryLowFps: > 0 } s ? Math.Round(s.VeryLowFps).ToString("0", CultureInfo.CurrentCulture) : "—", "0.1% low");
        }

        if (_values.TryGetValue(OverlayCatalog.LongestFrame, out var longest))
        {
            Put(longest, _frameRate is { LongestMilliseconds: > 0 } s ? s.LongestMilliseconds.ToString("0.0", CultureInfo.CurrentCulture) : "—", "ms longest");
        }

        if (_values.TryGetValue(OverlayCatalog.CopiedPerFrame, out var copied))
        {
            var amount = Copied is double rate && _frames is { } frames && frames.Rendered.Fps > 0 ? f.MemoryBytes(rate / frames.Rendered.Fps) : FormattedValue.Unavailable;
            Put(copied, amount.Number, amount.IsUnavailable ? string.Empty : amount.Unit + " a frame");
        }

        void Memory(string id, double? bytes, string what)
        {
            if (_values.TryGetValue(id, out var value))
            {
                var amount = bytes is double b and > 0 ? f.MemoryBytes(b) : FormattedValue.Unavailable;
                Put(value, amount.Number, amount.IsUnavailable ? what : $"{amount.Unit} {what}".TrimEnd());
            }
        }

        Memory(OverlayCatalog.GameVram, _game.Video?.Used, string.Empty);
        Memory(OverlayCatalog.VramBudget, _game.Video?.Budget, "budget");
        Memory(OverlayCatalog.VramShared, _game.Video?.SharedUsed, "shared");
        if (_values.TryGetValue(OverlayCatalog.Pipelines, out var pipelines))
        {
            pipelines.IsShown = _game.Graphics is { Pipelines: > 0 };
            Put(pipelines, _game.Graphics?.Pipelines.ToString("N0", CultureInfo.CurrentCulture) ?? "—", "pipelines");
        }

        void Put(OverlayValueViewModel value, string number, string unit)
        {
            value.Number = number;
            value.Unit = unit;
            value.Color = Options.TextColor;
        }
    }

    /// <summary>What the suggestion goes by, or null while no game draws.</summary>
    private FrameLimitInputs? Limits()
    {
        if (_frames is not { } frames)
        {
            return null;
        }

        bool sample = _graphOf == GraphOf.Sample;
        return new FrameLimitInputs(
            sample ? 99 : Reading(MetricIds.GpuLoad(_context.GpuSlot)),
            Reading(MetricIds.CpuLoad),
            _game.Usage?.BusiestThread,
            _game.Video,
            frames.Shown.Fps,
            _pacingCap,
            RefreshHz,
            frames.Generating,
            _game.Graphics?.RenderScale,
            _game.Technologies);
    }

    private void OnSettingsChanged(string section)
    {
        if (section is not ("Overlay" or "All" or "Monitoring" or "Alerts"))
        {
            return;
        }

        Rebuild(_context.Monitor.Engine.LatestFrame);
        OnPropertyChanged(string.Empty); // every appearance property
        Panel.Refresh();
        foreach (var group in Groups)
        {
            group.Refresh();
        }
    }

    /// <summary>The items shown and which of them this PC reports: when it changes, the lines are rebuilt.</summary>
    private string LayoutKey(TelemetryFrame frame)
    {
        int slot = _context.GpuSlot;
        var shown = Shown.Where(id => IsAvailable(id, frame, slot));
        return $"{View}|{slot}|{Options.ShowLabels}|{string.Join(',', shown)}";
    }

    /// <summary>
    /// Whether an item has a place: frame rates and the game's readings always (they wait for a game), the rest when this
    /// computer reports them.
    /// </summary>
    private bool IsAvailable(string id, TelemetryFrame frame, int slot) =>
        id == OverlayCatalog.CopiedPerFrame ? _sample || frame.Contains(MetricIds.GpuPcieRx(slot))
        : OverlayCatalog.IsFrameRate(id) || OverlayCatalog.IsInsight(id) || OverlayCatalog.IsGame(id) || _readings.IsAvailable(id, frame, slot);

    private void Rebuild(TelemetryFrame frame)
    {
        int slot = _context.GpuSlot;
        _layoutKey = LayoutKey(frame);
        _values.Clear();
        _metrics.Clear();
        Groups.Clear();

        var shown = Shown.Where(id => OverlayCatalog.IsValue(id) && IsAvailable(id, frame, slot)).ToList();
        if (IsPanel)
        {
            // The panel has its own places for the frames, the copied data and the graphics memory; its rows are the hardware's
            // and the game's.
            Panel.Rebuild(Shown, shown.Contains(OverlayCatalog.CopiedPerFrame));
            shown.RemoveAll(id => id == OverlayCatalog.CopiedPerFrame || OverlayCatalog.GroupOf(id) is OverlayGroup.FrameRate or OverlayGroup.Video);
        }
        else if (ShowGraph && !shown.Any(OverlayCatalog.IsFrameRate))
        {
            shown.Insert(0, OverlayCatalog.Fps); // the graph sits on the FPS line
        }

        foreach (var group in Enum.GetValues<OverlayGroup>())
        {
            var values = new List<OverlayValueViewModel>();
            foreach (string id in shown.Where(i => OverlayCatalog.GroupOf(i) == group))
            {
                var value = new OverlayValueViewModel(id, this) { Color = Options.TextColor };
                values.Add(value);
                _values[id] = value;
                if (MetricFor(id, slot, frame) is { } metric)
                {
                    _metrics[id] = metric;
                }
            }

            if (values.Count > 0)
            {
                Groups.Add(new OverlayGroupViewModel(group.ToString(), GroupLabel(group), values, this));
            }
        }

        OnFrameValues(frame);
        ShowFrameRate();
        ShowGame();
        OnPropertyChanged(nameof(HasContent));
        OnPropertyChanged(nameof(NeedsFrameRates));
        OnPropertyChanged(nameof(NeedsFrameInsight));
    }

    private void OnFrameValues(TelemetryFrame frame)
    {
        var f = _context.Settings.Formatter;
        foreach (var (id, metric) in _metrics)
        {
            metric.Update(frame, f, _context.Monitor.Engine.Catalog);
            Show(_values[id], metric);
        }
    }

    private void Show(OverlayValueViewModel value, MetricViewModel metric)
    {
        value.Number = metric.Number;
        value.Unit = metric.Unit;
        value.Color = !Options.ColorWarnings ? Options.TextColor : metric.Level switch
        {
            ThresholdLevel.Critical => CriticalColor,
            ThresholdLevel.Elevated => WarningColor,
            _ => Options.TextColor,
        };
    }

    private void ShowFrameRate()
    {
        var stats = _frameRate;
        bool labels = Options.ShowLabels;
        if (_values.TryGetValue(OverlayCatalog.Fps, out var fps))
        {
            fps.Number = stats is { } s ? Math.Round(s.Fps).ToString("0", CultureInfo.CurrentCulture) : "—";
            fps.Unit = labels ? string.Empty : "FPS";
            fps.Color = Options.TextColor;
        }

        if (_values.TryGetValue(OverlayCatalog.FrameTime, out var frameTime))
        {
            frameTime.Number = stats is { FrameTimeMilliseconds: > 0 } s ? s.FrameTimeMilliseconds.ToString("0.0", CultureInfo.CurrentCulture) : "—";
            frameTime.Unit = "ms";
            frameTime.Color = Options.TextColor;
        }

        if (_values.TryGetValue(OverlayCatalog.LowFps, out var low))
        {
            low.Number = stats is { } s ? Math.Round(s.LowFps).ToString("0", CultureInfo.CurrentCulture) : "—";
            low.Unit = "1% low";
            low.Color = Options.TextColor;
        }

        var insight = _insight;
        if (_values.TryGetValue(OverlayCatalog.InputLatency, out var latency))
        {
            // PC Latency where the game reports it (NVIDIA Reflex), else from the last keyboard and mouse input to the screen.
            latency.Number = insight?.Latency is double ms ? Math.Round(ms).ToString("0", CultureInfo.CurrentCulture) : "—";
            latency.Unit = "ms lag";
            latency.Color = !Options.ColorWarnings || insight?.Latency is not double value ? Options.TextColor
                : value >= LatencyCritical ? CriticalColor : value >= LatencyWarning ? WarningColor : Options.TextColor;
        }
    }

    /// <summary>Input latency (ms) from which it is tinted amber, and red.</summary>
    public const double LatencyWarning = 60;

    public const double LatencyCritical = 100;

    private static string GroupLabel(OverlayGroup group) => group switch
    {
        OverlayGroup.FrameRate => "FPS",
        OverlayGroup.Graphics => "GPU",
        OverlayGroup.Processor => "CPU",
        OverlayGroup.Memory => "RAM",
        OverlayGroup.Game => "Game",
        _ => "VRAM",
    };

    private MetricViewModel? MetricFor(string id, int slot, TelemetryFrame? frame = null) => _readings.MetricFor(id, slot, frame);

    /// <summary>The graph's view of the frame-rate source: the program in front, and its pacing target.</summary>
    private sealed class Feed(OverlayViewModel overlay) : IFrameTimeFeed
    {
        public double TargetFrameTime => overlay._pacingCap > 0 && overlay._graphOf == GraphOf.Shown ? 1000.0 / overlay._pacingCap : 0;

        public double Scale => overlay.IsPanel ? overlay.Panel.GraphScale : 0;

        public int Read(Span<double> buffer, out double newestAgeMilliseconds)
        {
            newestAgeMilliseconds = 0;
            var of = overlay._graphOf;
            if (of == GraphOf.Sample)
            {
                return OverlaySample.FrameTimes(buffer);
            }

            if (overlay._processId is not int pid)
            {
                return 0;
            }

            return of switch
            {
                GraphOf.Reflex => overlay.FrameRates?.RecentOwnFrameTimes(pid, buffer, out newestAgeMilliseconds) ?? 0,
                GraphOf.Typed => overlay.FrameInsights?.RecentOwnFrameTimes(pid, buffer, out newestAgeMilliseconds) ?? 0,
                _ => overlay.FrameRates?.RecentFrameTimes(pid, buffer, out newestAgeMilliseconds) ?? 0,
            };
        }
    }
}
