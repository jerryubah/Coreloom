using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Coreloom.Core.Formatting;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;
using Coreloom.Core.Updates;

namespace Coreloom.ViewModels.Overlay;

/// <summary>A name and its value on the overlay's panel: "Windows budget  30.1 GB".</summary>
public sealed class OverlayFactViewModel(string id, string label, OverlayViewModel overlay) : ObservableObject
{
    private string _label = label;
    private string _number = "—";
    private string _rest = string.Empty;

    public string Id { get; } = id;

    public OverlayViewModel Overlay { get; } = overlay;

    public string Label
    {
        get => _label;
        set => SetProperty(ref _label, value);
    }

    /// <summary>The value: "30.1".</summary>
    public string Number
    {
        get => _number;
        set => SetProperty(ref _number, value);
    }

    /// <summary>What follows it, quieter: "GB", "of 31.6 GB", "ready".</summary>
    public string Rest
    {
        get => _rest;
        set => SetProperty(ref _rest, value);
    }

    public void Set(string number, string rest)
    {
        Number = number;
        Rest = rest;
    }
}

/// <summary>A part of the graphics memory bar: its color and its share of the whole bar (0–1).</summary>
public sealed record OverlaySegment(string Color, double Share);

/// <summary>One thing the game's graphics memory holds, in the bar's legend.</summary>
public sealed record OverlayMemoryKind(string Name, string Color, string Value, OverlayViewModel Overlay);

/// <summary>
/// The overlay's Compact and Expanded views (Windows, since 2.1.0): a panel with the frame rate as its headline, the real
/// frame rate under frame generation, the resolution the game renders at and shows, the frame times with their graph,
/// and in the Expanded view the hardware, the game's own use, and what fills its graphics memory. Filled by
/// <see cref="OverlayViewModel"/> twice a second.
/// </summary>
public sealed class OverlayPanelViewModel : ObservableObject
{
    /// <summary>Colors of the graphics memory's kinds, and of the rest of it.</summary>
    private static readonly (GraphicsMemoryKind Kind, string Name, string Color)[] Kinds =
    [
        (GraphicsMemoryKind.Textures, "Textures", "#5B8CFF"),
        (GraphicsMemoryKind.RenderTargets, "Render targets", "#9B7BFF"),
        (GraphicsMemoryKind.Geometry, "Geometry", "#38C6D9"),
        (GraphicsMemoryKind.RayTracing, "Ray tracing", "#45D6A0"),
        (GraphicsMemoryKind.Streamed, "Streamed", "#FFB454"),
        (GraphicsMemoryKind.Copies, "Copies", "#FF7AB6"),
    ];

    private const string OtherColor = "#7D8696";

    private readonly OverlayViewModel _overlay;
    private OverlayFactViewModel? _longest, _veryLow, _latency, _copied, _budget, _shared;
    private FrameLimitKind _limit;
    private FrameLimitKind _nextLimit;
    private int _limitHeld;
    private double _graphTick;

    internal OverlayPanelViewModel(OverlayViewModel overlay)
    {
        _overlay = overlay;
    }

    /// <summary>The overlay it belongs to (colors, the graph's feed, the hardware's rows).</summary>
    public OverlayViewModel Overlay => _overlay;

    /// <summary>"2.1.0" beside Coreloom's name.</summary>
    public string Version => RunningVersion;

    /// <summary>This program's version (the page shots, which are built without one, set it).</summary>
    internal static string RunningVersion { get; set; } = SemanticVersion.TryParse(typeof(OverlayPanelViewModel).Assembly.GetName().Version?.ToString(3), out var v) ? v.ToString() : string.Empty;

    // ---- Layout: which parts there are ---------------------------------------------------------------------------

    public bool ShowHeader { get; private set; }

    public bool ShowsFps { get; private set; }

    public bool ShowsFrameTime { get; private set; }

    public bool ShowsLow { get; private set; }

    /// <summary>The frame time and the 1% low in one row (Compact), or the frame time above the graph and the lows below it (Expanded).</summary>
    public bool ShowsInlineTimes => _overlay.IsCompact && (ShowsFrameTime || ShowsLow);

    public bool ShowsFrameTimeRow => _overlay.IsExpanded && ShowsFrameTime;

    public bool ShowsGraph { get; private set; }

    /// <summary>The lows, the longest frame and the input latency, beside each other.</summary>
    public ObservableCollection<OverlayFactViewModel> Times { get; } = [];

    public bool HasTimes => Times.Count > 0;

    /// <summary>The graph along the bottom edge (Compact).</summary>
    public bool ShowsEdgeGraph => _overlay.IsCompact && ShowsGraph;

    /// <summary>The graph with its marks among the rest (Expanded).</summary>
    public bool ShowsMarkedGraph => _overlay.IsExpanded && ShowsGraph;

    public bool HasRows => _overlay.Groups.Count > 0 || Facts.Count > 0;

    /// <summary>Facts under the hardware's rows (copied per frame).</summary>
    public ObservableCollection<OverlayFactViewModel> Facts { get; } = [];

    /// <summary>Facts under the graphics memory (Windows' budget, shared memory).</summary>
    public ObservableCollection<OverlayFactViewModel> VideoFacts { get; } = [];

    private OverlayFactViewModel? _low;

    /// <summary>The readings chosen changed: builds the parts again.</summary>
    internal void Rebuild(IReadOnlyCollection<string> shown, bool copied)
    {
        ShowHeader = _overlay.ShowsHeader;
        ShowsFps = shown.Contains(OverlayCatalog.Fps);
        ShowsFrameTime = shown.Contains(OverlayCatalog.FrameTime);
        ShowsLow = shown.Contains(OverlayCatalog.LowFps);
        ShowsGraph = shown.Contains(OverlayCatalog.FrameGraph);
        Times.Clear();
        Facts.Clear();
        VideoFacts.Clear();
        _low = _overlay.IsExpanded && ShowsLow ? Add(Times, OverlayCatalog.LowFps, "1% low") : null;
        _veryLow = shown.Contains(OverlayCatalog.VeryLowFps) ? Add(Times, OverlayCatalog.VeryLowFps, "0.1% low") : null;
        _longest = shown.Contains(OverlayCatalog.LongestFrame) ? Add(Times, OverlayCatalog.LongestFrame, "Longest, last minute") : null;
        _latency = shown.Contains(OverlayCatalog.InputLatency) ? Add(Times, OverlayCatalog.InputLatency, "Input latency") : null;
        _copied = copied ? Add(Facts, OverlayCatalog.CopiedPerFrame, "Copied per frame") : null;
        _budget = shown.Contains(OverlayCatalog.VramBudget) ? Add(VideoFacts, OverlayCatalog.VramBudget, "Windows budget") : null;
        _shared = shown.Contains(OverlayCatalog.VramShared) ? Add(VideoFacts, OverlayCatalog.VramShared, "Shared memory") : null;
        _showsReal = shown.Contains(OverlayCatalog.RealFps);
        _showsResolution = shown.Contains(OverlayCatalog.Resolution);
        _showsVram = shown.Contains(OverlayCatalog.GameVram);
        _showsKinds = shown.Contains(OverlayCatalog.VramKinds);
        _showsPipelines = shown.Contains(OverlayCatalog.Pipelines);
        OnPropertyChanged(string.Empty);
    }

    private OverlayFactViewModel Add(ObservableCollection<OverlayFactViewModel> list, string id, string label)
    {
        var fact = new OverlayFactViewModel(id, label, _overlay);
        list.Add(fact);
        return fact;
    }

    // ---- The frames ------------------------------------------------------------------------------------------------

    private bool _showsReal, _showsResolution, _showsVram, _showsKinds, _showsPipelines;

    /// <summary>"103", the frames on the screen.</summary>
    public string Fps { get; private set; } = "—";

    /// <summary>The text's color; the dash without a game is quieter, or it reads as a bar.</summary>
    public string FpsColor => Fps == "—" ? _overlay.LineColor : _overlay.TextColor;

    /// <summary>"26", the frames the game renders itself; only while frame generation is on (else it's the same number).</summary>
    public string RealFps { get; private set; } = string.Empty;

    public bool HasRealFps { get; private set; }

    /// <summary>"2288×960", what the game renders at (or all there is to say when only the output is known).</summary>
    public string RenderText { get; private set; } = string.Empty;

    /// <summary>" to 3440×1440", or " native".</summary>
    public string OutputText { get; private set; } = string.Empty;

    /// <summary>"DLSS 2×" with frame generation, "67 %" when something upscales, else empty.</summary>
    public string GeneratorText { get; private set; } = string.Empty;

    public bool HasResolution { get; private set; }

    /// <summary>"Real frame time" while frames are generated: the time between the game's own frames.</summary>
    public string FrameTimeLabel { get; private set; } = "Frame time";

    /// <summary>"39.0".</summary>
    public string FrameTime { get; private set; } = "—";

    /// <summary>"11", the 1% low in the Compact view's row.</summary>
    public string Low { get; private set; } = "—";

    // ---- The graph's scale -------------------------------------------------------------------------------------------

    /// <summary>Frame times the graph can be marked at (milliseconds): 240, 120, 60, 30, 20, 15, 10 and 5 FPS.</summary>
    private static readonly double[] Ticks = [1000 / 240.0, 1000 / 120.0, 1000 / 60.0, 1000 / 30.0, 50, 1000 / 15.0, 100, 200];

    /// <summary>How far above its upper mark the graph goes.</summary>
    public const double Headroom = 1.25;

    /// <summary>The graph's upper mark: "33".</summary>
    public string UpperMark { get; private set; } = string.Empty;

    /// <summary>Its lower one, with the unit: "17 ms".</summary>
    public string LowerMark { get; private set; } = string.Empty;

    /// <summary>Milliseconds at the top of the graph (0: it scales itself, without marks).</summary>
    public double GraphScale => _overlay.IsExpanded && ShowsGraph ? _graphTick * Headroom : 0;

    /// <summary>The mark that leaves room above the typical frame and the slow ones, held on to while it still fits.</summary>
    private void Mark(double frameTime, double lowFrameTime)
    {
        double wanted = Math.Max(frameTime * 1.05, Math.Min(lowFrameTime, frameTime * 2));
        if (wanted <= 0 || !double.IsFinite(wanted))
        {
            wanted = Ticks[2];
        }

        if (_graphTick <= 0 || wanted > _graphTick * 1.12 || wanted < _graphTick * 0.42)
        {
            _graphTick = Ticks.FirstOrDefault(t => t * 1.08 >= wanted, Ticks[^1]);
            UpperMark = Math.Round(_graphTick).ToString("0", CultureInfo.CurrentCulture);
            double half = _graphTick / 2;
            LowerMark = half.ToString(half < 4 ? "0.#" : "0", CultureInfo.CurrentCulture) + " ms";
            OnPropertyChanged(nameof(UpperMark));
            OnPropertyChanged(nameof(LowerMark));
            OnPropertyChanged(nameof(GraphScale));
        }
    }

    // ---- What limits the frame rate ----------------------------------------------------------------------------------

    public bool HasSuggestion { get; private set; }

    public string SuggestionTitle { get; private set; } = string.Empty;

    public string SuggestionTip { get; private set; } = string.Empty;

    /// <summary>A verdict shows once it has held for a second and a half, so it doesn't flicker between two.</summary>
    private void Suggest(FrameLimitInputs? inputs)
    {
        if (inputs is not { } i)
        {
            _limitHeld = 0;
            HasSuggestion = false;
            return;
        }

        var kind = FrameLimits.Judge(i);
        _limitHeld = kind == _nextLimit ? _limitHeld + 1 : 1;
        _nextLimit = kind;
        if (_limitHeld >= 3)
        {
            _limit = kind;
            HasSuggestion = true;
        }

        if (HasSuggestion)
        {
            SuggestionTitle = FrameLimits.Title(_limit);
            SuggestionTip = FrameLimits.Tip(_limit, i);
        }
    }

    // ---- Graphics memory -----------------------------------------------------------------------------------------------

    public bool HasVram { get; private set; }

    /// <summary>"12.7" of the game's.</summary>
    public string VramUsed { get; private set; } = string.Empty;

    /// <summary>"of 32.0 GB", the card's.</summary>
    public string VramOf { get; private set; } = string.Empty;

    /// <summary>The bar: what fills it, as shares of the card's memory.</summary>
    public IReadOnlyList<OverlaySegment> Segments { get; private set; } = [];

    /// <summary>Where Windows' budget is on the bar (0–1), or 0 when unknown.</summary>
    public double BudgetMark { get; private set; }

    public IReadOnlyList<OverlayMemoryKind> MemoryKinds { get; private set; } = [];

    public bool HasMemoryKinds => MemoryKinds.Count > 0;

    public bool HasVideoFacts => VideoFacts.Count > 0 && HasVideo;

    /// <summary>Windows told what the game's graphics memory is.</summary>
    public bool HasVideo { get; private set; }

    public bool HasPipelines { get; private set; }

    /// <summary>"13,812" (compiled shaders with their settings, ready to use).</summary>
    public string Pipelines { get; private set; } = string.Empty;

    /// <summary>Fills the panel in from what is known now; without a game in front, dashes and only the parts that stay.</summary>
    internal void Update(GameFrames? frames, GameReadings readings, FrameInsight? insight, double cardMemory, double? copiedPerSecond, string generator, FrameLimitInputs? limits, UnitFormatter f)
    {
        var culture = CultureInfo.CurrentCulture;
        string Whole(double value) => Math.Round(value).ToString("0", culture);

        Fps = frames is { } shown ? Whole(shown.Shown.Fps) : "—";
        HasRealFps = _showsReal && frames is { Generating: true };
        RealFps = HasRealFps ? Whole(frames!.Value.Own!.Value.Fps) : string.Empty;

        var own = frames?.Rendered;
        FrameTimeLabel = frames is { Generating: true } && _showsReal ? "Real frame time" : "Frame time";
        FrameTime = own is { FrameTimeMilliseconds: > 0 } t ? t.FrameTimeMilliseconds.ToString("0.0", culture) : "—";
        string low = own is { LowFps: > 0 } l ? Whole(l.LowFps) : "—";
        Low = low;
        _low?.Set(low, string.Empty);
        _veryLow?.Set(own is { VeryLowFps: > 0 } vl ? Whole(vl.VeryLowFps) : "—", string.Empty);
        _longest?.Set(own is { LongestMilliseconds: > 0 } lm ? lm.LongestMilliseconds.ToString("0.0", culture) : "—", own is { LongestMilliseconds: > 0 } ? "ms" : string.Empty);
        _latency?.Set(insight?.Latency is double ms ? Whole(ms) : "—", insight?.Latency is null ? string.Empty : "ms");
        Mark(own?.FrameTimeMilliseconds ?? 0, own is { LowFps: > 0 } slow ? 1000 / slow.LowFps : 0);

        Resolution(frames, readings.Graphics, generator);
        _copied?.Set("—", string.Empty);
        if (_copied is not null && copiedPerSecond is double rate && own is { Fps: > 0 } per)
        {
            var amount = f.MemoryBytes(rate / per.Fps);
            _copied.Set(amount.Number, amount.Unit);
        }

        Video(readings, cardMemory, f);
        HasPipelines = _showsPipelines && readings.Graphics is { Pipelines: > 0 };
        Pipelines = HasPipelines ? readings.Graphics!.Pipelines.ToString("N0", culture) : string.Empty;
        Suggest(limits);
        OnPropertyChanged(string.Empty);
    }

    private void Resolution(GameFrames? frames, GraphicsSummary? graphics, string generator)
    {
        static string Size((int Width, int Height) size) => $"{size.Width}×{size.Height}";

        bool generating = frames is { Generating: true };
        GeneratorText = !_showsResolution ? string.Empty
            : generating ? generator
            : graphics is { Upscaled: true, RenderScale: double scale } ? $"{Math.Round(scale * 100).ToString("0", CultureInfo.CurrentCulture)} %"
            : string.Empty;
        (RenderText, OutputText) = !_showsResolution || graphics?.Output is not { } output ? (string.Empty, string.Empty)
            : graphics.Render is not { } render ? (Size(output), string.Empty)
            : graphics.RenderScale is >= 0.98 and <= 1.02 ? (Size(output), " native")
            : (Size(render), $" to {Size(output)}");
        HasResolution = RenderText.Length > 0 || GeneratorText.Length > 0;
    }

    private void Video(GameReadings readings, double cardMemory, UnitFormatter f)
    {
        double counted = _showsKinds && readings.Graphics is { } objects ? objects.Memory.Values.Sum() : 0;
        HasVram = _showsVram && readings.Video is { Used: > 0 };
        if (readings.Video is not { Used: > 0 } video)
        {
            // Windows doesn't say how much the game holds: the kinds counted, without a whole to set them against.
            HasVideo = counted > 0;
            (Segments, BudgetMark, VramUsed, VramOf) = ([], 0, string.Empty, string.Empty);
            MemoryKinds = [.. Kinds.Where(k => counted > 0 && readings.Graphics!.Memory.GetValueOrDefault(k.Kind) >= counted * 0.004)
                .Select(k => new OverlayMemoryKind(k.Name, k.Color, Size(readings.Graphics!.Memory[k.Kind], counted, f).Number, _overlay))];
            _budget?.Set("—", string.Empty);
            _shared?.Set("—", string.Empty);
            return;
        }

        HasVideo = true;

        double whole = Math.Max(Math.Max(cardMemory, video.Used), video.Budget);
        (VramUsed, VramOf) = Of(video.Used, cardMemory > 0 ? cardMemory : video.Budget, f);
        BudgetMark = video.Budget > 0 && whole > 0 ? video.Budget / whole : 0;

        var segments = new List<OverlaySegment>();
        var kinds = new List<OverlayMemoryKind>();
        double left = video.Used;
        void Part(string name, string color, double bytes)
        {
            bytes = Math.Min(bytes, left);
            if (bytes < Math.Max(video.Used * 0.004, 1))
            {
                return; // too little to see, or to matter
            }

            left -= bytes;
            segments.Add(new OverlaySegment(color, bytes / whole));
            kinds.Add(new OverlayMemoryKind(name, color, Size(bytes, video.Used, f).Number, _overlay));
        }

        if (readings.Graphics is { } graphics && _showsKinds)
        {
            foreach (var (kind, name, color) in Kinds)
            {
                Part(name, color, graphics.Memory.GetValueOrDefault(kind));
            }

            Part(kinds.Count > 0 ? "Other" : "In use", OtherColor, left);
        }
        else
        {
            segments.Add(new OverlaySegment(Kinds[0].Color, video.Used / whole));
        }

        Segments = segments;
        MemoryKinds = kinds.Count > 1 ? kinds : [];

        if (_budget is not null)
        {
            var budget = video.Budget > 0 ? Size(video.Budget, video.Used, f) : FormattedValue.Unavailable;
            _budget.Set(budget.Number, budget.Unit);
        }

        if (_shared is not null)
        {
            var (used, of) = Of(video.SharedUsed, video.SharedBudget, f);
            _shared.Set(used, of);
        }
    }

    /// <summary>Gigabytes with one decimal, as the rest of the panel's memory; megabytes for a game that uses less than one.</summary>
    private static FormattedValue Size(double bytes, double measure, UnitFormatter f) =>
        measure >= f.MemoryByteBase * f.MemoryByteBase * f.MemoryByteBase ? f.MemoryBytesAs(bytes, 3) : f.MemoryBytesAs(bytes, 2, 0);

    /// <summary>"12.7" and "of 31.8 GB", or "12.7" and "GB" without a whole.</summary>
    private static (string Used, string Of) Of(double used, double whole, UnitFormatter f)
    {
        double measure = Math.Max(used, whole);
        var a = Size(used, measure, f);
        return (a.Number, whole > 0 ? $"of {Size(whole, measure, f)}" : a.Unit);
    }

    // ---- Sizes (everything follows the overlay's text size) -------------------------------------------------------------

    private double Em => _overlay.FontSize;

    /// <summary>The panel's width: the same whatever it shows, so it never jumps while you play.</summary>
    public double Width => Math.Round(Em * 21);

    /// <summary>The headline's size.</summary>
    public double HeadlineSize => Math.Round(Em * 3.3, 1);

    /// <summary>The real frame rate's number.</summary>
    public double RealSize => Math.Round(Em * 1.5, 1);

    public double SmallSize => Math.Round(Em * 0.86, 1);

    public double TinySize => Math.Round(Em * 0.76, 1);

    public double MarkSize => Math.Round(Em * 1.35, 1);

    public double GraphHeight => Math.Round(Em * (_overlay.IsExpanded ? 4.6 : 2.9));

    /// <summary>How far the graph's marks are below its top.</summary>
    public string UpperMarkMargin => Down(GraphHeight * (1 - (1 / Headroom)));

    public string LowerMarkMargin => Down(GraphHeight * (1 - (0.5 / Headroom)));

    /// <summary>The same for their labels, centered on the marks.</summary>
    public string UpperLabelMargin => Down((GraphHeight * (1 - (1 / Headroom))) - (TinySize * 0.68));

    public string LowerLabelMargin => Down((GraphHeight * (1 - (0.5 / Headroom))) - (TinySize * 0.68));

    private static string Down(double by) => $"0,{Math.Round(Math.Max(0, by), 1).ToString(CultureInfo.InvariantCulture)},0,0";

    public double MarksWidth => Math.Round(Em * 2.75);

    /// <summary>The width of one value in the hardware's rows, so they line up in columns.</summary>
    public double ValueWidth => Math.Floor((Width - (2 * Side) - LabelWidth) / ValueColumns * 10) / 10;

    private const int ValueColumns = 3;

    /// <summary>The least width of a low; the last one ("Longest, last minute") takes what its name needs.</summary>
    public double TimeWidth => Math.Floor((Width - (2 * Side)) * 0.29);

    public double LabelWidth => Math.Round(Em * 3.2);

    public double BarHeight => Math.Max(4, Math.Round(Em * 0.5));

    public double SwatchSize => Math.Max(5, Math.Round(Em * 0.5));

    /// <summary>Space at the panel's sides.</summary>
    public string Sides => $"{Side},0,{Side},0";

    /// <summary>Between Coreloom's mark and its name.</summary>
    public string NameSpacing => $"{Math.Round(Em * 0.5)},0,0,0";

    /// <summary>Between the frame rate and what stands beside it.</summary>
    public string BesideFps => $"{Math.Round(Em * 0.7)},0,0,{Math.Round(Em * 0.42)}";

    public string HeadlineSpacing => $"{Side},{Math.Round(Em * (ShowHeader ? 0.15 : -0.25))},{Side},0";

    /// <summary>The frame rate's line is lower than its font's own, so nothing gapes above and below the number.</summary>
    public double HeadlineHeight => Math.Round(HeadlineSize * 1.12);

    public string CardPadding => $"{Math.Round(Em * 0.7)},{Math.Round(Em * 0.55)},{Math.Round(Em * 0.7)},{Math.Round(Em * 0.6)}";

    public double CardRadius => Math.Round(Em * 0.6);

    /// <summary>Space around one kind of memory in the legend; the list reaches as far past the side as the last column's.</summary>
    public string KindSpacing => $"0,{Math.Round(Em * 0.24)},{Math.Round(Em * 1.3)},0";

    public string KindsMargin => $"0,{Math.Round(Em * 0.3)},{-Math.Round(Em * 1.3)},0";

    /// <summary>Space around the panel's content, top and bottom (none under the Compact view's graph, which reaches the edge).</summary>
    public string Content => $"0,{Math.Round(Em * 0.8)},0,{(_overlay.IsCompact && ShowsGraph ? 0 : Math.Round(Em * 0.85))}";

    /// <summary>Space above a part of the panel.</summary>
    public string PartSpacing => $"{Side},{Math.Round(Em * 0.7)},{Side},0";

    public string ResolutionSpacing => $"{Side},{Math.Round(Em * 0.1)},{Side},0";

    public string GraphSpacing => $"{Side},{Math.Round(Em * 0.3)},{Side},0";

    public string EdgeGraphSpacing => $"0,{Math.Round(Em * 0.1)},0,0";

    public string PipelinesSpacing => $"0,{Math.Round(Em * 0.6)},0,0";

    public string RowSpacing => $"0,{Math.Round(Em * 0.28)},0,0";

    private double Side => Math.Round(Em * 0.95);

    internal void Refresh() => OnPropertyChanged(string.Empty);
}
