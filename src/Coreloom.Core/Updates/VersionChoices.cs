namespace Coreloom.Core.Updates;

/// <summary>Where a chosen version stands against the running one.</summary>
public enum VersionDirection
{
    Older,
    Same,
    Newer,
}

/// <summary>
/// Installing another version from Settings › Updates (since 1.9.9): which published versions can be installed on
/// this copy, and what installing one means for automatic updates.
/// </summary>
/// <remarks>
/// <para>
/// The oldest version offered is 1.6.0, the first release with both the Windows and the Mac app. Every release from
/// 1.6.0 was checked against its own settings code with a settings file a current Coreloom saves (its defaults, and a
/// well-used one): all of them read it. Older ones don't always: 1.3.0–1.4.6 don't know an overlay in the centre of
/// the screen (1.4.7), fail to read the file and start with default settings.
/// </para>
/// <para>
/// Going back must hold: every Coreloom since 1.1.0 looks at the newest release only and stays quiet about it when it
/// is the skipped version (a check the person starts still shows it). So installing an older version skips the
/// newest one, and the next new release is offered as usual. Downloads waiting to be installed are deleted first, so
/// the older version doesn't install one at its start.
/// </para>
/// </remarks>
public static class VersionChoices
{
    /// <summary>The oldest version Settings › Updates offers.</summary>
    public static SemanticVersion Oldest { get; } = new(1, 6, 0);

    /// <summary>
    /// The releases this copy can install, newest first: published (pre-releases only with <paramref name="includePreReleases"/>),
    /// <see cref="Oldest"/> or newer, with this copy's package and the checksums to verify it.
    /// </summary>
    public static IReadOnlyList<ReleaseInfo> Installable(IEnumerable<ReleaseInfo> releases, UpdatePackageKind kind, bool includePreReleases) =>
        [.. releases
            .Where(r => (includePreReleases || !r.IsPreRelease) && r.Version >= Oldest && r.PackageFor(kind) is not null && r.Checksums is not null)
            .GroupBy(r => r.Version)
            .Select(g => g.First())
            .OrderByDescending(r => r.Version)];

    public static VersionDirection Direction(SemanticVersion chosen, SemanticVersion current) =>
        chosen < current ? VersionDirection.Older : chosen > current ? VersionDirection.Newer : VersionDirection.Same;

    /// <summary>
    /// The version to save as skipped when <paramref name="chosen"/> is installed: the newest installable release when
    /// the chosen one is older than it, so automatic updates don't put it straight back; null when the chosen one is the
    /// newest (updates then carry on as usual).
    /// </summary>
    public static string? SkipAfterInstalling(SemanticVersion chosen, IEnumerable<ReleaseInfo> installable)
    {
        var newest = installable.MaxBy(r => r.Version);
        return newest is not null && chosen < newest.Version ? newest.Version.ToString() : null;
    }
}
