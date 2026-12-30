using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coreloom.Core.Settings;
using Coreloom.Core.Tuning;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Pages;

/// <summary>One of the user's own presets: values they set in Curves &amp; fans, applied after a short check.</summary>
public sealed class TuningPresetViewModel : ObservableObject
{
    private bool _isApplied;
    private bool _isProven;

    public TuningPresetViewModel(string id, string name, string summary, GpuTune tune, TuningViewModel owner)
    {
        Id = id;
        Name = name;
        Summary = summary;
        Tune = tune;
        ApplyCommand = new AsyncRelayCommand(() => owner.ApplyPresetAsync(this), () => !owner.IsBusy);
        DeleteCommand = new RelayCommand(() => owner.DeletePreset(this));
    }

    public string Id { get; }

    public string Name { get; }

    public string Summary { get; }

    public GpuTune Tune { get; }

    /// <summary>The values in words, the same way as in the activity log.</summary>
    public string Values => Tune.IsStock ? "Your card's own settings" : Tune.Describe();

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

    /// <summary>
    /// The line in a few words, for the page's strip: "Quiet undervolt proven" of "Quiet undervolt proven: 30 minutes of
    /// load…", and the first sentence of the others.
    /// </summary>
    public string Brief
    {
        get
        {
            int proven = Kind == TuningEventKind.Proven ? Text.IndexOf(" proven: ", StringComparison.Ordinal) : -1;
            if (proven > 0)
            {
                return Text[..(proven + " proven".Length)];
            }

            int sentence = Text.IndexOf(". ", StringComparison.Ordinal);
            return sentence > 0 ? Text[..(sentence + 1)] : Text;
        }
    }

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
/// a score target, four presets that each find settings reaching it on the user's own card (two undervolts, the smallest
/// overclock and the most the card holds; since 2.1.0) and prove them with a long stability test, the user's own
/// presets, the voltage/frequency curve and manual values, a fan curve, and the stabilizer, which steps a tuning back
/// one notch only when the card itself fails with it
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
        Goals = [.. TuningGoals.All.Select(g => new TuningGoalViewModel(g, this))];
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

    internal double? StockScore =>
        Options.Search is { BaseScore: > 0 } running ? running.BaseScore
        : Options.LastSearch is { BaseScore: > 0 } last ? last.BaseScore
        : Options.Found.FirstOrDefault(f => f.StockScore > 0 && SameCard(f.Card)) is { } found ? found.StockScore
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
                return $"Checked for {CheckSeconds} seconds only. Run the {Options.TestMinutes}-minute stability test before long gaming sessions: only proven settings come back after a restart.";
            }

            string when = p.At.ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture);
            if (p.SteppedBack)
            {
                return $"Stepped back one notch on {when} from settings that passed the stability test.";
            }

            string scores = p.Scores.Count > 0 ? $", then scored {ScoreSearch.Range(p.Scores)} with the card hot" : "";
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
                return "No games played with them yet.";
            }

            int total = (int)Math.Round(minutes);
            string played = total >= 60 ? $"{total / 60} h {total % 60} min" : $"{total} min";
            string faults = Options.StepsBack switch
            {
                0 => "no faults of the card",
                1 => "stepped back once",
                int n => $"stepped back {n} times",
            };
            return $"{played} of games since, {faults}.";
        }
    }

    // ---- The section's banner (since 2.1.0) ----------------------------------------------------------------------

    /// <summary>What the card does now, in a line: "8.3 % faster than stock, on 146 W less".</summary>
    public string HeroTitle
    {
        get
        {
            if (IsRunning)
            {
                return RunTitle;
            }

            if (_underTest is not null)
            {
                return "Checking your settings";
            }

            if (!IsTuned)
            {
                return "Your card runs at stock";
            }

            if (Proof is not { Scores.Count: > 0 } p)
            {
                return IsProven ? $"{AppliedName}, stepped back one notch" : $"{AppliedName} isn't proven yet";
            }

            double stock = p.StockScore > 0 ? p.StockScore : StockScore ?? 0;
            if (stock <= 0)
            {
                return $"{ScoreSearch.Number(p.Scores.Min())} points, proven";
            }

            double gain = ((p.Scores.Min() / stock) - 1) * 100;
            string speed = Math.Abs(gain) < 0.1 ? "As fast as stock" : $"{Math.Abs(gain).ToString("0.0", CultureInfo.InvariantCulture)} % {(gain > 0 ? "faster" : "slower")} than stock";
            double less = p.Watts > 0 && p.StockWatts > 0 ? p.StockWatts - p.Watts : 0;
            return less >= 5 ? $"{speed}, on {less:0} W less" : speed;
        }
    }

    /// <summary>The step under way, what proved the settings and the games since, or what to do first.</summary>
    public string HeroDetail =>
        IsRunning ? RunStep
        : _underTest is { } testing ? $"{CheckSeconds} seconds of load at {(testing.IsStock ? "your card's own settings" : testing.Describe())}."
        : !IsTuned ? TargetScore > 0
            ? "Pick a preset below. Each one finds settings on your card that reach your score target, then proves them with a long test."
            : "Set the score you want, then pick a preset below. Each one finds settings on your card that reach it."
        : IsProven ? $"{ProofText} {GameTimeText}"
        : ProofText;

    /// <summary>The dial's scale: from a little under the card's stock score to a little over the target.</summary>
    private (double Low, double High)? Scale
    {
        get
        {
            double score = ShownScore ?? 0;
            var known = Options.Found.Where(f => SameCard(f.Card)).Select(f => f.Score)
                .Concat([StockScore ?? LatestScore ?? 0, TargetScore, score]).Where(v => v > 0).ToList();
            if (known.Count == 0)
            {
                return null;
            }

            double step = known.Max() >= 100_000 ? 10_000 : known.Max() >= 10_000 ? 1_000 : 100;
            double low = Math.Floor(known.Min() * 0.9 / step) * step;
            double high = Math.Ceiling(known.Max() * 1.03 / step) * step;
            return high > low ? (low, high) : null;
        }
    }

    /// <summary>The score of what's on the card: proven hot, or the card's own at stock.</summary>
    private double? ShownScore => _underTest is not null ? null
        : IsTuned ? Proof is { Scores.Count: > 0 } p ? p.Scores.Min() : ApproximateScore
        : StockScore ?? LatestScore;

    private double? ApproximateScore => Proof is not null && Options.LastSearch is { } last ? ScoreSearch.ScoreAt(last.Points, Options.Applied) : null;

    /// <summary>A score's place on the dial and on the presets' meters (NaN without one).</summary>
    internal double Place(double score) => Scale is { } s && score > 0 ? Math.Clamp((score - s.Low) / (s.High - s.Low), 0, 1) : double.NaN;

    /// <summary>0…1: the score on the dial, or how far a search is while one runs.</summary>
    public double DialValue => IsRunning ? RunProgress : ShownScore is double score && Place(score) is double at && double.IsFinite(at) ? at : 0;

    /// <summary>Where the target sits on the dial (NaN: not shown).</summary>
    public double DialTarget => !IsRunning && TargetScore > 0 ? Place(TargetScore) : double.NaN;

    /// <summary>Where the card's stock score sits, once something else is on the dial.</summary>
    public double DialStock => !IsRunning && IsTuned && StockScore is double stock ? Place(stock) : double.NaN;

    public string DialTargetLabel => TargetScore > 0 ? $"Target {ScoreSearch.Number(TargetScore)}" : "";

    public string DialStockLabel => StockScore is double stock ? $"Stock {ScoreSearch.Number(stock)}" : "";

    public string? DialStart => IsRunning ? null : Scale is { } s ? Short(s.Low) : null;

    public string? DialEnd => IsRunning ? null : Scale is { } s ? Short(s.High) : null;

    public string DialText => IsRunning ? $"{Math.Floor(RunProgress * 100):0} %" : ShownScore is double score ? ScoreSearch.Number(score) : "—";

    public string DialCaption => IsRunning ? "done"
        : ShownScore is null ? IsTuned ? "not measured" : "no score yet"
        : !IsTuned ? StockScore is null ? "latest score" : "stock score"
        : Proof is { Scores.Count: > 0 } ? "proven score" : "about, in the search";

    private static string Short(double score) => score >= 10_000 ? $"{score / 1000:0}k" : ScoreSearch.Number(score);

    // ---- The card now ------------------------------------------------------------------------------------------------

    /// <summary>The numbers without their units, which the tiles set smaller beside them.</summary>
    public string ClockText => _status.CoreClock is int mhz ? mhz.ToString("N0", CultureInfo.InvariantCulture) : "—";

    public string VoltageText => _status.MilliVolts is double mv && mv > 0 ? (mv / 1000).ToString("0.000", CultureInfo.InvariantCulture) : "—";

    public string TemperatureText => _status.Temperature is double c ? $"{c:0}" : "—";

    public string PowerText => _status.PowerWatts is double w ? $"{w:0}" : "—";

    public string FansCaption => _status.FanPercent is int fan ? fan == 0 ? "fans stopped" : $"fans at {fan} %" : "fans not reported";

    /// <summary>"limit 450 W": what the card may use with the tuning on it now.</summary>
    public string PowerCaption => Limits.DefaultPowerWatts > 0 ? $"limit {Limits.DefaultPowerWatts * _status.Current.PowerPercent / 100:0} W" : "power draw";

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
            HeroChanged();
            GoalsChanged();
        }
    }

    public int TargetScore => Options.TargetScore;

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
                return "The GPU benchmark score to reach, as the Benchmarking page measures it.";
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
                HeroChanged();
                GoalsChanged();
            }
        }
    }

    /// <summary>About how long a preset's search takes: the climb (an undervolt has more steps) and the long test.</summary>
    internal int FindMinutes(TuningGoal goal) => Options.TestMinutes + (goal == TuningGoal.Balanced ? 15 : 20);

    /// <summary>The last search ended proven but under the target: one more step can be tried.</summary>
    public bool CanStepUp => Options.LastSearch is { } last && ScoreSearch.CanStepUp(last) && last.Result == Options.Applied;

    // ---- Presets ---------------------------------------------------------------------------------------------

    /// <summary>The four presets, each aiming for the score target its own way (since 2.1.0).</summary>
    public IReadOnlyList<TuningGoalViewModel> Goals { get; }

    /// <summary>The preset being searched for now.</summary>
    internal TuningGoal? RunningGoal { get; private set; }

    internal FoundTuning? FoundFor(TuningGoal goal) => Options.FoundFor(goal, _status.Card);

    internal TuningGoalPlan PlanFor(TuningGoal goal) => TuningGoals.Plan(goal, _status.Card, Limits);

    /// <summary>What the preset found (or was stepped back to) is on the card now, from the preset.</summary>
    internal bool IsOnTheCard(TuningGoalViewModel goal) =>
        _underTest is null && FoundFor(goal.Goal) is { } found && found.Tune == Options.Applied && (Options.Applied.IsStock || Options.AppliedName == goal.Name);

    public ObservableCollection<TuningPresetViewModel> CustomPresets { get; } = [];

    public bool HasCustomPresets => CustomPresets.Count > 0;

    /// <summary>The 1.9.6 undervolt, in Curves &amp; fans: only where the presets can't lower the power limit.</summary>
    public bool ShowAutomaticUndervolt => IsAvailable && Limits.CanCapClock && TuningGoals.Unavailable(TuningGoal.Quiet, Limits) is not null;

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

    /// <summary>The one entry the page shows; the rest are in the activity log.</summary>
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
                HeroChanged();
                GoalsChanged();
            }
        }
    }

    public string RunTitle
    {
        get => _runTitle;
        private set
        {
            if (SetProperty(ref _runTitle, value))
            {
                OnPropertyChanged(nameof(HeroTitle));
            }
        }
    }

    public string RunStep
    {
        get => _runStep;
        private set
        {
            if (SetProperty(ref _runStep, value))
            {
                OnPropertyChanged(nameof(HeroDetail));
            }
        }
    }

    public double RunProgress
    {
        get => _runProgress;
        private set
        {
            if (SetProperty(ref _runProgress, value))
            {
                OnPropertyChanged(nameof(DialValue));
                OnPropertyChanged(nameof(DialText));
            }
        }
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
            }
        }
    }

    public bool HasRunOutcome => !string.IsNullOrEmpty(RunOutcome);

    /// <summary>What each step found, newest first.</summary>
    public ObservableCollection<string> RunLog { get; } = [];

    public bool HasRunLog => RunLog.Count > 0;

    /// <summary>The latest three, for the banner while a search runs.</summary>
    public IReadOnlyList<string> LatestSteps => [.. RunLog.Take(3)];

    private void RunLogChanged()
    {
        OnPropertyChanged(nameof(HasRunLog));
        OnPropertyChanged(nameof(LatestSteps));
    }

    // ---- Commands ----------------------------------------------------------------------------------------------------

    public IAsyncRelayCommand ResetCommand { get; }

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
        Warn(ended.Outcome ?? "The search ended when Coreloom stopped.");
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
        string stock = $"Your card is at stock: {before} wasn't brought back after the restart because {why}.";
        if (HasMessage)
        {
            Warn($"{Message} {stock}"); // after how the search ended
        }
        else
        {
            Say(stock);
        }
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
        foreach (string name in new[] { nameof(ClockText), nameof(VoltageText), nameof(TemperatureText), nameof(PowerText), nameof(FansCaption), nameof(PowerCaption) })
        {
            OnPropertyChanged(name);
        }

        OnPropertyChanged(nameof(Temperature));
        OnPropertyChanged(nameof(FanSummary));
        OnPropertyChanged(nameof(GameTimeText));
        OnPropertyChanged(nameof(HeroDetail));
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
            OnPropertyChanged(nameof(ShowAutomaticUndervolt));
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
        OnPropertyChanged(nameof(HeroDetail));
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

    /// <summary>What a preset found goes on the card at once: it passed the long test here, so it isn't checked again.</summary>
    internal async Task ApplyGoalAsync(TuningGoalViewModel goal)
    {
        if (FoundFor(goal.Goal) is not { } found)
        {
            return;
        }

        if (found.Tune.IsStock)
        {
            await ResetAsync();
            Say($"Your card reaches {ScoreSearch.Number(found.Target)} at its own settings, so {goal.Name} leaves it at stock.");
            return;
        }

        var tune = Limits.Clamp(found.Tune);
        if (Options.ProofOf(tune, _status.Card) is null)
        {
            await ApplyCheckedAsync(tune, goal.Name); // its proof is gone (settings edited by hand): checked like any other
            return;
        }

        IsBusy = true;
        ClearRun();
        try
        {
            Message = null; // the banner and the preset say it's in use; only a problem needs a line of its own
            await ApplyCoreAsync(tune, goal.Name);
        }
        finally
        {
            IsBusy = false;
        }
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
                Warn($"{name} didn't hold on your card ({result.Problem ?? "the check failed"}), so Coreloom kept {(previous.IsStock ? "stock" : previousName ?? previous.Describe())}. Try gentler values, or let a preset find them.");
                Log(_now(), $"{name} ({tune.Describe()}) failed the {CheckSeconds}-second check: {result.Problem ?? "unstable"}.");
                return;
            }

            await ApplyCoreAsync(tune, name);
            Say(IsProven
                ? $"{name} is on your card. It's proven there."
                : $"{name} is on your card and passed its {CheckSeconds}-second check.");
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

    /// <summary>Finds a preset's settings on this card: the score target its own way, then the long test.</summary>
    internal Task FindAsync(TuningGoalViewModel goal)
    {
        int target = TargetScore;
        var avoid = Options.CrashPoint is { } crash && SameCard(crash.Card) ? crash.Tune : null;
        bool startProven = !Options.Applied.IsStock && Options.ProofOf(Options.Applied, _status.Card) is not null;
        var state = ScoreSearch.Start(PlanFor(goal.Goal), target, Limits, Options.Applied, Options.TestMinutes, avoid, startProven, SeedFor(goal.Goal));
        string title = goal.Goal == TuningGoal.Performance ? "Finding the most your card holds" : $"Finding your {goal.Name.ToLowerInvariant()} for {ScoreSearch.Number(target)}";
        return RunAsync(state, title, goal.Name);
    }

    /// <summary>
    /// Offsets this card has already proven, so a search doesn't climb to them again: the memory for an undervolt (the
    /// memory runs the same at any power limit), the highest-scoring overclock for Performance. Balanced looks for the
    /// smallest overclock, so it starts from nothing.
    /// </summary>
    private GpuTune? SeedFor(TuningGoal goal)
    {
        var proven = Options.Proven.Where(p => SameCard(p.Card) && !p.SteppedBack && !p.Tune.IsStock);
        return goal switch
        {
            TuningGoal.Quiet or TuningGoal.Efficient => proven.MaxBy(p => p.Tune.MemoryOffsetMHz)?.Tune,
            TuningGoal.Performance => proven.Where(p => !p.Tune.IsUndervolt && p.Tune.PowerPercent >= 100 && p.Scores.Count > 0).MaxBy(p => p.Scores.Min())?.Tune,
            _ => null,
        };
    }

    private Task ProveAsync() =>
        RunAsync(ScoreSearch.Prove(Options.Applied, Options.TestMinutes), "Stability test", Options.AppliedName ?? "Custom");

    private Task StepUpAsync() =>
        CanStepUp && Options.LastSearch is { } last
            ? RunAsync(ScoreSearch.StepUp(last, Limits), $"One step more for {ScoreSearch.Number(last.Target)}", TuningGoals.Info(last.Goal)?.Name ?? TuningGoals.Balanced.Name)
            : Task.CompletedTask;

    /// <summary>Runs a search (or a stability test) step by step, saving where it is after every step.</summary>
    private async Task RunAsync(ScoreSearchState state, string title, string resultName)
    {
        RunningGoal = TuningGoals.Info(state.Goal)?.Goal;
        RunTitle = title;
        RunProgress = 0;
        IsBusy = true;
        IsRunning = true;
        RunOutcome = null;
        RunLog.Clear();
        RunLogChanged();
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

                RunLogChanged();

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
                Say(RunOutcome);
            }
            else
            {
                Coreloom.Core.Diagnostics.Log.Warn(Section, "The search failed.", e);
                RunOutcome = $"The search stopped: {e.Message}. Coreloom put back {back}.";
                Warn(RunOutcome);
            }
        }
        finally
        {
            UnderTest(null);
            RunningGoal = null;
            IsRunning = false;
            IsBusy = false;
            RunStep = "";
            _stop.Dispose();
            _stop = null;
            HeroChanged();
            GoalsChanged();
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
        RunLogChanged();
    }

    private async Task<ScoreSearchStep> RunStepAsync(ScoreSearchState state, CancellationToken token)
    {
        var tune = state.Testing;
        UnderTest(tune, state.IsTestOnly ? "the stability test" : "the search");
        string what = tune.IsStock ? "your card's own settings" : tune.Brief();
        switch (state.Phase)
        {
            case ScoreSearchPhase.WarmUp:
            {
                RunStep = $"Warming your card up at {what} ({ScoreSearch.WarmUpSeconds} seconds)";
                var r = await CallAsync(_service.TestAsync(tune, ScoreSearch.WarmUpSeconds, Progress(state), token));
                return new ScoreSearchStep { Passed = r.Passed, Problem = r.Problem, Inconclusive = r.Inconclusive, HeldClockMHz = r.HeldClockMHz, Watts = r.Watts };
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
                    var parts = new List<string> { $"minute {Math.Min(minutes, (int)(p.Fraction * minutes) + 1)} of {minutes}" };
                    if (p.ClockMHz is int mhz)
                    {
                        parts.Add($"{mhz.ToString("N0", CultureInfo.InvariantCulture)}\u00A0MHz"); // a number stays on its unit's line
                    }

                    if (p.Temperature is double c)
                    {
                        parts.Add($"{c:0}\u00A0°C");
                    }

                    RunStep = $"Stability test of {what}: {string.Join(", ", parts)}";
                });
                var r = await CallAsync(_service.TestAsync(tune, minutes * 60, progress, token));
                return new ScoreSearchStep { Passed = r.Passed, Problem = r.Problem, Inconclusive = r.Inconclusive, HeldClockMHz = r.HeldClockMHz, Watts = r.Watts };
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
        string what = before.Testing.IsStock ? "Your card's own settings" : before.Testing.Brief();
        string Scores() => (step.Runs.All(r => r.Passed) ? ScoreSearch.Range([.. step.Runs.Select(r => r.Score)]) : "a run failed")
            + (step.Runs.Where(r => r.Watts is > 0).Select(r => r.Watts!.Value).DefaultIfEmpty(0).Average() is > 0 and var w ? $" at {w:0} W" : "");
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
                return $"{what}, measured again: {Scores()}";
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
        bool isGoal = TuningGoals.Info(state.Goal) is not null;
        var now = _now();
        string card = _status.Card;
        _settings.Update(Section, s =>
        {
            s.Tuning.Search = null;
            s.Tuning.LastSearch = state;
            if (measured)
            {
                var proof = new ProvenTuning
                {
                    Tune = result,
                    Card = card,
                    At = now,
                    Minutes = state.ProveMinutes,
                    Scores = [.. state.FinalScores],
                    Target = state.Target,
                    Goal = state.Goal,
                    Watts = state.LoadWatts,
                    StockWatts = state.BaseWatts,
                    StockScore = state.BaseScore,
                };
                if (isGoal)
                {
                    s.Tuning.KeepFound(FoundTuning.From(state.Goal, proof, state.Target));
                }

                s.Tuning.AddProof(proof);
            }
            else if (isGoal && state.End == ScoreSearchEnd.AlreadyThere)
            {
                s.Tuning.KeepFound(new FoundTuning
                {
                    Goal = state.Goal, Card = card, Target = state.Target, At = now, Score = state.BaseScore,
                    StockScore = state.BaseScore, Watts = state.BaseWatts, StockWatts = state.BaseWatts,
                });
            }
        });

        bool same = result == Options.Applied;
        await ApplyCoreAsync(result, result.IsStock ? null : same ? Options.AppliedName : resultName, keepCounts: same);
        RunOutcome = state.Outcome;
        Log(now, LogLine(isGoal ? resultName : null, state.Outcome ?? "Done."), measured ? TuningEventKind.Proven : TuningEventKind.Info);
        if (state.End == ScoreSearchEnd.Proven)
        {
            Say(isGoal ? $"{resultName} is found, proven and on your card." : $"{AppliedName} is proven on your card.");
        }
        else if (proven || state.End is ScoreSearchEnd.AlreadyThere or ScoreSearchEnd.OutOfReach)
        {
            Say(state.Outcome ?? "Done.");
        }
        else
        {
            Warn(state.Outcome ?? "");
        }
    }

    /// <summary>"Quiet undervolt proven: 30 minutes of load…" for a preset's search, the outcome as it is for a test.</summary>
    private static string LogLine(string? preset, string outcome) => preset is null ? outcome
        : outcome.StartsWith("Proven: ", StringComparison.Ordinal) ? $"{preset} proven: {outcome[8..]}"
        : $"{preset}: {outcome}";

    /// <summary>The automatic undervolt (1.9.6): the clock the card holds at stock, at a lower voltage.</summary>
    private async Task UndervoltAsync()
    {
        IsBusy = true;
        IsRunning = true;
        RunOutcome = null;
        RunLog.Clear();
        RunLogChanged();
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
                RunLogChanged();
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
            Say(outcome);
            Log(_now(), $"Automatic undervolt: {state.Outcome}");
        }
        catch (Exception e)
        {
            await ApplyCoreAsync(start, startName, keepCounts: true);
            string back = start.IsStock ? "stock" : startName ?? start.Describe();
            RunOutcome = e is OperationCanceledException ? $"Stopped. Coreloom put back {back}." : $"The undervolt stopped: {e.Message}. Coreloom put back {back}.";
            Say(RunOutcome);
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
                s.Tuning.AddProof(new ProvenTuning { Tune = after, Card = proof.Card, At = at, SteppedBack = true, Target = proof.Target, Goal = proof.Goal });
                foreach (var found in s.Tuning.Found.Where(f => f.Tune == before && SameCard(f.Card)).ToList())
                {
                    s.Tuning.KeepFound(found with { Tune = after, SteppedBack = true }); // the preset gives the steadier settings from now on
                }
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
                foreach (var found in s.Tuning.Found.Where(f => f.SteppedBack && f.Tune == step.After && SameCard(f.Card)).ToList())
                {
                    bool measured = s.Tuning.ProofOf(before, _status.Card) is { SteppedBack: false };
                    s.Tuning.KeepFound(found with { Tune = before, SteppedBack = !measured });
                }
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
        CustomPresets.Clear();
        foreach (var p in Options.CustomPresets)
        {
            CustomPresets.Add(new TuningPresetViewModel(p.Id, p.Name, p.Note ?? "Your own values.", p.Tune, this));
        }

        MarkApplied();
        OnPropertyChanged(nameof(HasCustomPresets));
    }

    private void MarkApplied()
    {
        foreach (var p in CustomPresets)
        {
            p.IsApplied = p.Tune == Options.Applied && p.Name == Options.AppliedName;
            p.IsProven = !p.Tune.IsStock && Options.ProofOf(p.Tune, _status.Card) is not null;
        }

        GoalsChanged();
    }

    private void GoalsChanged()
    {
        foreach (var goal in Goals ?? [])
        {
            goal.Changed();
        }
    }

    /// <summary>The banner's headline, its lines and the dial.</summary>
    private void HeroChanged()
    {
        foreach (string name in new[] { nameof(HeroTitle), nameof(HeroDetail), nameof(DialValue), nameof(DialTarget), nameof(DialStock), nameof(DialTargetLabel), nameof(DialStockLabel), nameof(DialStart), nameof(DialEnd), nameof(DialText), nameof(DialCaption) })
        {
            OnPropertyChanged(name);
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
            HeroChanged();
            GoalsChanged(); // while a test's settings are on the card, no preset is in use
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
        HeroChanged();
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
        ProveCommand.NotifyCanExecuteChanged();
        StepUpCommand.NotifyCanExecuteChanged();
        StartUndervoltCommand.NotifyCanExecuteChanged();
        ApplyDraftCommand.NotifyCanExecuteChanged();
        foreach (var goal in Goals)
        {
            goal.NotifyCommands();
        }

        foreach (var p in CustomPresets)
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
