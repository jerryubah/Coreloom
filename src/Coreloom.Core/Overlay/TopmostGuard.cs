namespace Coreloom.Core.Overlay;

/// <summary>What the overlay does when another program's always-on-top window covers it.</summary>
public enum TopmostAction
{
    /// <summary>Claim the top of the screen again (once).</summary>
    Claim,

    /// <summary>Stay under that window: it keeps putting itself on top, and fighting it makes games flicker, drop out of fullscreen or crash.</summary>
    Yield,
}

/// <summary>
/// Decides whether the overlay claims the top again when a window of another program covers it (since 1.9.5). Up to
/// 1.9.4 it claimed the top every time it found itself covered, checked twice a second, so a game that keeps its own
/// window on top (most do in exclusive fullscreen, some borderless ones too) and the overlay took turns being on top
/// twice a second: every turn changes the window order the game is shown with, which costs frames, makes the screen
/// flicker and can throw a game out of fullscreen or crash it. Now each window gets <see cref="ClaimsPerWindow"/> claims
/// within <see cref="Window"/>; when it covers the overlay again after that, the overlay stays under it until another
/// window comes to the front (<see cref="Reset"/>).
/// </summary>
public sealed class TopmostGuard
{
    /// <summary>Claims of the top allowed against one window within <see cref="Window"/>.</summary>
    public const int ClaimsPerWindow = 2;

    /// <summary>How long claims against a window are counted.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private long _window;
    private readonly List<DateTimeOffset> _claims = [];
    private bool _yielding;

    /// <summary>The window the overlay currently stays under, or 0.</summary>
    public long YieldingTo => _yielding ? _window : 0;

    /// <summary>
    /// <paramref name="covering"/> (a window handle) of another program is above the overlay and overlaps it: claim the
    /// top, or stay under it.
    /// </summary>
    public TopmostAction Covered(long covering, DateTimeOffset now)
    {
        if (covering != _window)
        {
            _window = covering;
            _claims.Clear();
            _yielding = false;
        }

        _claims.RemoveAll(t => now - t > Window);
        if (_yielding || _claims.Count >= ClaimsPerWindow)
        {
            _yielding = true;
            return TopmostAction.Yield;
        }

        _claims.Add(now);
        return TopmostAction.Claim;
    }

    /// <summary>A different window came to the front (or the overlay was shown again): start counting afresh.</summary>
    public void Reset()
    {
        _window = 0;
        _claims.Clear();
        _yielding = false;
    }
}
