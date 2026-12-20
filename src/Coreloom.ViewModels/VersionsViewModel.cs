using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coreloom.Core;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Updates;
using Coreloom.ViewModels.Infrastructure;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels;

/// <summary>
/// Settings › Updates › Other versions (since 1.9.9): every published version from 1.6.0 this copy can install, newest
/// first, and installing one of them, older ones included. The chosen version's package is downloaded and checked
/// against its release's SHA-256 checksums like an update, then installed the same way (the installer, the portable
/// copy's own swap, or the Mac app swapped after Coreloom quits). Going back skips the newest version, so automatic
/// updates don't reinstall it (see <see cref="VersionChoices"/>).
/// </summary>
public sealed class VersionsViewModel : ObservableObject
{
    private readonly UpdatesViewModel _updates;
    private readonly AppVersionInfo _app;
    private readonly SettingsService _settings;
    private readonly IUpdateInstaller _installer;
    private readonly IShellService _shell;
    private readonly HttpClient _http;
    private readonly PendingUpdateStore _store;
    private IReadOnlyList<ReleaseInfo> _installable = [];
    private VersionRowViewModel? _chosen;
    private CancellationTokenSource? _downloadCts;
    private bool _isLoading;
    private bool _isDownloading;
    private bool _isInstalling;
    private double _progress;
    private string? _progressText;
    private string? _problem;
    private DateTime? _loadedUtc;

    internal VersionsViewModel(UpdatesViewModel updates, AppVersionInfo app, SettingsService settings, IUpdateInstaller installer, IShellService shell, HttpClient http, PendingUpdateStore store)
    {
        _updates = updates;
        _app = app;
        _settings = settings;
        _installer = installer;
        _shell = shell;
        _http = http;
        _store = store;
        ShowCommand = new AsyncRelayCommand(LoadAsync, () => !_isLoading && !IsBusy && _updates.IsConfigured);
        ConfirmCommand = new AsyncRelayCommand(InstallChosenAsync, () => _chosen is not null && !IsBusy && !_updates.IsBusy);
        CancelCommand = new RelayCommand(Cancel, () => _chosen is not null || _isDownloading);
    }

    /// <summary>Reads the releases (tests replace GitHub with a list).</summary>
    internal Func<CancellationToken, Task<IReadOnlyList<ReleaseInfo>>>? FetchReleases { get; set; }

    /// <summary>The versions, newest first (empty until <see cref="ShowCommand"/> has loaded them).</summary>
    public ObservableCollection<VersionRowViewModel> Rows { get; } = [];

    /// <summary>"Show versions", then "Refresh" once the list is there.</summary>
    public IAsyncRelayCommand ShowCommand { get; }

    /// <summary>Installs the version waiting for confirmation.</summary>
    public IAsyncRelayCommand ConfirmCommand { get; }

    /// <summary>Leaves the confirmation, or stops the download.</summary>
    public IRelayCommand CancelCommand { get; }

    public bool CanInstall => _installer.CanInstallUpdates;

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetProperty(ref _isLoading, value))
            {
                RaiseState();
            }
        }
    }

    public bool IsLoaded => _loadedUtc is not null;

    public bool HasRows => Rows.Count > 0;

    /// <summary>How many versions show before "Show all".</summary>
    public const int ShortList = 6;

    private bool _showAll;

    /// <summary>The versions shown: the newest <see cref="ShortList"/>, or all of them (and always the chosen one).</summary>
    public IReadOnlyList<VersionRowViewModel> VisibleRows => _showAll || Rows.Count <= ShortList
        ? Rows
        : [.. Rows.Take(ShortList), .. Rows.Skip(ShortList).Where(r => r.IsChosen || r.IsCurrent)];

    public bool HasMore => Rows.Count > ShortList;

    public bool ShowAll
    {
        get => _showAll;
        set
        {
            if (SetProperty(ref _showAll, value))
            {
                OnPropertyChanged(nameof(VisibleRows));
                OnPropertyChanged(nameof(MoreText));
            }
        }
    }

    /// <summary>"Show all 24 versions" or "Show fewer".</summary>
    public string MoreText => _showAll ? "Show fewer" : $"Show all {Rows.Count.ToString(CultureInfo.CurrentCulture)} versions";

    public IRelayCommand ToggleAllCommand => _toggleAll ??= new RelayCommand(() => ShowAll = !ShowAll);

    private IRelayCommand? _toggleAll;

    public string ShowText => IsLoaded ? "Refresh" : "Show versions";

    /// <summary>What the list holds: "24 versions, 1.6.0 to 1.9.9. You have 1.9.9."</summary>
    public string ListCaption => Rows.Count switch
    {
        0 => IsLoaded ? "No version for this copy was found on GitHub." : string.Empty,
        1 => $"1 version. You have {_app.DisplayVersion}.",
        _ => $"{Rows.Count.ToString(CultureInfo.CurrentCulture)} versions, {Rows[^1].Version} to {Rows[0].Version}. You have {_app.DisplayVersion}.",
    };

    public string? Problem
    {
        get => _problem;
        private set => SetProperty(ref _problem, value);
    }

    /// <summary>The version waiting for "Install" to be confirmed, or being installed.</summary>
    public VersionRowViewModel? Chosen
    {
        get => _chosen;
        private set
        {
            if (_chosen is not null)
            {
                _chosen.IsChosen = false;
            }

            _chosen = value;
            if (value is not null)
            {
                value.IsChosen = true;
            }

            OnPropertyChanged();
            RaiseState();
        }
    }

    public bool IsConfirming => _chosen is not null && !IsBusy;

    /// <summary>The panel under the list: the question, or the download and install.</summary>
    public bool ShowPanel => IsConfirming || IsBusy;

    /// <summary>"Go back to Coreloom 1.9.6?", "Install Coreloom 1.9.9 again?", "Install Coreloom 2.0.0?".</summary>
    public string ConfirmTitle => _chosen is not { } row ? string.Empty : row.Direction switch
    {
        VersionDirection.Older => $"Go back to Coreloom {row.Version}?",
        VersionDirection.Same => $"Install Coreloom {row.Version} again?",
        _ => $"Install Coreloom {row.Version}?",
    };

    /// <summary>What installing the chosen version does, before it does it.</summary>
    public string ConfirmText
    {
        get
        {
            if (_chosen is not { } row)
            {
                return string.Empty;
            }

            string action = row.Direction == VersionDirection.Same ? $"installs {row.Version} over this copy" : $"installs {row.Version}";
            string text = $"Coreloom closes, {action} and opens again. Your settings stay"
                + (row.Direction == VersionDirection.Older ? $"; the ones {row.Version} doesn't have come back when you return to a newer version." : ".");
            if (VersionChoices.SkipAfterInstalling(SemanticVersion.Parse(row.Version), _installable) is { } skipped)
            {
                text += $" Automatic updates then skip {skipped}, so {row.Version} stays until a newer version comes out; Check for updates still offers {skipped}.";
            }

            return text;
        }
    }

    public string ConfirmButtonText => _chosen is not { } row ? "Install" : row.Direction == VersionDirection.Older ? $"Go back to {row.Version}" : $"Install {row.Version}";

    public bool IsBusy => _isDownloading || _isInstalling;

    public bool IsDownloading => _isDownloading;

    public double Progress
    {
        get => _progress;
        private set => SetProperty(ref _progress, value);
    }

    /// <summary>"Downloading Coreloom 1.9.6 · 12.0 of 61.2 MB · 20 %", "Checking the download…", "Installing Coreloom 1.9.6…".</summary>
    public string? ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    /// <summary>Loads the published versions this copy can install.</summary>
    public async Task LoadAsync()
    {
        if (_isLoading || !_updates.IsConfigured)
        {
            return;
        }

        IsLoading = true;
        Problem = null;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            IReadOnlyList<ReleaseInfo> releases;
            if (FetchReleases is not null)
            {
                releases = await FetchReleases(cts.Token);
            }
            else
            {
                var client = new GitHubReleaseClient(_http, _updates.Repository!, $"Coreloom/{_app.DisplayVersion}");
                releases = await client.GetReleasesAsync(cancellationToken: cts.Token);
            }

            _installable = VersionChoices.Installable(releases, _installer.PackageKind, _settings.Current.Updates.IncludePrereleases);
            var newest = _installable.Count > 0 ? _installable[0].Version : null;
            Chosen = null;
            Rows.Clear();
            foreach (var release in _installable)
            {
                Rows.Add(new VersionRowViewModel(this, release, _installer.PackageKind, _app.Version, release.Version.Equals(newest)));
            }

            _loadedUtc = DateTime.UtcNow;
            Log.Info("Updates", $"Other versions: {_installable.Count} installable from {releases.Count} releases.");
        }
        catch (OperationCanceledException)
        {
            Problem = "GitHub didn't answer in time. Check your connection and try again.";
        }
        catch (Exception ex)
        {
            Log.Warn("Updates", "Listing the other versions failed.", ex);
            Problem = ex is UpdateException ? ex.Message : $"Couldn't list the versions: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsLoaded));
            OnPropertyChanged(nameof(HasRows));
            OnPropertyChanged(nameof(HasMore));
            OnPropertyChanged(nameof(VisibleRows));
            OnPropertyChanged(nameof(MoreText));
            OnPropertyChanged(nameof(ShowText));
            OnPropertyChanged(nameof(ListCaption));
        }
    }

    /// <summary>A row's Install button: asks first.</summary>
    internal void Choose(VersionRowViewModel row)
    {
        if (IsBusy || !CanInstall)
        {
            return;
        }

        Problem = null;
        Chosen = ReferenceEquals(_chosen, row) ? null : row;
    }

    internal void OpenNotes(VersionRowViewModel row) => _shell.OpenUrl(row.NotesUrl);

    private void Cancel()
    {
        if (_isDownloading)
        {
            _downloadCts?.Cancel();
            return;
        }

        Chosen = null;
    }

    /// <summary>Downloads, checks and installs the chosen version. Coreloom exits when it starts.</summary>
    internal async Task<bool> InstallChosenAsync()
    {
        if (_chosen is not { } row || IsBusy || !CanInstall)
        {
            return false;
        }

        var release = row.Release;
        var package = release.PackageFor(_installer.PackageKind);
        var checksums = release.Checksums;
        if (package is null || checksums is null)
        {
            Problem = $"Coreloom {row.Version} has no package for this copy.";
            return false;
        }

        _downloadCts = new CancellationTokenSource();
        var token = _downloadCts.Token;
        SetDownloading(true);
        Problem = null;
        Progress = 0;
        string fileName = Path.GetFileName(package.Name);
        string path = Path.Combine(_store.Directory, fileName);
        VerifiedPackage? verified = null;
        try
        {
            ProgressText = $"Downloading Coreloom {row.Version}…";
            string sums = await _http.GetStringAsync(checksums.DownloadUrl, token);
            if (!Checksums.Parse(sums).TryGetValue(fileName, out string? expected))
            {
                throw new UpdateException($"{checksums.Name} doesn't list {fileName}, so the download can't be checked.");
            }

            // Nothing else may wait to be installed: the version that starts next would install it at its start.
            _updates.ForgetDownloadedUpdate();
            _store.DeleteDownloads(keepFileName: fileName);
            var downloader = new ResumableDownloader(_http) { UserAgent = $"Coreloom/{_app.DisplayVersion}" };
            var progress = new ContextProgress<DownloadProgress>(p =>
            {
                Progress = p.Fraction ?? 0;
                ProgressText = p.TotalBytes is long total
                    ? string.Format(CultureInfo.CurrentCulture, "Downloading Coreloom {0} · {1:0.0} of {2:0.0} MB · {3:0} %", row.Version, p.BytesReceived / 1048576.0, total / 1048576.0, (p.Fraction ?? 0) * 100)
                    : string.Format(CultureInfo.CurrentCulture, "Downloading Coreloom {0} · {1:0.0} MB", row.Version, p.BytesReceived / 1048576.0);
            });
            await downloader.DownloadAsync(package.DownloadUrl, path, package.Size > 0 ? package.Size : null, progress, token);

            ProgressText = "Checking the download…";
            if (!await Checksums.VerifyAsync(path, expected, token))
            {
                TryDelete(path);
                throw new UpdateException("The download didn't match its SHA-256 checksum and was deleted. Try again.");
            }

            verified = VerifiedPackage.Open(path, expected) ?? throw new UpdateException("The download changed after it was checked, so it wasn't installed.");
            Log.Info("Updates", $"Coreloom {row.Version} downloaded and verified ({fileName}) to install in place of {_app.DisplayVersion}.");
        }
        catch (OperationCanceledException)
        {
            SetDownloading(false);
            ProgressText = null;
            Problem = token.IsCancellationRequested ? "Download stopped." : null;
            verified?.Dispose();
            return false;
        }
        catch (Exception ex)
        {
            Log.Warn("Updates", $"Downloading Coreloom {row.Version} failed.", ex);
            SetDownloading(false);
            ProgressText = null;
            Problem = ex is UpdateException ? ex.Message : $"The download failed: {ex.Message}";
            verified?.Dispose();
            return false;
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
        }

        using (verified)
        {
            _isInstalling = true;
            SetDownloading(false);
            ProgressText = $"Installing Coreloom {row.Version}…";

            // Keep the chosen version: the newest one is skipped (null when the chosen one is the newest). Going back, the
            // settings are kept too: the older version saves only what it knows, and the next newer version puts the
            // rest back.
            string? skip = VersionChoices.SkipAfterInstalling(release.Version, _installable);
            _settings.Update("Updates", s => s.Updates.SkippedVersion = skip);
            try
            {
                if (row.Direction == VersionDirection.Older)
                {
                    _settings.KeepForOlderVersion(_app.Version);
                }
                else
                {
                    _settings.Flush();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn("Updates", "Keeping the settings before going back failed; the older version may leave some out.", ex);
            }

            bool prepared;
            try
            {
                prepared = await Task.Run(() => _installer.Prepare(verified));
            }
            catch (Exception ex)
            {
                Log.Warn("Updates", "Preparing the other version failed.", ex);
                prepared = false;
            }

            bool started = false;
            if (prepared)
            {
                try
                {
                    Log.Info("Updates", $"Installing Coreloom {row.Version} in place of {_app.DisplayVersion}{(skip is null ? string.Empty : $" (automatic updates skip {skip})")}.");
                    started = _installer.LaunchAndExit(verified, UpdateInstallOptions.Interactive);
                }
                catch (Exception ex)
                {
                    Log.Warn("Updates", "Starting the other version failed.", ex);
                }
            }

            if (!started)
            {
                _isInstalling = false;
                ProgressText = null;
                Problem = prepared
                    ? $"Coreloom {row.Version} couldn't be started. Try again in a moment."
                    : $"Coreloom {row.Version} couldn't be unpacked next to Coreloom. Check that its folder isn't read-only and the disk has space, then try again.";
                RaiseState();
            }

            return started;
        }
    }

    private void SetDownloading(bool value)
    {
        _isDownloading = value;
        OnPropertyChanged(nameof(IsDownloading));
        RaiseState();
    }

    private void RaiseState()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsConfirming));
        OnPropertyChanged(nameof(ShowPanel));
        OnPropertyChanged(nameof(ConfirmTitle));
        OnPropertyChanged(nameof(ConfirmText));
        OnPropertyChanged(nameof(ConfirmButtonText));
        ShowCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        foreach (var row in Rows)
        {
            row.InstallCommand.NotifyCanExecuteChanged();
        }
    }

    internal bool CanChoose => !IsBusy && CanInstall;

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>One published version in Settings › Updates › Other versions.</summary>
public sealed class VersionRowViewModel : ObservableObject
{
    private readonly VersionsViewModel _owner;
    private bool _isChosen;

    internal VersionRowViewModel(VersionsViewModel owner, ReleaseInfo release, UpdatePackageKind kind, SemanticVersion current, bool isLatest)
    {
        _owner = owner;
        Release = release;
        Version = release.Version.ToString();
        Direction = VersionChoices.Direction(release.Version, current);
        IsLatest = isLatest;
        IsPreRelease = release.IsPreRelease;
        DateText = release.PublishedAt is { } at ? at.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture) : string.Empty;
        SizeText = release.PackageFor(kind) is { Size: > 0 } package
            ? string.Format(CultureInfo.CurrentCulture, "{0:0} MB", package.Size / 1048576.0)
            : string.Empty;
        Summary = FirstSentence(ReleaseNotesSummary.Parse(release.Notes).Intro);
        NotesUrl = release.HtmlUrl.ToString();
        InstallCommand = new RelayCommand(() => _owner.Choose(this), () => _owner.CanChoose);
        NotesCommand = new RelayCommand(() => _owner.OpenNotes(this));
    }

    internal ReleaseInfo Release { get; }

    /// <summary>"1.9.6".</summary>
    public string Version { get; }

    public VersionDirection Direction { get; }

    public bool IsCurrent => Direction == VersionDirection.Same;

    public bool IsLatest { get; }

    public bool IsPreRelease { get; }

    /// <summary>"This version", "Latest", "Pre-release" or nothing.</summary>
    public string? Tag => IsCurrent ? "This version" : IsLatest ? "Latest" : IsPreRelease ? "Pre-release" : null;

    public bool HasTag => Tag is not null;

    /// <summary>"Dec 12, 2026".</summary>
    public string DateText { get; }

    /// <summary>The package's size: "61 MB".</summary>
    public string SizeText { get; }

    /// <summary>"Dec 12, 2026 · 61 MB".</summary>
    public string MetaText => string.Join(" · ", new[] { DateText, SizeText }.Where(t => t.Length > 0));

    /// <summary>The release notes' first sentence.</summary>
    public string Summary { get; }

    public string NotesUrl { get; }

    /// <summary>"Reinstall" for the running version, else "Install".</summary>
    public string InstallText => IsCurrent ? "Reinstall" : "Install";

    /// <summary>True while this version waits for confirmation or installs.</summary>
    public bool IsChosen
    {
        get => _isChosen;
        internal set => SetProperty(ref _isChosen, value);
    }

    public IRelayCommand InstallCommand { get; }

    public IRelayCommand NotesCommand { get; }

    private static string FirstSentence(string? intro)
    {
        if (string.IsNullOrWhiteSpace(intro))
        {
            return string.Empty;
        }

        string text = intro.Trim();
        int end = text.IndexOf(". ", StringComparison.Ordinal);
        return end > 0 ? text[..(end + 1)] : text;
    }
}
