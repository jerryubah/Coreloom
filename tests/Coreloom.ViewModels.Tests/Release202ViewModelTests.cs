using Coreloom.Core.Gaming;
using Coreloom.Core.Settings;
using Coreloom.Core.Tuning;
using Coreloom.ViewModels.Infrastructure;
using Coreloom.ViewModels.Pages;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Tests;

/// <summary>2.0.2: the four presets that each reach the score target, the section's banner, and the ten boosts.</summary>
public class Release202ViewModelTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 30, 16, 0, 0, TimeSpan.Zero);
    private const string Card5090 = "NVIDIA GeForce RTX 5090";

    private static (TuningViewModel Tuning, SimulatedCard Card, SettingsService Settings) Create(Action<SimulatedCard>? setup = null, Action<TuningSettings>? saved = null, SettingsService? settings = null, double? latest = null)
    {
        TuningViewModel.CrashSettle = TimeSpan.Zero;
        TuningViewModel.StartRetry = TimeSpan.Zero;
        settings ??= Fixture.Create().Settings;
        saved?.Invoke(settings.Current.Tuning);
        var card = new SimulatedCard { PowerLoss = 0.2, Base = 380_000 };
        setup?.Invoke(card);
        var tuning = new TuningViewModel(settings, card, isMac: false, () => Start, _ => latest);
        tuning.Refresh();
        return (tuning, card, settings);
    }

    private static TuningGoalViewModel Goal(TuningViewModel tuning, TuningGoal goal) => tuning.Goals.First(g => g.Goal == goal);

    private static ProvenTuning Proven(GpuTune tune, params double[] scores) => new() { Tune = tune, Card = Card5090, At = Start.AddDays(-1), Minutes = 30, Scores = [.. scores], Target = 400_000 };

    [Fact]
    public void BeforeAnythingIsFound_EachPresetSaysWhatItAimsFor_AndHowFarItGoes()
    {
        var (tuning, _, settings) = Create();
        Assert.Equal(["Quiet undervolt", "Efficient undervolt", "Balanced overclock", "Performance overclock"], tuning.Goals.Select(g => g.Name));
        var quiet = Goal(tuning, TuningGoal.Quiet);
        Assert.Equal("No target", quiet.ScoreText);
        Assert.False(quiet.ActionCommand.CanExecute(null));
        Assert.Equal("Set a score target first.", quiet.ActionHint);
        Assert.True(Goal(tuning, TuningGoal.Performance).ActionCommand.CanExecute(null)); // the most the card holds needs no target

        tuning.TargetText = "400,000";
        tuning.TestMinutes = 30;
        Assert.Equal(TuningGoalState.NotFound, quiet.State);
        Assert.Equal(("Aims for", "400,000", "your score target"), (quiet.ScoreLabel, quiet.ScoreText, quiet.ScoreCaption));
        Assert.Equal(("Power limit", "540 W", "at most"), (quiet.PowerLabel, quiet.PowerText, quiet.PowerCaption));
        Assert.Equal(("Up to +210", "Up to +2,000", "70–90 %", "Your card's peak"), (quiet.CoreText, quiet.MemoryText, quiet.LimitText, quiet.CapText));
        var balanced = Goal(tuning, TuningGoal.Balanced);
        Assert.Equal(("600 W", "your card's own", "100 %", "None"), (balanced.PowerText, balanced.PowerCaption, balanced.LimitText, balanced.CapText));
        Assert.Equal("Find settings", quiet.ActionText);
        Assert.Contains("about 50 minutes", quiet.ActionHint);
        Assert.Contains("30-minute stability test", quiet.ActionHint);
        Assert.True(quiet.ActionCommand.CanExecute(null));
        Assert.Equal("Your card runs at stock", tuning.HeroTitle);
        settings.Dispose();
    }

    [Fact]
    public async Task AnUndervolt_IsFoundAtTheTarget_OnLessPower_AndAppliedAgainAtOnce()
    {
        var (tuning, card, settings) = Create();
        tuning.TargetText = "400,000";
        var quiet = Goal(tuning, TuningGoal.Quiet);
        await quiet.ActionCommand.ExecuteAsync(null);

        var found = settings.Current.Tuning.FoundFor(TuningGoal.Quiet, Card5090)!;
        Assert.True(found.Tune.IsUndervolt && found.Tune.PowerPercent < 100, found.Tune.Describe());
        Assert.True(found.Score >= 400_000);
        Assert.Equal(found.Tune, card.Applied);
        Assert.Equal(TuningGoalState.InUse, quiet.State);
        Assert.Equal("Quiet undervolt", tuning.AppliedName);
        Assert.Equal("Score", quiet.ScoreLabel);
        Assert.EndsWith("% on stock", quiet.ScoreCaption);
        Assert.Equal("Power, full load", quiet.PowerLabel);
        Assert.Matches(@"^−\d+ W on stock$", quiet.PowerCaption);
        Assert.Equal(found.Watts / 600, quiet.PowerFraction, 3);
        Assert.Matches(@"^\d+\.\d % faster than stock, on \d+ W less$", tuning.HeroTitle);
        Assert.Contains("Quiet undervolt is found, proven and on your card", tuning.Message);
        Assert.StartsWith("Quiet undervolt proven: ", settings.Current.Tuning.History[0].Text);
        Assert.False(quiet.ActionCommand.CanExecute(null));
        Assert.True(quiet.CanFindAgain && quiet.FindCommand.CanExecute(null));

        // The next one searches on its own, and going back to this one takes no test.
        await Goal(tuning, TuningGoal.Balanced).ActionCommand.ExecuteAsync(null);
        Assert.Equal(TuningGoalState.InUse, Goal(tuning, TuningGoal.Balanced).State);
        Assert.Equal(TuningGoalState.Ready, quiet.State);
        Assert.Equal("Apply", quiet.ActionText);
        int tests = card.Tests.Count;
        await quiet.ActionCommand.ExecuteAsync(null);
        Assert.Equal(tests, card.Tests.Count);
        Assert.Equal(found.Tune, card.Applied);
        Assert.True(tuning.IsProven);
        Assert.Null(tuning.Message); // the banner and the tile show it
        Assert.Equal("Quiet undervolt", tuning.AppliedName);
        Assert.Equal("Balanced overclock proven", tuning.LatestEvent!.Brief);

        // A restart brings it back.
        tuning.OnExit();
        var (again, card2, _) = Create(settings: settings);
        await again.InitializeAsync();
        Assert.Equal(found.Tune, card2.Applied);
        Assert.Equal(TuningGoalState.InUse, Goal(again, TuningGoal.Quiet).State);
        settings.Dispose();
    }

    [Fact]
    public async Task AHigherTarget_MeansFindingAgain_AndALowerOneDoesnt()
    {
        var (tuning, _, settings) = Create();
        tuning.TargetText = "385,000";
        var balanced = Goal(tuning, TuningGoal.Balanced);
        await balanced.ActionCommand.ExecuteAsync(null);
        await tuning.ResetCommand.ExecuteAsync(null);
        Assert.Equal(TuningGoalState.Ready, balanced.State);
        tuning.TargetText = "380,000";
        Assert.Equal(TuningGoalState.Ready, balanced.State);
        tuning.TargetText = "400,000";
        Assert.Equal(TuningGoalState.UnderTarget, balanced.State);
        Assert.Equal("Find again", balanced.ActionText);
        await balanced.ActionCommand.ExecuteAsync(null);
        Assert.Equal(TuningGoalState.InUse, balanced.State);
        Assert.True(settings.Current.Tuning.FoundFor(TuningGoal.Balanced, Card5090)!.Score >= 400_000);
        Assert.Single(settings.Current.Tuning.Found);
        settings.Dispose();
    }

    [Fact]
    public async Task ThePresetThatWasInUse_IsShownAsProven_WhileAnotherIsTested()
    {
        var (tuning, card, settings) = Create();
        tuning.TargetText = "400,000";
        var balanced = Goal(tuning, TuningGoal.Balanced);
        await balanced.ActionCommand.ExecuteAsync(null);
        Assert.True(balanced.IsInUse);

        // What the page shows is what the preset was when it last said it had changed.
        var shown = balanced.State;
        balanced.PropertyChanged += (_, _) => shown = balanced.State;
        var hold = new TaskCompletionSource();
        card.HoldLongTests = hold;
        var running = Goal(tuning, TuningGoal.Quiet).ActionCommand.ExecuteAsync(null);
        for (int i = 0; i < 200 && !tuning.RunStep.StartsWith("Stability test", StringComparison.Ordinal); i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(TuningGoalState.Ready, shown);
        hold.SetResult();
        await running;
        Assert.Equal(TuningGoalState.Ready, shown);
        Assert.True(Goal(tuning, TuningGoal.Quiet).IsInUse);
        settings.Dispose();
    }

    [Fact]
    public async Task WhileAPresetIsBeingFound_TheBannerFollowsIt_AndTheOthersWait()
    {
        var hold = new TaskCompletionSource();
        var (tuning, card, settings) = Create(c => c.HoldLongTests = hold);
        tuning.TargetText = "400,000";
        var efficient = Goal(tuning, TuningGoal.Efficient);
        var running = efficient.ActionCommand.ExecuteAsync(null);
        for (int i = 0; i < 200 && !tuning.RunStep.StartsWith("Stability test", StringComparison.Ordinal); i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(TuningGoalState.Finding, efficient.State);
        Assert.Equal("Finding your efficient undervolt for 400,000", tuning.HeroTitle);
        Assert.Equal(tuning.RunStep, tuning.HeroDetail);
        Assert.Equal(tuning.RunProgress, tuning.DialValue);
        Assert.EndsWith(" %", tuning.DialText);
        Assert.True(double.IsNaN(tuning.DialTarget));
        Assert.Equal(3, tuning.LatestSteps.Count);
        Assert.Contains(tuning.RunLog, line => line.EndsWith(" W", StringComparison.Ordinal));
        Assert.All(tuning.Goals, g => Assert.False(g.ActionCommand.CanExecute(null)));
        tuning.StopCommand.Execute(null);
        await running;
        Assert.True(card.Applied.IsStock);
        Assert.Equal(TuningGoalState.NotFound, efficient.State);
        Assert.Empty(settings.Current.Tuning.Found);
        Assert.Equal("Stopped. Coreloom put back stock.", tuning.Message); // said in the banner, where the search was
        settings.Dispose();
    }

    [Fact]
    public async Task WhatIsAlreadyProven_IsReadyInItsPreset()
    {
        var memory = new GpuTune { MemoryOffsetMHz = 750 };
        var most = new GpuTune { CoreOffsetMHz = 300, MemoryOffsetMHz = 2000 };
        var settings = Fixture.Create().Settings;
        settings.Current.Tuning = SettingsStore.Deserialize(SettingsStore.Serialize(new AppSettings
        {
            Tuning = new TuningSettings
            {
                Revision = 2, TargetScore = 400_000, TestMinutes = 30, Card = Card5090, Applied = memory, AppliedName = "Score target", GameMinutes = 338,
                LastSearch = new ScoreSearchState { Phase = ScoreSearchPhase.Done, Target = 400_000, BaseScore = 372_501, Testing = memory, End = ScoreSearchEnd.Proven },
                Proven = [Proven(memory, 404_100, 403_476, 405_759), Proven(most, 418_000, 417_500, 418_200) with { Target = 0 }],
            },
        })).Tuning;
        var (tuning, card, _) = Create(settings: settings);
        card.Applied = memory;
        tuning.Refresh();

        var balanced = Goal(tuning, TuningGoal.Balanced);
        Assert.Equal(TuningGoalState.InUse, balanced.State);
        Assert.Equal(("403,476", "+8.3 % on stock"), (balanced.ScoreText, balanced.ScoreCaption));
        Assert.Equal(("Power limit", "600 W", "your card's own"), (balanced.PowerLabel, balanced.PowerText, balanced.PowerCaption)); // not measured: the limit is what's certain
        Assert.Equal(("Stock", "+750 MHz", "100 %", "None"), (balanced.CoreText, balanced.MemoryText, balanced.LimitText, balanced.CapText));
        Assert.Equal("8.3 % faster than stock", tuning.HeroTitle);
        Assert.Equal("Passed a 30-minute stability test on Dec 29, then scored 403,476–405,759 with the card hot. 5 h 38 min of games since, no card faults.", tuning.HeroDetail);
        Assert.Equal(("403,476", "proven score"), (tuning.DialText, tuning.DialCaption));
        Assert.True(tuning.DialStock < tuning.DialTarget && tuning.DialTarget < tuning.DialValue, $"{tuning.DialStock} {tuning.DialTarget} {tuning.DialValue}");
        Assert.Equal(("330k", "440k"), (tuning.DialStart, tuning.DialEnd)); // up to a little over the best preset
        var performance = Goal(tuning, TuningGoal.Performance);
        Assert.Equal(TuningGoalState.Ready, performance.State);
        Assert.Equal("417,500", performance.ScoreText);

        // The undervolts start from the memory this card has proven.
        await Goal(tuning, TuningGoal.Quiet).ActionCommand.ExecuteAsync(null);
        Assert.Equal(new GpuTune { MemoryOffsetMHz = 2000, PowerPercent = 70, MaxClockMHz = 2850 }, card.Tests[1].Tune);
        Assert.Equal(TuningGoalState.InUse, Goal(tuning, TuningGoal.Quiet).State);
        settings.Dispose();
    }

    [Fact]
    public async Task AStepBack_GoesIntoThePreset_AndOutAgainWhenUndone()
    {
        var (tuning, card, settings) = Create();
        tuning.TargetText = "400,000";
        var balanced = Goal(tuning, TuningGoal.Balanced);
        await balanced.ActionCommand.ExecuteAsync(null);
        var found = settings.Current.Tuning.FoundFor(TuningGoal.Balanced, Card5090)!;
        card.Raise(new FaultEvent { Source = FaultSource.DriverReset, At = Start.AddHours(1), Program = "SOTTR.exe", Origin = "Display 4101" });

        var after = settings.Current.Tuning.FoundFor(TuningGoal.Balanced, Card5090)!;
        Assert.Equal(found.Tune.CoreOffsetMHz - 15, after.Tune.CoreOffsetMHz);
        Assert.Equal(card.Applied, after.Tune);
        Assert.Equal("In use, stepped back", balanced.StatusText);
        await tuning.ResetCommand.ExecuteAsync(null);
        Assert.Equal((TuningGoalState.Ready, "Stepped back"), (balanced.State, balanced.StatusText)); // not offered for a new search: it's the safer one
        await balanced.ActionCommand.ExecuteAsync(null);
        Assert.Equal(after.Tune, card.Applied);

        tuning.History.First(e => e.CanUndo).UndoCommand!.Execute(null);
        Assert.Equal(found.Tune, card.Applied);
        Assert.Equal(found, settings.Current.Tuning.FoundFor(TuningGoal.Balanced, Card5090));
        settings.Dispose();
    }

    [Fact]
    public async Task ACardThatReachesTheTargetByItself_IsLeftAtStock()
    {
        var (tuning, card, settings) = Create(c => c.Base = 410_000);
        tuning.TargetText = "400,000";
        var balanced = Goal(tuning, TuningGoal.Balanced);
        await balanced.ActionCommand.ExecuteAsync(null);
        Assert.True(card.Applied.IsStock);
        Assert.Equal(TuningGoalState.InUse, balanced.State);
        Assert.Equal(("410,000", "same as stock"), (balanced.ScoreText, balanced.ScoreCaption));
        Assert.Contains("needs no overclock", tuning.Message);
        settings.Dispose();
    }

    [Fact]
    public void ACardWithAFixedPowerLimit_HasNoUndervoltPresets_ButTheAutomaticOne()
    {
        var (tuning, _, settings) = Create(c => c.Limits = c.Limits with { CanSetPower = false });
        tuning.TargetText = "400,000";
        var quiet = Goal(tuning, TuningGoal.Quiet);
        Assert.Equal(TuningGoalState.Unavailable, quiet.State);
        Assert.Equal("Not on this card", quiet.StatusText);
        Assert.Contains("power limit", quiet.ActionHint);
        Assert.False(quiet.ActionCommand.CanExecute(null));
        Assert.True(tuning.ShowAutomaticUndervolt);
        Assert.True(Goal(tuning, TuningGoal.Balanced).ActionCommand.CanExecute(null));
        settings.Dispose();
    }

    [Fact]
    public void TheTenBoosts_EachHaveOneLine_AndNoPowerBoosts()
    {
        var (monitor, settings, _) = Fixture.Create();
        var context = new PageContext { Monitor = monitor, Settings = settings, Timeline = new TimelineViewModel(monitor.Engine.History), Tools = new ToolServices { Gaming = new FakeGaming() } };
        var page = new GamingViewModel(context);
        page.RefreshCommand.Execute(null);
        Assert.Equal(10, page.Boosts.Count);
        Assert.DoesNotContain(page.Boosts, b => b.Tweak is GamingTweak.UltimatePower or GamingTweak.MaxGpuPerformance);
        Assert.All(page.Boosts, b =>
        {
            Assert.False(string.IsNullOrEmpty(b.Line), b.Title);
            Assert.InRange(b.Description.Length, 53, 66); // two lines on every card at the usual sizes, so none is emptier than the next
            Assert.InRange(b.Title.Length, 9, 31);
            Assert.True(b.HasTag, b.Title);
            Assert.StartsWith(b.Description, b.Explanation);
        });
        Assert.All(page.Boosts.Where(b => b.IsSupported), b => Assert.InRange(b.Line!.Length, 10, 33)); // more is cut off in a 1,440-pixel window
        Assert.True(settings.Current.Gaming.PowerBoostsRetired); // the one-time restore is remembered
        settings.Dispose();
    }
}
