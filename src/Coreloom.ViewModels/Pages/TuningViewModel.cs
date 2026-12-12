using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coreloom.Core.Settings;
using Coreloom.Core.Tuning;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Pages;

/// <summary>A preset on the page: one of the card's ready-made ones, or the user's own.</summary>
public sealed class TuningPresetViewModel : ObservableObject
{
    private bool _isApplied;

    public TuningPresetViewModel(string id, string name, TuningPresetKind kind, string summary, GpuTune tune, TuningViewModel owner)
    {
        Id = id;
        Name = name;
        Kind = kind;
        Summary = KeepUnits(summary);
        Tune = tune;
        ApplyCommand = new AsyncRelayCommand(() => owner.ApplyPresetAsync(this), () => !owner.IsBusy);
        DeleteCommand = new RelayCommand(() => owner.DeletePreset(this), () => IsCustom);
    }

    public string Id { get; }

    public string Name { get; }

    public TuningPresetKind Kind { get; }

    public string Summary { get; }

    public GpuTune Tune { get; }

    /// <summary>The values, each number kept on one line with its unit so a narrow card wraps between them.</summary>
    public string Values => Tune.IsStock ? "No offsets · the card's own limits" : KeepUnits(Tune.Describe());

    /// <summary>Keeps each number on one line with its unit ("2,700 MHz", "0.90 V", "85 %"), so a narrow card wraps between them.</summary>
    internal static string KeepUnits(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"(\d) (MHz|V|W|%|°C)(?![\p{L}])", "$1\u00A0$2");

    public string KindText => Kind switch
    {
        TuningPresetKind.Undervolt => "Undervolt",
        TuningPresetKind.Overclock => "Overclock",
        TuningPresetKind.Custom => "Yours",
        _ => "Stock",
    };

    public string IconKey => Kind switch
    {
        TuningPresetKind.Undervolt => "Icon.Power",
        TuningPresetKind.Overclock => "Icon.Rocket",
        TuningPresetKind.Custom => "Icon.Edit",
        _ => "Icon.Gpu",
    };

    public bool IsCustom => Kind == TuningPresetKind.Custom;

    public bool IsApplied
    {
        get => _isApplied;
        set => SetProperty(ref _isApplied, value);
    }

    public IAsyncRelayCommand ApplyCommand { get; }

    public IRelayCommand DeleteCommand { get; }
}

/// <summary>A line of the stabilizer's history.</summary>
public sealed record TuningEventViewModel(string When, string Text);

/// <summary>
/// The Gaming page's Overclocking &amp; Undervolting section (since 1.9.6; Windows, NVIDIA cards): ready-made presets for
/// the card and the user's own, the automatic overclock and undervolt, the voltage/frequency curve and manual values, a
/// fan curve, and the stabilizer that steps a tuning back after a crash. Every tuning is checked with a short stress
/// test when it's applied from a preset or the editor, and nothing sets a voltage: the card's firmware keeps choosing
/// it, inside its own limits.
/// </summary>
public sealed partial class TuningViewModel : ObservableObject
{
    private const string Section = "Tuning";
    private const int CheckSeconds = 20;
    private readonly SettingsService _settings;
    private readonly IGpuTuningService _service;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly Func<DateTimeOffset> _now;
    private GpuTuningStatus _status = new();
    private CancellationTokenSource? _scanStop;
    private bool _isBusy;
    private bool _isScanning;
    private bool _isEditorOpen;
    private string? _message;
    private bool _messageIsWarning;
    private string _scanTitle = "";
    private string _scanStep = "";
    private double _scanProgress;
    private string? _scanOutcome;
    private int _draftCore;
    private int _draftMemory;
    private int _draftPower = 100;
    private int _draftCap;
    private bool _draftCapOn;
    private string _newPresetName = "";
    private bool _initialized;
    private IReadOnlyList<VfPoint> _tunedCurve = [];
    private IReadOnlyList<FanPoint> _fanPoints;

    public TuningViewModel(SettingsService settings, IGpuTuningService service, bool isMac, Func<DateTimeOffset>? now = null)
    {
        _settings = settings;
        _service = service;
        IsMac = isMac;
        _now = now ?? (() => DateTimeOffset.Now);
        _fanPoints = Options.FanCurve;
        ResetCommand = new AsyncRelayCommand(ResetAsync, () => !IsBusy);
        StartOverclockCommand = new AsyncRelayCommand(() => ScanAsync(TuningScanKind.Overclock), () => !IsBusy && IsAvailable);
        StartUndervoltCommand = new AsyncRelayCommand(() => ScanAsync(TuningScanKind.Undervolt), () => !IsBusy && IsAvailable);
        CancelScanCommand = new RelayCommand(() => _scanStop?.Cancel(), () => IsScanning);
        ApplyDraftCommand = new AsyncRelayCommand(ApplyDraftAsync, () => !IsBusy && IsAvailable);
        RevertDraftCommand = new RelayCommand(LoadDraft);
        SavePresetCommand = new RelayCommand(SavePreset, () => !string.IsNullOrWhiteSpace(NewPresetName));
        OpenEditorCommand = new RelayCommand(() => IsEditorOpen = true);
        CloseEditorCommand = new RelayCommand(() => IsEditorOpen = false);
        OpenActivityLogCommand = new RelayCommand(() => IsActivityLogOpen = true);
        CloseActivityLogCommand = new RelayCommand(() => IsActivityLogOpen = false);
        ResetFanCurveCommand = new RelayCommand(() => SetFanPoints(FanCurves.Default));
        _service.Instability += (_, notice) => Post(() => OnInstability(notice));
        LoadDraft();
        RebuildPresets();
        RebuildHistory();
    }

    private TuningSettings Options => _settings.Current.Tuning;

    public bool IsMac { get; }

    /// <summary>The section shows (Windows).</summary>
    public bool IsShown => !IsMac;

    public bool IsAvailable => _status.Available;

    public string? Problem => _status.Available ? null : _status.Problem;

    public string Card => string.IsNullOrEmpty(_status.Card) ? "Graphics card" : _status.Card;

    public GpuTuneLimits Limits => _status.Limits;

    // ---- What's applied ---------------------------------------------------------------------------------------

    public bool IsTuned => !Options.Applied.IsStock;

    public string AppliedName => Options.Applied.IsStock ? "Stock" : Options.AppliedName ?? "Custom";

    public string AppliedDetail => Options.Applied.IsStock
        ? "The card runs on its own clocks, voltage and power limit."
        : Options.Applied.Describe();

    public string LiveText
    {
        get
        {
            var s = _status;
            var parts = new List<string>();
            if (s.CoreClock is int clock)
            {
                parts.Add($"{clock.ToString("N0", CultureInfo.InvariantCulture)} MHz");
            }

            if (s.MilliVolts is double mv && mv > 0)
            {
                parts.Add($"{mv / 1000:0.000} V");
            }

            if (s.Temperature is double t)
            {
                parts.Add($"{t:0} °C");
            }

            if (s.PowerWatts is double w)
            {
                parts.Add($"{w:0} W");
            }

            if (s.FanPercent is int fan)
            {
                parts.Add($"fans {fan} %");
            }

            return parts.Count == 0 ? "" : string.Join("  ·  ", parts);
        }
    }

    /// <summary>The card's temperature now (°C), for the fan graph.</summary>
    public double? Temperature => _status.Temperature;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                NotifyCommands();
            }
        }
    }

    /// <summary>The last thing that happened (applied, a check failed, a step back), shown under the status.</summary>
    public string? Message
    {
        get => _message;
        private set
        {
            if (SetProperty(ref _message, value))
            {
                OnPropertyChanged(nameof(HasMessage));
            }
        }
    }

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    public bool MessageIsWarning
    {
        get => _messageIsWarning;
        private set => SetProperty(ref _messageIsWarning, value);
    }

    // ---- Presets ---------------------------------------------------------------------------------------------

    public ObservableCollection<TuningPresetViewModel> Presets { get; } = [];

    public ObservableCollection<TuningPresetViewModel> CustomPresets { get; } = [];

    public bool HasCustomPresets => CustomPresets.Count > 0;

    public bool HasPresets => Presets.Count > 0;

    public string PresetsTitle => TuningPresets.Identify(_status.Card) is { } family ? $"Presets for the {family.Name}" : "Presets";

    public string PresetsNote => HasPresets
        ? "Starting points from results commonly reported for this card. Each card is different, so Coreloom runs a 20-second check when you apply one."
        : "Coreloom has no ready-made presets for this card yet: the automatic scans find its own values.";

    public string NewPresetName
    {
        get => _newPresetName;
        set
        {
            if (SetProperty(ref _newPresetName, value))
            {
                SavePresetCommand.NotifyCanExecuteChanged();
            }
        }
    }

    // ---- The editor: manual values and the curve -----------------------------------------------------------

    public bool IsEditorOpen
    {
        get => _isEditorOpen;
        set
        {
            if (SetProperty(ref _isEditorOpen, value) && value)
            {
                LoadDraft();
            }
        }
    }

    public int DraftCore
    {
        get => _draftCore;
        set
        {
            if (SetProperty(ref _draftCore, Math.Clamp(value, Math.Max(Limits.CoreMin, -GpuTuneLimits.HardCoreMax), Math.Min(Limits.CoreMax, GpuTuneLimits.HardCoreMax))))
            {
                DraftChanged();
            }
        }
    }

    public int DraftMemory
    {
        get => _draftMemory;
        set
        {
            if (SetProperty(ref _draftMemory, Math.Clamp(value, Math.Max(Limits.MemoryMin, -GpuTuneLimits.HardMemoryMax), Math.Min(Limits.MemoryMax, GpuTuneLimits.HardMemoryMax))))
            {
                DraftChanged();
            }
        }
    }

    public int DraftPower
    {
        get => _draftPower;
        set
        {
            if (SetProperty(ref _draftPower, Math.Clamp(value, Limits.PowerMinPercent, Math.Max(Limits.PowerMinPercent, Limits.PowerMaxPercent))))
            {
                DraftChanged();
            }
        }
    }

    public bool DraftCapOn
    {
        get => _draftCapOn;
        set
        {
            if (SetProperty(ref _draftCapOn, value))
            {
                if (value && _draftCap == 0)
                {
                    _draftCap = TuningPresets.Identify(_status.Card)?.UndervoltCap ?? Math.Min(Limits.ClockCapMax, 2600);
                    OnPropertyChanged(nameof(DraftCap));
                }

                DraftChanged();
            }
        }
    }

    public int DraftCap
    {
        get => _draftCap;
        set
        {
            if (SetProperty(ref _draftCap, Math.Clamp(value, Limits.ClockCapMin, Limits.ClockCapMax)))
            {
                DraftChanged();
            }
        }
    }

    /// <summary>The sliders' ranges: the card's own, inside Coreloom's +500 MHz core and +3,000 MHz memory.</summary>
    public int CoreSliderMin => Math.Max(Limits.CoreMin, -GpuTuneLimits.HardCoreMax);

    public int CoreSliderMax => Math.Min(Limits.CoreMax, GpuTuneLimits.HardCoreMax);

    public int MemorySliderMin => Math.Max(Limits.MemoryMin, -GpuTuneLimits.HardMemoryMax);

    public int MemorySliderMax => Math.Min(Limits.MemoryMax, GpuTuneLimits.HardMemoryMax);

    public GpuTune Draft => Limits.Clamp(new GpuTune
    {
        CoreOffsetMHz = DraftCore,
        MemoryOffsetMHz = DraftMemory,
        PowerPercent = DraftPower,
        MaxClockMHz = DraftCapOn ? DraftCap : 0,
    });

    public string DraftCoreText => $"{GpuTune.Signed(DraftCore)} MHz";

    public string DraftMemoryText => $"{GpuTune.Signed(DraftMemory)} MHz";

    public string DraftPowerText => Limits.DefaultPowerWatts > 0
        ? $"{DraftPower} %  ({Limits.DefaultPowerWatts * DraftPower / 100:0} W)"
        : $"{DraftPower} %";

    public string DraftCapText => DraftCapOn ? $"{DraftCap.ToString("N0", CultureInfo.InvariantCulture)} MHz" : "No cap";

    public bool HasCurve => _status.Curve.Count >= 4;

    public IReadOnlyList<VfPoint> StockCurve => _status.Curve;

    public IReadOnlyList<VfPoint> TunedCurve => _tunedCurve;

    /// <summary>"Holds 2,700 MHz from 0.905 V (stock: 1.050 V)", for the curve.</summary>
    public string CurveSummary
    {
        get
        {
            if (!HasCurve || VfCurve.TopOf(StockCurve, Draft) is not { } top)
            {
                return "";
            }

            var stockTop = VfCurve.TopOf(StockCurve, GpuTune.Stock);
            string stock = stockTop is { } s ? $" (stock: {s.MHz.ToString("N0", CultureInfo.InvariantCulture)} MHz at {s.MilliVolts / 1000.0:0.000} V)" : "";
            return $"Reaches {top.MHz.ToString("N0", CultureInfo.InvariantCulture)} MHz at {top.MilliVolts / 1000.0:0.000} V{stock}.";
        }
    }

    /// <summary>The curve editor's handle was dragged to a point: the curve passes through it and stays flat after it.</summary>
    public void MoveCurveHandle(int milliVolts, int mhz)
    {
        if (!HasCurve)
        {
            return;
        }

        var tune = Limits.Clamp(VfCurve.Through(StockCurve, milliVolts, mhz, Draft));
        _draftCore = tune.CoreOffsetMHz;
        _draftCap = tune.MaxClockMHz > 0 ? tune.MaxClockMHz : _draftCap;
        _draftCapOn = tune.MaxClockMHz > 0;
        OnPropertyChanged(nameof(DraftCore));
        OnPropertyChanged(nameof(DraftCap));
        OnPropertyChanged(nameof(DraftCapOn));
        DraftChanged();
    }

    /// <summary>Where the curve editor's handle sits: the top of the tuned curve.</summary>
    public VfPoint? CurveHandle => HasCurve && VfCurve.TopOf(StockCurve, Draft) is { } top ? new VfPoint(top.MilliVolts, top.MHz) : null;

    // ---- Fans --------------------------------------------------------------------------------------------------

    public bool HasFans => Limits.Fans > 0;

    public bool FanCurveEnabled
    {
        get => Options.FanCurveEnabled;
        set
        {
            if (Options.FanCurveEnabled == value)
            {
                return;
            }

            _settings.Update(Section, s => s.Tuning.FanCurveEnabled = value);
            _service.SetFanCurve(value ? Options.FanCurve : null);
            OnPropertyChanged();
            OnPropertyChanged(nameof(FanSummary));
        }
    }

    public IReadOnlyList<FanPoint> FanPoints => _fanPoints;

    public string FanSummary => !FanCurveEnabled
        ? "The card's own fan control."
        : _status.Temperature is double t
            ? $"At {t:0} °C: {FanCurves.Evaluate(FanPoints, t)} %. From {FanCurves.HotCelsius} °C the fans never run under {FanCurves.HotFloorPercent} %, from {FanCurves.FullCelsius} °C at full speed."
            : $"From {FanCurves.HotCelsius} °C the fans never run under {FanCurves.HotFloorPercent} %, from {FanCurves.FullCelsius} °C at full speed.";

    /// <summary>A fan point was dragged (index into <see cref="FanPoints"/>).</summary>
    public void MoveFanPoint(int index, int celsius, int percent)
    {
        if (index < 0 || index >= _fanPoints.Count)
        {
            return;
        }

        var points = _fanPoints.ToList();
        int low = index > 0 ? points[index - 1].Celsius + 1 : FanCurves.MinCelsius;
        int high = index < points.Count - 1 ? points[index + 1].Celsius - 1 : FanCurves.MaxCelsius;
        points[index] = new FanPoint(Math.Clamp(celsius, low, high), percent);
        SetFanPoints(points);
    }

    private void SetFanPoints(IEnumerable<FanPoint> points)
    {
        var curve = FanCurves.Normalize(points, Limits.Fans > 0 ? Limits.FanMinPercent : 0, Limits.FanMaxPercent);
        _fanPoints = curve;
        _settings.Update(Section, s => s.Tuning.FanCurve = [.. curve]);
        if (FanCurveEnabled)
        {
            _service.SetFanCurve(curve);
        }

        OnPropertyChanged(nameof(FanPoints));
        OnPropertyChanged(nameof(FanSummary));
    }

    // ---- Stabilizer ---------------------------------------------------------------------------------------------

    public bool StabilizerEnabled
    {
        get => Options.Stabilizer;
        set
        {
            if (Options.Stabilizer != value)
            {
                _settings.Update(Section, s => s.Tuning.Stabilizer = value);
                OnPropertyChanged();
            }
        }
    }

    public bool ApplyAtStartup
    {
        get => Options.ApplyAtStartup;
        set
        {
            if (Options.ApplyAtStartup != value)
            {
                _settings.Update(Section, s => s.Tuning.ApplyAtStartup = value);
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Everything the stabilizer and the scans did, newest first (the activity log, since 1.9.8).</summary>
    public ObservableCollection<TuningEventViewModel> History { get; } = [];

    public bool HasHistory => History.Count > 0;

    /// <summary>The one entry the Stabilizer card shows (1.9.8); the rest are behind Check activity log.</summary>
    public TuningEventViewModel? LatestEvent => History.FirstOrDefault();

    public bool IsActivityLogOpen
    {
        get => _isActivityLogOpen;
        set => SetProperty(ref _isActivityLogOpen, value);
    }

    private bool _isActivityLogOpen;

    public IRelayCommand OpenActivityLogCommand { get; }

    public IRelayCommand CloseActivityLogCommand { get; }

    // ---- Scans -----------------------------------------------------------------------------------------------------

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (SetProperty(ref _isScanning, value))
            {
                CancelScanCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string ScanTitle
    {
        get => _scanTitle;
        private set => SetProperty(ref _scanTitle, value);
    }

    public string ScanStep
    {
        get => _scanStep;
        private set => SetProperty(ref _scanStep, value);
    }

    public double ScanProgress
    {
        get => _scanProgress;
        private set => SetProperty(ref _scanProgress, value);
    }

    public string? ScanOutcome
    {
        get => _scanOutcome;
        private set
        {
            if (SetProperty(ref _scanOutcome, value))
            {
                OnPropertyChanged(nameof(HasScanOutcome));
            }
        }
    }

    public bool HasScanOutcome => !string.IsNullOrEmpty(ScanOutcome);

    public ObservableCollection<string> ScanLog { get; } = [];

    // ---- Commands ----------------------------------------------------------------------------------------------------

    public IAsyncRelayCommand ResetCommand { get; }

    public IAsyncRelayCommand StartOverclockCommand { get; }

    public IAsyncRelayCommand StartUndervoltCommand { get; }

    public IRelayCommand CancelScanCommand { get; }

    public IAsyncRelayCommand ApplyDraftCommand { get; }

    public IRelayCommand RevertDraftCommand { get; }

    public IRelayCommand SavePresetCommand { get; }

    public IRelayCommand OpenEditorCommand { get; }

    public IRelayCommand CloseEditorCommand { get; }

    public IRelayCommand ResetFanCurveCommand { get; }

    // ---- Start, refresh, exit ------------------------------------------------------------------------------------

    /// <summary>
    /// At Coreloom's start: finds a crash during a scan or with the tuning applied (and steps back from it), applies the
    /// saved tuning when asked to, starts the fan curve, and starts watching for driver resets and game crashes.
    /// </summary>
    public async Task InitializeAsync()
    {
        if (_initialized || IsMac)
        {
            return;
        }

        _initialized = true;
        Refresh();
        if (!IsAvailable)
        {
            return;
        }

        var now = _now();
        if (Options.Scan is { } scan)
        {
            var ended = TuningScan.AfterCrash(scan, Limits);
            Options.Scan = null;
            Log(now, ended.Outcome ?? "The automatic scan ended when the PC stopped.");
            await ApplyCoreAsync(ended.Result, ended.Kind == TuningScanKind.Undervolt ? "Automatic undervolt" : "Automatic overclock", check: false);
            ScanOutcome = ended.Outcome;
        }
        else if (!Options.Applied.IsStock && SameCard())
        {
            bool crashed = Options.AppliedSinceCleanExit && Options.AppliedAt is { } at && _service.RestartedUnexpectedlySince(at);
            if (crashed && Options.Stabilizer)
            {
                var back = Limits.Clamp(Stabilizer.StepBack(Options.Applied, InstabilityKind.SystemCrash, Options.StepsBack));
                Log(now, $"The PC restarted unexpectedly with {Options.Applied.Describe()}: Coreloom stepped it back to {back.Describe()}.");
                _settings.Update(Section, s => s.Tuning.StepsBack++);
                await ApplyCoreAsync(back, Options.AppliedName ?? "Custom", check: false, keepCounts: true);
                Warn("The PC restarted unexpectedly with your tuning, so the stabilizer stepped it back a little.");
            }
            else if (crashed)
            {
                Warn("The PC restarted unexpectedly with your tuning, so Coreloom didn't apply it again. Apply it again or pick another.");
                _settings.Update(Section, s => s.Tuning.AppliedSinceCleanExit = false);
            }
            else if (Options.ApplyAtStartup)
            {
                await ApplyCoreAsync(Options.Applied, Options.AppliedName ?? "Custom", check: false, keepCounts: true);
            }
        }

        if (Options.FanCurveEnabled && HasFans)
        {
            _service.SetFanCurve(Options.FanCurve);
        }

        _service.Watch(Options.AppliedAt ?? now);
    }

    /// <summary>Coreloom closes cleanly: the fans go back to the card's own control (Coreloom can't follow a curve once closed).</summary>
    public void OnExit()
    {
        if (IsMac)
        {
            return;
        }

        _service.SetFanCurve(null);
        if (Options.AppliedSinceCleanExit)
        {
            _settings.Update(Section, s => s.Tuning.AppliedSinceCleanExit = false);
        }
    }

    /// <summary>Everything read again from the settings (after they were imported or reset).</summary>
    public void Reload()
    {
        Message = null;
        _fanPoints = Options.FanCurve;
        RebuildPresets();
        RebuildHistory();
        AppliedChanged();
        foreach (string name in new[] { nameof(FanPoints), nameof(FanCurveEnabled), nameof(FanSummary), nameof(StabilizerEnabled), nameof(ApplyAtStartup) })
        {
            OnPropertyChanged(name);
        }
    }

    /// <summary>Reads the card again (every second or two while the page shows).</summary>
    public void Refresh()
    {
        if (IsMac)
        {
            return;
        }

        bool wasAvailable = _status.Available;
        string card = _status.Card;
        int curve = _status.Curve.Count;
        _status = _service.Status();
        OnPropertyChanged(nameof(LiveText));
        OnPropertyChanged(nameof(Temperature));
        OnPropertyChanged(nameof(FanSummary));
        if (wasAvailable != _status.Available || card != _status.Card || curve != _status.Curve.Count)
        {
            OnPropertyChanged(nameof(IsAvailable));
            OnPropertyChanged(nameof(Problem));
            OnPropertyChanged(nameof(Card));
            OnPropertyChanged(nameof(Limits));
            OnPropertyChanged(nameof(CoreSliderMin));
            OnPropertyChanged(nameof(CoreSliderMax));
            OnPropertyChanged(nameof(MemorySliderMin));
            OnPropertyChanged(nameof(MemorySliderMax));
            OnPropertyChanged(nameof(HasFans));
            OnPropertyChanged(nameof(HasCurve));
            OnPropertyChanged(nameof(StockCurve));
            RebuildPresets();
            DraftChanged();
            NotifyCommands();
        }
    }

    // ---- Applying ---------------------------------------------------------------------------------------------------

    internal async Task ApplyPresetAsync(TuningPresetViewModel preset)
    {
        var tune = Limits.Clamp(preset.Tune);
        if (tune.IsStock)
        {
            await ResetAsync();
            return;
        }

        await ApplyCheckedAsync(tune, preset.Name);
    }

    private Task ApplyDraftAsync() => Draft.IsStock ? ResetAsync() : ApplyCheckedAsync(Draft, "Custom");

    private async Task ResetAsync()
    {
        IsBusy = true;
        try
        {
            await ApplyCoreAsync(GpuTune.Stock, null, check: false);
            Say("Back to stock: the card's own clocks, voltage and power limit.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Applies a tuning, runs the 20-second check, and goes back to the previous tuning if it fails.</summary>
    private async Task ApplyCheckedAsync(GpuTune tune, string name)
    {
        IsBusy = true;
        var previous = Options.Applied;
        string? previousName = Options.AppliedName;
        try
        {
            Say($"Checking {name} on your card ({CheckSeconds} seconds of load)…");
            var result = await _service.TestAsync(tune, CheckSeconds, null, CancellationToken.None);
            if (!result.Passed)
            {
                await ApplyCoreAsync(previous, previousName, check: false, keepCounts: true);
                Warn($"{name} didn't hold on your card ({result.Problem ?? "the check failed"}), so Coreloom kept {(previous.IsStock ? "stock" : previousName ?? previous.Describe())}. Try a gentler preset or the automatic scan.");
                Log(_now(), $"{name} ({tune.Describe()}) failed the check: {result.Problem ?? "unstable"}.");
                return;
            }

            await ApplyCoreAsync(tune, name, check: false);
            Say($"{name} applied and checked: {tune.Describe()}.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Applies without a check and saves it as the tuning in use.</summary>
    private async Task ApplyCoreAsync(GpuTune tune, string? name, bool check, bool keepCounts = false)
    {
        _ = check;
        var (applied, problem) = await _service.ApplyAsync(tune);
        if (problem is not null)
        {
            Warn(problem);
        }

        var now = _now();
        _settings.Update(Section, s =>
        {
            var t = s.Tuning;
            t.Applied = applied;
            t.AppliedName = applied.IsStock ? null : name;
            t.Card = _status.Card;
            t.AppliedAt = now;
            t.AppliedSinceCleanExit = !applied.IsStock;
            if (!keepCounts)
            {
                t.GameCrashes = 0;
                t.StepsBack = 0;
            }
        });
        _service.Watch(now);
        AppliedChanged();
    }

    private bool SameCard() => string.IsNullOrEmpty(Options.Card) || string.Equals(Options.Card, _status.Card, StringComparison.OrdinalIgnoreCase);

    // ---- Scans ----------------------------------------------------------------------------------------------------

    private async Task ScanAsync(TuningScanKind kind)
    {
        IsBusy = true;
        IsScanning = true;
        ScanOutcome = null;
        ScanLog.Clear();
        ScanTitle = kind == TuningScanKind.Overclock ? "Automatic overclock" : "Automatic undervolt";
        _scanStop = new CancellationTokenSource();
        var token = _scanStop.Token;
        var start = Options.Applied;
        string? startName = Options.AppliedName;
        var state = TuningScan.Start(kind, Limits);
        int expected = kind == TuningScanKind.Overclock ? 18 : 12;
        try
        {
            while (state.Phase != TuningScanPhase.Done)
            {
                token.ThrowIfCancellationRequested();
                int seconds = state.Phase == TuningScanPhase.Confirm ? TuningScan.ConfirmSeconds : TuningScan.StepSeconds;
                ScanStep = state.Phase switch
                {
                    TuningScanPhase.Baseline => "Measuring the clock your card holds at stock",
                    TuningScanPhase.Confirm => $"Confirming {state.Testing.Describe()} with a longer test",
                    _ => $"Testing {state.Testing.Describe()}",
                };
                var saved = state;
                _settings.Update(Section, s => s.Tuning.Scan = saved); // found at the next start if the PC crashes now
                int step = state.Steps;
                var progress = new Progress<TuningTestProgress>(p => ScanProgress = Math.Min(0.98, (step + p.Fraction) / Math.Max(expected, step + 2)));
                var result = await _service.TestAsync(state.Testing, seconds, progress, token);
                ScanLog.Insert(0, $"{(result.Passed ? "Passed" : "Failed")}: {(state.Phase == TuningScanPhase.Baseline ? $"stock, held {result.HeldClockMHz:N0} MHz" : state.Testing.Describe())}{(result.Passed ? "" : $" ({result.Problem ?? "unstable"})")}");
                state = TuningScan.Next(state, result.Passed, result.WorkPerSecond, result.HeldClockMHz, Limits);
            }

            _settings.Update(Section, s => s.Tuning.Scan = null);
            ScanProgress = 1;
            await ApplyCoreAsync(state.Result, ScanTitle, check: false);
            ScanOutcome = state.Outcome;
            Log(_now(), $"{ScanTitle}: {state.Outcome}");
            Say(state.Result.IsStock ? state.Outcome ?? "" : $"{ScanTitle} applied: {state.Result.Describe()}.");
        }
        catch (OperationCanceledException)
        {
            _settings.Update(Section, s => s.Tuning.Scan = null);
            await ApplyCoreAsync(start, startName, check: false, keepCounts: true);
            ScanOutcome = $"Stopped. Coreloom put back {(start.IsStock ? "stock" : startName ?? start.Describe())}.";
        }
        finally
        {
            IsScanning = false;
            IsBusy = false;
            ScanStep = "";
            _scanStop.Dispose();
            _scanStop = null;
        }
    }

    // ---- The stabilizer -----------------------------------------------------------------------------------------

    private void OnInstability(InstabilityNotice notice)
    {
        if (IsScanning || Options.Applied.IsStock || (Options.AppliedAt is { } at && notice.At < at))
        {
            return; // a scan handles its own failures; crashes before the tuning aren't its doing
        }

        if (notice.Kind == InstabilityKind.DriverReset)
        {
            if (Options.LastDriverReset is { } last && notice.At <= last)
            {
                return;
            }

            _settings.Update(Section, s => s.Tuning.LastDriverReset = notice.At);
        }

        string what = Stabilizer.Describe(notice.Kind, notice.Where);
        if (notice.Kind == InstabilityKind.GameCrash)
        {
            _settings.Update(Section, s => s.Tuning.GameCrashes++);
        }

        if (!Options.Stabilizer)
        {
            Log(notice.At, $"{what} with {Options.Applied.Describe()} (the stabilizer is off).");
            return;
        }

        if (!Stabilizer.Steps(notice.Kind, Options.GameCrashes))
        {
            Log(notice.At, $"{what} with {Options.Applied.Describe()}: the stabilizer steps back if it happens again.");
            return;
        }

        var before = Options.Applied;
        var after = Limits.Clamp(Stabilizer.StepBack(before, notice.Kind, Options.StepsBack));
        _settings.Update(Section, s =>
        {
            s.Tuning.StepsBack++;
            s.Tuning.GameCrashes = 0;
        });
        Log(notice.At, $"{what} with {before.Describe()}: stepped back to {after.Describe()}.");
        _ = ApplyCoreAsync(after, after.IsStock ? null : Options.AppliedName, check: false, keepCounts: true);
        Warn($"{what}, so the stabilizer stepped your tuning back to {after.Describe()}.");
    }

    // ---- Custom presets ---------------------------------------------------------------------------------------------

    private void SavePreset()
    {
        string name = NewPresetName.Trim();
        var tune = Draft;
        _settings.Update(Section, s => s.Tuning.CustomPresets.Add(new CustomTuningPreset { Name = name, Tune = tune }));
        NewPresetName = "";
        RebuildPresets();
        Say($"Saved \"{name}\" to your presets.");
    }

    internal void DeletePreset(TuningPresetViewModel preset)
    {
        _settings.Update(Section, s => s.Tuning.CustomPresets.RemoveAll(p => p.Id == preset.Id));
        RebuildPresets();
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------------

    private void LoadDraft()
    {
        var applied = Options.Applied;
        _draftCore = applied.CoreOffsetMHz;
        _draftMemory = applied.MemoryOffsetMHz;
        _draftPower = applied.PowerPercent;
        _draftCapOn = applied.MaxClockMHz > 0;
        _draftCap = applied.MaxClockMHz > 0 ? applied.MaxClockMHz : TuningPresets.Identify(_status.Card)?.UndervoltCap ?? 0;
        foreach (string name in new[] { nameof(DraftCore), nameof(DraftMemory), nameof(DraftPower), nameof(DraftCapOn), nameof(DraftCap) })
        {
            OnPropertyChanged(name);
        }

        DraftChanged();
    }

    private void DraftChanged()
    {
        _tunedCurve = HasCurve ? VfCurve.Apply(StockCurve, Draft) : [];
        foreach (string name in new[] { nameof(Draft), nameof(DraftCoreText), nameof(DraftMemoryText), nameof(DraftPowerText), nameof(DraftCapText), nameof(TunedCurve), nameof(CurveSummary), nameof(CurveHandle) })
        {
            OnPropertyChanged(name);
        }
    }

    private void RebuildPresets()
    {
        Presets.Clear();
        foreach (var p in TuningPresets.For(_status.Card))
        {
            var tune = _status.Available ? Limits.Clamp(p.Tune) : p.Tune with { PowerPercent = Math.Min(p.Tune.PowerPercent, 100) };
            Presets.Add(new TuningPresetViewModel(p.Id, p.Name, p.Kind, p.Summary, tune, this));
        }

        CustomPresets.Clear();
        foreach (var p in Options.CustomPresets)
        {
            CustomPresets.Add(new TuningPresetViewModel(p.Id, p.Name, TuningPresetKind.Custom, p.Note ?? "Your own values.", p.Tune, this));
        }

        MarkApplied();
        OnPropertyChanged(nameof(HasPresets));
        OnPropertyChanged(nameof(HasCustomPresets));
        OnPropertyChanged(nameof(PresetsTitle));
        OnPropertyChanged(nameof(PresetsNote));
    }

    private void MarkApplied()
    {
        foreach (var p in Presets.Concat(CustomPresets))
        {
            p.IsApplied = p.Tune == Options.Applied && (p.Kind == TuningPresetKind.Stock || p.Name == Options.AppliedName);
        }
    }

    private void AppliedChanged()
    {
        MarkApplied();
        OnPropertyChanged(nameof(IsTuned));
        OnPropertyChanged(nameof(AppliedName));
        OnPropertyChanged(nameof(AppliedDetail));
        LoadDraft();
    }

    private void RebuildHistory()
    {
        History.Clear();
        foreach (var e in Options.History)
        {
            History.Add(new TuningEventViewModel(e.At.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture), e.Text));
        }

        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(LatestEvent));
    }

    private void Log(DateTimeOffset at, string text)
    {
        _settings.Update(Section, s => s.Tuning.AddEvent(at, text));
        RebuildHistory();
    }

    private void Say(string text)
    {
        MessageIsWarning = false;
        Message = text;
    }

    private void Warn(string text)
    {
        MessageIsWarning = true;
        Message = text;
    }

    private void NotifyCommands()
    {
        ResetCommand.NotifyCanExecuteChanged();
        StartOverclockCommand.NotifyCanExecuteChanged();
        StartUndervoltCommand.NotifyCanExecuteChanged();
        ApplyDraftCommand.NotifyCanExecuteChanged();
        foreach (var p in Presets.Concat(CustomPresets))
        {
            p.ApplyCommand.NotifyCanExecuteChanged();
        }
    }

    private void Post(Action action)
    {
        if (_ui is null || SynchronizationContext.Current == _ui)
        {
            action();
        }
        else
        {
            _ui.Post(_ => action(), null);
        }
    }
}
