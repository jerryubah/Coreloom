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
    private bool _isProven;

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

    /// <summary>These values passed the long stability test on this card (2.0.0).</summary>
    public bool IsProven
    {
        get => _isProven;
        set => SetProperty(ref _isProven, value);
    }

    public IAsyncRelayCommand ApplyCommand { get; }

    public IRelayCommand DeleteCommand { get; }
}

/// <summary>A line of the activity log, with an Undo for the stabilizer's latest step back.</summary>
public sealed class TuningEventViewModel
{
    public TuningEventViewModel(TuningEvent e, IRelayCommand? undo)
    {
        Event = e;
        When = e.At.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture);
        Text = e.Text;
        Kind = e.Kind ?? TuningEventKind.Info;
        UndoCommand = undo;
    }

    public TuningEvent Event { get; }

    public string When { get; }

    public string Text { get; }

    public TuningEventKind Kind { get; }

    /// <summary>A short tag for the line ("Stepped back", "Not the overclock", "Proven"), or null.</summary>
    public string? Tag => Kind switch
    {
        TuningEventKind.StepBack => Event.Undone ? "Stepped back · undone" : "Stepped back",
        TuningEventKind.NotTheCard => "Not the overclock",
        TuningEventKind.Proven => "Proven",
        TuningEventKind.Undo => "Undone",
        _ => null,
    };

    public bool HasTag => Tag is not null;

    public bool CanUndo => UndoCommand is not null;

    public IRelayCommand? UndoCommand { get; }
}

/// <summary>
/// The Gaming page's Overclocking &amp; Undervolting section (1.9.6–1.9.8, rebuilt in 2.0.0; Windows, NVIDIA cards):
/// a score target that finds the smallest overclock reaching a GPU benchmark score and proves it with a long stability
/// test, presets for the card and the user's own, the automatic undervolt, the voltage/frequency curve and manual
/// values, a fan curve, and the stabilizer, which steps a tuning back one notch only when the card itself fails with it
/// (see <see cref="CardFaults"/>). Only a tuning that passed the long test comes back after a restart. Nothing sets a
/// voltage: the card's firmware keeps choosing it, inside its own limits.
/// </summary>
public sealed partial class TuningViewModel : ObservableObject
{
    private const string Section = "Tuning";
    private const int CheckSeconds = 20;

    /// <summary>A program crash is judged this long after it arrives, so a driver reset logged with it is seen first.</summary>
    internal static TimeSpan CrashSettle { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>At Coreloom's start the NVIDIA driver may not answer yet: it's asked again this often, <see cref="StartTries"/> times.</summary>
    internal static TimeSpan StartRetry { get; set; } = TimeSpan.FromSeconds(5);

    internal const int StartTries = 12;

    private readonly SettingsService _settings;
    private readonly IGpuTuningService _service;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly Func<DateTimeOffset> _now;
    private readonly Func<string?, double?>? _latestScore;
    private readonly List<DateTimeOffset> _driverResets = [];
    private GpuTuningStatus _status = new();
    private CancellationTokenSource? _stop;
    private bool _isBusy;
    private bool _isRunning;
    private bool _isEditorOpen;
    private bool _isActivityLogOpen;
    private string? _message;
    private bool _messageIsWarning;
    private string _runTitle = "";
    private string _runStep = "";
    private double _runProgress;
    private string? _runOutcome;
    private string _targetText = "";
    private int _draftCore;
    private int _draftMemory;
    private int _draftPower = 100;
    private int _draftCap;
    private bool _draftCapOn;
    private string _newPresetName = "";
    private bool _initialized;
    private IReadOnlyList<VfPoint> _tunedCurve = [];
    private IReadOnlyList<FanPoint> _fanPoints;
    private DateTimeOffset? _lastGameTick;
    private double _pendingGameMinutes;
    private DateTimeOffset _gameMinutesSavedAt;
    private GpuTune? _underTest;
    private Task? _serviceCall;
    private readonly SemaphoreSlim _faults = new(1, 1);

    public TuningViewModel(SettingsService settings, IGpuTuningService service, bool isMac, Func<DateTimeOffset>? now = null, Func<string?, double?>? latestScore = null)
    {
        _settings = settings;
        _service = service;
        IsMac = isMac;
        _now = now ?? (() => DateTimeOffset.Now);
        _latestScore = latestScore;
        _fanPoints = Options.FanCurve;
        ResetCommand = new AsyncRelayCommand(ResetAsync, () => !IsBusy);
        FindCommand = new AsyncRelayCommand(FindAsync, () => !IsBusy && IsAvailable && TargetScore > 0);
        ProveCommand = new AsyncRelayCommand(ProveAsync, () => !IsBusy && IsAvailable && IsTuned && !IsProven);
        StepUpCommand = new AsyncRelayCommand(StepUpAsync, () => !IsBusy && IsAvailable && CanStepUp);
        StartUndervoltCommand = new AsyncRelayCommand(UndervoltAsync, () => !IsBusy && IsAvailable);
        StopCommand = new RelayCommand(() => _stop?.Cancel(), () => IsRunning);
        ApplyDraftCommand = new AsyncRelayCommand(ApplyDraftAsync, () => !IsBusy && IsAvailable);
        RevertDraftCommand = new RelayCommand(LoadDraft);
        SavePresetCommand = new RelayCommand(SavePreset, () => !string.IsNullOrWhiteSpace(NewPresetName));
        OpenEditorCommand = new RelayCommand(() => IsEditorOpen = true);
        CloseEditorCommand = new RelayCommand(() => IsEditorOpen = false);
        OpenActivityLogCommand = new RelayCommand(() => IsActivityLogOpen = true);
        CloseActivityLogCommand = new RelayCommand(() => IsActivityLogOpen = false);
        ResetFanCurveCommand = new RelayCommand(() => SetFanPoints(FanCurves.Default));
        _service.Fault += (_, fault) => Post(() => _ = SafelyAsync(() => OnFaultAsync(fault), "Handling a fault"));
        _targetText = Options.TargetScore > 0 ? Options.TargetScore.ToString("N0", CultureInfo.InvariantCulture) : "";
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

    public string AppliedName => _underTest is not null ? "Testing" : Options.Applied.IsStock ? "Stock" : Options.AppliedName ?? "Custom";

    public string AppliedDetail => _underTest is { } testing
        ? $"Under test: {(testing.IsStock ? "the card's own settings" : testing.Describe())}."
        : Options.Applied.IsStock
            ? "The card runs on its own clocks, voltage and power limit."
            : Options.Applied.Describe();

    /// <summary>The proof badge and lines show (a tuning is applied and nothing is under test).</summary>
    public bool ShowProof => IsTuned && _underTest is null;

    // ---- The three scores: the target, what the applied tuning proved, the card's own ---------------------------

    public string TargetScoreText => TargetScore > 0 ? ScoreSearch.Number(TargetScore) : "—";

    /// <summary>The lowest of the three hot runs after the applied tuning's stability test (or the search's score for a stepped-back one).</summary>
    public string ProvenScoreText
    {
        get
        {
            if (Proof is { Scores.Count: > 0 } p)
            {
                return ScoreSearch.Number(p.Scores.Min());
            }

            return Proof is not null && Options.LastSearch is { } last && ScoreSearch.ScoreAt(last.Points, Options.Applied) is double measured
                ? "≈ " + ScoreSearch.Number(measured)
                : "—";
        }
    }

    public string ProvenScoreCaption => Proof is { Scores.Count: > 0 } ? "Proven, hot" : Proof is not null ? "Search score" : "Proven score";

    /// <summary>The card at its own settings, measured warm at the start of the search under way, or of the last one.</summary>
    public string StockScoreText => StockScore is double stock ? ScoreSearch.Number(stock) : "—";

    private double? StockScore =>
        Options.Search is { BaseScore: > 0 } running ? running.BaseScore
        : Options.LastSearch is { BaseScore: > 0 } last ? last.BaseScore
        : null;

    private ProvenTuning? Proof => IsTuned ? Options.ProofOf(Options.Applied, _status.Card) : null;

    /// <summary>The applied tuning passed the long stability test on this card (or was stepped back from one that did).</summary>
    public bool IsProven => Proof is not null;

    /// <summary>The applied tuning can get the long stability test (it's tuned, not proven yet, and nothing runs).</summary>
    public bool CanProve => IsTuned && !IsProven && !IsRunning;

    /// <summary>"Proven" or "Not proven yet", for the badge beside the tuning's name.</summary>
    public string ProofBadge => !IsTuned ? "" : IsProven ? "Proven" : "Not proven yet";

    /// <summary>What the proof was, or what's missing ("Passed a 60-minute test on Dec 21; scored 401,200–403,900 hot").</summary>
    public string ProofText
    {
        get
        {
            if (!IsTuned)
            {
                return "";
            }

            if (Proof is not { } p)
            {
                return $"Checked for {CheckSeconds} seconds only. Run the stability test ({Options.TestMinutes} minutes) before long gaming sessions; only a proven tuning comes back after a restart.";
            }

            string when = p.At.ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture);
            if (p.SteppedBack)
            {
                return $"Stepped back one notch on {when} from a tuning that passed the stability test.";
            }

            string scores = p.Scores.Count > 0 ? $"; scored {ScoreSearch.Range(p.Scores)} hot" : "";
            return $"Passed a {p.Minutes}-minute stability test on {when}{scores}.";
        }
    }

    /// <summary>"2 h 40 min of games with these settings, no faults of the card".</summary>
    public string GameTimeText
    {
        get
        {
            if (!IsTuned)
            {
                return "";
            }

            double minutes = Options.GameMinutes + _pendingGameMinutes;
            if (minutes < 1)
            {
                return "No games played with these settings yet.";
            }

            int total = (int)Math.Round(minutes);
            string played = total >= 60 ? $"{total / 60} h {total % 60} min" : $"{total} min";
            string faults = Options.StepsBack switch
            {
                0 => "no faults of the card",
                1 => "stepped back once",
                int n => $"stepped back {n} times",
            };
            return $"{played} of games with these settings, {faults}.";
        }
    }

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

    // ---- Score target (2.0.0) ---------------------------------------------------------------------------------

    /// <summary>The score typed in ("400,000"); digits only count.</summary>
    public string TargetText
    {
        get => _targetText;
        set
        {
            if (!SetProperty(ref _targetText, value ?? ""))
            {
                return;
            }

            string digits = new([.. _targetText.Where(char.IsAsciiDigit)]);
            int target = digits.Length is > 0 and <= 8 && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int t) ? t : 0;
            if (target != Options.TargetScore)
            {
                _settings.Update(Section, s => s.Tuning.TargetScore = target);
            }

            OnPropertyChanged(nameof(TargetScore));
            OnPropertyChanged(nameof(TargetScoreText));
            OnPropertyChanged(nameof(TargetHint));
            FindCommand.NotifyCanExecuteChanged();
        }
    }

    public int TargetScore => Options.TargetScore;

    /// <summary>What Find settings does, until there's a result to show instead.</summary>
    public bool ShowFindNote => !IsRunning && !HasRunOutcome;

    /// <summary>The card's latest Benchmarking result, as a starting point for the target.</summary>
    public double? LatestScore => _latestScore?.Invoke(_status.Card);

    /// <summary>
    /// Under the target box: how far the target is from what the card scores at its own settings: the stock score a
    /// search measured (the one the search compares the target with, and the card's *Stock* tile), or before any search,
    /// the Benchmarking page's latest score.
    /// </summary>
    public string TargetHint
    {
        get
        {
            bool searched = StockScore is not null;
            double score = StockScore ?? LatestScore ?? 0;
            if (score <= 0)
            {
                return "Your card's GPU benchmark score to reach, as the Benchmarking page measures it.";
            }

            string what = searched ? "stock score" : "latest score";
            if (TargetScore <= 0)
            {
                return searched ? $"Your card's stock score is {ScoreSearch.Number(score)}." : $"Your card's latest GPU benchmark score is {ScoreSearch.Number(score)}.";
            }

            double gain = (TargetScore / score) - 1;
            return gain <= 0
                ? $"Your card's {what} is {ScoreSearch.Number(score)}, already above this."
                : $"{(gain * 100).ToString("0.0", CultureInfo.InvariantCulture)} % above your card's {what} of {ScoreSearch.Number(score)}.";
        }
    }

    /// <summary>The long test's lengths (minutes) and the one chosen.</summary>
    public IReadOnlyList<int> TestLengths => ScoreSearch.ProveMinutes;

    public int TestMinutes
    {
        get => Options.TestMinutes;
        set
        {
            if (value != Options.TestMinutes && ScoreSearch.ProveMinutes.Contains(value))
            {
                _settings.Update(Section, s => s.Tuning.TestMinutes = value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(ProofText));
                OnPropertyChanged(nameof(FindNote));
            }
        }
    }

    public string FindNote =>
        $"Raises the core and memory in turns, checking and measuring each step, and stops at the smallest overclock that reaches the target. Then the {Options.TestMinutes}-minute stability test and three runs with the card hot.";

    /// <summary>The last search ended proven but under the target: one more step can be tried.</summary>
    public bool CanStepUp => Options.LastSearch is { } last && ScoreSearch.CanStepUp(last) && last.Result == Options.Applied;

    // ---- Presets ---------------------------------------------------------------------------------------------

    public ObservableCollection<TuningPresetViewModel> Presets { get; } = [];

    public ObservableCollection<TuningPresetViewModel> CustomPresets { get; } = [];

    public bool HasCustomPresets => CustomPresets.Count > 0;

    public bool HasPresets => Presets.Count > 0;

    public string PresetsTitle => TuningPresets.Identify(_status.Card) is { } family ? $"Presets for the {family.Name}" : "Presets";

    public string PresetsNote => HasPresets
        ? $"Starting points from results commonly reported for this card. Coreloom checks one for {CheckSeconds} seconds when you apply it; run the stability test before long sessions."
        : "Coreloom has no ready-made presets for this card yet: the score target and the automatic undervolt find its own values.";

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

    /// <summary>"Reaches 2,700 MHz at 0.905 V (stock: 2,850 MHz at 1.050 V)", for the curve.</summary>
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

    /// <summary>Everything the stabilizer, the searches and the tests did, newest first (the activity log).</summary>
    public ObservableCollection<TuningEventViewModel> History { get; } = [];

    public bool HasHistory => History.Count > 0;

    /// <summary>The one entry the Stabilizer card shows; the rest are behind Check activity log.</summary>
    public TuningEventViewModel? LatestEvent => History.FirstOrDefault();

    public bool IsActivityLogOpen
    {
        get => _isActivityLogOpen;
        set => SetProperty(ref _isActivityLogOpen, value);
    }

    public IRelayCommand OpenActivityLogCommand { get; }

    public IRelayCommand CloseActivityLogCommand { get; }

    // ---- A search, test or scan under way ------------------------------------------------------------------------

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value))
            {
                StopCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(CanProve));
                OnPropertyChanged(nameof(ShowFindNote));
            }
        }
    }

    public string RunTitle
    {
        get => _runTitle;
        private set => SetProperty(ref _runTitle, value);
    }

    public string RunStep
    {
        get => _runStep;
        private set => SetProperty(ref _runStep, value);
    }

    public double RunProgress
    {
        get => _runProgress;
        private set => SetProperty(ref _runProgress, value);
    }

    /// <summary>How the last search, test or scan ended, in a sentence (stays until the next one).</summary>
    public string? RunOutcome
    {
        get => _runOutcome;
        private set
        {
            if (SetProperty(ref _runOutcome, value))
            {
                OnPropertyChanged(nameof(HasRunOutcome));
                OnPropertyChanged(nameof(ShowFindNote));
            }
        }
    }

    public bool HasRunOutcome => !string.IsNullOrEmpty(RunOutcome);

    /// <summary>What each step found, newest first.</summary>
    public ObservableCollection<string> RunLog { get; } = [];

    // ---- Commands ----------------------------------------------------------------------------------------------------

    public IAsyncRelayCommand ResetCommand { get; }

    /// <summary>Find the smallest overclock that reaches the target score, and prove it.</summary>
    public IAsyncRelayCommand FindCommand { get; }

    /// <summary>The long stability test for the tuning applied now.</summary>
    public IAsyncRelayCommand ProveCommand { get; }

    /// <summary>After a proven result under the target: one more step, confirmed and proven.</summary>
    public IAsyncRelayCommand StepUpCommand { get; }

    public IAsyncRelayCommand StartUndervoltCommand { get; }

    public IRelayCommand StopCommand { get; }

    public IAsyncRelayCommand ApplyDraftCommand { get; }

    public IRelayCommand RevertDraftCommand { get; }

    public IRelayCommand SavePresetCommand { get; }

    public IRelayCommand OpenEditorCommand { get; }

    public IRelayCommand CloseEditorCommand { get; }

    public IRelayCommand ResetFanCurveCommand { get; }

    // ---- Start, refresh, exit ------------------------------------------------------------------------------------

    /// <summary>
    /// At Coreloom's start: puts back to stock what an older version left on the card, ends a search the PC or Coreloom
    /// stopped, judges an unexpected restart with the tuning applied, brings a proven tuning back when the card is at
    /// stock again, starts the fan curve, and starts watching for driver resets and crashes.
    /// </summary>
    public async Task InitializeAsync()
    {
        if (_initialized || IsMac)
        {
            return;
        }

        _initialized = true;
        Refresh();
        for (int i = 0; !IsAvailable && i < StartTries; i++)
        {
            await Task.Delay(StartRetry); // right after Windows starts, the driver may not answer yet
            Refresh();
        }

        if (!IsAvailable)
        {
            return;
        }

        var now = _now();
        if (Options.Retired is { } retired)
        {
            // 1.9.6–1.9.8 left it on the card (the driver keeps it until Windows restarts): only what Coreloom applied is undone.
            Options.Retired = null;
            if (_status.Current.CoreOffsetMHz == retired.CoreOffsetMHz && _status.Current.MemoryOffsetMHz == retired.MemoryOffsetMHz && !_status.Current.IsStock)
            {
                await _service.ApplyAsync(GpuTune.Stock);
            }

            RebuildPresets();
            RebuildHistory();
        }

        if (Options.Search is { } search)
        {
            await EndInterruptedAsync(search, now);
        }
        else if (Options.UnderTest is { } test)
        {
            await EndInterruptedTestAsync(test, now);
        }
        else if (!Options.Applied.IsStock && SameCard())
        {
            await RestoreAsync(now);
        }

        if (Options.InGameSince is not null)
        {
            _settings.Update(Section, s =>
            {
                s.Tuning.InGameSince = null;
                s.Tuning.InGameProgram = null;
            });
        }

        if (Options.FanCurveEnabled && HasFans)
        {
            _service.SetFanCurve(Options.FanCurve);
        }

        _service.Watch(Options.AppliedAt ?? now);
        AppliedChanged();
    }

    /// <summary>A search or test was under way when Coreloom stopped: the PC stopping counts against the step under test.</summary>
    private async Task EndInterruptedAsync(ScoreSearchState search, DateTimeOffset now)
    {
        var test = Options.UnderTest;
        var restart = _service.UnexpectedRestartSince(test?.At ?? Options.AppliedAt ?? now.AddDays(-1));
        var verdict = restart is null ? null : CardFaults.Judge(restart with { DuringLoad = true });
        bool pcStopped = verdict?.Verdict == FaultVerdict.Card;
        var crashPoint = pcStopped ? ScoreSearch.CrashPoint(search) : null;
        var ended = ScoreSearch.AfterInterruption(search, pcStopped);
        if (verdict is { Verdict: FaultVerdict.NotTheCard })
        {
            ended = ended with { Outcome = $"{RestartText(verdict)} during the search, which wasn't the card ({verdict.Why}). Nothing was proven." };
        }

        string card = _status.Card;
        _settings.Update(Section, s =>
        {
            s.Tuning.Search = null;
            s.Tuning.UnderTest = null;
            s.Tuning.LastSearch = ended;
            if (crashPoint is not null)
            {
                s.Tuning.CrashPoint = new TuningCrashPoint { Tune = crashPoint, Card = card, At = restart?.At ?? now };
            }
        });
        Log(restart?.At ?? now, ended.Outcome ?? "The search ended when Coreloom stopped.");
        RunOutcome = ended.Outcome;
        await PutBackAfterInterruptionAsync(search.Start, Options.AppliedName, test?.Tune ?? search.Testing);
    }

    /// <summary>The automatic undervolt or a preset's check was under way when Coreloom or the PC stopped.</summary>
    private async Task EndInterruptedTestAsync(TuningUnderTest test, DateTimeOffset now)
    {
        var restart = _service.UnexpectedRestartSince(test.At);
        var verdict = restart is null ? null : CardFaults.Judge(restart with { DuringLoad = true });
        string what = test.What is { Length: > 0 } w ? w : "a test";
        _settings.Update(Section, s => s.Tuning.UnderTest = null);
        // The tuning in use wasn't on the card then (the test's was), so nothing is held against it.
        Log(restart?.At ?? now, verdict is null
            ? $"Coreloom stopped during {what} ({test.Tune.Describe()}), before it finished. Nothing from it was kept."
            : verdict.Verdict == FaultVerdict.Card
                ? $"{RestartText(verdict)} during {what} ({test.Tune.Describe()}). Nothing from it was kept."
                : $"{RestartText(verdict)} during {what} ({test.Tune.Describe()}), which wasn't the card ({verdict.Why}). Nothing from it was kept.");
        await PutBackAfterInterruptionAsync(Options.Applied, Options.AppliedName, test.Tune);
    }

    /// <summary>
    /// After a test was cut off, what was on the card before it goes back. If the card still carries the test's tuning,
    /// only Coreloom stopped (the driver keeps a tuning until Windows restarts), so it gets back exactly what it had;
    /// after a restart the card is at stock, and only a proven tuning comes back (when that's on).
    /// </summary>
    private async Task PutBackAfterInterruptionAsync(GpuTune start, string? name, GpuTune underTest)
    {
        bool driverKept = !underTest.IsStock && Carries(underTest);
        bool proven = !start.IsStock && Options.ProofOf(start, _status.Card) is not null;
        if (start.IsStock || driverKept || (proven && Options.ApplyAtStartup))
        {
            await ApplyCoreAsync(start, start.IsStock ? null : name, keepCounts: true);
            return;
        }

        string why = proven ? "bringing it back after a restart is off" : "it hasn't passed the stability test";
        string before = name ?? start.Describe();
        await ApplyCoreAsync(GpuTune.Stock, null, keepCounts: true);
        Say($"Your card is at stock: {before} wasn't brought back after the restart because {why}.");
    }

    /// <summary>"The PC restarted unexpectedly" without the verdict's own "during a test" (the line says which test).</summary>
    private static string RestartText(FaultJudgement verdict) =>
        verdict.What.EndsWith(" during a test", StringComparison.Ordinal) ? verdict.What[..^" during a test".Length] : verdict.What;

    /// <summary>The driver reports these offsets and this power limit now.</summary>
    private bool Carries(GpuTune tune) =>
        _status.Current.CoreOffsetMHz == tune.CoreOffsetMHz && _status.Current.MemoryOffsetMHz == tune.MemoryOffsetMHz && Math.Abs(_status.Current.PowerPercent - tune.PowerPercent) <= 1;

    /// <summary>The saved tuning at start: judged against an unexpected restart, then brought back if proven.</summary>
    private async Task RestoreAsync(DateTimeOffset now)
    {
        var applied = Options.Applied;
        // The driver keeps a tuning after Coreloom closes, so a restart since it was applied is judged either way; with no
        // game marked as running (Coreloom wasn't there to mark one), only a graphics stop code is the card's.
        if (Options.AppliedAt is { } at && _service.UnexpectedRestartSince(at) is { } restart)
        {
            var fault = restart with
            {
                DuringLoad = Options.InGameSince is not null,
                Program = Options.InGameProgram,
            };
            var verdict = CardFaults.Judge(fault);
            if (verdict.Verdict == FaultVerdict.Card && Options.Stabilizer)
            {
                // Windows restarted, so the card is at stock: the stepped-back tuning comes back only if it's proven.
                var after = await StepBackAsync(fault.At, verdict.What, Options.InGameProgram, apply: false);
                if (!after.IsStock && Options.ProofOf(after, _status.Card) is not null && Options.ApplyAtStartup)
                {
                    await ApplyCoreAsync(after, Options.AppliedName, keepCounts: true);
                }
                else
                {
                    await ApplyCoreAsync(GpuTune.Stock, null, keepCounts: true);
                    if (!after.IsStock)
                    {
                        Warn($"{verdict.What} with your tuning, so the stabilizer stepped it back to {after.Describe()}. It isn't proven, so your card stays at stock until you apply it again.");
                    }
                }

                return;
            }

            if (verdict.Verdict == FaultVerdict.NotTheCard)
            {
                Log(fault.At, NotTheCardText(verdict, applied), TuningEventKind.NotTheCard);
            }
            else
            {
                Log(fault.At, $"{verdict.What}, with {applied.Describe()} applied (the stabilizer is off).");
            }
        }

        if (!_status.Current.IsStock && Carries(applied))
        {
            // Only Coreloom restarted: the driver still has it. Re-applying tells the service about the cap too.
            await ApplyCoreAsync(applied, Options.AppliedName, keepCounts: true);
            return;
        }

        if (IsProven && Options.ApplyAtStartup)
        {
            await ApplyCoreAsync(applied, Options.AppliedName, keepCounts: true);
            return;
        }

        // Windows restarted and the card is at stock: an unproven tuning doesn't come back by itself.
        string why = IsProven ? "bringing it back after a restart is off" : "it hasn't passed the stability test";
        Log(now, $"{AppliedName} ({applied.Describe()}) wasn't applied again after the restart: {why}.");
        await ApplyCoreAsync(GpuTune.Stock, null, keepCounts: true);
        Say($"Your card is at stock: {AppliedNameOf(applied)} wasn't brought back after the restart because {why}.");
    }

    /// <summary>Coreloom closes cleanly: a search or test stops, and the fans go back to the card's own control.</summary>
    public void OnExit()
    {
        if (IsMac)
        {
            return;
        }

        _stop?.Cancel();
        if (_underTest is not null)
        {
            PutBackNow();
        }

        FlushGameMinutes();
        _service.SetFanCurve(null);
        if (Options.AppliedSinceCleanExit || Options.InGameSince is not null)
        {
            _settings.Update(Section, s =>
            {
                s.Tuning.AppliedSinceCleanExit = false;
                s.Tuning.InGameSince = null;
                s.Tuning.InGameProgram = null;
            });
        }
    }

    /// <summary>
    /// Coreloom is closing in the middle of a test. The test's own clean-up runs on the window's thread, which is busy
    /// closing Coreloom, so what was on the card before the test goes back here, before Coreloom exits; otherwise the
    /// driver would keep the test's tuning until Windows restarts.
    /// </summary>
    private void PutBackNow()
    {
        var back = Options.Applied;
        string what = Options.UnderTest?.What is { Length: > 0 } w ? w : "a test";
        try
        {
            _serviceCall?.Wait(TimeSpan.FromSeconds(8)); // the stopped test ends first, so nothing of it is applied after this
        }
        catch (AggregateException)
        {
            // stopped, or failed: either way it's over
        }

        try
        {
            _service.ApplyAsync(back).Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException e)
        {
            Coreloom.Core.Diagnostics.Log.Warn(Section, "Putting the tuning back as Coreloom closed failed.", e);
        }

        var search = Options.Search;
        var now = _now();
        string name = back.IsStock ? "stock" : Options.AppliedName ?? back.Describe();
        _settings.Update(Section, s =>
        {
            s.Tuning.Search = null;
            s.Tuning.UnderTest = null;
            if (search is not null)
            {
                s.Tuning.LastSearch = ScoreSearch.AfterInterruption(search, pcStopped: false);
            }

            s.Tuning.AddEvent(now, $"Coreloom closed during {what}, so it put back {name}.");
        });
        _underTest = null;
    }

    /// <summary>Everything read again from the settings (after they were imported or reset).</summary>
    public void Reload()
    {
        Message = null;
        _fanPoints = Options.FanCurve;
        _targetText = Options.TargetScore > 0 ? Options.TargetScore.ToString("N0", CultureInfo.InvariantCulture) : "";
        OnPropertyChanged(nameof(TargetText));
        OnPropertyChanged(nameof(TargetScore));
        RebuildPresets();
        RebuildHistory();
        AppliedChanged();
        foreach (string name in new[] { nameof(FanPoints), nameof(FanCurveEnabled), nameof(FanSummary), nameof(StabilizerEnabled), nameof(ApplyAtStartup), nameof(TestMinutes), nameof(TargetHint) })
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
        OnPropertyChanged(nameof(GameTimeText));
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
            OnPropertyChanged(nameof(TargetHint));
            RebuildPresets();
            DraftChanged();
            ProofChanged();
            NotifyCommands();
        }
    }

    // ---- Games played with the tuning ------------------------------------------------------------------------------

    /// <summary>
    /// The program in front when it's a game (null when none), every couple of seconds (Windows' gaming mode). Counts
    /// the time played with the tuning, and marks a game as running so a restart in the middle of it is judged as one.
    /// </summary>
    public void GameInFront(string? program)
    {
        if (IsMac)
        {
            return;
        }

        var now = _now();
        bool counting = program is not null && !Options.Applied.IsStock && !IsRunning;
        if (counting)
        {
            if (Options.InGameSince is null)
            {
                string path = program!;
                string name = path[(path.LastIndexOfAny(['\\', '/']) + 1)..]; // a Windows path, on any system
                _settings.Update(Section, s =>
                {
                    s.Tuning.InGameSince = now;
                    s.Tuning.InGameProgram = name;
                });
                _gameMinutesSavedAt = now;
            }
            else if (_lastGameTick is { } last && now > last)
            {
                _pendingGameMinutes += Math.Min(1, (now - last).TotalMinutes); // a long gap is a sleep, not play
            }

            if (now - _gameMinutesSavedAt >= TimeSpan.FromMinutes(5))
            {
                FlushGameMinutes();
                _gameMinutesSavedAt = now;
            }
        }
        else if (Options.InGameSince is not null)
        {
            FlushGameMinutes();
            _settings.Update(Section, s =>
            {
                s.Tuning.InGameSince = null;
                s.Tuning.InGameProgram = null;
            });
        }

        _lastGameTick = counting ? now : null;
        OnPropertyChanged(nameof(GameTimeText));
    }

    private void FlushGameMinutes()
    {
        if (_pendingGameMinutes <= 0)
        {
            return;
        }

        double add = _pendingGameMinutes;
        _pendingGameMinutes = 0;
        _settings.Update(Section, s => s.Tuning.GameMinutes += add);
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
        ClearRun();
        try
        {
            await ApplyCoreAsync(GpuTune.Stock, null);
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
        ClearRun();
        var previous = Options.Applied;
        string? previousName = Options.AppliedName;
        _stop = new CancellationTokenSource(); // only Coreloom closing stops a check
        var token = _stop.Token;
        try
        {
            Say($"Checking {name} on your card ({CheckSeconds} seconds of load)…");
            UnderTest(tune, $"the {CheckSeconds}-second check of {name}");
            TuningTestResult result;
            try
            {
                result = await CallAsync(_service.TestAsync(tune, CheckSeconds, null, token));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Coreloom.Core.Diagnostics.Log.Warn(Section, $"Checking {name} failed.", e);
                result = new TuningTestResult(false, 0, 0, e.Message);
            }

            if (!result.Passed)
            {
                await ApplyCoreAsync(previous, previousName, keepCounts: true);
                Warn($"{name} didn't hold on your card ({result.Problem ?? "the check failed"}), so Coreloom kept {(previous.IsStock ? "stock" : previousName ?? previous.Describe())}. Try a gentler preset or the score target.");
                Log(_now(), $"{name} ({tune.Describe()}) failed the {CheckSeconds}-second check: {result.Problem ?? "unstable"}.");
                return;
            }

            await ApplyCoreAsync(tune, name);
            Say(IsProven
                ? $"{name} applied and checked: {tune.Describe()}. It's proven on your card."
                : $"{name} applied and checked for {CheckSeconds} seconds: {tune.Describe()}. Run the stability test before long gaming sessions.");
        }
        finally
        {
            UnderTest(null);
            _stop?.Dispose();
            _stop = null;
            IsBusy = false;
        }
    }

    /// <summary>Applies without a check and saves it as the tuning in use.</summary>
    private async Task ApplyCoreAsync(GpuTune tune, string? name, bool keepCounts = false)
    {
        var (applied, problem) = await _service.ApplyAsync(tune);
        if (problem is not null)
        {
            Warn(problem);
        }

        var now = _now();
        bool changed = applied != Options.Applied;
        if (changed)
        {
            FlushGameMinutes();
        }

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

            if (changed && !keepCounts)
            {
                t.GameMinutes = 0;
            }
        });
        _service.Watch(now);
        AppliedChanged();
    }

    private bool SameCard() => SameCard(Options.Card);

    private bool SameCard(string? card) => string.IsNullOrEmpty(card) || string.Equals(card, _status.Card, StringComparison.OrdinalIgnoreCase);

    // ---- Score target, stability test, undervolt ------------------------------------------------------------------

    private Task FindAsync()
    {
        int target = TargetScore;
        var avoid = Options.CrashPoint is { } crash && SameCard(crash.Card) ? crash.Tune : null;
        bool startProven = !Options.Applied.IsStock && Options.ProofOf(Options.Applied, _status.Card) is not null;
        var state = ScoreSearch.Start(target, Limits, Options.Applied, Options.TestMinutes, avoid, startProven);
        return RunAsync(state, $"Finding settings for {ScoreSearch.Number(target)}", "Score target");
    }

    private Task ProveAsync() =>
        RunAsync(ScoreSearch.Prove(Options.Applied, Options.TestMinutes), "Stability test", Options.AppliedName ?? "Custom");

    private Task StepUpAsync() =>
        CanStepUp && Options.LastSearch is { } last
            ? RunAsync(ScoreSearch.StepUp(last, Limits), $"One step more for {ScoreSearch.Number(last.Target)}", "Score target")
            : Task.CompletedTask;

    /// <summary>Runs a search (or a stability test) step by step, saving where it is after every step.</summary>
    private async Task RunAsync(ScoreSearchState state, string title, string resultName)
    {
        IsBusy = true;
        IsRunning = true;
        RunOutcome = null;
        RunLog.Clear();
        RunTitle = title;
        RunProgress = 0;
        Message = null;
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        var start = Options.Applied;
        string? startName = Options.AppliedName;
        try
        {
            while (state.Phase != ScoreSearchPhase.Done)
            {
                token.ThrowIfCancellationRequested();
                var saved = state;
                _settings.Update(Section, s => s.Tuning.Search = saved); // found at the next start if the PC stops now (saved with the step's mark)
                var step = await RunStepAsync(state, token);
                var next = ScoreSearch.Next(state, step, Limits);
                if (Describe(state, step, next) is { } line)
                {
                    RunLog.Insert(0, line);
                }

                if (next.Topped && !state.Topped && next.Phase == ScoreSearchPhase.Prove && next.Outcome is { } topped)
                {
                    RunLog.Insert(0, topped);
                }

                if (state.Phase == ScoreSearchPhase.Baseline)
                {
                    var measured = next;
                    _settings.Update(Section, s => s.Tuning.Search = measured); // the stock score shows while the search goes on
                    OnPropertyChanged(nameof(StockScoreText));
                    OnPropertyChanged(nameof(TargetHint));
                }

                state = next;
            }

            RunProgress = 1;
            await FinishAsync(state, resultName);
        }
        catch (Exception e)
        {
            // Stopped, or something failed: the step under test never stays on the card.
            _settings.Update(Section, s => s.Tuning.Search = null);
            await ApplyCoreAsync(start, startName, keepCounts: true);
            string back = start.IsStock ? "stock" : startName ?? start.Describe();
            if (e is OperationCanceledException)
            {
                RunOutcome = $"Stopped. Coreloom put back {back}.";
            }
            else
            {
                Coreloom.Core.Diagnostics.Log.Warn(Section, "The search failed.", e);
                RunOutcome = $"The search stopped: {e.Message}. Coreloom put back {back}.";
            }
        }
        finally
        {
            UnderTest(null);
            IsRunning = false;
            IsBusy = false;
            RunStep = "";
            _stop.Dispose();
            _stop = null;
            OnPropertyChanged(nameof(CanStepUp));
            OnPropertyChanged(nameof(StockScoreText));
            OnPropertyChanged(nameof(TargetHint));
            NotifyCommands();
        }
    }

    /// <summary>Another tuning is chosen: the last search's outcome and steps were about what it replaces.</summary>
    private void ClearRun()
    {
        RunOutcome = null;
        RunLog.Clear();
    }

    private async Task<ScoreSearchStep> RunStepAsync(ScoreSearchState state, CancellationToken token)
    {
        var tune = state.Testing;
        UnderTest(tune, state.Target > 0 ? "the search" : "the stability test");
        string what = tune.IsStock ? "your card's own settings" : tune.Describe();
        switch (state.Phase)
        {
            case ScoreSearchPhase.WarmUp:
            {
                RunStep = $"Warming your card up at {what} ({ScoreSearch.WarmUpSeconds} seconds)";
                var r = await CallAsync(_service.TestAsync(tune, ScoreSearch.WarmUpSeconds, Progress(state), token));
                return new ScoreSearchStep { Passed = r.Passed, Problem = r.Problem, Inconclusive = r.Inconclusive, HeldClockMHz = r.HeldClockMHz };
            }

            case ScoreSearchPhase.Climb:
            {
                RunStep = $"Checking {what} ({CheckSeconds} seconds), then measuring its score";
                var r = await CallAsync(_service.TestAsync(tune, ScoreSearch.CheckSeconds, Progress(state, 0.6), token));
                if (!r.Passed)
                {
                    return new ScoreSearchStep { Passed = false, Problem = r.Problem, Inconclusive = r.Inconclusive, HeldClockMHz = r.HeldClockMHz };
                }

                var run = await CallAsync(_service.ScoreAsync(tune, token));
                return new ScoreSearchStep { Runs = [run], HeldClockMHz = r.HeldClockMHz };
            }

            case ScoreSearchPhase.Prove:
            {
                int minutes = state.ProveMinutes;
                RunStep = $"Stability test of {what}: {minutes} minutes";
                var progress = new Progress<TuningTestProgress>(p =>
                {
                    RunProgress = ScoreSearch.Progress(state, p.Fraction);
                    var parts = new List<string> { $"{(int)(p.Fraction * minutes)} of {minutes} minutes" };
                    if (p.ClockMHz is int mhz)
                    {
                        parts.Add($"{mhz.ToString("N0", CultureInfo.InvariantCulture)} MHz");
                    }

                    if (p.Temperature is double c)
                    {
                        parts.Add($"{c:0} °C");
                    }

                    RunStep = $"Stability test of {what}: {string.Join(" · ", parts)}";
                });
                var r = await CallAsync(_service.TestAsync(tune, minutes * 60, progress, token));
                return new ScoreSearchStep { Passed = r.Passed, Problem = r.Problem, Inconclusive = r.Inconclusive, HeldClockMHz = r.HeldClockMHz };
            }

            default:
            {
                // Baseline, Confirm, Final: three benchmark runs (stopping at the first that fails).
                var runs = new List<ScoreRun>();
                for (int i = 0; i < 3; i++)
                {
                    RunStep = state.Phase switch
                    {
                        ScoreSearchPhase.Baseline => $"Measuring your card's score at its own settings (run {i + 1} of 3)",
                        ScoreSearchPhase.Final => $"Measuring {what} with the card hot (run {i + 1} of 3)",
                        _ => $"{what} scored {ScoreSearch.Number(state.LastGoodScore)}: measuring it again (run {i + 1} of 3)",
                    };
                    RunProgress = ScoreSearch.Progress(state, i / 3.0);
                    var run = await CallAsync(_service.ScoreAsync(tune, token));
                    runs.Add(run);
                    if (!run.Passed)
                    {
                        break;
                    }
                }

                return new ScoreSearchStep { Runs = runs };
            }
        }
    }

    private Progress<TuningTestProgress> Progress(ScoreSearchState state, double share = 1) =>
        new(p => RunProgress = ScoreSearch.Progress(state, p.Fraction * share));

    /// <summary>A line for the run's log from what a step found.</summary>
    private static string? Describe(ScoreSearchState before, ScoreSearchStep step, ScoreSearchState after)
    {
        string what = before.Testing.IsStock ? "Your card's own settings" : before.Testing.Describe();
        string Scores() => string.Join(" · ", step.Runs.Select(r => r.Passed ? ScoreSearch.Number(r.Score) : "failed"));
        switch (before.Phase)
        {
            case ScoreSearchPhase.WarmUp:
                return step.Passed ? $"Warmed up at {what.ToLowerInvariant()}" : $"Warm-up failed: {step.Problem}";
            case ScoreSearchPhase.Baseline:
                return $"{what}: {Scores()}";
            case ScoreSearchPhase.Climb:
                if (!step.Passed || step.Runs.Count == 0 || !step.Runs[0].Passed)
                {
                    return $"Failed: {what} ({step.Problem ?? step.Runs.FirstOrDefault()?.Problem ?? "unstable"})";
                }

                return after.LastGood == before.Testing
                    ? $"{what}: {Scores()}"
                    : $"{what}: {Scores()}, no faster, not kept";
            case ScoreSearchPhase.Confirm:
                return $"{what} again: {Scores()}";
            case ScoreSearchPhase.Prove:
                return step.Passed ? $"{what}: passed the {before.ProveMinutes}-minute test" : $"{what}: failed the long test ({step.Problem})";
            case ScoreSearchPhase.Final:
                return $"{what}, hot: {Scores()}";
            default:
                return null;
        }
    }

    /// <summary>A search or test ended: what it found is applied, a proof recorded, the outcome logged.</summary>
    private async Task FinishAsync(ScoreSearchState state, string resultName)
    {
        var result = state.Result;
        bool proven = state.End is ScoreSearchEnd.Proven or ScoreSearchEnd.ProvenBelowTarget;
        bool measured = proven && !result.IsStock && state.FinalScores.Count > 0; // not when one step more only kept a proven result
        var now = _now();
        _settings.Update(Section, s =>
        {
            s.Tuning.Search = null;
            s.Tuning.LastSearch = state;
            if (measured)
            {
                s.Tuning.AddProof(new ProvenTuning
                {
                    Tune = result,
                    Card = _status.Card,
                    At = now,
                    Minutes = state.ProveMinutes,
                    Scores = [.. state.FinalScores],
                    Target = state.Target,
                });
            }
        });

        bool same = result == Options.Applied;
        await ApplyCoreAsync(result, result.IsStock ? null : same ? Options.AppliedName : resultName, keepCounts: same);
        RunOutcome = state.Outcome;
        Log(now, state.Outcome ?? "Done.", measured ? TuningEventKind.Proven : TuningEventKind.Info);
        if (proven || state.End is ScoreSearchEnd.AlreadyThere or ScoreSearchEnd.OutOfReach)
        {
            Say(state.Outcome ?? "Done.");
        }
        else
        {
            Warn(state.Outcome ?? "");
        }
    }

    /// <summary>The automatic undervolt (1.9.6): the clock the card holds at stock, at a lower voltage.</summary>
    private async Task UndervoltAsync()
    {
        IsBusy = true;
        IsRunning = true;
        RunOutcome = null;
        RunLog.Clear();
        RunTitle = "Automatic undervolt";
        RunProgress = 0;
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        var start = Options.Applied;
        string? startName = Options.AppliedName;
        var state = TuningScan.Start(TuningScanKind.Undervolt, Limits);
        try
        {
            while (state.Phase != TuningScanPhase.Done)
            {
                token.ThrowIfCancellationRequested();
                int seconds = state.Phase == TuningScanPhase.Confirm ? TuningScan.ConfirmSeconds : TuningScan.StepSeconds;
                RunStep = state.Phase switch
                {
                    TuningScanPhase.Baseline => "Measuring the clock your card holds at stock",
                    TuningScanPhase.Confirm => $"Confirming {state.Testing.Describe()} with a longer check",
                    _ => $"Checking {state.Testing.Describe()}",
                };
                UnderTest(state.Testing, "the automatic undervolt");
                int step = state.Steps;
                var progress = new Progress<TuningTestProgress>(p => RunProgress = Math.Min(0.98, (step + p.Fraction) / Math.Max(12, step + 2)));
                var result = await CallAsync(_service.TestAsync(state.Testing, seconds, progress, token));
                RunLog.Insert(0, $"{(result.Passed ? "Passed" : "Failed")}: {(state.Phase == TuningScanPhase.Baseline ? $"stock, held {result.HeldClockMHz:N0} MHz" : state.Testing.Describe())}{(result.Passed ? "" : $" ({result.Problem ?? "unstable"})")}");
                if (result.Inconclusive)
                {
                    throw new OperationCanceledException();
                }

                state = TuningScan.Next(state, result.Passed, result.WorkPerSecond, result.HeldClockMHz, Limits);
            }

            RunProgress = 1;
            await ApplyCoreAsync(state.Result, "Automatic undervolt");
            string outcome = state.Result.IsStock
                ? state.Outcome ?? ""
                : $"{state.Outcome} Run the stability test before long gaming sessions.";
            RunOutcome = outcome;
            Log(_now(), $"Automatic undervolt: {state.Outcome}");
        }
        catch (Exception e)
        {
            await ApplyCoreAsync(start, startName, keepCounts: true);
            string back = start.IsStock ? "stock" : startName ?? start.Describe();
            RunOutcome = e is OperationCanceledException ? $"Stopped. Coreloom put back {back}." : $"The undervolt stopped: {e.Message}. Coreloom put back {back}.";
            if (e is not OperationCanceledException)
            {
                Coreloom.Core.Diagnostics.Log.Warn(Section, "The automatic undervolt failed.", e);
            }
        }
        finally
        {
            UnderTest(null);
            IsRunning = false;
            IsBusy = false;
            RunStep = "";
            _stop.Dispose();
            _stop = null;
            NotifyCommands();
        }
    }

    // ---- The stabilizer -----------------------------------------------------------------------------------------

    private async Task OnFaultAsync(FaultEvent fault)
    {
        if (fault.Source == FaultSource.DriverReset)
        {
            if (CardFaults.SameReset(fault.At, Options.LastDriverReset))
            {
                return; // another event of the same reset
            }

            _driverResets.Add(fault.At);
            _settings.Update(Section, s => s.Tuning.LastDriverReset = fault.At);
        }
        else if (fault.Source == FaultSource.ProgramCrash)
        {
            // A driver reset logged with the crash may arrive a moment later: judge the crash once it has had time to.
            if (CrashSettle > TimeSpan.Zero)
            {
                await Task.Delay(CrashSettle);
            }

            if (Options.LastDriverReset is { } reset && (fault.At - reset).Duration() <= CardFaults.CrashNearReset)
            {
                return; // the driver reset was this fault, and it has been dealt with
            }
        }

        await _faults.WaitAsync();
        try
        {
            // Checked once it's this fault's turn: one just before it may have stepped the tuning back (applied after this happened).
            if (_underTest is not null || IsRunning || Options.Applied.IsStock || (Options.AppliedAt is { } at && fault.At < at))
            {
                return; // a test's own checks catch failures; a fault before the tuning isn't its doing
            }

            var verdict = CardFaults.Judge(fault, _driverResets);
            if (verdict.Verdict == FaultVerdict.NotTheCard)
            {
                Log(fault.At, NotTheCardText(verdict, Options.Applied), TuningEventKind.NotTheCard);
                return;
            }

            if (!Options.Stabilizer)
            {
                Log(fault.At, $"{verdict.What}, with {Options.Applied.Describe()} applied (the stabilizer is off).");
                Warn($"{verdict.What} with your tuning. The stabilizer is off, so nothing changed.");
                return;
            }

            await StepBackAsync(fault.At, verdict.What, fault.Program);
        }
        finally
        {
            _faults.Release();
        }
    }

    /// <summary>"SOTTR.exe crashed in dxgi.dll, with +270 MHz core applied: not the overclock (outside NVIDIA's graphics driver, with no driver reset). Nothing changed."</summary>
    private static string NotTheCardText(FaultJudgement verdict, GpuTune tune) =>
        $"{verdict.What}, with {tune.Describe()} applied: not the overclock{(verdict.Why is { } why ? $" ({why})" : "")}. Nothing changed.";

    /// <summary>One notch back after a fault of the card: logged with what it was, undoable, and the score it gives if known.</summary>
    private async Task<GpuTune> StepBackAsync(DateTimeOffset at, string what, string? program, bool apply = true)
    {
        var before = Options.Applied;
        var after = Limits.Clamp(Stabilizer.StepBack(before, Options.StepsBack));
        if (after == before)
        {
            Log(at, $"{what}, with {before.Describe()} applied: it has no raised clock or power limit left to step back, so nothing changed.");
            if (apply)
            {
                Warn($"{what} with your tuning, which has nothing raised left to step back. If it keeps happening, reset to stock.");
            }

            return before;
        }

        var proof = Options.ProofOf(before, _status.Card);
        _settings.Update(Section, s =>
        {
            s.Tuning.StepsBack++;
            if (proof is not null && !after.IsStock)
            {
                // At least as stable as the proven tuning it came from: it keeps coming back after a restart.
                s.Tuning.AddProof(new ProvenTuning { Tune = after, Card = proof.Card, At = at, SteppedBack = true, Target = proof.Target });
            }
        });

        string score = "";
        if (Options.LastSearch is { Target: > 0 } last && ScoreSearch.ScoreAt(last.Points, after) is double measured)
        {
            score = measured < last.Target
                ? $" In the search it scored about {ScoreSearch.Number(measured)} there, under your {ScoreSearch.Number(last.Target)}: your card may not hold {ScoreSearch.Number(last.Target)}{(program is { Length: > 0 } p ? $" in {p}" : "")}."
                : $" In the search it scored about {ScoreSearch.Number(measured)} there.";
        }

        string text = $"{what}, with {before.Describe()} applied: stepped back one notch to {after.Describe()}.{score}";
        Log(at, text, TuningEventKind.StepBack, before, after);
        if (apply)
        {
            await ApplyCoreAsync(after, after.IsStock ? null : Options.AppliedName, keepCounts: true);
            Warn($"{what}, so the stabilizer stepped your tuning back one notch to {after.Describe()}. You can undo it in the activity log.{score}");
        }

        return after;
    }

    /// <summary>Puts back the tuning a step back came from (the user doesn't think the card was at fault).</summary>
    private async Task UndoAsync(TuningEvent step)
    {
        if (step.Before is not { } before || step.After != Options.Applied || IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            _settings.Update(Section, s =>
            {
                int i = s.Tuning.History.IndexOf(step);
                if (i >= 0)
                {
                    s.Tuning.History[i] = step with { Undone = true };
                }

                s.Tuning.StepsBack = Math.Max(0, s.Tuning.StepsBack - 1);
            });
            await ApplyCoreAsync(before, Options.AppliedName, keepCounts: true);
            Log(_now(), $"You put back {before.Describe()} after the stabilizer's step back. If the card fails with it again, the stabilizer steps back again.", TuningEventKind.Undo);
            Say($"Put back {before.Describe()}.");
        }
        finally
        {
            IsBusy = false;
        }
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
            p.IsProven = !p.Tune.IsStock && Options.ProofOf(p.Tune, _status.Card) is not null;
        }
    }

    private void AppliedChanged()
    {
        MarkApplied();
        OnPropertyChanged(nameof(IsTuned));
        OnPropertyChanged(nameof(AppliedName));
        OnPropertyChanged(nameof(AppliedDetail));
        ProofChanged();
        LoadDraft();
        RebuildHistory();
    }

    /// <summary>
    /// The tuning a test puts on the card now (null when it's over), for the page, and on disk before the card gets it:
    /// the PC may stop in the middle of this step, and the next start has to know what was on the card.
    /// </summary>
    private void UnderTest(GpuTune? tune, string what = "")
    {
        bool changed = _underTest != tune;
        _underTest = tune;
        var at = _now();
        _settings.Update(Section, s => s.Tuning.UnderTest = tune is null ? null : new TuningUnderTest { Tune = tune, At = at, What = what });
        _settings.Flush();
        if (changed)
        {
            OnPropertyChanged(nameof(AppliedName));
            OnPropertyChanged(nameof(AppliedDetail));
            OnPropertyChanged(nameof(ShowProof));
        }
    }

    /// <summary>A call to the card that a test waits on (Coreloom closing waits for it to end before putting back what was there).</summary>
    private async Task<T> CallAsync<T>(Task<T> call)
    {
        _serviceCall = call;
        return await call;
    }

    private void ProofChanged()
    {
        OnPropertyChanged(nameof(IsProven));
        OnPropertyChanged(nameof(CanProve));
        OnPropertyChanged(nameof(ShowProof));
        OnPropertyChanged(nameof(ProvenScoreText));
        OnPropertyChanged(nameof(ProvenScoreCaption));
        OnPropertyChanged(nameof(StockScoreText));
        OnPropertyChanged(nameof(TargetScoreText));
        OnPropertyChanged(nameof(ProofBadge));
        OnPropertyChanged(nameof(ProofText));
        OnPropertyChanged(nameof(GameTimeText));
        OnPropertyChanged(nameof(CanStepUp));
        ProveCommand.NotifyCanExecuteChanged();
        StepUpCommand.NotifyCanExecuteChanged();
    }

    private void RebuildHistory()
    {
        History.Clear();
        // Only the latest step back can be undone, while its tuning is still the one applied.
        var undoable = Options.History.FirstOrDefault(e => e.Kind == TuningEventKind.StepBack);
        if (undoable is not null && (undoable.Undone || undoable.After != Options.Applied || undoable.Before is null))
        {
            undoable = null;
        }

        foreach (var e in Options.History)
        {
            var undo = ReferenceEquals(e, undoable) ? new RelayCommand(() => _ = SafelyAsync(() => UndoAsync(e), "Undoing a step back"), () => !IsBusy) : null;
            History.Add(new TuningEventViewModel(e, undo));
        }

        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(LatestEvent));
    }

    private void Log(DateTimeOffset at, string text, TuningEventKind kind = TuningEventKind.Info, GpuTune? before = null, GpuTune? after = null)
    {
        _settings.Update(Section, s => s.Tuning.AddEvent(at, text, kind, before, after));
        RebuildHistory();
    }

    /// <summary>Runs a fire-and-forget step, logging what goes wrong instead of losing it.</summary>
    private async Task SafelyAsync(Func<Task> work, string what)
    {
        try
        {
            await work();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Coreloom.Core.Diagnostics.Log.Warn(Section, $"{what} failed.", e);
            Warn($"{what} failed: {e.Message}");
        }
    }


    private string AppliedNameOf(GpuTune tune) => Options.AppliedName ?? tune.Describe();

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
        FindCommand.NotifyCanExecuteChanged();
        ProveCommand.NotifyCanExecuteChanged();
        StepUpCommand.NotifyCanExecuteChanged();
        StartUndervoltCommand.NotifyCanExecuteChanged();
        ApplyDraftCommand.NotifyCanExecuteChanged();
        foreach (var p in Presets.Concat(CustomPresets))
        {
            p.ApplyCommand.NotifyCanExecuteChanged();
        }

        foreach (var e in History)
        {
            (e.UndoCommand as RelayCommand)?.NotifyCanExecuteChanged();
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
