using Coreloom.Core.Settings;

namespace Coreloom.Core.Overlay;

/// <summary>Whether the overlay may be drawn inside a program, and if not, why.</summary>
public enum InGameVerdict
{
    /// <summary>A 64-bit DirectX 11 or 12 game without anti-cheat: drawn inside it.</summary>
    Inside,

    /// <summary>Drawing inside games is turned off in the overlay's settings.</summary>
    TurnedOff,

    /// <summary>The program is on the overlay's own-window list.</summary>
    WindowOnly,

    /// <summary>Not a game Coreloom knows (not in the library, nor in a game store's folder).</summary>
    NotAGame,

    /// <summary>A 32-bit game.</summary>
    ThirtyTwoBit,

    /// <summary>Not drawing with DirectX 11 or 12 (Vulkan, OpenGL, DirectX 9), or not yet.</summary>
    NotDirectX,

    /// <summary>The game has anti-cheat, which an overlay drawn inside it could trip.</summary>
    AntiCheat,

    /// <summary>Coreloom couldn't draw inside it (it tried; the overlay's DLL reported a problem).</summary>
    Failed,

    /// <summary>Coreloom's overlay DLL is in the game but hasn't drawn a frame yet (the overlay's own window until it does).</summary>
    Starting,
}

/// <summary>
/// Decides whether Coreloom's overlay is drawn inside the game in front (since 1.9.6) rather than as a window over it.
/// Drawing inside the frame, as Steam's, Discord's and Afterburner's overlays do, keeps Windows presenting the game
/// directly (a window on top makes Windows compose the game with the desktop, which costs frames). It is only done
/// where it's safe: a game Coreloom recognises (its library, or a game store's folder), 64-bit, drawing with DirectX 11
/// or 12, and without anti-cheat; everything else keeps the overlay's own window.
/// </summary>
public static class InGameOverlay
{
    /// <summary>
    /// Parts of the names of anti-cheat modules or programs (lower case): Easy Anti-Cheat, BattlEye, Riot Vanguard,
    /// FACEIT, XIGNCODE, nProtect GameGuard, EA Javelin, PunkBuster, miHoYo's, Tencent ACE, Denuvo Anti-Cheat, Call of
    /// Duty's Ricochet (randgrid) and anything that calls itself anti-cheat.
    /// </summary>
    public static IReadOnlyList<string> AntiCheatNames { get; } =
    [
        "easyanticheat", "eac_launcher", "beclient", "beservice", "battleye", "vgk.sys", "vgc.exe", "vanguard", "faceit", "xhunter",
        "xigncode", "npgg", "gameguard", "gamemon", "eaanticheat", "pnkbstr", "punkbuster", "mhyprot", "ace-base",
        "ace-guard", "sguard", "denuvo-anticheat", "randgrid", "anticheat", "anti-cheat", "eac_eos",
    ];

    /// <summary>Files or folders beside a game that show it ships anti-cheat.</summary>
    public static IReadOnlyList<string> AntiCheatMarkers { get; } =
    [
        "EasyAntiCheat", "BattlEye", "start_protected_game.exe", "EAAntiCheat.GameServiceLauncher.exe", "EAAntiCheat.Installer.exe",
        "BEService_x64.exe", "EasyAntiCheat_EOS_Setup.exe", "PnkBstrA.exe", "xigncode", "GameGuard", "mhyprot2.sys", "AntiCheatExpert",
    ];

    /// <summary>Folders game stores install into (lower case, with separators): a program under one is taken for a game.</summary>
    public static IReadOnlyList<string> GameFolders { get; } =
    [
        @"\steamapps\common\", @"\epic games\", @"\gog games\", @"\gog galaxy\games\", @"\xboxgames\", @"\ubisoft game launcher\games\",
        @"\ubisoft\ubisoft game launcher\games\", @"\ea games\", @"\origin games\", @"\rockstar games\", @"\battle.net\", @"\riot games\",
        @"\amazon games\library\", @"\itch\apps\", @"\games\",
    ];

    /// <summary>
    /// The verdict for the program in front. <paramref name="modules"/> are the file names of the modules loaded in it;
    /// <paramref name="besideGame"/> the names of the files and folders in its folder and the one above;
    /// <paramref name="libraryFolders"/> the install folders of the games in Coreloom's library.
    /// </summary>
    public static InGameVerdict Judge(string? programPath, bool is64Bit, IReadOnlyCollection<string> modules, IEnumerable<string> besideGame,
        IEnumerable<string> libraryFolders, OverlaySettings settings)
    {
        ArgumentNullException.ThrowIfNull(modules);
        ArgumentNullException.ThrowIfNull(besideGame);
        ArgumentNullException.ThrowIfNull(libraryFolders);
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.DrawInsideGames)
        {
            return InGameVerdict.TurnedOff;
        }

        if (string.IsNullOrWhiteSpace(programPath))
        {
            return InGameVerdict.NotAGame;
        }

        string program = FileName(programPath);
        if (settings.WindowOnlyGames.Any(p => string.Equals(p, program, StringComparison.OrdinalIgnoreCase)))
        {
            return InGameVerdict.WindowOnly;
        }

        if (!IsGame(programPath, libraryFolders))
        {
            return InGameVerdict.NotAGame;
        }

        if (modules.Any(IsAntiCheat) || besideGame.Any(IsAntiCheatMarker) || IsAntiCheat(program))
        {
            return InGameVerdict.AntiCheat;
        }

        if (!is64Bit)
        {
            return InGameVerdict.ThirtyTwoBit;
        }

        bool dxgi = modules.Any(m => string.Equals(FileName(m), "dxgi.dll", StringComparison.OrdinalIgnoreCase));
        bool d3d = modules.Any(m => FileName(m).ToLowerInvariant() is "d3d11.dll" or "d3d12.dll");
        return dxgi && d3d ? InGameVerdict.Inside : InGameVerdict.NotDirectX;
    }

    /// <summary>A program in a game store's folder or in one of the library's games' folders.</summary>
    public static bool IsGame(string programPath, IEnumerable<string> libraryFolders)
    {
        string path = programPath.Replace('/', '\\');
        string lower = path.ToLowerInvariant();
        if (GameFolders.Any(lower.Contains))
        {
            return true;
        }

        foreach (string folder in libraryFolders)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                continue;
            }

            string root = folder.Replace('/', '\\').TrimEnd('\\') + "\\";
            if (root.Length > 4 && path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsAntiCheat(string module)
    {
        string name = FileName(module).ToLowerInvariant();
        return AntiCheatNames.Any(name.Contains);
    }

    public static bool IsAntiCheatMarker(string entry)
    {
        string name = FileName(entry);
        return AntiCheatMarkers.Any(m => string.Equals(name, m, StringComparison.OrdinalIgnoreCase)) || IsAntiCheat(name);
    }

    /// <summary>The last part of a Windows or Unix path.</summary>
    public static string FileName(string path) => path.TrimEnd('\\', '/').Split('\\', '/')[^1];

    /// <summary>The line under "In-game overlay" on the Gaming page for a verdict about <paramref name="game"/>.</summary>
    public static string Describe(InGameVerdict verdict, string game) => verdict switch
    {
        InGameVerdict.Inside => $"Drawing inside {game}: no window over it, so it costs no frames.",
        InGameVerdict.TurnedOff => $"Its own window over {game} (drawing inside games is off in its settings).",
        InGameVerdict.WindowOnly => $"Its own window over {game}, as set in its settings.",
        InGameVerdict.ThirtyTwoBit => $"Its own window over {game}: it's a 32-bit game.",
        InGameVerdict.NotDirectX => $"Its own window over {game}: it doesn't draw with DirectX 11 or 12.",
        InGameVerdict.AntiCheat => $"Its own window over {game}: it has anti-cheat, so nothing is drawn inside it.",
        InGameVerdict.Failed => $"Its own window over {game}: Coreloom couldn't draw inside it.",
        InGameVerdict.Starting => $"Starting to draw inside {game} (its own window until then).",
        _ => $"Its own window over {game}.",
    };

    /// <summary>
    /// Exit codes of a game that crashed (an access violation, a stack or heap corruption, an unhandled C++ exception, a
    /// fail-fast): after one of these with the overlay drawn inside it, the game gets the overlay's own window from then on.
    /// </summary>
    public static bool IsCrash(uint exitCode) => exitCode is 0xC0000005 or 0xC0000409 or 0xC000001D or 0xC00000FD or 0xC0000374
        or 0xC0000094 or 0xC0000095 or 0xC0000096 or 0xE06D7363 or 0x80000003 or 0xC0000602;
}
