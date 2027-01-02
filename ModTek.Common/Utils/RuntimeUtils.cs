using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace ModTek.Common.Utils;

internal static class RuntimeUtils
{
    internal static bool IsMono { get; } = Type.GetType("Mono.Runtime") != null;
    private static bool IsWindows { get; } = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    internal static ParallelOptions DefaultParallelOptionsForIO()
    {
        return new ParallelOptions
        {
            // cap workers as Unity 2018 Mono's Boehm GC contends on heap allocations across many worker threads;
            // I/O latency introduced by Windows Defender still benefits from overlapping multiple workers
            MaxDegreeOfParallelism = (IsMono, IsWindows) switch
            {
                (true, true) => 4,
                (true, false) => 1,
                _ => -1
            }
        };
    }
}
