namespace Coreloom.Core.Overlay;

/// <summary>Where a game's files are, and what they say it can use for upscaling and frame generation.</summary>
public static class GameFiles
{
    /// <summary>
    /// Folders deep a game is searched (Unreal keeps DLSS in "Engine\Plugins\Runtime\Nvidia\DLSS\Binaries\ThirdParty\Win64"),
    /// and how many of its libraries are looked at, at most.
    /// </summary>
    public const int SearchDepth = 10;

    public const int SearchLimit = 20_000;

    /// <summary>
    /// The game's own folder for a program file: the library's folder that holds it, else the folder under a store's
    /// ("…\steamapps\common\Game"), else the program's folder (and for Unreal games, whose program sits in
    /// "Game\Binaries\Win64", the one above the project). Null without a path.
    /// </summary>
    public static string? RootOf(string? program, IEnumerable<string> libraryFolders)
    {
        if (string.IsNullOrWhiteSpace(program))
        {
            return null;
        }

        string path = program.Replace('/', '\\');
        string? best = null;
        foreach (string folder in libraryFolders)
        {
            string root = folder.Replace('/', '\\').TrimEnd('\\');
            if (root.Length > 3 && path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) && root.Length > (best?.Length ?? 0))
            {
                best = root;
            }
        }

        if (best is not null)
        {
            return best;
        }

        foreach (string store in InGameOverlay.GameFolders)
        {
            int at = path.IndexOf(store, StringComparison.OrdinalIgnoreCase);
            int end = at < 0 ? -1 : path.IndexOf('\\', at + store.Length);
            if (end > 0)
            {
                return path[..end];
            }
        }

        int slash = path.LastIndexOf('\\');
        if (slash <= 0 || path.IndexOf(@":\Windows\", StringComparison.OrdinalIgnoreCase) == 1)
        {
            return null; // Windows' own programs aren't games, and their folder is all of Windows
        }

        string own = path[..slash];
        int binaries = own.LastIndexOf(@"\Binaries\", StringComparison.OrdinalIgnoreCase);
        int project = binaries > 0 ? own.LastIndexOf('\\', binaries - 1) : -1;
        return project > 2 ? own[..project] : own;
    }

    /// <summary>What a game's folder holds of DLSS, FSR and XeSS. Reads file names only.</summary>
    public static GameTechnologies FindIn(string? folder, CancellationToken cancellationToken = default)
    {
        var found = GameTechnologies.None;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return found;
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = SearchDepth,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
            MatchCasing = MatchCasing.CaseInsensitive,
        };
        int seen = 0;
        try
        {
            foreach (string path in Directory.EnumerateFiles(folder, "*.dll", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (++seen > SearchLimit)
                {
                    break;
                }

                found = found.With(Path.GetFileName(path));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // a folder that went away or can't be read: what was found so far stands
        }

        return found;
    }
}
