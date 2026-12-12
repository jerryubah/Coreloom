namespace Coreloom.Core.Overlay;

/// <summary>
/// One event provider the frame counter listens to, and exactly what it asks it for: the keywords that select the
/// "present" events and nothing else, and the ids of the events kept.
/// </summary>
/// <param name="Name">For the log ("DXGI").</param>
/// <param name="Provider">The provider's GUID.</param>
/// <param name="Keywords">
/// Both the any- and all-keyword masks: only events carrying every one of these bits are written. Before 1.9.5 the
/// session asked for every keyword, so the graphics runtime inside the game also wrote its object, journal and logging
/// events, on the game's own threads, for every frame.
/// </param>
/// <param name="EventIds">The events kept (the rest are dropped by Windows before they're written).</param>
public sealed record PresentProvider(string Name, Guid Provider, ulong Keywords, IReadOnlyList<ushort> EventIds);

/// <summary>
/// The present events Windows' graphics runtimes write for every frame a program shows (the ones PresentMon uses):
/// DXGI's Present start (42) and multiplane-overlay Present start (55) for Direct3D 10, 11 and 12, and Direct3D 9's
/// Present start (1); since 1.9.8 also their stops (43, 56, 2), so a present inside another present on the same thread
/// is told apart (<see cref="PresentCalls"/>). Keywords and ids are from the providers' manifests (PresentMon's ETW
/// headers, MIT).
/// </summary>
public static class PresentEvents
{
    /// <summary>The provider's analytic channel keyword (Microsoft-Windows-DXGI and -D3D9).</summary>
    public const ulong AnalyticKeyword = 0x8000000000000000;

    /// <summary>The "Events" keyword the present events carry (as opposed to Objects, JournalEntries…).</summary>
    public const ulong EventsKeyword = 0x2;

    public const ushort DxgiPresentStart = 42;
    public const ushort DxgiPresentStop = 43;
    public const ushort DxgiPresentMultiplaneOverlayStart = 55;
    public const ushort DxgiPresentMultiplaneOverlayStop = 56;
    public const ushort D3D9PresentStart = 1;
    public const ushort D3D9PresentStop = 2;

    /// <summary>DXGI_PRESENT_TEST: the present only asks whether the window can still be shown; nothing is presented.</summary>
    public const uint DxgiPresentTestFlag = 0x1;

    public static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    public static readonly Guid D3D9Provider = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");

    /// <summary>The providers and the events asked of each.</summary>
    public static IReadOnlyList<PresentProvider> Providers { get; } =
    [
        new("DXGI", DxgiProvider, AnalyticKeyword | EventsKeyword, [DxgiPresentStart, DxgiPresentStop, DxgiPresentMultiplaneOverlayStart, DxgiPresentMultiplaneOverlayStop]),
        new("Direct3D 9", D3D9Provider, AnalyticKeyword | EventsKeyword, [D3D9PresentStart, D3D9PresentStop]),
    ];

    /// <summary>Whether an event is the start of a present call (a frame, unless <see cref="PresentCalls"/> says otherwise).</summary>
    public static bool IsPresent(Guid provider, ushort id) =>
        provider == DxgiProvider ? id is DxgiPresentStart or DxgiPresentMultiplaneOverlayStart
        : provider == D3D9Provider && id == D3D9PresentStart;

    /// <summary>Whether an event is the end of a present call.</summary>
    public static bool IsPresentStop(Guid provider, ushort id) =>
        provider == DxgiProvider ? id is DxgiPresentStop or DxgiPresentMultiplaneOverlayStop
        : provider == D3D9Provider && id == D3D9PresentStop;

    /// <summary>Whether a present start's flags (its second field) mark a DXGI test present, which shows nothing.</summary>
    public static bool IsTestPresent(Guid provider, uint flags) => provider == DxgiProvider && (flags & DxgiPresentTestFlag) != 0;

    /// <summary>
    /// The bytes of an EVENT_FILTER_EVENT_ID (evntprov.h) keeping only <paramref name="ids"/>: FilterIn (1), Reserved,
    /// Count (little-endian), then the ids. Its size is what EnableTraceEx2 checks against Count.
    /// </summary>
    public static byte[] EventIdFilter(IReadOnlyList<ushort> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count is 0 or > MaxFilteredIds)
        {
            throw new ArgumentOutOfRangeException(nameof(ids), "One to 64 event ids.");
        }

        var bytes = new byte[4 + (2 * ids.Count)];
        bytes[0] = 1; // FilterIn: keep these, drop the rest
        bytes[1] = 0;
        bytes[2] = (byte)ids.Count;
        bytes[3] = (byte)(ids.Count >> 8);
        for (int i = 0; i < ids.Count; i++)
        {
            bytes[4 + (2 * i)] = (byte)ids[i];
            bytes[5 + (2 * i)] = (byte)(ids[i] >> 8);
        }

        return bytes;
    }

    /// <summary>MAX_EVENT_FILTER_EVENT_ID_COUNT.</summary>
    public const int MaxFilteredIds = 64;
}
