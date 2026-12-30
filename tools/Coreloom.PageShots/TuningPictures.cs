using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Coreloom.App.Themes;
using Coreloom.App.Views;
using Coreloom.Core.Settings;
using Coreloom.Core.Tuning;
using Coreloom.ViewModels.Pages;

namespace Coreloom.PageShots;

/// <summary>
/// 2.0.2: the Gaming page in the whole window on a sample RTX 5090: the ten boosts, and Overclocking &amp; Undervolting as
/// it is after 2.0.1 (one overclock proven), with nothing found yet, during a search, with all four presets found, with
/// the target raised, and its activity log; at a large, a usual and a small window. The texts are in tuning-check.txt.
/// </summary>
internal static class TuningPictures
{
    private const string Card = "NVIDIA GeForce RTX 5090";
    private static readonly GpuTune Memory750 = new() { MemoryOffsetMHz = 750 };

    public static async Task RunAsync(string output)
    {
        TuningViewModel.CrashSettle = TimeSpan.Zero; // judge a crash at once (the app waits 15 s for a driver reset logged with it)
        List<string> check = [];
        await DrawAsync(output, "", 1709, 1166, full: true, check);
        await DrawAsync(output, "-usual", 1440, 960, full: false, check);
        await DrawAsync(output, "-small", 1080, 860, full: false, check);
        File.WriteAllLines(Path.Combine(output, "tuning-check.txt"), check);
    }

    private static async Task DrawAsync(string output, string suffix, double width, double height, bool full, List<string> check)
    {
        var data = new SampleData(sampleClock: true);
        for (int i = 0; i < 120; i++)
        {
            data.Poll();
        }

        var shell = SampleSettings.Shell(data, new SampleReleases(), "2.0.2");
        var window = new MainWindow(shell)
        {
            Width = width,
            Height = height,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -4000,
            Top = 0,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        window.Show();
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        root.Width = width;
        root.Height = height;
        var canvas = new Canvas();
        canvas.Children.Add(root);
        window.Content = canvas;
        window.IsCompactSidebar = false;
        shell.DismissBannerCommand.Execute(null);
        ThemeService.Instance?.Apply(new AppearanceSettings { Theme = ThemePreference.Dark, ReducedMotion = true });

        async Task Settle(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.OnFrame(data.Poll());
                await Task.Delay(100);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
        }

        async Task ScrollTo(string? heading)
        {
            if (Program.Descendants(root).OfType<GamingPage>().FirstOrDefault() is { } page
                && Program.Descendants(page).OfType<ScrollViewer>().FirstOrDefault() is { } scroller
                && scroller.Content is UIElement scrolled)
            {
                double top = heading is not null && Program.Descendants(page).OfType<TextBlock>().FirstOrDefault(b => b.Text == heading && b.IsVisible) is { } title
                    ? Math.Max(0, title.TranslatePoint(new Point(0, 0), scrolled).Y - 18)
                    : 0;
                scroller.ScrollToVerticalOffset(top);
                await Settle(5);
            }
        }

        async Task Shoot(string name, string? heading = "Overclocking & Undervolting")
        {
            await Settle(6);
            await ScrollTo(heading);
            Program.Save(root, Path.Combine(output, $"{name}{suffix}.png"));
        }

        var tuning = shell.Gaming.Tuning;
        TuningGoalViewModel Goal(TuningGoal goal) => tuning.Goals.First(g => g.Goal == goal);
        void Describe(string state)
        {
            check.AddRange(["", state + suffix, tuning.HeroTitle, tuning.HeroDetail, tuning.Message ?? "", tuning.TargetHint, $"dial {tuning.DialText} ({tuning.DialCaption}) {tuning.DialValue:0.00} target {tuning.DialTarget:0.00} stock {tuning.DialStock:0.00}"]);
            check.AddRange(tuning.Goals.Select(g => $"{g.Name}: {g.StatusText} | {g.ScoreLabel} {g.ScoreText} {g.ScoreCaption} | {g.PowerLabel} {g.PowerText} {g.PowerCaption} | {g.CoreText}, {g.MemoryText}, {g.LimitText}, {g.CapText} | {g.ActionText}"));
        }

        shell.Navigate(shell.Gaming);
        window.NavList.SelectedItem = shell.Gaming;
        await Settle(16);
        await Shoot("windows-gaming-top", null); // the whole run has a windows-gaming.png of its own, for the website
        await Shoot("windows-boosts", "Performance boosts");
        check.AddRange(["", "BOOSTS" + suffix, .. shell.Gaming.Boosts.Select(b => $"{b.Title}: {b.StatusText} | {b.Description} | {b.Line}")]);

        // Nothing found yet.
        tuning.Refresh();
        tuning.TargetText = "400,000";
        tuning.TestMinutes = 30;
        if (full)
        {
            Describe("NOTHING FOUND");
            await Shoot("windows-tuning-new");
        }

        // As it looks after 2.0.1: the score target proven with +750 MHz memory, five and a half hours of games since.
        var proven = DateTimeOffset.Now.AddDays(-1);
        data.Settings.Update("Tuning", s =>
        {
            s.Tuning.Applied = Memory750;
            s.Tuning.AppliedName = TuningGoals.Balanced.Name;
            s.Tuning.Card = Card;
            s.Tuning.GameMinutes = 338;
            s.Tuning.LastSearch = new ScoreSearchState { Phase = ScoreSearchPhase.Done, Target = 400_000, BaseScore = 372_501, Testing = Memory750, LastGood = Memory750, End = ScoreSearchEnd.Proven };
            var proof = new ProvenTuning { Tune = Memory750, Card = Card, At = proven, Minutes = 30, Scores = [404_102, 403_476, 405_759], Target = 400_000 };
            s.Tuning.AddProof(proof);
            s.Tuning.KeepFound(FoundTuning.From(TuningGoal.Balanced, proof, 400_000));
            s.Tuning.AddEvent(proven, "Balanced overclock proven: 30 minutes of load with every answer checked, then 403,476–405,759 with the card hot, all above 400,000.", TuningEventKind.Proven);
        });
        await data.Tuning.ApplyAsync(Memory750);
        tuning.Reload();
        tuning.Refresh();
        Describe("AFTER 2.0.1");
        await Shoot("windows-tuning");

        // The quiet undervolt in its long test.
        data.Tuning.HoldLongTests = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var search = Goal(TuningGoal.Quiet).ActionCommand.ExecuteAsync(null);
        for (int i = 0; i < 500 && !tuning.RunStep.StartsWith("Stability test", StringComparison.Ordinal); i++)
        {
            await Task.Delay(20);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        Describe("FINDING");
        check.AddRange(tuning.RunLog);
        await Shoot("windows-tuning-running");
        data.Tuning.HoldLongTests.SetResult();
        await search;
        data.Tuning.HoldLongTests = null;

        // All four found, the quiet one in use.
        await Goal(TuningGoal.Efficient).ActionCommand.ExecuteAsync(null);
        await Goal(TuningGoal.Balanced).FindCommand.ExecuteAsync(null);
        await Goal(TuningGoal.Performance).ActionCommand.ExecuteAsync(null);
        await Goal(TuningGoal.Quiet).ActionCommand.ExecuteAsync(null);
        data.Settings.Update("Tuning", s => s.Tuning.GameMinutes = 196);
        tuning.Refresh();
        Describe("ALL FOUND");
        await Shoot("windows-tuning-found");
        if (full)
        {
            tuning.IsActivityLogOpen = true;
            await Shoot("windows-tuning-log");
            tuning.IsActivityLogOpen = false;
            tuning.TargetText = "410,000";
            Describe("TARGET RAISED");
            await Shoot("windows-tuning-raised");
            tuning.TargetText = "400,000";

            // The user's own preset beside them, applied and not proven yet, in the light theme.
            data.Settings.Update("Tuning", s => s.Tuning.CustomPresets.Add(new CustomTuningPreset { Name = "Forum undervolt", Tune = new GpuTune { CoreOffsetMHz = 225, MaxClockMHz = 2700, MemoryOffsetMHz = 1000 } }));
            tuning.Reload();
            await tuning.CustomPresets[0].ApplyCommand.ExecuteAsync(null);
            Describe("OWN PRESET");
            ThemeService.Instance?.Apply(new AppearanceSettings { Theme = ThemePreference.Light, ReducedMotion = true });
            await Shoot("windows-tuning-light");
            await Shoot("windows-boosts-light", "Performance boosts");
            ThemeService.Instance?.Apply(new AppearanceSettings { Theme = ThemePreference.Dark, ReducedMotion = true });
        }

        window.AllowClose = true;
        window.Close();
    }
}
