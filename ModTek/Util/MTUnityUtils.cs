using System;
using System.Runtime.CompilerServices;

namespace ModTek.Util;

internal static class MTUnityUtils
{
    internal static readonly bool IsInUnity = new Func<bool>(() =>
    {
        try
        {
            return CheckIsInUnity();
        }
        catch
        {
            return false;
        }
    })();

    // DebugBridge is initialized just before the ModTek injector runs.
    // If not set to true, it means we run outside BattleTech.
    // To avoid "System.Security.SecurityException: ECall methods must be packaged into a system module"
    // we need a try catch around the call.
    // However, on .NET Framework the resolution might be eager
    // and therefore an indirection is needed including NoInlining.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool CheckIsInUnity()
    {
        return BattleTech.DebugBridge.Initialized;
    }
}
