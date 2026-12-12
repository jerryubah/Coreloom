using Coreloom.Core.Tuning;

namespace Coreloom.App.Interop;

/// <summary>
/// Reads the graphics card's voltage/frequency curve (since 1.9.6), for the curve on the Gaming page. NVIDIA doesn't
/// document these calls; the ids and the table layout are the ones Green Curve (MIT, github.com/aufkrawall/green-curve)
/// validated on Pascal through Blackwell cards: GetInfo gives the mask of the curve's points, GetStatus the points
/// (frequency in kHz, voltage in µV). Read only: Coreloom never writes the curve itself (its offset and cap go through
/// NVML), so a layout that doesn't match can at worst show no curve.
/// </summary>
internal static unsafe partial class NvApi
{
    private const uint IdEnumPhysicalGpus = 0xE5AC921F;
    private const uint IdGetArchInfo = 0xD8265D24;
    private const uint IdVfGetInfo = 0x507B4B59;
    private const uint IdVfGetStatus = 0x21537AD4;
    private const int VfInfoSize = 0x182C;
    private const int VfStatusSize = 0x1C28;
    private const int VfMaskOffset = 0x04;
    private const int VfEntriesOffset = 0x48;
    private const int VfEntryStride = 0x1C;
    private const int VfPoints = 128;
    private const uint ArchPascal = 0x130;

    /// <summary>The first NVIDIA card's curve (graphics clock domain), or empty when the driver doesn't give it.</summary>
    public static IReadOnlyList<VfPoint> ReadCurve()
    {
        if (!IsAvailable)
        {
            return [];
        }

        try
        {
            var enumerate = (delegate* unmanaged[Cdecl]<IntPtr*, int*, int>)Query(IdEnumPhysicalGpus);
            var getInfo = (delegate* unmanaged[Cdecl]<IntPtr, byte*, int>)Query(IdVfGetInfo);
            var getStatus = (delegate* unmanaged[Cdecl]<IntPtr, byte*, int>)Query(IdVfGetStatus);
            if (enumerate is null || getInfo is null || getStatus is null)
            {
                return [];
            }

            IntPtr* handles = stackalloc IntPtr[64];
            int count = 0;
            if (enumerate(handles, &count) != Ok || count < 1)
            {
                return [];
            }

            IntPtr gpu = handles[0];
            int scale = Architecture(gpu) == ArchPascal ? 2 : 1;

            byte[] info = new byte[VfInfoSize];
            byte[] status = new byte[VfStatusSize];
            fixed (byte* i = info, s = status)
            {
                *(uint*)i = (1u << 16) | VfInfoSize;
                new Span<byte>(i + VfMaskOffset, 32).Fill(0xFF);
                if (getInfo(gpu, i) != Ok)
                {
                    return [];
                }

                *(uint*)s = (1u << 16) | VfStatusSize;
                new Span<byte>(i + VfMaskOffset, 16).CopyTo(new Span<byte>(s + VfMaskOffset, 16)); // the points this table holds
                if (getStatus(gpu, s) != Ok)
                {
                    return [];
                }

                var raw = new List<VfPoint>(VfPoints);
                for (int p = 0; p < VfPoints; p++)
                {
                    int at = VfEntriesOffset + (p * VfEntryStride);
                    uint kHz = *(uint*)(s + at);
                    uint microVolts = *(uint*)(s + at + 4);
                    raw.Add(new VfPoint((int)(microVolts / 1000), (int)(kHz / 1000 / (uint)scale)));
                }

                var curve = VfCurve.Clean(raw);
                // Sanity: a real curve spans a few hundred millivolts and climbs into the gigahertz.
                return curve.Count >= 8 && curve[^1].MilliVolts is > 500 and < 1400 && curve[^1].MHz is > 900 and < 4500 ? curve : [];
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or AccessViolationException)
        {
            return [];
        }
    }

    private static uint Architecture(IntPtr gpu)
    {
        var get = (delegate* unmanaged[Cdecl]<IntPtr, uint*, int>)Query(IdGetArchInfo);
        if (get is null)
        {
            return 0;
        }

        uint* arch = stackalloc uint[4]; // NV_GPU_ARCH_INFO_V2: version, architecture, implementation, revision
        arch[0] = 16 | (2u << 16);
        return get(gpu, arch) == Ok ? arch[1] : 0;
    }
}
