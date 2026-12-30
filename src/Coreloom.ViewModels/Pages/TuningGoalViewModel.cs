using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coreloom.Core.Settings;
using Coreloom.Core.Tuning;

namespace Coreloom.ViewModels.Pages;

/// <summary>Where a preset stands on this card (its status line and button follow from it).</summary>
public enum TuningGoalState
{
    /// <summary>Not searched for yet: the button finds it.</summary>
    NotFound,

    /// <summary>Being searched for now.</summary>
    Finding,

    /// <summary>Found, proven and at the target: the button applies it.</summary>
    Ready,

    /// <summary>Found, and on the card now.</summary>
    InUse,

    /// <summary>Found and proven, but under the target set now: the button searches again.</summary>
    UnderTarget,

    /// <summary>The driver doesn't let Coreloom change what this preset needs.</summary>
    Unavailable,
}

/// <summary>
/// One of the four presets (since 2.1.0). Each aims for the same score target in its own way (<see cref="TuningGoals"/>);
/// before it's found the tile shows what it will look for, after that what it found on this card: the score with the
/// card hot, the power under full load, and the settings.
/// </summary>
public sealed class TuningGoalViewModel : ObservableObject
{
    private readonly TuningViewModel _owner;

    internal TuningGoalViewModel(TuningGoalInfo info, TuningViewModel owner)
    {
        Info = info;
        _owner = owner;
        ActionCommand = new AsyncRelayCommand(() => State is TuningGoalState.Ready ? owner.ApplyGoalAsync(this) : owner.FindAsync(this), () => CanAct);
        ApplyCommand = new AsyncRelayCommand(() => owner.ApplyGoalAsync(this), () => !owner.IsBusy && Found is not null);
        FindCommand = new AsyncRelayCommand(() => owner.FindAsync(this), () => CanFind);
    }

    public TuningGoalInfo Info { get; }

    public TuningGoal Goal => Info.Goal;

    public string Id => Info.Id;

    public string Name => Info.Name;

    public string Promise => Info.Promise;

    public string IconKey => Goal switch
    {
        TuningGoal.Quiet => "Icon.Fan",
        TuningGoal.Efficient => "Icon.Power",
        TuningGoal.Balanced => "Icon.Gauge",
        _ => "Icon.Rocket",
    };

    internal FoundTuning? Found => _owner.FoundFor(Goal);

    private TuningGoalPlan Plan => _owner.PlanFor(Goal);

    private string? Blocked => TuningGoals.Unavailable(Goal, _owner.Limits);

    public TuningGoalState State
    {
        get
        {
            if (_owner.RunningGoal == Goal)
            {
                return TuningGoalState.Finding;
            }

            if (Found is { } found)
            {
                return _owner.IsOnTheCard(this) ? TuningGoalState.InUse
                    : found.Reaches(_owner.TargetScore) || found.SteppedBack ? TuningGoalState.Ready
                    : Blocked is null ? TuningGoalState.UnderTarget : TuningGoalState.Ready;
            }

            return Blocked is null ? TuningGoalState.NotFound : TuningGoalState.Unavailable;
        }
    }

    public bool IsFinding => State == TuningGoalState.Finding;

    public bool IsInUse => State == TuningGoalState.InUse;

    public bool IsFound => Found is not null;

    /// <summary>Found, but the score is under the target set now.</summary>
    public bool IsUnderTarget => Found is { SteppedBack: false } f && !f.Reaches(_owner.TargetScore);

    /// <summary>Its settings passed the long test here (whatever the target is now).</summary>
    public bool IsProven => State is TuningGoalState.Ready or TuningGoalState.UnderTarget;

    public string StatusText => State switch
    {
        TuningGoalState.Finding => "Finding",
        TuningGoalState.InUse => Found!.SteppedBack ? "In use, stepped back" : IsUnderTarget ? "In use, under target" : "In use",
        TuningGoalState.Ready => Found!.SteppedBack ? "Stepped back" : "Proven",
        TuningGoalState.UnderTarget => "Under your target",
        TuningGoalState.Unavailable => "Not on this card",
        _ => "Not found yet",
    };

    // ---- The two numbers -----------------------------------------------------------------------------------------

    /// <summary>The score found with the card hot; before that, the target.</summary>
    public string ScoreText => Found is { Score: > 0 } f ? ScoreSearch.Number(f.Score)
        : _owner.TargetScore > 0 ? ScoreSearch.Number(_owner.TargetScore) : "No target";

    public string ScoreLabel => Found is { Score: > 0 } ? "Score" : "Aims for";

    public string ScoreCaption
    {
        get
        {
            if (Found is not { Score: > 0 } f)
            {
                return _owner.TargetScore <= 0 ? "set one above" : Goal == TuningGoal.Performance ? "or more" : "your score target";
            }

            double stock = f.StockScore > 0 ? f.StockScore : _owner.StockScore ?? 0;
            if (stock <= 0)
            {
                return $"{f.Minutes}-minute test";
            }

            double gain = (f.Score / stock) - 1;
            return Math.Abs(gain) < 0.001 ? "same as stock" : $"{Signed(gain * 100)} % on stock";
        }
    }

    /// <summary>The score on the banner dial's scale, and the target's place on it, for the meter under the number.</summary>
    public double ScoreFraction => Found is { Score: > 0 } f && _owner.Place(f.Score) is double at && double.IsFinite(at) ? at : 0;

    public double ScoreMark => _owner.TargetScore > 0 ? _owner.Place(_owner.TargetScore) : double.NaN;

    /// <summary>The average power in the long test; without a reading, the limit the card's firmware keeps it under.</summary>
    public string PowerText
    {
        get
        {
            if (Found is { Watts: > 0 } f)
            {
                return $"{Whole(f.Watts)} W";
            }

            if (Limit(Found?.Tune.PowerPercent ?? Plan.PowerCeiling) is not { } most)
            {
                return "—";
            }

            return Found is null && Plan.PowerStart < Plan.PowerCeiling && Info.IsUndervolt
                ? $"{Whole(Limit(Plan.PowerStart)!.Value)}–{Whole(most)} W"
                : $"{Whole(most)} W";
        }
    }

    public string PowerLabel => Found is { Watts: > 0 } ? "Power, full load" : "Power limit";

    public string PowerCaption
    {
        get
        {
            if (Found is { Watts: > 0, StockWatts: > 0 } f)
            {
                double less = f.StockWatts - f.Watts;
                return Math.Abs(less) < 5 ? "same as stock" : $"{(less > 0 ? "−" : "+")}{Whole(Math.Abs(less))} W on stock";
            }

            if (Limit(100) is not { } own)
            {
                return "not reported";
            }

            double percent = Found?.Tune.PowerPercent ?? Plan.PowerCeiling;
            return percent == 100 ? "your card's own" : $"of your card's {Whole(own)} W";
        }
    }

    /// <summary>0…1 of the card's highest power limit, for the bar under the power.</summary>
    public double PowerFraction
    {
        get
        {
            double most = Math.Max(100, _owner.Limits.PowerMaxPercent);
            double percent = Found is { Watts: > 0 } f && _owner.Limits.DefaultPowerWatts > 0
                ? f.Watts / _owner.Limits.DefaultPowerWatts * 100
                : Found?.Tune.PowerPercent ?? Plan.PowerCeiling;
            return Math.Clamp(percent / most, 0, 1);
        }
    }

    private double? Limit(double percent) => _owner.Limits.DefaultPowerWatts > 0 ? _owner.Limits.DefaultPowerWatts * percent / 100 : null;

    // ---- The settings --------------------------------------------------------------------------------------------

    public string CoreText => Found is { } f ? Offset(f.Tune.CoreOffsetMHz) : UpTo(Plan.CoreCeiling);

    public string MemoryText => Found is { } f ? Offset(f.Tune.MemoryOffsetMHz) : UpTo(Plan.MemoryCeiling);

    public string LimitText => Found is { } f ? $"{f.Tune.PowerPercent} %"
        : Plan.PowerStart < Plan.PowerCeiling && Info.IsUndervolt ? $"{Plan.PowerStart}–{Plan.PowerCeiling} %" : $"{Plan.PowerStart} %";

    public string CapText => Found is { } f
        ? f.Tune.MaxClockMHz > 0 ? $"{f.Tune.MaxClockMHz.ToString("N0", CultureInfo.InvariantCulture)} MHz" : "None"
        : Plan.CapsClock ? "Your card's peak" : "None";

    // ---- What can be done ------------------------------------------------------------------------------------------

    private bool CanFind => !_owner.IsBusy && _owner.IsAvailable && Blocked is null && (_owner.TargetScore > 0 || Goal == TuningGoal.Performance);

    private bool CanAct => State switch
    {
        TuningGoalState.Ready => !_owner.IsBusy,
        TuningGoalState.NotFound or TuningGoalState.UnderTarget => CanFind,
        _ => false,
    };

    public string ActionText => State switch
    {
        TuningGoalState.Finding => "Finding settings",
        TuningGoalState.InUse => "In use",
        TuningGoalState.Ready => "Apply",
        TuningGoalState.UnderTarget => "Find again",
        TuningGoalState.Unavailable => "Not on this card",
        _ => "Find settings",
    };

    public string ActionHint => State switch
    {
        TuningGoalState.Unavailable => Blocked ?? "",
        TuningGoalState.InUse => "These settings are on your card now.",
        TuningGoalState.Ready => "Puts these proven settings on your card at once.",
        TuningGoalState.Finding => "Stop it at the top of this section.",
        _ when _owner.TargetScore <= 0 && Goal != TuningGoal.Performance => "Set a score target first.",
        _ => $"Takes about {_owner.FindMinutes(Goal)} minutes: a warm-up, short checks of each step, then the {_owner.TestMinutes}-minute stability test. Play nothing while it runs.",
    };

    /// <summary>The small button beside Apply: search again (a new driver, a cooler card, a new target).</summary>
    public bool CanFindAgain => Found is not null && Blocked is null && State is TuningGoalState.Ready or TuningGoalState.InUse;

    /// <summary>Under the target set now, the small button puts the settings found before on the card all the same.</summary>
    public bool CanApplyAnyway => State is TuningGoalState.UnderTarget;

    public string FindAgainHint => $"Find it again (about {_owner.FindMinutes(Goal)} minutes)";

    public IAsyncRelayCommand ActionCommand { get; }

    public IAsyncRelayCommand ApplyCommand { get; }

    public IAsyncRelayCommand FindCommand { get; }

    /// <summary>Everything about the tile may have changed (a search ended, another target, another tuning).</summary>
    internal void Changed()
    {
        OnPropertyChanged(string.Empty);
        NotifyCommands();
    }

    internal void NotifyCommands()
    {
        ActionCommand.NotifyCanExecuteChanged();
        ApplyCommand.NotifyCanExecuteChanged();
        FindCommand.NotifyCanExecuteChanged();
    }

    private static string Offset(int mhz) => mhz == 0 ? "Stock" : $"{GpuTune.Signed(mhz)} MHz";

    private static string UpTo(int mhz) => mhz <= 0 ? "Stock" : $"Up to {GpuTune.Signed(mhz)}";

    private static string Whole(double value) => Math.Round(value).ToString("N0", CultureInfo.InvariantCulture);

    internal static string Signed(double value) => (value >= 0 ? "+" : "−") + Math.Abs(value).ToString("0.0", CultureInfo.InvariantCulture);
}
